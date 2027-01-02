using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>Versions a store of its own keeps, as TechieRag's (REQ-UI-215, REQ-FN-196): shown beside all others, fetched and removed only by the store.</summary>
public sealed class LocalModelStoreTests : IDisposable
{
    private readonly string strRoot = Path.Combine(TestTemp.Root, "store-" + Guid.NewGuid().ToString("N"));
    private readonly TinyStore objStore;
    private readonly LocalModelLibrary objLibrary;
    private bool boolInUse;

    public LocalModelStoreTests()
    {
        objStore = new TinyStore(Path.Combine(strRoot, "root"));
        objLibrary = Library();
    }

    private LocalModelLibrary Library() => new(new LocalModelOptions { ModelRoot = Path.Combine(strRoot, "root"), StateFolder = Path.Combine(strRoot, "state") },
            () => throw new InvalidOperationException("The network was used."), [new Claim()], aUse: new Use(() => boolInUse), aStores: [objStore]);

    public void Dispose() => Directory.Delete(strRoot, true);

    [Fact(DisplayName = "REQ-FN-196 AStoresVersionTakesThePlaceOfTheListsOwnAndIsFetchedStoppedAndResumedByTheStoreOnly")]
    public async Task FetchedByTheStore()
    {
        var vOne = Assert.Single((await objLibrary.GetCatalogueAsync()).Versions, aVersion => aVersion.ModelId == "sd-turbo");
        Assert.Equal((StudioModelReadiness.Available, 400L, StudioModelKeeper.None), (vOne.Readiness, vOne.BytesLeft, vOne.Keeper));
        Assert.NotNull(vOne.Parts[0].Sha256);

        objStore.StopAt = 150;
        var vStopped = await EndAsync(await objLibrary.StartGetAsync(vOne.VersionId, "u"), true);
        Assert.Equal((StudioTransferState.Cancelled, 150L, 250L), (vStopped.State, vStopped.BytesHere, vStopped.BytesLeft));
        vOne = await objLibrary.GetVersionAsync(vOne.VersionId);
        Assert.Equal((StudioModelReadiness.Incomplete, 250L), (vOne.Readiness, vOne.BytesLeft));

        objStore.StopAt = null;
        var vDone = await EndAsync(await objLibrary.ResumeGetAsync(vStopped.TransferId, "u"));
        Assert.Equal((StudioTransferState.Completed, 250L, vStopped.TransferId), (vDone.State, vDone.BytesFetched, vDone.TransferId));
        vOne = await objLibrary.GetVersionAsync(vOne.VersionId);
        Assert.Equal((StudioModelReadiness.Verified, StudioModelKeeper.TrStudio, 0L), (vOne.Readiness, vOne.Keeper, vOne.BytesLeft));
        Assert.Equal(400, (await objLibrary.GetCatalogueAsync()).DiskBytes);

        // A file that is not what its list names is said so, and a store's failure keeps its code.
        objStore.IsWrong = true;
        Assert.Equal(StudioModelReadiness.Incomplete, (await objLibrary.GetVersionAsync(vOne.VersionId)).Readiness);
        objStore.Fails = new StudioError(StudioErrorCode.BytesChanged, "Not the file its list names.");
        var vFailed = await EndAsync(await objLibrary.StartGetAsync(vOne.VersionId, "u"));
        Assert.Equal((StudioTransferState.Failed, StudioErrorCode.BytesChanged), (vFailed.State, vFailed.Error!.Code));
    }

