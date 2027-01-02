using System.Text.Json.Nodes;
using NSubstitute;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Models.Contracts;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>REQ-UI-216 (BRD-381): the chosen model answers, nobody else does, and nothing is lost or made up.</summary>
public sealed class ChatServiceTests : IAsyncLifetime
{
    private readonly ChatKit objKit = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await objKit.DisposeAsync();

    [Fact(DisplayName = "REQ-UI-216 LM Studio streams, and the answer is saved with its exact model")]
    public async Task LmStudioStreamsAndSaves()
    {
        var vSession = await objKit.OpenAsync();
        var vEvents = await objKit.SendAsync(vSession.SessionId, "Hello there");

        Assert.Equal("Good morning", ChatKit.TextOf(vEvents));
        Assert.Equal((StudioChatEventKind.Completed, "Good morning", true, 11, 3), (vEvents[^1].Kind, vEvents[^1].Message!.Text, vEvents[^1].Message!.IsWhole, vEvents[^1].InputTokens, vEvents[^1].OutputTokens));
        var vRead = await objKit.Chat.GetSessionAsync(vSession.SessionId, ChatKit.User);
        Assert.Equal(["user", "assistant"], vRead.Messages.Select(aMessage => aMessage.Role));
        Assert.Equal(ChatKit.LmStudio, vRead.Messages[1].Model);
        Assert.Equal("Hello there", vRead.Title);
        Assert.Equal("lm-text", Assert.Single(objKit.Lm.Asked)["model"]!.ToString());
    }

    [Fact(DisplayName = "REQ-UI-216 a model in this app is opened by its exact version and folder, in the shared queue, and LM Studio is not asked")]
    public async Task ThisAppOpensTheExactVersion()
    {
        var vSession = await objKit.OpenAsync(objKit.ThisApp);
        var vEvents = await objKit.SendAsync(vSession.SessionId, "Hello");

        Assert.Equal((StudioChatEventKind.Completed, "From this app"), (vEvents[^1].Kind, vEvents[^1].Message!.Text));
        Assert.Equal((objKit.OnnxVersion.VersionId, new LocalTextFiles(Path.GetDirectoryName(objKit.OnnxVersion.Parts[0].LocalPath)!)), Assert.Single(objKit.Engine.Loads));
        Assert.Equal(objKit.ThisApp, objKit.Engine.Asked[0].Model);
        Assert.Empty(objKit.Lm.Paths);
        Assert.Empty(objKit.Queue.GetEntries(ChatKit.User));
    }

    [Fact(DisplayName = "REQ-UI-216 a GGUF text model is ready, and is opened as its own file with its exact digest, never as an ONNX folder")]
    public async Task AGgufModelAnswers()
    {
        var vPart = objKit.GgufVersion.Parts[0];
        Assert.Null((await objKit.Chat.GetModelsAsync(ChatKit.User)).Single(aModel => aModel.Choice.ModelId == objKit.GgufVersion.VersionId).Problem);
        var vSession = await objKit.OpenAsync(ChatKit.Choice(objKit.GgufVersion));
        var vEvents = await objKit.SendAsync(vSession.SessionId, "Hello");

        Assert.Equal((StudioChatEventKind.Completed, "From this app"), (vEvents[^1].Kind, vEvents[^1].Message!.Text));
        var (vVersionId, vFiles) = Assert.Single(objKit.Engine.Loads);
        Assert.Equal((objKit.GgufVersion.VersionId, vPart.LocalPath, vPart.Sha256), (vVersionId, vFiles.Place, vFiles.GgufSha256));
        Assert.Empty(objKit.Lm.Asked);
    }

