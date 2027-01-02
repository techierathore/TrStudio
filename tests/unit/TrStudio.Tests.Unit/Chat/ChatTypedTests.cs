using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bunit;
using TrBlazeUI.Components.Input;
using TrBlazeUI.Components.Textarea;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudioUI.Pages.Chat;
using static TrStudio.Tests.Unit.Chat.ChatPageTests;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>What a user has typed goes only after a confirmed save, or by a click that says so.</summary>
public sealed class ChatTypedTests
{
    private const string Text = "LM Studio: Test lm-text (q4 gguf)";
    private const string Other = "LM Studio: Test lm-other (q4 gguf)";
    private const string Film = "Project: Kite film";
    private const string Words = "Typed and not saved";

    [Theory(DisplayName = "REQ-UI-219 typed text stays in its field when it could not be saved, and goes when it was")]
    [InlineData("persona", "/personas")]
    [InlineData("memory", "/memories")]
    [InlineData("title", "/title")]
    public async Task AFailedSaveKeepsTheText(string aField, string aRoute)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await StartAsync(vKit);
        await TypeAsync(vPage, aField);
        vKit.Fails = aRoute;
        await PressAsync(vPage, Saves(aField));
        See(vPage, "chat-error", "It could not be saved");
        Assert.Equal(Words, Typed(vPage, aField));
        vKit.Fails = null;
        await PressAsync(vPage, Saves(aField));
        vPage.WaitForAssertion(() => Assert.Equal(string.Empty, Typed(vPage, aField)), ChatPageKit.Wait);
        using var vClient = vKit.Client();
        var vSaved = aField switch
        {
            "persona" => (await vClient.GetFromJsonAsync<ChatPersonaDto[]>(ApiRoutes.StudioChat + "/personas"))!.Single().Name,
            "memory" => (await vClient.GetFromJsonAsync<ChatMemoryDto[]>(ApiRoutes.StudioChat + "/memories"))!.Single().Text,
            _ => (await vClient.GetFromJsonAsync<StudioChatSession[]>(ApiRoutes.StudioChat + "/sessions"))!.Single().Title,
        };
        Assert.Equal(Words, vSaved);
    }

    [Theory(DisplayName = "REQ-UI-219 a field is emptied when its text was saved, also when the list could not be read after that, so it is not saved twice")]
    [InlineData("persona", "/personas")]
    [InlineData("memory", "/memories")]
    public async Task AConfirmedSaveEmptiesTheField(string aField, string aRoute)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await StartAsync(vKit);
        await TypeAsync(vPage, aField);
        (vKit.Fails, vKit.FailsOnly) = (aRoute, HttpMethod.Get);
        await PressAsync(vPage, Saves(aField));
        See(vPage, "chat-error", "It could not be saved");
        Assert.Equal(string.Empty, Typed(vPage, aField));
    }

    [Theory(DisplayName = "REQ-UI-219 typed text is there again after the panel was closed, another project was open, or the page was left")]
    [InlineData("persona", "panel")]
    [InlineData("persona", "project")]
    [InlineData("persona", "page")]
    [InlineData("memory", "panel")]
    [InlineData("memory", "project")]
    [InlineData("memory", "page")]
    [InlineData("compare", "panel")]
    [InlineData("compare", "project")]
    [InlineData("compare", "page")]
    [InlineData("title", "project")]
    [InlineData("title", "page")]
    public async Task TypedTextComesBack(string aField, string aWay)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        SignedInWindow vWindow = new();
        var vPage = await StartAsync(vKit, vWindow);
        await TypeAsync(vPage, aField);
        if (aField == "compare")
        {
            await PickAsync(vPage, "chat-compare-first", Text);
            await PickAsync(vPage, "chat-compare-second", Other);
        }

        switch (aWay)
        {
            case "panel":
                await vPage.InvokeAsync(() => vPage.Find($"[data-testid=chat-tab-{Tab(aField)}]").ClickAsync(new()));
                Assert.Empty(vPage.FindAll($"[data-testid={Box(aField)}]"));
                break;
            case "project":
                await PickAsync(vPage, "chat-place", Film);
                if (aField is "memory" or "compare")
                {
                    // It belongs to its own place, and is not offered in the other one.
                    Assert.Equal(string.Empty, Typed(vPage, aField));
                }

                await PickAsync(vPage, "chat-place", "My account");
                break;
            default:
                await vPage.Instance.DisposeAsync();
                vPage = vKit.Open(aWindow: vWindow);
                See(vPage, "chat-item", string.Empty);
                break;
        }

        if (aField != "title" && aWay != "project")
        {
            await vPage.InvokeAsync(() => vPage.Find($"[data-testid=chat-tab-{Tab(aField)}]").ClickAsync(new()));
        }

        vPage.WaitForAssertion(() => Assert.Equal(Words, Typed(vPage, aField)), ChatPageKit.Wait);
        if (aField == "compare")
        {
            Assert.Contains("lm-text", Picker(vPage, "chat-compare-first").Value, StringComparison.Ordinal);
            Assert.Contains("lm-other", Picker(vPage, "chat-compare-second").Value, StringComparison.Ordinal);
        }
    }

    [Fact(DisplayName = "REQ-UI-219 what one user typed is not shown to another user in the same window")]
    public async Task TypedTextBelongsToItsUser()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        SignedInWindow vWindow = new();
        var vPage = await StartAsync(vKit, vWindow);
        foreach (var vField in new[] { "persona", "memory", "compare" })
        {
            await TypeAsync(vPage, vField);
        }

        await vPage.Instance.DisposeAsync();
        vWindow.UserId = "somebody-else";
        vPage = vKit.Open(aWindow: vWindow);
        foreach (var vField in new[] { "persona", "memory", "compare" })
        {
            await vPage.InvokeAsync(() => vPage.Find($"[data-testid=chat-tab-{Tab(vField)}]").ClickAsync(new()));
            vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll($"[data-testid={Box(vField)}]")), ChatPageKit.Wait);
            Assert.Equal(string.Empty, Typed(vPage, vField));
        }
    }

    [Fact(DisplayName = "REQ-UI-219 a new persona that is half written is there again after another one was opened for a change")]
    public async Task ANewPersonaIsNotWipedByAnother()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vClient = vKit.Client();
        (await vClient.PostAsJsonAsync(ApiRoutes.StudioChat + "/personas", new { Name = "Asha", Instructions = "Be kind." })).EnsureSuccessStatusCode();
        var vPage = await StartAsync(vKit);
        await TypeAsync(vPage, "persona");
        await vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-people] .chat-line button.chat-link").ClickAsync(new()));
        Assert.Equal("Asha", Typed(vPage, "persona"));
        await PressAsync(vPage, "chat-persona-save");
        vPage.WaitForAssertion(() => Assert.Equal(Words, Typed(vPage, "persona")), ChatPageKit.Wait);
    }

    [Fact(DisplayName = "REQ-UI-219 a line for a persona that was deleted is not saved for everybody: it stays, and the user can choose for whom")]
    public async Task ALineForADeletedPersonaCanStillBeSaved()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vClient = vKit.Client();
        (await vClient.PostAsJsonAsync(ApiRoutes.StudioChat + "/personas", new { Name = "Asha", Instructions = "Be kind." })).EnsureSuccessStatusCode();
        var vPage = await StartAsync(vKit);
        await TypeAsync(vPage, "memory");
        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=chat-memory-for]")), ChatPageKit.Wait);
        await PickAsync(vPage, "chat-memory-for", "Only Asha");
        var vAsha = (await vClient.GetFromJsonAsync<ChatPersonaDto[]>(ApiRoutes.StudioChat + "/personas"))!.Single().PersonaId;
        (await vClient.DeleteAsync($"{ApiRoutes.StudioChat}/personas/{vAsha}")).EnsureSuccessStatusCode();
        await PressAsync(vPage, "chat-tab-memory");
        await PressAsync(vPage, "chat-tab-memory");
        await PressAsync(vPage, "chat-remember");
        See(vPage, "chat-error", "This persona is not there.");
        Assert.Equal(Words, Typed(vPage, "memory"));
        await PickAsync(vPage, "chat-memory-for", "Every persona");
        await PressAsync(vPage, "chat-remember");
        See(vPage, "chat-memory-line", Words);
        Assert.Equal(string.Empty, Typed(vPage, "memory"));
    }

    [Fact(DisplayName = "REQ-UI-219 two personas that are being changed keep their own text, and one press leaves a change out")]
    public async Task TwoChangedPersonasKeepTheirText()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vClient = vKit.Client();
        foreach (var vName in new[] { "Asha", "Veer" })
        {
            (await vClient.PostAsJsonAsync(ApiRoutes.StudioChat + "/personas", new { Name = vName, Instructions = "Be kind." })).EnsureSuccessStatusCode();
        }

        var vPage = await StartAsync(vKit);
        await PressAsync(vPage, "chat-tab-people");
        vPage.WaitForAssertion(() => Assert.Equal(2, vPage.FindAll("[data-testid=chat-persona-in]").Count), ChatPageKit.Wait);
        await ChangeAsync(0);
        await vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-persona-name]").InputAsync(new() { Value = Words }));
        await ChangeAsync(1);
        Assert.Equal("Veer", Typed(vPage, "persona"));
        await ChangeAsync(0);
        Assert.Equal(Words, Typed(vPage, "persona"));
        await PressAsync(vPage, "chat-persona-discard");
        Assert.Equal(string.Empty, Typed(vPage, "persona"));
        await ChangeAsync(0);
        Assert.Equal("Asha", Typed(vPage, "persona"));

        Task ChangeAsync(int aNumber) => vPage.InvokeAsync(() => vPage.FindAll("[data-testid=chat-people] .chat-line")[aNumber].QuerySelector("button.chat-link")!.ClickAsync(new()));
    }

    [Fact(DisplayName = "REQ-UI-216 two titles that are being changed keep their own text, and Cancel takes away only its own")]
    public async Task TwoTitlesKeepTheirText()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await StartAsync(vKit);
        await PressAsync(vPage, "chat-new");
        vPage.WaitForAssertion(() => Assert.Equal(2, vPage.FindAll("[data-testid=chat-rename]").Count), ChatPageKit.Wait);
        await PressAsync(vPage, "chat-rename");
        await vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-title]").InputAsync(new() { Value = Words }));
        await PressAsync(vPage, "chat-rename");
        Assert.Equal([Words, "First chat"], Titles().Order(StringComparer.Ordinal).Reverse());
        await vPage.InvokeAsync(() => vPage.FindAll("[data-testid=chat-item]").Single(aItem => aItem.ClassList.Contains("active")).QuerySelectorAll("button.chat-link")[1].ClickAsync(new()));
        Assert.Equal(["First chat"], Titles());

        IEnumerable<string?> Titles() => vPage.FindComponents<Input>().Where(aOne => Equals(aOne.Instance.AdditionalAttributes?["data-testid"], "chat-title")).Select(aOne => aOne.Instance.Value);
    }

    [Fact(DisplayName = "REQ-UI-216 a New chat that arrives late is not opened over a chat that is being shortened")]
    public async Task ALateNewChatIsNotOpenedOverShortening()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await StartAsync(vKit);
        foreach (var vNumber in Enumerable.Range(2, 5))
        {
            await SendAsync(vPage, $"Question {vNumber}");
        }

        await PressAsync(vPage, "chat-tab-files");
        TaskCompletionSource vMade = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/sessions", vMade.Task);
        var vNew = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-new]").ClickAsync(new()));
        for (var vTry = 0; vTry < 200 && vKit.Held == 0; vTry++)
        {
            await Task.Delay(20);
        }

        vKit.Holds = null;
        TaskCompletionSource vWritten = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Parts.Lm.Says = _ => Slowly(vWritten.Task);
        var vShortening = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-shorten]").ClickAsync(new()));
        See(vPage, "chat-shorten-line", "being shortened");
        vMade.SetResult();
        await vNew.WaitAsync(ChatPageKit.Wait);
        Assert.Contains("First chat", vPage.Find("[data-testid=chat-item].active").TextContent, StringComparison.Ordinal);
        vWritten.SetResult();
        await vShortening.WaitAsync(ChatPageKit.Wait);
        See(vPage, "chat-short", "sent as a short text");
    }

    [Fact(DisplayName = "REQ-UI-216 what was written before a chat was open comes into the next new chat, also when another chat was opened between")]
    public async Task TextWithoutAChatComesIntoTheNextNewOne()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await StartAsync(vKit);
        await PickAsync(vPage, "chat-place", Film);
        await PickAsync(vPage, "chat-place", "My account");
        await WriteAsync(vPage, Words);
        await OpenAsync(vPage, "First chat");
        AssertDraft(vPage, string.Empty, false);
        await PressAsync(vPage, "chat-new");
        vPage.WaitForAssertion(() => AssertDraft(vPage, Words, false), ChatPageKit.Wait);
    }

    [Theory(DisplayName = "REQ-UI-216 a New chat that arrives late is not opened over a message that was sent meanwhile; the next New chat is")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALateNewChatIsNotOpened(bool aAfterTheAnswer)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await StartAsync(vKit);
        TaskCompletionSource vMade = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/sessions", vMade.Task);
        var vNew = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-new]").ClickAsync(new()));
        for (var vTry = 0; vTry < 200 && vKit.Held == 0; vTry++)
        {
            await Task.Delay(20);
        }

        vKit.Holds = null;
        TaskCompletionSource vWritten = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Parts.Lm.Says = _ => Slowly(vWritten.Task);
        await SendAsync(vPage, "For the first chat", false);
        See(vPage, "chat-writing-text", "Good");
        if (aAfterTheAnswer)
        {
            vWritten.SetResult();
            vPage.WaitForAssertion(() => Assert.Equal(2, vPage.FindAll("[data-testid=chat-assistant]").Count), ChatPageKit.Wait);
        }

        vMade.SetResult();
        await vNew.WaitAsync(ChatPageKit.Wait);
        Active();
        if (!aAfterTheAnswer)
        {
            See(vPage, "chat-writing-text", "Good");
            vWritten.SetResult();
        }

        vPage.WaitForAssertion(() => Assert.Equal(2, vPage.FindAll("[data-testid=chat-assistant]").Count), ChatPageKit.Wait);
        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=chat-send]")), ChatPageKit.Wait);
        Active();
        await PressAsync(vPage, "chat-new");
        vPage.WaitForAssertion(() => Assert.Empty(vPage.FindAll("[data-testid=chat-user]")), ChatPageKit.Wait);

        void Active()
        {
            Assert.Contains("First chat", vPage.Find("[data-testid=chat-item].active").TextContent, StringComparison.Ordinal);
            See(vPage, "chat-user", "For the first chat");
        }
    }

    [Theory(DisplayName = "REQ-UI-219 a text that is too long is not cut and not saved: the page says how long it is and may be, and the field stays; the longest one that may be is saved whole")]
    [InlineData("title", 80)]
    [InlineData("persona", 80)]
    [InlineData("persona-text", 20_000)]
    [InlineData("memory", 1000)]
    public async Task ATooLongTextStaysWhole(string aField, int aLongest)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await StartAsync(vKit);
        var vPanel = aField == "persona-text" ? "persona" : aField;
        await TypeAsync(vPage, vPanel);
        var vLong = string.Concat(Enumerable.Repeat("kite ", (aLongest / 5) + 1))[..aLongest] + "s";
        await FillAsync(vLong);
        await PressAsync(vPage, Saves(vPanel));
        See(vPage, "chat-error", $"{aLongest + 1:N0} ");
        See(vPage, "chat-error", $"{aLongest:N0} ");
        Assert.Equal(vLong, Shown());
        Assert.Equal(0, await CountAsync());
        var vWhole = vLong[..^2] + "s";
        await FillAsync(vWhole);
        await PressAsync(vPage, Saves(vPanel));
        vPage.WaitForAssertion(() => Assert.Equal(string.Empty, Shown()), ChatPageKit.Wait);
        Assert.Equal(1, await CountAsync(vWhole));

        Task FillAsync(string aText) => vPage.InvokeAsync(() => vPage.Find($"[data-testid={(aField == "persona-text" ? "chat-persona-text" : Box(aField))}]").InputAsync(new() { Value = aText }));

        string Shown() => aField == "persona-text"
            ? vPage.FindComponents<Textarea>().Single(aOne => Equals(aOne.Instance.AdditionalAttributes?["data-testid"], "chat-persona-text")).Instance.Value ?? string.Empty
            : Typed(vPage, aField);

        async Task<int> CountAsync(string? aText = null)
        {
            using var vClient = vKit.Client();
            IEnumerable<string> vSaved = vPanel switch
            {
                "persona" => (await vClient.GetFromJsonAsync<ChatPersonaDto[]>(ApiRoutes.StudioChat + "/personas"))!.Select(aOne => aField == "persona" ? aOne.Name : aOne.Instructions),
                "memory" => (await vClient.GetFromJsonAsync<ChatMemoryDto[]>(ApiRoutes.StudioChat + "/memories"))!.Select(aOne => aOne.Text),
                _ => (await vClient.GetFromJsonAsync<StudioChatSession[]>(ApiRoutes.StudioChat + "/sessions"))!.Select(aOne => aOne.Title).Where(aTitle => aTitle != "First chat"),
            };
            return vSaved.Count(aOne => aText is null || aOne == aText);
        }
    }

    [Fact(DisplayName = "REQ-UI-219 a persona's description and a title that comes with a new chat are not cut either; names the app shortens by itself can be saved again as they are")]
    public async Task WhatTheAppShortensCanBeSavedAgain()
    {
        await using var vKit = new ChatKit();
        var vPersona = new ChatPersona { Name = "Asha", Description = new string('d', 201), Instructions = "Be kind." };
        await RefusedAsync(() => vKit.Chat.SavePersonaAsync(vPersona, ChatKit.User), "201", "200");
        Assert.Empty(await vKit.Chat.GetPersonasAsync(ChatKit.User));
        Assert.Equal(200, (await vKit.Chat.SavePersonaAsync(vPersona with { Description = new string('d', 200) }, ChatKit.User)).Description.Length);
        await RefusedAsync(() => vKit.Chat.CreateSessionAsync(new StudioChatSessionRequest { Title = new string('t', 81) }, ChatKit.User), "81", "80");
        Assert.Empty(await vKit.Chat.GetSessionsAsync(null, ChatKit.User));

        // A card's long name and a title made from the first message are the app's own short lines.
        var vCard = await vKit.Chat.ImportCardAsync(new ChatCardFile("long.json", JsonSerializer.SerializeToUtf8Bytes(new { name = new string('n', 300), description = new string('w', 900) })), ChatKit.User);
        Assert.EndsWith("…", vCard.Name, StringComparison.Ordinal);
        Assert.Equal(vCard.Name, (await vKit.Chat.SavePersonaAsync(vCard with { Instructions = "Changed." }, ChatKit.User)).Name);
        var vFile = JsonSerializer.SerializeToUtf8Bytes(new[] { new { uuid = "1", name = string.Concat(Enumerable.Repeat("kite ", 60)), created_at = "2026-01-01T00:00:00Z", chat_messages = new[] { new { uuid = "2", text = "Hello", sender = "human", created_at = "2026-01-01T00:00:00Z" } } } });
        var vChat = (await vKit.Chat.ImportAsync(new ChatImportRequest("conversations.json", vFile, null), ChatKit.User)).Sessions.Single();
        Assert.EndsWith("…", vChat.Title, StringComparison.Ordinal);
        Assert.Equal(vChat.Title, (await vKit.Chat.RenameSessionAsync(vChat.SessionId, new PromptChatSessionRenameRequest { Title = vChat.Title }, ChatKit.User)).Title);

        static async Task RefusedAsync(Func<Task> aCall, params string[] aNumbers)
        {
            var vError = (await Assert.ThrowsAsync<StudioContractException>(aCall)).Error;
            Assert.Equal(StudioErrorCode.InvalidRequest, vError.Code);
            Assert.All(aNumbers, aNumber => Assert.Contains(aNumber, vError.Message, StringComparison.Ordinal));
        }
    }

    [Theory(DisplayName = "REQ-UI-219 a title, a persona's name and description and a memory line come back exactly as they were typed, with the joining signs of Hindi words and emoji, and can be saved again")]
    [InlineData("\u0915\u094D\u200D\u0937")]
    [InlineData("\u0936\u094D\u200D\u0935 \u0915\u093F\u0924\u093E\u092C")]
    [InlineData("\u0915\u094D\u200C\u0937")]
    [InlineData("\u0930\u094D\u200D\u092F\u093E \u0915\u094D\u200D")]
    [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467 kite")]
    [InlineData("\U0001F9D1\U0001F3FD\u200D\U0001F4BB \u2764\uFE0F\u200D\U0001F525")]
    public async Task JoiningSignsStay(string aTyped)
    {
        await using var vKit = new ChatKit();
        var vChat = (await vKit.OpenAsync()).SessionId;
        var vPersona = new ChatPersona { Name = aTyped, Description = aTyped, Instructions = aTyped };
        for (var vTime = 0; vTime < 2; vTime++)
        {
            Assert.Equal(aTyped, (await vKit.Chat.RenameSessionAsync(vChat, new PromptChatSessionRenameRequest { Title = aTyped }, ChatKit.User)).Title);
            vPersona = await vKit.Chat.SavePersonaAsync(vPersona, ChatKit.User);
            Assert.Equal((aTyped, aTyped, aTyped), (vPersona.Name, vPersona.Description, vPersona.Instructions));
            Assert.Equal(aTyped, (await vKit.Chat.RememberAsync(new ChatMemory { Text = aTyped }, ChatKit.User)).Text);
        }

        Assert.Equal(aTyped, (await vKit.Chat.GetSessionsAsync(null, ChatKit.User)).Single().Title);
        Assert.Equal(aTyped, (await vKit.Chat.GetPersonasAsync(ChatKit.User)).Single().Name);
        Assert.All(await vKit.Chat.GetMemoriesAsync(null, ChatKit.User), aOne => Assert.Equal(aTyped, aOne.Text));
        Assert.StartsWith("# " + aTyped + "\n", Encoding.UTF8.GetString((await vKit.Chat.ExportAsync(vChat, ChatExportKind.Markdown, ChatKit.User)).Content), StringComparison.Ordinal);

        // What a tool or a provider shows keeps its strict rule.
        Assert.DoesNotContain(ChatToolRules.Show(aTyped), aSign => aSign is '\u200C' or '\u200D');
    }

    [Theory(DisplayName = "REQ-UI-219 signs that turn the direction of a text, and other unseen ones, still go from typed text; a joining sign stays only where it joins")]
    [InlineData("kite \u202Egpj.exe", "kite gpj.exe")]
    [InlineData("\u2066kite\u2069 \u200Fred\u200E", "kite red")]
    [InlineData("ki\u200Bte\uFEFF \u00ADred\u0007", "kite red")]
    [InlineData("\u200Dkite \u200D red\u200C", "kite  red")]
    [InlineData("\u0915\u094D\u202E\u200D\u0937", "\u0915\u094D\u200D\u0937")]
    [InlineData("\u0915\u094D\u200D\u200C\u200D\u0937", "\u0915\u094D\u200D\u0937")]
    public async Task UnseenSignsStillGo(string aTyped, string aSaved)
    {
        await using var vKit = new ChatKit();
        var vChat = (await vKit.OpenAsync()).SessionId;
        foreach (var vText in new[] { aTyped, aSaved })
        {
            Assert.Equal(aSaved, (await vKit.Chat.RenameSessionAsync(vChat, new PromptChatSessionRenameRequest { Title = vText }, ChatKit.User)).Title);
            Assert.Equal(aSaved, (await vKit.Chat.RememberAsync(new ChatMemory { Text = vText }, ChatKit.User)).Text);
        }
    }

    [Fact(DisplayName = "REQ-UI-219 joining signs count in the length the same way before and after saving, so the longest title that may be can be saved again; one the app makes from a Hindi message too")]
    public async Task TheLengthCountsTheSame()
    {
        await using var vKit = new ChatKit();
        var vChat = (await vKit.OpenAsync()).SessionId;
        var vLongest = string.Concat(Enumerable.Repeat("\u0915\u094D\u200D\u0937", 20));
        Assert.Equal(80, vLongest.Length);
        var vSaved = (await RenameAsync(vLongest)).Title;
        Assert.Equal(vLongest, vSaved);
        Assert.Equal(vLongest, (await RenameAsync(vSaved)).Title);
        var vError = (await Assert.ThrowsAsync<StudioContractException>(() => RenameAsync(vLongest + "\u0915"))).Error;
        Assert.Contains("81 characters", vError.Message, StringComparison.Ordinal);

        // No space to cut at: neither an emoji nor a joining sign is left half at the end.
        foreach (var vWord in new[] { "\u0915\u094D\u200D\u0937", "a\u0915\u094D\u200D", "\U0001F468\u200D\U0001F469\u200D", "k\U0001F468" })
        {
            var vNew = (await vKit.OpenAsync()).SessionId;
            await vKit.SendAsync(vNew, string.Concat(Enumerable.Repeat(vWord, 60)));
            var vMade = (await vKit.Chat.GetSessionAsync(vNew, ChatKit.User)).Title;
            Assert.EndsWith("…", vMade, StringComparison.Ordinal);
            Assert.InRange(vMade.Length, 70, 80);
            Assert.False(vMade[^2] is '\u200C' or '\u200D' || char.IsHighSurrogate(vMade[^2]), vMade);
            Assert.Equal(vMade, (await vKit.Chat.RenameSessionAsync(vNew, new PromptChatSessionRenameRequest { Title = vMade }, ChatKit.User)).Title);
        }

        Task<StudioChatSession> RenameAsync(string aTitle) => vKit.Chat.RenameSessionAsync(vChat, new PromptChatSessionRenameRequest { Title = aTitle }, ChatKit.User);
    }

    [Theory(DisplayName = "REQ-UI-216 a message or a question for Compare that is too long is not sent and not cut: the page says how long it is and may be, and it stays in its field")]
    [InlineData("message")]
    [InlineData("compare")]
    public async Task ATooLongQuestionStaysWhole(string aField)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = await StartAsync(vKit);
        var vLong = new string('k', 200_001);
        var vAsked = vKit.Parts.Lm.Asked.Count;
        if (aField == "message")
        {
            await SendAsync(vPage, vLong, false);
            See(vPage, "chat-error", "200,001 ");
            AssertDraft(vPage, vLong, false);
        }
        else
        {
            await TypeAsync(vPage, aField);
            await PickAsync(vPage, "chat-compare-first", Text);
            await PickAsync(vPage, "chat-compare-second", Other);
            await vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-compare-question]").InputAsync(new() { Value = vLong }));
            await PressAsync(vPage, "chat-compare-ask");
            See(vPage, "chat-compare-problem", "200,001 ");
            Assert.Equal(vLong, Typed(vPage, aField));
            Assert.Single(vPage.FindAll("[data-testid=chat-item]"));
        }

        Assert.Equal(vAsked, vKit.Parts.Lm.Asked.Count);
        if (aField == "compare")
        {
            // A long question is no long title: it is asked whole, and only the title made from it is short.
            var vWhole = string.Concat(Enumerable.Repeat("kite ", 60)).Trim();
            await vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-compare-question]").InputAsync(new() { Value = vWhole }));
            await PressAsync(vPage, "chat-compare-ask");
            See(vPage, "chat-compare-side", "Good morning", 2);
            Assert.Equal(vAsked + 2, vKit.Parts.Lm.Asked.Count);
            Assert.Contains(vWhole, vKit.Parts.Lm.Asked.Last().ToString(), StringComparison.Ordinal);
            Assert.Equal(2, vPage.FindAll("[data-testid=chat-open]").Count(aOne => aOne.TextContent.EndsWith('…') && aOne.TextContent.Length <= 80));
        }
    }

    [Theory(DisplayName = "REQ-UI-216 words that were typed while the page was still opening are there on the next visit")]
    [InlineData("no chat yet")]
    [InlineData("a chat was open")]
    [InlineData("a chat with words of its own")]
    [InlineData("a project was open")]
    [InlineData("the sign-in was not read yet")]
    public async Task WordsTypedWhileOpeningAreKept(string aBefore)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        SignedInWindow vWindow = new();
        if (aBefore != "no chat yet")
        {
            var vFirst = await StartAsync(vKit, vWindow);
            if (aBefore == "a project was open")
            {
                await PickAsync(vFirst, "chat-place", Film);
            }
            else if (aBefore == "a chat with words of its own")
            {
                await WriteAsync(vFirst, "Before");
            }

            await vFirst.Instance.DisposeAsync();
        }

        TaskCompletionSource vListed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (aBefore == "the sign-in was not read yet")
        {
            vWindow.Loads = vListed.Task;
        }
        else
        {
            vKit.Holds = ("/models", vListed.Task);
        }

        var vPage = vKit.Open(aWindow: vWindow, aWait: false);
        await (aBefore == "the sign-in was not read yet" ? Task.CompletedTask : HeldAsync(vKit));
        await WriteAsync(vPage, Words);
        await vPage.Instance.DisposeAsync();
        vKit.Holds = null;
        vListed.SetResult();
        await Task.Delay(100);
        vPage = vKit.Open(aWindow: vWindow);
        vPage.WaitForAssertion(() => AssertDraft(vPage, aBefore == "a chat with words of its own" ? "Before " + Words : Words, false), ChatPageKit.Wait);
        if (aBefore == "a project was open")
        {
            Assert.Contains("Kite film", vPage.Markup, StringComparison.Ordinal);
            Assert.Empty(vPage.FindAll("[data-testid=chat-item]"));
        }
    }

    [Theory(DisplayName = "REQ-UI-216 words that were typed while the page was still opening belong to the user who typed them, never to the one who signs in before the page has ended its waits")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WordsTypedWhileOpeningAreNotTheNextUsers(bool aUserIsKnown)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        SignedInWindow vWindow = new();
        var vFirst = vWindow.UserId;
        TaskCompletionSource vRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
        (vWindow.Loads, vWindow.Reads) = (vRead.Task, aUserIsKnown ? Task.CompletedTask : vRead.Task);
        var vPage = vKit.Open(aWindow: vWindow, aWait: false);
        await WriteAsync(vPage, Words);
        await vPage.Instance.DisposeAsync();
        vWindow.UserId = "somebody-else";
        vRead.SetResult();
        await Task.Delay(100);
        vPage = vKit.Open(aWindow: vWindow);
        AssertDraft(vPage, string.Empty, false);
        await PressAsync(vPage, "chat-new");
        AssertDraft(vPage, string.Empty, false);
        await vPage.Instance.DisposeAsync();

        // The first user gets them back. When nobody could say who was typing, nobody gets them.
        vWindow.UserId = vFirst;
        AssertDraft(vKit.Open(aWindow: vWindow), aUserIsKnown ? Words : string.Empty, false);
    }

    [Theory(DisplayName = "REQ-UI-216 words that were typed while the page was still opening are not lost when another chat or project is opened in that moment")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WordsTypedWhileOpeningStayWithTheirPlace(bool aOtherChat)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        SignedInWindow vWindow = new();
        var vPage = await StartAsync(vKit, vWindow);
        await vPage.Instance.DisposeAsync();
        TaskCompletionSource vRead = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/details", vRead.Task);
        vPage = vKit.Open(aWindow: vWindow, aWait: false);
        await HeldAsync(vKit);
        await WriteAsync(vPage, Words);
        vKit.Holds = null;
        if (aOtherChat)
        {
            await OpenAsync(vPage, "First chat");
        }
        else
        {
            await PickAsync(vPage, "chat-place", Film);
            AssertDraft(vPage, string.Empty, false);
            await PickAsync(vPage, "chat-place", "My account");
        }

        vRead.SetResult();
        await Task.Delay(100);
        if (aOtherChat)
        {
            await PressAsync(vPage, "chat-new");
        }

        vPage.WaitForAssertion(() => AssertDraft(vPage, Words, false), ChatPageKit.Wait);
    }

    [Theory(DisplayName = "REQ-UI-216 what is typed during an answer belongs to the chat the message went to, also when that chat was still being made at Send")]
    [InlineData("/details")]
    [InlineData("/sessions")]
    public async Task WordsDuringTheFirstAnswerStayInItsChat(string aWaits)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        vKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4")];
        var vPage = vKit.Open();
        await ChooseAsync(vPage, Text);
        TaskCompletionSource vMade = new(TaskCreationOptions.RunContinuationsAsynchronously);
        (vKit.Held, vKit.Holds) = (0, (aWaits, vMade.Task));
        var vNew = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-new]").ClickAsync(new()));
        await HeldAsync(vKit);
        TaskCompletionSource vWritten = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Parts.Lm.Says = _ => Slowly(vWritten.Task);
        await WriteAsync(vPage, "The first message");
        var vSending = vPage.InvokeAsync(() => vPage.Find("[data-testid=chat-send]").ClickAsync(new()));
        await Task.Delay(50);
        vKit.Holds = null;
        vMade.SetResult();
        await vNew.WaitAsync(ChatPageKit.Wait);
        See(vPage, "chat-writing-text", "Good");
        await WriteAsync(vPage, Words);
        vWritten.SetResult();
        await vSending.WaitAsync(ChatPageKit.Wait);
        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=chat-send]")), ChatPageKit.Wait);
        AssertDraft(vPage, Words, false);
        await PressAsync(vPage, "chat-new");
        vPage.WaitForAssertion(() => Assert.Empty(vPage.FindAll("[data-testid=chat-user]")), ChatPageKit.Wait);
        AssertDraft(vPage, string.Empty, false);
        await OpenAsync(vPage, "The first message");
        vPage.WaitForAssertion(() => AssertDraft(vPage, Words, false), ChatPageKit.Wait);
    }

    [Theory(DisplayName = "REQ-UI-219 what is typed in the panels while the page is still opening is there on the next visit")]
    [InlineData("persona")]
    [InlineData("memory")]
    [InlineData("compare")]
    public async Task PanelWordsTypedWhileOpeningAreKept(string aField)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        SignedInWindow vWindow = new();
        TaskCompletionSource vListed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        vKit.Holds = ("/models", vListed.Task);
        var vPage = vKit.Open(aWindow: vWindow, aWait: false);
        await HeldAsync(vKit);
        await TypeAsync(vPage, aField);
        await vPage.Instance.DisposeAsync();
        vKit.Holds = null;
        vListed.SetResult();
        vPage = vKit.Open(aWindow: vWindow);
        await PressAsync(vPage, "chat-tab-" + Tab(aField));
        vPage.WaitForAssertion(() => Assert.Equal(Words, Typed(vPage, aField)), ChatPageKit.Wait);
    }

    private static async Task HeldAsync(ChatPageKit aKit)
    {
        for (var vTry = 0; vTry < 200 && aKit.Held == 0; vTry++)
        {
            await Task.Delay(20);
        }

        Assert.NotEqual(0, aKit.Held);
    }

    private static string Tab(string aField) => aField == "persona" ? "people" : aField;

    private static string Box(string aField) => aField switch { "persona" => "chat-persona-name", "memory" => "chat-memory-text", "compare" => "chat-compare-question", _ => "chat-title" };

    private static string Saves(string aField) => aField switch { "persona" => "chat-persona-save", "memory" => "chat-remember", _ => "chat-title-save" };

    /// <summary>What the field is given to show; empty too when the field is closed, as a title is after its save.</summary>
    private static string Typed(IRenderedComponent<ChatPage> aPage, string aField) => (aField == "compare"
        ? aPage.FindComponents<Textarea>().Where(aOne => Equals(aOne.Instance.AdditionalAttributes?["data-testid"], Box(aField))).Select(aOne => aOne.Instance.Value)
        : aPage.FindComponents<Input>().Where(aOne => Equals(aOne.Instance.AdditionalAttributes?["data-testid"], Box(aField))).Select(aOne => aOne.Instance.Value)).FirstOrDefault() ?? string.Empty;

    private static Task PressAsync(IRenderedComponent<ChatPage> aPage, string aTestId) => aPage.InvokeAsync(() => aPage.Find($"[data-testid={aTestId}]").ClickAsync(new())).WaitAsync(ChatPageKit.Wait);

    private static async Task TypeAsync(IRenderedComponent<ChatPage> aPage, string aField)
    {
        await PressAsync(aPage, aField == "title" ? "chat-rename" : "chat-tab-" + Tab(aField));
        aPage.WaitForAssertion(() => Assert.NotEmpty(aPage.FindAll($"[data-testid={Box(aField)}]")), ChatPageKit.Wait);
        await aPage.InvokeAsync(() => aPage.Find($"[data-testid={Box(aField)}]").InputAsync(new() { Value = Words }));
        if (aField == "persona")
        {
            await aPage.InvokeAsync(() => aPage.Find("[data-testid=chat-persona-text]").InputAsync(new() { Value = "Be calm." }));
        }
    }

    private static IEnumerable<JsonObject> Slowly(Task aGoOn)
    {
        yield return FakeLmStudio.Text("Good ");
        aGoOn.Wait(TimeSpan.FromSeconds(15));
        yield return FakeLmStudio.Text("morning");
    }

    /// <summary>A page with the chat "First chat" open in the account, and a project.</summary>
    private static async Task<IRenderedComponent<ChatPage>> StartAsync(ChatPageKit aKit, SignedInWindow? aWindow = null)
    {
        aKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4"), FakeLmStudio.Model("lm-other", "gguf", "q4")];
        using var vClient = aKit.Client();
        (await vClient.PostAsJsonAsync(ApiRoutes.Projects, new ProjectCreateRequest { Name = "Kite film" })).EnsureSuccessStatusCode();
        var vPage = aKit.Open(aWindow: aWindow);
        await ChooseAsync(vPage, Text);
        await SendAsync(vPage, "First chat");
        return vPage;
    }
}
