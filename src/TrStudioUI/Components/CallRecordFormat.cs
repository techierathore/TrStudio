using System.Globalization;

namespace TrStudioUI.Components;

/// <summary>
/// Pure display rules for the record of a call (owner brief of 30 Nov 2026, BRD-269, BRD-270, BRD-272): price shown,
/// price paid, request sent, answer received, time taken, and the balance before and after. UI-only; no I/O.
/// </summary>
public static class CallRecordFormat
{
    /// <summary>The words for a provider that gives no balance.</summary>
    public const string NotGiven = "not given by the provider";

    /// <summary>"$0.18", four decimals below a cent; "—" for none.</summary>
    /// <param name="aAmount">The amount.</param>
    /// <returns>The text.</returns>
    public static string Money(decimal? aAmount)
    {
        if (aAmount is not { } vAmount)
        {
            return "—";
        }

        var vText = vAmount != 0m && Math.Abs(vAmount) < 0.01m
            ? vAmount.ToString("0.00##", CultureInfo.InvariantCulture)
            : vAmount.ToString("#,##0.00", CultureInfo.InvariantCulture);
        return "$" + vText;
    }

    /// <summary>The price shown before sending; "none shown" when the screen showed none.</summary>
    /// <param name="aAmount">The price.</param>
    /// <returns>The text.</returns>
    public static string PriceShown(decimal? aAmount) => aAmount is null ? "none shown" : Money(aAmount);

    /// <summary>A moment in this Mac's local time with seconds, e.g. "30 Nov 2026, 14:05:09".</summary>
    /// <param name="aUtc">The moment in UTC.</param>
    /// <returns>The text, or "—".</returns>
    public static string When(DateTime? aUtc)
        => aUtc is { } vUtc
            ? DateTime.SpecifyKind(vUtc, DateTimeKind.Utc).ToLocalTime().ToString("d MMM yyyy, HH:mm:ss", CultureInfo.InvariantCulture)
            : "—";

    /// <summary>A time taken: "3 min 12 s", "45.2 s" or "0.8 s".</summary>
    /// <param name="aMs">Milliseconds.</param>
    /// <returns>The text, or "—".</returns>
    public static string Taken(long? aMs)
    {
        if (aMs is not { } vMs)
        {
            return "—";
        }

        var vTime = TimeSpan.FromMilliseconds(vMs);
        if (vTime.TotalHours >= 1)
        {
            return $"{(int)vTime.TotalHours} h {vTime.Minutes:00} min {vTime.Seconds:00} s";
        }

        return vTime.TotalMinutes >= 1
            ? $"{vTime.Minutes} min {vTime.Seconds:00} s"
            : (vMs / 1000d).ToString("0.0", CultureInfo.InvariantCulture) + " s";
    }

    /// <summary>
    /// The balance line: "$126.14 → $124.84 (went down $1.30)" when both were read; "not given by the provider" when
    /// the provider gives none.
    /// </summary>
    /// <param name="aBefore">The balance before.</param>
    /// <param name="aAfter">The balance after.</param>
    /// <returns>The text.</returns>
    public static string Balance(decimal? aBefore, decimal? aAfter)
    {
        if (aBefore is null && aAfter is null)
        {
            return NotGiven;
        }

        if (aBefore is { } vBefore && aAfter is { } vAfter)
        {
            var vDrop = vBefore - vAfter;
            var vChange = vDrop == 0m ? "no change" : vDrop > 0m ? $"went down {Money(vDrop)}" : $"went up {Money(-vDrop)}";
            return $"{Money(vBefore)} → {Money(vAfter)} ({vChange})";
        }

        return $"{Money(aBefore)} → {Money(aAfter)}";
    }

    /// <summary>The difference beside the price paid: "balance went down $1.30", or null when the balance was not read.</summary>
    /// <param name="aBefore">The balance before.</param>
    /// <param name="aAfter">The balance after.</param>
    /// <returns>The words, or null.</returns>
    public static string? Difference(decimal? aBefore, decimal? aAfter)
        => aBefore is { } vBefore && aAfter is { } vAfter
            ? (vBefore - vAfter >= 0m ? $"balance went down {Money(vBefore - vAfter)}" : $"balance went up {Money(vAfter - vBefore)}")
            : null;
}