    [Theory(DisplayName = "REQ-UI-216 a GGUF model that cannot answer here says why in one line, and nothing is loaded")]
    [InlineData("parts", StudioErrorCode.ModelIncompatible, "in 2 files")]
    [InlineData("cut", StudioErrorCode.ModelNotReady, "not whole")]
    [InlineData("wrong", StudioErrorCode.ModelIncompatible, "not a GGUF model")]
    [InlineData("adapter", StudioErrorCode.ModelIncompatible, "add-on")]
    [InlineData("gone", StudioErrorCode.ModelNotReady, "not there")]
    [InlineData("away", StudioErrorCode.ModelNotReady, "disk Kites 2027 is not connected")]
    [InlineData("unchecked", StudioErrorCode.ModelNotReady, "not been checked")]
    [InlineData("large", StudioErrorCode.NotEnoughMemory, "more memory")]
    public async Task AGgufThatCannotAnswer(string aCase, StudioErrorCode aCode, string aWords)
    {
        var vVersion = objKit.GgufVersion;
        var vPart = vVersion.Parts[0];
        switch (aCase)
        {
            case "parts":
                vVersion = vVersion with { Parts = [vPart with { FileName = "text-00001-of-00002.gguf" }, vPart with { PartId = "two", FileName = "text-00002-of-00002.gguf" }] };
                break;
            case "cut":
                await File.WriteAllBytesAsync(vPart.LocalPath!, ChatKit.Gguf()[..^9]);
                break;
            case "wrong" or "adapter":
                var vBytes = aCase == "wrong" ? "This is a web page, not a model."u8.ToArray() : ChatKit.Gguf(aType: "adapter");
                await File.WriteAllBytesAsync(vPart.LocalPath!, vBytes);
                vVersion = vVersion with { Parts = [vPart with { SizeBytes = vBytes.Length }] };
                break;
            case "gone":
                File.Delete(vPart.LocalPath!);
                break;
            case "away":
                vVersion = vVersion with { Parts = [vPart with { LocalPath = "/Volumes/Kites 2027/models/text.gguf" }], Readiness = StudioModelReadiness.Incomplete, ReadinessLine = "1 of 1 file missing." };
                break;
            case "unchecked":
                vVersion = vVersion with { Parts = [vPart with { Sha256 = null }] };
                break;
            default:
                vVersion = vVersion with { MemoryFit = new StudioMemoryFit(StudioFit.TooLarge, 1000, 10, "Too large.") };
                break;
        }

        objKit.Library.Changed[vVersion.VersionId] = vVersion;
        Assert.Contains(aWords, (await objKit.Chat.GetModelsAsync(ChatKit.User)).Single(aModel => aModel.Choice.ModelId == vVersion.VersionId).Problem!.Message, StringComparison.Ordinal);
        var vSession = await objKit.OpenAsync(ChatKit.Choice(vVersion));
        var vLast = (await objKit.SendAsync(vSession.SessionId, "Hello"))[^1];
        Assert.Equal((StudioChatEventKind.Failed, aCode), (vLast.Kind, vLast.Error!.Code));
        Assert.Contains(aWords, vLast.Error.Message, StringComparison.Ordinal);
        Assert.Empty(objKit.Engine.Loads);
        Assert.Empty(objKit.Lm.Asked);
    }

    [Theory(DisplayName = "REQ-UI-216 the Models page can ask which versions Chat opens: a GGUF of one file and an ONNX folder, nothing else")]
    [InlineData(true, StudioModelKind.Text, "gguf", "small-q4.gguf")]
    [InlineData(true, StudioModelKind.Text, "gguf", "small-q4.gguf", "mmproj-small.gguf")]
    [InlineData(false, StudioModelKind.Text, "gguf", "small-00001-of-00002.gguf", "small-00002-of-00002.gguf")]
    [InlineData(false, StudioModelKind.Picture, "gguf", "painter-q4.gguf")]
    [InlineData(true, StudioModelKind.Text, "onnx", "cpu/model.onnx", "cpu/genai_config.json")]
    [InlineData(false, StudioModelKind.Text, "onnx", "model.onnx")]
    [InlineData(false, StudioModelKind.Text, "safetensors", "model.safetensors", "genai_config.json")]
    public void WhatChatOpens(bool aOpens, StudioModelKind aKind, string aFormat, params string[] aFiles) =>
        Assert.Equal(aOpens, LocalModelAnswerer.CanOpen(new StudioModelVersion { Kind = aKind, Format = aFormat, Parts = aFiles.Select(aFile => new StudioModelPart { FileName = aFile }).ToArray() }));

    [Fact(DisplayName = "REQ-UI-216 a GGUF model with a picture reader beside it answers as a text model")]
    public async Task AProjectorIsLeftOut()
    {
        var vPart = objKit.GgufVersion.Parts[0];
        objKit.Library.Changed[objKit.GgufVersion.VersionId] = objKit.GgufVersion with { Parts = [vPart, vPart with { PartId = "eyes", Role = "projector", FileName = "mmproj-text.gguf" }] };
        var vSession = await objKit.OpenAsync(ChatKit.Choice(objKit.GgufVersion));
        Assert.Equal(StudioChatEventKind.Completed, (await objKit.SendAsync(vSession.SessionId, "Hello"))[^1].Kind);
        Assert.Equal(vPart.LocalPath, Assert.Single(objKit.Engine.Loads).Files.Place);
    }

    [Fact(DisplayName = "REQ-UI-216 a GGUF goes to the engine as the exact file with the SHA-256 it must have, on whatever disk it is; an ONNX model goes as a folder")]
    public async Task AGgufGoesWithItsDigest()
    {
        var vPart = objKit.GgufVersion.Parts[0];
        foreach (var vVersion in new[] { objKit.GgufVersion, objKit.OnnxVersion })
        {
            await objKit.SendAsync((await objKit.OpenAsync(ChatKit.Choice(vVersion))).SessionId, "Hello");
        }

        Assert.Equal([new LocalTextFiles(vPart.LocalPath!, vPart.Sha256), new LocalTextFiles(Path.GetDirectoryName(objKit.OnnxVersion.Parts[0].LocalPath)!)], objKit.Engine.Loads.Select(aLoad => aLoad.Files));
    }

