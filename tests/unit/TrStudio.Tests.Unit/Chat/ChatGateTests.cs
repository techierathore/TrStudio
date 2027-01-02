using System.Net;
using System.Net.Http.Json;
using Bunit;
using NSubstitute;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudioUI.Pages.Chat;
using static TrStudio.Tests.Unit.Chat.ChatPageTests;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>
/// The one gate for words that go to a model: only the one that is shown and saved gets them. In every test the chat was with a connected provider
/// first; after the change to a model on this Mac that provider must not get another word.
/// </summary>
public sealed class ChatGateTests
{
    private const string Text = "LM Studio: Test lm-text (q4 gguf)";
    private const string Changed = "who answers in this chat has changed";

    [Theory(DisplayName = "REQ-UI-216 after the change to a local model a connected provider gets no word, whichever button is pressed before the choice is saved")]
    [InlineData("send")]
    [InlineData("again")]
    [InlineData("speaker")]
    [InlineData("shorten")]
    [InlineData("memory")]
    [InlineData("tools")]
    public async Task NoWordAfterTheChange(string aWay)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var (vPage, _) = await FarChatAsync(vKit);
        await PrepareAsync(vPage, aWay);
        var vFar = FarAsked(vKit);
        TaskCompletionSource vSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/model", vSaved.Task);
        var vChoosing = PickAsync(vPage, "chat-model", Text);
        var vGoing = await PressAsync(vPage, aWay);
        await Task.Delay(200);
        Assert.Equal((vFar, 0), (FarAsked(vKit), vKit.Parts.Lm.Asked.Count));

