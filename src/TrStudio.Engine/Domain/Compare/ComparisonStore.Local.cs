using System.Data;
using Dapper;

namespace TrStudio.Engine.Domain.Compare;

/// <summary>One kept comparison of two versions (proposed script 1930).</summary>
public sealed class LocalComparisonRow
{
    /// <summary>The comparison.</summary>
    public Guid LocalComparisonId { get; set; }

    /// <summary>The owner.</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>The click that made it.</summary>
    public Guid RequestId { get; set; }

    /// <summary>pictures or video.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Runs or SavedResults.</summary>
    public string Source { get; set; } = string.Empty;

    /// <summary>The words.</summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>The frozen inputs.</summary>
    public string InputsJson { get; set; } = "{}";

    /// <summary>The two versions as they were.</summary>
    public string VersionsJson { get; set; } = "[]";

    /// <summary>The inputs and settings side by side.</summary>
    public string SettingsJson { get; set; } = "[]";

    /// <summary>A, B, Same or null.</summary>
    public string? Choice { get; set; }

    /// <summary>The user's words about side A.</summary>
    public string? NoteA { get; set; }

    /// <summary>The user's words about side B.</summary>
    public string? NoteB { get; set; }

    /// <summary>When it was made.</summary>
    public DateTime CreatedUtc { get; set; }
}

/// <summary>One kept run of a side (proposed script 1930).</summary>
public sealed class LocalComparisonRunRow
{
    /// <summary>The run.</summary>
    public Guid LocalComparisonRunId { get; set; }

    /// <summary>The comparison.</summary>
    public Guid LocalComparisonId { get; set; }

    /// <summary>A or B.</summary>
    public string Side { get; set; } = string.Empty;

    /// <summary>1, 2, 3 and so on in its side.</summary>
    public int RunNumber { get; set; }

    /// <summary>The id the job is asked with; kept before the job starts.</summary>
    public Guid RequestId { get; set; }

    /// <summary>The job.</summary>
    public Guid? JobId { get; set; }

    /// <summary>The result.</summary>
    public Guid? AssetId { get; set; }

    /// <summary>One of <see cref="LocalRunStates"/>.</summary>
    public string State { get; set; } = LocalRunStates.Waiting;

    /// <summary>One plain line.</summary>
    public string? Message { get; set; }

    /// <summary>The job as it stood last.</summary>
    public string? JobJson { get; set; }

    /// <summary>The whole time of an older run from the log.</summary>
    public double? LoggedSeconds { get; set; }

    /// <summary>When it was asked for.</summary>
    public DateTime AskedUtc { get; set; }

    /// <summary>When it ended.</summary>
    public DateTime? EndedUtc { get; set; }
}

/// <summary>The comparisons of two versions on this Mac (BRD-383). Every read and write of one carries the owner.</summary>
public partial class ComparisonStore
{
    private bool objLocalTables;

    /// <summary>Whether the tables of script 1930 are in this library.</summary>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<bool> HasLocalTablesAsync(CancellationToken aCancellationToken = default)
    {
        if (!objLocalTables)
        {
            using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
            objLocalTables = await vConnection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(1) FROM sqlite_master WHERE type = 'table' AND name IN ('LocalComparison', 'LocalComparisonRun')", cancellationToken: aCancellationToken)).ConfigureAwait(false) == 2;
        }

        return objLocalTables;
    }

