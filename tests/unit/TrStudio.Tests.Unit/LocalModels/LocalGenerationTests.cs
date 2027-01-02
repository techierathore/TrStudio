using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using static TrStudio.Models.Contracts.StudioReferenceRole;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>Making pictures and clips on this Mac with one exact version (REQ-FN-191, 197, 198, 199). The engine writes tiny real files and loads nothing.</summary>
public sealed class LocalGenerationTests : IDisposable
{
    private const string User = "user-a";
    private readonly string strRoot = Path.Combine(TestTemp.Root, "generation-" + Guid.NewGuid().ToString("N"));
    private readonly TinyEngine objEngine = new();
    private readonly MemoryAssets objAssets = new();
    private readonly ComfyRunGate objGate = new();
    private readonly List<TechieRagAsk> objAsks = [];
    private readonly HeavyModelQueue objQueue;
    private readonly LocalModelLibrary objLibrary;
    private readonly LocalGenerationService objService;
    private Func<TechieRagAsk, string?> objRefusal = static _ => null;

    public LocalGenerationTests()
    {
        objQueue = new HeavyModelQueue(objGate, () => 1_000_000);
        ModelParamSpec Number(string aKey, string? aDefault, double aMinimum, double aMaximum, string aType = "int") => new() { Key = aKey, Type = aType, DefaultValue = aDefault, Min = aMinimum, Max = aMaximum };
        ModelParamSpec[] vPicture = [Number("Width", "64", 32, 256), Number("Height", "64", 32, 256), Number("Steps", "4", 1, 8), new() { Key = "Adapters" }];
        ModelParamSpec[] vClip = [Number("Width", "64", 32, 256), Number("Height", "96", 32, 256), Number("Seconds", "2", 1, 15, "float"), new() { Key = "WithSound", Type = "bool", DefaultValue = "true" }];
        StudioModelTask Task(GenerationTaskType aTask, ModelParamSpec[] aSettings, bool aSound, params StudioModelInput[] aInputs) => new() { Task = aTask, TakesPrompt = true, TakesSeed = true, MakesSound = aSound, Settings = aSettings, Inputs = aInputs };
        objEngine.Tasks["words"] = [Task(GenerationTaskType.TextToImage, vPicture, false)];
        objEngine.Tasks["everything"] =
        [
            Task(GenerationTaskType.TextToImage, vPicture, false),
            Task(GenerationTaskType.ImageToImage, vPicture, false, new StudioModelInput(SourcePicture, 1, 1), new StudioModelInput(Reference, 0, 3)),
            Task(GenerationTaskType.Inpaint, vPicture, false, new StudioModelInput(SourcePicture, 1, 1), new StudioModelInput(Mask, 1, 1)),
            Task(GenerationTaskType.BackgroundRemove, [], false, new StudioModelInput(SourcePicture, 1, 1)) with { TakesPrompt = false, TakesSeed = false },
            Task(GenerationTaskType.Upscale, vPicture, false, new StudioModelInput(SourcePicture, 1, 1)) with { TakesPrompt = false },
            Task(GenerationTaskType.Upscale, vClip, true, new StudioModelInput(SourceClip, 1, 1)) with { TakesPrompt = false },
            Task(GenerationTaskType.TextToVideo, vClip, true),
            Task(GenerationTaskType.TextToVideo, vClip, true, new StudioModelInput(SourceClip, 1, 1)),
            Task(GenerationTaskType.ImageToVideo, vClip, true, new StudioModelInput(FirstFrame, 1, 1), new StudioModelInput(LastFrame, 0, 1)),
            Task(GenerationTaskType.ImageToVideo, vClip, true, new StudioModelInput(Reference, 1, 9), new StudioModelInput(VoiceSample, 0, 3)),
            Task(GenerationTaskType.ImageToVideo, vClip, true, new StudioModelInput(Reference, 1, 1), new StudioModelInput(MotionClip, 1, 1)),
            Task(GenerationTaskType.LipSync, vClip, true, new StudioModelInput(Reference, 1, 1), new StudioModelInput(Soundtrack, 1, 1)),
            Task(GenerationTaskType.ImageToThreeD, [], false, new StudioModelInput(SourcePicture, 1, 1)) with { TakesPrompt = false },
            Task(GenerationTaskType.TextToMusic, [Number("Seconds", "2", 1, 60, "float")], true),
            Task(GenerationTaskType.AdapterTraining, [Number("Steps", "2", 1, 100)], false, new StudioModelInput(TrainingPicture, 2, 40)),
        ];
        objEngine.Tasks["too-large"] = [Task(GenerationTaskType.TextToImage, vPicture, false)];
        objLibrary = new LocalModelLibrary(
            new LocalModelOptions { ModelRoot = Path.Combine(strRoot, "root"), StateFolder = Path.Combine(strRoot, "state"), UsableBytes = () => 1_000_000 },
            () => throw new InvalidOperationException("The network was used."), [objEngine],
            [new Given([Model("words", 400), Model("everything", 500), Model("no-engine", 600), Model("too-large", 700) with { NeededBytes = 2_000_000 }, Model("half", 800)])], objQueue);
        Write("words", 400);
        Write("everything", 500);
        Write("no-engine", 600);
        Write("too-large", 700);
        Write("half", 300);
        objService = new LocalGenerationService(objLibrary, objQueue, [objEngine], objAssets, aUser => Directory.CreateDirectory(Path.Combine(strRoot, "library", aUser)).FullName,
            (aAsk, _) =>
            {
                lock (objAsks)
                {
                    objAsks.Add(aAsk);
                }

                return System.Threading.Tasks.Task.FromResult(objRefusal(aAsk));
            }, NullLogger<LocalGenerationService>.Instance, objQueue);
    }