    [Fact(DisplayName = "REQ-FN-196 AStoresVersionIsRemovedAndBroughtBackByTheStoreAfterTheSameChecks")]
    public async Task RemovedByTheStore()
    {
        var vId = (await objLibrary.GetCatalogueAsync()).Versions.Single(aVersion => aVersion.ModelId == "sd-turbo").VersionId;
        await EndAsync(await objLibrary.StartGetAsync(vId, "u"));
        boolInUse = true;
        Assert.Equal(StudioErrorCode.InUse, (await objLibrary.PreviewRemovalAsync(vId, "u")).Refusal!.Code);
        boolInUse = false;
        var vPreview = await objLibrary.PreviewRemovalAsync(vId, "u");
        Assert.Equal((400L, 1), (vPreview.BytesFreed, vPreview.Removes.Count));
        // A file that the store did not put there stays, and is named with its place.
        Assert.Equal(("tiny.gguf.kept-1", 77L), (Assert.Single(vPreview.Keeps).FileName, vPreview.Keeps[0].BytesHere));
        Assert.EndsWith("/media/sd-turbo/tiny.gguf.kept-1", vPreview.Keeps[0].LocalPath, StringComparison.Ordinal);
        Assert.Equal(StudioErrorCode.NotFound, (await Assert.ThrowsAsync<StudioContractException>(() => objLibrary.ConfirmRemovalAsync(vPreview.PreviewId, "other"))).Error.Code);
        boolInUse = true;
        Assert.Equal(StudioErrorCode.InUse, (await Assert.ThrowsAsync<StudioContractException>(() => objLibrary.ConfirmRemovalAsync(vPreview.PreviewId, "u"))).Error.Code);
        Assert.Equal(0, objStore.Removals);
        boolInUse = false;
        var vRemoval = await objLibrary.ConfirmRemovalAsync(vPreview.PreviewId, "u");
        Assert.Equal((1, StudioModelReadiness.Available), (objStore.Removals, (await objLibrary.GetVersionAsync(vId)).Readiness));
        Assert.Equal(StudioErrorCode.NotFound, (await Assert.ThrowsAsync<StudioContractException>(() => objLibrary.UndoRemovalAsync(vRemoval.RemovalId, "other"))).Error.Code);
        Assert.Equal(StudioModelReadiness.Verified, (await objLibrary.UndoRemovalAsync(vRemoval.RemovalId, "u")).Readiness);
        Assert.Equal(StudioErrorCode.NotFound, (await Assert.ThrowsAsync<StudioContractException>(() => objLibrary.UndoRemovalAsync(vRemoval.RemovalId, "u"))).Error.Code);

        // A file of an earlier route is used and never removed.
        objStore.IsForeign = true;
        Assert.Equal((StudioModelKeeper.Linked, StudioErrorCode.PermissionDenied), ((await objLibrary.GetVersionAsync(vId)).Keeper, (await objLibrary.PreviewRemovalAsync(vId, "u")).Refusal!.Code));
    }

    [Fact(DisplayName = "REQ-FN-196 AStoresRemovalIsNotedFirstSoAFailedNoteOrACrashNeverLosesItsUndo")]
    public async Task TheNoteComesFirst()
    {
        var vId = (await objLibrary.GetCatalogueAsync()).Versions.Single(aVersion => aVersion.ModelId == "sd-turbo").VersionId;
        await EndAsync(await objLibrary.StartGetAsync(vId, "u"));
        var vBlock = Path.Combine(strRoot, "state", "state.json.new");

        // The notes cannot be written at all: nothing is removed.
        Directory.CreateDirectory(vBlock);
        var vPreview = await objLibrary.PreviewRemovalAsync(vId, "u");
        await Assert.ThrowsAsync<StudioContractException>(() => objLibrary.ConfirmRemovalAsync(vPreview.PreviewId, "u"));
        Assert.Equal((0, StudioModelReadiness.Verified), (objStore.Removals, (await objLibrary.GetVersionAsync(vId)).Readiness));
        Directory.Delete(vBlock);

        // They cannot be written any more once the store has moved the files: the user still sees the removal and can undo it.
        objStore.Moved = () => Directory.CreateDirectory(vBlock);
        var vRemoval = await objLibrary.ConfirmRemovalAsync((await objLibrary.PreviewRemovalAsync(vId, "u")).PreviewId, "u");
        Directory.Delete(vBlock);
        var vAfter = Library();
        Assert.Equal(vRemoval.RemovalId, Assert.Single(await vAfter.GetRemovalsAsync("u")).RemovalId);
        Assert.Equal(StudioModelReadiness.Verified, (await vAfter.UndoRemovalAsync(vRemoval.RemovalId, "u")).Readiness);
        Assert.Empty(await vAfter.GetRemovalsAsync("u"));

        // The app ended in the middle: the files are away and no answer came.
        objStore.Moved = () => throw new OperationCanceledException("The app was closed.");
        await Assert.ThrowsAsync<OperationCanceledException>(() => RemoveAsync(vAfter, vId));
        vAfter = Library();
        var vLeft = Assert.Single(await vAfter.GetRemovalsAsync("u"));
        Assert.Equal(vId, vLeft.VersionId);
        Assert.Equal(StudioModelReadiness.Verified, (await vAfter.UndoRemovalAsync(vLeft.RemovalId, "u")).Readiness);
    }

