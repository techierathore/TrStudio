using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Models.Repositories;

namespace TrStudio.InProcess;

/// <summary>
/// REQ-UI-190 (BRD-310): the episode made without the screen. The installed app started with the argument
/// <c>--make-episode</c> and a folder of scripts opens no window: it opens the owner's library, makes the next script not yet
/// made with the same engine as the screen, writes one line and ends with an exit code (<see cref="EpisodeCommandExit"/>).
/// Its run shows on Episodes like any other.
/// </summary>
public static class EpisodeCommandHost
{
    /// <summary>Runs the command over a built (not started) library.</summary>
    /// <param name="aLibraries">The engine of the app's data folder.</param>
    /// <param name="aOptions">The options read from the launch arguments.</param>
    /// <param name="aOtherAppRunning">Whether another TrStudio process is alive (the open app).</param>
    /// <param name="aLog">Where the one line goes.</param>
    /// <param name="aCancellationToken">Token that stops the run when the job is told to end.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> RunAsync(LibraryRouter aLibraries, EpisodeCommandOptions aOptions, Func<bool> aOtherAppRunning, TextWriter aLog, CancellationToken aCancellationToken = default)
    {
        async Task<int> EndAsync(int aExit, string aWhat)
        {
            await aLog.WriteLineAsync($"TrStudio make-episode {DateTime.Now:yyyy-MM-dd HH:mm:ss} exit={aExit} {aWhat}").ConfigureAwait(false);
            await aLog.FlushAsync().ConfigureAwait(false);
            return aExit;
        }

        var vOwner = aLibraries.OwnerUserId();
        if (vOwner is null)
        {
            return await EndAsync(EpisodeCommandExit.CouldNotStart, "open TrStudio and sign in once, so the command knows whose library to use").ConfigureAwait(false);
        }

        using var vLock = EpisodeCommandGuard.TryLock(aLibraries.DataFolder);
        var vRefusal = vLock is null
            ? "another episode command is making an episode; nothing was started"
            : EpisodeCommandGuard.Refusal(aLibraries.Root.DatabasePath, aOtherAppRunning);
        if (vRefusal is not null)
        {
            return await EndAsync(EpisodeCommandExit.Refused, vRefusal).ConfigureAwait(false);
        }

        if (!await aLibraries.StartAsync(aCancellationToken).ConfigureAwait(false))
        {
            return await EndAsync(EpisodeCommandExit.CouldNotStart, "the library could not be opened: " + aLibraries.Root.StartupProblem).ConfigureAwait(false);
        }

        var vServices = aLibraries.Root.Services;
        var vCommand = new EpisodeCommand(
            vServices.GetRequiredService<EpisodeService>(),
            vServices.GetRequiredService<EpisodeRunner>(),
            vServices.GetRequiredService<IEpisodeRepository>(),
            new EpisodeWorkFiles(vServices.GetRequiredService<IEpisodeRepository>(), vServices.GetRequiredService<IAssetRepository>()));
        var vResult = await vCommand.RunAsync(aOptions, vOwner, aCancellationToken).ConfigureAwait(false);
        aLibraries.Root.Logger.LogInformation("{Line}", vResult.Line);
        await aLog.WriteLineAsync(vResult.Line).ConfigureAwait(false);
        await aLog.FlushAsync().ConfigureAwait(false);
        return vResult.ExitCode;
    }

    /// <summary>Whether another process of the app is alive. The marks say it on the Mac, where the sandbox shows no other process; the list of processes
    /// says it elsewhere. When this process could not make its own mark nobody knows, and that counts as open.</summary>
    /// <returns>True when one is.</returns>
    public static bool AnotherAppProcessRunning()
    {
        if (OpenCopies.CannotTell || OpenCopies.Mine?.AnotherIsOpen() == true)
        {
            return true;
        }

        using var vSelf = Process.GetCurrentProcess();
        return Process.GetProcessesByName(vSelf.ProcessName).Any(aProcess =>
        {
            using (aProcess)
            {
                return aProcess.Id != vSelf.Id;
            }
        });
    }

    /// <summary>Runs the command as the process's whole life: a SIGTERM or SIGINT stops the run, keeping what is made.</summary>
    /// <param name="aLibraries">The engine of the app's data folder.</param>
    /// <param name="aOptions">The options.</param>
    /// <param name="aLog">Where the line goes.</param>
    /// <returns>The exit code.</returns>
    public static int RunProcess(LibraryRouter aLibraries, EpisodeCommandOptions aOptions, TextWriter aLog)
    {
        using var vStop = new CancellationTokenSource();
        // Mac Catalyst's runtime refuses signal registration; then the stop is best effort, and the next night's start marks an unfinished run as stopped.
        var vSignals = new List<IDisposable>();
        foreach (var vSignal in new[] { PosixSignal.SIGTERM, PosixSignal.SIGINT })
        {
            try
            {
                vSignals.Add(PosixSignalRegistration.Create(vSignal, aContext => { aContext.Cancel = true; vStop.Cancel(); }));
            }
            catch (PlatformNotSupportedException)
            {
                // Not available here.
            }
        }

        void OnExit(object? aSender, EventArgs aArgs) => vStop.Cancel();
        AppDomain.CurrentDomain.ProcessExit += OnExit;
        try
        {
            return Task.Run(() => RunAsync(aLibraries, aOptions, AnotherAppProcessRunning, aLog, vStop.Token)).GetAwaiter().GetResult();
        }
        finally
        {
            AppDomain.CurrentDomain.ProcessExit -= OnExit;
            vSignals.ForEach(aSignal => aSignal.Dispose());
            aLibraries.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
