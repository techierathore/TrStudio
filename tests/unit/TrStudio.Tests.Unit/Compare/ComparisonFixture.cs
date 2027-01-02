using System.Runtime.CompilerServices;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Services;

namespace TrStudio.Tests.Unit.Compare;

/// <summary>
/// TEST ONLY: a maker of results that loads no model. It keeps the contract's order (Queued, Running, one last event), takes its turn in the
/// queue it was given, and says what each version uses, measures, makes or fails with as the test sets it up. It counts what ran at once.
/// </summary>
internal sealed class FixtureGeneration(IStudioModelLibrary aLibrary, IHeavyModelQueue aQueue) : IStudioGenerationService
{
    private readonly object objLock = new();
    private readonly Dictionary<Guid, Made> objJobs = [];
    private int objAtOnce;

    /// <summary>Makes the result of a run: the request, the user and the run's number for that version. Null fails the run.</summary>
    public Func<StudioGenerationRequest, string, int, Task<StudioResultAsset?>> Make { get; set; } =
        (aRequest, _, _) => Task.FromResult<StudioResultAsset?>(new StudioResultAsset { AssetId = Guid.NewGuid(), Kind = aRequest.Task is GenerationTaskType.TextToVideo or GenerationTaskType.ImageToVideo ? "video" : "image", Width = 64, Height = 48 });

    /// <summary>What is measured for a run: the version and the run's number for that version.</summary>
    public Func<string, int, StudioMeasurements> Measure { get; set; } = (_, _) => new StudioMeasurements();

    /// <summary>The settings a version uses for a request, and why they differ; null uses them as asked.</summary>
    public Func<StudioGenerationRequest, (StudioGenerationSettings Used, StudioSettingDifference[] Why)?> Uses { get; set; } = _ => null;

    /// <summary>The version a job says it ran, when that is to be another one than was asked.</summary>
    public string? AnswersWith { get; set; }

    /// <summary>Runs of these versions wait here until the test lets them go on.</summary>
    public Dictionary<string, TaskCompletionSource> Holds { get; } = [];

    /// <summary>Every request that became a job, in order.</summary>
    public List<StudioGenerationRequest> Started { get; } = [];

    /// <summary>The most jobs that had the turn at the same time.</summary>
    public int MostAtOnce { get; private set; }

    public async Task<StudioGenerationCheck> CheckAsync(StudioGenerationRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vVersion = await aLibrary.GetVersionAsync(aRequest.ModelVersionId, aCancellationToken);
        var vTask = vVersion.Tasks.FirstOrDefault(aTask => aTask.Task == aRequest.Task);
        var vProblems = new List<StudioError>();
        if (vTask is null || aRequest.References.Any(aReference => vTask.Inputs.All(aInput => aInput.Role != aReference.Role)))
        {
            vProblems.Add(new(StudioErrorCode.InputNotSupported, $"{vVersion.ModelName} does not take this input."));
        }

        if (vVersion.Readiness != StudioModelReadiness.Verified)
        {
            vProblems.Add(new(StudioErrorCode.ModelNotReady, $"The files of {vVersion.ModelName} are not all here."));
        }

        var vUses = Uses(aRequest);
        return new StudioGenerationCheck { CanRun = vProblems.Count == 0, Problems = vProblems, EffectiveSettings = vUses?.Used ?? aRequest.Settings, Differences = vUses?.Why ?? [] };
    }

    public async Task<StudioGenerationJob> StartAsync(StudioGenerationRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vCheck = await CheckAsync(aRequest, aUserId, aCancellationToken);
        if (!vCheck.CanRun)
        {
            throw new StudioContractException(vCheck.Problems[0]);
        }

        Made vMade;
        int vNumber;
        lock (objLock)
        {
            if (objJobs.Values.FirstOrDefault(aMade => aMade.UserId == aUserId && aMade.Job.RequestId == aRequest.RequestId) is { } vKnown)
            {
                return vKnown.Job;
            }

            Started.Add(aRequest);
            vNumber = Started.Count(aOther => aOther.ModelVersionId == aRequest.ModelVersionId);
            vMade = new Made(aUserId);
            Add(vMade, new StudioGenerationJob
            {
                JobId = Guid.NewGuid(), RequestId = aRequest.RequestId, Task = aRequest.Task, ModelVersionId = AnswersWith ?? aRequest.ModelVersionId, Label = aRequest.Label,
                State = JobState.Queued, SeedUsed = aRequest.Seed, EffectiveSettings = vCheck.EffectiveSettings, Differences = vCheck.Differences, CreatedUtc = DateTime.UtcNow,
            });
            objJobs[vMade.Job.JobId] = vMade;
        }

        var vQueued = vMade.Job;
        _ = RunAsync(vMade, aRequest, vNumber);
        return vQueued;
    }