    [Fact(DisplayName = "REQ-FN-196 CheckFilesAsksTheStoreToReadItsFilesAndNeverToFetch")]
    public async Task CheckedByTheStore()
    {
        var vId = (await objLibrary.GetCatalogueAsync()).Versions.Single(aVersion => aVersion.ModelId == "sd-turbo").VersionId;
        Assert.Equal(StudioErrorCode.ModelNotReady, (await Assert.ThrowsAsync<StudioContractException>(() => objLibrary.StartCheckAsync(vId, "u"))).Error.Code);
        Assert.Equal((0, 0), (objStore.Fetches, objStore.Checks));
        await EndAsync(await objLibrary.StartGetAsync(vId, "u"));
        Assert.Equal(StudioTransferState.Completed, (await EndAsync(await objLibrary.StartCheckAsync(vId, "u"))).State);
        Assert.Equal((1, 1), (objStore.Fetches, objStore.Checks));
        objStore.IsWrong = true;
        Assert.Equal((StudioTransferState.Failed, StudioErrorCode.BytesChanged), (await EndAsync(await objLibrary.StartCheckAsync(vId, "u"))) is var vEnd ? (vEnd.State, vEnd.Error!.Code) : default);
        Assert.Equal(1, objStore.Fetches);
    }

    private static async Task<StudioModelRemoval> RemoveAsync(LocalModelLibrary aLibrary, string aId) => await aLibrary.ConfirmRemovalAsync((await aLibrary.PreviewRemovalAsync(aId, "u")).PreviewId, "u");

    private async Task<StudioModelTransfer> EndAsync(StudioModelTransfer aStarted, bool aStop = false)
    {
        var vEnd = DateTime.UtcNow.AddSeconds(15);
        while (true)
        {
            var vNow = (await objLibrary.GetTransfersAsync()).Single(aTransfer => aTransfer.TransferId == aStarted.TransferId);
            if (aStop && vNow.BytesFetched >= 150)
            {
                return await objLibrary.CancelGetAsync(aStarted.TransferId, "u");
            }

            if (vNow.State is StudioTransferState.Completed or StudioTransferState.Cancelled or StudioTransferState.Failed)
            {
                return vNow;
            }

            Assert.True(DateTime.UtcNow < vEnd, "It did not end in time.");
            await Task.Delay(10);
        }
    }

    private sealed class Claim : ILocalModelClaim
    {
        public string Engine => "tiny";

        public IReadOnlyList<StudioModelTask> TasksFor(StudioModelVersion aVersion, string? aLinkSource) => [new StudioModelTask { Task = GenerationTaskType.TextToImage }];
    }

    private sealed class Use(Func<bool> aAnswer) : Engine.Domain.Media.TechieRag.IHeavyModelUse
    {
        public bool IsInUse(string aVersionId) => aAnswer();

        IDisposable Engine.Domain.Media.TechieRag.IHeavyModelUse.Use(IReadOnlyList<string> aVersionIds) => throw new NotSupportedException();
    }

    /// <summary>TEST ONLY: a store with one version of one file of 400 bytes.</summary>
    private sealed class TinyStore(string aRoot) : ILocalModelStore
    {
        private readonly string strFile = Path.Combine(aRoot, "media", "sd-turbo", "tiny.gguf");

        public long? StopAt { get; set; }

        public bool IsWrong { get; set; }

        public bool IsForeign { get; set; }

        public StudioError? Fails { get; set; }

        public int Removals { get; private set; }

        public int Checks { get; private set; }

