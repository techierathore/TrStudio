namespace TrStudio.Models.Contracts;

/// <summary>
/// The record of one chat call beside its tokens (owner brief of 30 Nov 2026, BRD-269 and BRD-272): when the request
/// went, when the answer came, the price shown before sending (null when the screen shows none), and the provider's
/// balance in US dollars just before and just after (null when the provider gives none).
/// </summary>
/// <param name="RequestSentUtc">When the request was sent.</param>
/// <param name="AnswerReceivedUtc">When the answer came.</param>
/// <param name="PriceShownUsd">The price shown before sending, or null.</param>
/// <param name="BalanceBeforeUsd">The balance before, or null.</param>
/// <param name="BalanceAfterUsd">The balance after, or null.</param>
public sealed record LlmCallTiming(DateTime RequestSentUtc, DateTime AnswerReceivedUtc, decimal? PriceShownUsd, decimal? BalanceBeforeUsd, decimal? BalanceAfterUsd)
{
    /// <summary>The time taken in milliseconds.</summary>
    public long DurationMs => (long)Math.Max(0, (AnswerReceivedUtc - RequestSentUtc).TotalMilliseconds);
}
