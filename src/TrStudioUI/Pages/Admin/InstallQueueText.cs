using System.Globalization;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;

namespace TrStudioUI.Pages.Admin;

/// <summary>
/// The words of the install queue on Model Library (owner, 23 Dec 2026): the true size and the true speed of each file. A file that
/// waits says "Waiting", never the numbers of an earlier install ("1.2 / 1.2 GB · 100%" once looked finished before it started).
/// </summary>
public static class InstallQueueText
{
    /// <summary>The size line of one queue row.</summary>
    /// <param name="aItem">The install row.</param>
    /// <returns>For example "0.1 / 15.7 GB · 1% · 0.1 MB/s".</returns>
    public static string Size(ModelInstallItem aItem)
    {
        var vState = aItem.State.ToLowerInvariant();
        var vSpeed = aItem.SpeedBytesPerSec is { } vBytesPerSecond ? " · " + Speed(vBytesPerSecond) : string.Empty;
        return vState switch
        {
            "completed" => Gb(aItem.TotalBytes ?? aItem.DownloadedBytes),
            "queued" => aItem.TotalBytes is > 0 ? $"Waiting · {Gb(aItem.TotalBytes.Value)}" : "Waiting",
            "paused" or "failed" when aItem.TotalBytes is > 0 => $"{GbNumber(aItem.DownloadedBytes)} / {Gb(aItem.TotalBytes.Value)} · resumable",
            _ when aItem.TotalBytes is > 0 => $"{GbNumber(aItem.DownloadedBytes)} / {Gb(aItem.TotalBytes.Value)} · {Percent(aItem):0}%{vSpeed}",
            _ => $"{aItem.DownloadedBytes / 1_000_000.0:N1} MB{vSpeed}"
        };
    }

    /// <summary>How far the file is, 0 for a file that waits.</summary>
    /// <param name="aItem">The install row.</param>
    /// <returns>0 to 100.</returns>
    public static double Percent(ModelInstallItem aItem)
        => aItem.State.Equals("queued", StringComparison.OrdinalIgnoreCase) || aItem.TotalBytes is not > 0
            ? 0
            : Math.Min(100, aItem.DownloadedBytes / (double)aItem.TotalBytes.Value * 100.0);

    /// <summary>A speed: one decimal under 10 MB/s, so 0.1 MB/s is not shown as 0.</summary>
    /// <param name="aBytesPerSecond">Bytes a second.</param>
    /// <returns>For example "0.1 MB/s".</returns>
    public static string Speed(double aBytesPerSecond)
    {
        var vMb = aBytesPerSecond / 1_000_000.0;
        return vMb.ToString(vMb < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " MB/s";
    }

    /// <summary>
    /// The cost line kept in sight beside the queue while the rented computer runs, or null when none runs. It follows the real running
    /// time: RunPod is asked every 15 seconds, and the seconds since then are added (Jarvis, 23 Dec 2026: "ran 0:01 · $0.052" stood still
    /// for nine minutes while the computer cost money).
    /// </summary>
    /// <param name="aComputer">The rented computer.</param>
    /// <param name="aSinceRead">The time since the computer was read; zero when it was read just now.</param>
    /// <returns>For example "Rented computer · $2.69 an hour · ran 0:14 · $0.638 so far".</returns>
    public static string? Cost(RunPodComputerView? aComputer, TimeSpan aSinceRead = default)
    {
        if (aComputer is null || aComputer.State == "Stopped")
        {
            return null;
        }

        // Never more than a minute is added: a computer not read for longer shows what was last read, not a guess.
        var vExtra = aSinceRead <= TimeSpan.Zero ? TimeSpan.Zero : aSinceRead > TimeSpan.FromMinutes(1) ? TimeSpan.FromMinutes(1) : aSinceRead;
        var vRan = aComputer.RanSeconds + (long)vExtra.TotalSeconds;
        var vCost = aComputer.CostSoFar + aComputer.PricePerHour * (decimal)vExtra.TotalHours;
        return $"Rented computer · {Money(aComputer.PricePerHour)} an hour · ran {vRan / 3600}:{vRan / 60 % 60:00} · {Money(vCost)} so far";
    }

    /// <summary>The queue's heading badge: how many files are going on, and how many failed when any did.</summary>
    /// <param name="aActive">Files downloading, waiting or paused.</param>
    /// <param name="aFailed">Files that failed.</param>
    /// <returns>For example "0 active · 11 failed".</returns>
    public static string Heading(int aActive, int aFailed) => aFailed > 0 ? $"{aActive} active · {aFailed} failed" : $"{aActive} active";

    /// <summary>
    /// The one plain line at the top of the queue when every video model file has failed while the rented computer still runs, or null.
    /// </summary>
    /// <param name="aVideoFiles">The video model files in the queue.</param>
    /// <param name="aFailed">How many of them failed.</param>
    /// <param name="aComputer">The rented computer.</param>
    /// <param name="aSecondsLeft">Seconds until it stops by itself, or null when no stop waits.</param>
    /// <param name="aKept">True when the owner pressed Keep running.</param>
    /// <returns>The line, or null.</returns>
    public static string? AllFailed(int aVideoFiles, int aFailed, RunPodComputerView? aComputer, int? aSecondsLeft, bool aKept)
    {
        if (aVideoFiles == 0 || aFailed < aVideoFiles || aComputer is null || aComputer.State == "Stopped")
        {
            return null;
        }

        var vStart = $"Every file failed ({aFailed} of {aVideoFiles}), and the rented computer still costs {Money(aComputer.PricePerHour)} an hour.";
        return aKept ? vStart + " It keeps running until you press Stop."
            : aSecondsLeft is { } vLeft ? vStart + $" It stops by itself in {Math.Max(0, vLeft)} s."
            : vStart + " Press Stop.";
    }

    private static string Money(decimal aAmount) => "$" + aAmount.ToString(aAmount < 1m && aAmount != 0m ? "0.000" : "0.00", CultureInfo.InvariantCulture);

    private static string GbNumber(long aBytes) => (aBytes / 1_000_000_000.0).ToString("0.0", CultureInfo.InvariantCulture);

    private static string Gb(long aBytes) => aBytes >= 1_000_000_000
        ? (aBytes / 1_000_000_000.0).ToString("0.0", CultureInfo.InvariantCulture) + " GB"
        : (aBytes / 1_000_000.0).ToString("0", CultureInfo.InvariantCulture) + " MB";
}