    public Task<StudioGenerationJob> GetAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default) => Task.FromResult(Find(aJobId, aUserId).Job);

    public async IAsyncEnumerable<StudioGenerationEvent> WatchAsync(Guid aJobId, string aUserId, long aAfter = 0, [EnumeratorCancellation] CancellationToken aCancellationToken = default)
    {
        var vMade = Find(aJobId, aUserId);
        for (var vNext = (int)aAfter; ; vNext++)
        {
            StudioGenerationEvent? vEvent = null;
            while (vEvent is null)
            {
                Task vMore;
                lock (objLock)
                {
                    vEvent = vNext < vMade.Events.Count ? vMade.Events[vNext] : null;
                    vMore = vMade.More.Task;
                }

                if (vEvent is null)
                {
                    await vMore.WaitAsync(aCancellationToken);
                }
            }

            yield return vEvent;
            if (vEvent.IsLast)
            {
                yield break;
            }
        }
    }

    public async Task<StudioGenerationJob> CancelAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vMade = Find(aJobId, aUserId);
        await vMade.Stop.CancelAsync();
        await vMade.Ended.Task.WaitAsync(aCancellationToken);
        return vMade.Job;
    }

    /// <summary>Forgets every job, as an app that was closed does.</summary>
    public void Forget()
    {
        lock (objLock)
        {
            objJobs.Clear();
        }
    }

    private async Task RunAsync(Made aMade, StudioGenerationRequest aRequest, int aNumber)
    {
        try
        {
            await using var vTurn = await aQueue.EnterAsync(new HeavyModelWork { WorkId = aMade.Job.JobId, UserId = aMade.UserId, ModelVersionId = aRequest.ModelVersionId, Label = aRequest.Label }, null, aMade.Stop.Token);
            lock (objLock)
            {
                MostAtOnce = Math.Max(MostAtOnce, ++objAtOnce);
            }

            try
            {
                Add(aMade, aMade.Job with { State = JobState.Running, Progress = 10 });
                if (Holds.TryGetValue(aRequest.ModelVersionId, out var vHold))
                {
                    await vHold.Task.WaitAsync(aMade.Stop.Token);
                }

                await Task.Delay(5, aMade.Stop.Token);
                var vResult = await Make(aRequest, aMade.UserId, aNumber);
                Add(aMade, vResult is not null
                    ? aMade.Job with { State = JobState.Succeeded, Progress = 100, Results = [vResult], Measurements = Measure(aRequest.ModelVersionId, aNumber), EndedUtc = DateTime.UtcNow }
                    : aMade.Job with { State = JobState.Failed, Error = new StudioError(StudioErrorCode.EngineFailed, "The engine stopped with an error.", true), EndedUtc = DateTime.UtcNow });
            }
            finally
            {
                lock (objLock)
                {
                    objAtOnce--;
                }
            }
        }
        catch (OperationCanceledException)
        {
            Add(aMade, aMade.Job with { State = JobState.Cancelled, EndedUtc = DateTime.UtcNow });
        }

        aMade.Ended.TrySetResult();
    }

    private void Add(Made aMade, StudioGenerationJob aJob)
    {
        lock (objLock)
        {
            aMade.Job = aJob;
            aMade.Events.Add(new StudioGenerationEvent(aMade.Events.Count + 1, aJob));
            var vTold = aMade.More;
            aMade.More = new(TaskCreationOptions.RunContinuationsAsynchronously);
            vTold.TrySetResult();
        }
    }

    private Made Find(Guid aJobId, string aUserId)
    {
        lock (objLock)
        {
            return objJobs.TryGetValue(aJobId, out var vMade) && vMade.UserId == aUserId ? vMade : throw new StudioContractException(new StudioError(StudioErrorCode.NotFound, "No such job."));
        }
    }

    private sealed class Made(string aUserId)
    {
        public string UserId => aUserId;

        public StudioGenerationJob Job { get; set; } = new();

        public List<StudioGenerationEvent> Events { get; } = [];

        public TaskCompletionSource More { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public CancellationTokenSource Stop { get; } = new();
    }
}

