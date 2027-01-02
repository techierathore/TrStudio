using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>The four repairs of the check of 1 Jan 2027, 02:05: Undo that is never lost, a careful way back, checking without a download, and voice models.</summary>
public sealed partial class LocalModelLibraryTests
{
    [Fact(DisplayName = "REQ-FN-196 ARemovalIsListedForItsUserAfterARestartUntilItIsUndoneOrItsTimeIsOver")]
    public async Task RemovalsAreListed()
    {
        var vLibrary = Library();
        var (vKite, vBoat) = (await GetAsync(vLibrary, "tiny/kite"), await GetAsync(vLibrary, "tiny/boat"));
        var vFirst = await RemoveAsync(vLibrary, vKite.VersionId);
        var vSecond = await RemoveAsync(vLibrary, vBoat.VersionId);
        var vClock = new Clock();
        var vAfter = Library(aHubless: true, aClock: vClock);
        Assert.Equal([vSecond.RemovalId, vFirst.RemovalId], (await vAfter.GetRemovalsAsync(User)).Select(aRemoval => aRemoval.RemovalId));
        Assert.Empty(await vAfter.GetRemovalsAsync("somebody-else"));
        Assert.Equal(StudioModelReadiness.Verified, (await vAfter.UndoRemovalAsync(vSecond.RemovalId, User)).Readiness);
        Assert.Equal(vFirst.RemovalId, Assert.Single(await vAfter.GetRemovalsAsync(User)).RemovalId);
        vClock.Ahead = TimeSpan.FromDays(30);
        Assert.Empty(await vAfter.GetRemovalsAsync(User));
    }

    [Fact(DisplayName = "REQ-FN-196 UndoBringsBackAllFilesOrNoneAndCanBePressedAgain")]
    public async Task UndoIsWhole()
    {
        var vLibrary = Library();
        var vKite = await GetAsync(vLibrary, "tiny/kite");
        var vPaths = vKite.Parts.Select(aPart => aPart.LocalPath!).ToArray();
        var vRemoval = await RemoveAsync(vLibrary, vKite.VersionId);

        // A file stands where the folder of the second one was, so only the first could go back.
        var vRoot = Path.Combine(strRoot, "root");
        var vFolder = vPaths.Select(aPath => Path.GetDirectoryName(aPath)!).Distinct().MaxBy(aPath => aPath.Length)!;
        Assert.NotEqual(vFolder, Path.GetDirectoryName(vPaths.MinBy(aPath => aPath.Length)));
        Directory.Delete(vFolder);
        File.WriteAllText(vFolder, "mine");
        await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.UndoRemovalAsync(vRemoval.RemovalId, User));
        Assert.All(vPaths, aPath => Assert.False(File.Exists(aPath)));
        Assert.Equal(3, Directory.GetFiles(Path.Combine(vRoot, "trstudio", ".removed"), "*", SearchOption.AllDirectories).Length);
        Assert.Equal("mine", File.ReadAllText(vFolder));
        Assert.Single(await vLibrary.GetRemovalsAsync(User));

