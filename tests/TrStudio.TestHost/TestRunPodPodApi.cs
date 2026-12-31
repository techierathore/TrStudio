using TrStudio.Engine.Domain.RunPod.Pods;

namespace TrStudio.TestHost;

/// <summary>
/// TEST ONLY: RunPod's pod API as the RunPod &amp; Ops mockup draws it (docs/mockups/admin-ops.html, BRD-321): a connected key,
/// a balance of $15.00, the cards with their prices, and no computer running. Nothing reaches the network; starting a computer
/// here is refused, so no test can rent one by accident, except while <see cref="TestRentedComputer"/> is switched on: then Start gives
/// a pretend computer inside this test host (still nothing on the network, nothing rented).
/// </summary>
public sealed class TestRunPodPodApi : IRunPodPodApi
{
    private readonly bool objNoCatalog;

    /// <summary>Creates the stand-in.</summary>
    /// <param name="aConfiguration">With <c>TestHost:RunPodNoCatalog=true</c>, the card and template lists are refused as for a key without catalog:read.</param>
    public TestRunPodPodApi(IConfiguration aConfiguration)
        => objNoCatalog = string.Equals(aConfiguration["TestHost:RunPodNoCatalog"], "true", StringComparison.OrdinalIgnoreCase);

    private static readonly RunPodGpu[] Cards =
    [
        new("NVIDIA RTX A5000", "NVIDIA RTX A5000", 24, 0.27m, "HIGH"),
        new("NVIDIA GeForce RTX 4090", "NVIDIA GeForce RTX 4090", 24, 0.69m, "MEDIUM"),
        new("NVIDIA RTX A6000", "NVIDIA RTX A6000", 48, 0.49m, "LOW")
    ];

    /// <inheritdoc />
    public bool IsConfigured => true;

    /// <inheritdoc />
    public Task<(decimal Balance, string Mode)> GetBalanceAsync(CancellationToken aCancellationToken) => Task.FromResult((15.00m, "prepaid"));

    /// <inheritdoc />
    public Task<decimal?> GetSpendRateAsync(CancellationToken aCancellationToken) => Task.FromResult<decimal?>(TestRentedComputer.Pod?.CostPerHour ?? 0m);

    /// <inheritdoc />
    public Task<int?> CountVolumesAsync(CancellationToken aCancellationToken) => Task.FromResult<int?>(0);

    /// <inheritdoc />
    public Task<IReadOnlyList<RunPodGpu>> ListGpusAsync(CancellationToken aCancellationToken)
        => objNoCatalog ? throw new RunPodApiException("The key may not read the card list.", 403) : Task.FromResult<IReadOnlyList<RunPodGpu>>(TestRentedComputer.On
            ? [.. Cards, new("NVIDIA RTX PRO 6000 Blackwell Server Edition", "NVIDIA RTX PRO 6000 Blackwell Server Edition", 96, 1.89m, "HIGH")] : Cards);

    /// <inheritdoc />
    public Task<IReadOnlyList<RunPodTemplate>> FindTemplatesAsync(string aSearch, CancellationToken aCancellationToken)
        => Task.FromResult<IReadOnlyList<RunPodTemplate>>([new("comfyui", "ComfyUI", "runpod/comfyui:4.0.0-comfyuiv0.45.0-cuda12.8", 40, 0)]);

    /// <inheritdoc />
    public Task<RunPodPod> CreatePodAsync(RunPodCreate aCreate, CancellationToken aCancellationToken)
        => TestRentedComputer.On ? Task.FromResult(TestRentedComputer.Create(aCreate)) : throw new HttpRequestException("The test host never starts a RunPod computer.");

    /// <inheritdoc />
    public Task<RunPodPod?> GetPodAsync(string aPodId, CancellationToken aCancellationToken) => Task.FromResult(TestRentedComputer.Get(aPodId));

    /// <inheritdoc />
    public Task<IReadOnlyList<RunPodPod>> ListPodsAsync(CancellationToken aCancellationToken) => Task.FromResult<IReadOnlyList<RunPodPod>>(TestRentedComputer.Pod is { } vPod ? [vPod] : []);

    /// <inheritdoc />
    public Task SetStopAtAsync(string aPodId, DateTime aStopAt, CancellationToken aCancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<bool> TerminateAsync(string aPodId, CancellationToken aCancellationToken) => Task.FromResult(TestRentedComputer.Remove());

    /// <inheritdoc />
    public Task<RunPodExecResult> ExecAsync(string aPodId, IReadOnlyList<string> aCommand, IReadOnlyDictionary<string, string>? aEnv, int aTimeoutSeconds, CancellationToken aCancellationToken)
    {
        // RunPod's own rules for this call (docs.runpod.io, Run a command in a pod): 1 to 256 arguments of at most 4096 characters, at most
        // 64 values of at most 16384 characters. A request RunPod would refuse is refused here too, the way RunPod answers it.
        if (aCommand.Count is < 1 or > 256 || aCommand.Any(aPart => aPart.Length > 4096) || aEnv is { Count: > 64 } || aEnv?.Values.Any(aValue => aValue.Length > 16384) == true)
        {
            throw new RunPodApiException("RunPod answered HTTP 422. Request validation failed.", 422);
        }

        return Task.FromResult(TestRentedComputer.Pod?.Id == aPodId ? TestRentedComputer.Exec(aCommand) : new RunPodExecResult(1, string.Empty, "The test host never runs a command on RunPod.", false));
    }
}
