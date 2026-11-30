using System.Globalization;

namespace TrStudioUI.Pages.Episodes;

/// <summary>
/// The Episodes screen's pure rules (BRD-259 to BRD-268), kept out of the Razor file so the unit tests can
/// check them: the button's words with the price, each call's state word and bar, lengths, sizes and the
/// files a picked folder holds.
/// </summary>
public static class EpisodeScreenRules
{
    /// <summary>The Make episode button: the price when known, and "Carry on" when finished calls are kept.</summary>
    /// <param name="aTotalUsd">The price still to pay, or null while unknown.</param>
    /// <param name="aKept">Calls already finished and kept.</param>
    /// <returns>The button's words.</returns>
    public static string MakeLabel(decimal? aTotalUsd, int aKept)
    {
        var vVerb = aKept > 0 ? "Carry on" : "Make episode";
        return aTotalUsd is { } vTotal ? $"{vVerb} — {Money(vTotal)}" : vVerb;
    }

    /// <summary>US dollars with two decimals.</summary>
    /// <param name="aUsd">The amount.</param>
    /// <returns>e.g. "$1.30".</returns>
    public static string Money(decimal aUsd) => "$" + aUsd.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>A length as m:ss.</summary>
    /// <param name="aSeconds">Seconds.</param>
    /// <returns>e.g. "8:05".</returns>
    public static string Length(double? aSeconds)
    {
        if (aSeconds is not { } vSeconds || vSeconds <= 0)
        {
            return "—";
        }

        var vWhole = (int)Math.Round(vSeconds);
        return $"{vWhole / 60}:{vWhole % 60:00}";
    }

    /// <summary>A file size in MB.</summary>
    /// <param name="aBytes">Bytes.</param>
    /// <returns>e.g. "42.3 MB".</returns>
    public static string FileSize(long? aBytes)
        => aBytes is { } vBytes and > 0 ? (vBytes / 1048576d).ToString("0.0", CultureInfo.InvariantCulture) + " MB" : "—";

    /// <summary>The word shown beside a call's bar.</summary>
    /// <param name="aState">The call's state.</param>
    /// <returns>Waiting, Making, Done, Left out.</returns>
    public static string TakeWord(string aState) => aState switch
    {
        "Running" => "Making",
        "Succeeded" => "Done",
        "Skipped" => "Left out",
        _ => "Waiting"
    };

    /// <summary>The bar's look for a call's state (the multi-shot bar classes).</summary>
    /// <param name="aState">The call's state.</param>
    /// <returns>A CSS class.</returns>
    public static string TakeBar(string aState) => aState switch
    {
        "Running" => "ms-bar-active",
        "Succeeded" => "ms-bar-success",
        "Skipped" => "ms-bar-danger",
        _ => "ms-bar-muted"
    };

    /// <summary>The bar's fill for a call's state.</summary>
    /// <param name="aState">The call's state.</param>
    /// <returns>0 to 100.</returns>
    public static int TakeFill(string aState) => aState switch
    {
        "Running" => 100,
        "Succeeded" => 100,
        "Skipped" => 100,
        _ => 0
    };

    /// <summary>The run's state in plain words.</summary>
    /// <param name="aState">The run's state.</param>
    /// <returns>The words.</returns>
    public static string RunWord(string aState) => aState switch
    {
        "Pending" => "Waiting to start",
        "Characters" => "Making the characters' pictures",
        "Running" => "Making the shots",
        "Joining" => "Joining the shots",
        "Succeeded" => "Done",
        "Stopped" => "Stopped — press Make episode to carry on",
        "Failed" => "Stopped — press Make episode to carry on",
        _ => aState
    };

    /// <summary>"Shots 1–3" or "Shot 4".</summary>
    /// <param name="aShots">The shot numbers.</param>
    /// <returns>The words.</returns>
    public static string Shots(IReadOnlyList<int>? aShots)
    {
        if (aShots is null || aShots.Count == 0)
        {
            return "Shots";
        }

        return aShots.Count == 1 ? $"Shot {aShots[0]}" : $"Shots {aShots[0]}–{aShots[^1]}";
    }

    /// <summary>Whether a picked file is a Lekhak episode file by its name (.json or .txt).</summary>
    /// <param name="aName">The file's name.</param>
    /// <returns>True for .json and .txt.</returns>
    public static bool IsScriptFile(string aName)
        => aName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || aName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);

    /// <summary>The output folder as the creator knows it: the app's Movies folder is the Mac's ~/Movies.</summary>
    /// <param name="aPath">The folder.</param>
    /// <returns>e.g. "~/Movies/TrStudio".</returns>
    public static string Folder(string aPath)
    {
        var vMatch = System.Text.RegularExpressions.Regex.Match(aPath ?? string.Empty, @"^.*/Containers/[^/]+/Data/Movies(/.*)?$");
        return vMatch.Success ? "~/Movies" + vMatch.Groups[1].Value : aPath ?? string.Empty;
    }

    /// <summary>A call's balance cell: "−$1.30" (how much it went down), or "not given" when the provider gives none (REQ-UI-169).</summary>
    /// <param name="aBefore">The balance before.</param>
    /// <param name="aAfter">The balance after.</param>
    /// <returns>The words.</returns>
    public static string BalanceCell(decimal? aBefore, decimal? aAfter)
    {
        if (aBefore is { } vBefore && aAfter is { } vAfter)
        {
            var vChange = vAfter - vBefore;
            return (vChange <= 0m ? "−$" : "+$") + Math.Abs(vChange).ToString("0.00", CultureInfo.InvariantCulture) + $" (left ${vAfter.ToString("#,##0.00", CultureInfo.InvariantCulture)})";
        }

        return aBefore is null && aAfter is null ? "not given" : "—";
    }

    /// <summary>A moment as this Mac's clock, "14:05:09"; "—" for none.</summary>
    /// <param name="aUtc">The moment in UTC.</param>
    /// <returns>The words.</returns>
    public static string Clock(DateTime? aUtc)
        => aUtc is { } vUtc ? DateTime.SpecifyKind(vUtc, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture) : "—";

    /// <summary>From the first request to the finished file, e.g. "2 h 13 min 05 s".</summary>
    /// <param name="aFirst">The first request.</param>
    /// <param name="aDone">The finished file.</param>
    /// <returns>The words.</returns>
    public static string Span(DateTime? aFirst, DateTime? aDone)
        => aFirst is { } vFirst && aDone is { } vDone ? TrStudioUI.Components.CallRecordFormat.Taken((long)(vDone - vFirst).TotalMilliseconds) : "—";

    /// <summary>A call's result in plain words.</summary>
    /// <param name="aOutcome">The outcome.</param>
    /// <returns>The words.</returns>
    public static string OutcomeWord(string? aOutcome) => aOutcome switch
    {
        "succeeded" => "Done",
        "failed" => "Failed",
        "blocked" => "Refused by a safety rule",
        "cancelled" => "Stopped",
        _ => "Working…"
    };

    /// <summary>The largest file read (a series of 150 shots is far below this).</summary>
    public const long MaxFileBytes = 4 * 1024 * 1024;
}
