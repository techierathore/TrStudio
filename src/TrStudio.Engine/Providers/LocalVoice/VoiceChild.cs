using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Providers.LocalVoice;

/// <summary>One answer of a helper: its line of JSON and the bytes after it.</summary>
internal sealed record VoiceReply(JsonElement Head, byte[] Data)
{
    /// <summary>What it says.</summary>
    public string Kind => Text("kind") ?? string.Empty;

    /// <summary>Whether nothing comes after it.</summary>
    public bool IsLast => Head.TryGetProperty("last", out var vLast) && vLast.ValueKind == JsonValueKind.True;

    /// <summary>A text of the line, or null.</summary>
    public string? Text(string aName) => Head.TryGetProperty(aName, out var vValue) && vValue.ValueKind == JsonValueKind.String ? vValue.GetString() : null;

    /// <summary>A number of the line, or null.</summary>
    public double? Number(string aName) => Head.TryGetProperty(aName, out var vValue) && vValue.ValueKind == JsonValueKind.Number ? vValue.GetDouble() : null;
}

/// <summary>One thing asked of a helper.</summary>
internal sealed class VoiceCall(long aId)
{
    private readonly Channel<VoiceReply> objReplies = Channel.CreateUnbounded<VoiceReply>();
    private readonly TaskCompletionSource objEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public long Id => aId;

    /// <summary>The answers; it throws when the helper ended before the last one.</summary>
    public ChannelReader<VoiceReply> Replies => objReplies.Reader;

    /// <summary>Done when the helper has nothing more to do for this call, or is gone.</summary>
    public Task Ended => objEnded.Task;

    public void Take(VoiceReply aReply)
    {
        objReplies.Writer.TryWrite(aReply);
        if (aReply.IsLast)
        {
            objReplies.Writer.TryComplete();
            objEnded.TrySetResult();
        }
    }

    public void Lose(Exception aWhy)
    {
        objReplies.Writer.TryComplete(aWhy);
        objEnded.TrySetResult();
    }
}

/// <summary>
/// One helper this app started, and the only one that may talk to it (BRD-380). They talk over the helper's own input and output, so no port is
/// opened and no other program can answer in its place. The helper ends when that input closes, also when this app was killed, and it leads a
/// process group of its own, so what it started ends with it. Only processes in this list are ever stopped.
/// </summary>
internal sealed class VoiceChild : IAsyncDisposable
{
    private const int LongestLine = 4 * 1024 * 1024;
    private const int MostBytes = 96 * 1024 * 1024;
    private static readonly ConcurrentDictionary<VoiceChild, byte> Owned = new();
    private static int objHooked;

    private readonly Process objProcess;
    private readonly ILogger objLogger;
    private readonly string objWork;
    private readonly SemaphoreSlim objWriting = new(1, 1);
    private readonly ConcurrentDictionary<long, VoiceCall> objCalls = new();
    private readonly TaskCompletionSource objGone = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long objNext;
    private int objCleared;

    private VoiceChild(Process aProcess, string aRole, string aWork, ILogger aLogger)
        => (objProcess, Role, ProcessId, objWork, objLogger) = (aProcess, aRole, aProcess.Id, aWork, aLogger);

    public string Role { get; }

    public int ProcessId { get; }

    /// <summary>The model version whose weights the helper holds; null when none.</summary>
    public string? LoadedVersionId { get; private set; }

    /// <summary>The memory they take; null when not known.</summary>
    public long? LoadedBytes { get; private set; }

    public bool IsAlive => !objGone.Task.IsCompleted;

    /// <summary>Done when the process has ended.</summary>
    public Task Gone => objGone.Task;

    /// <summary>The process ids of every helper of this app that has not ended.</summary>
    public static IReadOnlyList<int> OwnedIds => Owned.Keys.Where(aChild => aChild.IsAlive).Select(aChild => aChild.ProcessId).ToArray();

