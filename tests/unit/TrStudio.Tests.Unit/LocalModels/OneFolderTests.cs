using System.Text;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Chat;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>
/// REQ-UI-215: every app of a Mac user keeps its models in one folder. TrStudio reads, checks, fetches and resumes there and nowhere else. What an earlier
/// version noted about other folders stays in its notes and counts for nothing. Tiny made-up files and a made folder only.
/// </summary>
public sealed class OneFolderTests : IDisposable
{
    private const string User = "one-folder";
    private readonly string strRoot = Path.Combine(TestTemp.Root, "onefolder-" + Guid.NewGuid().ToString("N"));
    private readonly string strModels;
    private readonly string strState;
    private readonly TinyHub objHub = new();
    private readonly FakeLocalEngine objEngine = new();
    private readonly byte[] objWeights = TinyHub.Bytes(1, 60_000);
    private readonly byte[] objWords = TinyHub.Bytes(2, 9_000);

    public OneFolderTests()
    {
        (strModels, strState) = (Path.Combine(strRoot, "root"), Path.Combine(strRoot, "state"));
        Directory.CreateDirectory(strModels);
        objHub.Add("tiny/kite", "transformer/model.safetensors", objWeights);
        objHub.Add("tiny/kite", "text_encoder/model.safetensors", objWords);
        objHub.Add("tiny/kite", "model_index.json", Encoding.UTF8.GetBytes("{\"kite\":1}"));
    }

    public void Dispose()
    {
        objHub.Dispose();
        Directory.Delete(strRoot, true);
    }

    [Fact(DisplayName = "REQ-UI-215 AFolderAnEarlierVersionLinkedIsNotReadAgainAndItsNotesAndFilesStay")]
    public async Task OldLinksStayClosed()
    {
        var vFile = Path.Combine(strRoot, "elsewhere", "maker", "Small-Words-Q4_K_M.gguf");
        Write(vFile, ChatKit.Gguf());
        var vLink = Guid.NewGuid();
        var vDigest = TinyHub.Sha(ChatKit.Gguf());
        new LocalModelState(strState).Change(aNotes =>
        {
            aNotes.Links.Add(new LocalLinkNote(vLink, "folder", Path.Combine(strRoot, "elsewhere"), "an old right"));
            aNotes.Files[vFile] = new LocalFileNote(new FileInfo(vFile).Length, new FileInfo(vFile).LastWriteTimeUtc.Ticks, vDigest, false);
            aNotes.Own.Add(new LocalOwnNote("small-words--old", vLink, [vDigest]));
        });

        var vLibrary = Library();
        Assert.DoesNotContain((await vLibrary.GetCatalogueAsync()).Versions, aVersion => aVersion.Parts.Any(aPart => aPart.LocalPath == vFile));

        // The chat that used it opens and says what happened; no other model answers in its place.
        var vAnswerer = new LocalModelAnswerer(vLibrary, new HeavyModelQueue(new ComfyRunGate()), objEngine);
        var vGone = await Assert.ThrowsAsync<StudioContractException>(() => vAnswerer.FindAsync(new StudioChatModelChoice { Provider = StudioChatProvider.ThisApp, ModelId = "small-words--old" }, User, default));
        Assert.Contains("not available any more", vGone.Error.Message, StringComparison.Ordinal);
        Assert.Contains("Choose", vGone.Error.Message, StringComparison.Ordinal);
        Assert.Empty(objEngine.Loads);

        // Another change writes the notes again, and the old ones are still in them.
        await vLibrary.MarkProvenAsync("any", GenerationTaskType.TextChat);
        Assert.Equal((1, 1, true), new LocalModelState(strState).Read(aNotes => (aNotes.Links.Count, aNotes.Own.Count, aNotes.Files.ContainsKey(vFile))));
        Assert.Equal(vDigest, TinyHub.Sha(File.ReadAllBytes(vFile)));
        Assert.Empty(objHub.Requests);
    }

