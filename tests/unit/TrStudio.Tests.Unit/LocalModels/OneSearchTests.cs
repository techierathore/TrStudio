using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>
/// REQ-UI-215: TechieRag's own store and the app's voice models lie at fixed places of the shared folder. A fresh library and an upgraded one find them there
/// without a choice, a download or the network, and an engine is given exactly these paths. The files are only as long as the real ones, on paper.
/// </summary>
public sealed class OneSearchTests : IDisposable
{
    private readonly string strRoot = Path.Combine(TestTemp.Root, "search-" + Guid.NewGuid().ToString("N"));
    private readonly string strModels;

    public OneSearchTests() => strModels = Directory.CreateDirectory(Path.Combine(strRoot, "models")).FullName;

    public void Dispose() => Directory.Delete(strRoot, true);

    [Fact(DisplayName = "REQ-UI-215 EveryVersionOfTechieRagsStoreAndEveryVoiceIsFoundAtItsPlaceInTheSharedFolder")]
    public async Task EveryVersionAtItsPlace()
    {
        if (MediaStoreBuild.Create(strModels) is not { } vStore)
        {
            // The published packages have no store of their own; the app's own list is all there is.
            return;
        }

        var vVoices = LocalVoiceModels.GetDefinitions("https://huggingface.co");
        LocalModelDefinition[] vAll = [.. vStore.GetDefinitions(), .. vVoices];
        foreach (var vVersion in vAll)
        {
            foreach (var vFile in vVersion.Files)
            {
                Put(Path.Combine(strModels, vVersion.Folder), vFile.FileName, vFile.SizeBytes!.Value);
            }
        }

        var vLibrary = new LocalModelLibrary(new LocalModelOptions { ModelRoot = strModels, StateFolder = Path.Combine(strRoot, "state") },
            () => throw new InvalidOperationException("The network was used."), LocalVoiceModels.Claims, aStores: [vStore]);
        var vHere = (await vLibrary.GetCatalogueAsync()).Versions.Where(aVersion => aVersion.Parts.Any(aPart => aPart.BytesHere > 0)).ToDictionary(aVersion => aVersion.VersionId);
        var vMissing = new List<string>();
        foreach (var vVersion in vAll)
        {
            if (!vHere.TryGetValue(vVersion.VersionId, out var vOne) || vOne.BytesLeft != 0
                || !vOne.Parts.All(aPart => aPart.LocalPath == Path.Combine(strModels, vVersion.Folder, aPart.FileName)))
            {
                vMissing.Add($"{vVersion.ModelName} {vVersion.VersionName}: {vOne?.ReadinessLine}");
            }
        }

        Assert.Equal(3, vVoices.Count);
        Assert.NotEmpty(vStore.GetDefinitions());
        Assert.Empty(vMissing);

        // Nothing is listed twice, and a name and a size alone make no model ready.
        Assert.Equal(vHere.Count, vAll.Select(aVersion => aVersion.VersionId).Distinct().Count());
        Assert.DoesNotContain(vHere.Values, aVersion => aVersion.Readiness == StudioModelReadiness.Verified);
    }

    [Fact(DisplayName = "REQ-UI-215 MiniMaxH3sReferenceVersionIsWholeBesideAnUnfinishedFirstAndLastFrameVersion")]
    public async Task ReferencesBesideFirstAndLastFrame()
    {
        if (MediaStoreBuild.Create(strModels) is not { } vStore)
        {
            return;
        }

        var vReferences = vStore.GetDefinitions().Single(aVersion => aVersion.StoreId == "minimax-h3-ref2va-bf16");
        var vFrames = vStore.GetDefinitions().Single(aVersion => aVersion.StoreId == "minimax-h3-fl2va-bf16");
        foreach (var vFile in vReferences.Files)
        {
            Put(Path.Combine(strModels, vReferences.Folder), vFile.FileName, vFile.SizeBytes!.Value);
        }

        var vLibrary = new LocalModelLibrary(new LocalModelOptions { ModelRoot = strModels, StateFolder = Path.Combine(strRoot, "state") }, () => throw new InvalidOperationException("The network was used."), [], aStores: [vStore]);
        Assert.Equal((147, 0L), await vLibrary.GetVersionAsync(vReferences.VersionId) is var vWhole ? (vWhole.Parts.Count, vWhole.BytesLeft) : default);
        var vPartly = await vLibrary.GetVersionAsync(vFrames.VersionId);
        Assert.Equal(StudioModelReadiness.Incomplete, vPartly.Readiness);
        Assert.InRange(vPartly.BytesLeft!.Value, 1, vPartly.SizeBytes!.Value - 1);
    }