    /// <summary>Starts a helper and checks that it is the one that was started and speaks the same protocol.</summary>
    public static async Task<VoiceChild> StartAsync(VoiceComponent aComponent, string aRole, string aWorkFolder, TimeSpan aWait, ILogger aLogger, CancellationToken aCancellationToken)
    {
        var vWork = Path.Combine(aWorkFolder, $"helper-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(vWork);
        var vStart = new ProcessStartInfo(aComponent.Program)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = vWork,
        };
        foreach (var vArgument in aComponent.Arguments.Append("--role").Append(aRole))
        {
            vStart.ArgumentList.Add(vArgument);
        }

        // Nothing of the user's own set-up reaches the helper, and its libraries may not look for anything on the network (REQ-NFR-039).
        vStart.Environment.Clear();
        foreach (var (vName, vValue) in new[]
        {
            ("PATH", "/usr/bin:/bin"), ("HOME", vWork), ("TMPDIR", vWork), ("LANG", "en_US.UTF-8"), ("PYTHONDONTWRITEBYTECODE", "1"), ("PYTHONNOUSERSITE", "1"),
            ("HF_HUB_OFFLINE", "1"), ("TRANSFORMERS_OFFLINE", "1"), ("HF_HUB_DISABLE_TELEMETRY", "1"), ("TOKENIZERS_PARALLELISM", "false"), ("PYTORCH_ENABLE_MPS_FALLBACK", "1"),
        })
        {
            vStart.Environment[vName] = vValue;
        }

        if (Interlocked.Exchange(ref objHooked, 1) == 0)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => KillAll();
        }

        VoiceChild vChild;
        try
        {
            var vProcess = Process.Start(vStart) ?? throw new InvalidOperationException("no process");
            vChild = new VoiceChild(vProcess, aRole, vWork, aLogger);
            Owned[vChild] = 0;
        }
        catch (Exception vException) when (vException is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            Discard(vWork);
            throw VoiceFaultException.Of(StudioErrorCode.VoiceNotReady, "The Local voice could not start.", true, vException.Message, vException);
        }

