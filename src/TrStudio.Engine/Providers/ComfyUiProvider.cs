using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.Jobs;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Providers;

/// <summary>
/// ComfyUI <see cref="IGenerationProvider"/> (FN-045/046/BRD-36/37): one provider serves every ComfyUI-backed registry model.
/// It runs ONE call at a time for the whole app (<see cref="ComfyRunGate"/>), and before it sends it also waits while ComfyUI's
/// own queue shows another job (someone else using it). It uploads the input pictures a model needs (start picture,
/// reference picture), sends the graph, follows <c>/history</c> until ComfyUI says success or error, downloads every output
/// and stores it through the engine's asset storage. A refusal (400 with <c>node_errors</c>) or an execution error is turned
/// into a plain message naming the node and the input. While the job runs it samples <c>/system_stats</c> every 2 seconds and
/// keeps the peak RAM and torch graphics memory for the call record. With no <c>ComfyUI:BaseUrl</c> a submitted job resolves
/// to a Failed status with an actionable "not configured" message instead of crashing.
/// </summary>
public class ComfyUiProvider : IGenerationProvider, IResumableGenerationProvider, IResultKeeper
{
    /// <summary>The note shown while another job uses ComfyUI.</summary>
    public const string BusyNote = "Waiting: ComfyUI is busy with another job";

    /// <summary>The named HTTP client used for ComfyUI REST calls.</summary>
    public const string HttpClientName = ComfyApiClient.HttpClientName;

    private readonly IRegistryRepository objRegistryRepository;
    private readonly IComfyWorkflowRepository objWorkflowRepository;
    private readonly ComfyGraphBuilder objGraphBuilder;
    private readonly ComfyDependencyScanner objDependencyScanner;
    private readonly ComfyUiOptions objOptions;
    private readonly ComfyApiClient objClient;
    private readonly ComfyAssetIo? objAssetIo;
    private readonly JobQueueStore? objQueueStore;
    private readonly ProviderCallMetricsStore? objMetricsStore;
    private readonly ComfyRunGate objGate;
    private readonly ILogger<ComfyUiProvider> objLogger;
    private readonly IComfyServerResolver? objServers;
    private readonly RunPodComputerService? objRunPod;
    private readonly IChatReachRule? objChatReach;
    private readonly ConcurrentDictionary<Guid, ComfyExecution> objExecutions = new();

    /// <summary>The name in a job's params that carries the ComfyUI server it goes to (REQ-FN-165); none means the default.</summary>
    public const string ServerIdParam = "comfyServerId";

    /// <summary>The name in a job's params that carries that server's name, for the run card.</summary>
    public const string ServerNameParam = "comfyServerName";

