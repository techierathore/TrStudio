using Dapper;
using TrStudio.Engine.Infrastructure.Data;

namespace TrStudio.Engine.Domain.Compare;

/// <summary>One kept comparison (script 1770).</summary>
public sealed class ComparisonRow
{
    /// <summary>The comparison.</summary>
    public Guid ComparisonId { get; set; }

    /// <summary>The owner.</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>pictures or video.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The prompt.</summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>The total confirmed.</summary>
    public decimal TotalUsd { get; set; }

    /// <summary>True once every result was rated.</summary>
    public bool Revealed { get; set; }

    /// <summary>When it was made.</summary>
    public DateTime CreatedUtc { get; set; }
}

/// <summary>One kept result slot (script 1770).</summary>
public sealed class ComparisonSlotRow
{
    /// <summary>The comparison.</summary>
    public Guid ComparisonId { get; set; }

    /// <summary>A to D.</summary>
    public string Slot { get; set; } = string.Empty;

    /// <summary>The registry id.</summary>
    public string ModelId { get; set; } = string.Empty;

    /// <summary>The model's name.</summary>
    public string ModelName { get; set; } = string.Empty;

    /// <summary>The job.</summary>
    public Guid? JobId { get; set; }

    /// <summary>The made picture or clip.</summary>
    public Guid? AssetId { get; set; }

    /// <summary>Running, Done or Failed.</summary>
    public string State { get; set; } = "Running";

    /// <summary>The reason when it failed.</summary>
    public string? FailureMessage { get; set; }

    /// <summary>1 to 5.</summary>
    public int? Rating { get; set; }

    /// <summary>The price.</summary>
    public decimal? PriceUsd { get; set; }

    /// <summary>Job start to finish.</summary>
    public long? DurationMs { get; set; }

    /// <summary>When the job was sent.</summary>
    public DateTime StartedUtc { get; set; }

    /// <summary>When it was first seen finished.</summary>
    public DateTime? FinishedUtc { get; set; }
}

/// <summary>Dapper-backed keeping of comparisons. Every read and write carries the owner (REQ-FN-121, BRD-81).</summary>
public partial class ComparisonStore
{
    private readonly IDbConnectionFactory objConnectionFactory;

    /// <summary>Creates the store.</summary>
    /// <param name="aConnectionFactory">The connection factory.</param>
    public ComparisonStore(IDbConnectionFactory aConnectionFactory) => objConnectionFactory = aConnectionFactory;

