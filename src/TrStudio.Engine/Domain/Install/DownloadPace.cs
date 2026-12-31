using System.Globalization;

namespace TrStudio.Engine.Domain.Install;

/// <summary>
/// The true speed of one download on a rented computer (owner, 23 Dec 2026): the bytes that came in the last half minute, so a download
/// that stops shows 0 and not its last speed, and a plain line when it has been slower than 2 MB/s for two minutes.
/// </summary>
public sealed class DownloadPace
{
    /// <summary>The words every slow line starts with, so it can be told apart from other notes on the row.</summary>
    public const string SlowStart = "Slow download:";

    /// <summary>Slower than this is slow: 2 MB/s.</summary>
    public const double SlowBytesPerSecond = 2_000_000;

    /// <summary>The speed is the bytes of this last stretch of time.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private readonly Queue<(DateTime At, long Bytes)> objLooks = new();
    private readonly TimeSpan objSlowFor;
    private DateTime objLastFastAt;

    /// <summary>Starts the measure.</summary>
    /// <param name="aSlowFor">How long it must stay slow before the line shows (two minutes in the app).</param>
    public DownloadPace(TimeSpan aSlowFor) => objSlowFor = aSlowFor;

    /// <summary>The speed in bytes a second, or null until two looks are in.</summary>
    public double? BytesPerSecond { get; private set; }

    /// <summary>Adds one look at the size that has come so far.</summary>
    /// <param name="aAt">When.</param>
    /// <param name="aBytes">The bytes on the rented computer.</param>
    public void Add(DateTime aAt, long aBytes)
    {
        if (objLooks.Count == 0)
        {
            objLastFastAt = aAt;
        }
        else if (aBytes < objLooks.Last().Bytes)
        {
            // A part was thrown away and is coming again: measure from here.
            objLooks.Clear();
        }

        objLooks.Enqueue((aAt, aBytes));
        while (objLooks.Count > 2 && aAt - objLooks.ElementAt(1).At >= Window)
        {
            objLooks.Dequeue();
        }

        var vFirst = objLooks.Peek();
        var vSeconds = (aAt - vFirst.At).TotalSeconds;
        BytesPerSecond = vSeconds > 0 ? Math.Max(0, aBytes - vFirst.Bytes) / vSeconds : null;
        if (BytesPerSecond is null or >= SlowBytesPerSecond)
        {
            objLastFastAt = aAt;
        }
    }

    /// <summary>The one plain line when the download has been slow for the whole stretch, else null.</summary>
    /// <param name="aNow">Now.</param>
    /// <returns>The line, or null.</returns>
    public string? SlowLine(DateTime aNow)
        => BytesPerSecond is { } vSpeed && vSpeed < SlowBytesPerSecond && aNow - objLastFastAt >= objSlowFor
            ? $"{SlowStart} {Speed(vSpeed)} for over {objSlowFor.TotalMinutes.ToString("0.#", CultureInfo.InvariantCulture)} minutes. The rented computer is billed meanwhile: stop it on RunPod & Ops if it stays this slow."
            : null;

    /// <summary>A speed in plain words: one decimal under 10 MB/s, so 0.1 MB/s is not shown as 0.</summary>
    /// <param name="aBytesPerSecond">Bytes a second.</param>
    /// <returns>For example "0.1 MB/s".</returns>
    public static string Speed(double aBytesPerSecond)
    {
        var vMb = aBytesPerSecond / 1_000_000.0;
        return (vMb < 10 ? vMb.ToString("0.0", CultureInfo.InvariantCulture) : vMb.ToString("0", CultureInfo.InvariantCulture)) + " MB/s";
    }
}
