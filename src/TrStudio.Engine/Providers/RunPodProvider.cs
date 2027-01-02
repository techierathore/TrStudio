using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.RunPod;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Providers;

/// <summary>
/// RunPod serverless <see cref="IGenerationProvider"/> (REQ-FN-028/BRD-12). TrStudio cannot read the result of such a run yet, so this direct way
/// orders nothing: a job ends with one plain sentence before anything is sent (REQ-NFR-007). A run that was ordered by an earlier version is still
/// followed to its end under its number, and — when auto idle-stop is on — the endpoint is scaled to zero after it. The ComfyUI computer rented from
/// RunPod is another way and not touched by this.
/// </summary>
public class RunPodProvider : IGenerationProvider, IResumableGenerationProvider, IResultKeeper
{
    /// <summary>Why nothing is ordered.</summary>
    public const string OrdersNothingMessage = "TrStudio cannot fetch a result from RunPod's direct way yet, so nothing was ordered and nothing costs money. Choose a model on this Mac, or rent a ComfyUI computer on RunPod.";

    /// <summary>The end of a run that was ordered before.</summary>
    public const string CannotReadMessage = "RunPod finished the run, but TrStudio cannot read its result yet. Look for it in your RunPod account.";

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    private readonly IRunPodClient objClient;
    private readonly RunPodOptions objOptions;
    private readonly ILogger<RunPodProvider> objLogger;
    private readonly ConcurrentDictionary<Guid, RunPodExecution> objExecutions = new();

