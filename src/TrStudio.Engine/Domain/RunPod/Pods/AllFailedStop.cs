using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace TrStudio.Engine.Domain.RunPod.Pods;

/// <summary>
/// Jarvis, 23 Dec 2026: every file of Install video models failed and the rented computer stood idle, still billed, for nine minutes.
/// When every file of an install has failed, the rented computer is stopped by itself after a number of seconds (<see cref="SecondsKey"/>
/// in the settings file, 60 when it is not set), unless the owner presses Keep running. A new install or a Resume starts afresh.
/// </summary>
public sealed class AllFailedStop
{
    /// <summary>The settings line that sets the seconds.</summary>
    public const string SecondsKey = "RunPod:AllFailedStopSeconds";

    /// <summary>The seconds when the settings file does not set them.</summary>
    public const int DefaultSeconds = 60;

    /// <summary>What the stop notes on the computer.</summary>
    public const string StopNote = "Stopped by itself: every video model file failed.";

    private readonly RunPodComputerService objComputers;
    private readonly object objLock = new();
    private CancellationTokenSource? objPending;

    /// <summary>Creates the stop.</summary>
    /// <param name="aComputers">The rented computer.</param>
    /// <param name="aConfiguration">The app's settings, or null.</param>
    public AllFailedStop(RunPodComputerService aComputers, IConfiguration? aConfiguration = null)
    {
        objComputers = aComputers;
        Seconds = int.TryParse(aConfiguration?[SecondsKey], NumberStyles.Integer, CultureInfo.InvariantCulture, out var vSet) && vSet >= 0 ? vSet : DefaultSeconds;
    }

    /// <summary>The seconds between every file failing and the stop.</summary>
    public int Seconds { get; init; }

    /// <summary>The clock.</summary>
    public Func<DateTime> UtcNow { get; init; } = () => DateTime.UtcNow;

    /// <summary>When the computer will be stopped, or null when no stop waits.</summary>
    public DateTime? StopsAtUtc { get; private set; }

    /// <summary>True when the owner pressed Keep running for this install.</summary>
    public bool Kept { get; private set; }

    /// <summary>The waiting stop, for tests.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    /// <summary>Every file of the install failed: the stop starts counting, unless Keep running was pressed or it already counts.</summary>
    public void AllFailed()
    {
        lock (objLock)
        {
            if (Kept || objPending is not null)
            {
                return;
            }

            objPending = new CancellationTokenSource();
            StopsAtUtc = UtcNow().AddSeconds(Seconds);
            Pending = StopLaterAsync(objPending.Token);
        }
    }

    /// <summary>The owner pressed Keep running: no stop for this install.</summary>
    public void KeepRunning()
    {
        lock (objLock)
        {
            Cancel();
            Kept = true;
        }
    }

    /// <summary>A new install or a Resume: whatever waited is dropped.</summary>
    public void Reset()
    {
        lock (objLock)
        {
            Cancel();
            Kept = false;
        }
    }

    private void Cancel()
    {
        objPending?.Cancel();
        objPending = null;
        StopsAtUtc = null;
    }

    private async Task StopLaterAsync(CancellationToken aCancellationToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(Seconds), aCancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        lock (objLock)
        {
            if (aCancellationToken.IsCancellationRequested)
            {
                return;
            }

            objPending = null;
            StopsAtUtc = null;
        }

        await objComputers.StopAsync(StopNote, CancellationToken.None).ConfigureAwait(false);
    }
}
