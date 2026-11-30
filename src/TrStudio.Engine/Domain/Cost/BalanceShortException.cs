using System.Globalization;

namespace TrStudio.Engine.Domain.Cost;

/// <summary>
/// Thrown at submit when a call's price is above the provider's balance (owner brief of 30 Nov 2026, BRD-275):
/// nothing is sent. It is a kind of <see cref="SpendCapExceededException"/>, so every screen and the episode runner
/// that already stop at the money limit stop here too, with this plain message; Episodes pauses and carries on
/// when Make episode is pressed again.
/// </summary>
public sealed class BalanceShortException : SpendCapExceededException
{
    /// <summary>Initialises the exception.</summary>
    /// <param name="aProvider">The provider's name.</param>
    /// <param name="aPriceUsd">The call's price.</param>
    /// <param name="aBalanceUsd">The balance read just before.</param>
    public BalanceShortException(string aProvider, decimal aPriceUsd, decimal aBalanceUsd)
        : base(MessageFor(aProvider, aPriceUsd, aBalanceUsd))
    {
        PriceUsd = aPriceUsd;
        BalanceUsd = aBalanceUsd;
    }

    /// <summary>The call's price.</summary>
    public decimal PriceUsd { get; }

    /// <summary>The balance.</summary>
    public decimal BalanceUsd { get; }

    /// <summary>How much is missing.</summary>
    public decimal MissingUsd => PriceUsd - BalanceUsd;

    /// <summary>The plain message.</summary>
    /// <param name="aProvider">The provider.</param>
    /// <param name="aPriceUsd">The price.</param>
    /// <param name="aBalanceUsd">The balance.</param>
    /// <returns>The words.</returns>
    public static string MessageFor(string aProvider, decimal aPriceUsd, decimal aBalanceUsd)
        => string.Format(
            CultureInfo.InvariantCulture,
            "Not sent: this call costs {0:0.00} USD and your {1} balance is {2:0.00} USD, so {3:0.00} USD is missing. Add money to your {1} account, then press the button again.",
            aPriceUsd, aProvider, aBalanceUsd, aPriceUsd - aBalanceUsd);
}