        File.Delete(vFolder);
        Assert.Equal(StudioModelReadiness.Verified, (await vLibrary.UndoRemovalAsync(vRemoval.RemovalId, User)).Readiness);
    }

    [Fact(DisplayName = "REQ-FN-196 UndoAndTheEndOfTheUndoTimeDoNotFollowLinksAndDoNotTouchOtherFiles")]
    public async Task TheWayBackIsChecked()
    {
        var vClock = new Clock();
        var vLibrary = Library(aClock: vClock);
        var vKite = await GetAsync(vLibrary, "tiny/kite");
        var vWeights = vKite.Parts.Single(aPart => aPart.Role == "transformer").LocalPath!;
        var vRemoval = await RemoveAsync(vLibrary, vKite.VersionId);
        var vWaits = Directory.GetFiles(Path.Combine(strRoot, "root", "trstudio", ".removed"), "*", SearchOption.AllDirectories).Single(aFile => aFile.EndsWith("transformer/model.safetensors", StringComparison.Ordinal));

        // The folder is a link to somewhere else now: nothing is put there.
        var vFolder = Path.GetDirectoryName(vWeights)!;
        var vElsewhere = Directory.CreateDirectory(Path.Combine(strRoot, "home", "elsewhere")).FullName;
        Directory.Delete(vFolder);
        Directory.CreateSymbolicLink(vFolder, vElsewhere);
        await RefusedAsync(StudioErrorCode.PermissionDenied, () => vLibrary.UndoRemovalAsync(vRemoval.RemovalId, User));
        Assert.Empty(Directory.GetFileSystemEntries(vElsewhere));
        Assert.True(File.Exists(vWaits));
        Directory.Delete(vFolder);

        // Another file stands in the place of the one that waits, of the same size and date: it is not brought back as ours.
        var (vDate, vKept) = (File.GetLastWriteTimeUtc(vWaits), vWaits + ".kept");
        File.Move(vWaits, vKept);
        File.WriteAllBytes(vWaits, new byte[Large]);
        File.SetLastWriteTimeUtc(vWaits, vDate);
        await RefusedAsync(StudioErrorCode.BytesChanged, () => vLibrary.UndoRemovalAsync(vRemoval.RemovalId, User));
        Assert.False(File.Exists(vWeights));

        // The undo time ends: that other file stays, and so does everything behind a link.
        var vLinked = Path.Combine(strRoot, "home", "foreign");
        var vWaiting = Path.Combine(strRoot, "root", "trstudio", ".removed", vRemoval.RemovalId.ToString("N"));
        vClock.Ahead = TimeSpan.FromDays(30);
        Directory.Move(vWaiting, vLinked);
        Directory.CreateSymbolicLink(vWaiting, vLinked);
        var vBefore = Snapshot(vLinked);
        await vLibrary.GetCatalogueAsync();
        Assert.Equal(vBefore, Snapshot(vLinked));
        Directory.Delete(vWaiting);
        Directory.Move(vLinked, vWaiting);
        await vLibrary.GetCatalogueAsync();
        Assert.Equal([Path.GetFileName(vWaits), Path.GetFileName(vKept)], Directory.GetFiles(vWaiting, "*", SearchOption.AllDirectories).Select(aFile => Path.GetFileName(aFile)).Order().ToArray());
    }

    [Theory(DisplayName = "REQ-FN-196 NothingIsRemovedWhenALinkStandsWhereTheFilesWouldWaitForUndo")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheWayOutIsCheckedToo(bool aIsWholeFolder)
    {
        var vLibrary = Library();
        var vKite = await GetAsync(vLibrary, "tiny/kite");
        var vPaths = vKite.Parts.Select(aPart => aPart.LocalPath!).ToArray();
        var vPreview = await vLibrary.PreviewRemovalAsync(vKite.VersionId, User);
        var vElsewhere = Directory.CreateDirectory(Path.Combine(strRoot, "home", "elsewhere")).FullName;
        var vRemoved = Path.Combine(strRoot, "root", "trstudio", ".removed");
        var vLink = aIsWholeFolder ? vRemoved : Path.Combine(vRemoved, vPreview.PreviewId.ToString("N"));
        Directory.CreateDirectory(Path.GetDirectoryName(vLink)!);
        Directory.CreateSymbolicLink(vLink, vElsewhere);

        await RefusedAsync(StudioErrorCode.PermissionDenied, () => vLibrary.ConfirmRemovalAsync(vPreview.PreviewId, User));
        Assert.All(vPaths, aPath => Assert.True(File.Exists(aPath)));
        Assert.Empty(Directory.GetFileSystemEntries(vElsewhere));
        Assert.Empty(await vLibrary.GetRemovalsAsync(User));

        // Without the link the same preview goes, and comes back.
        Directory.Delete(vLink);
        var vRemoval = await vLibrary.ConfirmRemovalAsync(vPreview.PreviewId, User);
        Assert.All(vPaths, aPath => Assert.False(File.Exists(aPath)));
        Assert.Equal(StudioModelReadiness.Verified, (await vLibrary.UndoRemovalAsync(vRemoval.RemovalId, User)).Readiness);
    }

    [Fact(DisplayName = "REQ-FN-196 CheckFilesWorksWithoutANetworkAndRefusesAMissingFileUntilSomebodyPressesGet")]
    public async Task CheckingFetchesNothing()
    {
        var (vHead, vBody) = (Safetensors(3_000), Safetensors(5_000));
        var vPlane = Tiny("plane", ("a.safetensors", vHead, null), ("b.safetensors", vBody, null)) is var vMade
            ? vMade with { Files = [.. vMade.Files.Select(aFile => aFile with { SourceAddress = $"{objHub.Address}/tiny/kite/resolve/{TinyHub.Revision}/{aFile.FileName}" })] } : null!;
        var vFolder = Path.Combine(strRoot, "root", vPlane.Folder);
        Write(Path.Combine(vFolder, "a.safetensors"), vHead);
        var vLibrary = Library(aContributor: new Given(vPlane));
        await RefusedAsync(StudioErrorCode.ModelNotReady, () => vLibrary.StartCheckAsync(vPlane.VersionId, User));

        Write(Path.Combine(vFolder, "b.safetensors"), vBody);
        Assert.Equal(StudioModelReadiness.Unknown, (await vLibrary.GetVersionAsync(vPlane.VersionId)).Readiness);
        await vLibrary.StartCheckAsync(vPlane.VersionId, User);
        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLibrary)).State);
        Assert.Equal((StudioModelReadiness.Verified, StudioModelKeeper.Linked), (await vLibrary.GetVersionAsync(vPlane.VersionId)) is var vWhole ? (vWhole.Readiness, vWhole.Keeper) : default);

        // A file with other bytes of the same size is named and left as it is.
        var vOther = vBody.ToArray();
        vOther[^1] ^= 1;
        Write(Path.Combine(vFolder, "b.safetensors"), vOther);
        File.SetLastWriteTimeUtc(Path.Combine(vFolder, "b.safetensors"), DateTime.UtcNow.AddMinutes(1));
        await vLibrary.StartCheckAsync(vPlane.VersionId, User);
        var vFailed = await EndAsync(vLibrary);
        Assert.Equal((StudioTransferState.Failed, StudioErrorCode.BytesChanged), (vFailed.State, vFailed.Error!.Code));
        Assert.Equal(vOther, File.ReadAllBytes(Path.Combine(vFolder, "b.safetensors")));

        // Going on with a check is a check again, never a download.
        File.Delete(Path.Combine(vFolder, "b.safetensors"));
        await RefusedAsync(StudioErrorCode.ModelNotReady, () => vLibrary.ResumeGetAsync(vFailed.TransferId, User));
        Assert.Empty(objHub.Requests);
    }

    [Theory(DisplayName = "REQ-FN-196 TheOlderPicturesAndShotsNeverStartADownloadAMissingFileIsRefusedUntilGet")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OlderWorkFetchesNothing(bool aIsShot)
    {
        using var vStop = new CancellationTokenSource();
        var vRoot = Path.Combine(strRoot, "older");
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, aModelRoot: vRoot, aHeavy: new ComfyRunGate());
        async Task<TechieRagStatus> MakeAsync()
        {
            Write(Path.Combine(strRoot, "p.png"), TinyMedia.Png(32, 32));
            return aIsShot ? await vMedia.MakeShotAsync(new TechieRagShot("she waves", [Path.Combine(strRoot, "p.png")], [], Path.Combine(strRoot, "s.mp4"), 5, 480, 864), "a shot", null, vStop.Token)
                : await vMedia.MakePictureAsync(new TechieRagPicture("a kite", Path.Combine(strRoot, "k.png")), "a picture", null, vStop.Token);
        }

        var vMissing = await MakeAsync();
        Assert.Equal("failed", vMissing.State);
        Assert.Contains("Press Download in Model Library", vMissing.Line, StringComparison.Ordinal);

        // Files that are there but not whole are not completed by the way either. (They are only long on paper and take no room.)
        var vFolder = vMedia.ModelFolder(aIsShot ? TechieRagModel.TalkingShot : TechieRagModel.Picture);
        foreach (var vFile in LocalModelCatalogue.GetDefinitions("https://huggingface.co").First(aOne => aOne.ModelId == (aIsShot ? "minimax-h3" : "sd-turbo")).Files.Where(aFile => aFile.SizeBytes > 4_000_000_000))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(vFolder, vFile.FileName))!);
            await using var vLong = File.Create(Path.Combine(vFolder, vFile.FileName));
            vLong.SetLength(vFile.SizeBytes!.Value - 1);
        }

        var vHalf = await MakeAsync();
        Assert.Equal("failed", vHalf.State);
        Assert.Contains("Press Download in Model Library", vHalf.Line, StringComparison.Ordinal);
        Assert.NotNull(vMedia.CheckOnDisk(aIsShot ? TechieRagModel.TalkingShot : TechieRagModel.Picture));
    }

    [Fact(DisplayName = "REQ-UI-215 TheAppsOwnVoiceFindsItsThreeModelsWithTheirEnginesExactFilesAndWork")]
    public async Task VoiceModels()
    {
        var vAll = (await Library(aHubless: true, aClaims: LocalVoiceModels.Claims).GetCatalogueAsync()).Versions;
        foreach (var (vEngine, vTask, vKind, vSample) in new[]
        {
            ("parler", GenerationTaskType.TextToSpeech, StudioModelKind.SpeechOut, false), ("chatterbox", GenerationTaskType.TextToSpeech, StudioModelKind.SpeechOut, true),
            ("faster-whisper", GenerationTaskType.SpeechToText, StudioModelKind.SpeechIn, false),
        })
        {
            var vVersion = Assert.Single(vAll, aVersion => aVersion.Engine == vEngine);
            Assert.Equal((vKind, StudioModelReadiness.Available), (vVersion.Kind, vVersion.Readiness));
            var vWork = Assert.Single(vVersion.Tasks);
            Assert.Equal((vTask, vSample), (vWork.Task, vWork.Inputs.Any(aInput => aInput is { Role: StudioReferenceRole.VoiceSample, Maximum: > 0 })));
            Assert.All(vVersion.Parts, aPart => Assert.True(aPart is { Sha256.Length: 64, SourceRevision.Length: 40, SizeBytes: > 0 } && aPart.SourceAddress!.Contains($"/resolve/{aPart.SourceRevision}/", StringComparison.Ordinal), aPart.FileName));
        }

        // The voice that speaks needs its second tokenizer in a folder of its own beside the model.
        Assert.Contains(vAll.Single(aVersion => aVersion.Engine == "parler").Parts, aPart => aPart.FileName.StartsWith("description-tokenizer/", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "REQ-UI-215 AVoiceModelInTheSharedFolderIsVerifiedInPlaceAndPiecesFromTwoFoldersArePutTogetherWithoutADownload")]
    public async Task VoiceModelsInPlace()
    {
        // The older voice keeps its models as a cache does: one folder for the model, another one for the second tokenizer.
        byte[] vBody = Safetensors(9_000), vConfig = "{\"model\":1}"u8.ToArray(), vWords = "{\"words\":2}"u8.ToArray(), vHeard = TinyHub.Bytes(5, 7_000);
        var vCache = Path.Combine(strRoot, "root", "voice-cache");
        Write(Path.Combine(vCache, "speaks", "model.safetensors"), vBody);
        Write(Path.Combine(vCache, "speaks", "config.json"), vConfig);
        Write(Path.Combine(vCache, "words", "tokenizer.json"), vWords);
        Write(Path.Combine(vCache, "hears", "model.bin"), vHeard);
        LocalModelFile File_(string aName, byte[] aBytes, string aRole) => new() { Role = aRole, FileName = aName, SizeBytes = aBytes.Length, Sha256 = TinyHub.Sha(aBytes), SourceAddress = $"{objHub.Address}/tiny/voice/resolve/{TinyHub.Revision}/{aName}" };
        var vSpeaks = Tiny("speaks") with { Engine = "parler", Kind = StudioModelKind.SpeechOut, Files = [File_("config.json", vConfig, "configuration"), File_("model.safetensors", vBody, "weights"), File_("description-tokenizer/tokenizer.json", vWords, "tokenizer")] };
        var vHears = Tiny("hears") with { Engine = "faster-whisper", Kind = StudioModelKind.SpeechIn, Files = [File_("model.bin", vHeard, "weights")] };
        var vLibrary = Library(aContributor: new Given(vSpeaks, vHears), aClaims: LocalVoiceModels.Claims);
        var vBefore = Snapshot(vCache);

        await vLibrary.StartCheckAsync(vHears.VersionId, User);
        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLibrary)).State);
        var vHearing = await vLibrary.GetVersionAsync(vHears.VersionId);
        Assert.Equal((StudioModelReadiness.Verified, StudioModelKeeper.Linked, GenerationTaskType.SpeechToText), (vHearing.Readiness, vHearing.Keeper, vHearing.Tasks.Single().Task));
        Assert.StartsWith(vCache, vHearing.Parts[0].LocalPath, StringComparison.Ordinal);

        await vLibrary.StartGetAsync(vSpeaks.VersionId, User);
        var vEnd = await EndAsync(vLibrary);
        Assert.True(vEnd.State == StudioTransferState.Completed, vEnd.Line);
        var vSpeaking = await vLibrary.GetVersionAsync(vSpeaks.VersionId);
        Assert.Equal((StudioModelReadiness.Verified, 0L), (vSpeaking.Readiness, vSpeaking.BytesLeft));
        Assert.Single(vSpeaking.Parts.Select(aPart => aPart.LocalPath![..^(aPart.FileName.Length + 1)]).Distinct());
        Assert.Empty(objHub.Requests);
        Assert.Equal(vBefore, Snapshot(vCache));
    }

    [Theory(DisplayName = "REQ-UI-215 AFileOutsideTheSharedFolderIsUsedForNothingAlsoWhenAnEarlierVersionCheckedIt")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OutsideIsOutside(bool aIsOutside)
    {
        var vBytes = TinyHub.Bytes(5, 7_000);
        var vPath = Path.Combine(strRoot, aIsOutside ? "home" : "root", "voice-cache", "hears", "model.bin");
        Write(vPath, vBytes);
        var vAlso = Tiny("hears-also") with
        {
            Engine = "faster-whisper", Kind = StudioModelKind.SpeechIn,
            Files = [new() { Role = "weights", FileName = "other-name.bin", SizeBytes = vBytes.Length, Sha256 = TinyHub.Sha(vBytes), SourceAddress = $"{objHub.Address}/tiny/voice/resolve/main/hears-also.bin" }],
        };
        var vFacts = new FileInfo(vPath);
        new LocalModelState(Path.Combine(strRoot, "state")).Change(aNotes => aNotes.Files[vPath] = new LocalFileNote(vFacts.Length, vFacts.LastWriteTimeUtc.Ticks, TinyHub.Sha(vBytes), false, ModelFileFacts.DiskId(vPath)));
        var vLibrary = Library(aContributor: new Given(vAlso), aClaims: LocalVoiceModels.Claims);

        // Its source has nothing to give, so only the remembered file could make the version whole.
        await vLibrary.StartGetAsync(vAlso.VersionId, User);
        Assert.Equal(aIsOutside ? StudioTransferState.Failed : StudioTransferState.Completed, (await EndAsync(vLibrary)).State);
        Assert.Equal(aIsOutside, (await vLibrary.GetVersionAsync(vAlso.VersionId)).Readiness != StudioModelReadiness.Verified);
    }

    [Fact(DisplayName = "REQ-FN-196 AnOlderPictureIsMadeFromTheOneCheckedFileWithoutTheKeyAndWithoutTheNetwork")]
    public async Task OlderPictureFromHere()
    {
        using var vStop = new CancellationTokenSource();
        var vUsed = string.Empty;
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, aModelRoot: Path.Combine(strRoot, "older"), aHeavy: new ComfyRunGate(), aDraw: (aModel, _, aWidth, aHeight, _, _, aOutput, _) =>
        {
            vUsed = aModel;
            File.WriteAllBytes(aOutput, TinyMedia.Png(aWidth, aHeight));
            return (0, string.Empty);
        });
        var vFile = Path.Combine(vMedia.ModelFolder(TechieRagModel.Picture), "sd_turbo.safetensors");
        Directory.CreateDirectory(Path.GetDirectoryName(vFile)!);
        await using (var vLong = File.Create(vFile))
        {
            vLong.SetLength(5_214_561_328);
        }

        var vMade = await vMedia.MakePictureAsync(new TechieRagPicture("a kite", Path.Combine(strRoot, "k.png"), 64, 64), "a picture", null, vStop.Token);
        Assert.Equal(("done", vFile), (vMade.State, vUsed));
        Assert.True(File.Exists(vMade.FilePath));

        // Allowed when its turn came and taken back while the engine drew: the picture is not used and its file is gone (REQ-FN-192).
        var vTimes = 0;
        var vLate = Path.Combine(strRoot, "late.png");
        vUsed = string.Empty;
        var vRefused = await vMedia.MakePictureAsync(new TechieRagPicture("a kite", vLate, 64, 64) { Refuses = _ => Task.FromResult(++vTimes < 2 ? null : "The agreement was taken back, so nothing was made.") }, "a picture", null, vStop.Token);
        Assert.Equal(("failed", "The agreement was taken back, so the result was not kept.", null, 2), (vRefused.State, vRefused.Line, vRefused.FilePath, vTimes));
        Assert.Equal((vFile, false), (vUsed, File.Exists(vLate)));
    }

    [Fact(DisplayName = "REQ-FN-196 TheDigestsOfAVersionThatIsHereAreReadFromTheListAndCheckedWhereTheFilesAre")]
    public async Task DigestsOfFilesThatAreHere()
    {
        var vKite = await GetAsync(Library(), "tiny/kite");
        var vMine = Path.Combine(strRoot, "root2", "mine", "kite");
        foreach (var vPart in vKite.Parts)
        {
            Write(Path.Combine(vMine, vPart.FileName), File.ReadAllBytes(vPart.LocalPath!));
        }

        var vUnsaid = Tiny("mykite") with { Files = [.. vKite.Parts.Select(aPart => new LocalModelFile { Role = aPart.Role, FileName = aPart.FileName, SizeBytes = aPart.SizeBytes, SourceAddress = aPart.SourceAddress, SourceRevision = aPart.SourceRevision })] };
        var vOther = new LocalModelLibrary(new LocalModelOptions { ModelRoot = Path.Combine(strRoot, "root2"), StateFolder = Path.Combine(strRoot, "state2"), HuggingFace = objHub.Address, Civitai = objHub.Address },
            () => new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }), [new Claim("tiny-engine")], [new Given(vUnsaid)]);
        var (vBefore, vAsked) = (Snapshot(vMine), objHub.Requests.Count);
        await RefusedAsync(StudioErrorCode.InvalidRequest, () => vOther.StartCheckAsync(vUnsaid.VersionId, User));
        Assert.Equal(vAsked, objHub.Requests.Count);
        await vOther.StartGetAsync(vUnsaid.VersionId, User);
        var vEnd = await EndAsync(vOther);
        Assert.True(vEnd.State == StudioTransferState.Completed, vEnd.Line);
        var vChecked = await vOther.GetVersionAsync(vEnd.VersionId);
        Assert.Equal((StudioModelReadiness.Verified, StudioModelKeeper.Linked), (vChecked.Readiness, vChecked.Keeper));
        Assert.DoesNotContain(objHub.Requests.Skip(vAsked), aRequest => aRequest.Contains("/resolve/", StringComparison.Ordinal));
        Assert.Equal(vBefore, Snapshot(vMine));
        Assert.False(Directory.Exists(Path.Combine(strRoot, "root2", "trstudio")));
    }
}
