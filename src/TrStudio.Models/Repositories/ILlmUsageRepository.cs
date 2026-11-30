using TrStudio.Models.Contracts;

namespace TrStudio.Models.Repositories;

/// <summary>Stores each text-chat call's token use so the month's total survives a restart (REQ-UI-140).</summary>
public interface ILlmUsageRepository
{
    /// <summary>Adds one call's usage for a user.</summary>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aModelId">The model used.</param>
    /// <param name="aInputTokens">Input tokens.</param>
    /// <param name="aOutputTokens">Output tokens.</param>
    /// <param name="aCostUsd">Estimated cost in USD.</param>
    /// <param name="aCreatedUtc">When it happened (UTC).</param>
    /// <param name="aCancellationToken">Cancellation.</param>
    Task AddAsync(string aUserId, string aModelId, int aInputTokens, int aOutputTokens, decimal aCostUsd, DateTime aCreatedUtc, CancellationToken aCancellationToken = default);

    /// <summary>Stores one chat call with its record (BRD-269); stores without it when the store keeps none.</summary>
    /// <param name="aUserId">The user.</param>
    /// <param name="aModelId">The model.</param>
    /// <param name="aInputTokens">Input tokens.</param>
    /// <param name="aOutputTokens">Output tokens.</param>
    /// <param name="aCostUsd">The price paid.</param>
    /// <param name="aCreatedUtc">When.</param>
    /// <param name="aTiming">The call's record, or null.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>A task.</returns>
    Task AddCallAsync(string aUserId, string aModelId, int aInputTokens, int aOutputTokens, decimal aCostUsd, DateTime aCreatedUtc, LlmCallTiming? aTiming, CancellationToken aCancellationToken = default)
        => AddAsync(aUserId, aModelId, aInputTokens, aOutputTokens, aCostUsd, aCreatedUtc, aCancellationToken);

    /// <summary>Adds up one user's usage from a start time on (owner-filtered).</summary>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aSinceUtc">The start of the period (UTC).</param>
    /// <param name="aCancellationToken">Cancellation.</param>
    Task<LlmUsageResponse> SumSinceAsync(string aUserId, DateTime aSinceUtc, CancellationToken aCancellationToken = default);
}
