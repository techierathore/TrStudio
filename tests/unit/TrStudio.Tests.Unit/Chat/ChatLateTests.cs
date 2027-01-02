using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using NSubstitute;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Services;
using TrStudioUI.Pages.Chat;
using static TrStudio.Tests.Unit.Chat.ChatPageTests;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>What was pressed in one chat, project, sign-in or choice belongs to it, however late an answer comes.</summary>
public sealed class ChatLateTests
{
    private const string Text = "LM Studio: Test lm-text (q4 gguf)";
    private const string Other = "LM Studio: Test lm-other (q4 gguf)";
    private const string Film = "Project: Kite film";

    [Fact(DisplayName = "REQ-NFR-039 the contract's own route refuses a connected provider, because it cannot say which one is meant; local models answer there")]
    public async Task TheContractRouteRefusesAConnectedProvider()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vClient = vKit.Client();
        foreach (var (vModel, vStatus) in new[] { (ChatKit.Connected, HttpStatusCode.BadRequest), (ChatKit.LmStudio, HttpStatusCode.OK) })
        {
            var vChat = await (await vClient.PostAsJsonAsync(ApiRoutes.StudioChat + "/sessions", new StudioChatSessionRequest { Model = vModel })).Content.ReadFromJsonAsync<StudioChatSession>();
            var vAnswer = await vClient.PostAsJsonAsync($"{ApiRoutes.StudioChat}/sessions/{vChat!.SessionId}/messages", new StudioChatSendRequest { Text = "Hello" });
            Assert.Equal(vStatus, vAnswer.StatusCode);
            if (vStatus == HttpStatusCode.BadRequest)
            {
                Assert.StartsWith("Not sent:", (await vAnswer.Content.ReadFromJsonAsync<StudioError>())!.Message, StringComparison.Ordinal);
                Assert.Empty((await vClient.GetFromJsonAsync<StudioChatSession>($"{ApiRoutes.StudioChat}/sessions/{vChat.SessionId}"))!.Messages);
            }
        }