/// <summary>TEST ONLY: made-up versions. No file of theirs exists.</summary>
internal static class FixtureVersions
{
    /// <summary>A picture version that takes words, a seed and, when asked, a picture to change.</summary>
    public static StudioModelVersion Picture(string aModelId, string aName, bool aTakesPicture = true, bool aTakesSeed = true, StudioModelReadiness aReadiness = StudioModelReadiness.Verified) =>
        Version(aModelId, aName, StudioModelKind.Picture, aReadiness,
        [
            new StudioModelTask { Task = GenerationTaskType.TextToImage, TakesPrompt = true, TakesSeed = aTakesSeed, Settings = Sizes() },
            .. aTakesPicture
                ? new[] { new StudioModelTask { Task = GenerationTaskType.ImageToImage, TakesPrompt = true, TakesSeed = aTakesSeed, Settings = Sizes(), Inputs = [new(StudioReferenceRole.SourcePicture, 1, 1)] } }
                : [],
        ]);

    /// <summary>A video version that takes words and a first frame.</summary>
    public static StudioModelVersion Video(string aModelId, string aName, bool aMakesSound = true) =>
        Version(aModelId, aName, StudioModelKind.Video, StudioModelReadiness.Verified,
        [
            new StudioModelTask { Task = GenerationTaskType.TextToVideo, TakesPrompt = true, TakesSeed = true, MakesSound = aMakesSound, Settings = [.. Sizes(), Spec("Seconds", "Length in seconds", "3"), Spec("FramesPerSecond", "Frames in a second", "12")] },
            new StudioModelTask { Task = GenerationTaskType.ImageToVideo, TakesPrompt = true, TakesSeed = true, MakesSound = aMakesSound, Settings = [.. Sizes(), Spec("Seconds", "Length in seconds", "3")], Inputs = [new(StudioReferenceRole.FirstFrame, 1, 1)] },
        ]);

    private static ModelParamSpec[] Sizes() => [Spec("Width", "Width", "512"), Spec("Height", "Height", "384"), Spec("Steps", "Steps", "8")];

    private static ModelParamSpec Spec(string aKey, string aLabel, string aDefault) => new() { Key = aKey, Label = aLabel, Type = "int", DefaultValue = aDefault, Min = 1 };

    private static StudioModelVersion Version(string aModelId, string aName, StudioModelKind aKind, StudioModelReadiness aReadiness, IReadOnlyList<StudioModelTask> aTasks)
    {
        var vPart = new StudioModelPart { PartId = aModelId + "-weights", Role = "weights", FileName = aModelId + ".gguf", SourceRevision = "fixture-r1", SizeBytes = 100, BytesHere = aReadiness == StudioModelReadiness.Verified ? 100 : 0, Sha256 = new string('a', 64) };
        return new StudioModelVersion
        {
            VersionId = StudioModelVersionId.Create(aModelId, "fixture", "gguf", [vPart]), ModelId = aModelId, ModelName = aName, VersionName = "Fixture, Q8", Kind = aKind, Engine = "fixture", Format = "gguf",
            SourceRevision = "fixture-r1", Parts = [vPart], SizeBytes = 100, BytesLeft = aReadiness == StudioModelReadiness.Verified ? 0 : 100, Readiness = aReadiness,
            ReadinessLine = aReadiness == StudioModelReadiness.Verified ? "Ready" : "Not downloaded", Keeper = StudioModelKeeper.TrStudio, Tasks = aTasks,
        };
    }
}
