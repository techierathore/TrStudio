using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Voice;

/// <summary>
/// The app's own voice for Voice studio, Chat and Films (BRD-374, BRD-380): it speaks and listens on this Mac, starts on the first use and ends with
/// the app. A real person's voice speaks only while its consent is in force: that is asked before anything starts, again when the turn has come, and
/// again before each piece of sound, and the recording's own bytes are judged each time. What is heard is only text: it presses nothing and allows nothing.
/// </summary>
/// <param name="aEngine">The helpers behind the shared queue.</param>
/// <param name="aCatalogue">The preset voices.</param>
/// <param name="aGate">Opens a recording while its consent is in force.</param>
/// <param name="aStorage">Where a kept file goes.</param>
/// <param name="aAssets">The user's library.</param>
/// <param name="aLogger">Logger.</param>
public sealed class StudioVoiceService(LocalVoiceEngine aEngine, IPresetVoiceCatalog aCatalogue, VoiceSampleGate aGate, IAssetStorage aStorage, IAssetRepository aAssets, ILogger<StudioVoiceService> aLogger) : IStudioVoiceService
{
    /// <summary>The longest text that is spoken in one go.</summary>
    public const int LongestText = 5000;

    /// <summary>How much microphone sound may wait to be heard, in pieces; after that the microphone waits.</summary>
    private const int MostPieces = 256;

    private readonly ConcurrentDictionary<Guid, Running> objRunning = new();

    /// <inheritdoc/>
    public Task<StudioVoiceStatus> GetStatusAsync(CancellationToken aCancellationToken = default) => Task.FromResult(aEngine.Runtime.Status);

    /// <inheritdoc/>
    public Task<StudioVoiceStatus> StartAsync(CancellationToken aCancellationToken = default) => aEngine.Runtime.StartAsync(aCancellationToken);

    /// <inheritdoc/>
    public async Task<StudioVoiceStatus> StopAsync(CancellationToken aCancellationToken = default)
    {
        foreach (var vRun in objRunning.Values)
        {
            vRun.Interrupt();
        }

        await aEngine.StopAsync(aCancellationToken).ConfigureAwait(false);
        return aEngine.Runtime.Status;
    }

    /// <inheritdoc/>
    public Task<bool> InterruptAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vHit = false;
        foreach (var vRun in objRunning.Values.Where(aRun => aRun.Session == aSessionId && aRun.User == aUserId))
        {
            vHit |= vRun.Interrupt();
        }

