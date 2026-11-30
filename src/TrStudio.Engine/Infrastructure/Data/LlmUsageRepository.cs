using Dapper;
using TrStudio.Models.Contracts;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Infrastructure.Data;

/// <summary>Dapper-backed <see cref="ILlmUsageRepository"/> over the <c>"LlmUsage"</c> table (script 1760).</summary>
public class LlmUsageRepository : ILlmUsageRepository
{
    private readonly IDbConnectionFactory objConnectionFactory;

    /// <summary>Creates the repository.</summary>
    /// <param name="aConnectionFactory">The connection factory.</param>
    public LlmUsageRepository(IDbConnectionFactory aConnectionFactory) => objConnectionFactory = aConnectionFactory;

    /// <inheritdoc />
    public async Task AddAsync(string aUserId, string aModelId, int aInputTokens, int aOutputTokens, decimal aCostUsd, DateTime aCreatedUtc, CancellationToken aCancellationToken = default)
    {
        const string Sql = """
            INSERT INTO "LlmUsage" ("UsageId", "UserId", "ModelId", "InputTokens", "OutputTokens", "CostUsd", "CreatedUtc")
            VALUES (@aUsageId, @aUserId, @aModelId, @aInputTokens, @aOutputTokens, @aCostUsd, @aCreatedUtc)
            """;

        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(
            Sql,
            new { aUsageId = Guid.NewGuid().ToString("N"), aUserId, aModelId, aInputTokens, aOutputTokens, aCostUsd, aCreatedUtc },
            cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task AddCallAsync(string aUserId, string aModelId, int aInputTokens, int aOutputTokens, decimal aCostUsd, DateTime aCreatedUtc, LlmCallTiming? aTiming, CancellationToken aCancellationToken = default)
    {
        const string Sql = """
            INSERT INTO "LlmUsage" ("UsageId", "UserId", "ModelId", "InputTokens", "OutputTokens", "CostUsd", "CreatedUtc",
                                    "PriceShownUsd", "RequestSentUtc", "AnswerReceivedUtc", "DurationMs", "BalanceBeforeUsd", "BalanceAfterUsd")
            VALUES (@aUsageId, @aUserId, @aModelId, @aInputTokens, @aOutputTokens, @aCostUsd, @aCreatedUtc,
                    @aPriceShown, @aSent, @aReceived, @aDurationMs, @aBefore, @aAfter)
            """;

        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(
            Sql,
            new
            {
                aUsageId = Guid.NewGuid().ToString("N"), aUserId, aModelId, aInputTokens, aOutputTokens, aCostUsd, aCreatedUtc,
                aPriceShown = aTiming?.PriceShownUsd, aSent = aTiming?.RequestSentUtc, aReceived = aTiming?.AnswerReceivedUtc,
                aDurationMs = aTiming?.DurationMs, aBefore = aTiming?.BalanceBeforeUsd, aAfter = aTiming?.BalanceAfterUsd
            },
            cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<LlmUsageResponse> SumSinceAsync(string aUserId, DateTime aSinceUtc, CancellationToken aCancellationToken = default)
    {
        const string Sql = """
            SELECT COALESCE(SUM("InputTokens"), 0) AS "InputTokens",
                   COALESCE(SUM("OutputTokens"), 0) AS "OutputTokens",
                   COUNT(*) AS "OperationCount"
            FROM "LlmUsage"
            WHERE "UserId" = @aUserId AND "CreatedUtc" >= @aSinceUtc
            """;

        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        var vRow = await vConnection.QuerySingleAsync<SumRow>(
            new CommandDefinition(Sql, new { aUserId, aSinceUtc }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        return new LlmUsageResponse { InputTokens = vRow.InputTokens, OutputTokens = vRow.OutputTokens, OperationCount = vRow.OperationCount };
    }

    private sealed class SumRow
    {
        public int InputTokens { get; set; }
        public int OutputTokens { get; set; }
        public int OperationCount { get; set; }
    }
}