    [Fact(DisplayName = "REQ-UI-215 AVersionAnotherAppPutInTheSharedFolderIsFoundCheckedThereAndNeverFetchedOrRemoved")]
    public async Task FoundInTheSharedFolder()
    {
        var vPlace = Path.Combine(strModels, "other-app", "bird");
        Write(Path.Combine(vPlace, "transformer", "a.safetensors"), objWeights);
        Write(Path.Combine(vPlace, "text_encoder", "b.safetensors"), objWords);
        Write(Path.Combine(strModels, ".techierag", "staging", "f00d", "half.safetensors"), objWeights);
        var vBefore = Snapshot();
        var vLibrary = Library(Bird());
        var vCatalogue = await vLibrary.GetCatalogueAsync();
        var vBird = Assert.Single(vCatalogue.Versions, aVersion => aVersion.Parts.Any(aPart => aPart.LocalPath is not null));
        Assert.Equal(("bird", StudioModelReadiness.Unknown, StudioModelKeeper.Linked, 0L), (vBird.ModelId, vBird.Readiness, vBird.Keeper, vBird.BytesLeft));
        Assert.Equal(69_000, vCatalogue.DiskBytes);

        var vEnd = await EndAsync(vLibrary, await vLibrary.StartCheckAsync(vBird.VersionId, User));
        Assert.Equal(StudioTransferState.Completed, vEnd.State);

        // After a restart it is still checked, and an engine is given exactly these files.
        vBird = await Library(Bird()).GetVersionAsync(vBird.VersionId);
        Assert.Equal(StudioModelReadiness.Verified, vBird.Readiness);
        Assert.Equal([Path.Combine(vPlace, "transformer", "a.safetensors"), Path.Combine(vPlace, "text_encoder", "b.safetensors")], vBird.Parts.Select(aPart => aPart.LocalPath));
        var vNo = (await vLibrary.PreviewRemovalAsync(vBird.VersionId, User)).Refusal;
        Assert.Equal(StudioErrorCode.PermissionDenied, vNo!.Code);
        Assert.DoesNotContain("link", vNo.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(vBefore, Snapshot());
        Assert.Empty(objHub.Requests);
    }

    [Fact(DisplayName = "REQ-UI-215 AModelAnotherAppBroughtIsCheckedByItselfOnceAndIsReadyAfterwards")]
    public async Task CheckedByItself()
    {
        Write(Path.Combine(strModels, "trstudio", "bird", "transformer", "a.safetensors"), objWeights);
        Write(Path.Combine(strModels, "trstudio", "bird", "text_encoder", "b.safetensors"), objWords);
        Write(Path.Combine(strModels, "mine", "Small-Words-Q4_K_M.gguf"), ChatKit.Gguf());
        var vLibrary = Library(Bird());
        await vLibrary.CheckFoundAsync(User);

        // Only the version whose list gives the digests is checked; the user's own file still waits for its yes.
        var vGoing = Assert.Single(await vLibrary.GetTransfersAsync());
        Assert.Equal(Bird().VersionId, vGoing.VersionId);
        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLibrary, vGoing)).State);
        Assert.Equal(StudioModelReadiness.Verified, (await vLibrary.GetVersionAsync(Bird().VersionId)).Readiness);

        // At the next start nothing is read again.
        var vLater = Library(Bird());
        await vLater.CheckFoundAsync(User);
        Assert.Single(await vLater.GetTransfersAsync());
        Assert.Equal(StudioModelReadiness.Verified, (await vLater.GetVersionAsync(Bird().VersionId)).Readiness);
        Assert.Empty(objHub.Requests);
    }

    [Theory(DisplayName = "REQ-UI-215 ACheckTheUserStoppedOrThatFoundAWrongFileIsNotStartedAgainAndOneTheAppWasClosedInIs")]
    [InlineData("stopped", 1)]
    [InlineData("wrong file", 1)]
    [InlineData("closed", 2)]
    public async Task NotAgainAndAgain(string aCase, int aChecks)
    {
        Write(Path.Combine(strModels, "trstudio", "bird", "transformer", "a.safetensors"), aCase == "wrong file" ? TinyHub.Bytes(9, 60_000) : objWeights);
        Write(Path.Combine(strModels, "trstudio", "bird", "text_encoder", "b.safetensors"), objWords);
        var (vOld, vId) = (Guid.NewGuid(), Bird().VersionId);
        if (aCase == "wrong file")
        {
            var vFirst = Library(Bird());
            await vFirst.CheckFoundAsync(User);
            Assert.Equal(StudioTransferState.Failed, (await EndAsync(vFirst, Assert.Single(await vFirst.GetTransfersAsync()))).State);
        }
        else
        {
            new LocalModelState(strState).Change(aNotes => aNotes.Transfers.Add(new LocalTransferNote(
                new StudioModelTransfer { TransferId = vOld, VersionId = vId, State = aCase == "stopped" ? StudioTransferState.Cancelled : StudioTransferState.Checking }, vId, true)));
        }

        var vLibrary = Library(Bird());
        await vLibrary.CheckFoundAsync(User);
        var vAll = await vLibrary.GetTransfersAsync();
        Assert.Equal(aChecks, vAll.Count);
        await Task.WhenAll(vAll.Select(aOne => EndAsync(vLibrary, aOne)));
    }

    [Fact(DisplayName = "REQ-UI-215 AnAddressWithTheSameFilesAsAnInstalledVersionIsThatVersionAndGetsNoFolderOfItsOwn")]
    public async Task TheSameFilesAreTheSameVersion()
    {
        Write(Path.Combine(strModels, "trstudio", "bird", "transformer", "a.safetensors"), objWeights);
        Write(Path.Combine(strModels, "trstudio", "bird", "text_encoder", "b.safetensors"), objWords);
        var vLibrary = Library(Bird());
        var vFound = Assert.Single((await vLibrary.InspectAsync(new() { Address = $"{objHub.Address}/tiny/kite" }, User)).Versions);
        Assert.Equal((Bird().VersionId, 0L), (vFound.VersionId, vFound.BytesLeft));
        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLibrary, await vLibrary.StartCheckAsync(vFound.VersionId, User))).State);
        Assert.Equal(["bird"], Directory.GetDirectories(Path.Combine(strModels, "trstudio")).Select(Path.GetFileName));

        // One other byte makes it another version, with a folder of its own.
        objHub.Add("tiny/kite", "transformer/model.safetensors", [.. objWeights[..^1], (byte)(objWeights[^1] ^ 1)]);
        Assert.NotEqual(Bird().VersionId, Assert.Single((await Library(Bird()).InspectAsync(new() { Address = $"{objHub.Address}/tiny/kite" }, User)).Versions).VersionId);
    }

    [Fact(DisplayName = "REQ-UI-215 AVersionWithFilesOfTheSameNamesAndSizesIsNotTakenForTheOneThatIsHere")]
    public async Task SameNamesAndSizes()
    {
        Write(Path.Combine(strModels, "trstudio", "bird", "transformer", "a.safetensors"), objWeights);
        Write(Path.Combine(strModels, "trstudio", "bird", "text_encoder", "b.safetensors"), objWords);
        var vOther = Bird() with { ModelId = "other-bird", Folder = "trstudio/other-bird", Files = [Bird().Files[0] with { Sha256 = TinyHub.Sha(TinyHub.Bytes(9, 60_000)) }, Bird().Files[1]] };
        var vLibrary = Library(Bird(), vOther);
        Assert.Equal((StudioModelReadiness.Unknown, StudioModelKeeper.Linked), await vLibrary.GetVersionAsync(Bird().VersionId) is var vBird ? (vBird.Readiness, vBird.Keeper) : default);
        Assert.Equal((StudioModelReadiness.Available, StudioModelKeeper.None), await vLibrary.GetVersionAsync(vOther.VersionId) is var vNotHere ? (vNotHere.Readiness, vNotHere.Keeper) : default);
    }

    [Fact(DisplayName = "REQ-UI-215 TheVoicePartIsGivenThePathsInTheSharedFolderOnlyAfterTheCheck")]
    public async Task VoicePaths()
    {
        LocalModelFile File_(string aName, byte[] aBytes, string aRole) => new() { Role = aRole, FileName = aName, SizeBytes = aBytes.Length, Sha256 = TinyHub.Sha(aBytes), SourceAddress = $"{objHub.Address}/tiny/voice/resolve/r/{aName}" };
        var vSpeaks = new LocalModelDefinition
        {
            ModelId = "speaks", ModelName = "Speaks", VersionName = "Tiny", Kind = StudioModelKind.SpeechOut, Engine = LocalVoiceModels.SpeakEngine, Format = "safetensors", Folder = "trstudio/voice/speaks",
            Files = [File_("model.safetensors", objWeights, "weights"), File_("description-tokenizer/tokenizer.json", objWords, "tokenizer")],
        };
        var vFolder = Path.Combine(strModels, "trstudio", "voice", "speaks");
        Write(Path.Combine(vFolder, "model.safetensors"), objWeights);
        Write(Path.Combine(vFolder, "description-tokenizer", "tokenizer.json"), objWords);
        var vLibrary = new LocalModelLibrary(new LocalModelOptions { ModelRoot = strModels, StateFolder = strState }, () => throw new InvalidOperationException("The network was used."), LocalVoiceModels.Claims, [new Given(vSpeaks)]);
        var vSource = new TrStudio.Engine.Providers.LocalVoice.LibraryVoiceModelSource(vLibrary, null);
        await Assert.ThrowsAsync<TrStudio.Engine.Providers.LocalVoice.VoiceFaultException>(() => vSource.ResolveAsync(TrStudio.Engine.Providers.LocalVoice.VoiceRoles.Speak, vSpeaks.VersionId));

        await vLibrary.CheckFoundAsync(User);
        await EndAsync(vLibrary, Assert.Single(await vLibrary.GetTransfersAsync()));
        var vModel = await vSource.ResolveAsync(TrStudio.Engine.Providers.LocalVoice.VoiceRoles.Speak, null);
        Assert.Equal((vSpeaks.VersionId, vFolder), (vModel.VersionId, vModel.Folder));
        Assert.Equal([Path.Combine(vFolder, "description-tokenizer", "tokenizer.json"), Path.Combine(vFolder, "model.safetensors")], vModel.Files.Values.Order(StringComparer.Ordinal));
    }

    [Fact(DisplayName = "REQ-FN-196 AFetchWaitsForAnotherAppThatFetchesTheSameModelAndThenUsesItsFiles")]
    public async Task WaitsForTheOtherApp()
    {
        var vLibrary = Library();
        var vKite = Assert.Single((await vLibrary.InspectAsync(new() { Address = $"{objHub.Address}/tiny/kite" }, User)).Versions);
        var vFolder = FolderOf(vKite);
        StudioModelTransfer vGoing;
        await using (HeldByAnotherApp(vFolder))
        {
            vGoing = await vLibrary.StartGetAsync(vKite.VersionId, User);
            await UntilAsync(vLibrary, vGoing, aView => aView.Line == "Another app is fetching this model.");
            Assert.DoesNotContain(objHub.Requests, aRequest => aRequest.Contains("/resolve/", StringComparison.Ordinal));
            Write(Path.Combine(strModels, vFolder, "transformer", "model.safetensors"), objWeights);
            Write(Path.Combine(strModels, vFolder, "text_encoder", "model.safetensors"), objWords);
        }

        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLibrary, vGoing)).State);

        // Only the small list that the other app had not brought was fetched, and its lock stays as an empty file.
        Assert.Equal(["model_index.json"], objHub.Sent.Keys);
        Assert.Equal(0, new FileInfo(LockOf(vFolder)).Length);
        Assert.Empty(Parts());
    }

    [Fact(DisplayName = "REQ-FN-196 StopEndsTheWaitForAnotherAppAndNothingWasFetched")]
    public async Task StopWhileWaiting()
    {
        var vLibrary = Library();
        var vKite = Assert.Single((await vLibrary.InspectAsync(new() { Address = $"{objHub.Address}/tiny/kite" }, User)).Versions);
        await using (HeldByAnotherApp(FolderOf(vKite)))
        {
            var vGoing = await vLibrary.StartGetAsync(vKite.VersionId, User);
            await UntilAsync(vLibrary, vGoing, aView => aView.Line == "Another app is fetching this model.");
            Assert.Equal(StudioTransferState.Cancelled, (await vLibrary.CancelGetAsync(vGoing.TransferId, User)).State);
        }

        Assert.Empty(objHub.Sent);
        Assert.False(Directory.Exists(Path.Combine(strModels, FolderOf(vKite))));
    }

    [Fact(DisplayName = "REQ-FN-196 HalfFilesLieInTheStagingFolderGoOnAfterARestartAndOnlyWholeOnesComeToTheModel")]
    public async Task HalfFilesStayApart()
    {
        var vLibrary = Library();
        var vKite = Assert.Single((await vLibrary.InspectAsync(new() { Address = $"{objHub.Address}/tiny/kite" }, User)).Versions);
        objHub.BreakAfter = 20_000;
        var vEnd = await EndAsync(vLibrary, await vLibrary.StartGetAsync(vKite.VersionId, User));
        Assert.Equal(StudioTransferState.Failed, vEnd.State);
        var vPart = Assert.Single(Parts());
        Assert.Matches("^" + System.Text.RegularExpressions.Regex.Escape(Path.Combine(strModels, ".techierag", "staging")) + "/[0-9a-f]{32}/", vPart);
        Assert.DoesNotContain(Files(Path.Combine(strModels, FolderOf(vKite))), aFile => new FileInfo(aFile).Length is not (10 or 9_000 or 60_000));

        // A stopped download that goes on at the next start takes the same bytes up again.
        var vLater = Library();
        vEnd = await EndAsync(vLater, await vLater.ResumeGetAsync(vEnd.TransferId, User));
        Assert.True(vEnd.State == StudioTransferState.Completed, vEnd.Line);
        Assert.Equal(60_000, objHub.Sent["transformer/model.safetensors"]);
        Assert.Empty(Files(Path.Combine(strModels, ".techierag", "staging")));
        Assert.Empty(Directory.GetDirectories(Path.Combine(strModels, ".techierag", "staging")));
    }

    [Fact(DisplayName = "REQ-FN-196 AFileThatDiffersInTheSharedFolderStaysAndTheFetchSaysSo")]
    public async Task ADifferentFileStays()
    {
        var vLibrary = Library();
        var vKite = Assert.Single((await vLibrary.InspectAsync(new() { Address = $"{objHub.Address}/tiny/kite" }, User)).Versions);
        var vPath = Path.Combine(strModels, FolderOf(vKite), "transformer", "model.safetensors");
        Write(vPath, TinyHub.Bytes(9, 60_000));
        var vEnd = await EndAsync(vLibrary, await vLibrary.StartGetAsync(vKite.VersionId, User));
        Assert.Equal((StudioTransferState.Failed, StudioErrorCode.InUse), (vEnd.State, vEnd.Error!.Code));
        Assert.Contains(vPath, vEnd.Line, StringComparison.Ordinal);
        Assert.Equal(TinyHub.Sha(TinyHub.Bytes(9, 60_000)), TinyHub.Sha(File.ReadAllBytes(vPath)));
        Assert.Empty(Parts());
    }

    [Fact(DisplayName = "REQ-FN-196 NothingIsRemovedWhileAnotherAppFetchesTheModel")]
    public async Task NoRemovalBesideAnotherApp()
    {
        var vLibrary = Library();
        var vKite = Assert.Single((await vLibrary.InspectAsync(new() { Address = $"{objHub.Address}/tiny/kite" }, User)).Versions);
        var vEnd = await EndAsync(vLibrary, await vLibrary.StartGetAsync(vKite.VersionId, User));
        var vPreview = await vLibrary.PreviewRemovalAsync(vEnd.VersionId, User);
        Assert.Null(vPreview.Refusal);
        var vBefore = Snapshot();
        await using (HeldByAnotherApp(FolderOf(vKite)))
        {
            Assert.Equal(StudioErrorCode.InUse, (await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.ConfirmRemovalAsync(vPreview.PreviewId, User))).Error.Code);
        }

        Assert.Equal(vBefore, Snapshot());
    }

    [Fact(DisplayName = "REQ-FN-196 ANoteOfAnEarlierFolderCannotMoveOrDeleteAFileOutsideTheSharedFolder")]
    public async Task OldRemovalsOutsideAreLeft()
    {
        // An earlier version kept its models somewhere else and noted a removal there.
        var (vFrom, vTo) = (Path.Combine(strRoot, "older", "a.safetensors"), Path.Combine(strRoot, "older", "trstudio", ".removed", "1", "a.safetensors"));
        Write(vTo, objWords);
        var vFacts = new FileInfo(vTo);
        var vFile = new LocalRemovedFile(vFrom, vTo, vFacts.Length, vFacts.LastWriteTimeUtc.Ticks, TinyHub.Sha(objWords));
        var (vOver, vOpen) = (Guid.NewGuid(), Guid.NewGuid());
        new LocalModelState(strState).Change(aNotes =>
        {
            aNotes.Removals.Add(new LocalRemovalNote(new StudioModelRemoval { RemovalId = vOver, VersionId = Bird().VersionId, UndoUntilUtc = DateTime.UtcNow.AddHours(-1) }, User, [vFile]));
            aNotes.Removals.Add(new LocalRemovalNote(new StudioModelRemoval { RemovalId = vOpen, VersionId = Bird().VersionId, UndoUntilUtc = DateTime.UtcNow.AddHours(1) }, User, [vFile]));
        });
        var vLibrary = Library(Bird());
        await vLibrary.GetCatalogueAsync();
        await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.UndoRemovalAsync(vOpen, User));
        Assert.Empty(await vLibrary.GetRemovalsAsync(User));
        Assert.True(File.Exists(vTo));
        Assert.False(File.Exists(vFrom));
    }

    private static LocalModelDefinition Bird() => new()
    {
        ModelId = "bird", ModelName = "Bird", VersionName = "Tiny", Kind = StudioModelKind.Video, Engine = "tiny-engine", Format = "safetensors", Folder = "trstudio/bird",
        Files =
        [
            new LocalModelFile { Role = "transformer", FileName = "transformer/a.safetensors", SizeBytes = 60_000, Sha256 = TinyHub.Sha(TinyHub.Bytes(1, 60_000)) },
            new LocalModelFile { Role = "text-encoder", FileName = "text_encoder/b.safetensors", SizeBytes = 9_000, Sha256 = TinyHub.Sha(TinyHub.Bytes(2, 9_000)) },
        ],
    };

    private LocalModelLibrary Library(params LocalModelDefinition[] aKnown) => new(
        new LocalModelOptions
        {
            ModelRoot = strModels, StateFolder = strState, HuggingFace = objHub.Address, Civitai = objHub.Address,
            UsableBytes = () => 50_000_000_000, Stall = TimeSpan.FromSeconds(5),
        },
        () => new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }), [new ChatTextClaim(objEngine), new Claim()], [new Given(aKnown)]);

    /// <summary>The folder a version from an address gets below the shared one.</summary>
    private static string FolderOf(StudioModelVersion aVersion) => $"trstudio/{aVersion.ModelId}-{Id(string.Join('\n', aVersion.Parts.Select(aPart => $"{aPart.SourceAddress}|{aPart.SourceRevision}")))}";

    private static string Id(string aText) => TinyHub.Sha(Encoding.UTF8.GetBytes(aText))[..12];

    private string LockOf(string aFolder) => Path.Combine(strModels, ".techierag", "locks", $"write-{aFolder.Replace('/', '-')}.lock");

    /// <summary>Holds the model's lock as another app does.</summary>
    private FileStream HeldByAnotherApp(string aFolder)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LockOf(aFolder))!);
        return new FileStream(LockOf(aFolder), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private string[] Parts() => [.. Files(strModels).Where(aFile => aFile.EndsWith(".part", StringComparison.Ordinal))];

    private static string[] Files(string aFolder) => Directory.Exists(aFolder) ? Directory.GetFiles(aFolder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }) : [];

    private string Snapshot() => string.Join('\n', Files(strModels).Where(aFile => !aFile.EndsWith(".lock", StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(aFile => $"{aFile} {new FileInfo(aFile).LastWriteTimeUtc.Ticks} {TinyHub.Sha(File.ReadAllBytes(aFile))}"));

    private static void Write(string aPath, byte[] aBytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(aPath)!);
        File.WriteAllBytes(aPath, aBytes);
    }

    private static Task<StudioModelTransfer> EndAsync(LocalModelLibrary aLibrary, StudioModelTransfer aGoing) =>
        UntilAsync(aLibrary, aGoing, static aView => aView.State is StudioTransferState.Completed or StudioTransferState.Failed or StudioTransferState.Cancelled);

    private static async Task<StudioModelTransfer> UntilAsync(LocalModelLibrary aLibrary, StudioModelTransfer aGoing, Func<StudioModelTransfer, bool> aIs)
    {
        var vEnd = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var vNow = (await aLibrary.GetTransfersAsync()).Single(aOne => aOne.TransferId == aGoing.TransferId);
            if (aIs(vNow))
            {
                return vNow;
            }

            Assert.True(DateTime.UtcNow < vEnd, $"It did not happen in time: {vNow.State} {vNow.Line}");
            await Task.Delay(10);
        }
    }

    private sealed class Given(params LocalModelDefinition[] aDefinitions) : ILocalModelContributor
    {
        public IReadOnlyList<LocalModelDefinition> GetDefinitions() => aDefinitions;
    }

    /// <summary>An engine that takes everything carrying its name, and imports with a transformer.</summary>
    private sealed class Claim : ILocalModelClaim
    {
        public string Engine => "tiny-engine";

        public IReadOnlyList<StudioModelTask> TasksFor(StudioModelVersion aVersion, string? aLinkSource) =>
            aVersion.Engine == Engine || aVersion.Parts.Any(aPart => aPart.Role == "transformer") ? [new StudioModelTask { Task = GenerationTaskType.TextToVideo, TakesPrompt = true }] : [];
    }
}
