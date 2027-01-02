using Microsoft.Extensions.Logging;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Providers.LocalVoice;

/// <summary>
/// Starts and ends the app's own voice helpers (BRD-380). A helper starts on its first use, and everybody who asks meanwhile joins that one
/// start. A start is tried a set number of times and each try has a limit. Everything it started ends with <see cref="StopAsync"/>, with the
/// app, or by itself when the app is gone. A program the user started is never looked for, asked or stopped.
/// </summary>
public sealed class LocalVoiceRuntime : IAsyncDisposable
{
    /// <summary>The line while a helper starts.</summary>
    public const string StartingLine = "Starting Local voice…";

    private readonly LocalVoiceOptions objOptions;
    private readonly ILogger<LocalVoiceRuntime> objLogger;
    private readonly object objLock = new();
    private readonly Dictionary<string, VoiceChild> objHelpers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Task<VoiceChild>> objStarts = new(StringComparer.Ordinal);
    private CancellationTokenSource objLife = new();
    private StudioError? objProblem;
    private bool objClosed;

    /// <summary>Creates the runtime; it starts nothing.</summary>
    /// <param name="aOptions">Where the component is and the limits.</param>
    /// <param name="aLogger">Logger.</param>
    public LocalVoiceRuntime(LocalVoiceOptions aOptions, ILogger<LocalVoiceRuntime> aLogger) => (objOptions, objLogger) = (aOptions, aLogger);

    /// <summary>How the voice stands now.</summary>
    public StudioVoiceStatus Status
    {
        get
        {
            lock (objLock)
            {
                return objStarts.Count > 0 ? new StudioVoiceStatus(StudioVoiceState.Starting, StartingLine)
                    : objHelpers.Values.Any(aHelper => aHelper.IsAlive) ? new StudioVoiceStatus(StudioVoiceState.Ready, "The Local voice is ready.")
                    : objProblem is { } vProblem ? new StudioVoiceStatus(StudioVoiceState.Failed, vProblem.Message, vProblem)
                    : new StudioVoiceStatus(StudioVoiceState.Stopped, "The Local voice is off. It starts by itself when you use it.");
            }
        }
    }

    /// <summary>The process ids of every helper this app has running, in all its libraries.</summary>
    public static IReadOnlyList<int> OwnedProcessIds => VoiceChild.OwnedIds;

    /// <summary>The component inside the app, checked.</summary>
    /// <returns>The component.</returns>
    /// <exception cref="VoiceFaultException">There is none, or it was changed.</exception>
    public VoiceComponent OpenComponent()
        => VoiceComponent.Open(objOptions.ComponentFolder.Length > 0 ? objOptions.ComponentFolder : VoiceComponent.DefaultFolder(AppContext.BaseDirectory));

    /// <summary>Ends every helper of this app at once, without waiting. For the last moment of the app, when nothing can be awaited any more.</summary>
    public static void StopEverythingNow() => VoiceChild.KillAll();

    /// <summary>Ends this runtime's helpers at once, without waiting.</summary>
    internal void KillNow()
    {
        VoiceChild[] vHelpers;
        lock (objLock)
        {
            vHelpers = [.. objHelpers.Values];
        }

        foreach (var vHelper in vHelpers)
        {
            vHelper.Kill();
        }
    }

    /// <summary>Starts all helpers, or joins their start. No weights are loaded.</summary>
    /// <param name="aCancellationToken">Stops waiting, not the start.</param>
    /// <returns>Ready or Failed.</returns>
    public async Task<StudioVoiceStatus> StartAsync(CancellationToken aCancellationToken = default)
    {
        try
        {
            await Task.WhenAll(VoiceRoles.All.Select(aRole => EnsureAsync(aRole, aCancellationToken))).ConfigureAwait(false);
            return Status;
        }
        catch (VoiceFaultException vException)
        {
            return new StudioVoiceStatus(StudioVoiceState.Failed, vException.Error.Message, vException.Error);
        }
    }

    /// <summary>Ends every helper of this runtime. The next use starts them again.</summary>
    /// <param name="aCancellationToken">Stops waiting.</param>
    /// <returns>A task.</returns>
    public async Task StopAsync(CancellationToken aCancellationToken = default)
    {
        VoiceChild[] vHelpers;
        Task[] vStarts;
        CancellationTokenSource vLife;
        lock (objLock)
        {
            vHelpers = [.. objHelpers.Values];
            vStarts = [.. objStarts.Values];
            objHelpers.Clear();
            (vLife, objLife, objProblem) = (objLife, new CancellationTokenSource(), null);
        }

        await vLife.CancelAsync().ConfigureAwait(false);
        await Task.WhenAll(vHelpers.Select(aHelper => aHelper.StopAsync(objOptions.StopWait))).WaitAsync(aCancellationToken).ConfigureAwait(false);
        await Task.WhenAll(vStarts).WaitAsync(aCancellationToken).ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default).ConfigureAwait(false);
        aCancellationToken.ThrowIfCancellationRequested();
        lock (objLock)
        {
            objProblem = null;
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        lock (objLock)
        {
            objClosed = true;
        }

        await StopAsync().ConfigureAwait(false);
    }