    public void Dispose() => Directory.Delete(strRoot, true);

    [Fact(DisplayName = "REQ-FN-191 WordsBecomeAKeptPictureMadeWithExactlyTheChosenVersion")]
    public async Task WordsBecomeAPicture()
    {
        var vRequest = await RequestAsync("words", GenerationTaskType.TextToImage) with { Seed = 7, Label = "Kite" };
        vRequest.Settings.Width = 128;
        var vCheck = await objService.CheckAsync(vRequest, User);
        Assert.True(vCheck.CanRun);
        Assert.Equal((128, 64, 4), (vCheck.EffectiveSettings.Width, vCheck.EffectiveSettings.Height, vCheck.EffectiveSettings.Steps));
        Assert.Empty(objEngine.Works);

        var vJob = await objService.StartAsync(vRequest, User);
        Assert.Equal(vJob.JobId, (await objService.StartAsync(vRequest, User)).JobId);
        var vEvents = await EventsAsync(vJob.JobId);
        Assert.Equal(Enumerable.Range(1, vEvents.Count).Select(aNumber => (long)aNumber), vEvents.Select(aEvent => aEvent.Sequence));
        Assert.Equal([JobState.Queued, JobState.Running, JobState.Succeeded], vEvents.Select(aEvent => aEvent.Job.State).Distinct());
        Assert.Single(vEvents, aEvent => aEvent.IsLast);
        var vDone = vEvents[^1].Job;
        Assert.Equal((7L, vRequest.ModelVersionId), (vDone.SeedUsed, vDone.ModelVersionId));
        var vResult = Assert.Single(vDone.Results);
        Assert.Equal(("image", 128, 64, false), (vResult.Kind, vResult.Width, vResult.Height, vResult.HasSound));
        Assert.Null(vDone.Measurements.PeakMemoryBytes);
        Assert.NotNull(vDone.Measurements.WaitSeconds);
        var vKept = objAssets.All[vResult.AssetId];
        Assert.Equal((vJob.JobId, User, 7L), (vKept.JobId, vKept.UserId, vKept.SeedUsed));
        Assert.Equal(vResult.Sha256, TinyHub.Sha(File.ReadAllBytes(vKept.StoragePath)));
        using var vParameters = JsonDocument.Parse(vKept.ParamsJson);
        Assert.Equal((vRequest.ModelVersionId, "a paper kite", "Kite"), (vParameters.RootElement.GetProperty("versionId").GetString(), vParameters.RootElement.GetProperty("prompt").GetString(), vParameters.RootElement.GetProperty("title").GetString()));
        var vWork = Assert.Single(objEngine.Works);
        Assert.Equal(vRequest.ModelVersionId, vWork.Version.VersionId);
        Assert.True(File.Exists(vWork.Version.Parts[0].LocalPath));
        Assert.False(objGate.IsHeld);
        Assert.True((await objLibrary.GetVersionAsync(vRequest.ModelVersionId)).Tasks.Single().Proven);
        Assert.Equal(2, (await EventsAsync(vJob.JobId, vEvents.Count - 2)).Count);
    }

