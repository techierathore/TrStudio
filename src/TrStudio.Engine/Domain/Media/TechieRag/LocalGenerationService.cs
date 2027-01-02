using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>
/// Makes pictures, clips, music, 3D objects and adapters on this Mac with exactly the version that was asked for (BRD-378, REQ-FN-191). A version
/// that cannot do it is refused with the reason; no other version, provider or download takes its place. Each job waits in the one heavy-model
/// queue, and is checked again when its turn comes. A finished file is read before it counts, then kept in the library.
/// </summary>
public sealed class LocalGenerationService : IStudioGenerationService
{
    private static readonly JsonSerializerOptions cWeb = new(JsonSerializerDefaults.Web);
    private const int MostOldJobs = 200;
    private readonly LocalModelLibrary objLibrary;
    private readonly IHeavyModelQueue objQueue;
    private readonly ILocalStudioEngine[] objEngines;
    private readonly IAssetRepository objAssets;
    private readonly Func<string, string> objFolderOf;
    private readonly Func<TechieRagAsk, CancellationToken, Task<string?>> objRefusal;
    private readonly ILogger<LocalGenerationService> objLogger;
    private readonly IHeavyModelUse? objUse;
    private readonly Func<TechieRagAsk, CancellationToken, Task<IReadOnlyList<DepictedPerson>>>? objShown;
    private readonly ConcurrentDictionary<Guid, Job> objJobs = new();
    private readonly ConcurrentDictionary<(string User, Guid Request), Lazy<Task<Job>>> objAsked = new();

    /// <summary>Creates the service.</summary>
    /// <param name="aLibrary">The versions on this Mac.</param>
    /// <param name="aQueue">The one queue for heavy models.</param>
    /// <param name="aEngines">The engines of this app.</param>
    /// <param name="aAssets">The library.</param>
    /// <param name="aFolderOf">The folder a user's results go in.</param>
    /// <param name="aRefusal">The safety and consent check; null means it may be made.</param>
    /// <param name="aLogger">The log.</param>
    /// <param name="aUse">Is told which adapters a job uses, so they are not removed under it.</param>
    /// <param name="aShown">Whom the pictures of a request show and from which photo; null keeps no such record.</param>
    public LocalGenerationService(LocalModelLibrary aLibrary, IHeavyModelQueue aQueue, IEnumerable<ILocalStudioEngine> aEngines, IAssetRepository aAssets, Func<string, string> aFolderOf,
        Func<TechieRagAsk, CancellationToken, Task<string?>> aRefusal, ILogger<LocalGenerationService> aLogger, IHeavyModelUse? aUse = null,
        Func<TechieRagAsk, CancellationToken, Task<IReadOnlyList<DepictedPerson>>>? aShown = null)
    {
        objLibrary = aLibrary;
        objQueue = aQueue;
        objEngines = [.. aEngines];
        objAssets = aAssets;
        objFolderOf = aFolderOf;
        objRefusal = aRefusal;
        objLogger = aLogger;
        objUse = aUse;
        objShown = aShown;
    }

    /// <inheritdoc/>
    public async Task<StudioGenerationCheck> CheckAsync(StudioGenerationRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vPlan = await PlanAsync(aRequest, aUserId, null, aCancellationToken).ConfigureAwait(false);
        return new StudioGenerationCheck { CanRun = vPlan.Problems.Count == 0, Problems = vPlan.Problems, EffectiveSettings = vPlan.Settings, Differences = vPlan.Differences };
    }

    /// <inheritdoc/>
    public async Task<StudioGenerationJob> StartAsync(StudioGenerationRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        // The same request sent twice, also at the same moment, is one job. A refused one may be asked again.
        var vKey = (aUserId, aRequest.RequestId);
        var vStart = objAsked.GetOrAdd(vKey, _ => new Lazy<Task<Job>>(() => BeginAsync(aRequest, aUserId)));
        try
        {
            return (await vStart.Value.WaitAsync(aCancellationToken).ConfigureAwait(false)).View;
        }
        catch when (vStart.Value.IsFaulted)
        {
            objAsked.TryRemove(new KeyValuePair<(string, Guid), Lazy<Task<Job>>>(vKey, vStart));
            throw;
        }
    }