        _ = vChild.ReadAsync();
        _ = vChild.ReadLogAsync();
        using var vWait = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
        vWait.CancelAfter(aWait);
        try
        {
            await vChild.GreetAsync(vWait.Token).ConfigureAwait(false);
            return vChild;
        }
        catch (Exception vException)
        {
            await vChild.StopAsync(TimeSpan.Zero).ConfigureAwait(false);
            aCancellationToken.ThrowIfCancellationRequested();
            throw vException switch
            {
                OperationCanceledException => VoiceFaultException.Of(StudioErrorCode.VoiceNotReady, "The Local voice did not start in time.", true, $"No greeting in {aWait.TotalSeconds:0} seconds."),
                VoiceHelperGoneException => VoiceFaultException.Of(StudioErrorCode.VoiceNotReady, "The Local voice could not start.", true, "The helper ended before its greeting."),
                _ => vException,
            };
        }
    }

    /// <summary>Ends every helper of this app at once, without waiting: for quitting and for a crash handler.</summary>
    public static void KillAll()
    {
        foreach (var vChild in Owned.Keys)
        {
            vChild.Kill();
        }
    }

    /// <summary>Asks something; the answers come on the call.</summary>
    public async Task<VoiceCall> AskAsync(JsonObject aHead, ReadOnlyMemory<byte> aData, CancellationToken aCancellationToken)
    {
        var vCall = new VoiceCall(Interlocked.Increment(ref objNext));
        objCalls[vCall.Id] = vCall;
        if (!IsAlive)
        {
            vCall.Lose(new VoiceHelperGoneException(Role));
        }

        aHead["id"] = vCall.Id;
        await SendAsync(aHead, aData, aCancellationToken).ConfigureAwait(false);
        return vCall;
    }

    /// <summary>Sends more of a call, such as the next piece of microphone sound.</summary>
    public async Task SendAsync(JsonObject aHead, ReadOnlyMemory<byte> aData, CancellationToken aCancellationToken)
    {
        aHead["bytes"] = aData.Length;
        var vLine = Encoding.UTF8.GetBytes(aHead.ToJsonString() + "\n");
        await objWriting.WaitAsync(aCancellationToken).ConfigureAwait(false);
        try
        {
            // A frame is never left half written: only the wait for the pen can be cancelled. A helper that no longer reads is ended by its caller.
            var vStream = objProcess.StandardInput.BaseStream;
            await vStream.WriteAsync(vLine, CancellationToken.None).ConfigureAwait(false);
            await vStream.WriteAsync(aData, CancellationToken.None).ConfigureAwait(false);
            await vStream.FlushAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is IOException or ObjectDisposedException or InvalidOperationException)
        {
            throw new VoiceHelperGoneException(Role);
        }
        finally
        {
            objWriting.Release();
        }
    }

    /// <summary>Loads a model's weights, unless they are loaded.</summary>
    public async Task LoadAsync(VoiceModel aModel, TimeSpan aWait, TimeSpan aGrace, CancellationToken aCancellationToken)
    {
        if (LoadedVersionId == aModel.VersionId)
        {
            return;
        }

        LoadedVersionId = null;
        var vFiles = new JsonObject();
        foreach (var vFile in aModel.Files)
        {
            vFiles[vFile.Key] = vFile.Value;
        }

        var vHead = new JsonObject { ["op"] = "load", ["engine"] = aModel.Engine, ["folder"] = aModel.Folder, ["files"] = vFiles, ["component"] = aModel.ComponentRoot };
        using var vWait = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
        vWait.CancelAfter(aWait);
        try
        {
            await foreach (var vReply in RunAsync(vHead, default, null, aGrace, vWait.Token).ConfigureAwait(false))
            {
                if (vReply.Kind == "loaded")
                {
                    (LoadedBytes, LoadedVersionId) = (aModel.NeededBytes, aModel.VersionId);
                }
            }
        }
        catch (OperationCanceledException) when (!aCancellationToken.IsCancellationRequested)
        {
            throw VoiceFaultException.Of(StudioErrorCode.EngineFailed, "The voice model did not load in time.", true);
        }
        catch (VoiceFaultException vException) when (vException is not VoiceHelperGoneException)
        {
            throw VoiceFaultException.Of(StudioErrorCode.EngineFailed, "The voice model could not be loaded. Check it in Model Library.", aDetail: vException.Error.Detail, aInner: vException);
        }

        if (LoadedVersionId is null)
        {
            throw VoiceFaultException.Of(StudioErrorCode.EngineFailed, "The voice model did not load.");
        }
    }

    /// <summary>
    /// Asks something and gives the answers in order. When the caller leaves early the helper is told, and it confirms within the grace or is
    /// ended, so when this is over the work is over too.
    /// </summary>
    public async IAsyncEnumerable<VoiceReply> RunAsync(JsonObject aHead, ReadOnlyMemory<byte> aData, ChannelReader<ReadOnlyMemory<byte>>? aFeed, TimeSpan aGrace, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken aCancellationToken)
    {
        aCancellationToken.ThrowIfCancellationRequested();
        VoiceCall vCall;
        try
        {
            vCall = await AskAsync(aHead, aData, aCancellationToken).WaitAsync(aCancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // It did not take the whole question, so it cannot be told to stop either.
            await StopAsync(TimeSpan.Zero).ConfigureAwait(false);
            throw;
        }

        using var vFeeding = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
        var vFeed = aFeed is null ? Task.CompletedTask : FeedAsync(vCall, aFeed, vFeeding.Token);
        try
        {
            await foreach (var vReply in vCall.Replies.ReadAllAsync(aCancellationToken).ConfigureAwait(false))
            {
                if (vReply.Kind == "error")
                {
                    throw VoiceFaultException.Of(StudioErrorCode.EngineFailed, vReply.Text("message") ?? "The Local voice could not do that.", aDetail: vReply.Text("detail"));
                }

                yield return vReply;
            }
        }
        finally
        {
            await vFeeding.CancelAsync().ConfigureAwait(false);
            if (!vCall.Ended.IsCompleted)
            {
                await CancelAsync(vCall, aGrace).ConfigureAwait(false);
            }

            await vFeed.ConfigureAwait(false);
            objCalls.TryRemove(vCall.Id, out _);
        }
    }

    private async Task FeedAsync(VoiceCall aCall, ChannelReader<ReadOnlyMemory<byte>> aFeed, CancellationToken aCancellationToken)
    {
        try
        {
            await foreach (var vPiece in aFeed.ReadAllAsync(aCancellationToken).ConfigureAwait(false))
            {
                await SendAsync(new JsonObject { ["op"] = "sound", ["target"] = aCall.Id }, vPiece, aCancellationToken).ConfigureAwait(false);
            }

            await SendAsync(new JsonObject { ["op"] = "sound-end", ["target"] = aCall.Id }, default, aCancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The caller left, or everything was heard.
        }
        catch (VoiceHelperGoneException)
        {
            // The answers say so.
        }
        catch (Exception vException)
        {
            aCall.Lose(vException);
        }
    }

    private async Task CancelAsync(VoiceCall aCall, TimeSpan aGrace)
    {
        using var vGrace = new CancellationTokenSource(aGrace);
        try
        {
            await SendAsync(new JsonObject { ["op"] = "cancel", ["target"] = aCall.Id }, default, vGrace.Token).WaitAsync(vGrace.Token).ConfigureAwait(false);
            await aCall.Ended.WaitAsync(vGrace.Token).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is OperationCanceledException or VoiceHelperGoneException)
        {
            objLogger.LogInformation("The {Role} helper did not confirm a cancel in time and is ended", Role);
            await StopAsync(TimeSpan.Zero).ConfigureAwait(false);
        }
    }

    /// <summary>Ends the helper: it is asked first, and ended when it has not gone within the grace.</summary>
    public async Task StopAsync(TimeSpan aGrace)
    {
        if (IsAlive && aGrace > TimeSpan.Zero)
        {
            try
            {
                using var vGrace = new CancellationTokenSource(aGrace);
                await SendAsync(new JsonObject { ["op"] = "quit" }, default, vGrace.Token).WaitAsync(vGrace.Token).ConfigureAwait(false);
                await Gone.WaitAsync(vGrace.Token).ConfigureAwait(false);
            }
            catch (Exception vException) when (vException is OperationCanceledException or VoiceHelperGoneException)
            {
                // It is ended below.
            }
        }

        Kill();
        await Gone.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync() => await StopAsync(TimeSpan.Zero).ConfigureAwait(false);

    /// <summary>Ends the helper and what it started at once, without waiting.</summary>
    internal void Kill()
    {
        if (!IsAlive)
        {
            return;
        }

        SignalGroup();
        try
        {
            if (!objProcess.HasExited)
            {
                objProcess.Kill(entireProcessTree: true);
            }
        }
        catch (Exception vException) when (vException is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or AggregateException)
        {
            // It ended in between.
        }
    }

    private async Task GreetAsync(CancellationToken aCancellationToken)
    {
        var vNonce = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        var vCall = await AskAsync(new JsonObject { ["op"] = "hello", ["nonce"] = vNonce, ["parent"] = Environment.ProcessId, ["protocol"] = VoiceComponent.Protocol }, default, aCancellationToken).ConfigureAwait(false);
        VoiceReply vHello;
        try
        {
            vHello = await vCall.Replies.ReadAsync(aCancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException vException)
        {
            // The channel wraps the reason it was closed with.
            throw vException.InnerException as VoiceHelperGoneException ?? new VoiceHelperGoneException(Role);
        }

        objCalls.TryRemove(vCall.Id, out _);
        if (vHello.Kind != "hello" || vHello.Text("name") != VoiceComponent.ComponentName || vHello.Text("nonce") != vNonce || vHello.Text("role") != Role
            || vHello.Number("protocol") != VoiceComponent.Protocol || vHello.Number("pid") != ProcessId)
        {
            throw VoiceFaultException.Of(StudioErrorCode.VoiceNotReady, "Another program answered in place of the Local voice, so it was not used.", aDetail: "The greeting did not match.");
        }
    }

    private async Task ReadAsync()
    {
        try
        {
            using var vStream = new BufferedStream(objProcess.StandardOutput.BaseStream, 64 * 1024);
            while (await ReadLineAsync(vStream).ConfigureAwait(false) is { } vLine)
            {
                using var vDocument = JsonDocument.Parse(vLine);
                var vHead = vDocument.RootElement.Clone();
                var vCount = vHead.TryGetProperty("bytes", out var vBytes) ? vBytes.GetInt32() : 0;
                if (vCount is < 0 or > MostBytes)
                {
                    throw new InvalidDataException("A frame is too large.");
                }

                var vData = new byte[vCount];
                await vStream.ReadExactlyAsync(vData).ConfigureAwait(false);
                if (vHead.TryGetProperty("id", out var vId) && objCalls.TryGetValue(vId.GetInt64(), out var vCall))
                {
                    vCall.Take(new VoiceReply(vHead, vData));
                }
            }
        }
        catch (Exception vException) when (vException is IOException or JsonException or InvalidOperationException or FormatException or ObjectDisposedException)
        {
            objLogger.LogWarning("The {Role} helper sent something that is not its protocol and is ended: {Reason}", Role, vException.GetType().Name);
        }

        await EndAsync().ConfigureAwait(false);
    }

    /// <summary>The helper's output has ended, so the helper has too, or is ended now; then nothing of it may be left.</summary>
    private async Task EndAsync()
    {
        try
        {
            using var vShort = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            await objProcess.WaitForExitAsync(vShort.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Kill();
            await objProcess.WaitForExitAsync().ConfigureAwait(false);
        }

        SignalGroup();
        LoadedVersionId = null;
        LoadedBytes = null;
        Owned.TryRemove(this, out _);
        objGone.TrySetResult();
        foreach (var vCall in objCalls.Values)
        {
            vCall.Lose(new VoiceHelperGoneException(Role));
        }

        Discard(objWork);
    }

    /// <summary>The helper leads a group with its own number, so what it started (FFmpeg) ends with it. Done once after its end, before the number can be anybody else's.</summary>
    private void SignalGroup()
    {
        var vEnded = objProcess.HasExited;
        if (OperatingSystem.IsWindows() || (vEnded && Interlocked.Exchange(ref objCleared, 1) != 0))
        {
            return;
        }

        _ = SendSignal(-ProcessId, 9);
    }

    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int SendSignal(int aProcess, int aSignal);

    private async Task ReadLogAsync()
    {
        try
        {
            while (await objProcess.StandardError.ReadLineAsync().ConfigureAwait(false) is { } vLine)
            {
                objLogger.LogDebug("Local voice ({Role}): {Line}", Role, vLine.Length > 400 ? vLine[..400] : vLine);
            }
        }
        catch (Exception vException) when (vException is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // It ended.
        }
    }

    private static async Task<byte[]?> ReadLineAsync(Stream aStream)
    {
        var vLine = new MemoryStream();
        var vOne = new byte[1];
        while (await aStream.ReadAsync(vOne).ConfigureAwait(false) == 1)
        {
            if (vOne[0] == (byte)'\n')
            {
                return vLine.ToArray();
            }

            if (vLine.Length >= LongestLine)
            {
                throw new InvalidDataException("A line is too long.");
            }

            vLine.WriteByte(vOne[0]);
        }

        return null;
    }

    private static void Discard(string aFolder)
    {
        try
        {
            Directory.Delete(aFolder, recursive: true);
        }
        catch (Exception vException) when (vException is IOException or UnauthorizedAccessException)
        {
            // The next start clears it away.
        }
    }
}
