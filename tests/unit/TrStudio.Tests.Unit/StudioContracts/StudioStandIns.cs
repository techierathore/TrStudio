using System.Runtime.CompilerServices;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Services;

namespace TrStudio.Tests.Unit.StudioContracts;

/// <summary>
/// TEST ONLY: tiny stand-ins for the local studio's contract (BRD-374). They load, fetch and make nothing. A stand-in succeeds only with
/// what the test itself put in; without that it answers NotAvailable, so no test can pass on a made-up result.
/// </summary>
internal static class StandIn
{
    /// <summary>The user of the examples.</summary>
    public const string User = "standin-user";

    /// <summary>The failure of everything a test did not set up.</summary>
    public static StudioError NotSetUp { get; } = new(StudioErrorCode.NotAvailable, "Test stand-in: nothing was set up here.");

    /// <summary>The failure.</summary>
    public static StudioContractException Fails(StudioErrorCode aCode, string aMessage) => new(new StudioError(aCode, aMessage));

    /// <summary>A picture version with one invented part.</summary>
    public static StudioModelVersion PictureVersion(StudioModelReadiness aReadiness = StudioModelReadiness.Verified)
    {
        var vHere = aReadiness == StudioModelReadiness.Verified;
        var vPart = new StudioModelPart
        {
            PartId = "standin-weights", Role = "weights", FileName = "standin.gguf", SourceRevision = "r1", SizeBytes = 100,
            BytesHere = vHere ? 100 : 0, Sha256 = new string('a', 64),
        };
        return new StudioModelVersion
        {
            VersionId = StudioModelVersionId.Create("standin-picture", "standin", "gguf", [vPart]), ModelId = "standin-picture",
            ModelName = "Stand-in", VersionName = "Test", Kind = StudioModelKind.Picture, Engine = "standin", Format = "gguf", SourceRevision = "r1",
            Parts = [vPart], SizeBytes = 100, BytesLeft = vHere ? 0 : 100, Readiness = aReadiness, Keeper = vHere ? StudioModelKeeper.TrStudio : StudioModelKeeper.None,
            Tasks =
            [
                new StudioModelTask { Task = GenerationTaskType.TextToImage, TakesPrompt = true, TakesSeed = true },
                new StudioModelTask { Task = GenerationTaskType.ImageToImage, TakesPrompt = true, TakesSeed = true, Inputs = [new(StudioReferenceRole.SourcePicture, 1, 1)] },
            ],
        };
    }
}

/// <summary>A library that knows only the versions it was given. A download ends only when the test says so.</summary>
internal sealed class StandInModelLibrary(params StudioModelVersion[] aVersions) : IStudioModelLibrary
{
    private readonly Dictionary<string, StudioModelVersion> objVersions = aVersions.ToDictionary(aVersion => aVersion.VersionId);
    private readonly Dictionary<Guid, StudioModelTransfer> objTransfers = [];
    private readonly Dictionary<Guid, (StudioModelRemovalPreview Preview, StudioModelVersion Seen)> objPreviews = [];
    private readonly Dictionary<Guid, StudioModelVersion> objRemoved = [];

    public Task<StudioModelCatalogue> GetCatalogueAsync(StudioModelKind? aKind = null, CancellationToken aCancellationToken = default)
    {
        aCancellationToken.ThrowIfCancellationRequested();
        var vVersions = objVersions.Values.Where(aVersion => aKind is null || aVersion.Kind == aKind).ToArray();
        return Task.FromResult(new StudioModelCatalogue
        {
            Versions = vVersions, ReadUtc = DateTime.UtcNow,
            DiskBytes = objVersions.Values.SelectMany(aVersion => aVersion.Parts).DistinctBy(aPart => aPart.PartId).Sum(aPart => aPart.BytesHere),
        });
    }

    public Task<StudioModelVersion> GetVersionAsync(string aVersionId, CancellationToken aCancellationToken = default) =>
        objVersions.TryGetValue(aVersionId, out var vVersion) ? Task.FromResult(vVersion) : throw StandIn.Fails(StudioErrorCode.NotFound, "No such version.");

