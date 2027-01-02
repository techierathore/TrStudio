using TrStudio.Models.Contracts;

namespace TrStudio.Models.Services;

/// <summary>
/// Makes pictures, clips and other results on this Mac with one exact model version (BRD-374, BRD-378). It never uses another version,
/// a server or a paid provider in its place, and it never downloads. Consent and safety are checked again when the work starts.
/// </summary>
public interface IStudioGenerationService
{
    /// <summary>Says what would happen with a request. Nothing is loaded or made.</summary>
    /// <param name="aRequest">The request.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>Whether it can run, with which settings, and every problem.</returns>
    Task<StudioGenerationCheck> CheckAsync(StudioGenerationRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Starts a job and returns at once. The same request id returns the job it has.</summary>
    /// <param name="aRequest">The request.</param>
    /// <param name="aUserId">The signed-in user, who owns the job and its results.</param>
    /// <param name="aCancellationToken">Cancels starting; a job that has started is stopped with <see cref="CancelAsync"/>.</param>
    /// <returns>The job; a request that cannot run throws with the first problem.</returns>
    Task<StudioGenerationJob> StartAsync(StudioGenerationRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Reads a job.</summary>
    /// <param name="aJobId">The job.</param>
    /// <param name="aUserId">The signed-in user; another user's job throws NotFound.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The job.</returns>
    Task<StudioGenerationJob> GetAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Follows a job from the event after a number to its end.</summary>
    /// <param name="aJobId">The job.</param>
    /// <param name="aUserId">The signed-in user; another user's job throws NotFound.</param>
    /// <param name="aAfter">The number of the last event the caller has; 0 from the start.</param>
    /// <param name="aCancellationToken">Stops following; the job goes on.</param>
    /// <returns>The events: Queued, Running, then one that ends it.</returns>
    IAsyncEnumerable<StudioGenerationEvent> WatchAsync(Guid aJobId, string aUserId, long aAfter = 0, CancellationToken aCancellationToken = default);

    /// <summary>Stops a job, waiting or running, and keeps nothing half made.</summary>
    /// <param name="aJobId">The job.</param>
    /// <param name="aUserId">The signed-in user; another user's job throws NotFound.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The job; one that has ended stays as it ended.</returns>
    Task<StudioGenerationJob> CancelAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default);
}