    /// <inheritdoc/>
    public Task<StudioGenerationJob> GetAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default) => Task.FromResult(Find(aJobId, aUserId).View);

    /// <inheritdoc/>
    public IAsyncEnumerable<StudioGenerationEvent> WatchAsync(Guid aJobId, string aUserId, long aAfter = 0, CancellationToken aCancellationToken = default) => FollowAsync(Find(aJobId, aUserId), aAfter, aCancellationToken);

    /// <inheritdoc/>
    public async Task<StudioGenerationJob> CancelAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vJob = Find(aJobId, aUserId);
        if (vJob.IsBeingKept)
        {
            // It is finished and on its way into the library; there is nothing left to stop.
            await vJob.Ended.WaitAsync(aCancellationToken).ConfigureAwait(false);
            return vJob.View;
        }

        vJob.End(aView => aView with { State = JobState.Cancelled, Line = aView.State == JobState.Running ? "Stopped. Nothing is kept. The next one starts when the engine has let go; in some steps that takes minutes." : "Stopped. Nothing was started.", Results = [] });
        await vJob.Stop.CancelAsync().ConfigureAwait(false);
        return vJob.View;
    }

    private static async IAsyncEnumerable<StudioGenerationEvent> FollowAsync(Job aJob, long aAfter, [EnumeratorCancellation] CancellationToken aCancellationToken)
    {
        var vNext = Math.Max(0, aAfter);
        while (true)
        {
            var (vEvents, vMore) = aJob.After(vNext);
            foreach (var vEvent in vEvents)
            {
                yield return vEvent;
                vNext = vEvent.Sequence;
                if (vEvent.IsLast)
                {
                    yield break;
                }
            }

            if (vEvents.Count == 0 && aJob.View.IsOver)
            {
                yield break;
            }

            await vMore.WaitAsync(aCancellationToken).ConfigureAwait(false);
        }
    }

    private Job Find(Guid aJobId, string aUserId) => objJobs.TryGetValue(aJobId, out var vJob) && vJob.UserId == aUserId ? vJob
        : throw Failure(StudioErrorCode.NotFound, "That job is not in the list any more. What was finished is in the Gallery.");

    private async Task<Job> BeginAsync(StudioGenerationRequest aRequest, string aUserId)
    {
        var vPlan = await PlanAsync(aRequest, aUserId, null, CancellationToken.None).ConfigureAwait(false);
        if (vPlan.Problems.Count > 0)
        {
            throw new StudioContractException(vPlan.Problems[0]);
        }

        var vJob = new Job(aUserId, new StudioGenerationJob
        {
            JobId = Guid.NewGuid(), RequestId = aRequest.RequestId, Task = aRequest.Task, ModelVersionId = aRequest.ModelVersionId, Label = aRequest.Label, State = JobState.Queued, Line = "Waiting for its turn.",
            SeedUsed = vPlan.Task!.TakesSeed ? aRequest.Seed ?? Random.Shared.NextInt64(1, int.MaxValue) : null, EffectiveSettings = vPlan.Settings, Differences = vPlan.Differences, CreatedUtc = DateTime.UtcNow,
        });
        objJobs[vJob.View.JobId] = vJob;
        foreach (var vOld in objJobs.Values.Where(aJob => aJob.View.IsOver).OrderByDescending(aJob => aJob.View.EndedUtc).Skip(MostOldJobs))
        {
            objJobs.TryRemove(vOld.View.JobId, out _);
            objAsked.TryRemove((vOld.UserId, vOld.View.RequestId), out _);
        }

        // The request is copied: what the caller changes later does not change the job.
        var vRequest = aRequest with { References = [.. aRequest.References.Select(aReference => aReference with { })], Settings = Copy(aRequest.Settings) };
        var vAdapters = objUse?.Use([.. vRequest.Settings.Adapters.Select(static aAdapter => aAdapter.VersionId)]);
        _ = Task.Run(async () =>
        {
            using (vAdapters)
            {
                await RunAsync(vJob, vRequest, vPlan).ConfigureAwait(false);
            }
        });
        return vJob;
    }

    private async Task RunAsync(Job aJob, StudioGenerationRequest aRequest, Plan aAsked)
    {
        var vAssetId = Guid.NewGuid();
        string? vFolder = null;
        try
        {
            vFolder = objFolderOf(aJob.UserId);
            var (vMade, vPlan, vWaited, vMaking) = await MakeAsync(aJob, aRequest, aAsked, Path.Combine(vFolder, vAssetId.ToString("N"))).ConfigureAwait(false);

            // From here on the turn is given back; reading and keeping the file does not hold the next model up.
            var vMeasured = new StudioMeasurements
            {
                WaitSeconds = Math.Round(vWaited.TotalSeconds, 2), LoadSeconds = vMade.Load is { } vLoad ? Math.Round(vLoad.TotalSeconds, 2) : null,
                MakeSeconds = Math.Round(Math.Max(0, (vMaking - (vMade.Load ?? TimeSpan.Zero)).TotalSeconds), 2), PeakMemoryBytes = vMade.PeakMemoryBytes, WasWarm = vMade.WasWarm,
            };
            if (aRequest.Task == GenerationTaskType.AdapterTraining)
            {
                await KeepAdapterAsync(aJob, aRequest, vPlan, vMade, vMeasured).ConfigureAwait(false);
                return;
            }

            var vRead = MadeFile.Read(vMade.FilePath) ?? throw Failure(StudioErrorCode.EngineFailed, "The engine ended without a file that can be opened, so nothing was kept. Try again.", true);
            if (vRead.HasSound && vPlan.Settings.WithSound == false)
            {
                throw Failure(StudioErrorCode.EngineFailed, "A silent clip was asked for and the engine made one with sound, so it was not kept.", true);
            }

            var vDifferences = aJob.View.Differences;
            if (!vRead.HasSound && vPlan.Settings.WithSound == true)
            {
                vDifferences = [.. vDifferences, new StudioSettingDifference(nameof(StudioGenerationSettings.WithSound), "true", "false", "The clip came without a sound track.")];
            }

            var vResult = vRead with { AssetId = vAssetId, FramesPerSecond = vRead.Kind == "video" ? vPlan.Settings.FramesPerSecond : null, Sha256 = await ModelFileFacts.Sha256Async(vMade.FilePath, CancellationToken.None).ConfigureAwait(false) };
            if (!aJob.TryKeep())
            {
                return;
            }

            await StillAllowedAsync(aRequest, aJob.UserId, vPlan).ConfigureAwait(false);
            await objAssets.InsertAsync(Asset(aJob, aRequest, vPlan, vResult, vMade.FilePath, vMeasured)).ConfigureAwait(false);
            vFolder = null;
            await ProveAsync(aRequest).ConfigureAwait(false);
            aJob.End(aView => aView with { State = JobState.Succeeded, Progress = 100, Line = "Ready. It is in your Gallery.", Results = [vResult], Measurements = vMeasured, Differences = vDifferences });
        }
        catch (OperationCanceledException) when (aJob.Stop.IsCancellationRequested)
        {
            aJob.End(aView => aView with { State = JobState.Cancelled, Line = "Stopped. Nothing was kept." });
        }
        catch (StudioContractException vFailed)
        {
            aJob.End(aView => aView with { State = vFailed.Error.Code is StudioErrorCode.ConsentMissing or StudioErrorCode.SafetyRefused ? JobState.Blocked : JobState.Failed, Line = vFailed.Error.Message, Error = vFailed.Error });
        }
        catch (Exception vFailed)
        {
            objLogger.LogWarning(vFailed, "A local {Task} job ended with an error", aRequest.Task);
            var vError = new StudioError(StudioErrorCode.EngineFailed, "The engine stopped before it was finished, so nothing was kept. Try again.", true, vFailed.Message);
            aJob.End(aView => aView with { State = JobState.Failed, Line = vError.Message, Error = vError });
        }
        finally
        {
            Clean(vFolder, vAssetId);
        }
    }

    /// <summary>Waits for the turn, checks everything once more, and makes it. The turn is held until the engine is really back, also after a stop.</summary>
    private async Task<(LocalStudioMade Made, Plan Plan, TimeSpan Waited, TimeSpan Making)> MakeAsync(Job aJob, StudioGenerationRequest aRequest, Plan aAsked, string aOutput)
    {
        var vWork = new HeavyModelWork { WorkId = aJob.View.JobId, UserId = aJob.UserId, ModelVersionId = aRequest.ModelVersionId, NeededBytes = aAsked.Version!.MemoryFit.NeededBytes, Label = aRequest.Label.Length > 0 ? aRequest.Label : NameOf(aRequest.Task) };
        var vPlaces = new Now<int>(aPlace => aJob.Tell(aView => aPlace == 0 ? aView with { QueuePlace = 0 } : aView with { QueuePlace = aPlace, Line = $"Waiting: {aPlace} before you." }));
        await using var vTurn = await objQueue.EnterAsync(vWork, vPlaces, aJob.Stop.Token).ConfigureAwait(false);
        aJob.Tell(static aView => aView with { State = JobState.Running, QueuePlace = 0, Line = "Checking the files once more." });

        var vPlan = await PlanAsync(aRequest, aJob.UserId, aAsked, aJob.Stop.Token).ConfigureAwait(false);
        if (vPlan.Problems.Count > 0)
        {
            throw new StudioContractException(vPlan.Problems[0]);
        }

        aJob.Stop.Token.ThrowIfCancellationRequested();
        aJob.Tell(static aView => aView with { Line = "Loading the model." });
        var vSteps = new Now<LocalStudioStep>(aStep => aJob.Tell(aView => aView with { Line = aStep.Line, Progress = aStep.Percent is { } vPercent ? Math.Clamp(vPercent, 0, 99) : aView.Progress }));
        var vStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        var vMade = await vPlan.Engine!.MakeAsync(vPlan.Work(aRequest, aJob.View.SeedUsed, aOutput), vSteps, aJob.Stop.Token).ConfigureAwait(false);
        aJob.Stop.Token.ThrowIfCancellationRequested();
        return (vMade, vPlan, vTurn.Waited, System.Diagnostics.Stopwatch.GetElapsedTime(vStarted));
    }

    private async Task KeepAdapterAsync(Job aJob, StudioGenerationRequest aRequest, Plan aPlan, LocalStudioMade aMade, StudioMeasurements aMeasured)
    {
        if (aMade.Adapter is null || new FileInfo(aMade.FilePath) is not { Exists: true, Length: > 0 })
        {
            throw Failure(StudioErrorCode.EngineFailed, "The training ended without an adapter, so nothing was kept. Try again.", true);
        }

        if (aJob.TryKeep())
        {
            await StillAllowedAsync(aRequest, aJob.UserId, aPlan).ConfigureAwait(false);
            var vBase = await objLibrary.GetVersionAsync(aRequest.ModelVersionId).ConfigureAwait(false);
            var vAdapter = await objLibrary.AddMadeAsync(aMade.Adapter with { BelongsTo = vBase.ModelId, BelongsToName = vBase.ModelName }, aMade.FilePath).ConfigureAwait(false);
            await ProveAsync(aRequest).ConfigureAwait(false);
            aJob.End(aView => aView with { State = JobState.Succeeded, Progress = 100, Line = "Ready. The adapter is on this Mac and can be chosen.", MadeVersionId = vAdapter.VersionId, Measurements = aMeasured });
        }
    }

    /// <summary>
    /// The last question, right before a result goes into the library: an engine can work for many minutes, and an agreement taken back, an age, a photo or a
    /// person changed meanwhile ends it. Then nothing is kept and the file is removed (REQ-FN-192).
    /// </summary>
    private async Task StillAllowedAsync(StudioGenerationRequest aRequest, string aUserId, Plan aPlan)
    {
        if (await ConsentAsync(aRequest, aUserId, aPlan.Version!.ModelId, aPlan.Shown, CancellationToken.None).ConfigureAwait(false) is { } vNo)
        {
            throw new StudioContractException(vNo with { Message = TechieRagSafety.Late(vNo.Message) });
        }
    }

    /// <summary>The note that a version made something is a help for the list; a result is never lost for it.</summary>
    private async Task ProveAsync(StudioGenerationRequest aRequest)
    {
        try
        {
            await objLibrary.MarkProvenAsync(aRequest.ModelVersionId, aRequest.Task).ConfigureAwait(false);
        }
        catch (Exception vFailed) when (vFailed is IOException or UnauthorizedAccessException)
        {
            objLogger.LogWarning(vFailed, "The note that a version works here was not written");
        }
    }

    // ----- Checking -----

    private sealed record Plan(IReadOnlyList<StudioError> Problems, StudioGenerationSettings Settings, IReadOnlyList<StudioSettingDifference> Differences)
    {
        public StudioModelVersion? Version { get; init; }

        public StudioModelTask? Task { get; init; }

        public ILocalStudioEngine? Engine { get; init; }

        public IReadOnlyList<LocalStudioInput> Inputs { get; init; } = [];

        public IReadOnlyList<LocalStudioAdapter> Adapters { get; init; } = [];

        public IReadOnlyDictionary<Guid, string> Digests { get; init; } = new Dictionary<Guid, string>();

        /// <summary>Whom the pictures show, each real person with the photo.</summary>
        public IReadOnlyList<DepictedPerson> Shown { get; init; } = [];

        public LocalStudioWork Work(StudioGenerationRequest aRequest, long? aSeed, string aOutput) => new()
        {
            Version = Version!, Task = aRequest.Task, Prompt = aRequest.Prompt.Trim(), Seed = aSeed, Settings = Settings, Inputs = Inputs, Adapters = Adapters, OutputBase = aOutput,
        };
    }

    /// <summary>Checks a request and names every problem. Nothing is loaded, made or fetched.</summary>
    /// <param name="aRequest">The request.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aAsked">What was found when the job was asked for: the files' digests and the people shown; null the first time.</param>
    /// <param name="aCancellationToken">Cancels the check.</param>
    private async Task<Plan> PlanAsync(StudioGenerationRequest aRequest, string aUserId, Plan? aAsked, CancellationToken aCancellationToken)
    {
        StudioModelVersion vVersion;
        try
        {
            vVersion = await objLibrary.GetVersionAsync(aRequest.ModelVersionId, aCancellationToken).ConfigureAwait(false);
        }
        catch (StudioContractException vGone)
        {
            return new Plan([vGone.Error], aRequest.Settings, []);
        }

        var vProblems = new List<StudioError>();
        var vName = $"{vVersion.ModelName}, {vVersion.VersionName}";
        void Problem(StudioErrorCode aCode, string aLine, bool aCanRetry = false) => vProblems.Add(new StudioError(aCode, aLine, aCanRetry));

        var vIsWhole = vVersion.Parts.Count > 0 && vVersion.Parts.All(aPart => aPart.LocalPath is not null) && vVersion.Readiness is StudioModelReadiness.Verified or StudioModelReadiness.Unknown or StudioModelReadiness.Incompatible;
        var vEngine = objEngines.FirstOrDefault(aEngine => aEngine.Engine == vVersion.Engine);
        if (!vIsWhole)
        {
            Problem(StudioErrorCode.ModelNotReady, $"{vName} is not ready: {vVersion.ReadinessLine} Get it in Model Library first.");
        }
        else if (vEngine is null || vVersion.Tasks.Count == 0)
        {
            Problem(StudioErrorCode.ModelIncompatible, $"Nothing in this app can run {vName}. Choose another version; none was chosen for you.");
        }

        var vRoles = aRequest.References.CountBy(aReference => aReference.Role).ToDictionary();
        var vSame = vVersion.Tasks.Where(aTask => aTask.Task == aRequest.Task).ToArray();
        var vTask = vSame.FirstOrDefault(aTask => InputProblem(aTask, vRoles) is null) ?? vSame.MaxBy(aTask => aTask.Inputs.Count(aInput => vRoles.ContainsKey(aInput.Role)));
        var vSettings = Copy(aRequest.Settings);
        IReadOnlyList<StudioSettingDifference> vDifferences = [];
        if (vTask is null)
        {
            if (vVersion.Tasks.Count > 0)
            {
                Problem(StudioErrorCode.InputNotSupported, $"{vName} cannot do this: {NameOf(aRequest.Task).ToLowerInvariant()}. Nothing was started.");
            }
        }
        else
        {
            if (InputProblem(vTask, vRoles) is { } vInput)
            {
                Problem(StudioErrorCode.InputNotSupported, $"{vName}: {vInput}");
            }

            // An empty prompt with a mask means: take it away. Upscaling and the like need no words.
            var vHasWords = !string.IsNullOrWhiteSpace(aRequest.Prompt);
            if (!vHasWords && vTask.TakesPrompt && aRequest.Task is GenerationTaskType.TextToImage or GenerationTaskType.ImageToImage or GenerationTaskType.TextToVideo or GenerationTaskType.TextToMusic)
            {
                Problem(StudioErrorCode.InvalidRequest, "Write what you want first.");
            }
            else if (vHasWords && !vTask.TakesPrompt)
            {
                Problem(StudioErrorCode.InputNotSupported, $"{vName} takes no words for this. Clear them, so nothing you wrote is left out silently.");
            }

            if (aRequest.Seed is not null && !vTask.TakesSeed)
            {
                Problem(StudioErrorCode.InputNotSupported, $"{vName} takes no seed for this.");
            }

            vProblems.AddRange(LocalStudioSettings.Fill(vSettings, vTask, vName));
            if (vEngine is not null && vProblems.Count == 0)
            {
                (vSettings, vDifferences) = vEngine.Settle(aRequest.Task, vSettings);
            }
        }

        if (vVersion.MemoryFit.Fit == StudioFit.TooLarge)
        {
            Problem(StudioErrorCode.NotEnoughMemory, $"{vName}: {vVersion.MemoryFit.Line}");
        }

        var vAdapters = await AdaptersAsync(vSettings, vVersion, vEngine, vProblems, aCancellationToken).ConfigureAwait(false);
        var (vInputs, vDigests) = await InputsAsync(aRequest, aUserId, aAsked?.Digests, vProblems, aCancellationToken).ConfigureAwait(false);
        var vPlan = new Plan(vProblems, vSettings, vDifferences) { Version = vVersion, Task = vTask, Engine = vEngine, Inputs = vInputs, Adapters = vAdapters, Digests = vDigests };
        if (vProblems.Count == 0 && vEngine!.Refusal(vPlan.Work(aRequest, aRequest.Seed, string.Empty)) is { } vEngineNo)
        {
            vProblems.Add(vEngineNo);
        }

        if (vProblems.Count == 0)
        {
            // Read before the question: a change in between is then found by the next one.
            vPlan = vPlan with { Shown = await ShownAsync(Asks(aRequest, aUserId, vVersion.ModelId), aCancellationToken).ConfigureAwait(false) };
            if (await ConsentAsync(aRequest, aUserId, vVersion.ModelId, aAsked?.Shown, aCancellationToken).ConfigureAwait(false) is { } vNo)
            {
                vProblems.Add(vNo);
            }
        }

        return vPlan;
    }

    private static string? InputProblem(StudioModelTask aTask, Dictionary<StudioReferenceRole, int> aGiven)
    {
        foreach (var (vRole, _) in aGiven.Where(aGivenOne => !aTask.Inputs.Any(aInput => aInput.Role == aGivenOne.Key)))
        {
            return $"it does not take {RoleName(vRole)} for this, so nothing was started.";
        }

        foreach (var vInput in aTask.Inputs)
        {
            var vCount = aGiven.GetValueOrDefault(vInput.Role);
            if (vCount < vInput.Minimum)
            {
                return $"it needs {RoleName(vInput.Role)}{(vInput.Minimum > 1 ? $", at least {vInput.Minimum}" : string.Empty)}.";
            }

            if (vCount > vInput.Maximum)
            {
                return $"it takes at most {vInput.Maximum} of these: {RoleName(vInput.Role)}. {vCount} were given.";
            }
        }

        return null;
    }

    private async Task<IReadOnlyList<LocalStudioAdapter>> AdaptersAsync(StudioGenerationSettings aSettings, StudioModelVersion aVersion, ILocalStudioEngine? aEngine, List<StudioError> aProblems, CancellationToken aCancellationToken)
    {
        var vAdapters = new List<LocalStudioAdapter>();
        foreach (var vUse in aSettings.Adapters)
        {
            try
            {
                var vVersion = await objLibrary.GetVersionAsync(vUse.VersionId, aCancellationToken).ConfigureAwait(false);
                if (vVersion.Kind != StudioModelKind.Adapter)
                {
                    aProblems.Add(new StudioError(StudioErrorCode.InputNotSupported, $"{vVersion.ModelName} is not an adapter."));
                }
                else if (vVersion.Parts is not [{ LocalPath: { } vPath }])
                {
                    aProblems.Add(new StudioError(StudioErrorCode.ModelNotReady, $"The adapter {vVersion.ModelName} is not whole on this Mac."));
                }
                else if (await objLibrary.BelongsToAsync(vVersion.VersionId, aCancellationToken).ConfigureAwait(false) is var vOwner && vOwner?.Id != aVersion.ModelId && aEngine?.TakesAdapter(aVersion, vVersion) != true)
                {
                    aProblems.Add(new StudioError(StudioErrorCode.InputNotSupported, vOwner is { } vModel
                        ? $"The adapter {vVersion.ModelName} belongs to {vModel.Name}, not to {aVersion.ModelName}. Nothing was started."
                        : $"It is not known which model the adapter {vVersion.ModelName} belongs to, so it is not used. Nothing was started."));
                }
                else
                {
                    vAdapters.Add(new LocalStudioAdapter(vVersion, vPath, vUse.Strength));
                }
            }
            catch (StudioContractException vGone)
            {
                aProblems.Add(vGone.Error with { Message = "The chosen adapter is not on this Mac any more. Choose again." });
            }
        }

        return vAdapters;
    }

    private async Task<(IReadOnlyList<LocalStudioInput> Inputs, IReadOnlyDictionary<Guid, string> Digests)> InputsAsync(StudioGenerationRequest aRequest, string aUserId, IReadOnlyDictionary<Guid, string>? aDigests, List<StudioError> aProblems, CancellationToken aCancellationToken)
    {
        var vInputs = new List<LocalStudioInput>();
        var vDigests = new Dictionary<Guid, string>();
        foreach (var vReference in aRequest.References)
        {
            var vAsset = await objAssets.GetAsync(vReference.AssetId, aUserId, aCancellationToken).ConfigureAwait(false);
            if (vAsset is null || !File.Exists(vAsset.StoragePath))
            {
                aProblems.Add(new StudioError(StudioErrorCode.NotFound, $"This is no longer in your library: {RoleName(vReference.Role)}. Choose it again."));
                continue;
            }

            if (!Suits(vAsset.Kind, vReference.Role))
            {
                aProblems.Add(new StudioError(StudioErrorCode.InputNotSupported, $"The file chosen as {RoleName(vReference.Role)} is not of that kind."));
                continue;
            }

            if (!vDigests.TryGetValue(vReference.AssetId, out var vDigest))
            {
                vDigests[vReference.AssetId] = vDigest = await ModelFileFacts.Sha256Async(vAsset.StoragePath, aCancellationToken).ConfigureAwait(false);
            }

            if ((vReference.Sha256 is { Length: > 0 } vExpected && !vDigest.Equals(vExpected, StringComparison.OrdinalIgnoreCase)) || (aDigests?.TryGetValue(vReference.AssetId, out var vBefore) == true && vBefore != vDigest))
            {
                aProblems.Add(new StudioError(StudioErrorCode.BytesChanged, $"This changed since you chose it, so nothing was made: {RoleName(vReference.Role)}. Choose it again."));
                continue;
            }

            vInputs.Add(new LocalStudioInput(vReference.Role, vAsset.StoragePath));
        }

        return (vInputs, vDigests);
    }

    /// <summary>Asks the safety and consent check. For a training set each picture is asked for by itself with the name of its own person, so one consent never covers another face.</summary>
    private async Task<StudioError?> ConsentAsync(StudioGenerationRequest aRequest, string aUserId, string aModelId, IReadOnlyList<DepictedPerson>? aBefore, CancellationToken aCancellationToken)
    {
        var vAsks = Asks(aRequest, aUserId, aModelId);
        foreach (var vAsk in vAsks)
        {
            if (await objRefusal(vAsk, aCancellationToken).ConfigureAwait(false) is { } vNo)
            {
                return new StudioError(vNo.StartsWith("Refused by the safety check", StringComparison.Ordinal) ? StudioErrorCode.SafetyRefused : StudioErrorCode.ConsentMissing, vNo);
            }
        }

        // A new agreement to another photo is no agreement to the one this job was asked for with.
        return aBefore is not null && DepictedPeople.Changed(aBefore, await ShownAsync(vAsks, aCancellationToken).ConfigureAwait(false)) ? new StudioError(StudioErrorCode.ConsentMissing, TechieRagSafety.ChangedLine) : null;
    }

    private async Task<IReadOnlyList<DepictedPerson>> ShownAsync(IReadOnlyList<TechieRagAsk> aAsks, CancellationToken aCancellationToken)
    {
        var vPeople = new List<DepictedPerson>();
        foreach (var vAsk in objShown is null ? [] : aAsks)
        {
            vPeople.AddRange(await objShown!(vAsk, aCancellationToken).ConfigureAwait(false));
        }

        return [.. vPeople.Distinct()];
    }

    private static IReadOnlyList<TechieRagAsk> Asks(StudioGenerationRequest aRequest, string aUserId, string aModelId)
    {
        var vSeen = aRequest.References.Where(aReference => aReference.Role is not StudioReferenceRole.Mask && !IsSound(aReference.Role)).ToArray();
        var vHeard = aRequest.References.Where(aReference => IsSound(aReference.Role)).ToArray();
        TechieRagAsk Ask(StudioAssetReference[] aPictures, StudioAssetReference[] aVoices) => new(aUserId, aModelId, aRequest.Task, aRequest.Prompt)
        {
            Pictures = [.. aPictures.Select(aReference => aReference.AssetId).Distinct()], Voices = [.. aVoices.Select(aReference => aReference.AssetId).Distinct()],
            Characters = Characters(aPictures), SpeakerCharacters = Characters(aVoices), FaceOf = OneName(aPictures), VoiceOf = OneName(aVoices),
        };
        return aRequest.Task == GenerationTaskType.AdapterTraining ? [.. vSeen.Select(aPicture => Ask([aPicture], []))] : [Ask(vSeen, vHeard)];
    }

    private static Guid[] Characters(StudioAssetReference[] aReferences) => [.. aReferences.Select(aReference => aReference.CharacterId).OfType<Guid>().Distinct()];

    /// <summary>The one person all of them name. When they name several, nobody is named, and the check refuses what it cannot tell apart.</summary>
    private static string? OneName(StudioAssetReference[] aReferences) =>
        aReferences.Select(aReference => aReference.PersonName?.Trim()).Where(aName => !string.IsNullOrEmpty(aName)).Distinct().ToArray() is [{ } vOne] ? vOne : null;

    private static bool IsSound(StudioReferenceRole aRole) => aRole is StudioReferenceRole.VoiceSample or StudioReferenceRole.Soundtrack;

    private static bool Suits(string aKind, StudioReferenceRole aRole) => aKind switch
    {
        "image" => !IsSound(aRole) && aRole is not (StudioReferenceRole.SourceClip or StudioReferenceRole.MotionClip),
        "video" => aRole is StudioReferenceRole.SourceClip or StudioReferenceRole.MotionClip || IsSound(aRole),
        "audio" or "voice" => IsSound(aRole),
        _ => true,
    };

    // ----- Keeping -----

    private static GeneratedAsset Asset(Job aJob, StudioGenerationRequest aRequest, Plan aPlan, StudioResultAsset aResult, string aPath, StudioMeasurements aMeasured)
    {
        var vView = aJob.View;
        var vNow = DateTime.UtcNow;
        var vKept = new JsonObject
        {
            ["title"] = aRequest.Label.Length > 0 ? aRequest.Label : null, ["prompt"] = aRequest.Prompt.Trim(), ["versionId"] = aRequest.ModelVersionId, ["model"] = aPlan.Version!.ModelName, ["version"] = aPlan.Version.VersionName,
            ["task"] = aRequest.Task.ToString(), ["seed"] = vView.SeedUsed, ["width"] = aResult.Width, ["height"] = aResult.Height, ["seconds"] = aResult.Seconds, ["steps"] = aPlan.Settings.Steps, ["withSound"] = aResult.Kind == "video" ? aResult.HasSound : null,
            ["references"] = new JsonArray([.. aRequest.References.Select(aReference => (JsonNode)new JsonObject { ["assetId"] = aReference.AssetId, ["role"] = aReference.Role.ToString() })]),
            ["adapters"] = new JsonArray([.. aPlan.Settings.Adapters.Select(aAdapter => (JsonNode)new JsonObject { ["versionId"] = aAdapter.VersionId, ["strength"] = aAdapter.Strength })]),

            // The whole request as it was really run, so the Gallery can ask for exactly the same again, with the same consent check.
            ["request"] = JsonSerializer.SerializeToNode(aRequest with { Seed = vView.SeedUsed, Settings = aPlan.Settings }, cWeb),
        };
        foreach (var vEmpty in vKept.Where(aPair => aPair.Value is null).Select(aPair => aPair.Key).ToArray())
        {
            vKept.Remove(vEmpty);
        }

        var vProvenance = JsonSerializer.Serialize(new
        {
            Generator = $"{aPlan.Version.Engine} in TrStudio", aPlan.Version.ModelId, VersionId = aRequest.ModelVersionId, aPlan.Version.SourceRevision, Seed = vView.SeedUsed,
            MadeInSeconds = aMeasured.MakeSeconds, DurationSeconds = aResult.Seconds, aResult.Sha256, Synthetic = true, CreatedUtc = vNow,
        });
        return new GeneratedAsset
        {
            AssetId = aResult.AssetId, JobId = vView.JobId, UserId = aJob.UserId, ProjectId = aRequest.ProjectId, Kind = aResult.Kind, StoragePath = aPath, ThumbnailPath = aResult.Kind == "image" ? aPath : null,
            Width = aResult.Width, Height = aResult.Height, SeedUsed = vView.SeedUsed, ParamsJson = vKept.ToJsonString(), ModelId = aPlan.Version.ModelId, CreatedUtc = vNow,
            // It shows whom its pictures showed, so it is asked for again wherever it is used next.
            ProvenanceJson = DepictedPeople.With(vProvenance, aPlan.Shown) ?? vProvenance,
        };
    }

    /// <summary>Removes what an unfinished job left: only files that carry its own id.</summary>
    private void Clean(string? aFolder, Guid aAssetId)
    {
        try
        {
            foreach (var vLeft in aFolder is not null && Directory.Exists(aFolder) ? Directory.EnumerateFiles(aFolder, $"{aAssetId:N}*").ToArray() : [])
            {
                File.Delete(vLeft);
            }
        }
        catch (Exception vStays) when (vStays is IOException or UnauthorizedAccessException)
        {
            objLogger.LogWarning(vStays, "An unfinished file could not be removed");
        }
    }

    private static StudioGenerationSettings Copy(StudioGenerationSettings aSettings) => aSettings with { Adapters = [.. aSettings.Adapters], Extra = new Dictionary<string, string>(aSettings.Extra) };

    private static StudioContractException Failure(StudioErrorCode aCode, string aLine, bool aCanRetry = false) => new(new StudioError(aCode, aLine, aCanRetry));

    /// <summary>What a piece of work is called on the screens.</summary>
    /// <param name="aTask">The work.</param>
    /// <returns>The name.</returns>
    public static string NameOf(GenerationTaskType aTask) => aTask switch
    {
        GenerationTaskType.TextToImage => "A picture from words",
        GenerationTaskType.ImageToImage => "A picture edited with words",
        GenerationTaskType.Inpaint => "A change inside a mask",
        GenerationTaskType.BackgroundRemove => "The background removed",
        GenerationTaskType.Upscale => "A larger copy",
        GenerationTaskType.TextToVideo => "A clip from words",
        GenerationTaskType.ImageToVideo => "A clip from a picture",
        GenerationTaskType.LipSync => "A face that talks to a recording",
        GenerationTaskType.TextToMusic => "Music from words",
        GenerationTaskType.ImageToThreeD => "A 3D object from a picture",
        GenerationTaskType.AdapterTraining => "An adapter learnt from pictures",
        _ => aTask.ToString(),
    };

    /// <summary>What a reference is called on the screens.</summary>
    /// <param name="aRole">The role.</param>
    /// <returns>The name.</returns>
    public static string RoleName(StudioReferenceRole aRole) => aRole switch
    {
        StudioReferenceRole.Reference => "a reference picture",
        StudioReferenceRole.SourcePicture => "the picture to change",
        StudioReferenceRole.Mask => "a mask",
        StudioReferenceRole.FirstFrame => "a first picture",
        StudioReferenceRole.LastFrame => "a last picture",
        StudioReferenceRole.SourceClip => "the clip to change",
        StudioReferenceRole.MotionClip => "a clip whose movement is followed",
        StudioReferenceRole.VoiceSample => "a voice sample",
        StudioReferenceRole.Soundtrack => "a recording",
        StudioReferenceRole.TrainingPicture => "training pictures",
        _ => "that file",
    };

    /// <summary>Tells at once and in order, where Progress of T would tell later and in any order.</summary>
    private sealed class Now<T>(Action<T> aTell) : IProgress<T>
    {
        public void Report(T value) => aTell(value);
    }

    /// <summary>One job, its numbered events and its end. The first end counts; nothing is told after it.</summary>
    private sealed class Job
    {
        private readonly object objLock = new();
        private readonly List<StudioGenerationEvent> objEvents = [];
        private readonly TaskCompletionSource objEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource objMore = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool boolKeeping;

        public Job(string aUserId, StudioGenerationJob aFirst)
        {
            UserId = aUserId;
            objEvents.Add(new StudioGenerationEvent(1, aFirst));
        }

        public string UserId { get; }

        public CancellationTokenSource Stop { get; } = new();

        public Task Ended => objEnded.Task;

        public StudioGenerationJob View
        {
            get
            {
                lock (objLock)
                {
                    return objEvents[^1].Job;
                }
            }
        }

        public bool IsBeingKept
        {
            get
            {
                lock (objLock)
                {
                    return boolKeeping;
                }
            }
        }

        public (IReadOnlyList<StudioGenerationEvent> Events, Task More) After(long aSequence)
        {
            lock (objLock)
            {
                return ([.. objEvents.Skip((int)Math.Min(aSequence, objEvents.Count))], objMore.Task);
            }
        }

        /// <summary>From here on the result goes into the library and a stop comes too late; false when it was stopped before.</summary>
        public bool TryKeep()
        {
            lock (objLock)
            {
                return boolKeeping = !objEvents[^1].Job.IsOver;
            }
        }

        public void Tell(Func<StudioGenerationJob, StudioGenerationJob> aChange) => Add(aChange, false);

        public void End(Func<StudioGenerationJob, StudioGenerationJob> aChange)
        {
            // A stop that comes while the result is being kept does not end the job; keeping it does.
            Add(aView => aChange(aView) with { QueuePlace = null, EndedUtc = DateTime.UtcNow }, true);
        }

        private void Add(Func<StudioGenerationJob, StudioGenerationJob> aChange, bool aIsEnd)
        {
            TaskCompletionSource vTold;
            lock (objLock)
            {
                var vOld = objEvents[^1].Job;
                if (vOld.IsOver)
                {
                    return;
                }

                var vNew = aChange(vOld);
                if (vNew == vOld || (boolKeeping && vNew.State == JobState.Cancelled))
                {
                    return;
                }

                objEvents.Add(new StudioGenerationEvent(objEvents.Count + 1, vNew));
                vTold = objMore;
                objMore = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                if (aIsEnd)
                {
                    objEnded.TrySetResult();
                }
            }

            vTold.TrySetResult();
        }
    }
}