    /// <summary>The running helper of a role, or null.</summary>
    internal VoiceChild? Current(string aRole)
    {
        lock (objLock)
        {
            return objHelpers.TryGetValue(aRole, out var vHelper) && vHelper.IsAlive ? vHelper : null;
        }
    }

    /// <summary>Ends one helper, so all its memory is free.</summary>
    internal async Task LetGoAsync(string aRole)
    {
        VoiceChild? vHelper;
        lock (objLock)
        {
            objHelpers.Remove(aRole, out vHelper);
        }

        if (vHelper is not null)
        {
            await vHelper.StopAsync(objOptions.StopWait).ConfigureAwait(false);
        }
    }

    /// <summary>The helper of a role: the running one, the one that is starting, or a new one.</summary>
    /// <param name="aRole">The role.</param>
    /// <param name="aCancellationToken">Stops this caller's waiting; the start goes on for the others.</param>
    /// <returns>The helper.</returns>
    /// <exception cref="VoiceFaultException">It could not start.</exception>
    internal async Task<VoiceChild> EnsureAsync(string aRole, CancellationToken aCancellationToken)
    {
        Task<VoiceChild> vStart;
        lock (objLock)
        {
            if (objClosed)
            {
                throw VoiceFaultException.Of(StudioErrorCode.VoiceNotReady, "TrStudio is closing.");
            }

            if (objHelpers.TryGetValue(aRole, out var vHelper) && vHelper.IsAlive)
            {
                return vHelper;
            }

            if (!objStarts.TryGetValue(aRole, out vStart!))
            {
                objProblem = null;
                var vLife = objLife.Token;
                vStart = Task.Run(() => StartHelperAsync(aRole, vLife), CancellationToken.None);
                objStarts[aRole] = vStart;
            }
        }

        return await vStart.WaitAsync(aCancellationToken).ConfigureAwait(false);
    }

    private async Task<VoiceChild> StartHelperAsync(string aRole, CancellationToken aLife)
    {
        VoiceChild? vHelper = null;
        StudioError? vProblem = null;
        try
        {
            var vComponent = OpenComponent();
            var vWork = WorkFolder();
            for (var vAttempt = 1; vHelper is null; vAttempt++)
            {
                try
                {
                    vHelper = await VoiceChild.StartAsync(vComponent, aRole, vWork, objOptions.StartWait, objLogger, aLife).ConfigureAwait(false);
                }
                catch (VoiceFaultException vException) when (vException.Error.CanRetry && vAttempt < objOptions.StartAttempts)
                {
                    objLogger.LogWarning("The {Role} helper did not start (try {Attempt}): {Reason}", aRole, vAttempt, vException.Error.Detail);
                }
            }

            return vHelper;
        }
        catch (OperationCanceledException)
        {
            throw VoiceFaultException.Of(StudioErrorCode.VoiceNotReady, "The Local voice was stopped.", true);
        }
        catch (Exception vException) when (vException is not VoiceFaultException)
        {
            vProblem = new StudioError(StudioErrorCode.VoiceNotReady, "The Local voice could not start.", true, vException.GetType().Name);
            throw new VoiceFaultException(vProblem, vException);
        }
        catch (VoiceFaultException vException)
        {
            vProblem = vException.Error;
            throw;
        }
        finally
        {
            bool vLate;
            lock (objLock)
            {
                objStarts.Remove(aRole);
                vLate = vHelper is not null && aLife.IsCancellationRequested;
                if (vHelper is not null && !vLate)
                {
                    objHelpers[aRole] = vHelper;
                }

                objProblem = vProblem ?? objProblem;
            }

            if (vLate)
            {
                // Stopped in the very moment it was ready.
                await vHelper!.StopAsync(TimeSpan.Zero).ConfigureAwait(false);
            }
        }
    }

    /// <summary>The working folder, without what a killed app left there.</summary>
    private string WorkFolder()
    {
        var vFolder = objOptions.WorkFolder.Length > 0 ? objOptions.WorkFolder : Path.Combine(Path.GetTempPath(), "trstudio-voice-work");
        Directory.CreateDirectory(vFolder);
        foreach (var vOld in Directory.EnumerateDirectories(vFolder, "helper-*"))
        {
            if (Path.GetFileName(vOld).Split('-') is [_, var vOwner, _] && int.TryParse(vOwner, out var vId) && vId != Environment.ProcessId && !Lives(vId))
            {
                try
                {
                    Directory.Delete(vOld, recursive: true);
                }
                catch (Exception vException) when (vException is IOException or UnauthorizedAccessException)
                {
                    objLogger.LogDebug("An old working folder of the voice stays: {Reason}", vException.GetType().Name);
                }
            }
        }

        return vFolder;

        static bool Lives(int aId)
        {
            try
            {
                using var vProcess = System.Diagnostics.Process.GetProcessById(aId);
                return !vProcess.HasExited;
            }
            catch (Exception vException) when (vException is ArgumentException or InvalidOperationException)
            {
                return false;
            }
        }
    }
}