    public Task<StudioModelInspection> InspectAsync(StudioModelInspectRequest aRequest, string aUserId, CancellationToken aCancellationToken = default) =>
        throw new StudioContractException(StandIn.NotSetUp);

    public async Task<StudioModelTransfer> StartGetAsync(string aVersionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vVersion = await GetVersionAsync(aVersionId, aCancellationToken);
        var vRunning = objTransfers.Values.FirstOrDefault(aTransfer => aTransfer.VersionId == aVersionId && aTransfer.State == StudioTransferState.Downloading);
        return vRunning ?? Keep(new StudioModelTransfer { TransferId = Guid.NewGuid(), VersionId = aVersionId, State = StudioTransferState.Downloading, BytesLeft = vVersion.BytesLeft });
    }

    public Task<StudioModelTransfer> ResumeGetAsync(Guid aTransferId, string aUserId, CancellationToken aCancellationToken = default) =>
        Task.FromResult(Keep(Transfer(aTransferId) with { State = StudioTransferState.Downloading, BytesFetched = 0 }));

    public Task<StudioModelTransfer> CancelGetAsync(Guid aTransferId, string aUserId, CancellationToken aCancellationToken = default) =>
        Task.FromResult(Transfer(aTransferId) is { State: StudioTransferState.Completed } vDone ? vDone : Keep(Transfer(aTransferId) with { State = StudioTransferState.Cancelled }));

    public Task<IReadOnlyList<StudioModelTransfer>> GetTransfersAsync(CancellationToken aCancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StudioModelTransfer>>(objTransfers.Values.ToArray());

    /// <summary>The test says that bytes came.</summary>
    public void Bytes(Guid aTransferId, long aBytes)
    {
        var vTransfer = Transfer(aTransferId);
        Keep(vTransfer with { BytesHere = vTransfer.BytesHere + aBytes, BytesLeft = vTransfer.BytesLeft - aBytes, BytesFetched = vTransfer.BytesFetched + aBytes });
    }

    /// <summary>The test says that a version changed on disk.</summary>
    public void Change(StudioModelVersion aVersion) => objVersions[aVersion.VersionId] = aVersion;

    public async Task<StudioModelRemovalPreview> PreviewRemovalAsync(string aVersionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vVersion = await GetVersionAsync(aVersionId, aCancellationToken);
        var vOurs = vVersion.Keeper == StudioModelKeeper.TrStudio;
        var vRemoves = vVersion.Parts.Where(aPart => vOurs && !aPart.IsShared).ToArray();
        var vPreview = new StudioModelRemovalPreview
        {
            PreviewId = Guid.NewGuid(), VersionId = aVersionId, Removes = vRemoves, Keeps = vVersion.Parts.Except(vRemoves).ToArray(), BytesFreed = vRemoves.Sum(aPart => aPart.BytesHere),
            Refusal = vOurs ? null : new StudioError(StudioErrorCode.PermissionDenied, "TrStudio does not keep these files."), ExpiresUtc = DateTime.UtcNow.AddMinutes(5),
        };
        objPreviews[vPreview.PreviewId] = (vPreview, vVersion);
        return vPreview;
    }

    public Task<StudioModelRemoval> ConfirmRemovalAsync(Guid aPreviewId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (!objPreviews.Remove(aPreviewId, out var vKept) || !objVersions.TryGetValue(vKept.Preview.VersionId, out var vNow) || vNow != vKept.Seen)
        {
            throw StandIn.Fails(StudioErrorCode.PreviewExpired, "The files changed. Look again.");
        }

        if (vKept.Preview.Refusal is { } vRefusal)
        {
            throw new StudioContractException(vRefusal);
        }

        objVersions.Remove(vNow.VersionId);
        var vRemoval = new StudioModelRemoval { RemovalId = Guid.NewGuid(), VersionId = vNow.VersionId, RemovedUtc = DateTime.UtcNow };
        objRemoved[vRemoval.RemovalId] = vNow;
        return Task.FromResult(vRemoval);
    }

    public Task<StudioModelVersion> UndoRemovalAsync(Guid aRemovalId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (!objRemoved.Remove(aRemovalId, out var vVersion))
        {
            throw StandIn.Fails(StudioErrorCode.NotFound, "Nothing to bring back.");
        }

        return Task.FromResult(objVersions[vVersion.VersionId] = vVersion);
    }

    private StudioModelTransfer Transfer(Guid aId) => objTransfers.TryGetValue(aId, out var vTransfer) ? vTransfer : throw StandIn.Fails(StudioErrorCode.NotFound, "No such download.");

    private StudioModelTransfer Keep(StudioModelTransfer aTransfer) => objTransfers[aTransfer.TransferId] = aTransfer;
}

/// <summary>A queue with one turn. It keeps the contract's order; it does not hold the app's real gate.</summary>
internal sealed class StandInHeavyModelQueue(long aUsableBytes = 0) : IHeavyModelQueue
{
    private readonly object objLock = new();
    private readonly List<Entry> objEntries = [];
    private readonly List<IHeavyModelHolder> objHolders = [];