    [Fact(DisplayName = "REQ-UI-215 AStoreIsReadAndCheckedWithoutAnyOtherFolder")]
    public async Task NoOtherFolder()
    {
        Put(Path.Combine(strRoot, "elsewhere"), "parts/weights.gguf", 400);
        new LocalModelState(Path.Combine(strRoot, "state")).Change(aNotes => aNotes.Links.Add(new LocalLinkNote(Guid.NewGuid(), "folder", Path.Combine(strRoot, "elsewhere"))));
        var vStore = new LookingStore(strModels);
        var vLibrary = Library(vStore);
        Assert.Equal(StudioModelReadiness.Available, (await vLibrary.GetCatalogueAsync()).Versions.Single(aVersion => aVersion.ModelId == "store-model").Readiness);

        var vPlace = Put(Path.Combine(strModels, "media", "store-1"), "parts/weights.gguf", 400);
        var vAll = (await vLibrary.GetCatalogueAsync()).Versions;
        var vOne = Assert.Single(vAll, aVersion => aVersion.Parts.Any(aPart => aPart.LocalPath is not null));
        Assert.Equal(("store-model", StudioModelReadiness.Unknown, vPlace), (vOne.ModelId, vOne.Readiness, vOne.Parts[0].LocalPath));
        var vGoing = await vLibrary.StartCheckAsync(vOne.VersionId, "u");
        for (var vTry = 0; vTry < 400 && (await vLibrary.GetTransfersAsync()).Single(aOne => aOne.TransferId == vGoing.TransferId).State is not (StudioTransferState.Completed or StudioTransferState.Failed); vTry++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(StudioModelReadiness.Verified, (await vLibrary.GetVersionAsync(vOne.VersionId)).Readiness);
    }

    private LocalModelLibrary Library(ILocalModelStore aStore) => new(new LocalModelOptions { ModelRoot = strModels, StateFolder = Path.Combine(strRoot, "state") },
        () => throw new InvalidOperationException("The network was used."), [new Claim()], aStores: [aStore]);

    private static string Put(string aFolder, string aName, long aSize)
    {
        var vPath = Path.Combine(aFolder, aName);
        Directory.CreateDirectory(Path.GetDirectoryName(vPath)!);
        using var vFile = File.Create(vPath);
        vFile.SetLength(aSize);
        return vPath;
    }

    private sealed class Claim : ILocalModelClaim
    {
        public string Engine => "store-engine";

        public IReadOnlyList<StudioModelTask> TasksFor(StudioModelVersion aVersion, string? aLinkSource) => aVersion.Engine == Engine ? [new StudioModelTask { Task = TrStudio.Models.Enums.GenerationTaskType.TextToImage }] : [];
    }

    /// <summary>TEST ONLY: looks as the package does, at the version's own path below the model folder and nowhere else.</summary>
    private sealed class LookingStore(string aModels) : ILocalModelStore
    {
        private bool boolChecked;

        public IReadOnlyList<LocalModelDefinition> GetDefinitions() =>
        [
            new LocalModelDefinition
            {
                StoreId = "store-1", ModelId = "store-model", ModelName = "Store model", VersionName = "One", Kind = StudioModelKind.Picture, Engine = "store-engine", Format = "gguf", Folder = "media/store-1",
                Files = [new LocalModelFile { Role = "weights", FileName = "parts/weights.gguf", SizeBytes = 400, Sha256 = new string('a', 64), SourceAddress = "https://huggingface.co/x/y/resolve/r/parts/weights.gguf", SourceRevision = "r" }],
            },
        ];

        public Task<IReadOnlyDictionary<string, IReadOnlyList<LocalStoreFile>>> ReadAsync(CancellationToken aCancellationToken)
        {
            var vPath = new[] { Path.Combine(aModels, "media", "store-1", "parts", "weights.gguf") }.FirstOrDefault(aPath => new FileInfo(aPath) is { Exists: true, Length: 400 });
            return Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<LocalStoreFile>>>(new Dictionary<string, IReadOnlyList<LocalStoreFile>>
            {
                ["store-1"] = [new LocalStoreFile("parts/weights.gguf", vPath, vPath is null ? 0 : 400, vPath is not null, boolChecked, false, false)],
            });
        }

        public Task CheckAsync(string aStoreId, CancellationToken aCancellationToken)
        {
            boolChecked = true;
            return Task.CompletedTask;
        }

        public Task FetchAsync(string aStoreId, IProgress<StudioModelTransfer> aProgress, CancellationToken aCancellationToken) => throw new InvalidOperationException("A fetch was asked.");

        public Task<IReadOnlyList<LocalStoreRemoved>> RemovalsAsync(CancellationToken aCancellationToken) => Task.FromResult<IReadOnlyList<LocalStoreRemoved>>([]);

        public Task<LocalStorePreview> PreviewAsync(string aStoreId, CancellationToken aCancellationToken) => throw new NotSupportedException();

        public Task<LocalStoreRemoved> RemoveAsync(string aPreviewId, CancellationToken aCancellationToken) => throw new NotSupportedException();

        public Task UndoAsync(string aRemovalId, CancellationToken aCancellationToken) => throw new NotSupportedException();

        public Task PurgeAsync(CancellationToken aCancellationToken) => Task.CompletedTask;
    }
}
