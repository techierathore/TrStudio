using Dapper;
using TrStudio.Engine.Domain.Episodes;

namespace TrStudio.Engine.Infrastructure.Data;

/// <summary>
/// Dapper-backed <see cref="IEpisodeRepository"/> over <c>"EpisodeRun"</c>, <c>"EpisodeTake"</c> and
/// <c>"EpisodeCharacter"</c> (script 1780). Every read and update carries the owner's id (BRD-81).
/// </summary>
public sealed class EpisodeRepository : IEpisodeRepository
{
    private const string RunColumns =
        "\"EpisodeRunId\", \"UserId\", \"RunKey\", \"SeriesKey\", \"Title\", \"PartNumber\", \"ScriptJson\", \"Orientation\", " +
        "\"VideoModelId\", \"PictureModelId\", \"Resolution\", \"StyleName\", \"StyleText\", \"Captions\", \"State\", \"Message\", " +
        "\"CostUsd\", \"ResultAssetId\", \"OutputPath\", \"Width\", \"Height\", \"DurationSeconds\", \"FileBytes\", \"CreatedUtc\", \"StartedUtc\", \"FinishedUtc\", " +
        "\"KeepFaceModelId\", \"Voice\", \"Talking\", \"TalkingSize\", \"BigShot\", \"Language\", \"Music\"";

    private const string CallColumns =
        "\"EpisodeRunId\", \"CallIndex\", \"UserId\", \"JobId\", \"Kind\", \"TakeIndex\", \"Attempt\", \"Label\", \"CreatedUtc\", " +
        "\"StepKey\", \"AssetId\", \"ModelId\", \"SentUtc\", \"ReceivedUtc\", \"DurationMs\", \"PeakMemoryGb\", \"Outcome\", \"Note\", \"AudioSeconds\"";

    private const string TakeColumns =
        "\"EpisodeRunId\", \"TakeIndex\", \"UserId\", \"ShotsJson\", \"Prompt\", \"Seconds\", \"ModelSeconds\", \"CharactersJson\", " +
        "\"State\", \"Attempts\", \"JobId\", \"AssetId\", \"CostUsd\", \"Note\", \"StartedUtc\", \"FinishedUtc\"";

        private readonly IDbConnectionFactory objConnectionFactory;

    /// <summary>Initialises the repository.</summary>
    /// <param name="aConnectionFactory">Factory producing open connections.</param>
    public EpisodeRepository(IDbConnectionFactory aConnectionFactory)
    {
        objConnectionFactory = aConnectionFactory;
    }