        public int Fetches { get; private set; }

        /// <summary>Runs when the store has moved the files and has not answered yet.</summary>
        public Action? Moved { get; set; }

        public IReadOnlyList<LocalModelDefinition> GetDefinitions() =>
        [
            new LocalModelDefinition
            {
                ModelId = "sd-turbo", ModelName = "SD-Turbo", VersionName = "Whole", Kind = StudioModelKind.Picture, Engine = "tiny", Format = "gguf", Folder = "media/sd-turbo", StoreId = "sd-turbo",
                Completes = LocalModelCatalogue.GetDefinitions("https://huggingface.co").Single(aVersion => aVersion.ModelId == "sd-turbo").VersionId,
                Files = [new LocalModelFile { FileName = "tiny.gguf", SizeBytes = 400, Sha256 = new string('a', 64) }],
            },
        ];

        public Task<IReadOnlyDictionary<string, IReadOnlyList<LocalStoreFile>>> ReadAsync(CancellationToken aCancellationToken)
        {
            var vHere = File.Exists(strFile) ? new FileInfo(strFile).Length : 0;
            return Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<LocalStoreFile>>>(new Dictionary<string, IReadOnlyList<LocalStoreFile>>
            {
                ["sd-turbo"] = [new LocalStoreFile("tiny.gguf", vHere > 0 ? strFile : null, vHere, vHere == 400, vHere == 400 && !IsWrong, IsWrong, vHere > 0 && !IsForeign)],
            });
        }

        public async Task FetchAsync(string aStoreId, IProgress<StudioModelTransfer> aProgress, CancellationToken aCancellationToken)
        {
            Fetches++;
            if (Fails is { } vWhy)
            {
                throw new StudioContractException(vWhy);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(strFile)!);
            var vHere = File.Exists(strFile) ? new FileInfo(strFile).Length : 0;
            for (var vFetched = 0L; vHere < 400;)
            {
                vHere += 50;
                vFetched += 50;
                await File.WriteAllBytesAsync(strFile, new byte[vHere], CancellationToken.None);
                aProgress.Report(new StudioModelTransfer { State = StudioTransferState.Downloading, BytesHere = vHere, BytesLeft = 400 - vHere, BytesFetched = vFetched, Line = "Downloading." });
                if (vHere == StopAt)
                {
                    await Task.Delay(Timeout.Infinite, aCancellationToken);
                }
            }
        }

        public Task<LocalStorePreview> PreviewAsync(string aStoreId, CancellationToken aCancellationToken) => Task.FromResult(IsForeign
            ? new LocalStorePreview("p", [], 0, new StudioError(StudioErrorCode.PermissionDenied, "Not fetched by the store.")) : new LocalStorePreview("p", ["tiny.gguf"], 400, null, [(strFile + ".kept-1", 77)]));

        public Task<LocalStoreRemoved> RemoveAsync(string aPreviewId, CancellationToken aCancellationToken)
        {
            Removals++;
            File.Move(strFile, strFile + ".away");
            Moved?.Invoke();
            return Task.FromResult(new LocalStoreRemoved("r", DateTime.UtcNow.AddHours(24)));
        }

        public Task UndoAsync(string aRemovalId, CancellationToken aCancellationToken)
        {
            File.Move(strFile + ".away", strFile);
            return Task.CompletedTask;
        }

        public Task PurgeAsync(CancellationToken aCancellationToken) => Task.CompletedTask;

        public Task CheckAsync(string aStoreId, CancellationToken aCancellationToken)
        {
            Checks++;
            return IsWrong ? throw new StudioContractException(new StudioError(StudioErrorCode.BytesChanged, "Not the file its list names.")) : Task.CompletedTask;
        }

        public Task<IReadOnlyList<LocalStoreRemoved>> RemovalsAsync(CancellationToken aCancellationToken) => Task.FromResult<IReadOnlyList<LocalStoreRemoved>>(
            File.Exists(strFile + ".away") ? [new LocalStoreRemoved("r", DateTime.UtcNow.AddHours(24), "sd-turbo", DateTime.UtcNow)] : []);
    }
}