        Assert.Equal(0, FarAsked(vKit));
    }

    [Theory(DisplayName = "REQ-UI-216 a choice that waits for a late Stop is saved in its own chat, and never over a newer choice")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALateStopKeepsTheChoiceInItsChat(bool aOpensAnother)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await TwoChatsAsync(vKit);
        TaskCompletionSource vWritten = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Parts.Lm.Says = _ => Slowly(vWritten.Task);
        await SendAsync(vPage, "Go on", false);
        See(vPage, "chat-writing-text", "Good");
        TaskCompletionSource vStops = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/stop", vStops.Task);
        var vChoosing = PickAsync(vPage, "chat-model", Other);
        vWritten.SetResult();
        WrittenOut(vPage);
        if (aOpensAnother)
        {
            await OpenAsync(vPage, "First chat");
        }
        else
        {
            await PickAsync(vPage, "chat-model", Picker(vPage).Items.Single(aItem => aItem.Text.StartsWith("This app: Small text gguf", StringComparison.Ordinal)).Text).WaitAsync(ChatPageKit.Wait);
        }

        vStops.SetResult();
        await vChoosing.WaitAsync(ChatPageKit.Wait);
        using var vClient = vKit.Client();
        var vChats = (await vClient.GetFromJsonAsync<StudioChatSession[]>(ApiRoutes.StudioChat + "/sessions"))!;
        Assert.Equal(aOpensAnother ? "lm-other" : vKit.Parts.GgufVersion.VersionId, vChats.Single(aChat => aChat.Title == "Second chat").Model.ModelId);
        Assert.Equal("lm-text", vChats.Single(aChat => aChat.Title == "First chat").Model.ModelId);
        Assert.Contains(aOpensAnother ? "lm-text" : vKit.Parts.GgufVersion.VersionId, Picker(vPage).Value, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-216 a Stop that arrives late does not stop the next answer")]
    public async Task ALateStopDoesNotStopTheNextAnswer()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await TwoChatsAsync(vKit);
        TaskCompletionSource vWritten = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Parts.Lm.Says = _ => Slowly(vWritten.Task);
        await SendAsync(vPage, "Go on", false);
        See(vPage, "chat-writing-text", "Good");
        TaskCompletionSource vStops = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/stop", vStops.Task);
        var vStopping = vPage.Find("[data-testid=chat-stop]").ClickAsync(new());
        await HeldAsync(vKit);
        vWritten.SetResult();
        WrittenOut(vPage);
        TaskCompletionSource vNext = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Parts.Lm.Says = _ => Slowly(vNext.Task);
        await WriteAsync(vPage, "The next one");
        var vSecond = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-send]").ClickAsync(new()));
        await Task.Delay(200);
        vStops.SetResult();
        await vStopping.WaitAsync(ChatPageKit.Wait);
        await Task.Delay(200);
        vNext.SetResult();
        await vSecond.WaitAsync(ChatPageKit.Wait);
        Assert.Equal(4, vKit.Parts.Lm.Asked.Count);
        Assert.Empty(vPage.FindAll("[data-testid=chat-error]"));
        Assert.DoesNotContain("not whole", vPage.FindAll("[data-testid=chat-assistant]")[^1].TextContent, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-201 Compare starts empty in another project, and what it was still sending ends")]
    public async Task CompareBelongsToItsProject()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await InTwoPlacesAsync(vKit);
        await vPage.Find("[data-testid=chat-tab-compare]").ClickAsync(new());
        await PickAsync(vPage, "chat-compare-first", Text);
        await PickAsync(vPage, "chat-compare-second", Far(vPage, "chat-compare-second"));
        await vPage.Find("[data-testid=chat-compare-question]").InputAsync(new() { Value = "Which?" });
        TaskCompletionSource vArrives = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var vBefore = vKit.Parts.Lm.Asked.Count;
        vKit.Holds = ("/events", vArrives.Task);
        var vAsking = vPage.Find("[data-testid=chat-compare-ask]").ClickAsync(new());
        await UntilAsync(() => vKit.Parts.Lm.Asked.Count == vBefore + 1);
        await PickAsync(vPage, "chat-place", Film).WaitAsync(ChatPageKit.Wait);
        vArrives.SetResult();
        await vAsking.WaitAsync(ChatPageKit.Wait);
        await Task.Delay(200);
        Assert.Equal((0, vBefore + 1), (FarAsked(vKit), vKit.Parts.Lm.Asked.Count));
        Assert.Empty(vPage.FindAll("[data-testid=chat-compare-side]"));
        Assert.Equal((null, null), (Picker(vPage, "chat-compare-first").Value, Picker(vPage, "chat-compare-second").Value));
        Assert.Equal(string.Empty, vPage.Find("[data-testid=chat-compare-question]").GetAttribute("value") ?? string.Empty);
        Assert.Empty(vPage.FindAll("[data-testid=chat-item]"));
    }

    [Fact(DisplayName = "REQ-NFR-039 a connected provider that is not in the new list any more is still named on every button that would send to it")]
    public async Task AMissingProviderIsStillNamed()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await InTwoPlacesAsync(vKit);
        await PickAsync(vPage, "chat-model", Far(vPage, "chat-model"));
        await vPage.Find("[data-testid=chat-tab-compare]").ClickAsync(new());
        await PickAsync(vPage, "chat-compare-first", Text);
        await PickAsync(vPage, "chat-compare-second", Far(vPage, "chat-compare-second"));
        vKit.Parts.Registry.ListAsync(true).ReturnsForAnyArgs(Array.Empty<RegistryModel>());
        await vPage.Find("[data-testid=chat-look-again]").ClickAsync(new());
        vPage.WaitForAssertion(() => Assert.Contains("not there now", Far(vPage, "chat-model", "far-text"), StringComparison.Ordinal), ChatPageKit.Wait);
        Assert.Contains("far-text", vPage.Find("[data-testid=chat-compare-ask]").TextContent, StringComparison.Ordinal);
        Assert.Contains("far-text", vPage.Find("[data-testid=chat-send]").TextContent, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-200 an import goes to the project it was started in, also when the file is read slowly")]
    public async Task AnImportStaysInItsProject()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await InTwoPlacesAsync(vKit);
        await PickAsync(vPage, "chat-place", Film);
        await vPage.Find("[data-testid=chat-tab-files]").ClickAsync(new());
        TaskCompletionSource vRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
        SlowFile vFile = new("claude.json", """[{"uuid":"1","name":"Old chat","created_at":"2026-01-01T10:00:00Z","updated_at":"2026-01-01T10:00:00Z","chat_messages":[{"uuid":"2","sender":"human","text":"Hi","created_at":"2026-01-01T10:00:00Z"},{"uuid":"3","sender":"assistant","text":"Hello","created_at":"2026-01-01T10:00:01Z"}]}]"""u8.ToArray(), vRead.Task);
        var vImporting = vPage.InvokeAsync(() => vPage.FindComponent<ChatFilesPanel>().Instance.OnImport.InvokeAsync(vFile));
        await PickAsync(vPage, "chat-place", "My account");
        vRead.SetResult();
        await vImporting.WaitAsync(ChatPageKit.Wait);
        Assert.DoesNotContain(vPage.FindAll("[data-testid=chat-item]"), aItem => aItem.TextContent.Contains("Old chat", StringComparison.Ordinal));
        Assert.Empty(vPage.FindAll("[data-testid=chat-import-result]"));
        await PickAsync(vPage, "chat-place", Film);
        See(vPage, "chat-item", "Old chat");
    }

    [Fact(DisplayName = "REQ-UI-216 while the list of another project is still coming, the chats of the old one are not offered and New chat makes one in the new project")]
    public async Task TheOldListIsNotOffered()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await InTwoPlacesAsync(vKit);
        await vPage.Find("[data-testid=chat-new]").ClickAsync(new());
        vPage.WaitForAssertion(() => Assert.Equal(3, vPage.FindAll("[data-testid=chat-item]").Count), ChatPageKit.Wait);
        TaskCompletionSource vArrives = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/sessions?", vArrives.Task);
        var vChanging = PickAsync(vPage, "chat-place", Film);
        await HeldAsync(vKit);
        Assert.Empty(vPage.FindAll("[data-testid=chat-item]"));
        await vPage.Find("[data-testid=chat-new]").ClickAsync(new());
        vArrives.SetResult();
        await vChanging.WaitAsync(ChatPageKit.Wait);
        using var vClient = vKit.Client();
        Assert.Equal(3, (await vClient.GetFromJsonAsync<StudioChatSession[]>(ApiRoutes.StudioChat + "/sessions"))!.Length);
        Assert.Single((await vClient.GetFromJsonAsync<StudioChatSession[]>($"{ApiRoutes.StudioChat}/sessions?projectId={objFilm}"))!);
        Assert.Single(vPage.FindAll("[data-testid=chat-item]"));
    }

    [Fact(DisplayName = "REQ-UI-216 a change of project that waits for the voice does not carry a message away that was sent meanwhile")]
    public async Task ALateChangeOfProjectIsDropped()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await InTwoPlacesAsync(vKit);
        await SpeakAnswersAsync(vPage);
        vKit.Voice.GoesOn = true;
        vKit.Parts.Lm.Says = _ => [FakeLmStudio.Text("A long enough sentence to be spoken aloud by the voice. And more.")];
        await SendAsync(vPage, "Say something");
        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=chat-quiet]")), ChatPageKit.Wait);
        TaskCompletionSource vQuiet = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/interrupt", vQuiet.Task);
        var vChanging = PickAsync(vPage, "chat-place", Film);
        await HeldAsync(vKit);
        await WriteAsync(vPage, "For this chat");
        var vSending = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-send]").ClickAsync(new()));
        vQuiet.SetResult();
        await Task.WhenAll(vChanging, vSending).WaitAsync(ChatPageKit.Wait);
        using var vClient = vKit.Client();
        Assert.Empty((await vClient.GetFromJsonAsync<StudioChatSession[]>($"{ApiRoutes.StudioChat}/sessions?projectId={objFilm}"))!);
        See(vPage, "chat-user", "For this chat");
        Assert.Equal("account", Picker(vPage, "chat-place").Value);
    }

    [Fact(DisplayName = "REQ-FN-202 two tool switches pressed quickly both count, also when the first is saved late")]
    public async Task QuickToolSwitchesBothCount()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vClient = vKit.Client();
        (await vClient.PutAsJsonAsync(ApiRoutes.StudioChat + "/tools", new ChatToolSettingsDto(true, true, ["search-chats"]))).EnsureSuccessStatusCode();
        var vPage = vKit.Open();
        await vPage.Find("[data-testid=chat-tab-tools]").ClickAsync(new());
        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=chat-desktop-actions][aria-checked=true]")), ChatPageKit.Wait);
        TaskCompletionSource vSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/tools", vSaved.Task);
        var vFirst = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-desktop-actions]").ClickAsync(new()));
        await HeldAsync(vKit);
        var vSecond = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-tool-search-library]").ClickAsync(new()));
        await Task.Delay(100);
        vSaved.SetResult();
        await Task.WhenAll(vFirst, vSecond).WaitAsync(ChatPageKit.Wait);
        var vNow = (await vClient.GetFromJsonAsync<ChatToolBoardDto>(ApiRoutes.StudioChat + "/tools"))!.Settings;
        Assert.False(vNow.DesktopActions);
        Assert.Equal(new[] { "search-chats", "search-library" }, vNow.TurnedOn.Order());
        Assert.Empty(vPage.FindAll("[data-testid=chat-desktop-actions][aria-checked=true]"));
    }

    [Theory(DisplayName = "REQ-UI-219 two personas ticked quickly are both in the chat; without a chat only one is made")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task QuickTicksBothCount(bool aHasChat)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vClient = vKit.Client();
        foreach (var vName in new[] { "Asha", "Veer" })
        {
            (await vClient.PostAsJsonAsync(ApiRoutes.StudioChat + "/personas", new { Name = vName, Instructions = "Be kind." })).EnsureSuccessStatusCode();
        }

        var vPage = vKit.Open();
        await ChooseAsync(vPage, Text, aHasChat);
        await vPage.Find("[data-testid=chat-tab-people]").ClickAsync(new());
        vPage.WaitForAssertion(() => Assert.Equal(2, vPage.FindAll("[data-testid=chat-persona-in]").Count), ChatPageKit.Wait);
        TaskCompletionSource vSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = (aHasChat ? "/speakers" : "/sessions", vSaved.Task);
        var vFirst = vPage.InvokeAsync(() => vPage.FindAll("[data-testid=chat-persona-in]")[0].ClickAsync(new()));
        await HeldAsync(vKit);
        var vSecond = vPage.InvokeAsync(() => vPage.FindAll("[data-testid=chat-persona-in]")[1].ClickAsync(new()));
        await Task.Delay(100);
        vSaved.SetResult();
        await Task.WhenAll(vFirst, vSecond).WaitAsync(ChatPageKit.Wait);
        var vChat = Assert.Single((await vClient.GetFromJsonAsync<StudioChatSession[]>(ApiRoutes.StudioChat + "/sessions"))!);
        Assert.Equal(new[] { "Asha", "Veer" }, (await vClient.GetFromJsonAsync<ChatDetailsDto>($"{ApiRoutes.StudioChat}/sessions/{vChat.SessionId}/details"))!.Speakers.Select(aOne => aOne.Name));
        vPage.WaitForAssertion(() => Assert.Equal(2, vPage.FindAll("[data-testid=chat-persona-in][aria-checked=true]").Count), ChatPageKit.Wait);
    }

    [Theory(DisplayName = "REQ-UI-219 a message that is sent right after Forget waits until the line is gone; when it cannot be forgotten, nothing is sent")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AForgottenLineDoesNotGoOut(bool aFails)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = vKit.Open();
        await ChooseAsync(vPage, Text, true);
        await vPage.Find("[data-testid=chat-tab-memory]").ClickAsync(new());
        await vPage.Find("[data-testid=chat-memory-text]").InputAsync(new() { Value = "zebra-umbrella" });
        await vPage.Find("[data-testid=chat-remember]").ClickAsync(new());
        See(vPage, "chat-memory-line", "zebra-umbrella");
        await WriteAsync(vPage, "Hello");
        using var vClient = vKit.Client();
        var vLine = (await vClient.GetFromJsonAsync<ChatMemoryDto[]>(ApiRoutes.StudioChat + "/memories"))!.Single().MemoryId;
        TaskCompletionSource vGone = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/memories/", vGone.Task);
        vKit.Fails = aFails ? "/memories/" + vLine : null;
        var vForgetting = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-forget]").ClickAsync(new()));
        var vSending = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-send]").ClickAsync(new()));
        await Task.Delay(200);
        Assert.Empty(vKit.Parts.Lm.Asked);
        vGone.SetResult();
        await Task.WhenAll(vForgetting, vSending).WaitAsync(ChatPageKit.Wait);
        Assert.Equal(aFails ? 0 : 1, vKit.Parts.Lm.Asked.Count);
        Assert.DoesNotContain(vKit.Parts.Lm.Asked, aBody => aBody.ToJsonString().Contains("zebra-umbrella", StringComparison.Ordinal));
        AssertDraft(vPage, aFails ? "Hello" : string.Empty, false);
    }

    [Fact(DisplayName = "REQ-UI-216 why an answer failed is not shown in another chat that was opened meanwhile")]
    public async Task AnErrorStaysWithItsChat()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await TwoChatsAsync(vKit);
        vKit.Parts.Lm.Says = _ => [];
        TaskCompletionSource vArrives = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await WriteAsync(vPage, "This fails");
        var vSending = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-send]").ClickAsync(new()));
        vKit.Holds = ("/details", vArrives.Task);
        See(vPage, "chat-error", string.Empty);
        for (var vTry = 0; vTry < 100 && vPage.FindAll("[data-testid=chat-send]").Count == 0; vTry++)
        {
            // The page is drawn again by what the user does next.
            await Task.Delay(20);
            await WriteAsync(vPage, "The next words");
        }

        await HeldAsync(vKit);
        await OpenAsync(vPage, "First chat");
        vArrives.SetResult();
        await vSending.WaitAsync(ChatPageKit.Wait);
        Assert.Contains("First chat", vPage.Find("[data-testid=chat-item].active").TextContent, StringComparison.Ordinal);
        Assert.Empty(vPage.FindAll("[data-testid=chat-error]"));
    }

    [Fact(DisplayName = "REQ-UI-216 a model that is chosen while the first chat is still being made is the one that chat gets, and the held message goes to nobody else")]
    public async Task AChoiceDuringTheFirstMessageIsKept()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        vKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4"), FakeLmStudio.Model("lm-other", "gguf", "q4")];
        var vPage = vKit.Open();
        await PickAsync(vPage, "chat-model", Far(vPage, "chat-model"));
        TaskCompletionSource vMade = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/sessions", vMade.Task);
        await WriteAsync(vPage, "Hello");
        var vSending = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-send]").ClickAsync(new()));
        await HeldAsync(vKit);
        var vChoosing = PickAsync(vPage, "chat-model", Other);
        vMade.SetResult();
        await Task.WhenAll(vSending, vChoosing).WaitAsync(ChatPageKit.Wait);
        Assert.Contains("lm-other", Picker(vPage).Value, StringComparison.Ordinal);
        Assert.Equal((0, 0), (FarAsked(vKit), vKit.Parts.Lm.Asked.Count));
        AssertDraft(vPage, "Hello", false);
        await vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-send]").ClickAsync(new()));
        Assert.Equal("lm-other", Assert.Single(vKit.Parts.Lm.Asked)["model"]!.ToString());
    }

    [Fact(DisplayName = "REQ-UI-216 the microphone does not start for a chat that was left while it was being made")]
    public async Task TheMicrophoneStaysOffAfterLeaving()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vClient = vKit.Client();
        (await vClient.PostAsJsonAsync(ApiRoutes.Projects, new ProjectCreateRequest { Name = "Kite film" })).EnsureSuccessStatusCode();
        var vPage = vKit.Open();
        await PickAsync(vPage, "chat-model", Text);
        TaskCompletionSource vMade = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/sessions", vMade.Task);
        var vTalking = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-microphone]").ClickAsync(new()));
        await HeldAsync(vKit);
        await PickAsync(vPage, "chat-place", Film);
        vMade.SetResult();
        await vTalking.WaitAsync(ChatPageKit.Wait);
        Assert.Empty(vKit.Script.Invocations["startMicrophone"]);
        Assert.Equal(Film, Picker(vPage, "chat-place").Items.Single(aItem => aItem.Value == Picker(vPage, "chat-place").Value).Text);
        Assert.Empty(vPage.FindAll("[data-testid=chat-item]"));
    }

    [Fact(DisplayName = "REQ-UI-216 a page that was opened by one user sends nothing once another user is signed in to the same window")]
    public async Task APageBelongsToItsUser()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        SignedInWindow vWindow = new();
        var vPage = vKit.Open(aWindow: vWindow);
        await ChooseAsync(vPage, Text, true);
        await WriteAsync(vPage, "My own words");
        vWindow.UserId = "somebody-else";
        await vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-send]").ClickAsync(new())).WaitAsync(ChatPageKit.Wait);
        See(vPage, "chat-error", "Another user is signed in");
        Assert.Empty(vKit.Parts.Lm.Asked);
    }

    [Fact(DisplayName = "REQ-UI-219 who takes part, changed while an answer is written, is not written over when the answer ends")]
    public async Task AnAnswerDoesNotChangeWhoTakesPart()
    {
        await using var vKit = new ChatKit();
        var vAsha = await vKit.Chat.SavePersonaAsync(new ChatPersona { Name = "Asha", Instructions = "Be kind." }, ChatKit.User);
        var vVeer = await vKit.Chat.SavePersonaAsync(new ChatPersona { Name = "Veer", Instructions = "Be short." }, ChatKit.User);
        var vMira = await vKit.Chat.SavePersonaAsync(new ChatPersona { Name = "Mira", Instructions = "Be calm." }, ChatKit.User);
        var vChat = (await vKit.OpenAsync()).SessionId;
        await vKit.Chat.SetSpeakersAsync(vChat, new ChatSpeakers([vAsha.PersonaId, vVeer.PersonaId]), ChatKit.User);
        TaskCompletionSource vWritten = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Lm.Says = _ => Slowly(vWritten.Task);
        var vSending = vKit.SendAsync(vChat, "Hello");
        await UntilAsync(() => vKit.Lm.Asked.Count == 1);
        await vKit.Chat.SetSpeakersAsync(vChat, new ChatSpeakers([vMira.PersonaId]), ChatKit.User);
        vWritten.SetResult();
        Assert.Equal(StudioChatEventKind.Completed, (await vSending)[^1].Kind);
        Assert.Equal("Mira", Assert.Single((await vKit.Chat.GetDetailsAsync(vChat, ChatKit.User)).Speakers).Name);
    }

    [Theory(DisplayName = "REQ-NFR-039 words that wait for their turn do not go to a model that is not the chosen one any more when the turn comes")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChoiceDuringTheQueueCounts(bool aInThisApp)
    {
        await using var vKit = new ChatKit();
        var vChat = (await vKit.OpenAsync(aInThisApp ? ChatKit.Choice(vKit.GgufVersion) : ChatKit.LmStudio)).SessionId;
        var vTurn = await vKit.Queue.EnterAsync(new HeavyModelWork { WorkId = Guid.NewGuid(), UserId = ChatKit.User, ModelVersionId = "a picture model", Label = "A picture" }, null, CancellationToken.None);
        var vSending = vKit.SendAsync(vChat, "Hello");
        await Task.Delay(300);
        await vKit.Chat.ChooseModelAsync(vChat, ChatKit.Connected, ChatKit.User);
        await vTurn.DisposeAsync();
        var vEvents = await vSending;
        Assert.Equal(StudioChatEventKind.Failed, vEvents[^1].Kind);
        Assert.StartsWith("Not sent:", vEvents[^1].Error!.Message, StringComparison.Ordinal);
        Assert.Empty(vKit.Lm.Asked);
        Assert.DoesNotContain(vEvents, aEvent => aEvent.Kind == StudioChatEventKind.Text);
        Assert.DoesNotContain(vKit.Prompt.ReceivedCalls(), aCall => aCall.GetMethodInfo().Name == "CompleteAsync");
    }

    [Fact(DisplayName = "REQ-UI-216 a message waits until Be quiet has arrived, so a late one does not end the next answer's voice")]
    public async Task ALateQuietIsWaitedFor()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await TwoChatsAsync(vKit);
        await SpeakAnswersAsync(vPage);
        vKit.Voice.GoesOn = true;
        vKit.Parts.Lm.Says = _ => [FakeLmStudio.Text("A long enough sentence to be spoken aloud by the voice. And more.")];
        await SendAsync(vPage, "Say something");
        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=chat-quiet]")), ChatPageKit.Wait);
        TaskCompletionSource vQuiet = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/interrupt", vQuiet.Task);
        var vBeQuiet = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-quiet]").ClickAsync(new()));
        await HeldAsync(vKit);
        var vBefore = vKit.Parts.Lm.Asked.Count;
        await WriteAsync(vPage, "The next one");
        var vSending = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-send]").ClickAsync(new()));
        await Task.Delay(200);
        Assert.Equal(vBefore, vKit.Parts.Lm.Asked.Count);
        vQuiet.SetResult();
        await Task.WhenAll(vBeQuiet, vSending).WaitAsync(ChatPageKit.Wait);
        Assert.Equal(vBefore + 1, vKit.Parts.Lm.Asked.Count);
    }

    [Fact(DisplayName = "REQ-UI-219 a persona that is opened while another one is being saved stays in the fields")]
    public async Task ThePersonaFieldsKeepWhatWasOpenedLast()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vClient = vKit.Client();
        foreach (var vName in new[] { "Asha", "Veer" })
        {
            (await vClient.PostAsJsonAsync(ApiRoutes.StudioChat + "/personas", new { Name = vName, Instructions = vName + " is kind." })).EnsureSuccessStatusCode();
        }

        var vPage = vKit.Open();
        await vPage.Find("[data-testid=chat-tab-people]").ClickAsync(new());
        vPage.WaitForAssertion(() => Assert.Equal(2, vPage.FindAll("[data-testid=chat-persona-in]").Count), ChatPageKit.Wait);
        await ChangeAsync("Asha");
        TaskCompletionSource vSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/personas", vSaved.Task);
        var vSaving = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-persona-save]").ClickAsync(new()));
        await HeldAsync(vKit);
        await ChangeAsync("Veer");
        vSaved.SetResult();
        await vSaving.WaitAsync(ChatPageKit.Wait);
        Assert.Equal("Veer", vPage.Find("[data-testid=chat-persona-name]").GetAttribute("value"));

        Task ChangeAsync(string aName) => vPage.InvokeAsync(() => vPage.FindAll("[data-testid=chat-people] .chat-line").Single(aLine => aLine.TextContent.Contains(aName, StringComparison.Ordinal)).QuerySelector("button.chat-link")!.ClickAsync(new()));
    }

    [Fact(DisplayName = "REQ-UI-216 a title the user writes while the first message is on its way is not written over by the message's own")]
    public async Task ATitleOfTheUserStays()
    {
        await using var vKit = new ChatKit();
        var vChat = (await vKit.OpenAsync(ChatKit.Connected)).SessionId;
        TaskCompletionSource<IReadOnlyList<RegistryModel>> vListed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var vRows = await vKit.Registry.ListAsync(true);
        vKit.Registry.ListAsync(true).ReturnsForAnyArgs(vListed.Task);
        var vSending = ChatKit.ToListAsync(vKit.Chat.AskAsync(vChat, new ChatAskRequest(ChatKit.Connected, new StudioChatSendRequest { Text = "Hello" }), ChatKit.User));
        await Task.Delay(100);
        await vKit.Chat.RenameSessionAsync(vChat, new PromptChatSessionRenameRequest { Title = "My kites" }, ChatKit.User);
        vListed.SetResult(vRows);
        Assert.Equal(StudioChatEventKind.Completed, (await vSending)[^1].Kind);
        Assert.Equal("My kites", (await vKit.Chat.GetSessionAsync(vChat, ChatKit.User)).Title);
    }

    private Guid objFilm;

    private static int FarAsked(ChatPageKit aKit) => aKit.Parts.Prompt.ReceivedCalls().Count(aCall => aCall.GetMethodInfo().Name == "CompleteAsync");

    private static string Far(IRenderedComponent<ChatPage> aPage, string aTestId, string aName = "Far Text") =>
        Picker(aPage, aTestId).Items.Single(aItem => aItem.Text.Contains(aName, StringComparison.Ordinal)).Text;

    /// <summary>Waits until the request is held, and lets the ones after it through.</summary>
    private static async Task HeldAsync(ChatPageKit aKit)
    {
        await UntilAsync(() => aKit.Held > 0);
        (aKit.Holds, aKit.Held) = (null, 0);
    }

    /// <summary>Waits until the answer has ended on the page too.</summary>
    private static void WrittenOut(IRenderedComponent<ChatPage> aPage) => aPage.WaitForAssertion(() => Assert.NotEmpty(aPage.FindAll("[data-testid=chat-send]")), ChatPageKit.Wait);

    private static IEnumerable<JsonObject> Slowly(Task aGoOn)
    {
        yield return FakeLmStudio.Text("Good ");
        aGoOn.Wait(TimeSpan.FromSeconds(15));
        yield return FakeLmStudio.Text("morning");
    }

    private static async Task UntilAsync(Func<bool> aIsSo)
    {
        for (var vTry = 0; vTry < 200 && !aIsSo(); vTry++)
        {
            await Task.Delay(20);
        }

        Assert.True(aIsSo());
    }

    /// <summary>A page with "First chat" and "Second chat", both with lm-text; the second one is open.</summary>
    private static async Task<IRenderedComponent<ChatPage>> TwoChatsAsync(ChatPageKit aKit)
    {
        aKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4"), FakeLmStudio.Model("lm-other", "gguf", "q4")];
        var vPage = aKit.Open();
        await ChooseAsync(vPage, Text);
        await SendAsync(vPage, "First chat");
        await vPage.Find("[data-testid=chat-new]").ClickAsync(new());
        await SendAsync(vPage, "Second chat");
        return vPage;
    }

    /// <summary>The same two chats in the account, and a project without chats.</summary>
    private async Task<IRenderedComponent<ChatPage>> InTwoPlacesAsync(ChatPageKit aKit)
    {
        using var vClient = aKit.Client();
        objFilm = (await (await vClient.PostAsJsonAsync(ApiRoutes.Projects, new ProjectCreateRequest { Name = "Kite film" })).Content.ReadFromJsonAsync<ProjectResponse>())!.ProjectId;
        return await TwoChatsAsync(aKit);
    }

    /// <summary>A file the user picked, whose bytes come only when the test says so.</summary>
    private sealed class SlowFile(string aName, byte[] aBytes, Task aUntil) : IBrowserFile
    {
        public string Name => aName;

        public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;

        public long Size => aBytes.Length;

        public string ContentType => "application/json";

        public Stream OpenReadStream(long aMaxAllowedSize = 512000, CancellationToken aCancellationToken = default) => new SlowStream(aBytes, aUntil);

        private sealed class SlowStream(byte[] aAll, Task aWhen) : MemoryStream(aAll)
        {
            public override async Task CopyToAsync(Stream aDestination, int aBufferSize, CancellationToken aCancellationToken)
            {
                await aWhen.WaitAsync(aCancellationToken);
                await base.CopyToAsync(aDestination, aBufferSize, aCancellationToken);
            }
        }
    }
}