    /// <summary>Keeps a new comparison with its slots.</summary>
    /// <param name="aRow">The comparison.</param>
    /// <param name="aSlots">The slots.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task InsertAsync(ComparisonRow aRow, IReadOnlyList<ComparisonSlotRow> aSlots, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO \"ModelComparison\" (\"ComparisonId\", \"UserId\", \"Kind\", \"Prompt\", \"TotalUsd\", \"Revealed\", \"CreatedUtc\") " +
            "VALUES (@ComparisonId, @UserId, @Kind, @Prompt, @TotalUsd, 0, @CreatedUtc)",
            aRow, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        foreach (var vSlot in aSlots)
        {
            await vConnection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO \"ModelComparisonSlot\" (\"ComparisonId\", \"Slot\", \"ModelId\", \"ModelName\", \"JobId\", \"AssetId\", \"State\", \"FailureMessage\", \"Rating\", \"PriceUsd\", \"DurationMs\", \"StartedUtc\", \"FinishedUtc\") " +
                "VALUES (@ComparisonId, @Slot, @ModelId, @ModelName, @JobId, @AssetId, @State, @FailureMessage, @Rating, @PriceUsd, @DurationMs, @StartedUtc, @FinishedUtc)",
                vSlot, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        }
    }

    /// <summary>One comparison of this user, or null.</summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<ComparisonRow?> GetAsync(Guid aComparisonId, string aUserId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.QuerySingleOrDefaultAsync<ComparisonRow>(new CommandDefinition(
            "SELECT * FROM \"ModelComparison\" WHERE \"ComparisonId\" = @aComparisonId AND \"UserId\" = @aUserId",
            new { aComparisonId, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <summary>The slots of a comparison, A first.</summary>
    /// <param name="aComparisonId">The comparison (already checked as the user's).</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<List<ComparisonSlotRow>> SlotsAsync(Guid aComparisonId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return (await vConnection.QueryAsync<ComparisonSlotRow>(new CommandDefinition(
            "SELECT * FROM \"ModelComparisonSlot\" WHERE \"ComparisonId\" = @aComparisonId ORDER BY \"Slot\"",
            new { aComparisonId }, cancellationToken: aCancellationToken)).ConfigureAwait(false)).ToList();
    }

    /// <summary>Keeps the state of one slot.</summary>
    /// <param name="aSlot">The slot with its new values.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task UpdateSlotAsync(ComparisonSlotRow aSlot, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(
            "UPDATE \"ModelComparisonSlot\" SET \"JobId\" = @JobId, \"AssetId\" = @AssetId, \"State\" = @State, \"FailureMessage\" = @FailureMessage, " +
            "\"Rating\" = @Rating, \"PriceUsd\" = @PriceUsd, \"DurationMs\" = @DurationMs, \"FinishedUtc\" = @FinishedUtc " +
            "WHERE \"ComparisonId\" = @ComparisonId AND \"Slot\" = @Slot",
            aSlot, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <summary>Marks a comparison revealed.</summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task SetRevealedAsync(Guid aComparisonId, string aUserId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(
            "UPDATE \"ModelComparison\" SET \"Revealed\" = 1 WHERE \"ComparisonId\" = @aComparisonId AND \"UserId\" = @aUserId",
            new { aComparisonId, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <summary>This user's comparisons of a kind, newest first.</summary>
    /// <param name="aKind">pictures or video.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<List<ComparisonRow>> ListAsync(string aKind, string aUserId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return (await vConnection.QueryAsync<ComparisonRow>(new CommandDefinition(
            "SELECT * FROM \"ModelComparison\" WHERE \"UserId\" = @aUserId AND \"Kind\" = @aKind ORDER BY \"CreatedUtc\" DESC LIMIT 50",
            new { aUserId, aKind }, cancellationToken: aCancellationToken)).ConfigureAwait(false)).ToList();
    }

    /// <summary>Removes one of this user's comparisons and its slots (REQ-FN-136). False when it is not theirs.</summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<bool> DeleteAsync(Guid aComparisonId, string aUserId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        if (await vConnection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM \"ModelComparison\" WHERE \"ComparisonId\" = @aComparisonId AND \"UserId\" = @aUserId",
            new { aComparisonId, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false) == 0)
        {
            return false;
        }

        await vConnection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM \"ModelComparisonSlot\" WHERE \"ComparisonId\" = @aComparisonId",
            new { aComparisonId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM \"ModelComparison\" WHERE \"ComparisonId\" = @aComparisonId AND \"UserId\" = @aUserId",
            new { aComparisonId, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        return true;
    }

    /// <summary>How many slots of this user's comparisons show an asset, leaving one comparison out (REQ-FN-136).</summary>
    /// <param name="aAssetId">The asset.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aExceptComparisonId">A comparison not to count (the one being deleted), or null.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<int> CountSlotsUsingAssetAsync(Guid aAssetId, string aUserId, Guid? aExceptComparisonId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        var vSlots = await vConnection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(1) FROM \"ModelComparisonSlot\" s JOIN \"ModelComparison\" c ON c.\"ComparisonId\" = s.\"ComparisonId\" " +
            "WHERE s.\"AssetId\" = @aAssetId AND c.\"UserId\" = @aUserId AND s.\"ComparisonId\" <> @aExcept",
            new { aAssetId, aUserId, aExcept = aExceptComparisonId ?? Guid.Empty }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        // BRD-383: a result that a comparison of versions shows counts too, so deleting another comparison leaves it.
        return vSlots + await CountLocalRunsUsingAssetAsync(aAssetId, aUserId, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A deleted Gallery asset no longer shows in a saved comparison: its slots are marked failed with a plain reason (REQ-FN-136).
    /// </summary>
    /// <param name="aAssetId">The deleted asset.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task ForgetAssetAsync(Guid aAssetId, string aUserId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(
            "UPDATE \"ModelComparisonSlot\" SET \"AssetId\" = NULL, \"State\" = 'Failed', \"FailureMessage\" = 'This result was deleted from the Gallery.' " +
            "WHERE \"AssetId\" = @aAssetId AND \"ComparisonId\" IN (SELECT \"ComparisonId\" FROM \"ModelComparison\" WHERE \"UserId\" = @aUserId)",
            new { aAssetId, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }
}