    [Fact(DisplayName = "REQ-FN-191 AVersionThatCannotDoItIsRefusedWithTheReasonAndNoOtherIsUsed")]
    public async Task NothingElseIsUsed()
    {
        await RefusedAsync(new StudioGenerationRequest { Task = GenerationTaskType.TextToImage, ModelVersionId = "words--000000000000", Prompt = "x" }, StudioErrorCode.NotFound);
        await RefusedAsync(await RequestAsync("half", GenerationTaskType.TextToImage), StudioErrorCode.ModelNotReady);
        await RefusedAsync(await RequestAsync("no-engine", GenerationTaskType.TextToImage), StudioErrorCode.ModelIncompatible);
        await RefusedAsync(await RequestAsync("too-large", GenerationTaskType.TextToImage), StudioErrorCode.NotEnoughMemory);
        await RefusedAsync(await RequestAsync("words", GenerationTaskType.ImageToThreeD), StudioErrorCode.InputNotSupported);
        await RefusedAsync(await RequestAsync("words", GenerationTaskType.TextToImage) with { Prompt = " " }, StudioErrorCode.InvalidRequest);
        await RefusedAsync(await RequestAsync("words", GenerationTaskType.TextToImage, (SourcePicture, Picture())), StudioErrorCode.InputNotSupported);
        await RefusedAsync(await RequestAsync("everything", GenerationTaskType.ImageToImage), StudioErrorCode.InputNotSupported);
        await RefusedAsync(await RequestAsync("everything", GenerationTaskType.ImageToImage, (SourcePicture, Guid.NewGuid())), StudioErrorCode.NotFound);
        await RefusedAsync(await RequestAsync("everything", GenerationTaskType.ImageToImage, (SourcePicture, objAssets.Add("somebody-else", strRoot, "theirs.png", TinyMedia.Png(8, 8)))), StudioErrorCode.NotFound);
        foreach (var vChange in new Action<StudioGenerationSettings>[] { aSettings => aSettings.Guidance = 3, aSettings => aSettings.NegativePrompt = "rain", aSettings => aSettings.Extra["shift"] = "3", aSettings => aSettings.WithSound = true, aSettings => aSettings.Seconds = 4 })
        {
            var vRequest = await RequestAsync("words", GenerationTaskType.TextToImage);
            vChange(vRequest.Settings);
            await RefusedAsync(vRequest, StudioErrorCode.InputNotSupported);
        }

        var vLarge = await RequestAsync("words", GenerationTaskType.TextToImage);
        vLarge.Settings.Width = 257;
        await RefusedAsync(vLarge, StudioErrorCode.InvalidRequest);
        Assert.Empty(objEngine.Works);
        Assert.Empty(objQueue.GetEntries(User));
    }

    public static TheoryData<string, GenerationTaskType, StudioReferenceRole[], string, string> EveryKindOfWork => new()
    {
        { "REQ-FN-191 edit", GenerationTaskType.ImageToImage, [SourcePicture, Reference], "make it red", "image" },
        { "REQ-FN-191 mask", GenerationTaskType.Inpaint, [SourcePicture, Mask], "a red kite", "image" },
        { "REQ-FN-197 erase", GenerationTaskType.Inpaint, [SourcePicture, Mask], "", "image" },
        { "REQ-FN-191 background", GenerationTaskType.BackgroundRemove, [SourcePicture], "", "image" },
        { "REQ-FN-197 enlarge a picture", GenerationTaskType.Upscale, [SourcePicture], "", "image" },
        { "REQ-FN-197 enlarge a clip", GenerationTaskType.Upscale, [SourceClip], "", "video" },
        { "REQ-FN-191 words to clip", GenerationTaskType.TextToVideo, [], "a kite flies", "video" },
        { "REQ-FN-191 first and last frame", GenerationTaskType.ImageToVideo, [FirstFrame, LastFrame], "a kite flies", "video" },
        { "REQ-FN-197 longer", GenerationTaskType.TextToVideo, [SourceClip], "it lands", "video" },
        { "REQ-FN-197 follow a movement", GenerationTaskType.ImageToVideo, [Reference, MotionClip], "a dance", "video" },
        { "REQ-FN-197 talk to a recording", GenerationTaskType.LipSync, [Reference, Soundtrack], "she speaks", "video" },
        { "REQ-FN-199 3D object", GenerationTaskType.ImageToThreeD, [SourcePicture], "", "model3d" },
        { "REQ-FN-199 music", GenerationTaskType.TextToMusic, [], "a slow flute", "audio" },
    };

