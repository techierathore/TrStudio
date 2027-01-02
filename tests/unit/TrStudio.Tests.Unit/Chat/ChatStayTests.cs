using System.Net.Http.Json;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using NSubstitute;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;
using TrStudioUI.Components;
using TrStudioUI.Pages.Chat;
using static TrStudio.Tests.Unit.Chat.ChatPageTests;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>What belongs to one chat stays with it: late replies never land in another chat, and what is not sent yet stays when the page is left.</summary>
public sealed class ChatStayTests
{
    private const string Text = "LM Studio: Test lm-text (q4 gguf)";
    private const string Other = "LM Studio: Test lm-other (q4 gguf)";

    [Fact(DisplayName = "REQ-UI-216 a model choice that is saved late does not bring its chat back over the one that is open now")]
    public async Task ALateChoiceStaysWithItsChat()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await TwoChatsAsync(vKit);
        await OpenAsync(vPage, "Second chat");
        await WriteAsync(vPage, "For the second");
        await OpenAsync(vPage, "First chat");

        TaskCompletionSource vSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/model", vSaved.Task);
        var vChoosing = PickAsync(vPage, "chat-model", Other);
        vKit.Holds = null;
        await OpenAsync(vPage, "Second chat");
        vSaved.SetResult();
        await vChoosing.WaitAsync(ChatPageKit.Wait);

        Assert.Contains("Second chat", vPage.Find("[data-testid=chat-item].active").TextContent, StringComparison.Ordinal);
        See(vPage, "chat-user", "Second chat");
        AssertDraft(vPage, "For the second", false);
        Assert.Contains("lm-text", Picker(vPage).Value, StringComparison.Ordinal);
        await vPage.Find("[data-testid=chat-send]").ClickAsync(new());
        See(vPage, "chat-user", "For the second");
        Assert.Equal("lm-text", vKit.Parts.Lm.Asked.Last()["model"]!.ToString());

        // The choice itself was made for the first chat, and is there.
        await OpenAsync(vPage, "First chat");
        Assert.Contains("lm-other", Picker(vPage).Value, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-216 a chat that is opened again while its model is being saved shows the saved one")]
    public async Task AChatOpenedAgainShowsTheSavedChoice()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await TwoChatsAsync(vKit);
        await OpenAsync(vPage, "First chat");
        TaskCompletionSource vSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/model", vSaved.Task);
        var vChoosing = PickAsync(vPage, "chat-model", Other);
        vKit.Holds = null;
        await OpenAsync(vPage, "Second chat");
        var vOpening = OpenAsync(vPage, "First chat");
        await Task.Delay(100);
        vSaved.SetResult();
        await Task.WhenAll(vChoosing, vOpening).WaitAsync(ChatPageKit.Wait);
        await SendAsync(vPage, "Which one?");
        Assert.Contains("lm-other", Picker(vPage).Value, StringComparison.Ordinal);
        Assert.Equal("lm-other", vKit.Parts.Lm.Asked.Last()["model"]!.ToString());
    }

    [Fact(DisplayName = "REQ-UI-216 Send waits until the model choice is saved, names it meanwhile, and asks the model that was chosen last")]
    public async Task SendWaitsForTheChoice()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await TwoChatsAsync(vKit);
        var vBefore = vKit.Parts.Lm.Asked.Count;
        TaskCompletionSource vSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/model", vSaved.Task);
        var vFar = PickAsync(vPage, "chat-model", Picker(vPage).Items.Single(aItem => aItem.Text.Contains("Far Text", StringComparison.Ordinal)).Text);
        Assert.Contains("Far Text", vPage.Find("[data-testid=chat-send]").TextContent, StringComparison.Ordinal);
        var vChoosing = PickAsync(vPage, "chat-model", Other);
        Assert.Contains("lm-other", Picker(vPage).Value, StringComparison.Ordinal);
        await WriteAsync(vPage, "Who are you?");
        var vSending = vPage.Find("[data-testid=chat-send]").ClickAsync(new());
        await Task.Delay(200);
        Assert.Equal(vBefore, vKit.Parts.Lm.Asked.Count);

