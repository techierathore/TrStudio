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

    /// <summary>Adds up one user's usage from a start time on (owner-filtered).</summary>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aSinceUtc">The start of the period (UTC).</param>
    /// <param name="aCancellationToken">Cancellation.</param>
    Task<LlmUsageResponse> SumSinceAsync(string aUserId, DateTime aSinceUtc, CancellationToken aCancellationToken = default);
}