    [Theory(DisplayName = "REQ-FN-197 EveryKindOfWorkGetsItsInputsInOrderAndItsResultIsKept")]
    [MemberData(nameof(EveryKindOfWork))]
    public async Task EveryKind(string aName, GenerationTaskType aTask, StudioReferenceRole[] aRoles, string aPrompt, string aKind)
    {
        var vRequest = await RequestAsync("everything", aTask, [.. aRoles.Select(aRole => (aRole, Asset(aRole)))]) with { Prompt = aPrompt };
        var vDone = await DoneAsync(vRequest);
        Assert.True(vDone.State == JobState.Succeeded, $"{aName}: {vDone.Line}");
        Assert.Equal(aKind, Assert.Single(vDone.Results).Kind);
        Assert.Equal(aRoles, Assert.Single(objEngine.Works).Inputs.Select(aInput => aInput.Role));
        Assert.Equal(vRequest.References.Select(aReference => objAssets.All[aReference.AssetId].StoragePath), objEngine.Works[0].Inputs.Select(aInput => aInput.Path));
        var vRefused = vRequest with { RequestId = Guid.NewGuid(), ModelVersionId = await IdAsync("words") };
        await RefusedAsync(vRefused, StudioErrorCode.InputNotSupported);
        Assert.Single(objEngine.Works);
    }

    [Fact(DisplayName = "REQ-FN-191 ASilentClipHasNoSoundTrackAndAnEngineThatForgetsItKeepsNothing")]
    public async Task SilentClips()
    {
        var vRequest = await RequestAsync("everything", GenerationTaskType.TextToVideo);
        vRequest.Settings.WithSound = false;
        vRequest.Settings.Seconds = 5;
        var vDone = await DoneAsync(vRequest);
        Assert.Equal((JobState.Succeeded, false, 5.04), (vDone.State, vDone.Results[0].HasSound, vDone.Results[0].Seconds));
        Assert.Equal(("Seconds", "5", "5.04"), Assert.Single(vDone.Differences) is var vOne ? (vOne.Key, vOne.Asked, vOne.Used) : default);
        Assert.True((await DoneAsync(await RequestAsync("everything", GenerationTaskType.TextToVideo))).Results[0].HasSound);

        objEngine.ForgetsSilence = true;
        var vKept = objAssets.All.Count;
        var vWrong = await DoneAsync(vRequest with { RequestId = Guid.NewGuid() });
        Assert.Equal((JobState.Failed, StudioErrorCode.EngineFailed), (vWrong.State, vWrong.Error!.Code));
        Assert.Equal(vKept, objAssets.All.Count);
    }

    [Fact(DisplayName = "REQ-FN-191 TwoUsersJobsNeverRunTogetherTheSecondSaysItsPlaceAndNobodySeesTheOthersJob")]
    public async Task TheQueueIsShared()
    {
        objEngine.Hold = new TaskCompletionSource();
        var vFirst = await objService.StartAsync(await RequestAsync("words", GenerationTaskType.TextToImage) with { Label = "Mine" }, User);
        await UntilAsync(() => objEngine.Works.Count == 1);
        var vSecond = await objService.StartAsync(await RequestAsync("everything", GenerationTaskType.TextToVideo) with { Label = "Theirs" }, "user-b");
        await UntilAsync(async () => (await objService.GetAsync(vSecond.JobId, "user-b")).QueuePlace == 1);
        var vWaits = await objService.GetAsync(vSecond.JobId, "user-b");
        Assert.Equal((JobState.Queued, "Waiting: 1 before you."), (vWaits.State, vWaits.Line));
        Assert.Equal(["Mine", null], objQueue.GetEntries(User).Select(aEntry => aEntry.Label));
        foreach (var vPeek in new Func<Task>[] { () => objService.GetAsync(vSecond.JobId, User), () => objService.CancelAsync(vSecond.JobId, User), () => EventsAsync(vSecond.JobId) })
        {
            Assert.Equal(StudioErrorCode.NotFound, (await Assert.ThrowsAsync<StudioContractException>(vPeek)).Error.Code);
        }

        Assert.Single(objEngine.Works);
        objEngine.Hold.SetResult();
        Assert.Equal(JobState.Succeeded, (await EventsAsync(vSecond.JobId, 0, "user-b"))[^1].Job.State);
        Assert.Equal(JobState.Succeeded, (await EventsAsync(vFirst.JobId))[^1].Job.State);
        Assert.Equal((1, 2), (objEngine.MostAtOnce, objEngine.Works.Count));
    }

