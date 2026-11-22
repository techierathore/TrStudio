using TrStudio.Engine.Domain.RunPod;

namespace TrStudio.TestHost;

/// <summary>
/// TEST ONLY: a stand-in RunPod endpoint for the test host. Its fake key reaches no network; the endpoint rests
/// scaled to zero (the state docs/mockups/admin-ops.html draws) until a check starts it, and Stop scales it back.
/// A job submit is refused, as an unreachable endpoint would, because no real GPU sits behind it.
/// </summary>
public sealed class TestRunPodClient : IRunPodClient
{
    private int objMinWorkers;

    /// <inheritdoc />
    public Task<string> SubmitAsync(string aInputJson, CancellationToken aCancellationToken) =>
        throw new HttpRequestException("The test host's RunPod stand-in runs no jobs.");

    /// <inheritdoc />
    public Task<RunPodRunStatus> GetRunStatusAsync(string aRunId, CancellationToken aCancellationToken) =>
        throw new HttpRequestException("The test host's RunPod stand-in runs no jobs.");

    /// <inheritdoc />
    public Task<RunPodHealth> GetHealthAsync(CancellationToken aCancellationToken) =>
        Task.FromResult(objMinWorkers > 0 ? new RunPodHealth(1, 1, 0, false) : new RunPodHealth(0, 0, 0, true));

    /// <inheritdoc />
    public Task SetMinWorkersAsync(int aMinWorkers, CancellationToken aCancellationToken)
    {
        objMinWorkers = aMinWorkers;
        return Task.CompletedTask;
    }
}