    /// <inheritdoc />
    public async Task InsertAsync(EpisodeRun aRun, CancellationToken aCancellationToken = default)
    {
        var vRunSql = $"INSERT INTO \"EpisodeRun\" ({RunColumns}) VALUES (@EpisodeRunId, @UserId, @RunKey, @SeriesKey, @Title, @PartNumber, @ScriptJson, @Orientation, " +
            "@VideoModelId, @PictureModelId, @Resolution, @StyleName, @StyleText, @Captions, @State, @Message, @CostUsd, @ResultAssetId, @OutputPath, @Width, @Height, " +
            "@DurationSeconds, @FileBytes, @CreatedUtc, @StartedUtc, @FinishedUtc, @KeepFaceModelId, @Voice, @Talking, @TalkingSize, @BigShot, @Language, @Music)";
        var vTakeSql = $"INSERT INTO \"EpisodeTake\" ({TakeColumns}) VALUES (@EpisodeRunId, @TakeIndex, @UserId, @ShotsJson, @Prompt, @Seconds, @ModelSeconds, " +
            "@CharactersJson, @State, @Attempts, @JobId, @AssetId, @CostUsd, @Note, @StartedUtc, @FinishedUtc)";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        using var vTransaction = vConnection.BeginTransaction();
        await vConnection.ExecuteAsync(new CommandDefinition(vRunSql, aRun, vTransaction, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        foreach (var vTake in aRun.Takes)
        {
            await vConnection.ExecuteAsync(new CommandDefinition(vTakeSql, vTake, vTransaction, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        }

        vTransaction.Commit();
    }

    /// <inheritdoc />
    public async Task<EpisodeRun?> GetAsync(Guid aRunId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vSql = $"SELECT {RunColumns} FROM \"EpisodeRun\" WHERE \"EpisodeRunId\" = @aRunId AND \"UserId\" = @aUserId";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        var vRun = await vConnection.QuerySingleOrDefaultAsync<EpisodeRun>(new CommandDefinition(vSql, new { aRunId, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        if (vRun is not null)
        {
            vRun.Takes = await LoadTakesAsync(vConnection, vRun.EpisodeRunId, aUserId, aCancellationToken).ConfigureAwait(false);
        }

        return vRun;
    }

    /// <inheritdoc />
    public async Task<EpisodeRun?> FindByKeyAsync(string aRunKey, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vSql = $"SELECT {RunColumns} FROM \"EpisodeRun\" WHERE \"RunKey\" = @aRunKey AND \"UserId\" = @aUserId ORDER BY \"CreatedUtc\" DESC LIMIT 1";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        var vRun = await vConnection.QuerySingleOrDefaultAsync<EpisodeRun>(new CommandDefinition(vSql, new { aRunKey, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        if (vRun is not null)
        {
            vRun.Takes = await LoadTakesAsync(vConnection, vRun.EpisodeRunId, aUserId, aCancellationToken).ConfigureAwait(false);
        }

        return vRun;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EpisodeRun>> ListAsync(string aUserId, int aLimit, CancellationToken aCancellationToken = default)
    {
        var vSql = $"SELECT {RunColumns} FROM \"EpisodeRun\" WHERE \"UserId\" = @aUserId ORDER BY \"CreatedUtc\" DESC LIMIT @aLimit";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        var vRuns = (await vConnection.QueryAsync<EpisodeRun>(new CommandDefinition(vSql, new { aUserId, aLimit }, cancellationToken: aCancellationToken)).ConfigureAwait(false)).ToList();
        foreach (var vRun in vRuns)
        {
            vRun.Takes = await LoadTakesAsync(vConnection, vRun.EpisodeRunId, aUserId, aCancellationToken).ConfigureAwait(false);
        }

        return vRuns;
    }

    /// <inheritdoc />
    public async Task UpdateRunAsync(EpisodeRun aRun, CancellationToken aCancellationToken = default)
    {
        const string vSql =
            "UPDATE \"EpisodeRun\" SET \"State\" = @State, \"Message\" = @Message, \"CostUsd\" = @CostUsd, \"ResultAssetId\" = @ResultAssetId, " +
            "\"OutputPath\" = @OutputPath, \"Width\" = @Width, \"Height\" = @Height, \"DurationSeconds\" = @DurationSeconds, \"FileBytes\" = @FileBytes, " +
            "\"StartedUtc\" = @StartedUtc, \"FinishedUtc\" = @FinishedUtc, \"Captions\" = @Captions, \"StyleName\" = @StyleName, \"StyleText\" = @StyleText, " +
            "\"ScriptJson\" = @ScriptJson, \"RunKey\" = @RunKey, \"Orientation\" = @Orientation, \"Resolution\" = @Resolution, \"TalkingSize\" = @TalkingSize, \"BigShot\" = @BigShot " +
            "WHERE \"EpisodeRunId\" = @EpisodeRunId AND \"UserId\" = @UserId";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(vSql, aRun, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task UpdateTakeAsync(EpisodeTake aTake, CancellationToken aCancellationToken = default)
    {
        const string vSql =
            "UPDATE \"EpisodeTake\" SET \"State\" = @State, \"Seconds\" = @Seconds, \"Attempts\" = @Attempts, \"JobId\" = @JobId, \"AssetId\" = @AssetId, \"CostUsd\" = @CostUsd, " +
            "\"Note\" = @Note, \"StartedUtc\" = @StartedUtc, \"FinishedUtc\" = @FinishedUtc " +
            "WHERE \"EpisodeRunId\" = @EpisodeRunId AND \"TakeIndex\" = @TakeIndex AND \"UserId\" = @UserId";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(vSql, aTake, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<EpisodeCharacter?> GetCharacterAsync(string aSeriesKey, string aName, string aUserId, CancellationToken aCancellationToken = default)
    {
        const string vSql =
            "SELECT \"UserId\", \"SeriesKey\", \"Name\", \"Look\", \"CharacterId\", \"PictureAssetId\", \"CostUsd\", \"CreatedUtc\" FROM \"EpisodeCharacter\" " +
            "WHERE \"UserId\" = @aUserId AND \"SeriesKey\" = @aSeriesKey AND \"Name\" = @aName";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.QuerySingleOrDefaultAsync<EpisodeCharacter>(new CommandDefinition(vSql, new { aUserId, aSeriesKey, aName }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task SaveCharacterAsync(EpisodeCharacter aCharacter, CancellationToken aCancellationToken = default)
    {
        const string vSql =
            "INSERT OR REPLACE INTO \"EpisodeCharacter\" (\"UserId\", \"SeriesKey\", \"Name\", \"Look\", \"CharacterId\", \"PictureAssetId\", \"CostUsd\", \"CreatedUtc\") " +
            "VALUES (@UserId, @SeriesKey, @Name, @Look, @CharacterId, @PictureAssetId, @CostUsd, @CreatedUtc)";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(vSql, aCharacter, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task AddCallAsync(EpisodeCall aCall, CancellationToken aCancellationToken = default)
    {
        // The next place in the run; one run makes one call at a time, so no two calls race for a place.
        var vSql =
            $"INSERT INTO \"EpisodeCall\" ({CallColumns}) " +
            "VALUES (@EpisodeRunId, (SELECT COALESCE(MAX(\"CallIndex\"), 0) + 1 FROM \"EpisodeCall\" WHERE \"EpisodeRunId\" = @EpisodeRunId), " +
            "@UserId, @JobId, @Kind, @TakeIndex, @Attempt, @Label, @CreatedUtc, @StepKey, @AssetId, @ModelId, @SentUtc, @ReceivedUtc, @DurationMs, @PeakMemoryGb, @Outcome, @Note, @AudioSeconds)";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(vSql, aCall, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        aCall.CallIndex = await vConnection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COALESCE(MAX(\"CallIndex\"), 0) FROM \"EpisodeCall\" WHERE \"EpisodeRunId\" = @EpisodeRunId", new { aCall.EpisodeRunId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task UpdateCallAsync(EpisodeCall aCall, CancellationToken aCancellationToken = default)
    {
        const string vSql =
            "UPDATE \"EpisodeCall\" SET \"JobId\" = @JobId, \"AssetId\" = @AssetId, \"ModelId\" = @ModelId, \"SentUtc\" = @SentUtc, \"ReceivedUtc\" = @ReceivedUtc, " +
            "\"DurationMs\" = @DurationMs, \"PeakMemoryGb\" = @PeakMemoryGb, \"Outcome\" = @Outcome, \"Note\" = @Note, \"AudioSeconds\" = @AudioSeconds, \"StepKey\" = @StepKey, \"Label\" = @Label " +
            "WHERE \"EpisodeRunId\" = @EpisodeRunId AND \"CallIndex\" = @CallIndex AND \"UserId\" = @UserId";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(vSql, aCall, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EpisodeCall>> ListCallsAsync(Guid aRunId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vSql = $"SELECT {CallColumns} FROM \"EpisodeCall\" WHERE \"EpisodeRunId\" = @aRunId AND \"UserId\" = @aUserId ORDER BY \"CallIndex\"";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return (await vConnection.QueryAsync<EpisodeCall>(new CommandDefinition(vSql, new { aRunId, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false)).ToList();
    }

    /// <inheritdoc />
    public async Task StopUnfinishedAsync(string aMessage, CancellationToken aCancellationToken = default)
    {
        const string vSql =
            "UPDATE \"EpisodeRun\" SET \"State\" = 'Stopped', \"Message\" = @aMessage " +
            "WHERE \"State\" IN ('Pending', 'Characters', 'Running', 'Joining')";
        const string vTakeSql = "UPDATE \"EpisodeTake\" SET \"State\" = 'Pending' WHERE \"State\" = 'Running'";
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(vSql, new { aMessage }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(vTakeSql, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    private static async Task<List<EpisodeTake>> LoadTakesAsync(System.Data.IDbConnection aConnection, Guid aRunId, string aUserId, CancellationToken aCancellationToken)
    {
        var vSql = $"SELECT {TakeColumns} FROM \"EpisodeTake\" WHERE \"EpisodeRunId\" = @aRunId AND \"UserId\" = @aUserId ORDER BY \"TakeIndex\"";
        return (await aConnection.QueryAsync<EpisodeTake>(new CommandDefinition(vSql, new { aRunId, aUserId }, cancellationToken: aCancellationToken)).ConfigureAwait(false)).ToList();
    }
}
