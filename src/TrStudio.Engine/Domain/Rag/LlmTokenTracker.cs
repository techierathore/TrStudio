using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Rag;

/// <summary>
/// Default <see cref="ILlmTokenTracker"/> (RAG-003/BRD-56). Accrues text-LLM token counts and cost
/// per user in-process for the current calendar month, UTC (no Redis — in-memory rollup) and FEEDS the spend rollup: any positive-cost
/// usage is recorded to the <see cref="SpendChannel.LlmText"/> channel via the shared
/// <see cref="ISpendLedger"/>, so text-LLM spend appears in the monthly-cap report alongside the
/// RunPod and closed-API channels.
/// </summary>
public class LlmTokenTracker : ILlmTokenTracker
{
    private readonly ISpendLedger objSpendLedger;
    private readonly ILogger<LlmTokenTracker> objLogger;
    private readonly ILlmUsageRepository? objUsageRepository;
    private readonly ConcurrentDictionary<string, UserUsage> objUsageByUser = new(StringComparer.Ordinal);

    /// <summary>
    /// Initialises the tracker.
    /// </summary>
    /// <param name="aSpendLedger">The shared spend ledger the LlmText channel feeds.</param>
    /// <param name="aLogger">Structured logger.</param>
    /// <param name="aUsageRepository">Where each call's usage is stored so the month's total survives a restart (optional).</param>
    public LlmTokenTracker(ISpendLedger aSpendLedger, ILogger<LlmTokenTracker> aLogger, ILlmUsageRepository? aUsageRepository = null)
    {
        objUsageRepository = aUsageRepository;
        objSpendLedger = aSpendLedger;
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public Task RecordUsageAsync(string aUserId, string aModelId, int aInputTokens, int aOutputTokens, decimal aCostUsd, Guid? aJobId, CancellationToken aCancellationToken = default)
        => RecordCoreAsync(aUserId, aModelId, aInputTokens, aOutputTokens, aCostUsd, aJobId, null, aCancellationToken);

    /// <inheritdoc />
    public Task RecordCallAsync(string aUserId, string aModelId, int aInputTokens, int aOutputTokens, decimal aCostUsd, LlmCallTiming? aTiming, CancellationToken aCancellationToken = default)
        => RecordCoreAsync(aUserId, aModelId, aInputTokens, aOutputTokens, aCostUsd, null, aTiming, aCancellationToken);

    private async Task RecordCoreAsync(string aUserId, string aModelId, int aInputTokens, int aOutputTokens, decimal aCostUsd, Guid? aJobId, LlmCallTiming? aTiming, CancellationToken aCancellationToken)
    {
        var vUserId = string.IsNullOrWhiteSpace(aUserId) ? "unknown" : aUserId;
        var vUsage = objUsageByUser.GetOrAdd(vUserId, _ => new UserUsage());
        lock (vUsage.Gate)
        {
            vUsage.RollOverIfNewMonth();
            vUsage.InputTokens += Math.Max(0, aInputTokens);
            vUsage.OutputTokens += Math.Max(0, aOutputTokens);
            vUsage.CostUsd += aCostUsd > 0m ? aCostUsd : 0m;
            vUsage.OperationCount += 1;
        }

        // REQ-UI-140: keep the call in the database so the month's total survives a restart.
        if (objUsageRepository is not null)
        {
            await objUsageRepository.AddCallAsync(vUserId, aModelId, Math.Max(0, aInputTokens), Math.Max(0, aOutputTokens), aCostUsd > 0m ? aCostUsd : 0m, DateTime.UtcNow, aTiming, aCancellationToken).ConfigureAwait(false);
        }

        // Feed the spend rollup — the ledger ignores zero/negative amounts, so free usage accrues
        // tokens without touching the cap.
        if (aCostUsd > 0m)
        {
            await objSpendLedger
                .RecordAsync(vUserId, aJobId ?? Guid.NewGuid(), aModelId, SpendChannel.LlmText, aCostUsd, aCancellationToken)
                .ConfigureAwait(false);
        }

        objLogger.LogInformation(
            "Accrued LLM usage for {UserId} on {Model}: in={In} out={Out} cost={Cost:0.####} USD (channel LlmText)",
            vUserId, aModelId, aInputTokens, aOutputTokens, aCostUsd);
    }

    /// <inheritdoc />
    public async Task<LlmUsageResponse> GetMonthUsageAsync(string aUserId, CancellationToken aCancellationToken = default)
    {
        if (objUsageRepository is null)
        {
            return GetUsage(aUserId);
        }

        var vUserId = string.IsNullOrWhiteSpace(aUserId) ? "unknown" : aUserId;
        var vNow = DateTime.UtcNow;
        var vMonthStart = new DateTime(vNow.Year, vNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var vSum = await objUsageRepository.SumSinceAsync(vUserId, vMonthStart, aCancellationToken).ConfigureAwait(false);
        vSum.EstimatedCostUsd = GetUsage(aUserId).EstimatedCostUsd;
        return vSum;
    }

    /// <inheritdoc />
    public LlmUsageResponse GetUsage(string aUserId)
    {
        var vUserId = string.IsNullOrWhiteSpace(aUserId) ? "unknown" : aUserId;
        if (!objUsageByUser.TryGetValue(vUserId, out var vUsage))
        {
            return new LlmUsageResponse();
        }

        lock (vUsage.Gate)
        {
            vUsage.RollOverIfNewMonth();
            return new LlmUsageResponse
            {
                InputTokens = vUsage.InputTokens,
                OutputTokens = vUsage.OutputTokens,
                EstimatedCostUsd = vUsage.CostUsd,
                OperationCount = vUsage.OperationCount
            };
        }
    }

    /// <summary>Mutable per-user in-memory accumulator.</summary>
    private sealed class UserUsage
    {
        public object Gate { get; } = new();

        /// <summary>The calendar month (UTC, yyyy*12+month) the counts belong to.</summary>
        public int Month { get; private set; } = CurrentMonth();

        public int InputTokens { get; set; }
        public int OutputTokens { get; set; }
        public decimal CostUsd { get; set; }
        public int OperationCount { get; set; }

        /// <summary>Zeroes the counts when a new calendar month (UTC) has begun, so the rollup is this month's.</summary>
        public void RollOverIfNewMonth()
        {
            var vNow = CurrentMonth();
            if (vNow == Month)
            {
                return;
            }

            Month = vNow;
            InputTokens = 0;
            OutputTokens = 0;
            CostUsd = 0m;
            OperationCount = 0;
        }

        private static int CurrentMonth() => (DateTime.UtcNow.Year * 12) + DateTime.UtcNow.Month;
    }
}
