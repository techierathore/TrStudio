using TrStudio.Models.Contracts;

namespace TrStudio.Models.Services;

/// <summary>
/// Text-LLM token-budget tracking (RAG-003/BRD-56). Accrues token counts and cost per user for the
/// text-LLM channel and FEEDS the spend rollup: positive-cost usage is recorded to the
/// <c>LlmText</c> spend channel via the spend ledger so it appears in the monthly-cap report.
/// </summary>
public interface ILlmTokenTracker
{
    /// <summary>
    /// Accrues one text-LLM operation's usage for a user and, when billed, records it against the
    /// LlmText spend channel.
    /// </summary>
    /// <param name="aUserId">The AppManager user id the usage is attributed to.</param>
    /// <param name="aModelId">The model/provider the tokens were spent on.</param>
    /// <param name="aInputTokens">Prompt/input tokens.</param>
    /// <param name="aOutputTokens">Completion/output tokens.</param>
    /// <param name="aCostUsd">Estimated cost in USD (0 for free/local — accrues tokens but no spend).</param>
    /// <param name="aJobId">Optional correlating job id for the spend record's audit trail.</param>
    /// <param name="aCancellationToken">Token to cancel the operation.</param>
    /// <returns>A task completing when the usage is accrued (and any spend recorded).</returns>
    Task RecordUsageAsync(string aUserId, string aModelId, int aInputTokens, int aOutputTokens, decimal aCostUsd, Guid? aJobId, CancellationToken aCancellationToken = default);

    /// <summary>
    /// Accrues one chat call with its record: sent and received moments, price shown and the balance before and after
    /// (owner brief of 30 Nov 2026, BRD-269). Trackers that keep no record fall back to the plain overload.
    /// </summary>
    /// <param name="aUserId">The user.</param>
    /// <param name="aModelId">The model.</param>
    /// <param name="aInputTokens">Input tokens.</param>
    /// <param name="aOutputTokens">Output tokens.</param>
    /// <param name="aCostUsd">The price paid.</param>
    /// <param name="aTiming">The call's record, or null.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>A task.</returns>
    Task RecordCallAsync(string aUserId, string aModelId, int aInputTokens, int aOutputTokens, decimal aCostUsd, LlmCallTiming? aTiming, CancellationToken aCancellationToken = default)
        => RecordUsageAsync(aUserId, aModelId, aInputTokens, aOutputTokens, aCostUsd, null, aCancellationToken);

    /// <summary>
    /// Returns the per-user token-usage rollup for the current calendar month (UTC).
    /// </summary>
    /// <param name="aUserId">The AppManager user id.</param>
    /// <returns>The accrued token usage for the user (zeroed when none).</returns>
    LlmUsageResponse GetUsage(string aUserId);

    /// <summary>
    /// REQ-UI-140: the user's total for the current calendar month (UTC), read from the database so it
    /// survives a restart of the app. Falls back to <see cref="GetUsage"/> when no database is wired.
    /// </summary>
    /// <param name="aUserId">The AppManager user id.</param>
    /// <param name="aCancellationToken">Token to cancel the operation.</param>
    Task<LlmUsageResponse> GetMonthUsageAsync(string aUserId, CancellationToken aCancellationToken = default);
}
