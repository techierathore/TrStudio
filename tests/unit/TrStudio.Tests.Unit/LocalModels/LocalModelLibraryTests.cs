using System.Text;
using System.Text.Json;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>The models of the local studio (REQ-UI-215, REQ-FN-196): tiny files, a tiny hub on a private port, a folder that is thrown away.</summary>
public sealed partial class LocalModelLibraryTests : IDisposable
{
    private const string User = "user-a";
    private const int Large = 60_000;
    private readonly string strRoot = Path.Combine(TestTemp.Root, "models-" + Guid.NewGuid().ToString("N"));
    private readonly TinyHub objHub = new();
    private readonly byte[] objWeights = TinyHub.Bytes(1, Large);
    private readonly byte[] objShared = TinyHub.Bytes(2, 20_000);
    private readonly byte[] objOther = TinyHub.Bytes(3, 30_000);

    public LocalModelLibraryTests()
    {
        Directory.CreateDirectory(strRoot);
        objHub.Add("tiny/kite", "transformer/model.safetensors", objWeights);
        objHub.Add("tiny/kite", "text_encoder/model.safetensors", objShared);
        objHub.Add("tiny/kite", "model_index.json", Encoding.UTF8.GetBytes("{\"kite\":1}"));
        objHub.Add("tiny/boat", "transformer/model.safetensors", objOther);
        objHub.Add("tiny/boat", "text_encoder/model.safetensors", objShared);
        objHub.Add("tiny/boat", "model_index.json", Encoding.UTF8.GetBytes("{\"boat\":1}"));
        objHub.Add("civitai", "paperKites_v1.safetensors", objOther);
    }

    public void Dispose()
    {
        objHub.Dispose();
        Directory.Delete(strRoot, true);
    }

    [Fact(DisplayName = "REQ-UI-215 TheListIsReadWithoutTheNetworkAndShowsH3AndLtxAsSeparateVersionsWithTheirParts")]
    public async Task TheListNeedsNoNetwork()
    {
        var vCatalogue = await Library(aHubless: true).GetCatalogueAsync();
        Assert.Empty(objHub.Requests);
        Assert.Equal(0, vCatalogue.DiskBytes);
        Assert.All(vCatalogue.Versions, aVersion => Assert.Equal((StudioModelReadiness.Available, StudioModelKeeper.None), (aVersion.Readiness, aVersion.Keeper)));
        var vTalking = Assert.Single(vCatalogue.Versions, aVersion => aVersion.ModelId == "minimax-h3" && aVersion.Engine == LocalModelCatalogue.H3Engine);
        Assert.Equal(LocalModelCatalogue.H3Revision, vTalking.SourceRevision);
        Assert.InRange(vTalking.SizeBytes!.Value, 143_000_000_000, 145_000_000_000);
        Assert.Equal(vTalking.SizeBytes, vTalking.BytesLeft);
        Assert.Contains(vTalking.Parts, aPart => aPart is { Role: "transformer", FileName: "Ref2VA/transformer/model-00001-of-00013.safetensors", SizeBytes: 5227812968 });
        Assert.True(vCatalogue.Versions.Count(aVersion => aVersion.ModelId.StartsWith("ltx", StringComparison.Ordinal)) >= 2);
        Assert.Equal(vCatalogue.Versions.Count, vCatalogue.Versions.Select(aVersion => aVersion.VersionId).Distinct().Count());
        var vPicture = Assert.Single((await Library(aHubless: true).GetCatalogueAsync(StudioModelKind.Picture)).Versions, aVersion => aVersion.ModelId == "sd-turbo");
        Assert.Equal((5214561328L, StudioFit.Fits), (vPicture.BytesLeft, vPicture.MemoryFit.Fit));
        Assert.Equal(StudioFit.TooLarge, (await Library(aHubless: true, aUsable: 4_000_000_000).GetVersionAsync(vPicture.VersionId)).MemoryFit.Fit);
    }