        return Task.FromResult(vHit);
    }

    /// <inheritdoc/>
    public IAsyncEnumerable<StudioListenEvent> ListenAsync(StudioListenRequest aRequest, IAsyncEnumerable<ReadOnlyMemory<byte>> aAudio, string aUserId, CancellationToken aCancellationToken = default)
    {
        SignedIn(aUserId);
        if (aRequest.SampleRate is < 8000 or > 96000)
        {
            throw Refused(StudioErrorCode.InvalidRequest, "The microphone's sound has a speed TrStudio cannot use.");
        }

        return HearAsync(aRequest, aAudio, aUserId, aCancellationToken);
    }

    /// <inheritdoc/>
    public IAsyncEnumerable<StudioSpeakEvent> SpeakAsync(StudioSpeakRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        SignedIn(aUserId);
        if (string.IsNullOrWhiteSpace(aRequest.Text) || aRequest.Text.Length > LongestText)
        {
            throw Refused(StudioErrorCode.InvalidRequest, string.IsNullOrWhiteSpace(aRequest.Text) ? "There is nothing to say." : $"The text is longer than {LongestText} characters. Say it in parts.");
        }

        if (string.IsNullOrWhiteSpace(aRequest.VoiceId) && aRequest.CharacterId is null)
        {
            throw Refused(StudioErrorCode.InvalidRequest, "Choose a voice first.");
        }

        if (!double.IsFinite(aRequest.Speed) || aRequest.Speed is < 0.5 or > 2)
        {
            throw Refused(StudioErrorCode.InvalidRequest, "The speed must be between 0.5 and 2.");
        }

        return SayAsync(aRequest, aUserId, aCancellationToken);
    }

    private async IAsyncEnumerable<StudioListenEvent> HearAsync(StudioListenRequest aRequest, IAsyncEnumerable<ReadOnlyMemory<byte>> aAudio, string aUserId, [EnumeratorCancellation] CancellationToken aCancellationToken)
    {
        using var vRun = Begin(aRequest.SessionId, aUserId, aCancellationToken);
        var vStop = vRun.Token;
        var vSequence = 0L;
        yield return new StudioListenEvent { Sequence = ++vSequence, Kind = StudioListenEventKind.Starting };

        var vEvents = Channel.CreateUnbounded<StudioListenEvent>();
        var vSound = Channel.CreateBounded<ReadOnlyMemory<byte>>(new BoundedChannelOptions(MostPieces) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        using var vMicrophone = CancellationTokenSource.CreateLinkedTokenSource(vStop);
        var vTaking = TakeAsync(aAudio, vSound.Writer, vMicrophone.Token);
        var vHeard = new List<string>();
        string? vLanguage = null;
        var vJob = new VoiceJob(VoiceRoles.Listen, aRequest.ModelVersionId, aUserId, "Listening",
            () => new JsonObject { ["op"] = "listen", ["language"] = Language(aRequest.Language), ["rate"] = aRequest.SampleRate })
        {
            Feed = vSound.Reader, Begun = () => vEvents.Writer.TryWrite(new StudioListenEvent { Kind = StudioListenEventKind.Listening }),
        };
        var vWork = PumpAsync(vJob, vEvents.Writer, vReply =>
        {
            var vFinal = vReply.Kind == "final";
            if (!vFinal && vReply.Kind != "partial")
            {
                return null;
            }

            vLanguage = vReply.Text("language") ?? vLanguage;
            if (vFinal)
            {
                vHeard.Add(vReply.Text("text") ?? string.Empty);
            }

            return new StudioListenEvent { Kind = vFinal ? StudioListenEventKind.Final : StudioListenEventKind.Partial, Text = vReply.Text("text"), Language = vLanguage };
        }, vStop);
        try
        {
            await foreach (var vEvent in vEvents.Reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
            {
                if (vStop.IsCancellationRequested)
                {
                    break;
                }

                yield return vEvent with { Sequence = ++vSequence };
            }
        }
        finally
        {
            // Whatever ended it, no more sound is taken from the microphone. A source that does not listen is not waited for long.
            await vMicrophone.CancelAsync().ConfigureAwait(false);
            await Task.WhenAny(vTaking, Task.Delay(TimeSpan.FromSeconds(1), CancellationToken.None)).ConfigureAwait(false);
        }

        var vEnd = await vWork.ConfigureAwait(false);
        aCancellationToken.ThrowIfCancellationRequested();
        vRun.Finish();
        yield return vRun.Interrupted ? new StudioListenEvent { Sequence = ++vSequence, Kind = StudioListenEventKind.Interrupted, Language = vLanguage }
            : vEnd is not null ? new StudioListenEvent { Sequence = ++vSequence, Kind = StudioListenEventKind.Failed, Error = vEnd }
            : new StudioListenEvent { Sequence = ++vSequence, Kind = StudioListenEventKind.Completed, Text = string.Join(' ', vHeard), Language = vLanguage };
    }

    private async IAsyncEnumerable<StudioSpeakEvent> SayAsync(StudioSpeakRequest aRequest, string aUserId, [EnumeratorCancellation] CancellationToken aCancellationToken)
    {
        using var vRun = Begin(aRequest.SessionId, aUserId, aCancellationToken);
        var vStop = vRun.Token;
        var vSequence = 0L;
        yield return new StudioSpeakEvent { Sequence = ++vSequence, Kind = StudioSpeakEventKind.Starting };

        var vEvents = Channel.CreateUnbounded<StudioSpeakEvent>();
        var vWork = SpeakToAsync(aRequest, aUserId, vEvents.Writer, vRun, vStop);
        await foreach (var vEvent in vEvents.Reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
        {
            if (vStop.IsCancellationRequested)
            {
                break;
            }

            yield return vEvent with { Sequence = ++vSequence };
        }

        var (vError, vAsset, vSeconds) = await vWork.ConfigureAwait(false);
        aCancellationToken.ThrowIfCancellationRequested();
        yield return vRun.Interrupted ? new StudioSpeakEvent { Sequence = ++vSequence, Kind = StudioSpeakEventKind.Interrupted }
            : vError is not null ? new StudioSpeakEvent { Sequence = ++vSequence, Kind = StudioSpeakEventKind.Failed, Error = vError }
            : new StudioSpeakEvent { Sequence = ++vSequence, Kind = StudioSpeakEventKind.Completed, AssetId = vAsset, Seconds = vSeconds };
    }

    /// <summary>Speaks into the events; the file for the library is made only when everything was said and the consent still stands.</summary>
    private async Task<(StudioError? Error, Guid? Asset, double Seconds)> SpeakToAsync(StudioSpeakRequest aRequest, string aUserId, ChannelWriter<StudioSpeakEvent> aEvents, Running aRun, CancellationToken aStop)
    {
        try
        {
            var vVoice = await VoiceAsync(aRequest, aUserId, aStop).ConfigureAwait(false);
            var vJob = new VoiceJob(vVoice.Open is null ? VoiceRoles.Speak : VoiceRoles.Copy, aRequest.ModelVersionId, aUserId, "Speaking", () => new JsonObject
            {
                ["op"] = "speak", ["text"] = aRequest.Text.Trim(), ["language"] = Language(vVoice.Language), ["voice"] = vVoice.Key, ["who"] = vVoice.Who, ["speed"] = aRequest.Speed,
            })
            {
                DataInTurn = vVoice.Open is null ? null : async aToken => await vVoice.Open(aToken).ConfigureAwait(false),
            };
            using var vKept = new MemoryStream();
            var (vRate, vLength) = (0, 0L);
            await foreach (var vReply in aEngine.RunAsync(vJob, aStop).ConfigureAwait(false))
            {
                if (vReply.Kind != "audio" || vReply.Data.Length == 0)
                {
                    continue;
                }

                if (vVoice.Open is not null)
                {
                    // Taken back while it speaks: the next piece is not given any more.
                    await vVoice.Open(aStop).ConfigureAwait(false);
                }

                vRate = (int)(vReply.Number("rate") ?? 24000);
                vLength += vReply.Data.Length;
                if (aRequest.KeepInLibrary)
                {
                    vKept.Write(vReply.Data);
                }

                aEvents.TryWrite(new StudioSpeakEvent { Kind = StudioSpeakEventKind.Audio, Audio = vReply.Data, SampleRate = vRate });
            }

            if (vLength == 0)
            {
                return (new StudioError(StudioErrorCode.EngineFailed, "The Local voice made no sound."), null, 0);
            }

            var vSeconds = vLength / 2d / vRate;
            if (aRequest.KeepInLibrary)
            {
                return (null, await KeepAsync(aRequest, vVoice, aUserId, VoiceWave.Of(vKept.GetBuffer().AsSpan(0, (int)vKept.Length), vRate), vSeconds, aRun, aStop).ConfigureAwait(false), vSeconds);
            }

            aRun.Finish();
            return (null, null, vSeconds);
        }
        catch (Exception vException)
        {
            return (Told(vException, aStop), null, 0);
        }
        finally
        {
            aEvents.TryComplete();
        }
    }

    /// <summary>What a request's voice is. A voice from a recording comes with the way to open it, which refuses without a consent in force.</summary>
    private async Task<Voice> VoiceAsync(StudioSpeakRequest aRequest, string aUserId, CancellationToken aStop)
    {
        if (aRequest.CharacterId is { } vPerson)
        {
            if (await aGate.OpenCharacterAsync(vPerson, aUserId, aStop).ConfigureAwait(false) is not null)
            {
                return new Voice(vPerson.ToString("D"), null, aRequest.Language, async aToken => await aGate.OpenCharacterAsync(vPerson, aUserId, aToken).ConfigureAwait(false)
                    ?? throw VoiceFaultException.Of(StudioErrorCode.InputNotSupported, "This character's voice sample was removed."));
            }

            if (string.IsNullOrWhiteSpace(aRequest.VoiceId))
            {
                throw VoiceFaultException.Of(StudioErrorCode.InputNotSupported, "This character has no voice sample. Choose a voice for it.");
            }
        }

        if (aCatalogue.Get(aRequest.VoiceId) is { } vPreset)
        {
            // Two voices of one kind differ by their key; the words only say what kind it is.
            return new Voice(vPreset.VoiceId, vPreset.Gender == "male" ? "a 30-year-old man" : "a 28-year-old woman", string.IsNullOrWhiteSpace(aRequest.Language) ? vPreset.Language : aRequest.Language, null);
        }

        if (!Guid.TryParse(aRequest.VoiceId, out var vClone))
        {
            throw VoiceFaultException.Of(StudioErrorCode.NotFound, "That voice was not found.");
        }

        await aGate.OpenCloneAsync(vClone, aUserId, aStop).ConfigureAwait(false);
        return new Voice(vClone.ToString("D"), null, aRequest.Language, aToken => aGate.OpenCloneAsync(vClone, aUserId, aToken));
    }

    private async Task<Guid?> KeepAsync(StudioSpeakRequest aRequest, Voice aVoice, string aUserId, byte[] aWave, double aSeconds, Running aRun, CancellationToken aStop)
    {
        // The last look and the file are one step with the consents, so a voice that was just taken back leaves nothing in the library.
        using var vTurn = await VoiceConsentTurn.EnterAsync(aUserId, aStop).ConfigureAwait(false);
        if (aVoice.Open is not null)
        {
            await aVoice.Open(aStop).ConfigureAwait(false);
        }

        var vId = Guid.NewGuid();
        var vFolder = new string(aUserId.Select(aChar => Path.GetInvalidFileNameChars().Contains(aChar) ? '_' : aChar).ToArray());
        var vPath = await aStorage.SaveAsync(Path.Combine(vFolder, "voice", $"{vId}.wav"), aWave, aStop).ConfigureAwait(false);
        if (!aRun.Finish())
        {
            // Interrupted before it was in the library, so nothing is kept.
            aStorage.TryDelete(vPath);
            return null;
        }

        try
        {
            await aAssets.InsertAsync(new GeneratedAsset
            {
                AssetId = vId, JobId = vId, UserId = aUserId, ProjectId = aRequest.ProjectId, Kind = "audio", StoragePath = vPath,
                ModelId = aRequest.ModelVersionId ?? (aVoice.Open is null ? LibraryVoiceModelSource.SpeakEngine : LibraryVoiceModelSource.CopyEngine), CreatedUtc = DateTime.UtcNow,
                ParamsJson = JsonSerializer.Serialize(new { aRequest.VoiceId, aRequest.CharacterId, aRequest.Language, aRequest.Speed, aRequest.Text, DurationSeconds = aSeconds }),
                ProvenanceJson = JsonSerializer.Serialize(new { Generator = "TrStudio Local voice", aRequest.Language, Sha256 = Convert.ToHexStringLower(SHA256.HashData(aWave)), CreatedUtc = DateTime.UtcNow }),
            }, aStop).ConfigureAwait(false);
        }
        catch
        {
            aStorage.TryDelete(vPath);
            throw;
        }

        return vId;
    }

    /// <summary>Turns the helper's answers into events; it never throws, a failure is what it returns.</summary>
    private async Task<StudioError?> PumpAsync<T>(VoiceJob aJob, ChannelWriter<T> aEvents, Func<VoiceReply, T?> aRead, CancellationToken aStop) where T : class
    {
        try
        {
            await foreach (var vReply in aEngine.RunAsync(aJob, aStop).ConfigureAwait(false))
            {
                if (aRead(vReply) is { } vEvent)
                {
                    aEvents.TryWrite(vEvent);
                }
            }

            return null;
        }
        catch (Exception vException)
        {
            return Told(vException, aStop);
        }
        finally
        {
            aEvents.TryComplete();
        }
    }

    /// <summary>Takes the microphone's sound until it ends or the run does.</summary>
    private static async Task TakeAsync(IAsyncEnumerable<ReadOnlyMemory<byte>> aAudio, ChannelWriter<ReadOnlyMemory<byte>> aSound, CancellationToken aStop)
    {
        try
        {
            await foreach (var vPiece in aAudio.WithCancellation(aStop).ConfigureAwait(false))
            {
                // A copy: the caller may use its buffer again.
                await aSound.WriteAsync(vPiece.ToArray(), aStop).ConfigureAwait(false);
            }

            aSound.TryComplete();
        }
        catch (Exception vException)
        {
            aSound.TryComplete(aStop.IsCancellationRequested ? null : VoiceFaultException.Of(StudioErrorCode.InputNotSupported, "The microphone's sound stopped coming.", true, vException.GetType().Name, vException));
        }
    }

    private StudioError? Told(Exception aException, CancellationToken aStop)
    {
        if (aStop.IsCancellationRequested)
        {
            return null;
        }

        if (aException is VoiceFaultException vFault)
        {
            return vFault.Error;
        }

        aLogger.LogError(aException, "The Local voice failed");
        return aException is OperationCanceledException
            ? new StudioError(StudioErrorCode.VoiceNotReady, "The Local voice was stopped.", true)
            : new StudioError(StudioErrorCode.EngineFailed, "The Local voice could not do that.", true, aException.GetType().Name);
    }

    private static string? Language(string? aLanguage) => string.IsNullOrWhiteSpace(aLanguage) ? null : aLanguage.Trim().ToLowerInvariant();

    private static void SignedIn(string aUserId)
    {
        if (string.IsNullOrWhiteSpace(aUserId))
        {
            throw Refused(StudioErrorCode.PermissionDenied, "Sign in first.");
        }
    }

    private static StudioContractException Refused(StudioErrorCode aCode, string aMessage) => new(new StudioError(aCode, aMessage));

    private Running Begin(Guid aSession, string aUser, CancellationToken aCancellationToken)
    {
        var vRun = new Running(objRunning, aSession, aUser, aCancellationToken);
        objRunning[vRun.Id] = vRun;
        return vRun;
    }

    /// <summary>A voice that speaks: its key, what kind it is, its language, and for a recording the way to open it.</summary>
    private sealed record Voice(string Key, string? Who, string Language, Func<CancellationToken, Task<byte[]>>? Open);

    /// <summary>One stream that runs.</summary>
    private sealed class Running(ConcurrentDictionary<Guid, Running> aAll, Guid aSession, string aUser, CancellationToken aCaller) : IDisposable
    {
        private readonly CancellationTokenSource objStop = CancellationTokenSource.CreateLinkedTokenSource(aCaller);
        private int objState;

        public Guid Id { get; } = Guid.NewGuid();

        public Guid Session => aSession;

        public string User => aUser;

        public CancellationToken Token => objStop.Token;

        public bool Interrupted => Volatile.Read(ref objState) == 1;

        /// <summary>Interrupts it, unless it is already over.</summary>
        public bool Interrupt()
        {
            if (Interlocked.CompareExchange(ref objState, 1, 0) != 0)
            {
                return false;
            }

            Cancel();
            return true;
        }

        /// <summary>Everything was done; an interrupt that comes later changes nothing.</summary>
        /// <returns>False when it was interrupted before.</returns>
        public bool Finish() => Interlocked.CompareExchange(ref objState, 2, 0) != 1;

        public void Dispose()
        {
            aAll.TryRemove(Id, out _);
            Finish();
            Cancel();
            objStop.Dispose();
        }

        private void Cancel()
        {
            try
            {
                objStop.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // It is over.
            }
        }
    }
}