    /// <summary>Keeps a new comparison with its runs, all or nothing.</summary>
    /// <param name="aRow">The comparison.</param>
    /// <param name="aRuns">Its runs.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task InsertLocalAsync(LocalComparisonRow aRow, IReadOnlyList<LocalComparisonRunRow> aRuns, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        using var vTransaction = vConnection.BeginTransaction();
        await vConnection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO \"LocalComparison\" (\"LocalComparisonId\", \"UserId\", \"RequestId\", \"Kind\", \"Source\", \"Prompt\", \"InputsJson\", \"VersionsJson\", \"SettingsJson\", \"CreatedUtc\") " +
            "VALUES (@LocalComparisonId, @UserId, @RequestId, @Kind, @Source, @Prompt, @InputsJson, @VersionsJson, @SettingsJson, @CreatedUtc)",
            aRow, vTransaction, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        await InsertRunsAsync(vConnection, vTransaction, aRuns, aCancellationToken).ConfigureAwait(false);
        vTransaction.Commit();
    }

    /// <summary>Adds runs to a comparison, all or nothing. The runs it has stay as they are.</summary>
    /// <param name="aRuns">The new runs.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task AddLocalRunsAsync(IReadOnlyList<LocalComparisonRunRow> aRuns, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        using var vTransaction = vConnection.BeginTransaction();
        await InsertRunsAsync(vConnection, vTransaction, aRuns, aCancellationToken).ConfigureAwait(false);
        vTransaction.Commit();
    }

    /// <summary>One comparison of this user, or null.</summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<LocalComparisonRow?> GetLocalAsync(Guid aComparisonId, string aUserId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.QuerySingleOrDefaultAsync<LocalComparisonRow>(new CommandDefinition(
            "SELECT * FROM \"LocalComparison\" WHERE \"LocalComparisonId\" = @aComparisonId AND \"UserId\" = @aUserId",
            new { aComparisonId, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <summary>The comparison a click of this user made, or null.</summary>
    /// <param name="aRequestId">The click.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<LocalComparisonRow?> FindLocalByRequestAsync(Guid aRequestId, string aUserId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.QuerySingleOrDefaultAsync<LocalComparisonRow>(new CommandDefinition(
            "SELECT * FROM \"LocalComparison\" WHERE \"RequestId\" = @aRequestId AND \"UserId\" = @aUserId",
            new { aRequestId, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <summary>This user's comparisons of a kind, newest first.</summary>
    /// <param name="aKind">pictures or video.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<List<LocalComparisonRow>> ListLocalAsync(string aKind, string aUserId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return (await vConnection.QueryAsync<LocalComparisonRow>(new CommandDefinition(
            "SELECT * FROM \"LocalComparison\" WHERE \"UserId\" = @aUserId AND \"Kind\" = @aKind ORDER BY \"CreatedUtc\" DESC LIMIT 100",
            new { aUserId, aKind }, cancellationToken: aCancellationToken)).ConfigureAwait(false)).ToList();
    }

    /// <summary>The runs of a comparison, side A first, in order.</summary>
    /// <param name="aComparisonId">The comparison (already checked as the user's).</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<List<LocalComparisonRunRow>> LocalRunsAsync(Guid aComparisonId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return (await vConnection.QueryAsync<LocalComparisonRunRow>(new CommandDefinition(
            "SELECT * FROM \"LocalComparisonRun\" WHERE \"LocalComparisonId\" = @aComparisonId ORDER BY \"Side\", \"RunNumber\"",
            new { aComparisonId }, cancellationToken: aCancellationToken)).ConfigureAwait(false)).ToList();
    }

    /// <summary>The measured run of this user that made an asset, or null.</summary>
    /// <param name="aAssetId">The asset.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<LocalComparisonRunRow?> FindLocalRunByAssetAsync(Guid aAssetId, string aUserId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.QueryFirstOrDefaultAsync<LocalComparisonRunRow>(new CommandDefinition(
            "SELECT r.* FROM \"LocalComparisonRun\" r JOIN \"LocalComparison\" c ON c.\"LocalComparisonId\" = r.\"LocalComparisonId\" " +
            "WHERE r.\"AssetId\" = @aAssetId AND c.\"UserId\" = @aUserId AND c.\"Source\" = @aSource AND r.\"State\" = @aState ORDER BY r.\"AskedUtc\"",
            new { aAssetId, aUserId, aSource = LocalComparisonSources.Runs, aState = LocalRunStates.Succeeded }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <summary>Keeps how a run stands. A run that has its result is never written over.</summary>
    /// <param name="aRun">The run with its new values.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task UpdateLocalRunAsync(LocalComparisonRunRow aRun, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(
            "UPDATE \"LocalComparisonRun\" SET \"JobId\" = @JobId, \"AssetId\" = @AssetId, \"State\" = @State, \"Message\" = @Message, \"JobJson\" = @JobJson, \"EndedUtc\" = @EndedUtc " +
            "WHERE \"LocalComparisonRunId\" = @LocalComparisonRunId AND \"State\" <> 'Succeeded'",
            aRun, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <summary>Keeps what the user thinks. False when the comparison is not theirs.</summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aOpinion">The choice and the notes.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<bool> SetLocalOpinionAsync(Guid aComparisonId, string aUserId, LocalOpinion aOpinion, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.ExecuteAsync(new CommandDefinition(
            "UPDATE \"LocalComparison\" SET \"Choice\" = @aChoice, \"NoteA\" = @aNoteA, \"NoteB\" = @aNoteB WHERE \"LocalComparisonId\" = @aComparisonId AND \"UserId\" = @aUserId",
            new { aComparisonId, aUserId, aChoice = aOpinion.Choice, aNoteA = aOpinion.NoteA, aNoteB = aOpinion.NoteB }, cancellationToken: aCancellationToken)).ConfigureAwait(false) == 1;
    }

    /// <summary>How many of this user's comparisons of versions show an asset; 0 while the tables are not there.</summary>
    /// <param name="aAssetId">The asset.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    private async Task<int> CountLocalRunsUsingAssetAsync(Guid aAssetId, string aUserId, CancellationToken aCancellationToken)
    {
        if (!await HasLocalTablesAsync(aCancellationToken).ConfigureAwait(false))
        {
            return 0;
        }

        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(DISTINCT c.\"LocalComparisonId\") FROM \"LocalComparisonRun\" r JOIN \"LocalComparison\" c ON c.\"LocalComparisonId\" = r.\"LocalComparisonId\" " +
            "WHERE r.\"AssetId\" = @aAssetId AND c.\"UserId\" = @aUserId",
            new { aAssetId, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    private static async Task InsertRunsAsync(IDbConnection aConnection, IDbTransaction aTransaction, IReadOnlyList<LocalComparisonRunRow> aRuns, CancellationToken aCancellationToken)
    {
        foreach (var vRun in aRuns)
        {
            await aConnection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO \"LocalComparisonRun\" (\"LocalComparisonRunId\", \"LocalComparisonId\", \"Side\", \"RunNumber\", \"RequestId\", \"JobId\", \"AssetId\", \"State\", \"Message\", \"JobJson\", \"LoggedSeconds\", \"AskedUtc\", \"EndedUtc\") " +
                "VALUES (@LocalComparisonRunId, @LocalComparisonId, @Side, @RunNumber, @RequestId, @JobId, @AssetId, @State, @Message, @JobJson, @LoggedSeconds, @AskedUtc, @EndedUtc)",
                vRun, aTransaction, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        }
    }
}