        vSaved.SetResult();
        await Task.WhenAll(vFar, vChoosing, vSending).WaitAsync(ChatPageKit.Wait);
        Assert.Equal(vBefore + 1, vKit.Parts.Lm.Asked.Count);
        Assert.Equal("lm-other", vKit.Parts.Lm.Asked.Last()["model"]!.ToString());
        Assert.DoesNotContain(vKit.Parts.Prompt.ReceivedCalls(), aCall => aCall.GetMethodInfo().Name == "CompleteAsync");
        AssertDraft(vPage, string.Empty, false);
    }

    [Theory(DisplayName = "REQ-UI-216 a message held back by a model choice is not sent when the choice fails or Stop is pressed; the words stay")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHeldMessageStays(bool aFails)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await TwoChatsAsync(vKit);
        var vBefore = vKit.Parts.Lm.Asked.Count;
        TaskCompletionSource vSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/model", vSaved.Task);
        vKit.Fails = aFails ? "/model" : null;
        var vChoosing = PickAsync(vPage, "chat-model", Other);
        await WriteAsync(vPage, "Who are you?");
        var vSending = vPage.Find("[data-testid=chat-send]").ClickAsync(new());
        if (!aFails)
        {
            await vPage.Find("[data-testid=chat-stop]").ClickAsync(new());
        }

        vSaved.SetResult();
        await Task.WhenAll(vChoosing, vSending).WaitAsync(ChatPageKit.Wait);
        Assert.Equal(vBefore, vKit.Parts.Lm.Asked.Count);
        AssertDraft(vPage, "Who are you?", false);
        Assert.Equal(aFails ? 1 : 0, vPage.FindAll("[data-testid=chat-error]").Count);
        Assert.Contains(aFails ? "lm-text" : "lm-other", Picker(vPage).Value, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-219 memories and speakers that come late are not shown in the place or chat that is open now")]
    public async Task LateMemoriesAndSpeakersAreDropped()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vClient = vKit.Client();
        (await vClient.PostAsJsonAsync(ApiRoutes.Projects, new ProjectCreateRequest { Name = "Kite film" })).EnsureSuccessStatusCode();
        var vPage = await TwoChatsAsync(vKit);
        await vPage.Find("[data-testid=chat-tab-people]").ClickAsync(new());
        await vPage.Find("[data-testid=chat-persona-name]").InputAsync(new() { Value = "Asha" });
        await vPage.Find("[data-testid=chat-persona-text]").InputAsync(new() { Value = "Be kind." });
        await vPage.Find("[data-testid=chat-persona-save]").ClickAsync(new());
        vPage.WaitForAssertion(() => Assert.Single(vPage.FindAll("[data-testid=chat-persona-in]")), ChatPageKit.Wait);
        TaskCompletionSource vSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/speakers", vSaved.Task);
        var vTicking = vPage.Find("[data-testid=chat-persona-in]").ClickAsync(new());
        vKit.Holds = null;
        await OpenAsync(vPage, "First chat");
        vSaved.SetResult();
        await vTicking.WaitAsync(ChatPageKit.Wait);
        await Task.Delay(100);
        Assert.Empty(vPage.FindAll("[data-testid=chat-persona-in][aria-checked=true]"));

        await vPage.Find("[data-testid=chat-tab-memory]").ClickAsync(new());
        await vPage.Find("[data-testid=chat-memory-text]").InputAsync(new() { Value = "Likes tea" });
        await vPage.Find("[data-testid=chat-remember]").ClickAsync(new());
        See(vPage, "chat-memory-line", "Likes tea");
        await vPage.Find("[data-testid=chat-tab-memory]").ClickAsync(new());
        TaskCompletionSource vArrives = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/memories", vArrives.Task);
        var vLooking = vPage.Find("[data-testid=chat-tab-memory]").ClickAsync(new());
        vKit.Holds = null;
        await PickAsync(vPage, "chat-place", "Project: Kite film");
        vArrives.SetResult();
        await vLooking.WaitAsync(ChatPageKit.Wait);
        await Task.Delay(100);
        See(vPage, "chat-memory-none", "Nothing is remembered here.");
    }

    [Fact(DisplayName = "REQ-UI-216 unsent words, pictures and the tools switch are there again when the page is left and opened, each in its own chat and project")]
    public async Task UnsentWordsStayWhenThePageIsLeft()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vClient = vKit.Client();
        (await vClient.PostAsJsonAsync(ApiRoutes.Projects, new ProjectCreateRequest { Name = "Kite film" })).EnsureSuccessStatusCode();
        (await vClient.PutAsJsonAsync(ApiRoutes.StudioChat + "/tools", new ChatToolSettingsDto(true, false, ["search-chats"]))).EnsureSuccessStatusCode();
        SignedInWindow vWindow = new();
        var vPage = await TwoChatsAsync(vKit, vWindow);
        await PickAsync(vPage, "chat-place", "Project: Kite film");
        await WriteAsync(vPage, "For the film");
        await PickAsync(vPage, "chat-place", Picker(vPage, "chat-place").Items.First().Text);
        See(vPage, "chat-item", "First chat");
        await OpenAsync(vPage, "First chat");
        await WriteAsync(vPage, "Half of a thought");
        vPage.FindComponents<InputFile>()[^1].UploadFiles(InputFileContent.CreateFromBinary(Dot, "kite.png", contentType: "image/png"));
        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=chat-attached]")), ChatPageKit.Wait);
        await vPage.Find("[data-testid=chat-use-tools]").ClickAsync(new());

        // It opens where the user was, not at the newest chat.
        vPage = await LeaveAndOpenAsync(vKit, vPage, vWindow);
        Assert.Contains("First chat", vPage.Find("[data-testid=chat-item].active").TextContent, StringComparison.Ordinal);
        AssertDraft(vPage, "Half of a thought", true);
        await OpenAsync(vPage, "Second chat");
        AssertDraft(vPage, string.Empty, false);
        await PickAsync(vPage, "chat-place", "Project: Kite film");
        AssertDraft(vPage, "For the film", false);
        vPage = await LeaveAndOpenAsync(vKit, vPage, vWindow);
        Assert.StartsWith("Project: Kite film", Picker(vPage, "chat-place").Items.Single(aItem => aItem.Value == Picker(vPage, "chat-place").Value).Text, StringComparison.Ordinal);
        AssertDraft(vPage, "For the film", false);

        // The Models page opens Chat for another question; the words stay where they are.
        vPage = await LeaveAndOpenAsync(vKit, vPage, vWindow, "/chat?version=" + vKit.Parts.GgufVersion.VersionId);
        AssertDraft(vPage, string.Empty, false);
        See(vPage, "chat-item", "First chat");
        await OpenAsync(vPage, "First chat");
        AssertDraft(vPage, "Half of a thought", true);
    }

    [Fact(DisplayName = "REQ-UI-216 unsent words are never shown to another user who signs in to the same window")]
    public async Task UnsentWordsBelongToTheirUser()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        SignedInWindow vWindow = new();
        var vPage = vKit.Open(aWindow: vWindow);
        await WriteAsync(vPage, "My own words");
        vWindow.UserId = "somebody-else";
        vPage = await LeaveAndOpenAsync(vKit, vPage, vWindow);
        AssertDraft(vPage, string.Empty, false);
        await WriteAsync(vPage, "Their words");
        vWindow.UserId = ChatKit.User;
        vPage = await LeaveAndOpenAsync(vKit, vPage, vWindow);
        AssertDraft(vPage, "My own words", false);
        AssertDraft(vKit.Open(), string.Empty, false);
    }

    [Fact(DisplayName = "REQ-UI-216 what was sent, or was in a chat that was deleted, does not come back when the page is opened again")]
    public async Task SentAndDeletedWordsDoNotComeBack()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        SignedInWindow vWindow = new();
        var vPage = await TwoChatsAsync(vKit, vWindow);
        await SendAsync(vPage, "Sent words");
        vPage = await LeaveAndOpenAsync(vKit, vPage, vWindow);
        See(vPage, "chat-user", "Sent words");
        AssertDraft(vPage, string.Empty, false);

        // Left at once after Send, before the page heard that the message was taken.
        await WriteAsync(vPage, "Sent and gone");
        TaskCompletionSource vArrives = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/events", vArrives.Task);
        var vSending = vPage.Find("[data-testid=chat-send]").ClickAsync(new());
        for (var vTry = 0; vTry < 100 && !vKit.Parts.Lm.Asked.Last()["messages"]!.ToJsonString().Contains("Sent and gone", StringComparison.Ordinal); vTry++)
        {
            await Task.Delay(30);
        }

        await vPage.InvokeAsync(() => vPage.Instance.DisposeAsync().AsTask()).WaitAsync(ChatPageKit.Wait);
        vArrives.SetResult();
        vKit.Holds = null;
        await vSending.WaitAsync(ChatPageKit.Wait);
        vPage = vKit.Open(aWindow: vWindow);
        Assert.Single(vPage.FindAll("[data-testid=chat-user]"), aLine => aLine.TextContent.Contains("Sent and gone", StringComparison.Ordinal));
        AssertDraft(vPage, string.Empty, false);

        await WriteAsync(vPage, "Never sent");
        await vPage.FindAll("[data-testid=chat-item]").Single(aItem => aItem.ClassList.Contains("active")).QuerySelector("[data-testid=chat-delete]")!.ClickAsync(new());
        await vPage.InvokeAsync(() => vPage.FindComponents<ConfirmDeleteDialog>()[0].Instance.OnConfirm.InvokeAsync());
        vPage.WaitForAssertion(() => Assert.Single(vPage.FindAll("[data-testid=chat-item]")), ChatPageKit.Wait);
        AssertDraft(vPage, string.Empty, false);
        vPage = await LeaveAndOpenAsync(vKit, vPage, vWindow);
        AssertDraft(vPage, string.Empty, false);
    }

    [Fact(DisplayName = "REQ-UI-216 a page that is left while its message waits sends nothing afterwards, and the words stay")]
    public async Task LeavingWhileAMessageWaits()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        SignedInWindow vWindow = new();
        var vPage = await TwoChatsAsync(vKit, vWindow);
        var vBefore = vKit.Parts.Lm.Asked.Count;
        TaskCompletionSource vSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/model", vSaved.Task);
        var vChoosing = PickAsync(vPage, "chat-model", Other);
        await WriteAsync(vPage, "Not yet");
        var vSending = vPage.Find("[data-testid=chat-send]").ClickAsync(new());
        await vPage.InvokeAsync(() => vPage.Instance.DisposeAsync().AsTask()).WaitAsync(ChatPageKit.Wait);
        vSaved.SetResult();
        vKit.Holds = null;
        await Task.WhenAll(vChoosing, vSending).WaitAsync(ChatPageKit.Wait);
        Assert.Equal(vBefore, vKit.Parts.Lm.Asked.Count);
        AssertDraft(vKit.Open(aWindow: vWindow), "Not yet", false);
    }

    [Fact(DisplayName = "REQ-UI-216 a chat that was still being opened when the page was left does not change what the next visit shows")]
    public async Task AChatOpenedTooLateIsNotShown()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        SignedInWindow vWindow = new();
        var vPage = await TwoChatsAsync(vKit, vWindow);
        await WriteAsync(vPage, "For the second");
        TaskCompletionSource vArrives = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/sessions/", vArrives.Task);
        var vOpening = vPage.FindAll("[data-testid=chat-open]").Single(aButton => aButton.TextContent.Contains("First chat", StringComparison.Ordinal)).ClickAsync(new());
        vKit.Holds = null;
        await vPage.InvokeAsync(() => vPage.Instance.DisposeAsync().AsTask()).WaitAsync(ChatPageKit.Wait);
        vArrives.SetResult();
        await vOpening.WaitAsync(ChatPageKit.Wait);
        vPage = vKit.Open(aWindow: vWindow);
        Assert.Contains("Second chat", vPage.Find("[data-testid=chat-item].active").TextContent, StringComparison.Ordinal);
        AssertDraft(vPage, "For the second", false);
    }

    [Fact(DisplayName = "REQ-UI-216 while a model in this app gets ready the page says that a big one can take minutes, and Stop works")]
    public async Task ABigModelTakesItsTime()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = vKit.Open();
        await ChooseAsync(vPage, "This app: Small text gguf r1 (r1 gguf)");
        await using (await vKit.Parts.Queue.EnterAsync(new HeavyModelWork { UserId = "somebody-else", ModelVersionId = "a-picture-model" }))
        {
            var vSending = SendAsync(vPage, "Hello", false);
            See(vPage, "chat-waiting", "can take minutes");
            await vPage.Find("[data-testid=chat-stop]").ClickAsync(new());
            await vSending.WaitAsync(ChatPageKit.Wait);
            vPage.WaitForAssertion(() => Assert.Empty(vPage.FindAll("[data-testid=chat-writing]")), ChatPageKit.Wait);
        }

        Assert.Empty(vKit.Parts.Engine.Loads);
    }

    /// <summary>A page with "First chat" and "Second chat", both with lm-text; the second one is open.</summary>
    private static async Task<IRenderedComponent<ChatPage>> TwoChatsAsync(ChatPageKit aKit, SignedInWindow? aWindow = null)
    {
        aKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4", aTools: true, aVision: true), FakeLmStudio.Model("lm-other", "gguf", "q4")];
        var vPage = aKit.Open(aWindow: aWindow);
        await ChooseAsync(vPage, Text);
        await SendAsync(vPage, "First chat");
        await vPage.Find("[data-testid=chat-new]").ClickAsync(new());
        await SendAsync(vPage, "Second chat");
        return vPage;
    }

    private static async Task<IRenderedComponent<ChatPage>> LeaveAndOpenAsync(ChatPageKit aKit, IRenderedComponent<ChatPage> aPage, SignedInWindow aWindow, string aAddress = "/chat")
    {
        await aPage.InvokeAsync(() => aPage.Instance.DisposeAsync().AsTask());
        return aKit.Open(aAddress, aWindow);
    }
}
