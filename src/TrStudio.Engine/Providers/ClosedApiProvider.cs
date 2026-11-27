using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Avatar;
using TrStudio.Engine.Domain.Video;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Providers;

/// <summary>
/// Closed-API aggregator <see cref="IGenerationProvider"/> (FN-051/BRD-42), gated to
/// <see cref="ProviderKind.ClosedApi"/> so it backs the Premium video tier (I2V + T2V) while the
/// resolver still matches exactly one provider per model. It adapts a hosted video-model aggregator
/// (fal.ai / Replicate / WaveSpeed shape): submit → poll → download. GRACEFUL DEGRADE: with no
/// closed-API key on Registry & providers (the EMPTY default) a submitted job resolves to a Failed status carrying
/// the actionable "aggregator not configured" message plus a remediation hint (REQ-FN-005 style)
/// instead of crashing; the live aggregator call is deferred until a real key is supplied, at which
/// point the configured path ... (REQ-FN-131) never emits a stand-in clip: until the real call is written the job fails with a
/// plain message, with or without a key.
/// </summary>
public class ClosedApiProvider : IGenerationProvider
{
    private readonly ClosedApiOptions objOptions;
    private readonly IAssetStorage objAssetStorage;
    private readonly IAssetRepository objAssetRepository;
    private readonly ILogger<ClosedApiProvider> objLogger;
    private readonly ConcurrentDictionary<Guid, ClosedApiExecution> objExecutions = new();

    /// <summary>
    /// Initialises the provider.
    /// </summary>
    /// <param name="aOptions">Closed-API options carrying the aggregator API key (empty by default).</param>
    /// <param name="aAssetStorage">Local object store receiving the output binary.</param>
    /// <param name="aAssetRepository">Asset metadata persistence.</param>
    /// <param name="aLogger">Structured logger (never logs the API key).</param>
    public ClosedApiProvider(
        ClosedApiOptions aOptions,
        IAssetStorage aAssetStorage,
        IAssetRepository aAssetRepository,
        ILogger<ClosedApiProvider> aLogger)
    {
        objOptions = aOptions;
        objAssetStorage = aAssetStorage;
        objAssetRepository = aAssetRepository;
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public bool Supports(GenerationTaskType aTask, RegistryModel aModel)
        => aModel.ProviderKind == ProviderKind.ClosedApi;

    /// <inheritdoc />
    public Task<Guid> SubmitAsync(GenerationJob aJob, CancellationToken aCancellationToken)
    {
        var vExecution = new ClosedApiExecution();
        objExecutions[aJob.JobId] = vExecution;

        if (!objOptions.IsConfigured)
        {
            // Graceful degrade: no crash — the job fails with an actionable remediation (FN-051).
            vExecution.Status = new JobStatus(
                JobState.Failed, 0, null,
                ClosedApiOptions.NotConfiguredMessage,
                "Enter the closed-API key (fal.ai / Replicate / WaveSpeed) on Registry & providers, or route this job to the Fast (local) or High (RunPod) tier.");
            objLogger.LogWarning("ClosedApi job {JobId} rejected: aggregator not configured", aJob.JobId);
            return Task.FromResult(aJob.JobId);
        }

        // REQ-FN-131: the live aggregator call is not written, and no stand-in clip may reach a user.
        vExecution.Status = new JobStatus(
            JobState.Failed, 0, null,
            "TrStudio cannot make clips through fal.ai yet. Connect Venice for clips instead.",
            "Open Registry and Providers, press Add provider and connect Venice.");
        objLogger.LogWarning("ClosedApi job {JobId} not run: the live aggregator call is not written", aJob.JobId);
        return Task.FromResult(aJob.JobId);
    }

    /// <inheritdoc />
    public Task<JobStatus> GetStatusAsync(Guid aJobId, CancellationToken aCancellationToken)
    {
        if (!objExecutions.TryGetValue(aJobId, out var vExecution))
        {
            throw new InvalidOperationException($"Job '{aJobId}' was not submitted to this provider instance.");
        }

        return Task.FromResult(vExecution.Status);
    }

    /// <inheritdoc />
    public Task<AssetReference> GetResultAsync(Guid aJobId, CancellationToken aCancellationToken)
    {
        if (!objExecutions.TryGetValue(aJobId, out var vExecution) || vExecution.Result is null)
        {
            throw new InvalidOperationException($"Job '{aJobId}' has not completed successfully.");
        }

        return Task.FromResult(vExecution.Result);
    }

    /// <inheritdoc />
    public Task<decimal> EstimateCostAsync(GenerationJob aJob, CancellationToken aCancellationToken)
        => Task.FromResult(0m); // The orchestrator prices closed-API jobs through the registry cost block.

    /// <summary>Mutable in-memory execution record for one submitted closed-API job.</summary>
    private sealed class ClosedApiExecution
    {
        public JobStatus Status { get; set; } = new(JobState.Running, 0, null, null, null);
        public AssetReference? Result { get; set; }
    }
}