    /// <summary>
    /// Initialises the provider.
    /// </summary>
    /// <param name="aClient">The RunPod REST client seam.</param>
    /// <param name="aOptions">Shared RunPod options (config + idle-stop toggle).</param>
    /// <param name="aAssetStorage">Where files are stored; for the day RunPod's results can be read.</param>
    /// <param name="aAssetRepository">The rows of stored files; for the same day.</param>
    /// <param name="aLogger">Structured logger (never logs the API key).</param>
    public RunPodProvider(
        IRunPodClient aClient,
        RunPodOptions aOptions,
        IAssetStorage aAssetStorage,
        IAssetRepository aAssetRepository,
        ILogger<RunPodProvider> aLogger)
    {
        objClient = aClient;
        objOptions = aOptions;
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public bool Supports(GenerationTaskType aTask, RegistryModel aModel)
        => aModel.ProviderKind == ProviderKind.RunPod;

    /// <inheritdoc />
    public Task<Guid> SubmitAsync(GenerationJob aJob, CancellationToken aCancellationToken)
    {
        var vExecution = new RunPodExecution();
        objExecutions[aJob.JobId] = vExecution;

        if (!objOptions.IsConfigured)
        {
            // Graceful degrade: no crash — the job fails with an actionable remediation.
            vExecution.Status = new JobStatus(
                JobState.Failed,
                0,
                null,
                aJob.Task == GenerationTaskType.LipSync ? TrStudio.Models.Contracts.AvatarTierMessages.High : RunPodOptions.NotConfiguredMessage,
                "Enter the RunPod key and endpoint id on Registry & providers, or run this job on the free local (Fast) tier.") { NothingOrdered = true };
            objLogger.LogWarning("RunPod job {JobId} rejected: provider not configured", aJob.JobId);
            return Task.FromResult(aJob.JobId);
        }

        vExecution.Status = new JobStatus(JobState.Failed, 0, null, OrdersNothingMessage, null) { NothingOrdered = true };
        return Task.FromResult(aJob.JobId);
    }

    /// <inheritdoc />
    public string? GetProviderRef(Guid aJobId) => objExecutions.TryGetValue(aJobId, out var vExecution) ? vExecution.RunId : null;

    /// <inheritdoc />
    public Task<bool> ResumeAsync(GenerationJob aJob, string aProviderRef, CancellationToken aCancellationToken)
    {
        if (!objOptions.IsConfigured || string.IsNullOrWhiteSpace(aProviderRef))
        {
            return Task.FromResult(false);
        }

        var vExecution = new RunPodExecution { RunId = aProviderRef, Status = new JobStatus(JobState.Running, 5, null, null, null) };
        objExecutions[aJob.JobId] = vExecution;
        _ = Task.Run(() => FollowAsync(aJob, vExecution), CancellationToken.None);
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public bool HasUnsaved(Guid aJobId) => false; // RunPod keeps the run, so its result is fetched again under its number.

    /// <inheritdoc />
    public bool HasArrived(Guid aJobId) => objExecutions.TryGetValue(aJobId, out var vExecution) && vExecution.IsDone;

    /// <inheritdoc />
    public void LetGo(Guid aJobId)
    {
        // Nothing is held in memory.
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
        throw new InvalidOperationException($"Job '{aJobId}' has no result TrStudio can read.");
    }

    /// <inheritdoc />
    public Task<decimal> EstimateCostAsync(GenerationJob aJob, CancellationToken aCancellationToken)
        => Task.FromResult(0m); // The orchestrator prices RunPod jobs through ICostEstimator (registry cost block).

    /// <summary>Follows a run that was ordered before. Nothing here orders one.</summary>
    private async Task FollowAsync(GenerationJob aJob, RunPodExecution aExecution)
    {
        try
        {
            while (true)
            {
                await Task.Delay(PollInterval).ConfigureAwait(false);
                var vStatus = await objClient.GetRunStatusAsync(aExecution.RunId!, CancellationToken.None).ConfigureAwait(false);
                var vToken = (vStatus.Status ?? string.Empty).ToUpperInvariant();
                aExecution.IsDone |= vToken is "COMPLETED";

                if (vToken is "COMPLETED")
                {
                    // REQ-FN-131: the result is not read yet, and nothing ever stands in for it.
                    aExecution.Status = new JobStatus(
                        JobState.Failed, aExecution.Status.Progress, null,
                        aJob.Task == GenerationTaskType.LipSync ? "RunPod finished the run, but TrStudio cannot read a talking-head clip from RunPod yet. Use Premium with HeyGen for now." : CannotReadMessage,
                        null);
                    await IdleStopIfEnabledAsync().ConfigureAwait(false);
                    return;
                }

                if (vToken is "FAILED" or "CANCELLED" or "TIMED_OUT")
                {
                    var vFailure = vStatus.Error ?? $"RunPod run ended in state '{vStatus.Status}'.";
                    aExecution.Status = new JobStatus(
                        JobState.Failed, aExecution.Status.Progress, null, vFailure,
                        "Retry the job; if it persists, verify the RunPod endpoint and API key under Admin > RunPod.");
                    await IdleStopIfEnabledAsync().ConfigureAwait(false);
                    return;
                }

                aExecution.Status = new JobStatus(JobState.Running, Math.Clamp(vStatus.Progress, 1, 99), null, null, null);
            }
        }
        catch (Exception vException)
        {
            objLogger.LogError(vException, "RunPod execution failed for job {JobId}", aJob.JobId);
            aExecution.Status = new JobStatus(
                JobState.Failed, aExecution.Status.Progress, null,
                $"RunPod execution error: {vException.Message}",
                "Retry the job; if it persists, verify the RunPod endpoint and API key under Admin > RunPod.")
            {
                IsMade = aExecution.IsDone
            };
        }
    }

    private async Task IdleStopIfEnabledAsync()
    {
        if (!objOptions.AutoIdleStop)
        {
            return;
        }

        try
        {
            // Scale-to-zero after an idle job so the endpoint stops incurring cost (REQ-FN-028).
            await objClient.SetMinWorkersAsync(0, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            objLogger.LogWarning(vException, "RunPod auto idle-stop request failed");
        }
    }

    /// <summary>Mutable in-memory execution record for one submitted RunPod job.</summary>
    private sealed class RunPodExecution
    {
        public JobStatus Status { get; set; } = new(JobState.Running, 0, null, null, null);
        public string? RunId { get; set; }
        public bool IsDone { get; set; }
    }
}