    /// <summary>Reads the server id a job's params name, or null.</summary>
    /// <param name="aParamsJson">The job's params document.</param>
    /// <returns>The id, or null.</returns>
    public static Guid? ReadServerId(string? aParamsJson)
    {
        if (string.IsNullOrWhiteSpace(aParamsJson))
        {
            return null;
        }

        try
        {
            using var vDocument = JsonDocument.Parse(aParamsJson);
            return vDocument.RootElement.ValueKind == JsonValueKind.Object
                && vDocument.RootElement.TryGetProperty(ServerIdParam, out var vId)
                && vId.ValueKind == JsonValueKind.String
                && Guid.TryParse(vId.GetString(), out var vGuid)
                    ? vGuid
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Initialises the provider.
    /// </summary>
    /// <param name="aRegistryRepository">Registry data access (resolves the model's pinned version ref).</param>
    /// <param name="aWorkflowRepository">Workflow/version data access (loads the graph and its mapping).</param>
    /// <param name="aGraphBuilder">Builds the exact submitted <c>/prompt</c> JSON.</param>
    /// <param name="aDependencyScanner">Detects missing custom nodes / model files for the debug log.</param>
    /// <param name="aOptions">ComfyUI options (base URL, timeout).</param>
    /// <param name="aHttpClientFactory">Factory for the named ComfyUI HTTP client.</param>
    /// <param name="aLogger">Structured logger.</param>
    /// <param name="aAssetIo">Reads input pictures and stores outputs; without it a job that needs either fails with a plain message.</param>
    /// <param name="aQueueStore">Keeps ComfyUI's job id with the job so it can be looked up again after a restart.</param>
    /// <param name="aMetricsStore">Where the peak memory and timings of a call are left for the call record.</param>
    /// <param name="aGate">The one-at-a-time gate; the process-wide one when null.</param>
    /// <param name="aServers">Finds the ComfyUI server a job names (REQ-FN-165); without it every job goes to the one address in the options.</param>
    /// <param name="aRunPod">Renews the rented computer's idle time while it still has this prompt.</param>
    /// <param name="aChatReach">Keeps what was brought from a chat where that chat allows it (REQ-UI-221).</param>
    public ComfyUiProvider(
        IRegistryRepository aRegistryRepository,
        IComfyWorkflowRepository aWorkflowRepository,
        ComfyGraphBuilder aGraphBuilder,
        ComfyDependencyScanner aDependencyScanner,
        ComfyUiOptions aOptions,
        IHttpClientFactory aHttpClientFactory,
        ILogger<ComfyUiProvider> aLogger,
        ComfyAssetIo? aAssetIo = null,
        JobQueueStore? aQueueStore = null,
        ProviderCallMetricsStore? aMetricsStore = null,
        ComfyRunGate? aGate = null,
        IComfyServerResolver? aServers = null,
        RunPodComputerService? aRunPod = null,
        IChatReachRule? aChatReach = null)
    {
        objChatReach = aChatReach;
        objRunPod = aRunPod;
        objServers = aServers;
        objRegistryRepository = aRegistryRepository;
        objWorkflowRepository = aWorkflowRepository;
        objGraphBuilder = aGraphBuilder;
        objDependencyScanner = aDependencyScanner;
        objOptions = aOptions;
        objClient = new ComfyApiClient(aHttpClientFactory, aOptions);
        objAssetIo = aAssetIo;
        objQueueStore = aQueueStore;
        objMetricsStore = aMetricsStore;
        objGate = aGate ?? ComfyRunGate.Shared;
        objLogger = aLogger;
    }

    /// <summary>How often ComfyUI's history is read while a job runs.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>How often ComfyUI's queue is read while waiting for another job to finish.</summary>
    public TimeSpan QueuePollInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>How often memory is sampled while a job runs.</summary>
    public TimeSpan MemorySampleInterval { get; init; } = TimeSpan.FromSeconds(2);

    internal Func<DateTime> UtcNow { get; init; } = () => DateTime.UtcNow;

    /// <inheritdoc />
    // Owns every ComfyUi-kind model EXCEPT lip-sync avatar workflows, which AvatarProvider claims —
    // the LipSync task is the discriminator that keeps the resolver to exactly one match per model.
    public bool Supports(GenerationTaskType aTask, RegistryModel aModel)
        => aModel.ProviderKind == ProviderKind.ComfyUi && aTask != GenerationTaskType.LipSync;

    /// <inheritdoc />
    public async Task<Guid> SubmitAsync(GenerationJob aJob, CancellationToken aCancellationToken)
    {
        var vExecution = new ComfyExecution(aJob);
        objExecutions[aJob.JobId] = vExecution;

        // Resolve the model's pinned workflow graph and its mapping up front so the debug view has the
        // exact submitted JSON even when the run degrades.
        var (vGraphJson, vSpecs) = await ResolveGraphAsync(aJob.ModelId, aCancellationToken).ConfigureAwait(false);
        vExecution.Specs = vSpecs;
        vExecution.SubmittedJson = objGraphBuilder.BuildSubmittedJson(vGraphJson ?? "{}", aJob.ParamsJson);

        if (vGraphJson is null)
        {
            vExecution.Status = new JobStatus(
                JobState.Failed, 0, null,
                $"ComfyUI model '{aJob.ModelId}' has no pinned workflow version to run.",
                "Pin a known-good workflow version to the model under Admin > ComfyUI before running it.") { NothingOrdered = true };
            return aJob.JobId;
        }

        vExecution.Server = await ResolveServerAsync(aJob.ParamsJson, aCancellationToken).ConfigureAwait(false);
        if (vExecution.Server is null && objOptions.IsConfigured && ChatMaterial.Read(aJob.ParamsJson) is not null)
        {
            // Without a list there is the one address of the settings. What comes from a chat keeps the one it was asked about, also when that changes while it waits.
            vExecution.Server = new ComfyServerContext(Guid.Empty, "ComfyUI", objOptions.BaseUrl, string.Empty, string.Empty);
        }

        bool vConfigured;
        string? vNotThere;
        using (vExecution.Server is null ? null : ComfyServerScope.Enter(vExecution.Server))
        {
            vConfigured = objOptions.IsConfigured;

            // REQ-UI-221: inside the scope the rule is asked for the very server that was read here. The whole job goes to that one and to no other.
            vNotThere = !vConfigured || objChatReach is null ? null
                : await objChatReach.RefusalAsync(new RegistryModel { Id = aJob.ModelId, ProviderKind = ProviderKind.ComfyUi }, aJob.ParamsJson, aJob.UserId, aCancellationToken).ConfigureAwait(false);
        }

        if (vNotThere is not null)
        {
            vExecution.Status = new JobStatus(JobState.Failed, 0, null, vNotThere, null) { NothingOrdered = true };
            return aJob.JobId;
        }

        if (!vConfigured)
        {
            // Graceful degrade: no crash — the job fails with an actionable remediation. Missing
            // dependencies are still detected and logged for the debug view (FN-046/047).
            var vDependencies = objDependencyScanner.Scan(vGraphJson);
            vExecution.Status = new JobStatus(
                JobState.Failed, 0, null,
                ComfyUiOptions.NotConfiguredMessage,
                "Add a ComfyUI server on Hardware & Setup, or route this model to the RunPod (High) tier.") { NothingOrdered = true };
            objLogger.LogWarning(
                "ComfyUI job {JobId} degraded (not configured). Missing custom nodes: {CustomNodes}; missing model files: {ModelFiles}",
                aJob.JobId,
                string.Join(", ", vDependencies.MissingCustomNodes.Select(aDependency => aDependency.Name)),
                string.Join(", ", vDependencies.MissingModelFiles.Select(aDependency => aDependency.Name)));
            return aJob.JobId;
        }

        vExecution.Status = new JobStatus(JobState.Running, 1, null, null, null);
        _ = Task.Run(() => RunAsync(vExecution, vGraphJson), CancellationToken.None);
        return aJob.JobId;
    }

    /// <summary>
    /// Runs a graph that is not (yet) a registered model, through the very same path a job takes: the gate (one call at a time),
    /// the wait while ComfyUI is busy, the picture upload, the prompt, the history, the download and the storing of the result.
    /// Used by the import screen's real test run. Returns at once; follow it with <see cref="GetStatusAsync"/>, <see cref="GetNote"/>
    /// and <see cref="GetResultAsync"/>, and read the timings and peak memory from the metrics store.
    /// </summary>
    /// <param name="aJob">The job (its <c>ParamsJson</c> carries the values and picture asset ids; <c>SeedUsed</c> the seed).</param>
    /// <param name="aGraphJson">The API-format graph.</param>
    /// <param name="aSpecs">The mapping of controls to graph inputs.</param>
    /// <returns>The job id.</returns>
    public Guid SubmitGraph(GenerationJob aJob, string aGraphJson, IReadOnlyList<ModelParamSpec> aSpecs)
    {
        // The server of the call in progress (the import screen's pick, REQ-FN-165); the run goes on in a task that keeps it.
        var vExecution = new ComfyExecution(aJob) { Specs = aSpecs, Server = ComfyServerScope.Current };
        objExecutions[aJob.JobId] = vExecution;
        if (!objOptions.IsConfigured)
        {
            vExecution.Status = new JobStatus(JobState.Failed, 0, null, ComfyUiOptions.NotConfiguredMessage,
                "Connect ComfyUI in Hardware and Setup first.");
            return aJob.JobId;
        }

        vExecution.Status = new JobStatus(JobState.Running, 1, null, null, null);
        _ = Task.Run(() => RunAsync(vExecution, aGraphJson), CancellationToken.None);
        return aJob.JobId;
    }

    /// <summary>The metrics the provider left for a call (timings and peak memory), or null when none.</summary>
    /// <param name="aJobId">The job id.</param>
    /// <returns>The metrics.</returns>
    public ProviderCallMetrics? GetMetrics(Guid aJobId) => objMetricsStore?.Get(aJobId);

    /// <inheritdoc />
    public string? GetProviderRef(Guid aJobId)
        => objExecutions.TryGetValue(aJobId, out var vExecution) ? vExecution.PromptId : null;

    /// <inheritdoc />
    public bool HasUnsaved(Guid aJobId) => false; // ComfyUI keeps its files, so what is missing is fetched from it again.

    /// <inheritdoc />
    public bool HasArrived(Guid aJobId) => objExecutions.TryGetValue(aJobId, out var vExecution) && vExecution.IsMade;

    /// <inheritdoc />
    public void LetGo(Guid aJobId)
    {
        // Nothing is held in memory.
    }

    /// <summary>
    /// Re-attaches to a job ComfyUI already has (the app was closed while it ran): true when ComfyUI still lists it in its
    /// queue or its history, so polling goes on instead of sending it again; false when it knows nothing of it, so the
    /// caller sends the job again.
    /// </summary>
    /// <param name="aJob">The stored job.</param>
    /// <param name="aProviderRef">ComfyUI's job id, stored when the job was sent.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>True when polling can go on.</returns>
    public async Task<bool> ResumeAsync(GenerationJob aJob, string aProviderRef, CancellationToken aCancellationToken)
    {
        var vServer = await ResolveServerAsync(aJob.ParamsJson, aCancellationToken).ConfigureAwait(false);
        using var vScope = vServer is null ? null : ComfyServerScope.Enter(vServer);
        if (string.IsNullOrWhiteSpace(aProviderRef) || !objOptions.IsConfigured)
        {
            return false;
        }

        try
        {
            ComfyHistoryResult? vHistory;
            if (vServer?.IsRunPod == true)
            {
                var vProbe = await objClient.ProbeRentedPromptAsync(aProviderRef, aCancellationToken).ConfigureAwait(false);
                vHistory = vProbe.End;
                if (vHistory is null && !vProbe.Active)
                {
                    return false;
                }
            }
            else
            {
                vHistory = await objClient.GetHistoryAsync(aProviderRef, aCancellationToken).ConfigureAwait(false);
                if (vHistory is null && !(await objClient.GetQueueAsync(aCancellationToken).ConfigureAwait(false)).Busy)
                {
                    return false;
                }
            }

            var vExecution = new ComfyExecution(aJob) { PromptId = aProviderRef, Server = vServer, Status = new JobStatus(JobState.Running, 10, null, null, null) };
            objExecutions[aJob.JobId] = vExecution;
            _ = Task.Run(() => FinishResumedAsync(vExecution, vHistory), CancellationToken.None);
            objLogger.LogInformation("ComfyUI job {JobId} re-attached to ComfyUI job {PromptId}", aJob.JobId, aProviderRef);
            return true;
        }
        catch (Exception vException) when (!aCancellationToken.IsCancellationRequested && vException is ComfyApiException or JsonException or OperationCanceledException)
        {
            objLogger.LogWarning("ComfyUI job {JobId} could not be looked up again: {Message}", aJob.JobId, vException.Message);
            return false;
        }
    }

    /// <inheritdoc />
    public Task<JobStatus> GetStatusAsync(Guid aJobId, CancellationToken aCancellationToken)
    {
        if (!objExecutions.TryGetValue(aJobId, out var vExecution))
        {
            // The app was restarted since this job was sent: say so plainly so the caller sends it again.
            return Task.FromResult(new JobStatus(
                JobState.Failed, 0, null,
                "TrStudio lost track of this ComfyUI job (the app was restarted). It is sent again.",
                "Run the job again."));
        }

        return Task.FromResult(vExecution.Status);
    }

    /// <summary>The plain note about what the job is doing now, e.g. <see cref="BusyNote"/>; null when none.</summary>
    /// <param name="aJobId">The job id.</param>
    /// <returns>The note.</returns>
    public string? GetNote(Guid aJobId) => objExecutions.TryGetValue(aJobId, out var vExecution) ? vExecution.Note : null;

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
        => Task.FromResult(0m); // Local MPS is free; RunPod-tier ComfyUI is priced via ICostEstimator (registry cost block).

    private async Task<ComfyServerContext?> ResolveServerAsync(string? aParamsJson, CancellationToken aCancellationToken)
        => objServers is null ? ComfyServerScope.Current : await objServers.ResolveAsync(ReadServerId(aParamsJson), aCancellationToken).ConfigureAwait(false);

    private async Task<(string? Graph, IReadOnlyList<ModelParamSpec> Specs)> ResolveGraphAsync(string aModelId, CancellationToken aCancellationToken)
    {
        var vModel = await objRegistryRepository.GetAsync(aModelId, aCancellationToken).ConfigureAwait(false);
        // A model read from a server carries its own workflow (REQ-UI-193).
        if (ServerModels.FromRef(vModel?.WorkflowRef) is { } vOwn)
        {
            return (vOwn.Graph, vOwn.Specs);
        }

        if (vModel is null || string.IsNullOrWhiteSpace(vModel.WorkflowRef) || !Guid.TryParse(vModel.WorkflowRef, out var vVersionId))
        {
            return (null, Array.Empty<ModelParamSpec>());
        }

        var vVersion = await objWorkflowRepository.GetVersionAsync(vVersionId, aCancellationToken).ConfigureAwait(false);
        if (vVersion is null)
        {
            return (null, Array.Empty<ModelParamSpec>());
        }

        // The stored version carries the mapping to workflow inputs; the registry row hides it from creators.
        IReadOnlyList<ModelParamSpec> vSpecs = vModel.Params;
        if (!string.IsNullOrWhiteSpace(vVersion.MappedParamsJson))
        {
            try
            {
                var vStored = JsonSerializer.Deserialize<List<ModelParamSpec>>(vVersion.MappedParamsJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                if (vStored is { Count: > 0 })
                {
                    vSpecs = vStored;
                }
            }
            catch (JsonException)
            {
                // A malformed mapping leaves the registry params in place; only direct {node}.{input} params then apply.
            }
        }

        return (vVersion.GraphJson, vSpecs);
    }

    // ---- the run ----

    private async Task RunAsync(ComfyExecution aExecution, string aGraphJson)
    {
        var vJob = aExecution.Job;
        using var vScope = aExecution.Server is null ? null : ComfyServerScope.Enter(aExecution.Server);
        var vTimeout = TimeSpan.FromMinutes(Math.Max(1, objOptions.JobTimeoutMinutes));
        var vDeadline = UtcNow() + vTimeout;
        var vHoldsGate = false;
        using var vSamplerStop = new CancellationTokenSource();
        Task? vSampler = null;
        try
        {
            aExecution.Note = BusyNote;
            await objGate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            vHoldsGate = true;

            // Someone else may be using ComfyUI (a browser tab, another app): wait until its queue is empty.
            await WaitForQuietQueueAsync(aExecution, vDeadline).ConfigureAwait(false);

            aExecution.Note = "Sending the input pictures to ComfyUI";
            var vPictureNames = await UploadPicturesAsync(aExecution).ConfigureAwait(false);

            var vGraph = BuildGraph(aExecution, aGraphJson, vPictureNames);
            aExecution.SubmittedJson = vGraph.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

            vSampler = SampleMemoryAsync(aExecution, vSamplerStop.Token);
            aExecution.RequestSentUtc = DateTime.UtcNow;
            aExecution.BytesSent += System.Text.Encoding.UTF8.GetByteCount(aExecution.SubmittedJson);
            aExecution.Note = "ComfyUI is working";
            aExecution.IsSent = true;
            aExecution.PromptId = await objClient.PostPromptAsync(vGraph.ToJsonString(), "trstudio-" + vJob.JobId.ToString("N"), CancellationToken.None).ConfigureAwait(false);
            aExecution.Status = new JobStatus(JobState.Running, 10, null, null, null);
            await RememberPromptIdAsync(vJob, aExecution.PromptId).ConfigureAwait(false);

            await FinishAsync(aExecution, vDeadline).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is ComfyApiException or InvalidOperationException or JsonException or IOException or HttpRequestException)
        {
            Fail(aExecution, vException.Message);
        }
        catch (Exception vException)
        {
            objLogger.LogError(vException, "ComfyUI job {JobId} failed unexpectedly", vJob.JobId);
            Fail(aExecution, $"The ComfyUI run failed: {vException.Message}");
        }
        finally
        {
            await vSamplerStop.CancelAsync().ConfigureAwait(false);
            if (vSampler is not null)
            {
                await vSampler.ConfigureAwait(false);
            }

            if (vHoldsGate)
            {
                objGate.Release();
            }
        }
    }

    private async Task FinishResumedAsync(ComfyExecution aExecution, ComfyHistoryResult? aHistory)
    {
        using var vScope = aExecution.Server is null ? null : ComfyServerScope.Enter(aExecution.Server);
        var vDeadline = UtcNow() + TimeSpan.FromMinutes(Math.Max(1, objOptions.JobTimeoutMinutes));
        using var vSamplerStop = new CancellationTokenSource();
        var vSampler = SampleMemoryAsync(aExecution, vSamplerStop.Token);
        aExecution.RequestSentUtc = aExecution.Job.StartedUtc ?? DateTime.UtcNow;
        try
        {
            await FinishAsync(aExecution, vDeadline, aHistory).ConfigureAwait(false);
        }
        catch (Exception vException)
        {
            Fail(aExecution, vException.Message);
        }
        finally
        {
            await vSamplerStop.CancelAsync().ConfigureAwait(false);
            await vSampler.ConfigureAwait(false);
        }
    }

    private async Task WaitForQuietQueueAsync(ComfyExecution aExecution, DateTime aDeadline)
    {
        while (true)
        {
            var vQueue = await objClient.GetQueueAsync(CancellationToken.None).ConfigureAwait(false);
            if (!vQueue.Busy)
            {
                return;
            }

            aExecution.Note = BusyNote;
            if (UtcNow() >= aDeadline)
            {
                throw new ComfyApiException("ComfyUI stayed busy with another job, so this one was not sent. Try again when ComfyUI is free.");
            }

            await Task.Delay(QueuePollInterval).ConfigureAwait(false);
        }
    }

    private async Task<Dictionary<string, string>> UploadPicturesAsync(ComfyExecution aExecution)
    {
        var vNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var vParams = ComfyParamApplier.ParseParams(aExecution.Job.ParamsJson);
        foreach (var vSpec in ComfyParamApplier.PictureSpecs(aExecution.Specs))
        {
            var vId = ComfyParamApplier.PictureId(vSpec, vParams);
            if (vId is null)
            {
                if (vSpec.Required)
                {
                    throw new InvalidOperationException($"This model needs a picture ({vSpec.Label ?? vSpec.Key}) and none was given.");
                }

                continue;
            }

            if (objAssetIo is null)
            {
                throw new InvalidOperationException("The input picture cannot be read: asset storage is not available.");
            }

            var (vBytes, vFileName) = await objAssetIo.LoadInputAsync(vId.Value, aExecution.Job.UserId, CancellationToken.None).ConfigureAwait(false);
            aExecution.BytesSent += vBytes.Length;
            vNames[vSpec.Key] = await objClient.UploadImageAsync(vBytes, vFileName, CancellationToken.None).ConfigureAwait(false);
        }

        return vNames;
    }

    private JsonObject BuildGraph(ComfyExecution aExecution, string aGraphJson, Dictionary<string, string> aPictureNames)
    {
        // Direct {NodeId}.{InputName} params first (the debug path), then the model's mapped params.
        var vSeed = aExecution.Job.SeedUsed ?? Random.Shared.NextInt64(1, 1L << 40);
        return ComfyParamApplier.BuildGraph(objGraphBuilder, aGraphJson, aExecution.Specs, aExecution.Job.ParamsJson, aPictureNames, vSeed);
    }

    private async Task RememberPromptIdAsync(GenerationJob aJob, string aPromptId)
    {
        if (objQueueStore is null)
        {
            return;
        }

        try
        {
            await objQueueStore.KeepProviderRefAsync(aJob, aPromptId).ConfigureAwait(false);
        }
        catch (Exception vException)
        {
            // Not being able to remember the id only costs the re-attach after a restart.
            objLogger.LogWarning("The ComfyUI job id for job {JobId} could not be kept: {Message}", aJob.JobId, vException.Message);
        }
    }

    private async Task<ComfyHistoryResult> WaitForLocalPromptAsync(string aPromptId, DateTime aDeadline)
    {
        ComfyHistoryResult? vEnd;
        var vMisses = 0;
        while (true)
        {
            try
            {
                vEnd = await objClient.GetHistoryAsync(aPromptId, CancellationToken.None).ConfigureAwait(false);
                vMisses = 0;
            }
            catch (ComfyApiException) when (++vMisses < 5)
            {
                // ComfyUI is busy loading a model and slow to answer; the job itself is not lost. Ask again.
                vEnd = null;
            }

            if (vEnd is not null)
            {
                return vEnd;
            }

            if (UtcNow() >= aDeadline)
            {
                throw new ComfyApiException($"ComfyUI did not finish within {objOptions.JobTimeoutMinutes} minutes, so TrStudio gave up waiting. Check ComfyUI's own window for a stuck step.");
            }

            await Task.Delay(PollInterval).ConfigureAwait(false);
        }
    }

    // REQ-FN-169: a long render is healthy as long as ComfyUI still names our prompt.
    // Empty replies, unrelated jobs and failed reads all consume the same grace period.
    private async Task<ComfyHistoryResult> WaitForRentedPromptAsync(ComfyExecution aExecution, string aPodId)
    {
        var vLastSeen = UtcNow();
        var vNextTouch = vLastSeen;
        while (true)
        {
            var vActive = false;
            try
            {
                var vProbe = await objClient.ProbeRentedPromptAsync(aExecution.PromptId!, CancellationToken.None).ConfigureAwait(false);
                if (vProbe.End is not null)
                {
                    return vProbe.End;
                }

                vActive = vProbe.Active;
            }
            catch (Exception vException) when (vException is ComfyApiException or JsonException or OperationCanceledException)
            {
                // Neither endpoint confirmed the prompt this time.
            }

            var vNow = UtcNow();
            if (vActive)
            {
                vLastSeen = vNow;
                aExecution.Note = "ComfyUI is working on the RunPod computer";
                if (objRunPod is not null && vNow >= vNextTouch)
                {
                    try
                    {
                        await objRunPod.TouchAsync(aPodId).ConfigureAwait(false);
                        vNextTouch = vNow.AddSeconds(20);
                    }
                    catch (System.Data.Common.DbException)
                    {
                        objLogger.LogWarning("Could not renew the idle time for ComfyUI job {JobId}; will retry", aExecution.Job.JobId);
                    }
                }
            }
            else if (vNow - vLastSeen >= TimeSpan.FromMinutes(2))
            {
                throw new ComfyApiException("For 2 minutes the RunPod computer has not confirmed this job in ComfyUI's queue or history. Check the computer before trying again.");
            }
            else
            {
                aExecution.Note = "Checking the RunPod computer for this job";
            }

            await Task.Delay(QueuePollInterval).ConfigureAwait(false);
        }
    }

    /// <summary>Follows ComfyUI's history until the job ends, then downloads and stores every output.</summary>
    private async Task FinishAsync(ComfyExecution aExecution, DateTime aDeadline, ComfyHistoryResult? aHistory = null)
    {
        var vEnd = aHistory ?? (aExecution.Server is { IsRunPod: true } vServer
            ? await WaitForRentedPromptAsync(aExecution, vServer.RunPodPodId).ConfigureAwait(false)
            : await WaitForLocalPromptAsync(aExecution.PromptId!, aDeadline).ConfigureAwait(false));

        if (!vEnd.Success)
        {
            throw new ComfyApiException(vEnd.Error ?? "ComfyUI ended the job without a result.");
        }

        if (vEnd.Files.Count == 0)
        {
            throw new ComfyApiException("ComfyUI finished but made no picture, video or sound. Check that the workflow ends in a save step.");
        }

        if (objAssetIo is null)
        {
            throw new InvalidOperationException("The result cannot be stored: asset storage is not available.");
        }

        // From here on the work is done: when a file cannot be fetched or stored, the same run is asked for it again and nothing is made anew.
        aExecution.IsMade = true;
        aExecution.Note = "Saving the result";
        var vOutputs = vEnd.Files.Where(aFile => aFile.Type != "temp").ToList();
        var vStored = new List<GeneratedAsset>();
        foreach (var vFile in vOutputs)
        {
            // A file of this run that is stored already stays as it is; only a missing one is fetched.
            vStored.Add(await objAssetIo.StoreAsync(aExecution.Job, () => FetchAsync(aExecution, vFile), vFile, vStored.Count + 1, vOutputs.Count, CancellationToken.None).ConfigureAwait(false));
        }

        // Every file is there before the first one is listed: when the library cannot be written now, all of them are found again.
        var vSaved = new List<AssetReference>();
        foreach (var vOne in vStored)
        {
            vSaved.Add(await objAssetIo.AddAsync(vOne, CancellationToken.None).ConfigureAwait(false));
        }

        // The result is the clip for a video job, else the first picture; every other output stays stored with the job.
        var vPrimary = JobOutput.MainOf(aExecution.Job.Task, vSaved, aAsset => aAsset.Kind);
        if (vPrimary is null)
        {
            throw new ComfyApiException("ComfyUI finished but left only temporary previews, no saved result. Check that the workflow ends in a save step.");
        }

        aExecution.AnswerReceivedUtc = DateTime.UtcNow;
        aExecution.Result = vPrimary;
        // Publish before exposing success: consumers can finish even without a metrics store.
        Publish(aExecution);
        aExecution.Status = new JobStatus(JobState.Succeeded, 100, TimeSpan.Zero, null, null);
        aExecution.Note = null;
    }

    private async Task<byte[]> FetchAsync(ComfyExecution aExecution, ComfyOutputFile aFile)
    {
        var vBytes = await objClient.DownloadAsync(aFile, CancellationToken.None).ConfigureAwait(false);
        aExecution.BytesReceived += vBytes.Length;
        return vBytes;
    }

    private async Task SampleMemoryAsync(ComfyExecution aExecution, CancellationToken aStop)
    {
        while (!aStop.IsCancellationRequested)
        {
            try
            {
                var vSample = await objClient.GetMemoryAsync(aStop).ConfigureAwait(false);
                if (vSample is not null)
                {
                    aExecution.PeakMemoryGb = Math.Max(aExecution.PeakMemoryGb ?? 0m, vSample.RamUsedGb);
                    aExecution.PeakVramGb = Math.Max(aExecution.PeakVramGb ?? 0m, vSample.VramUsedGb);
                }
            }
            catch (OperationCanceledException) when (aStop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception vException) when (vException is ComfyApiException or JsonException or OperationCanceledException or InvalidOperationException or FormatException or OverflowException)
            {
                // A missed sample only lowers the peak a little; the job goes on.
            }

            try
            {
                await Task.Delay(MemorySampleInterval, aStop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void Fail(ComfyExecution aExecution, string aMessage)
    {
        objLogger.LogWarning("ComfyUI job {JobId} failed: {Message}", aExecution.Job.JobId, aMessage);
        aExecution.AnswerReceivedUtc ??= DateTime.UtcNow;
        aExecution.Note = null;
        Publish(aExecution);
        aExecution.Status = new JobStatus(
            JobState.Failed, aExecution.Status.Progress, null,
            aMessage,
            "Check that ComfyUI is running, that every model file the workflow names is installed (Admin > ComfyUI shows what is missing), and try again.")
        {
            NothingOrdered = aExecution is { PromptId: null, IsSent: false },
            IsMade = aExecution.IsMade
        };
    }

    private void Publish(ComfyExecution aExecution)
    {
        objMetricsStore?.Set(aExecution.Job.JobId, new ProviderCallMetrics(
            aExecution.RequestSentUtc,
            aExecution.AnswerReceivedUtc,
            aExecution.PeakMemoryGb,
            aExecution.PeakVramGb,
            aExecution.BytesSent,
            aExecution.BytesReceived));
    }

    /// <summary>Mutable in-memory execution record for one submitted ComfyUI job.</summary>
    private sealed class ComfyExecution
    {
        public ComfyExecution(GenerationJob aJob) => Job = aJob;

        public GenerationJob Job { get; }
        public ComfyServerContext? Server { get; set; }
        public volatile JobStatus Status = new(JobState.Running, 0, null, null, null);
        public volatile AssetReference? Result;
        public string SubmittedJson { get; set; } = "{}";
        public IReadOnlyList<ModelParamSpec> Specs { get; set; } = Array.Empty<ModelParamSpec>();
        public string? PromptId { get; set; }
        public bool IsSent { get; set; }
        public bool IsMade { get; set; }
        public string? Note { get; set; }
        public DateTime? RequestSentUtc { get; set; }
        public DateTime? AnswerReceivedUtc { get; set; }
        public decimal? PeakMemoryGb { get; set; }
        public decimal? PeakVramGb { get; set; }
        public long BytesSent { get; set; }
        public long BytesReceived { get; set; }
    }
}