    [Fact(DisplayName = "REQ-FN-191 StopEndsTheJobAtOnceKeepsNothingAndTheNextWaitsUntilTheEngineLetsGo")]
    public async Task Stop()
    {
        objEngine.Hold = new TaskCompletionSource();
        objEngine.FinishesAnyway = true;
        var vRuns = await objService.StartAsync(await RequestAsync("words", GenerationTaskType.TextToImage), User);
        await UntilAsync(() => objEngine.Works.Count == 1);
        var vWaits = await objService.StartAsync(await RequestAsync("words", GenerationTaskType.TextToImage), User);
        var vNext = await objService.StartAsync(await RequestAsync("words", GenerationTaskType.TextToImage), User);
        Assert.Equal(JobState.Cancelled, (await objService.CancelAsync(vWaits.JobId, User)).State);
        Assert.Equal((JobState.Cancelled, 0), await objService.CancelAsync(vRuns.JobId, User) is var vStopped ? (vStopped.State, vStopped.Results.Count) : default);
        Assert.Equal(JobState.Cancelled, (await EventsAsync(vRuns.JobId))[^1].Job.State);
        await UntilAsync(() => objQueue.GetEntries(User).Count == 2);
        await Task.Delay(50);
        Assert.True(objGate.IsHeld);
        Assert.Single(objEngine.Works);
        objEngine.Hold.SetResult();
        Assert.Equal(JobState.Succeeded, (await EventsAsync(vNext.JobId))[^1].Job.State);
        Assert.Equal((2, 1), (objEngine.Works.Count, objAssets.All.Count));
        Assert.Single(Directory.EnumerateFiles(Path.Combine(strRoot, "library"), "*", SearchOption.AllDirectories));
        Assert.Equal(JobState.Cancelled, (await objService.CancelAsync(vRuns.JobId, User)).State);
        Assert.Equal(JobState.Succeeded, (await objService.CancelAsync(vNext.JobId, User)).State);
    }