    public async Task<IHeavyModelTurn> EnterAsync(HeavyModelWork aWork, IProgress<int>? aPlace = null, CancellationToken aCancellationToken = default)
    {
        aCancellationToken.ThrowIfCancellationRequested();
        var vEntry = new Entry(aWork, aPlace, DateTime.UtcNow);
        lock (objLock)
        {
            objEntries.Add(vEntry);
            Tell();
        }

        try
        {
            await vEntry.Turn.Task.WaitAsync(aCancellationToken);
            foreach (var vHolder in Holders().Where(aHolder => aHolder.LoadedVersionId is { } vLoaded && vLoaded != aWork.ModelVersionId
                && !(aHolder.LoadedBytes + aWork.NeededBytes <= aUsableBytes)))
            {
                await vHolder.LetGoAsync(aCancellationToken);
            }

            return new Turn(this, vEntry, DateTime.UtcNow - vEntry.SinceUtc);
        }
        catch
        {
            Leave(vEntry);
            throw;
        }
    }

    public IReadOnlyList<HeavyModelQueueEntry> GetEntries(string aUserId)
    {
        lock (objLock)
        {
            return objEntries.Select((aEntry, aIndex) => new HeavyModelQueueEntry(aEntry.Work.WorkId, aEntry.Work.UserId == aUserId ? aEntry.Work.Label : null, aIndex, aEntry.SinceUtc)).ToArray();
        }
    }

    public IDisposable AddHolder(IHeavyModelHolder aHolder)
    {
        lock (objLock)
        {
            objHolders.Add(aHolder);
        }

        return new Taken(() =>
        {
            lock (objLock)
            {
                objHolders.Remove(aHolder);
            }
        });
    }

    private IHeavyModelHolder[] Holders()
    {
        lock (objLock)
        {
            return objHolders.ToArray();
        }
    }

    private void Leave(Entry aEntry)
    {
        lock (objLock)
        {
            if (objEntries.Remove(aEntry))
            {
                Tell();
            }
        }
    }

    private void Tell()
    {
        for (var vIndex = 0; vIndex < objEntries.Count; vIndex++)
        {
            objEntries[vIndex].Place?.Report(vIndex);
        }

        objEntries.FirstOrDefault()?.Turn.TrySetResult();
    }

