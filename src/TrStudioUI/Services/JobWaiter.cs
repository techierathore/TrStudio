using System.Diagnostics;
using System.Net.Http.Json;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudioUI.Services;

/// <summary>
/// The one way every studio waits for a job: follow it until it reaches a final state (Succeeded,
/// Failed, Blocked or Cancelled), report progress and the ETA on every look, and give up only after a
/// long budget (20 minutes, as a Venice clip needs). Cancelling the token (the page closing) stops it.
/// Owner point 4, 22 Nov 2026: a studio must never call a job done while it is still running.
/// </summary>
public static class JobWaiter
{
    /// <summary>The overall budget: long enough for a Venice clip.</summary>
    public static readonly TimeSpan DefaultBudget = TimeSpan.FromMinutes(20);

    /// <summary>Whether a state is final (the job will not change again).</summary>
    /// <param name="aState">The job state.</param>
    public static bool IsFinal(JobState aState) =>
        aState is JobState.Succeeded or JobState.Failed or JobState.Blocked or JobState.Cancelled;

    /// <summary>Follows a job over the studio's API client.</summary>
    /// <param name="aClient">The named API client.</param>
    /// <param name="aJobId">The submitted job.</param>
    /// <param name="aOnProgress">Called on every look at the job (progress, ETA, cost); may be null.</param>
    /// <param name="aCancellationToken">Cancelled when the page closes.</param>
    /// <param name="aBudget">Overall budget; <see cref="DefaultBudget"/> when null.</param>
    public static Task<JobWaitResult> WaitAsync(
        HttpClient aClient,
        Guid aJobId,
        Func<JobStatusResponse, Task>? aOnProgress,
        CancellationToken aCancellationToken,
        TimeSpan? aBudget = null) =>
        WaitAsync(
            aToken => aClient.GetFromJsonAsync<JobStatusResponse>($"{ApiRoutes.Jobs}/{aJobId}", aToken),
            aOnProgress,
            aCancellationToken,
            aBudget);

    /// <summary>Follows a job through any status source (the seam the unit tests use).</summary>
    /// <param name="aFetch">Reads the job's current status.</param>
    /// <param name="aOnProgress">Called on every look at the job; may be null.</param>
    /// <param name="aCancellationToken">Cancelled when the page closes.</param>
    /// <param name="aBudget">Overall budget; <see cref="DefaultBudget"/> when null.</param>
    /// <param name="aInterval">A fixed look interval; the default eases from 250 ms to 2 s.</param>
    public static async Task<JobWaitResult> WaitAsync(
        Func<CancellationToken, Task<JobStatusResponse?>> aFetch,
        Func<JobStatusResponse, Task>? aOnProgress,
        CancellationToken aCancellationToken,
        TimeSpan? aBudget = null,
        TimeSpan? aInterval = null)
    {
        var vBudget = aBudget ?? DefaultBudget;
        var vClock = Stopwatch.StartNew();
        JobStatusResponse? vLast = null;
        while (true)
        {
            aCancellationToken.ThrowIfCancellationRequested();
            var vStatus = await aFetch(aCancellationToken).ConfigureAwait(false);
            if (vStatus is not null)
            {
                vLast = vStatus;
                if (aOnProgress is not null)
                {
                    await aOnProgress(vStatus).ConfigureAwait(false);
                }

                if (IsFinal(vStatus.State))
                {
                    return new JobWaitResult(vStatus, false);
                }
            }

            if (vClock.Elapsed >= vBudget)
            {
                return new JobWaitResult(vLast, true);
            }

            await Task.Delay(aInterval ?? NextInterval(vClock.Elapsed), aCancellationToken).ConfigureAwait(false);
        }
    }

    private static TimeSpan NextInterval(TimeSpan aElapsed) =>
        aElapsed < TimeSpan.FromSeconds(5) ? TimeSpan.FromMilliseconds(250)
        : aElapsed < TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(1)
        : TimeSpan.FromSeconds(2);
}

/// <summary>How a wait ended.</summary>
/// <param name="Status">The last status seen (the final one unless the budget ran out); null if none was read.</param>
/// <param name="TimedOut">True when the budget ran out while the job was still running.</param>
public sealed record JobWaitResult(JobStatusResponse? Status, bool TimedOut)
{
    /// <summary>The final state, or null while it never settled.</summary>
    public JobState? FinalState => TimedOut || Status is null ? null : Status.State;
}
