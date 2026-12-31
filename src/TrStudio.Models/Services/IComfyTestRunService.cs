using TrStudio.Models.Contracts;

namespace TrStudio.Models.Services;

/// <summary>
/// Runs a workflow for real on the connected ComfyUI, through the same provider path a job uses (one call at a time; waits while
/// ComfyUI is busy), as a background run the screen polls. A run that succeeds marks the workflow tested.
/// </summary>
public interface IComfyTestRunService
{
    /// <summary>Starts a test run and returns at once; the run goes on in the background.</summary>
    /// <param name="aRequest">The graph, the matched inputs, the seed and the picture.</param>
    /// <param name="aUserId">The caller.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The run's first state (already failed with a plain message when it cannot start).</returns>
    Task<ComfyTestRunState> StartAsync(ComfyTestRunRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Reads where a run is.</summary>
    /// <param name="aRunId">The run id.</param>
    /// <param name="aUserId">The caller (a run is visible to its starter only).</param>
    /// <returns>The state, or null when there is no such run.</returns>
    ComfyTestRunState? Get(Guid aRunId, string aUserId);
}
