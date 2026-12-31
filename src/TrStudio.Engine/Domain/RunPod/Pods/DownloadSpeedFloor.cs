using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace TrStudio.Engine.Domain.RunPod.Pods;

/// <summary>
/// Jarvis, 24 Dec 2026: the slowest download speed seen on a rented computer, in MB a second, which the plan before Start counts with.
/// It is kept in the settings file (<see cref="Key"/>; 120 MB/s, seen on 24 Dec, when not set). While the app runs, a slower total speed on
/// the rented computer lowers it; the app cannot write its own built-in settings file, so a lower number seen is put there by hand.
/// </summary>
public sealed class DownloadSpeedFloor
{
    /// <summary>The settings line.</summary>
    public const string Key = "RunPod:SlowestDownloadMBps";

    /// <summary>The slowest speed seen so far when the settings file does not set one (24 Dec 2026, about 120 MB/s).</summary>
    public const double DefaultMbps = 120;

    /// <summary>Creates it from the settings.</summary>
    /// <param name="aConfiguration">The app's settings, or null.</param>
    public DownloadSpeedFloor(IConfiguration? aConfiguration = null)
        => Mbps = double.TryParse(aConfiguration?[Key], NumberStyles.Number, CultureInfo.InvariantCulture, out var vSet) && vSet > 0 ? vSet : DefaultMbps;

    /// <summary>The slowest speed seen so far, MB a second.</summary>
    public double Mbps { get; private set; }

    /// <summary>A total speed seen while files came; a slower one becomes the floor.</summary>
    /// <param name="aMbps">MB a second, all files together.</param>
    public void Seen(double aMbps)
    {
        if (aMbps > 0 && aMbps < Mbps)
        {
            Mbps = aMbps;
        }
    }
}
