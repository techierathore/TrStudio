using Dapper;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;

namespace TrStudio.Engine.Infrastructure.Jobs;

/// <summary>A queued or running job found at start-up.</summary>
/// <param name="JobId">The job id.</param>
/// <param name="UserId">The owning user.</param>
/// <param name="State">Its stored state.</param>
/// <param name="ProviderRef">The provider's reference (Venice queue id), when stored.</param>
/// <param name="RunnerId">The open copy of TrStudio that works on it, or worked on it last.</param>
public sealed record StoredJobTicket(Guid JobId, string UserId, string State, string? ProviderRef, string? RunnerId);

/// <summary>
/// The queue-side reads and writes on <c>GenerationJob</c> for the in-app runner (phase 3, ADR-018):
/// jobs left Queued or Running across all users at start-up, the provider reference, the failure of
/// an abandoned job, and the queue counts the ops screen shows.
/// </summary>
public class JobQueueStore
{
    /// <summary>The message stored on a job that was running when the app closed and cannot resume.</summary>
    public const string ClosedMidJobMessage = "TrStudio was closed while this job was running. Run it again.";

    private readonly IDbConnectionFactory objConnectionFactory;

    /// <summary>Creates the store.</summary>
    /// <param name="aConnectionFactory">The local database.</param>
    public JobQueueStore(IDbConnectionFactory aConnectionFactory) => objConnectionFactory = aConnectionFactory;

    /// <summary>
    /// Lists every job left Queued or Running, oldest first, and every cancelled one whose call nobody has looked at since: what had arrived by then is paid and
    /// still has to be counted. The look leaves a "cancelled" line in the record, so each comes up only until then.
    /// </summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The tickets.</returns>
    public async Task<IReadOnlyList<StoredJobTicket>> ListUnfinishedAsync(CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        var vRows = await vConnection.QueryAsync<StoredJobTicket>(new CommandDefinition(
            "SELECT \"GenerationJobId\" AS JobId, \"UserId\", \"State\", \"ProviderRef\", \"RunnerId\" FROM \"GenerationJob\" AS j " +
            "WHERE \"State\" IN (@aQueued, @aPending, @aRunning) OR (\"State\" = @aCancelled AND \"CallId\" IS NOT NULL " +
            "AND NOT EXISTS (SELECT 1 FROM \"GenerationLog\" AS l WHERE l.\"GenerationJobId\" = j.\"GenerationJobId\" AND l.\"Outcome\" = 'cancelled')) ORDER BY \"CreatedUtc\"",
            new { aQueued = JobState.Queued.ToString(), aPending = JobState.Pending.ToString(), aRunning = JobState.Running.ToString(), aCancelled = JobState.Cancelled.ToString() },
            cancellationToken: aCancellationToken)).ConfigureAwait(false);
        return vRows.ToList();
    }