    [Fact(DisplayName = "REQ-FN-191 AFailureSaysWhyKeepsNothingAndANewTryWorks")]
    public async Task FailAndRetry()
    {
        objEngine.Fails = "out of something";
        var vRequest = await RequestAsync("words", GenerationTaskType.TextToImage);
        var vFailed = await DoneAsync(vRequest);
        Assert.Equal((JobState.Failed, StudioErrorCode.EngineFailed, true, "out of something"), (vFailed.State, vFailed.Error!.Code, vFailed.Error.CanRetry, vFailed.Error.Detail));
        objEngine.Fails = null;
        objEngine.MakesNothing = true;
        Assert.Equal((JobState.Failed, 0), await DoneAsync(vRequest with { RequestId = Guid.NewGuid() }) is var vEmpty ? (vEmpty.State, vEmpty.Results.Count) : default);
        Assert.Empty(objAssets.All);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(strRoot, "library"), "*", SearchOption.AllDirectories));
        objEngine.MakesNothing = false;
        Assert.Equal(JobState.Succeeded, (await DoneAsync(vRequest with { RequestId = Guid.NewGuid() })).State);
        Assert.False(objGate.IsHeld);
    }

    [Fact(DisplayName = "REQ-FN-191 ConsentAndBytesAreCheckedWhenAskedAndAgainWhenTheWorkStarts")]
    public async Task CheckedAgain()
    {
        var vCharacter = Guid.NewGuid();
        var vPicture = Picture();
        var vRequest = await RequestAsync("everything", GenerationTaskType.ImageToVideo, (Reference, vPicture), (VoiceSample, Asset(VoiceSample)));
        vRequest.References[0].CharacterId = vCharacter;
        vRequest.References[1].CharacterId = vCharacter;
        objRefusal = _ => "No face consent is recorded for this person, so nothing was made.";
        await RefusedAsync(vRequest, StudioErrorCode.ConsentMissing);
        Assert.Equal((vPicture, vRequest.References[1].AssetId, vCharacter, vCharacter), (objAsks[^1].Pictures.Single(), objAsks[^1].Voices.Single(), objAsks[^1].Characters.Single(), objAsks[^1].SpeakerCharacters.Single()));
        objRefusal = _ => "Refused by the safety check, so nothing was made: a minor.";
        await RefusedAsync(vRequest, StudioErrorCode.SafetyRefused);

        // Withdrawn while the job waited.
        objRefusal = static _ => null;
        var vTurn = await objQueue.EnterAsync(new HeavyModelWork { UserId = "chat", ModelVersionId = "chat" });
        var vWaits = await objService.StartAsync(vRequest with { RequestId = Guid.NewGuid() }, User);
        objRefusal = _ => "The consent was withdrawn, so nothing was made.";
        await vTurn.DisposeAsync();
        var vBlocked = (await EventsAsync(vWaits.JobId))[^1].Job;
        Assert.Equal((JobState.Blocked, StudioErrorCode.ConsentMissing), (vBlocked.State, vBlocked.Error!.Code));

        // The picture was replaced while the job waited, or is not the one that was checked.
        objRefusal = static _ => null;
        vTurn = await objQueue.EnterAsync(new HeavyModelWork { UserId = "chat", ModelVersionId = "chat" });
        vWaits = await objService.StartAsync(vRequest with { RequestId = Guid.NewGuid() }, User);
        File.WriteAllBytes(objAssets.All[vPicture].StoragePath, TinyMedia.Png(16, 16, 3));
        await vTurn.DisposeAsync();
        Assert.Equal((JobState.Failed, StudioErrorCode.BytesChanged), (await EventsAsync(vWaits.JobId))[^1].Job is var vOther ? (vOther.State, vOther.Error!.Code) : default);
        vRequest.References[0].Sha256 = new string('a', 64);
        await RefusedAsync(vRequest with { RequestId = Guid.NewGuid() }, StudioErrorCode.BytesChanged);
        Assert.Empty(objEngine.Works);
    }

    [Fact(DisplayName = "REQ-FN-192 REQ-FN-198 an adapter is not kept when the agreement to a picture ends while it is learnt")]
    public async Task AnAdapterIsNotKeptWithoutTheAgreement()
    {
        var vRequest = await RequestAsync("everything", GenerationTaskType.AdapterTraining, (TrainingPicture, Picture("p1.png")), (TrainingPicture, Picture("p2.png")));
        vRequest.References.ForEach(aReference => aReference.PersonName = "Asha");
        objAsks.Clear();
        objRefusal = _ => objAsks.Count > 5 ? "No face consent is recorded for Asha, so nothing was made." : null;

        var vEnd = (await EventsAsync((await objService.StartAsync(vRequest, User)).JobId))[^1].Job;

        Assert.Equal((JobState.Blocked, StudioErrorCode.ConsentMissing), (vEnd.State, vEnd.Error!.Code));
        Assert.Equal("No face consent is recorded for Asha, so the result was not kept.", vEnd.Line);
        Assert.Null(vEnd.MadeVersionId);
        Assert.Single(objEngine.Works);
        Assert.DoesNotContain((await objLibrary.GetCatalogueAsync()).Versions, aVersion => aVersion.Keeper == StudioModelKeeper.TrStudio && aVersion.Kind == StudioModelKind.Adapter);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(strRoot, "library"), "*.safetensors", SearchOption.AllDirectories));
    }

    [Fact(DisplayName = "REQ-FN-198 AnAdapterIsLearntOnlyWithConsentForEachPictureAndThenServesThisVersion")]
    public async Task Adapters()
    {
        var vRequest = await RequestAsync("everything", GenerationTaskType.AdapterTraining, (TrainingPicture, Picture("p1.png")), (TrainingPicture, Picture("p2.png")));
        vRequest.References.ForEach(aReference => aReference.PersonName = "Asha");
        objRefusal = aAsk => aAsk.FaceOf == "Asha" ? "No face consent is recorded for Asha." : null;
        await RefusedAsync(vRequest, StudioErrorCode.ConsentMissing);
        objRefusal = static _ => null;
        objAsks.Clear();
        var vDone = await DoneAsync(vRequest);
        Assert.Equal((JobState.Succeeded, 0), (vDone.State, vDone.Results.Count));
        Assert.All(objAsks, aAsk => Assert.Single(aAsk.Pictures));
        // Each picture by itself, three times: when it is asked for, when its turn comes, and before the adapter is kept.
        Assert.Equal(6, objAsks.Count);
        var vAdapter = await objLibrary.GetVersionAsync(vDone.MadeVersionId!);
        Assert.Equal((StudioModelKind.Adapter, StudioModelKeeper.TrStudio), (vAdapter.Kind, vAdapter.Keeper));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(strRoot, "library"), "*.safetensors", SearchOption.AllDirectories));

        var vUse = await RequestAsync("everything", GenerationTaskType.TextToImage);
        vUse.Settings.Adapters.Add(new StudioAdapterUse(vAdapter.VersionId, 0.8));
        Assert.Equal(JobState.Succeeded, (await DoneAsync(vUse)).State);
        Assert.Equal((vAdapter.VersionId, 0.8), objEngine.Works[^1].Adapters.Single() is var vUsed ? (vUsed.Version.VersionId, vUsed.Strength) : default);
        vUse.Settings.Adapters[0] = new StudioAdapterUse("gone--000000000000", 1);
        await RefusedAsync(vUse with { RequestId = Guid.NewGuid() }, StudioErrorCode.NotFound);
    }

    [Fact(DisplayName = "REQ-FN-196 AnAdapterIsInUseFromTheMomentAJobWithItIsAskedForUntilItIsOver")]
    public async Task AdaptersAreInUse()
    {
        var vMade = await DoneAsync(await RequestAsync("everything", GenerationTaskType.AdapterTraining, (TrainingPicture, Picture("p1.png")), (TrainingPicture, Picture("p2.png"))));
        var vRequest = await RequestAsync("everything", GenerationTaskType.TextToImage);
        vRequest.Settings.Adapters.Add(new StudioAdapterUse(vMade.MadeVersionId!, 0.8));
        Assert.False(objQueue.IsInUse(vMade.MadeVersionId!));
        objEngine.Hold = new TaskCompletionSource();
        var vJob = await objService.StartAsync(vRequest, User);
        Assert.True(objQueue.IsInUse(vMade.MadeVersionId!));
        objEngine.Hold.SetResult();
        await foreach (var _ in objService.WatchAsync(vJob.JobId, User))
        {
        }

        var vEnd = DateTime.UtcNow.AddSeconds(5);
        while (objQueue.IsInUse(vMade.MadeVersionId!))
        {
            Assert.True(DateTime.UtcNow < vEnd, "The adapter is still in use after its job.");
            await Task.Delay(10);
        }
    }

    [Fact(DisplayName = "REQ-FN-198 AnAdapterIsListedWithItsModelAndRefusedForAnyOther")]
    public async Task AdapterOfAnotherModel()
    {
        var vMade = await DoneAsync(await RequestAsync("everything", GenerationTaskType.AdapterTraining, (TrainingPicture, Picture("p1.png")), (TrainingPicture, Picture("p2.png"))));
        var vAdapter = await objLibrary.GetVersionAsync(vMade.MadeVersionId!);
        Assert.Contains("for everything", vAdapter.VersionName, StringComparison.Ordinal);
        Assert.Equal(StudioModelReadiness.Verified, vAdapter.Readiness);

        // The model it was learnt with takes it; another model that takes adapters does not get it, and nothing starts.
        var vOther = await RequestAsync("words", GenerationTaskType.TextToImage);
        vOther.Settings.Adapters.Add(new StudioAdapterUse(vAdapter.VersionId, 0.8));
        var vMadeSoFar = objEngine.Works.Count;
        await RefusedAsync(vOther, StudioErrorCode.InputNotSupported);
        Assert.Contains("belongs to everything", (await objService.CheckAsync(vOther, User)).Problems[0].Message, StringComparison.Ordinal);
        Assert.Equal(vMadeSoFar, objEngine.Works.Count);

        // One whose model nobody named is not guessed at.
        var vFile = Path.Combine(strRoot, "found.safetensors");
        File.WriteAllBytes(vFile, LocalModelLibraryTests.Safetensors(777));
        var vUnknown = await objLibrary.AddMadeAsync(new LocalModelDefinition { ModelId = "found", ModelName = "Found", VersionName = "As it is", Kind = StudioModelKind.Adapter, Format = "safetensors", Files = [new LocalModelFile { Role = "adapter", FileName = "found.safetensors" }] }, vFile);
        vOther.Settings.Adapters[0] = new StudioAdapterUse(vUnknown.VersionId, 1);
        await RefusedAsync(vOther, StudioErrorCode.InputNotSupported);

        // An engine that knows better than the list may say so.
        objEngine.Takes = (aBase, aAdapter) => aBase.ModelId == "words" && aAdapter.ModelId == "found";
        Assert.True((await objService.CheckAsync(vOther, User)).CanRun);
    }

    private static LocalModelDefinition Model(string aModel, int aSize) => new()
    {
        ModelId = aModel, ModelName = aModel, VersionName = "Tiny", Kind = StudioModelKind.Picture, Engine = aModel == "no-engine" ? "" : "tiny-engine", Format = "gguf", Folder = "media/" + aModel,
        Files = [new LocalModelFile { FileName = "w.gguf", SizeBytes = aSize }],
    };

    private void Write(string aModel, long aSize)
    {
        var vPath = Path.Combine(strRoot, "root", "media", aModel, "w.gguf");
        Directory.CreateDirectory(Path.GetDirectoryName(vPath)!);
        File.WriteAllBytes(vPath, new byte[aSize]);
    }

    private Guid Picture(string aName = "picture.png") => objAssets.Add(User, Path.Combine(strRoot, "inputs"), aName, TinyMedia.Png(32, 32));

    private Guid Asset(StudioReferenceRole aRole) => aRole switch
    {
        SourceClip or MotionClip => objAssets.Add(User, Path.Combine(strRoot, "inputs"), $"{aRole}.mp4", TinyMedia.Mp4(64, 64, 2, true), "video"),
        VoiceSample or Soundtrack => objAssets.Add(User, Path.Combine(strRoot, "inputs"), $"{aRole}.wav", TinyMedia.Wav(3), "audio"),
        _ => Picture($"{aRole}.png"),
    };

    private async Task<string> IdAsync(string aModel) => (await objLibrary.GetCatalogueAsync()).Versions.Single(aVersion => aVersion.ModelId == aModel).VersionId;

    private async Task<StudioGenerationRequest> RequestAsync(string aModel, GenerationTaskType aTask, params (StudioReferenceRole Role, Guid Asset)[] aReferences) => new()
    {
        Task = aTask, ModelVersionId = await IdAsync(aModel), Prompt = "a paper kite", References = [.. aReferences.Select(aReference => new StudioAssetReference { AssetId = aReference.Asset, Role = aReference.Role })],
    };

    private async Task RefusedAsync(StudioGenerationRequest aRequest, StudioErrorCode aCode)
    {
        var vCheck = await objService.CheckAsync(aRequest, User);
        Assert.False(vCheck.CanRun);
        Assert.Contains(aCode, vCheck.Problems.Select(aProblem => aProblem.Code));
        var vError = await Assert.ThrowsAsync<StudioContractException>(() => objService.StartAsync(aRequest, User));
        Assert.Equal(vCheck.Problems[0].Code, vError.Error.Code);
        Assert.False(string.IsNullOrWhiteSpace(vError.Error.Message));
    }

    private async Task<StudioGenerationJob> DoneAsync(StudioGenerationRequest aRequest) => (await EventsAsync((await objService.StartAsync(aRequest, User)).JobId))[^1].Job;

    private async Task<List<StudioGenerationEvent>> EventsAsync(Guid aJobId, long aAfter = 0, string aUser = User)
    {
        using var vLimit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var vEvents = new List<StudioGenerationEvent>();
        await foreach (var vEvent in objService.WatchAsync(aJobId, aUser, aAfter, vLimit.Token))
        {
            vEvents.Add(vEvent);
        }

        return vEvents;
    }

    private static Task UntilAsync(Func<bool> aDone) => UntilAsync(() => Task.FromResult(aDone()));

    private static async Task UntilAsync(Func<Task<bool>> aDone)
    {
        var vEnd = DateTime.UtcNow.AddSeconds(15);
        while (!await aDone())
        {
            Assert.True(DateTime.UtcNow < vEnd, "It did not happen in time.");
            await Task.Delay(10);
        }
    }

    private sealed class Given(LocalModelDefinition[] aDefinitions) : ILocalModelContributor
    {
        public IReadOnlyList<LocalModelDefinition> GetDefinitions() => aDefinitions;
    }
}
