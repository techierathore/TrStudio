using System.Globalization;

namespace TrStudio.Models.Contracts;

/// <summary>
/// Jarvis, 24 Dec 2026: the fourth paid try planned the download at up to 900 MB/s, it came at about 120 MB/s, and the money limit stopped the
/// computer before any shot was sent. The line shown before Start counts minutes and dollars for one shot with the slowest download speed
/// seen so far, and says when the money limit is smaller than that cost, so such a try is never started.
/// </summary>
public static class RentedPlan
{
    /// <summary>Start until the rented computer's ComfyUI answers: 2.0 minutes on 24 Dec 2026.</summary>
    public const double StartMinutes = 2.0;

    /// <summary>Pressing Install video models, with the H3 node check.</summary>
    public const double InstallMinutes = 0.2;

    /// <summary>One shot, the longest seen (2 to 6.5 minutes).</summary>
    public const double ShotMinutes = 6.5;

    /// <summary>Stop, then Check account.</summary>
    public const double StopMinutes = 0.2;

    /// <summary>The minutes the files take at a speed: GB as the screen counts them (1 GB = 1000 MB).</summary>
    /// <param name="aGb">How many GB come.</param>
    /// <param name="aMbps">MB a second.</param>
    /// <returns>Minutes.</returns>
    public static double DownloadMinutes(double aGb, double aMbps) => aMbps <= 0 ? 0 : aGb * 1000 / aMbps / 60;

    /// <summary>The whole try in minutes: start, install, files, one shot, stop.</summary>
    /// <param name="aGb">How many GB come.</param>
    /// <param name="aMbps">The slowest speed seen, MB a second.</param>
    /// <returns>Minutes, rounded up to a tenth.</returns>
    public static double Minutes(double aGb, double aMbps)
        => Math.Ceiling((StartMinutes + InstallMinutes + DownloadMinutes(aGb, aMbps) + ShotMinutes + StopMinutes) * 10) / 10;

    /// <summary>What the try costs at a price, rounded up to a cent.</summary>
    /// <param name="aMinutes">The try's minutes.</param>
    /// <param name="aPricePerHour">Dollars an hour.</param>
    /// <returns>Dollars.</returns>
    public static decimal Cost(double aMinutes, decimal aPricePerHour) => Math.Ceiling((decimal)aMinutes * aPricePerHour / 60m * 100m) / 100m;

    /// <summary>True when a money limit is set and is smaller than the cost.</summary>
    /// <param name="aLimit">The limit; 0 is off.</param>
    /// <param name="aCost">The expected cost.</param>
    /// <returns>True when the try cannot finish inside the limit.</returns>
    public static bool OverLimit(decimal aLimit, decimal aCost) => aLimit > 0 && aLimit < aCost;

    /// <summary>The line before Start, step by step.</summary>
    /// <param name="aGb">How many GB come.</param>
    /// <param name="aMbps">The slowest speed seen.</param>
    /// <param name="aPricePerHour">Dollars an hour, or 0 when not known.</param>
    /// <returns>The line.</returns>
    public static string Line(double aGb, double aMbps, decimal aPricePerHour)
    {
        var vMinutes = Minutes(aGb, aMbps);
        var vSteps = string.Format(CultureInfo.InvariantCulture,
            "One shot, counted with the slowest download seen ({0:0} MB/s): Start {1:0.0} min + Install {2:0.0} min + {3:0.0} GB of files {4:0.0} min + the shot up to {5:0.0} min + Stop {6:0.0} min = about {7:0.0} minutes",
            aMbps, StartMinutes, InstallMinutes, aGb, DownloadMinutes(aGb, aMbps), ShotMinutes, StopMinutes, vMinutes);
        return aPricePerHour > 0
            ? vSteps + string.Format(CultureInfo.InvariantCulture, ", about ${0:0.00} at ${1:0.00} an hour.", Cost(vMinutes, aPricePerHour), aPricePerHour)
            : vSteps + ". The cost shows once a price is known.";
    }

    /// <summary>The plain warning when the money limit is smaller than the cost.</summary>
    /// <param name="aLimit">The limit.</param>
    /// <param name="aCost">The expected cost.</param>
    /// <returns>The line.</returns>
    public static string OverLimitLine(decimal aLimit, decimal aCost) => string.Format(CultureInfo.InvariantCulture,
        "The money limit (${0:0.00}) is smaller than this try's cost (${1:0.00}): the computer would be stopped before the clip is made. Start stays off until RunPod:MoneyLimitDollars in the settings file is at least ${1:0.00}.",
        aLimit, aCost);
}