    [Theory(DisplayName = "REQ-UI-216 the version is read again when its turn comes: what changed while it waited counts")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheVersionIsReadAgainAfterTheWait(bool aMoved)
    {
        var vVersion = objKit.OnnxVersion;
        var vSession = await objKit.OpenAsync(objKit.ThisApp);
        Task<List<StudioChatEvent>> vAnswer;
        await using (await objKit.Queue.EnterAsync(new HeavyModelWork { WorkId = Guid.NewGuid(), UserId = "somebody-else", ModelVersionId = "a-picture-model" }))
        {
            vAnswer = objKit.SendAsync(vSession.SessionId, "Hello");
            await WaitsAsync();
            var vNew = Directory.CreateDirectory(Path.Combine(objKit.Folder, "moved")).FullName;
            objKit.Library.Changed[vVersion.VersionId] = aMoved
                ? vVersion with { Parts = vVersion.Parts.Select(aPart => { File.Copy(aPart.LocalPath!, Path.Combine(vNew, aPart.FileName)); return aPart with { LocalPath = Path.Combine(vNew, aPart.FileName) }; }).ToArray() }
                : vVersion with { Readiness = StudioModelReadiness.Incomplete, ReadinessLine = "A file of it was taken away." };
        }

        var vLast = (await vAnswer)[^1];
        if (aMoved)
        {
            Assert.Equal(StudioChatEventKind.Completed, vLast.Kind);
            Assert.Equal(Path.Combine(objKit.Folder, "moved"), Assert.Single(objKit.Engine.Loads).Files.Place);
            return;
        }

        Assert.Equal((StudioChatEventKind.Failed, StudioErrorCode.ModelNotReady, "A file of it was taken away."), (vLast.Kind, vLast.Error!.Code, vLast.Error.Message));
        Assert.Empty(objKit.Engine.Loads);
    }

    /// <summary>The pretended LM Studio is no reason for a test to fail: a port that is still taken for a moment is waited for (1 Jan 2027).</summary>
    [Fact(DisplayName = "REQ-UI-216 the pretended LM Studio waits for a port that is still taken")]
    public async Task ThePretendedServiceWaitsForItsPort()
    {
        var vFirst = new FakeLmStudio();
        var vSecond = Task.Run(() => new FakeLmStudio(vFirst.Port));
        await Task.Delay(300);
        Assert.False(vSecond.IsCompleted);
        await vFirst.DisposeAsync();
        await using var vCame = await vSecond.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(vFirst.Port, vCame.Port);
    }

    [Fact(DisplayName = "REQ-UI-216 LM Studio that is not running gives one clear line, nobody else answers, and Retry answers the same message")]
    public async Task LmStudioAwayThenRetry()
    {
        var vPort = FakeLmStudio.FreePort();
        await using var vKit = new ChatKit(aLmAddress: $"http://127.0.0.1:{vPort}");
        var vSession = await vKit.OpenAsync();
        var vFailed = await vKit.SendAsync(vSession.SessionId, "Hello");

        Assert.Equal((StudioChatEventKind.Failed, StudioErrorCode.ProviderUnreachable, true), (vFailed[^1].Kind, vFailed[^1].Error!.Code, vFailed[^1].Error!.CanRetry));
        Assert.Contains("LM Studio", vFailed[^1].Error!.Message, StringComparison.Ordinal);
        Assert.Empty(vKit.Engine.Loads);
        await vKit.Prompt.DidNotReceiveWithAnyArgs().CompleteAsync(null!, null!);

        await using var vStarted = new FakeLmStudio(vPort);
        var vAsked = Assert.Single((await vKit.Chat.GetSessionAsync(vSession.SessionId, ChatKit.User)).Messages);
        var vAgain = await vKit.SendAsync(vSession.SessionId, string.Empty, aRequest => aRequest.RetryMessageId = vAsked.MessageId);
        Assert.Equal((StudioChatEventKind.Completed, "Good morning"), (vAgain[^1].Kind, vAgain[^1].Message!.Text));
        Assert.Equal(2, (await vKit.Chat.GetSessionAsync(vSession.SessionId, ChatKit.User)).Messages.Count);
    }

    [Theory(DisplayName = "REQ-UI-216 an answer from another model than the chosen one is refused and not kept")]
    [InlineData("some-other-model")]
    [InlineData("lm-text@q8")]
    [InlineData("lm-text-large")]
    [InlineData("lm-text:q8")]
    [InlineData("lm-text:2")]
    [InlineData("q4")]
    [InlineData("Q4")]
    [InlineData("@q4")]
    [InlineData("")]
    [InlineData("lm-text", true)]
    public async Task AnotherModelIsRefused(string aName, bool aLate = false)
    {
        (objKit.Lm.AnswersAs, objKit.Lm.NamesLate) = (aName, aLate);
        var vSession = await objKit.OpenAsync();
        var vEvents = await objKit.SendAsync(vSession.SessionId, "Hello");

        Assert.Equal((StudioChatEventKind.Failed, StudioErrorCode.ModelIncompatible), (vEvents[^1].Kind, vEvents[^1].Error!.Code));
        Assert.Equal(string.Empty, ChatKit.TextOf(vEvents));
        Assert.Single((await objKit.Chat.GetSessionAsync(vSession.SessionId, ChatKit.User)).Messages);
    }

    [Fact(DisplayName = "REQ-FN-202 a tool that is asked for by an answer without a model name is not shown and not run")]
    public async Task AToolWithoutAModelNameIsRefused()
    {
        objKit.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4", aTools: true)];
        (objKit.Lm.AnswersAs, objKit.Lm.Says) = (string.Empty, _ => [FakeLmStudio.Tool("c1", "search-chats", "{}")]);
        await objKit.Chat.SaveToolsAsync(new ChatToolSettings { TurnedOn = ["search-chats"] }, ChatKit.User);
        var vEvents = await objKit.SendAsync((await objKit.OpenAsync()).SessionId, "Hello", aRequest => aRequest.AllowedTools = ["search-chats"]);
        Assert.Equal((StudioChatEventKind.Failed, StudioErrorCode.ModelIncompatible), (vEvents[^1].Kind, vEvents[^1].Error!.Code));
        Assert.DoesNotContain(vEvents, aEvent => aEvent.Kind == StudioChatEventKind.ToolAsked);
    }

    [Theory(DisplayName = "REQ-UI-216 LM Studio may name the chosen model by its exact variant")]
    [InlineData("lm-text@q4")]
    [InlineData("lm-text@Q4")]
    public async Task TheSameModelUnderItsOtherNames(string aName)
    {
        objKit.Lm.AnswersAs = aName;
        var vSession = await objKit.OpenAsync();
        Assert.Equal("Good morning", (await objKit.SendAsync(vSession.SessionId, "Hello"))[^1].Message!.Text);
    }

    [Theory(DisplayName = "REQ-UI-216 LM Studio may give the variant with the name in front of it; another model's variant is refused")]
    [InlineData("lm-text@q4", true)]
    [InlineData("lm-other@q4", false)]
    public async Task TheVariantCarriesTheName(string aName, bool aIsTaken)
    {
        objKit.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "lm-text@q4")];
        objKit.Lm.AnswersAs = aName;
        var vSession = await objKit.OpenAsync(new StudioChatModelChoice { Provider = StudioChatProvider.LmStudio, ModelId = "lm-text", Revision = "lm-text@q4", Format = "gguf" });
        Assert.Equal(aIsTaken ? StudioChatEventKind.Completed : StudioChatEventKind.Failed, (await objKit.SendAsync(vSession.SessionId, "Hello"))[^1].Kind);
    }

    [Theory(DisplayName = "REQ-UI-216 a model that is now another revision or format, or is gone, is not used")]
    [InlineData("lm-text", "mlx", "q4")]
    [InlineData("lm-text", "gguf", "q8")]
    [InlineData("lm-other", "gguf", "q4")]
    public async Task AChangedModelIsNotUsed(string aKey, string aFormat, string aRevision)
    {
        var vSession = await objKit.OpenAsync();
        objKit.Lm.Models = [FakeLmStudio.Model(aKey, aFormat, aRevision)];
        var vEvents = await objKit.SendAsync(vSession.SessionId, "Hello");

        Assert.Equal(StudioChatEventKind.Failed, vEvents[^1].Kind);
        Assert.Contains(vEvents[^1].Error!.Code, new[] { StudioErrorCode.ModelIncompatible, StudioErrorCode.ModelNotReady });
        Assert.Empty(objKit.Lm.Asked);
    }

    [Theory(DisplayName = "REQ-UI-216 LM Studio's model is looked at again when the turn comes: another version, or none, is not asked")]
    [InlineData("lm-text", "q8", StudioErrorCode.ModelIncompatible)]
    [InlineData("lm-other", "q4", StudioErrorCode.ModelNotReady)]
    public async Task LmStudioIsLookedAtAgainAfterTheWait(string aKey, string aRevision, StudioErrorCode aCode)
    {
        var vSession = await objKit.OpenAsync();
        Task<List<StudioChatEvent>> vAnswer;
        await using (await objKit.Queue.EnterAsync(new HeavyModelWork { UserId = "somebody-else", ModelVersionId = "a-picture-model" }))
        {
            vAnswer = objKit.SendAsync(vSession.SessionId, "Hello");
            await WaitsAsync();
            objKit.Lm.Models = [FakeLmStudio.Model(aKey, "gguf", aRevision)];
        }

        var vLast = (await vAnswer)[^1];
        Assert.Equal((StudioChatEventKind.Failed, aCode), (vLast.Kind, vLast.Error?.Code));
        Assert.Empty(objKit.Lm.Asked);
        Assert.Empty(objKit.Queue.GetEntries(ChatKit.User));
    }

    [Fact(DisplayName = "REQ-UI-216 a stream that breaks off keeps what was written, marked as not whole, and Retry keeps both")]
    public async Task ABrokenStreamKeepsWhatWasWritten()
    {
        objKit.Lm.BreaksAfter = 1;
        var vSession = await objKit.OpenAsync();
        var vBroken = await objKit.SendAsync(vSession.SessionId, "Hello");
        Assert.Equal((StudioChatEventKind.Failed, StudioErrorCode.ProviderUnreachable, true), (vBroken[^1].Kind, vBroken[^1].Error!.Code, vBroken[^1].Error!.CanRetry));
        Assert.Equal(("Good ", false), (vBroken[^1].Message!.Text, vBroken[^1].Message!.IsWhole));

        objKit.Lm.BreaksAfter = null;
        var vAsked = (await objKit.Chat.GetSessionAsync(vSession.SessionId, ChatKit.User)).Messages[0].MessageId;
        await objKit.SendAsync(vSession.SessionId, string.Empty, aRequest => aRequest.RetryMessageId = vAsked);
        var vMessages = (await objKit.Chat.GetSessionAsync(vSession.SessionId, ChatKit.User)).Messages;
        Assert.Equal([("user", "Hello", true), ("assistant", "Good ", false), ("assistant", "Good morning", true)], vMessages.Select(aMessage => (aMessage.Role, aMessage.Text, aMessage.IsWhole)));
        Assert.DoesNotContain(objKit.Lm.Asked.Last()["messages"]!.AsArray(), aTurn => aTurn!["role"]!.ToString() == "assistant");
    }

    [Fact(DisplayName = "REQ-UI-216 an answer that stops because the model has no room is not shown as whole")]
    public async Task AnAnswerWithoutRoomIsNotWhole()
    {
        objKit.Lm.RunsOutOfRoom = true;
        var vSession = await objKit.OpenAsync();
        var vEnd = (await objKit.SendAsync(vSession.SessionId, "Hello"))[^1];
        Assert.Equal((StudioChatEventKind.Failed, "Good morning", false), (vEnd.Kind, vEnd.Message!.Text, vEnd.Message.IsWhole));
        Assert.Contains("no room for more", vEnd.Error!.Message, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "REQ-UI-216 an answer waits its turn in the one queue for heavy models, from LM Studio as from this app")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnAnswerWaitsItsTurn(bool aLmStudio)
    {
        var vSession = await objKit.OpenAsync(aLmStudio ? null : objKit.ThisApp);
        Task<List<StudioChatEvent>> vAnswer;
        await using (await objKit.Queue.EnterAsync(new HeavyModelWork { UserId = "somebody-else", ModelVersionId = "a-picture-model" }))
        {
            vAnswer = objKit.SendAsync(vSession.SessionId, "Hello");
            await WaitsAsync();
            Assert.Empty(objKit.Lm.Asked);
            Assert.Empty(objKit.Engine.Loads);
            Assert.NotNull(objKit.Queue.GetEntries(ChatKit.User)[1].Label);
        }

        Assert.Equal(StudioChatEventKind.Completed, (await vAnswer)[^1].Kind);
        Assert.Equal((aLmStudio ? 1 : 0, aLmStudio ? 0 : 1), (objKit.Lm.Asked.Count, objKit.Engine.Asked.Count));
        Assert.Empty(objKit.Queue.GetEntries(ChatKit.User));
    }

    [Theory(DisplayName = "REQ-UI-216 Stop works while an answer waits its turn: nobody is asked and the place is given up")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StopWorksWhileItWaits(bool aLmStudio)
    {
        var vSession = await objKit.OpenAsync(aLmStudio ? null : objKit.ThisApp);
        await using (await objKit.Queue.EnterAsync(new HeavyModelWork { UserId = "somebody-else", ModelVersionId = "a-picture-model" }))
        {
            var vAnswer = objKit.SendAsync(vSession.SessionId, "Hello");
            await WaitsAsync();
            Assert.True(await objKit.Chat.StopAsync(vSession.SessionId, ChatKit.User));
            Assert.Equal(StudioChatEventKind.Stopped, (await vAnswer.WaitAsync(TimeSpan.FromSeconds(6)))[^1].Kind);
            Assert.Single(objKit.Queue.GetEntries(ChatKit.User));
        }

        Assert.Empty(objKit.Lm.Asked);
        Assert.Empty(objKit.Engine.Loads);
    }

    [Fact(DisplayName = "REQ-UI-216 the model in this app is let go before LM Studio is asked, and a turn ends also when LM Studio breaks off")]
    public async Task LmStudioGetsTheMemory()
    {
        var vSession = await objKit.OpenAsync(objKit.ThisApp);
        await objKit.SendAsync(vSession.SessionId, "Hello");
        Assert.NotNull(objKit.Engine.LoadedVersionId);
        var vOther = await objKit.OpenAsync();
        objKit.Lm.BreaksAfter = 1;
        Assert.Equal(StudioChatEventKind.Failed, (await objKit.SendAsync(vOther.SessionId, "Hello"))[^1].Kind);
        Assert.Null(objKit.Engine.LoadedVersionId);
        Assert.Empty(objKit.Queue.GetEntries(ChatKit.User));
    }

    private async Task WaitsAsync()
    {
        for (var vTry = 0; vTry < 100 && objKit.Queue.GetEntries(ChatKit.User).Count < 2; vTry++)
        {
            await Task.Delay(20);
        }

        Assert.Equal(2, objKit.Queue.GetEntries(ChatKit.User).Count);
    }

    [Fact(DisplayName = "REQ-UI-216 Stop ends the stream with Stopped and keeps what was written")]
    public async Task StopKeepsWhatWasWritten()
    {
        objKit.Lm.Hangs = true;
        var vSession = await objKit.OpenAsync();
        var vEvents = new List<StudioChatEvent>();
        await foreach (var vEvent in objKit.Chat.SendAsync(vSession.SessionId, new() { Text = "Hello" }, ChatKit.User))
        {
            vEvents.Add(vEvent);
            if (vEvent.Kind == StudioChatEventKind.Text)
            {
                await Assert.ThrowsAsync<StudioContractException>(() => objKit.Chat.StopAsync(vSession.SessionId, "somebody-else"));
                Assert.True(await objKit.Chat.StopAsync(vSession.SessionId, ChatKit.User));
            }
        }

        Assert.Equal((StudioChatEventKind.Stopped, "Good ", false), (vEvents[^1].Kind, vEvents[^1].Message!.Text, vEvents[^1].Message!.IsWhole));
        Assert.False(await objKit.Chat.StopAsync(vSession.SessionId, ChatKit.User));
    }

    [Fact(DisplayName = "REQ-UI-216 the caller's own cancel ends with a cancelled exception and keeps what was written; a second send meanwhile is InUse")]
    public async Task TheCallersCancelKeepsWhatWasWritten()
    {
        objKit.Lm.Hangs = true;
        var vSession = await objKit.OpenAsync();
        using var vCancel = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var vEvent in objKit.Chat.SendAsync(vSession.SessionId, new() { Text = "Hello" }, ChatKit.User, vCancel.Token))
            {
                if (vEvent.Kind == StudioChatEventKind.Text)
                {
                    var vBusy = await Assert.ThrowsAsync<StudioContractException>(() => objKit.SendAsync(vSession.SessionId, "Second"));
                    Assert.Equal(StudioErrorCode.InUse, vBusy.Error.Code);
                    await vCancel.CancelAsync();
                }
            }
        });

        var vSaved = (await objKit.Chat.GetSessionAsync(vSession.SessionId, ChatKit.User)).Messages;
        Assert.Equal([("Hello", true), ("Good ", false)], vSaved.Select(aMessage => (aMessage.Text, aMessage.IsWhole)));
    }

    [Fact(DisplayName = "REQ-UI-216 a model that cannot be loaded fails with its reason, and Retry loads the same version again")]
    public async Task AFailedLoadCanBeRetried()
    {
        objKit.Engine.LoadFails = new StudioError(StudioErrorCode.NotEnoughMemory, "This model needs more free memory.", true);
        var vSession = await objKit.OpenAsync(objKit.ThisApp);
        var vFailed = await objKit.SendAsync(vSession.SessionId, "Hello");
        Assert.Equal((StudioChatEventKind.Failed, StudioErrorCode.NotEnoughMemory, null), (vFailed[^1].Kind, vFailed[^1].Error!.Code, vFailed[^1].Message));
        Assert.Empty(objKit.Queue.GetEntries(ChatKit.User));

        objKit.Engine.LoadFails = null;
        var vAsked = (await objKit.Chat.GetSessionAsync(vSession.SessionId, ChatKit.User)).Messages[0].MessageId;
        var vAgain = await objKit.SendAsync(vSession.SessionId, string.Empty, aRequest => aRequest.RetryMessageId = vAsked);
        Assert.Equal(StudioChatEventKind.Completed, vAgain[^1].Kind);
        Assert.Equal(2, objKit.Engine.Loads.Count(aLoad => aLoad.VersionId == objKit.OnnxVersion.VersionId));
        Assert.Empty(objKit.Lm.Asked);
    }

    [Fact(DisplayName = "REQ-UI-216 another model is used only after the user chose it, and it reads the chat so far")]
    public async Task TheModelIsSwitchedByTheUserOnly()
    {
        var vSession = await objKit.OpenAsync();
        await objKit.SendAsync(vSession.SessionId, "First");
        var vChosen = await objKit.Chat.ChooseModelAsync(vSession.SessionId, objKit.ThisApp, ChatKit.User);
        Assert.Equal(objKit.ThisApp, vChosen.Model);
        await objKit.SendAsync(vSession.SessionId, "Second");

        Assert.Single(objKit.Lm.Asked);
        Assert.Equal(["First", "Good morning", "Second"], objKit.Engine.Asked.Single().Turns.Where(aTurn => aTurn.Role != "system").Select(aTurn => aTurn.Text));
        var vMessages = (await objKit.Chat.GetSessionAsync(vSession.SessionId, ChatKit.User)).Messages;
        Assert.Equal([StudioChatProvider.LmStudio, StudioChatProvider.ThisApp], vMessages.Where(aMessage => aMessage.Role == "assistant").Select(aMessage => aMessage.Model!.Provider));
    }

    [Fact(DisplayName = "REQ-UI-216 account and project chats stay apart, and another user's chat is not there")]
    public async Task HistoriesStayApart()
    {
        var vAccount = await objKit.OpenAsync();
        var vProject = await objKit.OpenAsync(aProject: ChatKit.Project);

        Assert.Equal(vAccount.SessionId, Assert.Single(await objKit.Chat.GetSessionsAsync(null, ChatKit.User)).SessionId);
        Assert.Equal(vProject.SessionId, Assert.Single(await objKit.Chat.GetSessionsAsync(ChatKit.Project, ChatKit.User)).SessionId);
        Assert.Empty(await objKit.Chat.GetSessionsAsync(null, "somebody-else"));
        var vError = await Assert.ThrowsAsync<StudioContractException>(() => objKit.Chat.GetSessionAsync(vAccount.SessionId, "somebody-else"));
        Assert.Equal(StudioErrorCode.NotFound, vError.Error.Code);
        await Assert.ThrowsAsync<StudioContractException>(() => objKit.Chat.DeleteSessionAsync(vAccount.SessionId, "somebody-else"));
        vError = await Assert.ThrowsAsync<StudioContractException>(() => objKit.OpenAsync(aProject: Guid.NewGuid()));
        Assert.Equal(StudioErrorCode.NotFound, vError.Error.Code);
    }

    [Fact(DisplayName = "REQ-UI-216 after a restart with LM Studio closed the chats open again with their titles and messages")]
    public async Task ReopensOffline()
    {
        var vSession = await objKit.OpenAsync();
        await objKit.SendAsync(vSession.SessionId, "Remember this chat");
        await objKit.Chat.RenameSessionAsync(vSession.SessionId, new PromptChatSessionRenameRequest { Title = "Kept" }, ChatKit.User);
        await objKit.Lm.DisposeAsync();
        await objKit.ReopenAsync();

        var vRead = await objKit.Chat.GetSessionAsync(Assert.Single(await objKit.Chat.GetSessionsAsync(null, ChatKit.User)).SessionId, ChatKit.User);
        Assert.Equal(("Kept", ChatKit.LmStudio), (vRead.Title, vRead.Model));
        Assert.Equal(["Remember this chat", "Good morning"], vRead.Messages.Select(aMessage => aMessage.Text));
        await objKit.Chat.DeleteSessionAsync(vSession.SessionId, ChatKit.User);
        Assert.Empty(await objKit.Chat.GetSessionsAsync(null, ChatKit.User));
    }

    [Fact(DisplayName = "REQ-FN-201 only the summary a provider gives out is shown; raw thinking is neither shown nor saved")]
    public async Task RawThinkingIsNotShown()
    {
        objKit.Lm.Says = _ =>
        [
            new JsonObject { ["reasoning_content"] = "raw secret thought" },
            new JsonObject { ["reasoning_details"] = new JsonArray(new JsonObject { ["type"] = "reasoning.summary", ["summary"] = "Looked at the greeting." }) },
            new JsonObject { ["reasoning_details"] = new JsonArray(new JsonObject { ["type"] = "reasoning.text", ["text"] = "raw secret thought" }) },
            FakeLmStudio.Text("<thi"), FakeLmStudio.Text("nk>raw secret thought</think>\n"), FakeLmStudio.Text("Hello."),
        ];
        var vSession = await objKit.OpenAsync();
        var vEvents = await objKit.SendAsync(vSession.SessionId, "Hi");

        Assert.Equal("Looked at the greeting.", Assert.Single(vEvents, aEvent => aEvent.Kind == StudioChatEventKind.Summary).Text);
        Assert.Equal("Hello.", vEvents[^1].Message!.Text);
        Assert.DoesNotContain(vEvents, aEvent => aEvent.Text?.Contains("secret", StringComparison.Ordinal) == true);
    }

    [Fact(DisplayName = "REQ-UI-216 an answer with no words is a failure, never a made-up reply")]
    public async Task NoWordsIsAFailure()
    {
        objKit.Lm.Says = _ => [new JsonObject { ["reasoning_content"] = "only thinking" }];
        var vSession = await objKit.OpenAsync();
        var vEvents = await objKit.SendAsync(vSession.SessionId, "Hi");
        Assert.Equal((StudioChatEventKind.Failed, StudioErrorCode.EngineFailed, null), (vEvents[^1].Kind, vEvents[^1].Error!.Code, vEvents[^1].Message));
    }

    [Fact(DisplayName = "REQ-FN-201 effort is offered and sent only when the model has it")]
    public async Task EffortOnlyWhenTheModelHasIt()
    {
        var vSession = await objKit.OpenAsync();
        var vError = await Assert.ThrowsAsync<StudioContractException>(() => objKit.SendAsync(vSession.SessionId, "Hi", aRequest => aRequest.Effort = "high"));
        Assert.Equal(StudioErrorCode.InputNotSupported, vError.Error.Code);
        Assert.Empty((await objKit.Chat.GetSessionAsync(vSession.SessionId, ChatKit.User)).Messages);

        objKit.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4", aEfforts: ["low", "high"])];
        Assert.Equal(["low", "high"], (await objKit.Chat.GetModelsAsync(ChatKit.User)).Single(aModel => aModel.Choice.ModelId == "lm-text").Efforts);
        await objKit.SendAsync(vSession.SessionId, "Hi", aRequest => aRequest.Effort = "high");
        Assert.Equal("high", objKit.Lm.Asked.Last()["reasoning_effort"]!.ToString());
    }

    [Fact(DisplayName = "REQ-FN-202 a connected provider is named as remote, and its stand-in or failed text is never shown as an answer")]
    public async Task AConnectedProviderNeverMakesUpAnAnswer()
    {
        var vListed = (await objKit.Chat.GetModelsAsync(ChatKit.User)).Single(aModel => aModel.Choice.Provider == StudioChatProvider.Connected);
        Assert.Equal((true, "Far Text"), (vListed.IsRemote, vListed.Name));
        var vSession = await objKit.OpenAsync(ChatKit.Connected);
        Assert.Equal("From the connected one", (await AskAsync("Hi"))[^1].Message!.Text);

        objKit.Prompt.CompleteAsync(null!, null!).ReturnsForAnyArgs(new PromptChatCompletionResult { Content = "[DEV SYNTHETIC] made up", Degraded = true, Mode = "synthetic-dev" });
        var vEvents = await AskAsync("Again");
        Assert.Equal((StudioChatEventKind.Failed, StudioErrorCode.ProviderUnreachable, null), (vEvents[^1].Kind, vEvents[^1].Error!.Code, vEvents[^1].Message));
        Assert.DoesNotContain(vEvents, aEvent => aEvent.Text?.Contains("SYNTHETIC", StringComparison.Ordinal) == true);

        Task<List<StudioChatEvent>> AskAsync(string aText) => ChatKit.ToListAsync(objKit.Chat.AskAsync(vSession.SessionId, new ChatAskRequest(ChatKit.Connected, new StudioChatSendRequest { Text = aText }), ChatKit.User));
    }

    [Fact(DisplayName = "REQ-NFR-039 an LM Studio address outside this Mac is refused and nothing is sent")]
    public async Task TheAddressMustBeThisMac()
    {
        await using var vKit = new ChatKit(aLmAddress: "http://lm.example.test:1234");
        var vSession = await vKit.OpenAsync();
        var vEvents = await vKit.SendAsync(vSession.SessionId, "Hi");
        Assert.Equal((StudioChatEventKind.Failed, StudioErrorCode.InvalidRequest), (vEvents[^1].Kind, vEvents[^1].Error!.Code));
        Assert.DoesNotContain(await vKit.Chat.GetModelsAsync(ChatKit.User), aModel => aModel.Choice.Provider == StudioChatProvider.LmStudio);
    }

    [Fact(DisplayName = "REQ-UI-216 with no model chosen, sending is refused in one line")]
    public async Task NoModelChosen()
    {
        var vSession = await objKit.OpenAsync(new StudioChatModelChoice());
        var vError = await Assert.ThrowsAsync<StudioContractException>(() => objKit.SendAsync(vSession.SessionId, "Hi"));
        Assert.Equal((StudioErrorCode.InvalidRequest, "Choose who answers first."), (vError.Error.Code, vError.Error.Message));
    }
}
