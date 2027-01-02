using System.Security.Cryptography;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Tests.Unit.Chat;
using TrStudio.Tests.Unit.Venice;
using TrStudioUI.Services;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>
/// BRD-381: a text model that only lies in the shared model folder answers in Chat after one yes. No list names it, so it is never called verified; it is only read,
/// nothing is fetched, and the yes counts for exactly the bytes that were read. Tiny made-up files only.
/// </summary>
public sealed class OwnTextModelTests : IDisposable
{
    private const string User = "chat-user";
    private const string Words = "Your own file, not compared with a list";
    private readonly string strRoot = Path.Combine(TestTemp.Root, "own-" + Guid.NewGuid().ToString("N"));
    private readonly string strFolder;
    private readonly string strFile;
    private readonly FakeLocalEngine objEngine = new();
    private readonly TinyHub objHub = new();

    public OwnTextModelTests()
    {
        // As LM Studio keeps them: a folder for who made it, one for the model, and the file that reads pictures beside it.
        strFolder = Path.Combine(strRoot, "root");
        strFile = Path.Combine(strFolder, "some-maker", "Small-Words-GGUF", "Small-Words-Q4_K_M.gguf");
        Directory.CreateDirectory(Path.GetDirectoryName(strFile)!);
        File.WriteAllBytes(strFile, ChatKit.Gguf());
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(strFile)!, "mmproj-Small-Words.gguf"), ChatKit.Gguf(64));
    }

    public void Dispose()
    {
        objHub.Dispose();
        Directory.Delete(strRoot, true);
    }

    [Fact(DisplayName = "REQ-FN-200 ATextModelPutIntoTheSharedFolderAnswersAfterOneYesAndIsNeverCalledVerified")]
    public async Task OneYes()
    {
        var vBefore = Folder();
        var vLibrary = Library();
        var vOwn = await OwnAsync(vLibrary);
        Assert.Equal((StudioModelReadiness.Unknown, true, false), (vOwn.Readiness, vOwn.IsOwnFile, vOwn.IsAccepted));
        Assert.Contains(Words, vOwn.ReadinessLine, StringComparison.Ordinal);
        Assert.False(StudioModelsClient.IsReady(vOwn));

        // Chat shows it and says what is missing: the yes, and where to give it.
        var vShown = await ShownAsync(vLibrary);
        Assert.Equal(StudioErrorCode.ModelNotReady, vShown.Problem?.Code);
        Assert.Contains(Words, vShown.Problem!.Message, StringComparison.Ordinal);
        Assert.Contains("Model Library", vShown.Problem.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<StudioContractException>(() => AnswerAsync(vLibrary, vShown.Choice));
        Assert.Empty(objEngine.Loads);

        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLibrary, await vLibrary.AllowOwnAsync(vOwn.VersionId, User))).State);

        var vYes = await OwnAsync(vLibrary);
        Assert.Equal((vOwn.VersionId, StudioModelReadiness.Unknown, true, true), (vYes.VersionId, vYes.Readiness, vYes.IsOwnFile, vYes.IsAccepted));
        Assert.Contains(Words, vYes.ReadinessLine, StringComparison.Ordinal);
        Assert.DoesNotContain("erified", vYes.ReadinessLine, StringComparison.Ordinal);
        Assert.True(StudioModelsClient.IsReady(vYes));

        // The next start of the app knows the yes, and Chat keeps saying what the file is.
        var vLater = Library();
        vShown = await ShownAsync(vLater);
        Assert.Null(vShown.Problem);
        Assert.Contains(Words, vShown.Note, StringComparison.Ordinal);
        Assert.Equal("From this app", await AnswerAsync(vLater, vShown.Choice));
        Assert.Equal((strFile, Convert.ToHexStringLower(SHA256.HashData(ChatKit.Gguf()))), Assert.Single(objEngine.Loads) is var vLoad ? (vLoad.Files.Place, vLoad.Files.GgufSha256) : default);

        Assert.Empty(objHub.Requests);
        Assert.Equal(vBefore, Folder());
    }

    [Theory(DisplayName = "REQ-FN-200 AYesCountsForTheReadBytesOnly")]
    [InlineData("other bytes")]
    [InlineData("another file with the same date")]
    [InlineData("taken away")]
    public async Task OnlyTheseBytes(string aCase)
    {
        var vLibrary = Library();
        await EndAsync(vLibrary, await vLibrary.AllowOwnAsync((await OwnAsync(vLibrary)).VersionId, User));
        var vChoice = (await ShownAsync(vLibrary)).Choice;
        switch (aCase)
        {
            case "other bytes":
                // The same name and size, so the same version by its list: only its bytes tell it from the one the yes was for.
                File.WriteAllBytes(strFile, ChatKit.Gguf(4096));
                File.SetLastWriteTimeUtc(strFile, DateTime.UtcNow.AddMinutes(5));
                break;
            case "another file with the same date":
                var vDate = File.GetLastWriteTimeUtc(strFile);
                File.WriteAllBytes(strFile + ".new", ChatKit.Gguf(4096));
                File.SetLastWriteTimeUtc(strFile + ".new", vDate);
                File.Move(strFile + ".new", strFile, true);
                break;
            default:
                // Gone from the folder: the chat says so, no other file answers for it, and a copy that is put there later needs a yes of its own.
                File.Move(strFile, strFile + ".away");
                Assert.Contains("not available any more", (await Assert.ThrowsAsync<StudioContractException>(() => AnswerAsync(vLibrary, vChoice))).Error.Message, StringComparison.Ordinal);
                File.Copy(strFile + ".away", strFile);
                break;
        }

        Assert.False((await OwnAsync(vLibrary)).IsAccepted);
        Assert.Contains(Words, (await ShownAsync(vLibrary)).Problem!.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<StudioContractException>(() => AnswerAsync(vLibrary, vChoice));
        Assert.Empty(objEngine.Loads);
    }

    [Fact(DisplayName = "REQ-FN-200 AFileThatIsReplacedWhileTheQuestionWaitsIsNotLoaded")]
    public async Task ReplacedWhileItWaits()
    {
        var vLibrary = Library();
        await EndAsync(vLibrary, await vLibrary.AllowOwnAsync((await OwnAsync(vLibrary)).VersionId, User));
        var vChoice = (await ShownAsync(vLibrary)).Choice;
        var vQueue = new HeavyModelQueue(new ComfyRunGate());
        Task<string> vAnswer;
        await using (await vQueue.EnterAsync(new HeavyModelWork { WorkId = Guid.NewGuid(), UserId = User, ModelVersionId = "other", Label = "Another model" }))
        {
            vAnswer = AnswerAsync(vLibrary, vChoice, vQueue);
            for (var vTry = 0; vQueue.GetEntries(User).Count < 2 && vTry < 400; vTry++)
            {
                await Task.Delay(10);
            }

            File.WriteAllBytes(strFile, ChatKit.Gguf(4096));
            File.SetLastWriteTimeUtc(strFile, DateTime.UtcNow.AddMinutes(5));
        }

        Assert.Contains(Words, (await Assert.ThrowsAsync<StudioContractException>(() => vAnswer)).Error.Message, StringComparison.Ordinal);
        Assert.Empty(objEngine.Loads);
    }

    [Theory(DisplayName = "REQ-FN-200 AYesThatWaitsCountsOnlyForTheFileItWasGivenFor")]
    [InlineData("another file")]
    [InlineData("other bytes in the same file")]
    [InlineData("nothing")]
    public async Task ChangedWhileTheYesWaits(string aCase)
    {
        var vLibrary = Library();
        var vId = (await OwnAsync(vLibrary)).VersionId;

        // A long file is read first, so the yes for the small one waits for its turn.
        var vLong = await LongAsync(vLibrary);
        var vWaiting = await vLibrary.AllowOwnAsync(vId, User);
        Assert.Equal(StudioTransferState.Waiting, (await vLibrary.GetTransfersAsync()).Single(aOne => aOne.TransferId == vWaiting.TransferId).State);
        await ChangeAsync(aCase);
        await vLibrary.CancelGetAsync(vLong.TransferId, User);

        var vEnd = await EndAsync(vLibrary, vWaiting);
        Assert.Equal(aCase == "nothing" ? StudioTransferState.Completed : StudioTransferState.Failed, vEnd.State);
        Assert.Equal(aCase == "nothing", (await OwnAsync(vLibrary)).IsAccepted);
        Assert.True(aCase == "nothing" || vEnd.Line.Contains("Use in Chat", StringComparison.Ordinal), vEnd.Line);
    }

    [Theory(DisplayName = "REQ-FN-200 ResumeDoesNotCarryAYesToAnotherFile")]
    [InlineData("another file", false)]
    [InlineData("other bytes in the same file", true)]
    [InlineData("nothing", true)]
    public async Task ResumedYes(string aCase, bool aIsRestarted)
    {
        var vLibrary = Library();
        var vId = (await OwnAsync(vLibrary)).VersionId;
        var vLong = await LongAsync(vLibrary);
        var vGiven = await vLibrary.AllowOwnAsync(vId, User);
        Assert.Equal(StudioTransferState.Cancelled, (await vLibrary.CancelGetAsync(vGiven.TransferId, User)).State);
        await vLibrary.CancelGetAsync(vLong.TransferId, User);
        await ChangeAsync(aCase);

        var vLater = aIsRestarted ? Library() : vLibrary;
        if (aCase == "nothing")
        {
            Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLater, await vLater.ResumeGetAsync(vGiven.TransferId, User))).State);
        }
        else
        {
            var vRefused = await Assert.ThrowsAsync<StudioContractException>(() => vLater.ResumeGetAsync(vGiven.TransferId, User));
            Assert.Contains("Use in Chat", vRefused.Error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(aCase == "nothing", (await OwnAsync(vLater)).IsAccepted);

        // A new yes is a new question and counts for what is there now.
        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLater, await vLater.AllowOwnAsync(vId, User))).State);
        Assert.True((await OwnAsync(vLater)).IsAccepted);
    }

    /// <summary>Begins to read a file that is long enough to be read until it is stopped; it takes no room.</summary>
    private async Task<StudioModelTransfer> LongAsync(LocalModelLibrary aLibrary)
    {
        var vFile = Path.Combine(strFolder, "some-maker", "Long-Words-GGUF", "Long-Words-Q4_K_M.gguf");
        Directory.CreateDirectory(Path.GetDirectoryName(vFile)!);
        await using (var vLong = File.Create(vFile))
        {
            vLong.Write(ChatKit.Gguf());
            vLong.SetLength(30_000_000_000);
        }

        var vVersion = Assert.Single((await aLibrary.GetCatalogueAsync(StudioModelKind.Text)).Versions, aVersion => aVersion.Parts.Any(aPart => aPart.LocalPath == vFile));
        var vGoing = await aLibrary.AllowOwnAsync(vVersion.VersionId, User);
        for (var vTry = 0; vTry < 400 && (await aLibrary.GetTransfersAsync()).Single(aOne => aOne.TransferId == vGoing.TransferId).State == StudioTransferState.Waiting; vTry++)
        {
            await Task.Delay(10);
        }

        return vGoing;
    }

    private Task ChangeAsync(string aCase)
    {
        switch (aCase)
        {
            case "another file":
                var vDate = File.GetLastWriteTimeUtc(strFile);
                File.WriteAllBytes(strFile + ".new", ChatKit.Gguf(4096));
                File.SetLastWriteTimeUtc(strFile + ".new", vDate);
                File.Move(strFile + ".new", strFile, true);
                break;
            case "other bytes in the same file":
                File.WriteAllBytes(strFile, ChatKit.Gguf(4096));
                File.SetLastWriteTimeUtc(strFile, DateTime.UtcNow.AddMinutes(5));
                break;
            case "taken away":
                File.Move(strFile, strFile + ".away");
                break;
        }

        return Task.CompletedTask;
    }

    [Theory(DisplayName = "REQ-FN-200 WhatChangesWhileTheModelIsLoadedEndsTheQuestionBeforeAWordIsAnswered")]
    [InlineData("taken away")]
    [InlineData("other bytes in the same file")]
    public async Task ChangedWhileItLoads(string aCase)
    {
        var vLibrary = Library();
        await EndAsync(vLibrary, await vLibrary.AllowOwnAsync((await OwnAsync(vLibrary)).VersionId, User));
        var vChoice = (await ShownAsync(vLibrary)).Choice;
        objEngine.WhileItLoads = () => ChangeAsync(aCase);
        await Assert.ThrowsAsync<StudioContractException>(() => AnswerAsync(vLibrary, vChoice));
        Assert.Single(objEngine.Loads);
        Assert.Empty(objEngine.Asked);

        // The file is not held in memory any longer either.
        Assert.Null(objEngine.LoadedVersionId);
    }

    [Theory(DisplayName = "REQ-FN-200 WhatChangesWhileTheChatIsLookedAtForTheLastTimeEndsTheQuestionToo")]
    [InlineData("taken away")]
    [InlineData("other bytes in the same file")]
    public async Task ChangedAtTheLastLook(string aCase)
    {
        var vLibrary = Library();
        await EndAsync(vLibrary, await vLibrary.AllowOwnAsync((await OwnAsync(vLibrary)).VersionId, User));
        var vChoice = (await ShownAsync(vLibrary)).Choice;
        await Assert.ThrowsAsync<StudioContractException>(() => AnswerAsync(vLibrary, vChoice, aCheck: async () =>
        {
            // The last look at the chat is the one after the model was loaded.
            if (objEngine.Loads.Count == 1)
            {
                await ChangeAsync(aCase);
            }
        }));
        Assert.Single(objEngine.Loads);
        Assert.Empty(objEngine.Asked);
        Assert.Null(objEngine.LoadedVersionId);
    }

    [Fact(DisplayName = "REQ-FN-200 AnOnnxModelOfYourOwnIsNotOfferedAndSaysWhy")]
    public async Task OnlyGguf()
    {
        var vFolder = Path.Combine(strFolder, "some-maker", "Small-Words-Onnx");
        Directory.CreateDirectory(vFolder);
        File.WriteAllText(Path.Combine(vFolder, "genai_config.json"), "{\"model\":{\"context_length\":2048}}");
        File.WriteAllBytes(Path.Combine(vFolder, "model.onnx"), new byte[900]);
        var vLibrary = Library();
        var vOnnx = Assert.Single((await vLibrary.GetCatalogueAsync(StudioModelKind.Text)).Versions, aVersion => aVersion.Parts.Any(aPart => aPart.FileName.EndsWith(".onnx", StringComparison.Ordinal)));
        Assert.False(vOnnx.IsOwnFile);
        Assert.Contains(LocalModelLibrary.OnlyGgufWords, vOnnx.ReadinessLine, StringComparison.Ordinal);
        Assert.Equal(StudioErrorCode.InvalidRequest, (await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.AllowOwnAsync(vOnnx.VersionId, User))).Error.Code);
        var vShown = (await Answerer(vLibrary).GetModelsAsync(User, default)).Single(aModel => aModel.Model.Choice.ModelId == vOnnx.VersionId).Model;
        Assert.Contains(LocalModelLibrary.OnlyGgufWords, vShown.Problem!.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-200 AStoppedYesIsNoYesAndGoesOnAsOneAndNeverAsADownload")]
    public async Task Stopped()
    {
        // Long enough to be stopped while it is read.
        await using (var vLong = new FileStream(strFile, FileMode.Open, FileAccess.Write))
        {
            vLong.SetLength(3_000_000_000);
        }

        var vLibrary = Library();
        var vId = (await OwnAsync(vLibrary)).VersionId;
        var vGoing = await vLibrary.AllowOwnAsync(vId, User);
        var vStopped = await vLibrary.CancelGetAsync(vGoing.TransferId, User);
        Assert.Equal(StudioTransferState.Cancelled, vStopped.State);
        Assert.False((await OwnAsync(vLibrary)).IsAccepted);

        var vLater = Library();
        Assert.Equal(StudioTransferState.Completed, (await EndAsync(vLater, await vLater.ResumeGetAsync(vGoing.TransferId, User))).State);
        Assert.True((await OwnAsync(vLater)).IsAccepted);
        Assert.Empty(objHub.Requests);
    }

    [Fact(DisplayName = "REQ-FN-200 AYesIsRefusedWhereAListCanTellAndWhereNothingCanAnswer")]
    public async Task Refused()
    {
        // No engine for text: nothing could be done with the file, so nothing is asked.
        var vWithout = Library(false);
        var vShown = (await vWithout.GetCatalogueAsync(StudioModelKind.Text)).Versions.Single();
        Assert.False(vShown.IsOwnFile);
        Assert.Equal(StudioErrorCode.InvalidRequest, (await Assert.ThrowsAsync<StudioContractException>(() => vWithout.AllowOwnAsync(vShown.VersionId, User))).Error.Code);

        // A version whose list gives the digests is checked against them, never waved through.
        var vLibrary = Library();
        objHub.Add("tiny/words-gguf", "words-q4_k_m.gguf", ChatKit.Gguf());
        var vListed = Assert.Single((await vLibrary.InspectAsync(new() { Address = $"{objHub.Address}/tiny/words-gguf" }, User)).Versions);
        Assert.False(vListed.IsOwnFile);
        Assert.Equal(StudioErrorCode.InvalidRequest, (await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.AllowOwnAsync(vListed.VersionId, User))).Error.Code);
        Assert.Equal(StudioErrorCode.NotFound, (await Assert.ThrowsAsync<StudioContractException>(() => vLibrary.AllowOwnAsync("nothing--0", User))).Error.Code);
    }

    [Theory(DisplayName = "REQ-FN-200 AModelThatWasLookedAtAndLiesInTheSharedFolderIsCheckedThereStaysInTheListAndAnswers")]
    [InlineData(0)]
    [InlineData(4_000)]
    public async Task LookedAt(int aMore)
    {
        // A source gives the digest of a large file and only the git id of a small one.
        byte[] vBytes = [.. ChatKit.Gguf(), .. new byte[aMore]];
        File.WriteAllBytes(strFile, vBytes);
        objHub.Add("some-maker/Small-Words-GGUF", "Small-Words-Q4_K_M.gguf", vBytes);
        var vLibrary = Library();
        var vFound = Assert.Single((await vLibrary.InspectAsync(new() { Address = $"{objHub.Address}/some-maker/Small-Words-GGUF" }, User)).Versions);
        Assert.Equal((StudioModelReadiness.Unknown, StudioModelKeeper.Linked, 0L), (vFound.Readiness, vFound.Keeper, vFound.BytesLeft));
        var vDone = await EndAsync(vLibrary, await vLibrary.StartCheckAsync(vFound.VersionId, User));
        Assert.Equal(StudioTransferState.Completed, vDone.State);

        // The list of the next start has it, verified, and the file is not shown a second time as one that nobody knows.
        var vLater = Library();
        var vText = (await vLater.GetCatalogueAsync(StudioModelKind.Text)).Versions.Where(aVersion => aVersion.Parts.Any(aPart => aPart.LocalPath == strFile)).ToArray();
        Assert.Equal((vDone.VersionId, StudioModelReadiness.Verified, false), Assert.Single(vText) is var vOne ? (vOne.VersionId, vOne.Readiness, vOne.IsOwnFile) : default);
        var vShown = (await Answerer(vLater).GetModelsAsync(User, default)).Single(aModel => aModel.Model.Choice.ModelId == vDone.VersionId).Model;
        Assert.Equal((null, string.Empty), (vShown.Problem, vShown.Note));
        Assert.DoesNotContain(objHub.Requests, aRequest => aRequest.Contains("/resolve/", StringComparison.Ordinal));
    }

    private LocalModelLibrary Library(bool aHasEngine = true) => new(
        new LocalModelOptions
        {
            ModelRoot = Path.Combine(strRoot, "root"), StateFolder = Path.Combine(strRoot, "state"),
            HuggingFace = objHub.Address, Civitai = objHub.Address, UsableBytes = () => 50_000_000_000,
        },
        () => new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }), aHasEngine ? [new ChatTextClaim(objEngine)] : []);

    private LocalModelAnswerer Answerer(LocalModelLibrary aLibrary, HeavyModelQueue? aQueue = null) => new(aLibrary, aQueue ?? new HeavyModelQueue(new ComfyRunGate()), objEngine);

    private async Task<StudioModelVersion> OwnAsync(LocalModelLibrary aLibrary) =>
        Assert.Single((await aLibrary.GetCatalogueAsync(StudioModelKind.Text)).Versions, aVersion => aVersion.Parts.Any(aPart => aPart.LocalPath == strFile));

    private async Task<StudioChatModel> ShownAsync(LocalModelLibrary aLibrary) => Assert.Single(await Answerer(aLibrary).GetModelsAsync(User, default)).Model;

    private async Task<string> AnswerAsync(LocalModelLibrary aLibrary, StudioChatModelChoice aChoice, HeavyModelQueue? aQueue = null, Func<Task>? aCheck = null)
    {
        var vText = string.Empty;
        await foreach (var vPiece in Answerer(aLibrary, aQueue).AnswerAsync(new ChatAsk { Model = aChoice, UserId = User, Label = "A chat", Turns = [new ChatTurn { Role = "user", Text = "Hello" }], CheckAsync = _ => aCheck?.Invoke() ?? Task.CompletedTask }, default))
        {
            vText += vPiece.Text;
        }

        return vText;
    }

    private static async Task<StudioModelTransfer> EndAsync(LocalModelLibrary aLibrary, StudioModelTransfer aGoing)
    {
        for (var vTry = 0; vTry < 2_000; vTry++)
        {
            var vNow = (await aLibrary.GetTransfersAsync()).Single(aOne => aOne.TransferId == aGoing.TransferId);
            if (vNow.State is StudioTransferState.Completed or StudioTransferState.Failed or StudioTransferState.Cancelled)
            {
                return vNow;
            }

            await Task.Delay(15);
        }

        throw new TimeoutException("The file was not read through.");
    }

    /// <summary>Every name, length, date and content of the shared folder.</summary>
    private string[] Folder() =>
        [.. Directory.EnumerateFileSystemEntries(strFolder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(aPath => File.Exists(aPath)
            ? $"{aPath} {new FileInfo(aPath).LastWriteTimeUtc.Ticks} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(aPath)))}" : $"{aPath} {Directory.GetLastWriteTimeUtc(aPath).Ticks}")];
}