    /// <summary>A user's calls that ended without a result since a moment, the newest first; those of an episode are left out.</summary>
    /// <param name="aUserId">The user.</param>
    /// <param name="aSinceUtc">The moment.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The jobs, twenty at most.</returns>
    public async Task<IReadOnlyList<Guid>> ListFailedCallsAsync(string aUserId, DateTime aSinceUtc, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        var vRows = await vConnection.QueryAsync<Guid>(new CommandDefinition(
            "SELECT \"GenerationJobId\" FROM \"GenerationJob\" AS j WHERE \"UserId\" = @aUserId AND \"State\" = @aFailed AND \"CallId\" IS NOT NULL AND \"CompletedUtc\" >= @aSinceUtc " +
            "AND NOT EXISTS (SELECT 1 FROM \"EpisodeCall\" AS c WHERE c.\"JobId\" = j.\"GenerationJobId\") ORDER BY \"CompletedUtc\" DESC LIMIT 20",
            new { aUserId, aFailed = JobState.Failed.ToString(), aSinceUtc }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
        return vRows.ToList();
    }

    /// <summary>
    /// Stores the number a provider gave for a job's order, also while the app is closing: it is the only way back to what was paid. It is written only beside the
    /// call it belongs to, so a late answer never stands beside a newer order.
    /// </summary>
    /// <param name="aJob">The job with the call that was sent.</param>
    /// <param name="aProviderRef">The provider's number.</param>
    /// <returns>Whether the job still has that call.</returns>
    public Task<bool> KeepProviderRefAsync(GenerationJob aJob, string aProviderRef) => ChangeAsync(
        "UPDATE \"GenerationJob\" SET \"ProviderRef\" = @aProviderRef WHERE \"GenerationJobId\" = @aJobId AND " + SameCall(aJob),
        new { aJobId = aJob.JobId, aProviderRef, aCall = aJob.CallId }, CancellationToken.None);

    /// <summary>The provider's reference of a job's present call, whatever became of the job.</summary>
    /// <param name="aJobId">The job id.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The reference; null when there is none.</returns>
    public async Task<string?> GetProviderRefAsync(Guid aJobId, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT \"ProviderRef\" FROM \"GenerationJob\" WHERE \"GenerationJobId\" = @aJobId", new { aJobId }, cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <summary>
    /// Takes a job for one new order, in one step of the database: only while the row still has the state and the call number that were read. The reference of
    /// the call before goes in the same step, so it never stands beside the new number. Whoever gets false sends nothing.
    /// </summary>
    /// <param name="aJob">The job as it was read.</param>
    /// <param name="aNewCall">The number of the new call.</param>
    /// <param name="aRunnerId">The open copy of TrStudio that sends it.</param>
    /// <param name="aBalanceUsd">The provider's balance before the order.</param>
    /// <param name="aNowUtc">The moment.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>Whether the job is taken.</returns>
    public Task<bool> ClaimAsync(GenerationJob aJob, Guid aNewCall, string? aRunnerId, decimal? aBalanceUsd, DateTime aNowUtc, CancellationToken aCancellationToken = default) => ChangeAsync(
        "UPDATE \"GenerationJob\" SET \"CallId\" = @aNewCall, \"ProviderRef\" = NULL, \"RunnerId\" = @aRunnerId, \"NothingOrdered\" = @aNo, \"State\" = @aRunning, " +
        "\"StartedUtc\" = @aNowUtc, \"CompletedUtc\" = NULL, \"FailureMessage\" = NULL, \"RemediationHint\" = NULL, \"ActualCost\" = NULL, \"BalanceBeforeUsd\" = @aBalanceUsd " +
        "WHERE \"GenerationJobId\" = @aJobId AND \"State\" = @aState AND " + SameCall(aJob),
        new { aNewCall, aRunnerId, aNo = false, aRunning = JobState.Running.ToString(), aNowUtc, aBalanceUsd, aJobId = aJob.JobId, aState = aJob.State.ToString(), aCall = aJob.CallId }, aCancellationToken);

    /// <summary>
    /// Goes on with an order the version before had placed: the job gets its call number, runs and belongs to this copy of TrStudio in one step of the database, and
    /// only while the row is as it was read. The order's own number stays. Whoever gets false asks nobody and sends nothing.
    /// </summary>
    /// <param name="aJob">The job as it was read.</param>
    /// <param name="aCall">The number its call counts under.</param>
    /// <param name="aProviderRef">The provider's number that was read.</param>
    /// <param name="aRunnerId">The open copy of TrStudio that goes on with it.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>Whether the job is taken.</returns>
    public Task<bool> GoOnWithOldOrderAsync(GenerationJob aJob, Guid aCall, string aProviderRef, string? aRunnerId, CancellationToken aCancellationToken = default) => ChangeAsync(
        "UPDATE \"GenerationJob\" SET \"CallId\" = @aNewCall, \"State\" = @aRunning, \"RunnerId\" = @aRunnerId " +
        "WHERE \"GenerationJobId\" = @aJobId AND \"State\" = @aState AND COALESCE(\"ProviderRef\", @aProviderRef) = @aProviderRef AND " + SameCall(aJob),
        new { aNewCall = aCall, aRunning = JobState.Running.ToString(), aRunnerId, aJobId = aJob.JobId, aState = aJob.State.ToString(), aProviderRef, aCall = aJob.CallId }, aCancellationToken);

    /// <summary>Goes on with the running job of a copy of TrStudio that is closed. Only one of several that try gets it.</summary>
    /// <param name="aJob">The job as it was read.</param>
    /// <param name="aRunnerId">The copy that goes on with it.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>Whether the job is taken.</returns>
    public Task<bool> TakeOverAsync(GenerationJob aJob, string? aRunnerId, CancellationToken aCancellationToken = default) => ChangeAsync(
        "UPDATE \"GenerationJob\" SET \"RunnerId\" = @aRunnerId WHERE \"GenerationJobId\" = @aJobId AND \"State\" = @aRunning AND COALESCE(\"RunnerId\", '') = @aBefore AND " + SameCall(aJob),
        new { aRunnerId, aJobId = aJob.JobId, aRunning = JobState.Running.ToString(), aBefore = aJob.RunnerId ?? string.Empty, aCall = aJob.CallId }, aCancellationToken);

    /// <summary>The user asks for the order that stands at the provider: the failed job goes on with its own number. It never becomes a new order.</summary>
    /// <param name="aJob">The job as it was read.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>Whether it goes on.</returns>
    public Task<bool> FetchAgainAsync(GenerationJob aJob, CancellationToken aCancellationToken = default) => ChangeAsync(
        "UPDATE \"GenerationJob\" SET \"State\" = @aRunning, \"RunnerId\" = NULL, \"CompletedUtc\" = NULL, \"FailureMessage\" = NULL, \"RemediationHint\" = NULL " +
        "WHERE \"GenerationJobId\" = @aJobId AND \"State\" = @aFailed AND \"ProviderRef\" IS NOT NULL AND " + SameCall(aJob),
        new { aJobId = aJob.JobId, aRunning = JobState.Running.ToString(), aFailed = JobState.Failed.ToString(), aCall = aJob.CallId }, aCancellationToken);

    /// <summary>The user places a new paid order for a job that ended without a result: it waits to be sent once more.</summary>
    /// <param name="aJob">The job as it was read, with its new price.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>Whether it waits now.</returns>
    public Task<bool> OrderAgainAsync(GenerationJob aJob, CancellationToken aCancellationToken = default) => ChangeAsync(
        "UPDATE \"GenerationJob\" SET \"State\" = @aQueued, \"Progress\" = 0, \"ProviderRef\" = NULL, \"RunnerId\" = NULL, \"CompletedUtc\" = NULL, \"FailureMessage\" = NULL, \"RemediationHint\" = NULL, \"CostEstimate\" = @aPrice " +
        "WHERE \"GenerationJobId\" = @aJobId AND \"State\" = @aFailed AND " + SameCall(aJob),
        new { aJobId = aJob.JobId, aQueued = JobState.Queued.ToString(), aFailed = JobState.Failed.ToString(), aPrice = aJob.CostEstimate, aCall = aJob.CallId }, aCancellationToken);

    private static string SameCall(GenerationJob aJob) => aJob.CallId is null ? "\"CallId\" IS NULL" : "\"CallId\" = @aCall";

    private async Task<bool> ChangeAsync(string aStatement, object aValues, CancellationToken aCancellationToken)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        return await vConnection.ExecuteAsync(new CommandDefinition(aStatement, aValues, cancellationToken: aCancellationToken)).ConfigureAwait(false) == 1;
    }

    /// <summary>Marks a job that was running at close as Failed with the reason.</summary>
    /// <param name="aTicket">The job as it was found.</param>
    /// <param name="aPayee">Who was asked for money; null when nobody was.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>Whether it was still as it was found.</returns>
    public async Task<bool> FailClosedMidJobAsync(StoredJobTicket aTicket, string? aPayee, CancellationToken aCancellationToken = default)
    {
        var vMessage = aPayee is null ? ClosedMidJobMessage : Domain.Jobs.PaidOrder.With("TrStudio was closed while this job was running, and its result did not arrive", aPayee);
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        var vIsEnded = await vConnection.ExecuteAsync(new CommandDefinition(
            "UPDATE \"GenerationJob\" SET \"State\" = @aFailed, \"FailureMessage\" = @aMessage, " +
            "\"RemediationHint\" = @aHint, \"CompletedUtc\" = now() WHERE \"GenerationJobId\" = @aJobId AND \"State\" = @aRunning AND COALESCE(\"RunnerId\", '') = @aBefore",
            new
            {
                aJobId = aTicket.JobId,
                aFailed = JobState.Failed.ToString(),
                aRunning = JobState.Running.ToString(),
                aBefore = aTicket.RunnerId ?? string.Empty,
                aMessage = vMessage,
                aHint = aPayee is null ? "Submit the job again from its studio." : "Another order is a new paid order."
            },
            cancellationToken: aCancellationToken)).ConfigureAwait(false) == 1;
        if (vIsEnded)
        {
            await LogFailureAsync(vConnection, aTicket.JobId, vMessage, aCancellationToken).ConfigureAwait(false);
        }

        return vIsEnded;
    }

    /// <summary>
    /// Writes the job's "failed" generation-log row, as the worker does for a failure it sees, so the
    /// reason shows in Account's Recent jobs (owner run 16 Nov 2026: a job failed at start never did).
    /// One row per job: nothing is written when the job already has a log row.
    /// </summary>
    private static Task LogFailureAsync(System.Data.IDbConnection aConnection, Guid aJobId, string aMessage, CancellationToken aCancellationToken)
        => aConnection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO \"GenerationLog\" (\"GenerationLogId\", \"GenerationJobId\", \"UserId\", \"ModelId\", \"Tier\", \"ParamsJson\", " +
            "\"CostEstimate\", \"ActualCost\", \"DurationMs\", \"Outcome\", \"FailureMessage\") " +
            "SELECT @aLogId, \"GenerationJobId\", \"UserId\", \"ModelId\", \"Tier\", \"ParamsJson\", \"CostEstimate\", \"ActualCost\", NULL, 'failed', @aMessage " +
            "FROM \"GenerationJob\" WHERE \"GenerationJobId\" = @aJobId " +
            "AND NOT EXISTS (SELECT 1 FROM \"GenerationLog\" WHERE \"GenerationJobId\" = @aJobId)",
            new { aLogId = Guid.NewGuid(), aJobId, aMessage },
            cancellationToken: aCancellationToken));