    [Fact(DisplayName = "REQ-UI-215 AnAddressIsLookedUpOnlyWhenAskedAndShowsExactPartsRevisionAndBytesLeftWithNothingDownloaded")]
    public async Task AnAddressIsLookedUp()
    {
        var vLibrary = Library();
        var vFound = Assert.Single((await vLibrary.InspectAsync(new() { Address = $"{objHub.Address}/tiny/kite" }, User)).Versions);
        Assert.Equal(TinyHub.Revision, vFound.SourceRevision);
        Assert.Equal(Large + 20_000 + 10, vFound.BytesLeft);
        Assert.Equal(StudioModelReadiness.Available, vFound.Readiness);
        Assert.Equal(TinyHub.Sha(objWeights), vFound.Parts.Single(aPart => aPart.Role == "transformer").Sha256);
        Assert.Empty(objHub.Sent);
        Assert.DoesNotContain((await vLibrary.GetCatalogueAsync()).Versions, aVersion => aVersion.VersionId == vFound.VersionId);

        var vCivitai = Assert.Single((await vLibrary.InspectAsync(new() { Address = $"{objHub.Address}/models/7?modelVersionId=71" }, User)).Versions);
        Assert.Equal(("71", 30_000L, TinyHub.Sha(objOther)), (vCivitai.SourceRevision, vCivitai.BytesLeft, vCivitai.Parts[0].Sha256));

        foreach (var vWrong in new[] { "https://example.com/tiny/kite", "file:///etc/passwd", "kite", $"{objHub.Address}/../secret" })
        {
            var vError = await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.InspectAsync(new() { Address = vWrong }, User));
            Assert.Equal(StudioErrorCode.InvalidRequest, vError.Error.Code);
        }

