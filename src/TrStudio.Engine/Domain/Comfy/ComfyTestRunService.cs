using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Providers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>
/// The import screen's real test run: it sends the workflow to the connected ComfyUI through <see cref="ComfyUiProvider"/> (the path every
/// job takes: one call at a time, a wait while ComfyUI is busy, the picture upload, the prompt, the history, the download and the storing of
/// the result), with the values the Operator matched. The run goes on in the background, so a clip that takes half an hour does not tie up
/// the screen; the screen polls <see cref="Get"/>. A run that succeeds is remembered so saving the model can mark it tested.
/// </summary>
public class ComfyTestRunService : IComfyTestRunService
{
    /// <summary>The model id the test results are stored under in the Gallery.</summary>
    public const string TestModelId = "comfy-test";

    private readonly ComfyParamMapper objMapper;
    private readonly ComfyUiProvider objProvider;
    private readonly ComfyUiOptions objOptions;
    private readonly ILogger<ComfyTestRunService> objLogger;
    private readonly ConcurrentDictionary<Guid, Run> objRuns = new();

    /// <summary>Creates the service.</summary>
    /// <param name="aMapper">Turns the matched inputs into controls.</param>
    /// <param name="aProvider">The ComfyUI provider every job goes through.</param>
    /// <param name="aOptions">The shared ComfyUI options.</param>
    /// <param name="aLogger">Logger.</param>
    public ComfyTestRunService(ComfyParamMapper aMapper, ComfyUiProvider aProvider, ComfyUiOptions aOptions, ILogger<ComfyTestRunService> aLogger)
    {
        objMapper = aMapper;
        objProvider = aProvider;
        objOptions = aOptions;
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public Task<ComfyTestRunState> StartAsync(ComfyTestRunRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vRunId = Guid.NewGuid();
        if (!objOptions.IsConfigured)
        {
            return Task.FromResult(Failed(vRunId, "No ComfyUI is connected. Connect one in Hardware and Setup, then press Run again."));
        }

        var (vPlan, vParams) = Prepare(objMapper, aRequest);
        if (vPlan.PictureSpecs.Count > 0 && aRequest.PictureAssetId is null)
        {
            return Task.FromResult(Failed(vRunId, "This workflow needs a picture to work on. Pick a picture for the test (a file, or the newest one in the Gallery), then press Run again."));
        }

        var vJob = new GenerationJob
        {
            JobId = vRunId,
            UserId = aUserId,
            ModelId = aRequest.ResultModelName ?? TestModelId,
            Task = ComfyPurpose.TaskFor(aRequest.Purpose) ?? GenerationTaskType.WorkflowRun,
            Tier = GenerationTier.Fast,
            ParamsJson = vParams,
            State = JobState.Running,
            CreatedUtc = DateTime.UtcNow,
            StartedUtc = DateTime.UtcNow,
            SeedUsed = vPlan.Seed
        };
        objRuns[vRunId] = new Run(vRunId, aUserId, DateTime.UtcNow, Hash(aRequest.WorkflowJson));
        objProvider.SubmitGraph(vJob, aRequest.WorkflowJson, vPlan.Specs);
        objLogger.LogInformation("ComfyUI test run {RunId} started", vRunId);
        return Task.FromResult(Snapshot(objRuns[vRunId]));
    }

    /// <summary>The plan and the job's values for a run, exactly as <see cref="StartAsync"/> sends them; a test builds the real job with it.</summary>
    /// <param name="aMapper">Turns the matched inputs into controls.</param>
    /// <param name="aRequest">The run.</param>
    /// <returns>The plan and the job's values.</returns>
    public static (ComfyTestPlan Plan, string ParamsJson) Prepare(ComfyParamMapper aMapper, ComfyTestRunRequest aRequest)
    {
        var vPlan = ComfyTestPlan.Create(aMapper, aRequest.WorkflowJson, aRequest.Mappings, aRequest.Seed, null, aRequest.PictureAssetId);
        return (vPlan, JobParams(vPlan.ParamsJson, aRequest.ResultParamsJson));
    }

    /// <summary>
    /// The job's values: the plan's (the picture's asset id and the seed are among them), with the result's values added. Jarvis, 23 Dec
    /// 2026: the result's values replaced the plan's, so a Cartoon reels shot on the rented computer lost its first picture and failed at once
    /// with "This model needs a picture (image) and none was given." So a result value never replaces a plan value of the same name, and a
    /// result value named <c>{node}.{input}</c> is left out, because the graph builder would write it into that node of the graph.
    /// </summary>
    /// <param name="aPlanParams">The plan's values.</param>
    /// <param name="aResultParams">The values the result keeps, or null.</param>
    /// <returns>The job's values.</returns>
    public static string JobParams(string aPlanParams, string? aResultParams)
    {
        if (string.IsNullOrWhiteSpace(aResultParams))
        {
            return aPlanParams;
        }

        if (System.Text.Json.Nodes.JsonNode.Parse(aResultParams) is not System.Text.Json.Nodes.JsonObject vResult)
        {
            return aPlanParams;
        }

        var vJob = (string.IsNullOrWhiteSpace(aPlanParams) ? null : System.Text.Json.Nodes.JsonNode.Parse(aPlanParams) as System.Text.Json.Nodes.JsonObject) ?? new System.Text.Json.Nodes.JsonObject();
        foreach (var (vKey, vValue) in vResult)
        {
            if (!vJob.ContainsKey(vKey) && !vKey.Contains('.'))
            {
                vJob[vKey] = vValue?.DeepClone();
            }
        }

        return vJob.ToJsonString();
    }

    /// <inheritdoc />
    public ComfyTestRunState? Get(Guid aRunId, string aUserId)
        => objRuns.TryGetValue(aRunId, out var vRun) && string.Equals(vRun.UserId, aUserId, StringComparison.Ordinal) ? Snapshot(vRun) : null;

    /// <summary>Whether a run of this user succeeded on this very graph.</summary>
    /// <param name="aRunId">The run id.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aWorkflowJson">The graph being saved.</param>
    /// <returns>True when the run succeeded for that graph.</returns>
    public bool Succeeded(Guid aRunId, string aUserId, string aWorkflowJson)
        => objRuns.TryGetValue(aRunId, out var vRun) && string.Equals(vRun.UserId, aUserId, StringComparison.Ordinal)
           && vRun.GraphHash == Hash(aWorkflowJson) && Snapshot(vRun).State == "succeeded";

    private ComfyTestRunState Snapshot(Run aRun)
    {
        if (aRun.Final is not null)
        {
            return aRun.Final;
        }

        var vState = new ComfyTestRunState { RunId = aRun.RunId };
        var vStatus = objProvider.GetStatusAsync(aRun.RunId, CancellationToken.None).GetAwaiter().GetResult();
        var vMetrics = objProvider.GetMetrics(aRun.RunId);
        var vNote = objProvider.GetNote(aRun.RunId);
        vState.ElapsedSeconds = Math.Round((DateTime.UtcNow - aRun.StartedUtc).TotalSeconds, 1);
        vState.PeakMemoryGb = vMetrics?.PeakMemoryGb is { } vRam ? Math.Round(vRam, 1) : null;
        vState.PeakVramGb = vMetrics?.PeakVramGb is { } vVram ? Math.Round(vVram, 1) : null;

        switch (vStatus.State)
        {
            case JobState.Succeeded:
                vState.State = "succeeded";
                var vResult = objProvider.GetResultAsync(aRun.RunId, CancellationToken.None).GetAwaiter().GetResult();
                vState.ResultAssetId = vResult.AssetId;
                vState.ResultKind = vResult.Kind;
                break;
            case JobState.Failed:
            case JobState.Cancelled:
            case JobState.Blocked:
                vState.State = "failed";
                vState.Error = vStatus.FailureMessage ?? "ComfyUI ended the run without a result.";
                break;
            default:
                vState.State = vNote is not null && vNote.StartsWith("Waiting", StringComparison.Ordinal) ? "waiting" : "running";
                vState.Note = vNote;
                return vState;
        }

        // The run is over: freeze the elapsed time and the time ComfyUI itself took.
        if (vMetrics?.RequestSentUtc is { } vSent && vMetrics.AnswerReceivedUtc is { } vAnswer)
        {
            vState.TakenSeconds = Math.Round((vAnswer - vSent).TotalSeconds, 1);
        }

        vState.ElapsedSeconds = Math.Round(((vMetrics?.AnswerReceivedUtc ?? DateTime.UtcNow) - aRun.StartedUtc).TotalSeconds, 1);
        aRun.Final = vState;
        return vState;
    }

    private static ComfyTestRunState Failed(Guid aRunId, string aMessage)
        => new() { RunId = aRunId, State = "failed", Error = aMessage };

    private static string Hash(string aText) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(aText ?? string.Empty)));

    private sealed class Run
    {
        public Run(Guid aRunId, string aUserId, DateTime aStartedUtc, string aGraphHash)
        {
            RunId = aRunId;
            UserId = aUserId;
            StartedUtc = aStartedUtc;
            GraphHash = aGraphHash;
        }

        public Guid RunId { get; }
        public string UserId { get; }
        public DateTime StartedUtc { get; }
        public string GraphHash { get; }
        public volatile ComfyTestRunState? Final;
    }
}
