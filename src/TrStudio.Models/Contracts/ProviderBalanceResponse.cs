using System.Globalization;

namespace TrStudio.Models.Contracts;

/// <summary>
/// A provider's balance as TrStudio read it (owner brief of 30 Nov 2026, BRD-272 to BRD-275). A provider that gives
/// none says "not given by the provider", never a zero.
/// </summary>
public sealed class ProviderBalanceResponse
{
    /// <summary>The words shown when a provider gives no balance.</summary>
    public const string NotGivenText = "not given by the provider";

    /// <summary>The provider's name.</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Whether the provider gives a balance at all.</summary>
    public bool Given { get; set; }

    /// <summary>The balance in US dollars, or null when not given or not readable now.</summary>
    public decimal? AmountUsd { get; set; }

    /// <summary>What the balance is made of, e.g. "USD 5.00 · bundled credits 121.14 · DIEM 0.00".</summary>
    public string? Parts { get; set; }

    /// <summary>Why a given balance could not be read now (not connected, no answer), or null.</summary>
    public string? Problem { get; set; }

    /// <summary>When it was read.</summary>
    public DateTime ReadUtc { get; set; }

    /// <summary>A provider that gives no balance.</summary>
    /// <param name="aProvider">The provider's name.</param>
    /// <returns>The answer.</returns>
    public static ProviderBalanceResponse NotGiven(string aProvider) => new() { Provider = aProvider, Given = false, ReadUtc = DateTime.UtcNow };

    /// <summary>The one line a screen shows, e.g. "Venice balance: 126.14 USD" or "Balance: not given by the provider".</summary>
    /// <returns>The line.</returns>
    public string Label()
    {
        var vName = string.IsNullOrWhiteSpace(Provider) ? "Provider" : Provider;
        if (!Given)
        {
            return $"{vName} balance: {NotGivenText}";
        }

        if (AmountUsd is { } vAmount)
        {
            return $"{vName} balance: {Money(vAmount)} USD";
        }

        return $"{vName} balance: {Problem ?? "could not be read just now"}";
    }

    /// <summary>Two decimals, four below a cent.</summary>
    /// <param name="aAmount">The amount.</param>
    /// <returns>The text.</returns>
    public static string Money(decimal aAmount)
        => aAmount != 0m && Math.Abs(aAmount) < 0.01m
            ? aAmount.ToString("0.00##", CultureInfo.InvariantCulture)
            : aAmount.ToString("#,##0.00", CultureInfo.InvariantCulture);
}