    /// <summary>The message stored when this build cannot load ONNX Runtime (the Mac app; owner decision 10).</summary>
    public const string OnnxUnavailableMessage =
        "This copy of TrStudio cannot run local ONNX models on this computer (ONNX Runtime is not included in the Mac app). Use a ComfyUI, RunPod or Venice model.";

    /// <summary>Marks a job Failed with a reason when its execution ended with an error and the row is not finished.</summary>
    /// <param name="aJobId">The job id.</param>
    /// <param name="aMessage">The reason shown on the job.</param>
    /// <param name="aRunnerId">The open copy of TrStudio that gives up; a job another copy works on is left alone.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task FailUnfinishedAsync(Guid aJobId, string aMessage, string? aRunnerId = null, CancellationToken aCancellationToken = default)
    {
        using var vConnection = await objConnectionFactory.CreateOpenConnectionAsync(aCancellationToken).ConfigureAwait(false);
        await vConnection.ExecuteAsync(new CommandDefinition(
            "UPDATE \"GenerationJob\" SET \"State\" = @aFailed, \"FailureMessage\" = @aMessage, \"CompletedUtc\" = now() " +
            "WHERE \"GenerationJobId\" = @aJobId AND \"State\" IN (@aQueued, @aPending, @aRunning) AND (\"State\" <> @aRunning OR COALESCE(\"RunnerId\", @aMine) = @aMine)",
            new
            {
                aJobId,
                aMessage,
                aMine = aRunnerId ?? string.Empty,
                aFailed = JobState.Failed.ToString(),
                aQueued = JobState.Queued.ToString(),
                aPending = JobState.Pending.ToString(),
                aRunning = JobState.Running.ToString()
            },
            cancellationToken: aCancellationToken)).ConfigureAwait(false);
    }

    /// <summary>Counts jobs by state for the ops screen.</summary>
    /// <returns>Queued (with Pending) and Running counts.</returns>
    public (long Queued, long Running) CountQueuedAndRunning()
    {
        using var vConnection = objConnectionFactory.CreateOpenConnectionAsync().GetAwaiter().GetResult();
        var vCounts = vConnection.QuerySingle<(long Queued, long Running)>(
            "SELECT " +
            "COALESCE(SUM(CASE WHEN \"State\" IN (@aQueued, @aPending) THEN 1 ELSE 0 END), 0) AS Queued, " +
            "COALESCE(SUM(CASE WHEN \"State\" = @aRunning THEN 1 ELSE 0 END), 0) AS Running " +
            "FROM \"GenerationJob\"",
            new { aQueued = JobState.Queued.ToString(), aPending = JobState.Pending.ToString(), aRunning = JobState.Running.ToString() });
        return vCounts;
    }
}