    private sealed record Entry(HeavyModelWork Work, IProgress<int>? Place, DateTime SinceUtc)
    {
        public TaskCompletionSource Turn { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Turn(StandInHeavyModelQueue aQueue, Entry aEntry, TimeSpan aWaited) : IHeavyModelTurn
    {
        public Guid WorkId => aEntry.Work.WorkId;

        public TimeSpan Waited => aWaited;

        public ValueTask DisposeAsync()
        {
            aQueue.Leave(aEntry);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Taken(Action aBack) : IDisposable
    {
        public void Dispose() => aBack();
    }
}

/// <summary>Jobs that end as the test sets up: with its own result assets, or as failed. <see cref="Hold"/> keeps them running for a cancel.</summary>
internal sealed class StandInGeneration(IStudioModelLibrary aLibrary, IHeavyModelQueue aQueue) : IStudioGenerationService
{
    private readonly object objLock = new();
    private readonly Dictionary<Guid, Made> objJobs = [];

    /// <summary>The assets the next jobs end with; null ends them as failed.</summary>
    public IReadOnlyList<StudioResultAsset>? Results { get; set; }

    /// <summary>Keeps running jobs from ending until it is completed.</summary>
    public TaskCompletionSource? Hold { get; set; }

    public async Task<StudioGenerationCheck> CheckAsync(StudioGenerationRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vVersion = await aLibrary.GetVersionAsync(aRequest.ModelVersionId, aCancellationToken);
        var vProblems = new List<StudioError>();
        var vTask = vVersion.Tasks.FirstOrDefault(aTask => aTask.Task == aRequest.Task);
        if (vTask is null)
        {
            vProblems.Add(new(StudioErrorCode.InputNotSupported, "This version does not do that."));
        }
        else if (aRequest.References.Any(aReference => vTask.Inputs.All(aInput => aInput.Role != aReference.Role))
            || vTask.Inputs.Any(aInput => aRequest.References.Count(aReference => aReference.Role == aInput.Role) is var vCount && (vCount < aInput.Minimum || vCount > aInput.Maximum)))
        {
            vProblems.Add(new(StudioErrorCode.InputNotSupported, "This version takes other pictures."));
        }

        if (vVersion.Readiness != StudioModelReadiness.Verified)
        {
            vProblems.Add(new(StudioErrorCode.ModelNotReady, "Its files are not all here."));
        }

        return new StudioGenerationCheck { CanRun = vProblems.Count == 0, Problems = vProblems, EffectiveSettings = aRequest.Settings };
    }

    public async Task<StudioGenerationJob> StartAsync(StudioGenerationRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vCheck = await CheckAsync(aRequest, aUserId, aCancellationToken);
        if (!vCheck.CanRun)
        {
            throw new StudioContractException(vCheck.Problems[0]);
        }

        Made vMade;
        lock (objLock)
        {
            if (objJobs.Values.FirstOrDefault(aMade => aMade.UserId == aUserId && aMade.Job.RequestId == aRequest.RequestId) is { } vKnown)
            {
                return vKnown.Job;
            }

            vMade = new Made(aUserId);
            Add(vMade, new StudioGenerationJob
            {
                JobId = Guid.NewGuid(), RequestId = aRequest.RequestId, Task = aRequest.Task, ModelVersionId = aRequest.ModelVersionId, Label = aRequest.Label,
                State = JobState.Queued, SeedUsed = aRequest.Seed, EffectiveSettings = aRequest.Settings, CreatedUtc = DateTime.UtcNow,
            });
            objJobs[vMade.Job.JobId] = vMade;
        }

        var vQueued = vMade.Job;
        _ = RunAsync(vMade, aRequest);
        return vQueued;
    }

    public Task<StudioGenerationJob> GetAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default) => Task.FromResult(Find(aJobId, aUserId).Job);

    public async IAsyncEnumerable<StudioGenerationEvent> WatchAsync(Guid aJobId, string aUserId, long aAfter = 0, [EnumeratorCancellation] CancellationToken aCancellationToken = default)
    {
        var vMade = Find(aJobId, aUserId);
        for (var vNext = aAfter; ; vNext++)
        {
            StudioGenerationEvent? vEvent;
            while (true)
            {
                aCancellationToken.ThrowIfCancellationRequested();
                Task vMore;
                lock (objLock)
                {
                    vEvent = vNext < vMade.Events.Count ? vMade.Events[(int)vNext] : null;
                    vMore = vMade.More.Task;
                }

                if (vEvent is not null)
                {
                    break;
                }

                await vMore.WaitAsync(aCancellationToken);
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

    private async Task RunAsync(Made aMade, StudioGenerationRequest aRequest)
    {
        try
        {
            await using var vTurn = await aQueue.EnterAsync(
                new HeavyModelWork { WorkId = aMade.Job.JobId, UserId = aMade.UserId, ModelVersionId = aRequest.ModelVersionId, Label = aRequest.Label }, null, aMade.Stop.Token);
            Add(aMade, aMade.Job with { State = JobState.Running, Measurements = new StudioMeasurements { WaitSeconds = vTurn.Waited.TotalSeconds } });
            if (Hold is { } vHold)
            {
                await vHold.Task.WaitAsync(aMade.Stop.Token);
            }

            Add(aMade, Results is { Count: > 0 } vResults
                ? aMade.Job with { State = JobState.Succeeded, Results = vResults, EndedUtc = DateTime.UtcNow }
                : aMade.Job with { State = JobState.Failed, Error = StandIn.NotSetUp, EndedUtc = DateTime.UtcNow });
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
            return objJobs.TryGetValue(aJobId, out var vMade) && vMade.UserId == aUserId ? vMade : throw StandIn.Fails(StudioErrorCode.NotFound, "No such job.");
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

/// <summary>A voice that hears the words and speaks the sound the test gives it, and stops when it is interrupted.</summary>
internal sealed class StandInVoice : IStudioVoiceService
{
    private readonly List<Run> objRunning = [];
    private StudioVoiceStatus objStatus = new(StudioVoiceState.Stopped, "The voice is off.");

    /// <summary>The sentence that is heard; null fails.</summary>
    public string? Hears { get; set; }

    /// <summary>The pieces of sound that are spoken; null fails.</summary>
    public IReadOnlyList<byte[]>? Speaks { get; set; }

    public Task<StudioVoiceStatus> GetStatusAsync(CancellationToken aCancellationToken = default) => Task.FromResult(objStatus);

    public Task<StudioVoiceStatus> StartAsync(CancellationToken aCancellationToken = default) => Task.FromResult(objStatus = new(StudioVoiceState.Ready, "Test stand-in: ready."));

    public Task<StudioVoiceStatus> StopAsync(CancellationToken aCancellationToken = default) => Task.FromResult(objStatus = new(StudioVoiceState.Stopped, "The voice is off."));

    public async IAsyncEnumerable<StudioListenEvent> ListenAsync(StudioListenRequest aRequest, IAsyncEnumerable<ReadOnlyMemory<byte>> aAudio, string aUserId,
        [EnumeratorCancellation] CancellationToken aCancellationToken = default)
    {
        using var vRun = Begin(aRequest.SessionId, aUserId);
        yield return new StudioListenEvent { Sequence = 1, Kind = StudioListenEventKind.Starting };
        yield return new StudioListenEvent { Sequence = 2, Kind = StudioListenEventKind.Listening };
        await using var vPieces = aAudio.GetAsyncEnumerator(aCancellationToken);
        while (!vRun.IsCancellationRequested && await vPieces.MoveNextAsync())
        {
        }

        aCancellationToken.ThrowIfCancellationRequested();
        if (vRun.IsCancellationRequested)
        {
            yield return new StudioListenEvent { Sequence = 3, Kind = StudioListenEventKind.Interrupted };
        }
        else if (Hears is null)
        {
            yield return new StudioListenEvent { Sequence = 3, Kind = StudioListenEventKind.Failed, Error = StandIn.NotSetUp };
        }
        else
        {
            yield return new StudioListenEvent { Sequence = 3, Kind = StudioListenEventKind.Final, Text = Hears };
            yield return new StudioListenEvent { Sequence = 4, Kind = StudioListenEventKind.Completed, Text = Hears };
        }
    }

    public async IAsyncEnumerable<StudioSpeakEvent> SpeakAsync(StudioSpeakRequest aRequest, string aUserId, [EnumeratorCancellation] CancellationToken aCancellationToken = default)
    {
        using var vRun = Begin(aRequest.SessionId, aUserId);
        var vNumber = 1L;
        yield return new StudioSpeakEvent { Sequence = vNumber, Kind = StudioSpeakEventKind.Starting };
        foreach (var vPiece in Speaks ?? [])
        {
            await Task.Yield();
            aCancellationToken.ThrowIfCancellationRequested();
            if (vRun.IsCancellationRequested)
            {
                break;
            }

            yield return new StudioSpeakEvent { Sequence = ++vNumber, Kind = StudioSpeakEventKind.Audio, Audio = vPiece, SampleRate = 24000 };
        }

        yield return vRun.IsCancellationRequested ? new StudioSpeakEvent { Sequence = ++vNumber, Kind = StudioSpeakEventKind.Interrupted }
            : Speaks is null ? new StudioSpeakEvent { Sequence = ++vNumber, Kind = StudioSpeakEventKind.Failed, Error = StandIn.NotSetUp }
            : new StudioSpeakEvent { Sequence = ++vNumber, Kind = StudioSpeakEventKind.Completed, Seconds = Speaks.Sum(aPiece => aPiece.Length) / 48000d };
    }

    public Task<bool> InterruptAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vHit = objRunning.Where(aRun => aRun.Session == aSessionId && aRun.User == aUserId).ToArray();
        foreach (var vRun in vHit)
        {
            vRun.IsCancellationRequested = true;
        }

        return Task.FromResult(vHit.Length > 0);
    }

    private Run Begin(Guid aSessionId, string aUserId)
    {
        var vRun = new Run(objRunning, aSessionId, aUserId);
        objRunning.Add(vRun);
        return vRun;
    }

    private sealed class Run(List<Run> aRunning, Guid aSessionId, string aUserId) : IDisposable
    {
        public Guid Session => aSessionId;

        public string User => aUserId;

        public bool IsCancellationRequested { get; set; }

        public void Dispose() => aRunning.Remove(this);
    }
}

/// <summary>A chat whose answers are the pieces the test gives it; without them the answer fails and nothing is made up.</summary>
internal sealed class StandInChat : IStudioChatService
{
    private readonly Dictionary<Guid, (string User, StudioChatSession Session)> objSessions = [];
    private readonly Dictionary<Guid, CancellationTokenSource> objAnswers = [];

    /// <summary>The pieces of the next answers; null fails.</summary>
    public IReadOnlyList<string>? Answer { get; set; }

    public Task<IReadOnlyList<StudioChatModel>> GetModelsAsync(string aUserId, CancellationToken aCancellationToken = default) => Task.FromResult<IReadOnlyList<StudioChatModel>>([]);

    public Task<StudioChatSession> CreateSessionAsync(StudioChatSessionRequest aRequest, string aUserId, CancellationToken aCancellationToken = default) => Task.FromResult(Keep(aUserId, new StudioChatSession
    {
        SessionId = Guid.NewGuid(), Title = aRequest.Title, Model = aRequest.Model, ProjectId = aRequest.ProjectId, Instructions = aRequest.Instructions,
    }));

    public Task<IReadOnlyList<StudioChatSession>> GetSessionsAsync(Guid? aProjectId, string aUserId, CancellationToken aCancellationToken = default) => Task.FromResult<IReadOnlyList<StudioChatSession>>(
        objSessions.Values.Where(aKept => aKept.User == aUserId && aKept.Session.ProjectId == aProjectId).Select(aKept => aKept.Session with { Messages = [] }).OrderByDescending(aSession => aSession.UpdatedUtc).ToArray());

    public Task<StudioChatSession> GetSessionAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default) => Task.FromResult(Find(aSessionId, aUserId));

    public Task<StudioChatSession> ChooseModelAsync(Guid aSessionId, StudioChatModelChoice aModel, string aUserId, CancellationToken aCancellationToken = default) =>
        Task.FromResult(Keep(aUserId, Find(aSessionId, aUserId) with { Model = aModel }));

    public Task<StudioChatSession> RenameSessionAsync(Guid aSessionId, PromptChatSessionRenameRequest aRequest, string aUserId, CancellationToken aCancellationToken = default) =>
        Task.FromResult(Keep(aUserId, Find(aSessionId, aUserId) with { Title = aRequest.Title }));

    public Task DeleteSessionAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        Find(aSessionId, aUserId);
        objSessions.Remove(aSessionId);
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<StudioChatEvent> SendAsync(Guid aSessionId, StudioChatSendRequest aRequest, string aUserId, [EnumeratorCancellation] CancellationToken aCancellationToken = default)
    {
        var vSession = Find(aSessionId, aUserId);
        using var vStop = new CancellationTokenSource();
        if (!objAnswers.TryAdd(aSessionId, vStop))
        {
            throw StandIn.Fails(StudioErrorCode.InUse, "An answer is being written.");
        }

        try
        {
            Keep(aUserId, vSession with { Messages = [.. vSession.Messages, Message("user", aRequest.Text, true)] });
            var vNumber = 1L;
            var vText = string.Empty;
            yield return new StudioChatEvent { Sequence = vNumber, Kind = StudioChatEventKind.Starting };
            foreach (var vPiece in Answer ?? [])
            {
                await Task.Yield();
                if (vStop.IsCancellationRequested || aCancellationToken.IsCancellationRequested)
                {
                    break;
                }

                vText += vPiece;
                yield return new StudioChatEvent { Sequence = ++vNumber, Kind = StudioChatEventKind.Text, Text = vPiece };
            }

            var vStopped = vStop.IsCancellationRequested || aCancellationToken.IsCancellationRequested;
            var vMessage = vText.Length == 0 ? null : Message("assistant", vText, !vStopped) with { Model = vSession.Model };
            if (vMessage is not null)
            {
                var vNow = Find(aSessionId, aUserId);
                Keep(aUserId, vNow with { Messages = [.. vNow.Messages, vMessage] });
            }

            aCancellationToken.ThrowIfCancellationRequested();
            yield return vStopped ? new StudioChatEvent { Sequence = ++vNumber, Kind = StudioChatEventKind.Stopped, Message = vMessage }
                : Answer is null ? new StudioChatEvent { Sequence = ++vNumber, Kind = StudioChatEventKind.Failed, Error = StandIn.NotSetUp }
                : new StudioChatEvent { Sequence = ++vNumber, Kind = StudioChatEventKind.Completed, Message = vMessage };
        }
        finally
        {
            objAnswers.Remove(aSessionId);
        }
    }

    public Task<bool> StopAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        Find(aSessionId, aUserId);
        if (!objAnswers.TryGetValue(aSessionId, out var vStop))
        {
            return Task.FromResult(false);
        }

        vStop.Cancel();
        return Task.FromResult(true);
    }

    public Task AnswerToolAsync(Guid aSessionId, Guid aCallId, StudioToolAnswer aAnswer, string aUserId, CancellationToken aCancellationToken = default) =>
        throw StandIn.Fails(StudioErrorCode.NotFound, "No tool waits.");

    private static StudioChatMessage Message(string aRole, string aText, bool aWhole) =>
        new() { MessageId = Guid.NewGuid(), Role = aRole, Text = aText, IsWhole = aWhole, CreatedUtc = DateTime.UtcNow };

    private StudioChatSession Find(Guid aSessionId, string aUserId) =>
        objSessions.TryGetValue(aSessionId, out var vKept) && vKept.User == aUserId ? vKept.Session : throw StandIn.Fails(StudioErrorCode.NotFound, "No such chat.");

    private StudioChatSession Keep(string aUserId, StudioChatSession aSession)
    {
        var vSession = aSession with { UpdatedUtc = DateTime.UtcNow };
        objSessions[vSession.SessionId] = (aUserId, vSession);
        return vSession;
    }
}
