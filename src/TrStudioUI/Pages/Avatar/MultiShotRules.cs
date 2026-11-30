using System.Globalization;

namespace TrStudioUI.Pages.Avatar;

/// <summary>How a shot's row looks: its words, the bar fill, whether the bar moves and its colour.</summary>
/// <param name="Label">Waiting, Making, Done or Failed.</param>
/// <param name="Percent">How full the bar is (0 for waiting, 100 for done and failed).</param>
/// <param name="Moving">True while the shot is being made, so the bar animates.</param>
/// <param name="Tone">The colour word: muted, active, success or danger (the CSS class suffix).</param>
public sealed record ShotRow(string Label, int Percent, bool Moving, string Tone);

/// <summary>One choice in the Quality list.</summary>
/// <param name="Value">The resolution sent to the job, e.g. 480p.</param>
/// <param name="Label">What the creator reads: the resolution and, once known, the price of the whole multi-shot.</param>
public sealed record QualityOption(string Value, string Label);

/// <summary>
/// Pure rules of the Multi-shot tab (REQ-UI-154, REQ-FN-134): the per-shot rows, the quality list with a
/// price on every choice, and the size / length / file-size words beside the joined video. Kept free of
/// Razor so it is unit-tested.
/// </summary>
public static class MultiShotRules
{
    /// <summary>The qualities offered, lowest first.</summary>
    public static readonly string[] Qualities = { "480p", "720p", "1080p" };

    /// <summary>Maps a stored shot state to its row.</summary>
    /// <param name="aState">Pending, Running, Succeeded or Failed.</param>
    public static ShotRow RowFor(string? aState) => aState switch
    {
        "Running" => new ShotRow("Making", 60, true, "active"),
        "Succeeded" => new ShotRow("Done", 100, false, "success"),
        "Failed" => new ShotRow("Failed", 100, false, "danger"),
        _ => new ShotRow("Waiting", 0, false, "muted"),
    };

    /// <summary>Builds the Quality list; a price is added to every choice that has one.</summary>
    /// <param name="aPrices">The price of the whole multi-shot at each quality, by resolution; may be empty.</param>
    public static IReadOnlyList<QualityOption> QualityOptions(IReadOnlyDictionary<string, decimal> aPrices) =>
        Qualities
            .Select(aQuality => new QualityOption(
                aQuality,
                aPrices.TryGetValue(aQuality, out var vPrice) ? $"{aQuality} — {Money(vPrice)}" : aQuality))
            .ToList();

    /// <summary>Formats dollars the way the page shows them.</summary>
    /// <param name="aValue">The amount.</param>
    public static string Money(decimal aValue) => aValue.ToString("C2", CultureInfo.GetCultureInfo("en-US"));

    /// <summary>The picture size in pixels, e.g. "480 × 270 px"; a plain "not known" when it was not stored.</summary>
    /// <param name="aWidth">Width in pixels.</param>
    /// <param name="aHeight">Height in pixels.</param>
    public static string SizeText(int? aWidth, int? aHeight) =>
        aWidth is > 0 && aHeight is > 0 ? $"{aWidth} × {aHeight} px" : "not known";

    /// <summary>The length as minutes and seconds, e.g. "0:12".</summary>
    /// <param name="aSeconds">The length in seconds; null when not known.</param>
    public static string LengthText(double? aSeconds)
    {
        if (aSeconds is not > 0)
        {
            return "not known";
        }

        var vWhole = (int)Math.Round(aSeconds.Value);
        return $"{vWhole / 60}:{vWhole % 60:00}";
    }

    /// <summary>The file size in megabytes, e.g. "1.4 MB".</summary>
    /// <param name="aBytes">The size in bytes; null when the file is not on this computer.</param>
    public static string FileSizeText(long? aBytes) =>
        aBytes is > 0 ? (aBytes.Value / 1024d / 1024d).ToString("0.0", CultureInfo.InvariantCulture) + " MB" : "not known";

    /// <summary>The length to show: the stored one, or the sum of the shots' lengths when none was stored.</summary>
    /// <param name="aStored">The length the joiner stored, if any.</param>
    /// <param name="aShotLength">The chosen length of each shot, e.g. "5s".</param>
    /// <param name="aShotCount">How many shots were joined.</param>
    public static double? LengthOrEstimate(double? aStored, string aShotLength, int aShotCount)
    {
        if (aStored is > 0)
        {
            return aStored;
        }

        var vDigits = new string(aShotLength.TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(vDigits, out var vSeconds) && vSeconds > 0 && aShotCount > 0 ? vSeconds * aShotCount : null;
    }
}