        vSaved.SetResult();
        await Task.WhenAll(vChoosing, vGoing).WaitAsync(ChatPageKit.Wait);
        Assert.Equal(vFar, FarAsked(vKit));
        var vSent = Assert.Single(vKit.Parts.Lm.Asked);
        Assert.Equal("lm-text", vSent["model"]!.ToString());
        Assert.Contains(aWay switch { "shorten" => "Question 1", "memory" => "Likes tea", "tools" => "search-chats", "speaker" => "Speak only as", _ => "Question 5" }, vSent.ToJsonString(), StringComparison.Ordinal);
    }

    [Theory(DisplayName = "REQ-UI-216 when the saved choice is not the one the page shows, nobody gets a word, the page says so and shows the saved one")]
    [InlineData("send")]
    [InlineData("again")]
    [InlineData("speaker")]
    [InlineData("shorten")]
    [InlineData("memory")]
    [InlineData("tools")]
    public async Task AnotherSavedChoiceIsNotAsked(string aWay)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var (vPage, vChat) = await FarChatAsync(vKit);
        await PickAsync(vPage, "chat-model", Text);
        await PrepareAsync(vPage, aWay);
        var vFar = FarAsked(vKit);
        using var vClient = vKit.Client();
        (await vClient.PutAsJsonAsync($"{vChat}/model", ChatKit.Connected)).EnsureSuccessStatusCode();
        Assert.Contains("lm-text", Picker(vPage).Value, StringComparison.Ordinal);

        await (await PressAsync(vPage, aWay)).WaitAsync(ChatPageKit.Wait);
        See(vPage, "chat-error", Changed);
        Assert.Equal((vFar, 0), (FarAsked(vKit), vKit.Parts.Lm.Asked.Count));
        Assert.Contains("far-text", Picker(vPage).Value, StringComparison.Ordinal);
        Assert.Contains("Far Text", vPage.Find("[data-testid=chat-send]").TextContent, StringComparison.Ordinal);
        Assert.Equal(aWay is "send" or "memory" or "tools" ? "Question 6" : string.Empty, vPage.Find("[data-testid=chat-text]").GetAttribute("value") ?? string.Empty);
    }

    [Fact(DisplayName = "REQ-UI-216 the engine itself reads the saved choice again and refuses a message or a shortening that was meant for another model")]
    public async Task TheEngineLooksAgain()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var (_, vChat) = await FarChatAsync(vKit);
        var vFar = FarAsked(vKit);
        using var vClient = vKit.Client();
        foreach (var (vRoute, vBody) in new (string, object)[]
        {
            ("compact", new { Model = ChatKit.LmStudio }), ("compact", new { }),
            ("ask", new { Model = ChatKit.LmStudio, Request = new StudioChatSendRequest { Text = "Hello" } }), ("ask", new { Request = new StudioChatSendRequest { Text = "Hello" } }),
        })
        {
            var vAnswer = await vClient.PostAsJsonAsync($"{vChat}/{vRoute}", vBody);
            Assert.Equal(HttpStatusCode.BadRequest, vAnswer.StatusCode);
            Assert.Equal(StudioErrorCode.InvalidRequest, (await vAnswer.Content.ReadFromJsonAsync<StudioError>())!.Code);
        }

        Assert.Equal((vFar, 0), (FarAsked(vKit), vKit.Parts.Lm.Asked.Count));
        Assert.Equal(10, (await vClient.GetFromJsonAsync<StudioChatSession>(vChat))!.Messages.Count);
    }

    [Theory(DisplayName = "REQ-UI-216 a long chat that is shortened in parts sends no further part once another model is chosen")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NoFurtherPartAfterTheChange(bool aOnThePage)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var (vPage, vChat) = await FarChatAsync(vKit, new string('x', 10000));
        var vFar = FarAsked(vKit);
        TaskCompletionSource vWritten = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Parts.Prompt.CompleteAsync(null!, null!).ReturnsForAnyArgs(async _ =>
        {
            await vWritten.Task;
            return new PromptChatCompletionResult { Content = "Short.", Mode = "live" };
        });
        using var vClient = vKit.Client();
        Task vShortening;
        if (aOnThePage)
        {
            await PrepareAsync(vPage, "shorten");
            vShortening = await PressAsync(vPage, "shorten");
        }
        else
        {
            vShortening = vClient.PostAsJsonAsync($"{vChat}/compact", new { Model = ChatKit.Connected });
        }

        await UntilAsync(() => FarAsked(vKit) == vFar + 1);
        await (aOnThePage ? PickAsync(vPage, "chat-model", Text) : vClient.PutAsJsonAsync($"{vChat}/model", ChatKit.LmStudio)).WaitAsync(ChatPageKit.Wait);
        vWritten.SetResult();
        await vShortening.WaitAsync(ChatPageKit.Wait);
        Assert.Equal((vFar + 1, 0), (FarAsked(vKit), vKit.Parts.Lm.Asked.Count));
        Assert.Null((await vClient.GetFromJsonAsync<ChatDetailsDto>($"{vChat}/details"))!.Compaction);
    }

    [Fact(DisplayName = "REQ-UI-216 what a tool found is not sent to the model that asked once another model is chosen")]
    public async Task AToolAnswerStaysAfterTheChange()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        vKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4", aTools: true)];
        vKit.Parts.Lm.Says = _ => [FakeLmStudio.Tool("c1", "search-chats", "{\"words\":\"kite\"}")];
        using var vClient = vKit.Client();
        (await vClient.PutAsJsonAsync(ApiRoutes.StudioChat + "/tools", new ChatToolSettingsDto(true, false, ["search-chats"]))).EnsureSuccessStatusCode();
        var vPage = vKit.Open();
        await ChooseAsync(vPage, Text, true);
        await vPage.Find("[data-testid=chat-use-tools]").ClickAsync(new());
        var vSending = SendAsync(vPage, "Where was the kite?", false);
        See(vPage, "chat-tool-question", "kite");
        var vChat = $"{ApiRoutes.StudioChat}/sessions/{(await vClient.GetFromJsonAsync<StudioChatSession[]>(ApiRoutes.StudioChat + "/sessions"))!.Single().SessionId}";
        (await vClient.PutAsJsonAsync($"{vChat}/model", ChatKit.Connected)).EnsureSuccessStatusCode();
        await vPage.Find("[data-testid=chat-tool-yes]").ClickAsync(new());
        await vSending.WaitAsync(ChatPageKit.Wait);
        See(vPage, "chat-error", Changed);
        Assert.Equal((0, 1), (FarAsked(vKit), vKit.Parts.Lm.Asked.Count));
        Assert.Contains("far-text", Picker(vPage).Value, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "REQ-UI-216 a choice that is still being saved when the page is left is shown and kept to when the page is opened again")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChoiceOutlivesThePage(bool aFails)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        SignedInWindow vWindow = new();
        var (vPage, _) = await FarChatAsync(vKit, aWindow: vWindow);
        var vFar = FarAsked(vKit);
        TaskCompletionSource vSaved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/model", vSaved.Task);
        vKit.Fails = aFails ? "/model" : null;
        var vChoosing = PickAsync(vPage, "chat-model", Text);
        vKit.Holds = null;
        await vPage.InvokeAsync(() => vPage.Instance.DisposeAsync().AsTask()).WaitAsync(ChatPageKit.Wait);

        // Another user of the same window sees nothing of it.
        vWindow.UserId = "somebody-else";
        Assert.Null(Picker(vKit.Open(aWindow: vWindow)).Value);
        vWindow.UserId = ChatKit.User;

        vPage = vKit.Open(aWindow: vWindow);
        Assert.Contains("lm-text", Picker(vPage).Value, StringComparison.Ordinal);
        Assert.DoesNotContain("Far Text", vPage.Find("[data-testid=chat-send]").TextContent, StringComparison.Ordinal);
        await WriteAsync(vPage, "Who gets this?");
        var vSending = vPage.Find("[data-testid=chat-send]").ClickAsync(new());
        await Task.Delay(200);
        Assert.Equal((vFar, 0), (FarAsked(vKit), vKit.Parts.Lm.Asked.Count));

        vSaved.SetResult();
        await Task.WhenAll(vChoosing, vSending).WaitAsync(ChatPageKit.Wait);
        Assert.Equal((vFar, aFails ? 0 : 1), (FarAsked(vKit), vKit.Parts.Lm.Asked.Count));
        Assert.Contains(aFails ? "far-text" : "lm-text", Picker(vPage).Value, StringComparison.Ordinal);
        if (aFails)
        {
            See(vPage, "chat-error", "It could not be saved");
            AssertDraft(vPage, "Who gets this?", false);
        }
    }

    [Theory(DisplayName = "REQ-UI-219 shortening can be stopped, and it ends when the page is left")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ShorteningDoesNotGoOnUnseen(bool aLeaves)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var (vPage, vChat) = await FarChatAsync(vKit);
        await PickAsync(vPage, "chat-model", Text);
        await PrepareAsync(vPage, "shorten");
        vKit.Parts.Lm.Hangs = true;
        var vShortening = await PressAsync(vPage, "shorten");
        await UntilAsync(() => vKit.Parts.Lm.Asked.Count == 1);
        See(vPage, "chat-shorten-line", "being shortened. Stop ends it.");
        await (aLeaves ? vPage.InvokeAsync(() => vPage.Instance.DisposeAsync().AsTask()) : vPage.Find("[data-testid=chat-stop]").ClickAsync(new())).WaitAsync(ChatPageKit.Wait);
        await vShortening.WaitAsync(ChatPageKit.Wait);
        using var vClient = vKit.Client();
        Assert.Null((await vClient.GetFromJsonAsync<ChatDetailsDto>($"{vChat}/details"))!.Compaction);
        if (!aLeaves)
        {
            See(vPage, "chat-error", "Shortening was stopped.");
            Assert.NotEmpty(vPage.FindAll("[data-testid=chat-send]"));
        }
    }

    [Fact(DisplayName = "REQ-UI-216 choosing another model while an answer is written ends that answer; what was written stays, and the next message goes to the new one")]
    public async Task AChoiceEndsTheAnswer()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var (vPage, _) = await FarChatAsync(vKit);
        vKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4"), FakeLmStudio.Model("lm-other", "gguf", "q4")];
        await vPage.Find("[data-testid=chat-look-again]").ClickAsync(new());
        await PickAsync(vPage, "chat-model", Text);
        vKit.Parts.Lm.Hangs = true;
        var vSending = SendAsync(vPage, "Question 6", false);
        See(vPage, "chat-writing-text", "Good");
        await PickAsync(vPage, "chat-model", "LM Studio: Test lm-other (q4 gguf)").WaitAsync(ChatPageKit.Wait);
        await vSending.WaitAsync(ChatPageKit.Wait);
        See(vPage, "chat-assistant", "not whole");
        Assert.Contains("lm-other", Picker(vPage).Value, StringComparison.Ordinal);
        vKit.Parts.Lm.Hangs = false;
        await SendAsync(vPage, "Question 7");
        Assert.Equal(new[] { "lm-text", "lm-other" }, vKit.Parts.Lm.Asked.Select(aBody => aBody["model"]!.ToString()));
        Assert.Equal(5, FarAsked(vKit));
    }

    [Fact(DisplayName = "REQ-NFR-039 the Shorten button names a connected provider that would get the older part")]
    public async Task ShortenNamesTheProvider()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var (vPage, _) = await FarChatAsync(vKit);
        await PrepareAsync(vPage, "shorten");
        Assert.Contains("sends it to Far Text", vPage.Find("[data-testid=chat-shorten]").TextContent, StringComparison.Ordinal);
        await PickAsync(vPage, "chat-model", Text);
        Assert.DoesNotContain("sends it", vPage.Find("[data-testid=chat-shorten]").TextContent, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-201 a comparison does not ask the second model once another one is chosen in its place")]
    public async Task AComparisonAsksOnlyWhoIsShown()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await CompareAsync(vKit);
        TaskCompletionSource vArrives = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/events", vArrives.Task);
        var vAsking = vPage.Find("[data-testid=chat-compare-ask]").ClickAsync(new());
        await UntilAsync(() => vKit.Parts.Lm.Asked.Count == 1);
        await PickAsync(vPage, "chat-compare-second", "This app: Small text gguf r1 (r1 gguf)");
        vArrives.SetResult();
        await vAsking.WaitAsync(ChatPageKit.Wait);
        See(vPage, "chat-compare-side", Changed);
        Assert.Equal((0, 1, 0), (FarAsked(vKit), vKit.Parts.Lm.Asked.Count, vKit.Parts.Engine.Asked.Count));
    }

    [Fact(DisplayName = "REQ-FN-201 a comparison that is stopped before it began asks nobody")]
    public async Task AStoppedComparisonAsksNobody()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await CompareAsync(vKit);
        TaskCompletionSource vMade = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/compare", vMade.Task);
        var vAsking = vPage.Find("[data-testid=chat-compare-ask]").ClickAsync(new());
        await vPage.Find("[data-testid=chat-compare-stop]").ClickAsync(new());
        vMade.SetResult();
        await vAsking.WaitAsync(ChatPageKit.Wait);
        await Task.Delay(200);
        Assert.Equal((0, 0), (FarAsked(vKit), vKit.Parts.Lm.Asked.Count));
    }

    [Fact(DisplayName = "REQ-UI-216 New chat keeps the model that is chosen now, also when an empty chat with another one is used again")]
    public async Task ANewChatKeepsTheChoice()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var (vPage, vChat) = await FarChatAsync(vKit);
        await vPage.Find("[data-testid=chat-new]").ClickAsync(new());
        vPage.WaitForAssertion(() => Assert.Equal(2, vPage.FindAll("[data-testid=chat-item]").Count), ChatPageKit.Wait);
        await OpenAsync(vPage, "Question 1");
        await PickAsync(vPage, "chat-model", Text);
        var vFar = FarAsked(vKit);
        await vPage.Find("[data-testid=chat-new]").ClickAsync(new());
        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=chat-empty]")), ChatPageKit.Wait);
        Assert.Contains("lm-text", Picker(vPage).Value, StringComparison.Ordinal);
        await SendAsync(vPage, "A new one");
        Assert.Equal((vFar, 1), (FarAsked(vKit), vKit.Parts.Lm.Asked.Count));
    }

    private static int FarAsked(ChatPageKit aKit) => aKit.Parts.Prompt.ReceivedCalls().Count(aCall => aCall.GetMethodInfo().Name == "CompleteAsync");

    private static async Task UntilAsync(Func<bool> aIsSo)
    {
        for (var vTry = 0; vTry < 200 && !aIsSo(); vTry++)
        {
            await Task.Delay(20);
        }

        Assert.True(aIsSo());
    }

    /// <summary>A page whose open chat has five questions, answered by the connected provider, and two personas; its tools may be used.</summary>
    /// <returns>The page and the chat's address.</returns>
    private static async Task<(IRenderedComponent<ChatPage> Page, string Chat)> FarChatAsync(ChatPageKit aKit, string aMore = "", SignedInWindow? aWindow = null)
    {
        aKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4", aTools: true)];
        using var vClient = aKit.Client();
        (await vClient.PutAsJsonAsync(ApiRoutes.StudioChat + "/tools", new ChatToolSettingsDto(true, false, ["search-chats"]))).EnsureSuccessStatusCode();
        var vPeople = new List<Guid>();
        foreach (var vName in new[] { "Asha", "Veer" })
        {
            var vSaved = await (await vClient.PostAsJsonAsync(ApiRoutes.StudioChat + "/personas", new { Name = vName, Instructions = "Be kind." })).Content.ReadFromJsonAsync<ChatPersonaDto>();
            vPeople.Add(vSaved!.PersonaId);
        }

        var vPage = aKit.Open(aWindow: aWindow);
        await ChooseAsync(vPage, Picker(vPage).Items.Single(aItem => aItem.Text.Contains("Far Text", StringComparison.Ordinal)).Text, true);
        var vChat = $"{ApiRoutes.StudioChat}/sessions/{(await vClient.GetFromJsonAsync<StudioChatSession[]>(ApiRoutes.StudioChat + "/sessions"))!.Single().SessionId}";
        (await vClient.PutAsJsonAsync($"{vChat}/speakers", new ChatSpeakersDto(vPeople))).EnsureSuccessStatusCode();
        for (var vTurn = 1; vTurn <= 5; vTurn++)
        {
            await SendAsync(vPage, $"Question {vTurn}{aMore}");
        }

        Assert.Equal((5, 0), (FarAsked(aKit), aKit.Parts.Lm.Asked.Count));
        return (vPage, vChat);
    }

    /// <summary>All that comes before the button is pressed.</summary>
    private static async Task PrepareAsync(IRenderedComponent<ChatPage> aPage, string aWay)
    {
        if (aWay == "shorten")
        {
            await aPage.Find("[data-testid=chat-tab-files]").ClickAsync(new());
        }

        if (aWay == "memory")
        {
            await aPage.Find("[data-testid=chat-tab-memory]").ClickAsync(new());
            await aPage.Find("[data-testid=chat-memory-text]").InputAsync(new() { Value = "Likes tea" });
            await aPage.Find("[data-testid=chat-remember]").ClickAsync(new());
            See(aPage, "chat-memory-line", "Likes tea");
        }

        if (aWay is "send" or "memory" or "tools")
        {
            await WriteAsync(aPage, "Question 6");
        }
    }

    /// <summary>Presses the button of one way out.</summary>
    /// <returns>The work that the button began.</returns>
    private static async Task<Task> PressAsync(IRenderedComponent<ChatPage> aPage, string aWay)
    {
        if (aWay == "tools")
        {
            await aPage.Find("[data-testid=chat-use-tools]").ClickAsync(new());
        }

        return aPage.FindAll($"[data-testid={aWay switch { "again" => "chat-retry", "speaker" => "chat-ask-speaker", "shorten" => "chat-shorten", _ => "chat-send" }}]")[^1].ClickAsync(new());
    }

    /// <summary>The Compare panel with LM Studio first, the connected provider second, and a question.</summary>
    private static async Task<IRenderedComponent<ChatPage>> CompareAsync(ChatPageKit aKit)
    {
        var vPage = aKit.Open();
        await vPage.Find("[data-testid=chat-tab-compare]").ClickAsync(new());
        await PickAsync(vPage, "chat-compare-first", Text);
        await PickAsync(vPage, "chat-compare-second", Picker(vPage, "chat-compare-second").Items.Single(aItem => aItem.Text.Contains("Far Text", StringComparison.Ordinal)).Text);
        await vPage.Find("[data-testid=chat-compare-question]").InputAsync(new() { Value = "Which?" });
        return vPage;
    }
}
