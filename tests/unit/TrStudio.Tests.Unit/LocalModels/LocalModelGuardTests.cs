using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>What removal and Get must never touch or repeat (REQ-FN-196): the faults an independent read of 1 Jan 2027 found, each as a check.</summary>
public sealed partial class LocalModelLibraryTests
{
    [Fact(DisplayName = "REQ-FN-196 NothingIsRemovedOrFetchedInAFolderTheOlderTechieRagWorkUses")]
    public async Task TheOlderWorkKeepsItsFolder()
    {
        string[] vBusy = [];
        var vLibrary = Library(aContributor: new Given(Hosted("tiny-own", "media/tiny-own", ("a.safetensors", "transformer/model.safetensors", objWeights), ("b.safetensors", "text_encoder/model.safetensors", objShared))), aBusy: () => vBusy);
        var vVersion = await FetchedAsync(vLibrary, "tiny-own");
        var vPreview = await vLibrary.PreviewRemovalAsync(vVersion.VersionId, User);
        Assert.Null(vPreview.Refusal);

        vBusy = [Path.Combine(strRoot, "root", "media", "tiny-own")];
        Assert.Equal(StudioErrorCode.InUse, (await vLibrary.PreviewRemovalAsync(vVersion.VersionId, User)).Refusal?.Code);
        await RefusedAsync(StudioErrorCode.InUse, () => vLibrary.ConfirmRemovalAsync(vPreview.PreviewId, User));
        Assert.All(vVersion.Parts, aPart => Assert.True(File.Exists(aPart.LocalPath)));

        // It may be fetching the same file: a second fetch would bring the same bytes twice.
        File.Delete(vVersion.Parts[0].LocalPath!);
        var vAsked = objHub.Requests.Count;
        await RefusedAsync(StudioErrorCode.InUse, () => vLibrary.StartGetAsync(vVersion.VersionId, User));
        Assert.Equal(vAsked, objHub.Requests.Count);
        vBusy = [];
        await vLibrary.StartGetAsync(vVersion.VersionId, User);
        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLibrary)).State);
    }

    [Fact(DisplayName = "REQ-FN-196 TheOlderTechieRagWorkSaysWhichModelFolderItUsesWhileItWaits")]
    public async Task TheOlderWorkSaysItsFolder()
    {
        var vGate = new ComfyRunGate();
        await vGate.WaitAsync(CancellationToken.None);
        ITechieRagMedia vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, aModelRoot: Path.Combine(strRoot, "older"), aHeavy: vGate);
        Assert.Empty(vMedia.FoldersInUse());
        var vJob = vMedia.StartPicture(new TechieRagPicture("a kite", Path.Combine(strRoot, "kite.png")), "a kite");
        Assert.Equal([vMedia.ModelFolder(TechieRagModel.Picture)], vMedia.FoldersInUse());
        vMedia.Cancel(vJob);
        await UntilAsync(() => Task.FromResult(vMedia.Get(vJob)!.IsOver));
        Assert.Empty(vMedia.FoldersInUse());
        vGate.Release();
    }

    [Fact(DisplayName = "REQ-FN-196 AFileBehindAFolderLinkOrWithAnotherProgramsNameIsNeverRemoved")]
    public async Task LinksAreProtected()
    {
        var vLibrary = Library();
        var vKite = await GetAsync(vLibrary, "tiny/kite");
        var vWeights = vKite.Parts.Single(aPart => aPart.Role == "transformer").LocalPath!;

        // Another program has the same file under a name of its own: nothing would come free, and it is not ours alone.
        var vOther = Path.Combine(strRoot, "home", "other-program", "w.safetensors");
        ModelFileFacts.LinkOrCopy(vWeights, vOther);
        var vPreview = await vLibrary.PreviewRemovalAsync(vKite.VersionId, User);
        Assert.DoesNotContain(vPreview.Removes, aPart => aPart.LocalPath == vWeights);
        Assert.Equal(20_000 + 10, vPreview.BytesFreed);
        File.Delete(vOther);

        // The folder was moved to another place and a link put where it was.
        var vFolder = Path.GetDirectoryName(Path.GetDirectoryName(vWeights))!;
        var vMoved = Path.Combine(strRoot, "home", "moved");
        Directory.Move(vFolder, vMoved);
        Directory.CreateSymbolicLink(vFolder, vMoved);
        Assert.Equal(StudioModelReadiness.Verified, (await vLibrary.GetVersionAsync(vKite.VersionId)).Readiness);
        Assert.NotNull((await vLibrary.PreviewRemovalAsync(vKite.VersionId, User)).Refusal);
        Assert.Equal(3, Directory.GetFiles(vMoved, "*", SearchOption.AllDirectories).Length);
    }

    [Fact(DisplayName = "REQ-FN-196 AFileAnotherWholeVersionListsAtTheSamePlaceStaysAlsoWhenItsListNamesItDifferently")]
    public async Task TheSamePlaceIsShared()
    {
        var vFrames = Hosted("tiny-frames", "media/tiny", ("frames.safetensors", "transformer/model.safetensors", objWeights), ("encoder.safetensors", "text_encoder/model.safetensors", objShared));
        var vTalking = Tiny("tiny-talking", ("talking.safetensors", objOther, null), ("encoder.safetensors", objShared, "enc")) with { Folder = "media/tiny" };
        vTalking = vTalking with { Files = [.. vTalking.Files.Select(aFile => aFile with { Sha256 = null })] };
        var vLibrary = Library(aContributor: new Given(vFrames, vTalking));
        var vVersion = await FetchedAsync(vLibrary, "tiny-frames");

        // The other version is only in the list: what it names there does not hold these files.
        Assert.Equal(2, (await vLibrary.PreviewRemovalAsync(vVersion.VersionId, User)).Removes.Count);
        Write(Path.Combine(strRoot, "root", "media", "tiny", "talking.safetensors"), objOther);
        var vPreview = await vLibrary.PreviewRemovalAsync(vVersion.VersionId, User);
        Assert.Equal(["frames.safetensors"], vPreview.Removes.Select(aPart => aPart.FileName));
        Assert.Equal(["encoder.safetensors"], vPreview.Keeps.Select(aPart => aPart.FileName));
    }

    [Fact(DisplayName = "REQ-FN-196 APartAnotherProgramBeganIsNotRemovedAndIsNotFilledWhileItIsBeingWritten")]
    public async Task ForeignParts()
    {
        var vLibrary = Library(aContributor: new Given(Hosted("tiny-own", "media/tiny-own", ("a.safetensors", "transformer/model.safetensors", objWeights))));
        var vPart = Path.Combine(strRoot, "root", "media", "tiny-own", "a.safetensors.part");
        Write(vPart, objWeights[..10_000]);
        var vVersion = (await vLibrary.GetCatalogueAsync()).Versions.Single(aVersion => aVersion.ModelId == "tiny-own");
        Assert.Equal((StudioModelReadiness.Incomplete, Large - 10_000L), (vVersion.Readiness, vVersion.BytesLeft));
        Assert.NotNull((await vLibrary.PreviewRemovalAsync(vVersion.VersionId, User)).Refusal);

        using (new FileStream(vPart, FileMode.Append, FileAccess.Write, FileShare.Read))
        {
            await vLibrary.StartGetAsync(vVersion.VersionId, User);
            var vHeld = await EndAsync(vLibrary);
            Assert.Equal((StudioTransferState.Failed, StudioErrorCode.InUse), (vHeld.State, vHeld.Error!.Code));
            Assert.False(objHub.Sent.ContainsKey("transformer/model.safetensors"));
        }

        await vLibrary.StartGetAsync(vVersion.VersionId, User);
        Assert.Equal((StudioTransferState.Completed, Large - 10_000L), await EndAsync(vLibrary) is var vDone ? (vDone.State, vDone.BytesFetched) : default);

        Assert.Equal(objWeights[..10_000], File.ReadAllBytes(vPart));

        // One that is longer than the file, or a link, is not a beginning of it. It is left as it is, and the file comes whole.
        File.Delete(vPart[..^5]);
        Write(vPart, TinyHub.Bytes(8, Large + 5));
        await vLibrary.StartGetAsync(vVersion.VersionId, User);
        Assert.Equal((StudioTransferState.Completed, (long)Large), await EndAsync(vLibrary) is var vWhole ? (vWhole.State, vWhole.BytesFetched) : default);
        Assert.Equal(Large + 5, new FileInfo(vPart).Length);
        File.Delete(vPart[..^5]);
        File.Delete(vPart);
        var vElsewhere = Path.Combine(strRoot, "home", "diary.txt");
        Write(vElsewhere, "mine"u8.ToArray());
        File.CreateSymbolicLink(vPart, vElsewhere);
        await vLibrary.StartGetAsync(vVersion.VersionId, User);
        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLibrary)).State);
        Assert.Equal("mine", File.ReadAllText(vElsewhere));
    }

    private (LocalModelLibrary Library, string Folder, string Part, byte[] Theirs) WithForeignPart(byte[] aTheirs)
    {
        var vLibrary = Library(aContributor: new Given(Hosted("tiny-own", "media/tiny-own", ("a.safetensors", "transformer/model.safetensors", objWeights))));
        var vFolder = Path.Combine(strRoot, "root", "media", "tiny-own");
        Write(Path.Combine(vFolder, "a.safetensors.part"), aTheirs);
        return (vLibrary, vFolder, Path.Combine(vFolder, "a.safetensors.part"), aTheirs);
    }

    private static async Task<string> TinyOwnAsync(LocalModelLibrary aLibrary) => (await aLibrary.GetCatalogueAsync()).Versions.Single(aVersion => aVersion.ModelId == "tiny-own").VersionId;

    [Fact(DisplayName = "REQ-FN-196 AnotherProgramsHalfFileIsOnlyReadAlsoWhenAWholeCopyIsFoundAfterAStop")]
    public async Task ForeignPartsStayWhenAWholeCopyIsFound()
    {
        var (vLibrary, vFolder, vPart, vTheirs) = WithForeignPart(objWeights[..10_000]);
        var vId = await TinyOwnAsync(vLibrary);
        objHub.PauseMilliseconds = 40;
        var vGet = await vLibrary.StartGetAsync(vId, User);
        await UntilAsync(async () => (await vLibrary.GetTransfersAsync()).Single().BytesFetched > 0);
        await vLibrary.CancelGetAsync(vGet.TransferId, User);
        objHub.PauseMilliseconds = 0;
        await UntilAsync(async () => (await vLibrary.GetTransfersAsync()).Single().State == StudioTransferState.Cancelled);
        Assert.Equal(vTheirs, File.ReadAllBytes(vPart));

        // Another model brought the same file whole, so nothing more is fetched, and only what TrStudio made itself goes.
        await GetAsync(vLibrary, "tiny/kite");
        var vAsked = objHub.Requests.Count;
        await vLibrary.ResumeGetAsync(vGet.TransferId, User);

        await UntilAsync(async () => (await vLibrary.GetTransfersAsync()).Single(aTransfer => aTransfer.TransferId == vGet.TransferId).State == StudioTransferState.Completed);
        Assert.Equal(vAsked, objHub.Requests.Count);
        Assert.Equal(objWeights, File.ReadAllBytes(Path.Combine(vFolder, "a.safetensors")));
        Assert.Equal(vTheirs, File.ReadAllBytes(vPart));
        Assert.Equal(["a.safetensors", "a.safetensors.part"], Directory.GetFiles(vFolder).Select(Path.GetFileName).Order());
    }

    [Fact(DisplayName = "REQ-FN-196 AnotherProgramsWrongBeginningIsOnlyReadAlsoAfterRemoveAndUndoAndTheNextGetDoesWithoutIt")]
    public async Task AWrongForeignBeginningStays()
    {
        var (vLibrary, vFolder, vPart, vTheirs) = WithForeignPart(TinyHub.Bytes(77, 10_000));
        var vId = await TinyOwnAsync(vLibrary);
        objHub.PauseMilliseconds = 40;
        var vGet = await vLibrary.StartGetAsync(vId, User);
        await UntilAsync(async () => (await vLibrary.GetTransfersAsync()).Single().BytesFetched > 0);
        await vLibrary.CancelGetAsync(vGet.TransferId, User);
        objHub.PauseMilliseconds = 0;
        await UntilAsync(async () => (await vLibrary.GetTransfersAsync()).Single().State == StudioTransferState.Cancelled);

        var vPreview = await vLibrary.PreviewRemovalAsync(vId, User);
        Assert.Null(vPreview.Refusal);
        var vRemoval = await vLibrary.ConfirmRemovalAsync(vPreview.PreviewId, User);
        Assert.Equal(vTheirs, File.ReadAllBytes(vPart));
        await vLibrary.UndoRemovalAsync(vRemoval.RemovalId, User);

        await vLibrary.StartGetAsync(vId, User);
        Assert.Equal(StudioErrorCode.BytesChanged, (await EndAsync(vLibrary)).Error?.Code);
        Assert.Equal(vTheirs, File.ReadAllBytes(vPart));
        Assert.Equal(["a.safetensors.part"], Directory.GetFiles(vFolder).Select(Path.GetFileName));

        // It was no beginning of this file, so it is not taken a second time.
        await vLibrary.StartGetAsync(vId, User);
        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLibrary)).State);
        Assert.Equal(objWeights, File.ReadAllBytes(Path.Combine(vFolder, "a.safetensors")));
        Assert.Equal(vTheirs, File.ReadAllBytes(vPart));
    }

    [Theory(DisplayName = "REQ-FN-196 NothingIsWrittenBehindAFolderLinkAlsoWhenTheFileIsOnThisMacAlready")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NothingIsWrittenBehindAFolderLink(bool aIsHere)
    {
        var (vLibrary, vFolder, _, _) = WithForeignPart([1]);
        var vId = await TinyOwnAsync(vLibrary);
        Directory.Delete(vFolder, true);
        var vElsewhere = Directory.CreateDirectory(Path.Combine(strRoot, "other")).FullName;
        Directory.CreateSymbolicLink(vFolder, vElsewhere);
        if (aIsHere)
        {
            await GetAsync(vLibrary, "tiny/kite");
        }

        var vGet = await vLibrary.StartGetAsync(vId, User);

        StudioModelTransfer vEnd = vGet;
        await UntilAsync(async () => (vEnd = (await vLibrary.GetTransfersAsync()).Single(aTransfer => aTransfer.TransferId == vGet.TransferId)).State is StudioTransferState.Failed or StudioTransferState.Completed);
        Assert.Equal(StudioErrorCode.PermissionDenied, vEnd.Error?.Code);
        Assert.Empty(Directory.EnumerateFileSystemEntries(vElsewhere));
    }

    [Theory(DisplayName = "REQ-FN-196 AHalfFileTrStudioBeganGoesOnFromItsByteAndOneThatIsTooLongIsBegunAgain")]
    [InlineData(10_000, false)]
    [InlineData(10_000, true)]
    [InlineData(Large + 5, false)]
    [InlineData(Large + 5, true)]
    public async Task OurOwnPartGoesOn(int aLength, bool aHasNumber)
    {
        var (_, vFolder, vPart, _) = WithForeignPart(aLength < Large ? objWeights[..aLength] : TinyHub.Bytes(8, aLength));
        Directory.CreateDirectory(Path.Combine(strRoot, "state"));
        var vState = new LocalModelState(Path.Combine(strRoot, "state"));
        vState.Change(aNotes => aNotes.Files[vPart] = new LocalFileNote(0, 0, string.Empty, true, aHasNumber ? ModelFileFacts.DiskId(vPart) : string.Empty));
        var vLibrary = Library(aContributor: new Given(Hosted("tiny-own", "media/tiny-own", ("a.safetensors", "transformer/model.safetensors", objWeights))));

        await vLibrary.StartGetAsync(await TinyOwnAsync(vLibrary), User);

        Assert.Equal((StudioTransferState.Completed, aLength < Large ? Large - (long)aLength : Large), await EndAsync(vLibrary) is var vDone ? (vDone.State, vDone.BytesFetched) : default);
        Assert.Equal(["a.safetensors"], Directory.GetFiles(vFolder).Select(Path.GetFileName));
    }

    private void ChangeNotes(Action<LocalModelNotes> aChange) => new LocalModelState(Path.Combine(strRoot, "state")).Change(aChange);

    [Theory(DisplayName = "REQ-FN-196 AHalfFileThatWasReplacedWhileTrStudioWasClosedIsLeftAndANewOneIsBegunBesideIt")]
    [InlineData(5_000)]
    [InlineData(Large + 5)]
    public async Task AReplacedHalfFileIsNotOurs(int aLength)
    {
        var (vLibrary, vFolder, vPart, _) = WithForeignPart([1]);
        File.Delete(vPart);
        var vId = await TinyOwnAsync(vLibrary);
        objHub.PauseMilliseconds = 40;
        var vGet = await vLibrary.StartGetAsync(vId, User);
        await UntilAsync(async () => (await vLibrary.GetTransfersAsync()).Single().BytesFetched > 0);
        await vLibrary.CancelGetAsync(vGet.TransferId, User);
        objHub.PauseMilliseconds = 0;
        await UntilAsync(async () => (await vLibrary.GetTransfersAsync()).Single().State == StudioTransferState.Cancelled);
        var vOwn = await UntilFreeAsync(Path.Combine(strRoot, "root", ".techierag", "staging"));

        var vOther = TinyHub.Bytes(78, aLength);
        File.Delete(vOwn);
        Write(vOwn, vOther);
        var vAgain = Library(aContributor: new Given(Hosted("tiny-own", "media/tiny-own", ("a.safetensors", "transformer/model.safetensors", objWeights))));
        await vAgain.ResumeGetAsync(vGet.TransferId, User);

        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vAgain)).State);
        Assert.Equal(vOther, File.ReadAllBytes(vOwn));
        Assert.Equal(objWeights, File.ReadAllBytes(Path.Combine(vFolder, "a.safetensors")));
        Assert.Equal(["a.safetensors"], Directory.GetFiles(vFolder).Select(Path.GetFileName));
    }

    private static async Task<string> UntilFreeAsync(string aFolder)
    {
        var vOwn = Directory.GetFiles(aFolder, "*", SearchOption.AllDirectories).Single();
        await UntilAsync(() =>
        {
            try
            {
                using var vFree = new FileStream(vOwn, FileMode.Open, FileAccess.Read, FileShare.None);
                return Task.FromResult(true);
            }
            catch (IOException)
            {
                return Task.FromResult(false);
            }
        });
        return vOwn;
    }

    [Fact(DisplayName = "REQ-FN-196 AnotherFileOfTheSameSizeAndDateIsNotTrStudiosAndRemoveLeavesIt")]
    public async Task AReplacedWholeFileIsNotOurs()
    {
        var (vLibrary, vFolder, vPart, _) = WithForeignPart([1]);
        File.Delete(vPart);
        var vVersion = await FetchedAsync(vLibrary, "tiny-own");
        var vFile = Path.Combine(vFolder, "a.safetensors");
        var vDate = File.GetLastWriteTimeUtc(vFile);
        var vOther = TinyHub.Bytes(79, Large);
        File.Delete(vFile);
        Write(vFile, vOther);
        File.SetLastWriteTimeUtc(vFile, vDate);

        var vAgain = Library(aContributor: new Given(Hosted("tiny-own", "media/tiny-own", ("a.safetensors", "transformer/model.safetensors", objWeights))));
        Assert.NotEqual(StudioModelReadiness.Verified, (await vAgain.GetVersionAsync(vVersion.VersionId)).Readiness);
        Assert.Empty((await vAgain.PreviewRemovalAsync(vVersion.VersionId, User)).Removes);
        await vAgain.StartCheckAsync(vVersion.VersionId, User);
        await EndAsync(vAgain);
        Assert.Empty((await vAgain.PreviewRemovalAsync(vVersion.VersionId, User)).Removes);
        await vAgain.StartGetAsync(vVersion.VersionId, User);
        Assert.Equal(StudioErrorCode.InUse, (await EndAsync(vAgain)).Error?.Code);
        Assert.Equal(vOther, File.ReadAllBytes(vFile));
    }

    [Fact(DisplayName = "REQ-FN-196 AFileThatTookThePlaceWhileTheCheckWaitedIsNotTrStudiosAndGetLeavesIt")]
    public async Task AFileExchangedWhileTheCheckWaits()
    {
        var (vLibrary, vFolder, vPart, _) = WithForeignPart([1]);
        File.Delete(vPart);
        var vVersion = await FetchedAsync(vLibrary, "tiny-own");
        var vFile = Path.Combine(vFolder, "a.safetensors");
        var vKite = await FoundAsync(vLibrary, "tiny/kite");
        objHub.PauseMilliseconds = 40;
        var vSlow = await vLibrary.StartGetAsync(vKite.VersionId, User);
        var vCheck = await vLibrary.StartCheckAsync(vVersion.VersionId, User);
        var vOther = TinyHub.Bytes(80, Large);
        File.Delete(vFile);
        Write(vFile, vOther);
        objHub.PauseMilliseconds = 0;
        await vLibrary.CancelGetAsync(vSlow.TransferId, User);

        StudioModelTransfer vEnd = vCheck;
        await UntilAsync(async () => (vEnd = (await vLibrary.GetTransfersAsync()).Single(aTransfer => aTransfer.TransferId == vCheck.TransferId)).State is StudioTransferState.Failed or StudioTransferState.Completed);
        Assert.Equal(StudioErrorCode.BytesChanged, vEnd.Error?.Code);
        Assert.Empty((await vLibrary.PreviewRemovalAsync(vVersion.VersionId, User)).Removes);
        var vGet = await vLibrary.StartGetAsync(vVersion.VersionId, User);
        await UntilAsync(async () => (vEnd = (await vLibrary.GetTransfersAsync()).Single(aTransfer => aTransfer.TransferId == vGet.TransferId)).State is StudioTransferState.Failed or StudioTransferState.Completed);
        Assert.Equal(StudioErrorCode.InUse, vEnd.Error?.Code);
        Assert.Equal(vOther, File.ReadAllBytes(vFile));
    }

    [Fact(DisplayName = "REQ-FN-196 WhatAnEarlierTrStudioFetchedStaysItsOwnAndIsKnownByItsNumberAfterTheNextCheck")]
    public async Task OlderNotesCount()
    {
        var (vLibrary, vFolder, vPart, _) = WithForeignPart([1]);
        File.Delete(vPart);
        var vVersion = await FetchedAsync(vLibrary, "tiny-own");
        var vFile = Path.Combine(vFolder, "a.safetensors");
        ChangeNotes(aNotes => aNotes.Files[vFile] = aNotes.Files[vFile] with { DiskId = string.Empty });

        var vAgain = Library(aContributor: new Given(Hosted("tiny-own", "media/tiny-own", ("a.safetensors", "transformer/model.safetensors", objWeights))));
        Assert.Single((await vAgain.PreviewRemovalAsync(vVersion.VersionId, User)).Removes);
        await vAgain.StartCheckAsync(vVersion.VersionId, User);
        await EndAsync(vAgain);
        Assert.Equal(ModelFileFacts.DiskId(vFile), new LocalModelState(Path.Combine(strRoot, "state")).Read(aNotes => aNotes.Files[vFile].DiskId));

        // The number of the disk, which an earlier TrStudio kept too, can be another one after the Mac was restarted; Undo still finds its file.
        var vRemoval = await vAgain.ConfirmRemovalAsync((await vAgain.PreviewRemovalAsync(vVersion.VersionId, User)).PreviewId, User);
        ChangeNotes(aNotes => aNotes.Removals[0] = aNotes.Removals[0] with { Files = [.. aNotes.Removals[0].Files.Select(aFile => aFile with { DiskId = "99:" + aFile.DiskId.Split(':')[^1] })] });
        var vRestarted = Library(aContributor: new Given(Hosted("tiny-own", "media/tiny-own", ("a.safetensors", "transformer/model.safetensors", objWeights))));
        await vRestarted.UndoRemovalAsync(vRemoval.RemovalId, User);
        Assert.Equal(objWeights, File.ReadAllBytes(vFile));
    }

    [Fact(DisplayName = "REQ-FN-196 NoByteComesTwiceAfterAHalfVersionWasRemovedOrWhenARemovedFileIsWantedByAnother")]
    public async Task RemovedBytesAreUsedAgain()
    {
        var vLibrary = Library();
        objHub.BreakAfter = 10_240;
        await vLibrary.StartGetAsync((await FoundAsync(vLibrary, "tiny/kite")).VersionId, User);
        var vHalf = await EndAsync(vLibrary);
        Assert.Equal(StudioTransferState.Failed, vHalf.State);
        await RemoveAsync(vLibrary, vHalf.VersionId);
        Assert.Equal(0, (await vLibrary.GetCatalogueAsync()).DiskBytes);
        await vLibrary.StartGetAsync(vHalf.VersionId, User);
        var vKite = await EndAsync(vLibrary);
        Assert.Equal((StudioTransferState.Completed, Large + 20_000 + 10L), (vKite.State, vHalf.BytesFetched + vKite.BytesFetched));

        // The kite is removed and can still be undone; the boat wants the same encoder.
        var vRemoval = await RemoveAsync(vLibrary, vKite.VersionId);
        var vBoat = await GetAsync(vLibrary, "tiny/boat");
        Assert.Equal(20_000, objHub.Sent["text_encoder/model.safetensors"]);
        Assert.Equal(StudioModelReadiness.Verified, (await vLibrary.UndoRemovalAsync(vRemoval.RemovalId, User)).Readiness);
        Assert.Equal(StudioModelReadiness.Verified, (await vLibrary.GetVersionAsync(vBoat.VersionId)).Readiness);
    }

    [Fact(DisplayName = "REQ-FN-196 AHalfFetchedModelOfOneFileGoesOnFromItsByteAfterItWasRemoved")]
    public async Task AHalfFileIsUsedAgain()
    {
        var vLibrary = Library(aContributor: new Given(Hosted("tiny-own", "media/tiny-own", ("a.safetensors", "transformer/model.safetensors", objWeights))));
        objHub.BreakAfter = 10_240;
        await vLibrary.StartGetAsync((await vLibrary.GetCatalogueAsync()).Versions.Single(aVersion => aVersion.ModelId == "tiny-own").VersionId, User);
        var vHalf = await EndAsync(vLibrary);
        Assert.Equal((StudioTransferState.Failed, 10_240L), (vHalf.State, vHalf.BytesFetched));
        await RemoveAsync(vLibrary, vHalf.VersionId);
        Assert.Empty(await vLibrary.GetTransfersAsync());
        await vLibrary.StartGetAsync(vHalf.VersionId, User);
        Assert.Equal((StudioTransferState.Completed, Large - 10_240L), await EndAsync(vLibrary) is var vDone ? (vDone.State, vDone.BytesFetched) : default);
        await RemoveAsync(vLibrary, vHalf.VersionId);
    }

    [Fact(DisplayName = "REQ-FN-196 ADownloadWhoseNoteCannotBeWrittenIsNotLeftWaitingForEver")]
    public async Task ANoteThatCannotBeWritten()
    {
        var vLibrary = Library();
        var vVersion = await FoundAsync(vLibrary, "tiny/kite");
        var vNotes = Path.Combine(strRoot, "state");
        Assert.False(Directory.Exists(vNotes));
        File.WriteAllText(vNotes, "in the way");
        Assert.NotNull(await Record.ExceptionAsync(() => vLibrary.StartGetAsync(vVersion.VersionId, User)));
        Assert.Empty(await vLibrary.GetTransfersAsync());
        File.Delete(vNotes);
        await vLibrary.StartGetAsync(vVersion.VersionId, User);
        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLibrary)).State);
    }

    [Fact(DisplayName = "REQ-FN-196 AFileTwoVersionsSharedGoesWithTheLastOfThemAndAStoppedDownloadStillHoldsIt")]
    public async Task TheLastOneTakesTheSharedFile()
    {
        var vLibrary = Library();
        var vKite = await GetAsync(vLibrary, "tiny/kite");
        objHub.BreakAfter = 10_240;
        await vLibrary.StartGetAsync((await FoundAsync(vLibrary, "tiny/boat")).VersionId, User);
        var vHalf = await EndAsync(vLibrary);
        Assert.Equal(StudioTransferState.Failed, vHalf.State);
        Assert.Equal(["text_encoder/model.safetensors"], (await vLibrary.PreviewRemovalAsync(vKite.VersionId, User)).Keeps.Select(aPart => aPart.FileName));
        await vLibrary.ResumeGetAsync(vHalf.TransferId, User);
        var vBoat = await EndAsync(vLibrary);
        Assert.Equal(StudioTransferState.Completed, vBoat.State);

        await RemoveAsync(vLibrary, vKite.VersionId);
        Assert.Equal(StudioModelReadiness.Verified, (await vLibrary.GetVersionAsync(vBoat.VersionId)).Readiness);
        var vPreview = await vLibrary.PreviewRemovalAsync(vBoat.VersionId, User);
        Assert.Equal((3, 0, 30_000 + 20_000 + 10L), (vPreview.Removes.Count, vPreview.Keeps.Count, vPreview.BytesFreed));
        var vRemoval = await vLibrary.ConfirmRemovalAsync(vPreview.PreviewId, User);
        Assert.Equal(0, (await vLibrary.GetCatalogueAsync()).DiskBytes);
        Assert.Equal(StudioModelReadiness.Verified, (await vLibrary.UndoRemovalAsync(vRemoval.RemovalId, User)).Readiness);
    }

    [Fact(DisplayName = "REQ-FN-196 ACopyFromAnotherDiskIsPutInPlaceOnlyWhenItIsWholeAndOnlyWhenThereIsRoom")]
    public void CopiesAreWholeOrNotThere()
    {
        var vFrom = Path.Combine(strRoot, "other-disk", "a.safetensors");
        var vTo = Path.Combine(strRoot, "root", "a.safetensors");
        Write(vFrom, objWeights);
        Assert.Throws<InvalidOperationException>(() => ModelFileFacts.LinkOrCopy(vFrom, vTo, () => throw new InvalidOperationException("no room"), false));
        Assert.False(File.Exists(vTo));

        // A file with any other name is somebody's and is never written over.
        Write(vTo + ".trstudio-copy", "mine"u8.ToArray());
        ModelFileFacts.LinkOrCopy(vFrom, vTo, null, false);
        Assert.Equal(objWeights, File.ReadAllBytes(vTo));
        Assert.Equal("mine", File.ReadAllText(vTo + ".trstudio-copy"));
        Assert.Equal(2, Directory.GetFiles(Path.GetDirectoryName(vTo)!).Length);
    }

    [Fact(DisplayName = "REQ-FN-196 APreviewThatRefusedCannotBeConfirmedLater")]
    public async Task ARefusedPreview()
    {
        var vUse = new InUse();
        var vLibrary = Library(aUse: vUse);
        var vKite = await GetAsync(vLibrary, "tiny/kite");
        vUse.Version = vKite.VersionId;
        var vPreview = await vLibrary.PreviewRemovalAsync(vKite.VersionId, User);
        Assert.Equal((StudioErrorCode.InUse, 0), (vPreview.Refusal!.Code, vPreview.Removes.Count));
        vUse.Version = null;
        await RefusedAsync(StudioErrorCode.InUse, () => vLibrary.ConfirmRemovalAsync(vPreview.PreviewId, User));
        Assert.All(vKite.Parts, aPart => Assert.True(File.Exists(aPart.LocalPath)));
    }

    private static async Task RefusedAsync(StudioErrorCode aCode, Func<Task> aWork) => Assert.Equal(aCode, (await Assert.ThrowsAsync<StudioContractException>(aWork)).Error.Code);

    private static async Task<StudioModelRemoval> RemoveAsync(LocalModelLibrary aLibrary, string aVersionId)
    {
        var vPreview = await aLibrary.PreviewRemovalAsync(aVersionId, User);
        Assert.Null(vPreview.Refusal);
        return await aLibrary.ConfirmRemovalAsync(vPreview.PreviewId, User);
    }

    private static async Task<StudioModelVersion> FetchedAsync(LocalModelLibrary aLibrary, string aModel)
    {
        await aLibrary.StartGetAsync((await aLibrary.GetCatalogueAsync()).Versions.Single(aVersion => aVersion.ModelId == aModel).VersionId, User);
        var vEnd = await EndAsync(aLibrary);
        Assert.True(vEnd.State == StudioTransferState.Completed, vEnd.Line);
        return await aLibrary.GetVersionAsync(vEnd.VersionId);
    }

    /// <summary>A version of an app's own list whose files come from the tiny hub.</summary>
    private LocalModelDefinition Hosted(string aModel, string aFolder, params (string Name, string AtHub, byte[] Bytes)[] aFiles) => new()
    {
        ModelId = aModel, ModelName = aModel, VersionName = "Tiny", Kind = StudioModelKind.Video, Engine = "tiny-engine", Format = "safetensors", Folder = aFolder, SourceRevision = TinyHub.Revision,
        Files = [.. aFiles.Select(aFile => new LocalModelFile
        {
            Role = "transformer", FileName = aFile.Name, SizeBytes = aFile.Bytes.Length, Sha256 = TinyHub.Sha(aFile.Bytes), SourceRevision = TinyHub.Revision,
            SourceAddress = $"{objHub.Address}/tiny/kite/resolve/{TinyHub.Revision}/{aFile.AtHub}",
        })],
    };
}