        await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.InspectAsync(new(), User));
    }

    [Fact(DisplayName = "REQ-FN-196 AStoppedDownloadGoesOnFromItsByteAfterARestartAndNoByteComesTwice")]
    public async Task StopRestartResume()
    {
        var vLibrary = Library();
        var vVersion = await FoundAsync(vLibrary, "tiny/kite");
        objHub.PauseMilliseconds = 15;
        var vGet = await vLibrary.StartGetAsync(vVersion.VersionId, User);
        Assert.Equal(vGet.TransferId, (await vLibrary.StartGetAsync(vVersion.VersionId, User)).TransferId);
        await UntilAsync(async () => (await OneAsync(vLibrary)).BytesHere > 12_000);
        var vStopped = await vLibrary.CancelGetAsync(vGet.TransferId, User);
        Assert.Equal(StudioTransferState.Cancelled, vStopped.State);
        Assert.True(vStopped.BytesLeft > 0);
        await Task.Delay(100);
        var vKept = (await OneAsync(vLibrary)).BytesHere;

        // A new library on the same folder is the app after a restart: nothing goes on by itself and nothing is asked.
        var vAsked = objHub.Requests.Count;
        var vAgain = Library();
        var vSeen = await OneAsync(vAgain);
        Assert.Equal((StudioTransferState.Cancelled, vKept, 0L), (vSeen.State, vSeen.BytesHere, vSeen.BytesFetched));
        var vHalf = await vAgain.GetVersionAsync(vSeen.VersionId);
        Assert.Equal((StudioModelReadiness.Incomplete, vSeen.BytesLeft), (vHalf.Readiness, vHalf.BytesLeft));
        await Task.Delay(100);
        Assert.Equal(vAsked, objHub.Requests.Count);

        objHub.PauseMilliseconds = 0;
        await vAgain.ResumeGetAsync(vGet.TransferId, User);
        var vDone = await EndAsync(vAgain);
        Assert.Equal((StudioTransferState.Completed, 0L), (vDone.State, vDone.BytesLeft));
        Assert.Equal(Large + 20_000 + 10 - vKept, vDone.BytesFetched);
        Assert.Contains(objHub.Requests, aRequest => aRequest.Contains("bytes=", StringComparison.Ordinal));
        var vWhole = await vAgain.GetVersionAsync(vDone.VersionId);
        Assert.Equal((StudioModelReadiness.Verified, StudioModelKeeper.TrStudio, 0L), (vWhole.Readiness, vWhole.Keeper, vWhole.BytesLeft));
        Assert.All(vWhole.Parts, aPart => Assert.True(File.Exists(aPart.LocalPath)));
        Assert.Equal(objWeights, File.ReadAllBytes(vWhole.Parts.Single(aPart => aPart.Role == "transformer").LocalPath!));

        // Offline from here: the hub is gone, and the list still says verified.
        vAsked = objHub.Requests.Count;
        Assert.Equal(StudioModelReadiness.Verified, (await Library(aHubless: true).GetVersionAsync(vDone.VersionId)).Readiness);
        Assert.Equal(vAsked, objHub.Requests.Count);
    }

    [Fact(DisplayName = "REQ-FN-196 ABrokenConnectionFailsWithAReasonAndResumesWithoutRepeatingBytes")]
    public async Task ABrokenConnection()
    {
        var vLibrary = Library();
        var vVersion = await FoundAsync(vLibrary, "tiny/kite");
        objHub.BreakAfter = 10_240;
        var vGet = await vLibrary.StartGetAsync(vVersion.VersionId, User);
        var vFailed = await EndAsync(vLibrary);
        Assert.Equal((StudioTransferState.Failed, StudioErrorCode.NetworkFailed, true), (vFailed.State, vFailed.Error!.Code, vFailed.Error.CanRetry));
        await vLibrary.ResumeGetAsync(vGet.TransferId, User);
        var vDone = await EndAsync(vLibrary);
        Assert.Equal(StudioTransferState.Completed, vDone.State);
        Assert.Equal(Large + 20_000 + 10, vFailed.BytesFetched + vDone.BytesFetched);
        Assert.Equal(Large + 20_000 + 10, vFailed.BytesHere + vDone.BytesFetched);
    }

    [Fact(DisplayName = "REQ-FN-196 AFileThatIsNotTheListedOneIsNeverTakenAndASecondGetMakesItWhole")]
    public async Task WrongBytes()
    {
        var vLibrary = Library();
        var vVersion = await FoundAsync(vLibrary, "tiny/kite");
        objHub.Swapped["transformer/model.safetensors"] = TinyHub.Bytes(9, Large);
        var vGet = await vLibrary.StartGetAsync(vVersion.VersionId, User);
        var vFailed = await EndAsync(vLibrary);
        Assert.Equal((StudioTransferState.Failed, StudioErrorCode.BytesChanged), (vFailed.State, vFailed.Error!.Code));
        Assert.NotEqual(StudioModelReadiness.Verified, (await vLibrary.GetVersionAsync(vFailed.VersionId)).Readiness);
        objHub.Swapped.Clear();
        await vLibrary.ResumeGetAsync(vGet.TransferId, User);
        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLibrary)).State);
    }

    [Fact(DisplayName = "REQ-FN-196 AFileTwoVersionsShareIsFetchedOnceCountedOnceAndStaysWhenOneIsRemoved")]
    public async Task SharedFiles()
    {
        var vLibrary = Library();
        var vKite = await GetAsync(vLibrary, "tiny/kite");
        var vBoatFound = await FoundAsync(vLibrary, "tiny/boat");
        Assert.Equal(30_000 + 10, vBoatFound.BytesLeft);
        await vLibrary.StartGetAsync(vBoatFound.VersionId, User);
        var vBoat = await EndAsync(vLibrary);
        Assert.Equal(30_000 + 10, vBoat.BytesFetched);
        Assert.Equal(20_000, objHub.Sent["text_encoder/model.safetensors"]);
        var vCatalogue = await vLibrary.GetCatalogueAsync();
        Assert.Equal(Large + 20_000 + 30_000 + 20, vCatalogue.DiskBytes);
        var vShared = vCatalogue.Versions.Single(aVersion => aVersion.VersionId == vKite.VersionId).Parts.Single(aPart => aPart.IsShared);
        Assert.Equal("text-encoder", vShared.Role);
        Assert.Contains(vShared.PartId, vCatalogue.Versions.Single(aVersion => aVersion.VersionId == vBoat.VersionId).PartIds);

        var vPreview = await vLibrary.PreviewRemovalAsync(vKite.VersionId, User);
        Assert.Null(vPreview.Refusal);
        Assert.Equal(["model_index.json", "transformer/model.safetensors"], vPreview.Removes.Select(aPart => aPart.FileName).Order());
        Assert.Equal("text_encoder/model.safetensors", Assert.Single(vPreview.Keeps).FileName);
        Assert.Equal(Large + 10, vPreview.BytesFreed);
        await vLibrary.ConfirmRemovalAsync(vPreview.PreviewId, User);
        Assert.Equal(StudioModelReadiness.Verified, (await vLibrary.GetVersionAsync(vBoat.VersionId)).Readiness);
    }

    [Fact(DisplayName = "REQ-FN-196 ARemovedVersionComesBackVerifiedWithoutTheNetworkAlsoAfterARestart")]
    public async Task RemoveAndUndo()
    {
        var vLibrary = Library();
        var vKite = await GetAsync(vLibrary, "tiny/kite");
        var vPreview = await vLibrary.PreviewRemovalAsync(vKite.VersionId, User);
        Assert.True(File.Exists(vKite.Parts[0].LocalPath));
        Assert.Equal(StudioErrorCode.NotFound, (await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.ConfirmRemovalAsync(vPreview.PreviewId, "somebody-else"))).Error.Code);
        var vRemoval = await vLibrary.ConfirmRemovalAsync(vPreview.PreviewId, User);
        Assert.NotNull(vRemoval.UndoUntilUtc);
        Assert.All(vKite.Parts, aPart => Assert.False(File.Exists(aPart.LocalPath)));
        Assert.Equal(StudioModelReadiness.Available, (await vLibrary.GetVersionAsync(vKite.VersionId)).Readiness);
        Assert.Equal(StudioErrorCode.NotFound, (await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.ConfirmRemovalAsync(vPreview.PreviewId, User))).Error.Code);

        var vAsked = objHub.Requests.Count;
        var vAfter = Library();

        // It never writes over a file that is there now.
        Directory.CreateDirectory(Path.GetDirectoryName(vKite.Parts[0].LocalPath)!);
        File.WriteAllText(vKite.Parts[0].LocalPath!, "mine");
        await Assert.ThrowsAsync<StudioContractException>(() => vAfter.UndoRemovalAsync(vRemoval.RemovalId, User));
        Assert.Equal("mine", File.ReadAllText(vKite.Parts[0].LocalPath!));
        File.Delete(vKite.Parts[0].LocalPath!);

        var vBack = await vAfter.UndoRemovalAsync(vRemoval.RemovalId, User);
        Assert.Equal((StudioModelReadiness.Verified, StudioModelKeeper.TrStudio), (vBack.Readiness, vBack.Keeper));
        Assert.Equal(vAsked, objHub.Requests.Count);
        Assert.Equal(objWeights, File.ReadAllBytes(vBack.Parts.Single(aPart => aPart.Role == "transformer").LocalPath!));
        Assert.Equal(StudioErrorCode.NotFound, (await Assert.ThrowsAsync<StudioContractException>(() => vAfter.UndoRemovalAsync(vRemoval.RemovalId, User))).Error.Code);
    }

    [Fact(DisplayName = "REQ-FN-196 GetAfterRemovalTakesTheRemovedFilesBackInsteadOfFetchingThem")]
    public async Task GetAfterRemoval()
    {
        var vLibrary = Library();
        var vKite = await GetAsync(vLibrary, "tiny/kite");
        await vLibrary.ConfirmRemovalAsync((await vLibrary.PreviewRemovalAsync(vKite.VersionId, User)).PreviewId, User);
        await vLibrary.StartGetAsync(vKite.VersionId, User);
        var vDone = await EndAsync(vLibrary);
        Assert.Equal((StudioTransferState.Completed, 0L), (vDone.State, vDone.BytesFetched));
        Assert.Equal(StudioModelReadiness.Verified, (await vLibrary.GetVersionAsync(vKite.VersionId)).Readiness);
    }

    [Fact(DisplayName = "REQ-FN-196 ConfirmChecksAgainUseSharesAndBytes")]
    public async Task ConfirmChecksAgain()
    {
        var vUse = new InUse();
        var vLibrary = Library(aUse: vUse);
        var vKite = await GetAsync(vLibrary, "tiny/kite");
        var vWeights = vKite.Parts.Single(aPart => aPart.Role == "transformer").LocalPath!;

        var vFirst = await vLibrary.PreviewRemovalAsync(vKite.VersionId, User);
        vUse.Version = vKite.VersionId;
        Assert.Equal(StudioErrorCode.InUse, (await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.ConfirmRemovalAsync(vFirst.PreviewId, User))).Error.Code);
        Assert.Equal(StudioErrorCode.InUse, (await vLibrary.PreviewRemovalAsync(vKite.VersionId, User)).Refusal!.Code);
        vUse.Version = null;

        var vSecond = await vLibrary.PreviewRemovalAsync(vKite.VersionId, User);
        File.SetLastWriteTimeUtc(vWeights, DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(StudioErrorCode.PreviewExpired, (await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.ConfirmRemovalAsync(vSecond.PreviewId, User))).Error.Code);
        Assert.True(File.Exists(vWeights));

        // The changed file is no longer the one TrStudio fetched and checked, so it is not removed at all.
        Assert.NotEqual(StudioModelReadiness.Verified, (await vLibrary.GetVersionAsync(vKite.VersionId)).Readiness);
        Assert.DoesNotContain((await vLibrary.PreviewRemovalAsync(vKite.VersionId, User)).Removes, aPart => aPart.LocalPath == vWeights);

        var vClock = new Clock();
        var vTimed = Library(aClock: vClock);
        var vBoat = await GetAsync(vTimed, "tiny/boat");
        var vOld = await vTimed.PreviewRemovalAsync(vBoat.VersionId, User);
        vClock.Ahead = TimeSpan.FromMinutes(11);
        Assert.Equal(StudioErrorCode.PreviewExpired, (await Assert.ThrowsAsync<StudioContractException>(() => vTimed.ConfirmRemovalAsync(vOld.PreviewId, User))).Error.Code);
        var vRemoval = await vTimed.ConfirmRemovalAsync((await vTimed.PreviewRemovalAsync(vBoat.VersionId, User)).PreviewId, User);
        vClock.Ahead += TimeSpan.FromHours(25);
        Assert.Equal(StudioErrorCode.PreviewExpired, (await Assert.ThrowsAsync<StudioContractException>(() => vTimed.UndoRemovalAsync(vRemoval.RemovalId, User))).Error.Code);
        await vTimed.GetCatalogueAsync();
        Assert.DoesNotContain(Directory.EnumerateFiles(strRoot, "*", SearchOption.AllDirectories), aFile => new FileInfo(aFile).Length == 30_000);
    }

    [Fact(DisplayName = "REQ-UI-215 FilesNoListKnowsAreShownWhereTheyLieInTheSharedFolderAndNeverChanged")]
    public async Task FilesNoListKnows()
    {
        var vRoot = Path.Combine(strRoot, "root");
        Write(Path.Combine(vRoot, "maker", "Small-GGUF", "small-Q4.gguf"), Gguf("llama"));
        Write(Path.Combine(vRoot, "maker", "Small-GGUF", "mmproj-small.gguf"), Gguf("clip"));
        Write(Path.Combine(vRoot, "ltx-2.3", "ltx-2.3-22b-fp8.safetensors"), Safetensors(4_000));
        Write(Path.Combine(vRoot, "ltx-2.3", "ltx-2.3-cut.safetensors"), Safetensors(4_000)[..^500]);
        Write(Path.Combine(vRoot, "odd.bin"), TinyHub.Bytes(5, 2_000));
        Write(Path.Combine(vRoot, "letter.txt"), "private"u8.ToArray());

        // The folder for locks and half files is no model, and what lies with the package's versions is the package's business.
        Write(Path.Combine(vRoot, ".techierag", "staging", "1", "half.safetensors"), Safetensors(3_000));
        Write(Path.Combine(vRoot, "media", "a-trial", "trial.safetensors"), Safetensors(3_000));
        var vBefore = Snapshot(vRoot);

        var vLibrary = Library(aHubless: true);
        var vHere = (await vLibrary.GetCatalogueAsync()).Versions.Where(aVersion => aVersion.Keeper == StudioModelKeeper.Linked).ToList();
        Assert.Equal(4, vHere.Count);
        var vSmall = Assert.Single(vHere, aVersion => aVersion.ModelName.Contains("small", StringComparison.OrdinalIgnoreCase));
        Assert.Equal((StudioModelKind.Text, "gguf", 2), (vSmall.Kind, vSmall.Format, vSmall.Parts.Count));
        Assert.Contains(vSmall.Parts, aPart => aPart.Role == "projector");
        var vLtx = vHere.Where(aVersion => aVersion.ModelId.StartsWith("ltx-2.3", StringComparison.Ordinal)).ToList();
        Assert.Equal([StudioModelReadiness.Incompatible, StudioModelReadiness.Incomplete], vLtx.Select(aVersion => aVersion.Readiness).OrderByDescending(aReadiness => aReadiness));
        Assert.Equal(StudioModelReadiness.Unknown, Assert.Single(vHere, aVersion => aVersion.Parts.Any(aPart => aPart.FileName.EndsWith("odd.bin", StringComparison.Ordinal))).Readiness);

        Assert.Equal(StudioErrorCode.PermissionDenied, (await vLibrary.PreviewRemovalAsync(vSmall.VersionId, User)).Refusal!.Code);
        await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.StartGetAsync(vLtx[0].VersionId, User));
        Assert.Equal(vBefore, Snapshot(vRoot));
        Assert.Empty(objHub.Requests);
    }

    [Fact(DisplayName = "REQ-UI-215 ALinkOutOfTheSharedFolderIsNotFollowed")]
    public async Task LinksOut()
    {
        var (vRoot, vOutside) = (Path.Combine(strRoot, "root"), Path.Combine(strRoot, "outside"));
        Write(Path.Combine(vOutside, "secret.safetensors"), Safetensors(2_000));
        Directory.CreateDirectory(vRoot);
        Directory.CreateSymbolicLink(Path.Combine(vRoot, "way-out"), vOutside);
        File.CreateSymbolicLink(Path.Combine(vRoot, "file-out.safetensors"), Path.Combine(vOutside, "secret.safetensors"));
        Assert.DoesNotContain((await Library(aHubless: true).GetCatalogueAsync()).Versions, aVersion => aVersion.Keeper != StudioModelKeeper.None);
    }

    [Fact(DisplayName = "REQ-UI-215 AKnownVersionAtAnotherPlaceOfTheSharedFolderIsShownThereAndAFileUnderTwoNamesCountsOnce")]
    public async Task AnotherPlace()
    {
        var vTrial = Path.Combine(strRoot, "root", "h3-trial");
        var vDefinition = Tiny("tiny-h3", ("Ref2VA/transformer/a.safetensors", objWeights, null), ("Ref2VA/text_encoder/b.safetensors", objShared, "enc"), ("FL2VA/text_encoder/b.safetensors", objShared, "enc"));
        Write(Path.Combine(vTrial, "Ref2VA", "transformer", "a.safetensors"), objWeights);
        Write(Path.Combine(vTrial, "Ref2VA", "text_encoder", "b.safetensors"), objShared);
        Directory.CreateSymbolicLink(Path.Combine(vTrial, "FL2VA"), Path.Combine(vTrial, "Ref2VA"));
        var vCatalogue = await Library(aHubless: true, aContributor: new Given(vDefinition), aClaim: new Claim("tiny-engine")).GetCatalogueAsync();
        var vVersion = Assert.Single(vCatalogue.Versions, aVersion => aVersion.Keeper != StudioModelKeeper.None);
        Assert.Equal(("tiny-h3", StudioModelReadiness.Unknown, StudioModelKeeper.Linked, 0L, Large + 20_000L), (vVersion.ModelId, vVersion.Readiness, vVersion.Keeper, vVersion.BytesLeft, vVersion.SizeBytes));
        Assert.Equal(Large + 20_000, vCatalogue.DiskBytes);
        Assert.StartsWith(vTrial, vVersion.Parts[0].LocalPath);
    }

    [Fact(DisplayName = "REQ-FN-196 AFolderTheMacDoesNotLetTheAppReadLeadsToNoSecondDownload")]
    public async Task ClosedFolder()
    {
        var vLibrary = Library();
        var vKite = await FoundAsync(vLibrary, "tiny/kite");
        var vRoot = Path.Combine(strRoot, "root");
        Directory.CreateDirectory(vRoot);
        File.SetUnixFileMode(vRoot, UnixFileMode.None);
        try
        {
            var vNo = await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.StartGetAsync(vKite.VersionId, User));
            Assert.Equal(StudioErrorCode.PermissionDenied, vNo.Error.Code);
            Assert.Contains(vRoot, vNo.Error.Message, StringComparison.Ordinal);
            Assert.Empty(objHub.Sent);
        }
        finally
        {
            File.SetUnixFileMode(vRoot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact(DisplayName = "REQ-FN-196 FilesAnotherProgramPutInTheModelFolderAreUsedButNeverRemovedOrWrittenOver")]
    public async Task ForeignFilesInTheModelFolder()
    {
        var vDefinition = Tiny("tiny-own", ("a.safetensors", objWeights, null)) with { Folder = "media/tiny-own" };
        var vPath = Path.Combine(strRoot, "root", "media", "tiny-own", "a.safetensors");
        Write(vPath, objWeights);
        var vLibrary = Library(aHubless: true, aContributor: new Given(vDefinition), aClaim: new Claim("tiny-engine"));
        var vVersion = (await vLibrary.GetCatalogueAsync()).Versions.Single(aVersion => aVersion.ModelId == "tiny-own");
        Assert.Equal((StudioModelReadiness.Unknown, StudioModelKeeper.Linked), (vVersion.Readiness, vVersion.Keeper));
        await vLibrary.StartGetAsync(vVersion.VersionId, User);
        Assert.Equal((StudioTransferState.Completed, 0L), await EndAsync(vLibrary) is var vEnd ? (vEnd.State, vEnd.BytesFetched) : default);
        Assert.Equal((StudioModelReadiness.Verified, StudioModelKeeper.Linked), await vLibrary.GetVersionAsync(vVersion.VersionId) is var vNow ? (vNow.Readiness, vNow.Keeper) : default);
        Assert.NotNull((await vLibrary.PreviewRemovalAsync(vVersion.VersionId, User)).Refusal);

        File.WriteAllText(vPath, "another program's own file");
        await vLibrary.StartGetAsync(vVersion.VersionId, User);
        Assert.Equal((StudioTransferState.Failed, StudioErrorCode.InUse), await EndAsync(vLibrary) is var vBad ? (vBad.State, vBad.Error!.Code) : default);
        Assert.Equal("another program's own file", File.ReadAllText(vPath));
    }

    [Fact(DisplayName = "REQ-FN-196 NoRoomOnTheDiskIsSaidBeforeAnythingIsFetched")]
    public async Task NoRoom()
    {
        var vLibrary = Library(aFree: 50_000);
        await vLibrary.StartGetAsync((await FoundAsync(vLibrary, "tiny/kite")).VersionId, User);
        var vFailed = await EndAsync(vLibrary);
        Assert.Equal((StudioTransferState.Failed, StudioErrorCode.NotEnoughDisk), (vFailed.State, vFailed.Error!.Code));
        Assert.False(objHub.Sent.ContainsKey("transformer/model.safetensors"));
    }

    [Fact(DisplayName = "REQ-UI-215 AnUnreadableNoteFileIsPutAsideAndNeverWrittenOver")]
    public async Task ABrokenNoteFile()
    {
        var vNotes = Path.Combine(strRoot, "state");
        Directory.CreateDirectory(vNotes);
        File.WriteAllText(Path.Combine(vNotes, LocalModelState.FileName), "{ half");
        await Library(aHubless: true).GetCatalogueAsync();
        Assert.Contains(Directory.GetFiles(vNotes), aFile => File.ReadAllText(aFile) == "{ half");
    }

    [Fact(DisplayName = "REQ-NFR-039 TheSavedKeyGoesOnlyToItsOwnSiteAndNeverToTheAddressADownloadIsSentOnTo")]
    public async Task TheKeyStaysWhereItBelongs()
    {
        using var vStore = new TinyHub();
        vStore.Add("tiny/kite", "transformer/model.safetensors", objWeights);
        vStore.Add("tiny/kite", "text_encoder/model.safetensors", objShared);
        vStore.Add("tiny/kite", "model_index.json", Encoding.UTF8.GetBytes("{\"kite\":1}"));
        objHub.SendsFilesTo = vStore.Address;
        var vLibrary = Library(aKeyFor: (aAddress, _) => Task.FromResult(aAddress.StartsWith(objHub.Address + "/", StringComparison.Ordinal) ? "a-test-key" : null));
        Assert.Equal(StudioModelReadiness.Verified, (await GetAsync(vLibrary, "tiny/kite")).Readiness);
        Assert.Equal(3, objHub.WithKey.Count(aPath => aPath.Contains("/resolve/", StringComparison.Ordinal)));
        Assert.Equal(3, vStore.Requests.Count);
        Assert.Empty(vStore.WithKey);
        Assert.Empty(objHub.Sent);
    }

    private LocalModelLibrary Library(bool aHubless = false, long? aUsable = 50_000_000_000, long? aFree = null, IHeavyModelUse? aUse = null, TimeProvider? aClock = null,
        ILocalModelContributor? aContributor = null, ILocalModelClaim? aClaim = null, Func<string, CancellationToken, Task<string?>>? aKeyFor = null, Func<IReadOnlyList<string>>? aBusy = null, IReadOnlyList<ILocalModelClaim>? aClaims = null) => new(
        new LocalModelOptions
        {
            ModelRoot = Path.Combine(strRoot, "root"), StateFolder = Path.Combine(strRoot, "state"), HuggingFace = objHub.Address, Civitai = objHub.Address,
            UsableBytes = () => aUsable, FreeBytes = _ => aFree, Clock = aClock ?? TimeProvider.System, Stall = TimeSpan.FromSeconds(5),
        },
        () => aHubless ? throw new InvalidOperationException("The network was used.") : new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }), aClaims ?? (aClaim is null ? [new Claim("tiny-engine")] : [aClaim]), aContributor is null ? [] : [aContributor], aUse, aKeyFor, null, aBusy);

    private async Task<StudioModelVersion> FoundAsync(LocalModelLibrary aLibrary, string aRepository) =>
        Assert.Single((await aLibrary.InspectAsync(new() { Address = $"{objHub.Address}/{aRepository}" }, User)).Versions);

    private async Task<StudioModelVersion> GetAsync(LocalModelLibrary aLibrary, string aRepository)
    {
        await aLibrary.StartGetAsync((await FoundAsync(aLibrary, aRepository)).VersionId, User);
        var vEnd = await EndAsync(aLibrary);
        Assert.True(vEnd.State == StudioTransferState.Completed, vEnd.Line);
        return await aLibrary.GetVersionAsync(vEnd.VersionId);
    }

    private static async Task<StudioModelTransfer> OneAsync(LocalModelLibrary aLibrary) => (await aLibrary.GetTransfersAsync())[0];

    private static async Task<StudioModelTransfer> EndAsync(LocalModelLibrary aLibrary)
    {
        await UntilAsync(async () => (await OneAsync(aLibrary)).State is StudioTransferState.Completed or StudioTransferState.Failed or StudioTransferState.Cancelled);
        return await OneAsync(aLibrary);
    }

    private static async Task UntilAsync(Func<Task<bool>> aDone)
    {
        var vEnd = DateTime.UtcNow.AddSeconds(15);
        while (!await aDone())
        {
            Assert.True(DateTime.UtcNow < vEnd, "It did not happen in time.");
            await Task.Delay(10);
        }
    }

    private static LocalModelDefinition Tiny(string aModel, params (string Name, byte[] Bytes, string? Content)[] aFiles) => new()
    {
        ModelId = aModel, ModelName = aModel, VersionName = "Tiny", Kind = StudioModelKind.Video, Engine = "tiny-engine", Format = "safetensors", Folder = "trstudio/" + aModel,
        Files = [.. aFiles.Select(aFile => new LocalModelFile { Role = aFile.Name.Contains("encoder", StringComparison.Ordinal) ? "text-encoder" : "transformer", FileName = aFile.Name, SizeBytes = aFile.Bytes.Length, Sha256 = TinyHub.Sha(aFile.Bytes), Content = aFile.Content })],
    };

    private static void Write(string aPath, byte[] aBytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(aPath)!);
        File.WriteAllBytes(aPath, aBytes);
    }

    private static string Snapshot(string aFolder) => string.Join('\n', Directory.EnumerateFiles(aFolder, "*", SearchOption.AllDirectories).Order()
        .Select(aFile => $"{aFile} {new FileInfo(aFile).LastWriteTimeUtc.Ticks} {TinyHub.Sha(File.ReadAllBytes(aFile))}"));

    /// <summary>A GGUF head with one key, its architecture, and some bytes after it.</summary>
    internal static byte[] Gguf(string aArchitecture)
    {
        using var vStream = new MemoryStream();
        using var vWriter = new BinaryWriter(vStream);
        vWriter.Write("GGUF"u8);
        vWriter.Write(3);
        vWriter.Write(0L);
        vWriter.Write(1L);
        vWriter.Write((long)"general.architecture".Length);
        vWriter.Write(Encoding.UTF8.GetBytes("general.architecture"));
        vWriter.Write(8);
        vWriter.Write((long)aArchitecture.Length);
        vWriter.Write(Encoding.UTF8.GetBytes(aArchitecture));
        vWriter.Write(TinyHub.Bytes(aArchitecture.Length, 2_000));
        return vStream.ToArray();
    }

    /// <summary>A safetensors file whose head says exactly how long it is.</summary>
    internal static byte[] Safetensors(int aData)
    {
        var vHead = Encoding.UTF8.GetBytes($"{{\"w\":{{\"dtype\":\"U8\",\"shape\":[{aData}],\"data_offsets\":[0,{aData}]}}}}");
        return [.. BitConverter.GetBytes((long)vHead.Length), .. vHead, .. TinyHub.Bytes(aData, aData)];
    }

    private sealed class InUse : IHeavyModelUse
    {
        public string? Version { get; set; }

        public bool IsInUse(string aVersionId) => aVersionId == Version;

        public IDisposable Use(IReadOnlyList<string> aVersionIds) => throw new NotSupportedException();
    }

    private sealed class Clock : TimeProvider
    {
        public TimeSpan Ahead { get; set; }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Ahead;
    }

    private sealed class Given(params LocalModelDefinition[] aDefinitions) : ILocalModelContributor
    {
        public IReadOnlyList<LocalModelDefinition> GetDefinitions() => aDefinitions;
    }

    /// <summary>An engine that takes everything carrying its name, and imports with a transformer.</summary>
    private sealed class Claim(string aEngine) : ILocalModelClaim
    {
        public string Engine => aEngine;

        public IReadOnlyList<StudioModelTask> TasksFor(StudioModelVersion aVersion, string? aLinkSource) =>
            aVersion.Engine == aEngine || aVersion.Parts.Any(aPart => aPart.Role == "transformer")
                ? [new StudioModelTask { Task = GenerationTaskType.TextToVideo, TakesPrompt = true }] : [];
    }
}
