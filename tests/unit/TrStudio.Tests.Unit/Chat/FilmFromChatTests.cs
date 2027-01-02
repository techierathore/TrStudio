using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bunit;
using NSubstitute;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Tests.Unit.Cartoons;
using TrStudioUI.Components;
using TrStudioUI.Pages.Cartoons;
using TrStudioUI.Pages.Chat;
using static TrStudio.Tests.Unit.Chat.ChatPageTests;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>
/// A film, a clip or a picture out of a chat (REQ-UI-220, REQ-UI-221, REQ-FN-203), clicked through on the real in-process engine. The text models are
/// pretended; the words in Films are compared with the words in the chat.
/// </summary>
public sealed class FilmFromChatTests
{
    private const string Lm = "LM Studio: Test lm-text (q4 gguf)";
    private const string Hindi = "मीरा रात को ट्राम स्टॉप पर बैठी है। देव दो कप चाय लेकर आता है और कहता है, “तुम हर बार देर से आती हो।”\n\nमीरा हँसती है। वह कुछ नहीं कहती।";

    private static readonly string Scenes = CartoonKit.TwoScenes();

    [Fact(DisplayName = "REQ-UI-220 an answer with scenes opens in Films word for word, the look is asked first, and no model is asked again")]
    public async Task AnAnswerWithScenesIsUsedAsItIs()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        vKit.Parts.Lm.Says = _ => [FakeLmStudio.Text(LocalFilmTests.SixShots)];
        var vPage = vKit.Open();
        await ChooseAsync(vPage, Lm);
        await SendAsync(vPage, "Write six shots");
        See(vPage, "chat-assistant", "The Last Tram");

        Assert.Empty(vPage.FindAll("[data-testid=chat-make-live]"));
        await ClickAsync(vPage, "chat-make-film");
        Assert.Equal("/chat", vKit.Address);
        await ClickAsync(vPage, "chat-make-live");
        Assert.Matches("^/cartoon-reels\\?look=live&chat=[0-9a-f-]{36}&messages=2$", vKit.Address);

        var vFilms = vKit.OpenFilms(vKit.Address);
        Assert.Equal(LocalFilmTests.SixShots, Story(vFilms));
        vFilms.WaitForAssertion(() => Assert.Contains("read", vFilms.Find("[data-testid=film-step-story]").TextContent, StringComparison.Ordinal), ChatPageKit.Wait);
        Assert.Contains("6 planned", vFilms.Find("[data-testid=film-step-shots]").TextContent, StringComparison.Ordinal);
        Assert.Empty(vFilms.FindAll("[data-testid=film-write-scenes]"));
        Assert.Contains("Write six shots", vFilms.Find("[data-testid=film-from-chat]").TextContent, StringComparison.Ordinal);
        Assert.StartsWith("/chat?chat=", vFilms.Find("[data-testid=film-from-chat] a").GetAttribute("href"), StringComparison.Ordinal);
        Assert.Single(vKit.Parts.Lm.Asked);
    }

    [Fact(DisplayName = "REQ-FN-203 a Hindi answer without scenes: nothing is sent until Write scenes is pressed, then once to the chat's own model; the scenes can be changed, the words stay, the chat is not changed")]
    public async Task TheChatsModelWritesTheScenes()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        vKit.Parts.Lm.Says = aBody => [FakeLmStudio.Text(IsForScenes(aBody) ? "<think>two scenes</think>Here:\n```json\n" + Scenes + "\n```" : Hindi)];
        var vPage = vKit.Open();
        await ChooseAsync(vPage, Lm);
        await SendAsync(vPage, "एक छोटी कहानी लिखो");
        See(vPage, "chat-assistant", "मीरा");
        await ClickAsync(vPage, "chat-make-film");
        await ClickAsync(vPage, "chat-make-cartoon");
        var vFilms = vKit.OpenFilms(vKit.Address);

        Assert.Equal(Hindi, Story(vFilms));
        vFilms.WaitForAssertion(() => Assert.Equal(Lm, Writer(vFilms).Items.Single(aItem => aItem.Value == Writer(vFilms).Value).Text), ChatPageKit.Wait);
        Assert.Contains("becomes scenes first", vFilms.Find("[data-testid=film-step-story]").TextContent, StringComparison.Ordinal);
        Assert.Empty(vFilms.FindAll("[data-testid=film-missing]"));
        Assert.Equal("Write scenes", vFilms.Find("[data-testid=film-scenes-write]").TextContent.Trim());
        Assert.Single(vKit.Parts.Lm.Asked);

        await ClickAsync(vFilms, "film-scenes-write");
        vFilms.WaitForAssertion(() => Assert.StartsWith("Title: The Lost Kite", Story(vFilms), StringComparison.Ordinal), ChatPageKit.Wait);
        Assert.Contains("Tara: \"यह लो तुम्हारी पतंग\"", Story(vFilms), StringComparison.Ordinal);
        Assert.Empty(vFilms.FindAll("[data-testid=film-write-scenes]"));

        var vAsked = vKit.Parts.Lm.Asked.ToArray();
        Assert.Equal(2, vAsked.Length);
        Assert.Equal("lm-text", vAsked[1]["model"]!.ToString());
        Assert.Contains(Hindi, vAsked[1]["messages"]![1]!["content"]!.ToString(), StringComparison.Ordinal);
        Assert.Empty(vKit.Parts.Engine.Asked);

        await ClickAsync(vFilms, "film-scenes-swap");
        Assert.Equal(Hindi, Story(vFilms));
        await ClickAsync(vFilms, "film-scenes-swap");
        Assert.StartsWith("Title: The Lost Kite", Story(vFilms), StringComparison.Ordinal);

        var vChat = Assert.Single(await ChatsAsync(vKit));
        Assert.Equal(new[] { "एक छोटी कहानी लिखो", Hindi }, vChat.Messages.Select(aMessage => aMessage.Text));
    }

    [Fact(DisplayName = "REQ-UI-220 a whole chat: every message is marked, one can be taken out, and the model gets each marked message word for word with its writer's name")]
    public async Task AWholeChatBecomesAFilm()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        string[] vAnswers = ["Mira waits at the stop.", "Dev brings tea.", "They walk home along the river."];
        var vNow = 0;
        vKit.Parts.Lm.Says = aBody => [FakeLmStudio.Text(IsForScenes(aBody) ? Scenes : vAnswers[vNow++])];
        var vPage = vKit.Open();
        await ChooseAsync(vPage, Lm);
        foreach (var vAsk in new[] { "Begin", "Go on", "And the end?" })
        {
            await SendAsync(vPage, vAsk);
        }

        See(vPage, "chat-assistant", "river", 3);
        await ClickAsync(vPage, "chat-film");
        Assert.Contains("6 of 6 messages are marked.", vPage.Find("[data-testid=chat-film-count]").TextContent, StringComparison.Ordinal);
        Assert.Empty(vPage.FindAll("[data-testid=chat-make]"));
        await vPage.InvokeAsync(() => vPage.FindAll("[data-testid=chat-mark]")[2].Change(false));
        Assert.Contains("5 of 6", vPage.Find("[data-testid=chat-film-count]").TextContent, StringComparison.Ordinal);
        await ClickAsync(vPage, "chat-film-live");
        Assert.EndsWith("&messages=1-2,4-6", vKit.Address, StringComparison.Ordinal);

        var vFilms = vKit.OpenFilms(vKit.Address);
        const string cStory = "[Chat · You]\nBegin\n\n[Chat · Answer]\nMira waits at the stop.\n\n[Chat · Answer]\nDev brings tea.\n\n[Chat · You]\nAnd the end?\n\n[Chat · Answer]\nThey walk home along the river.";
        Assert.Equal(cStory, Story(vFilms));
        vFilms.WaitForAssertion(() => Assert.NotEmpty(vFilms.FindAll("[data-testid=film-scenes-write]")), ChatPageKit.Wait);
        await ClickAsync(vFilms, "film-scenes-write");
        vFilms.WaitForAssertion(() => Assert.StartsWith("Title: The Lost Kite", Story(vFilms), StringComparison.Ordinal), ChatPageKit.Wait);
        var vSent = vKit.Parts.Lm.Asked.Last();
        Assert.Contains(cStory, vSent["messages"]![1]!["content"]!.ToString(), StringComparison.Ordinal);
        Assert.Contains("several messages of a chat", vSent["messages"]![0]!["content"]!.ToString(), StringComparison.Ordinal);
        Assert.Contains("realistic people", vSent["messages"]![0]!["content"]!.ToString(), StringComparison.Ordinal);
        Assert.Equal(4, vKit.Parts.Lm.Asked.Count);
        Assert.Equal(6, Assert.Single(await ChatsAsync(vKit)).Messages.Count);
    }

    [Fact(DisplayName = "REQ-FN-203 a chat that is too long for the model is not sent and not shortened: one sentence, the words stay, and Retry works with a roomier model")]
    public async Task TooLongIsSaid()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vLong = string.Concat(Enumerable.Repeat("मीरा नदी के किनारे चलती है। ", 120));
        vKit.Parts.Lm.Says = aBody => [FakeLmStudio.Text(IsForScenes(aBody) ? Scenes : vLong)];
        vKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4", aContext: 2048)];
        var vFilms = await ToFilmsAsync(vKit);
        var vStory = Story(vFilms);

        await ClickAsync(vFilms, "film-scenes-write");
        vFilms.WaitForAssertion(() => Assert.Contains("This is too long for Test lm-text: it has room for 2,048 tokens", vFilms.Find("[data-testid=film-scenes-problem]").TextContent, StringComparison.Ordinal), ChatPageKit.Wait);
        Assert.Contains("Nothing was sent and nothing was left out.", vFilms.Find("[data-testid=film-scenes-problem]").TextContent, StringComparison.Ordinal);
        Assert.Single(vKit.Parts.Lm.Asked);
        Assert.Equal(vStory, Story(vFilms));

        vKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4", aContext: 32768)];
        await ClickAsync(vFilms, "film-scenes-write");
        vFilms.WaitForAssertion(() => Assert.StartsWith("Title:", Story(vFilms), StringComparison.Ordinal), ChatPageKit.Wait);
        Assert.Contains(vLong.Trim(), vKit.Parts.Lm.Asked.Last()["messages"]![1]!["content"]!.ToString(), StringComparison.Ordinal);
    }

    [Theory(DisplayName = "REQ-FN-203 a model that fails, writes nothing, is cut off or writes no scenes: one sentence, the words stay, nobody else is asked, and Retry works")]
    [InlineData("status", "could not answer", 1)]
    [InlineData("nothing", "wrote nothing", 1)]
    [InlineData("cut", "stopped before it was finished", 1)]
    [InlineData("prose", "could not turn the story into scenes", 2)]
    public async Task AFailureChangesNothing(string aHow, string aSays, int aTries)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vFails = true;
        vKit.Parts.Lm.Says = aBody => [FakeLmStudio.Text(!IsForScenes(aBody) ? Hindi : vFails && aHow == "nothing" ? " " : vFails && aHow == "prose" ? "I would rather talk about it." : Scenes)];
        var vFilms = await ToFilmsAsync(vKit);
        vKit.Parts.Lm.Status = aHow == "status" ? 500 : null;
        vKit.Parts.Lm.RunsOutOfRoom = aHow == "cut";

        await ClickAsync(vFilms, "film-scenes-write");
        vFilms.WaitForAssertion(() => Assert.Contains(aSays, vFilms.Find("[data-testid=film-scenes-problem]").TextContent, StringComparison.Ordinal), ChatPageKit.Wait);
        Assert.Contains("Your story is as it was.", vFilms.Find("[data-testid=film-scenes-problem]").TextContent, StringComparison.Ordinal);
        Assert.Equal(Hindi, Story(vFilms));
        Assert.Equal(1 + aTries, vKit.Parts.Lm.Asked.Count);
        Assert.Empty(vKit.Parts.Engine.Asked);
        await vKit.Parts.Prompt.DidNotReceiveWithAnyArgs().CompleteAsync(null!, null!);

        (vFails, vKit.Parts.Lm.Status, vKit.Parts.Lm.RunsOutOfRoom) = (false, null, false);
        Assert.Equal("Retry", vFilms.Find("[data-testid=film-scenes-write]").TextContent.Trim());
        await ClickAsync(vFilms, "film-scenes-write");
        vFilms.WaitForAssertion(() => Assert.StartsWith("Title:", Story(vFilms), StringComparison.Ordinal), ChatPageKit.Wait);
    }

    [Fact(DisplayName = "REQ-FN-203 Stop ends the writing, the words stay")]
    public async Task StopEndsTheWriting()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        vKit.Parts.Lm.Says = aBody => [FakeLmStudio.Text(IsForScenes(aBody) ? "{" : Hindi)];
        var vFilms = await ToFilmsAsync(vKit);
        vKit.Parts.Lm.Hangs = true;

        var vWriting = vFilms.InvokeAsync(() => vFilms.Find("[data-testid=film-scenes-write]").ClickAsync(new()));
        vFilms.WaitForAssertion(() => Assert.NotEmpty(vFilms.FindAll("[data-testid=film-scenes-stop]")), ChatPageKit.Wait);
        vFilms.WaitForAssertion(() => Assert.Equal(2, vKit.Parts.Lm.Asked.Count), ChatPageKit.Wait);
        Assert.True(vFilms.Find("[data-testid=cartoon-make]").HasAttribute("disabled"));
        await ClickAsync(vFilms, "film-scenes-stop");
        await vWriting.WaitAsync(ChatPageKit.Wait);
        Assert.Contains("Stopped. Your story is as it was.", vFilms.Find("[data-testid=film-scenes-problem]").TextContent, StringComparison.Ordinal);
        Assert.Equal(Hindi, Story(vFilms));
        Assert.False(vFilms.Find("[data-testid=cartoon-make]").HasAttribute("disabled"));
    }

    [Fact(DisplayName = "REQ-FN-203 a typed story goes nowhere by itself; a connected provider is named on the button and gets only the names the story has")]
    public async Task AConnectedProviderIsNamed()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        vKit.Parts.Prompt.CompleteAsync(null!, null!).ReturnsForAnyArgs(new PromptChatCompletionResult { Content = Scenes, Mode = "live" });
        using var vClient = vKit.Client();
        foreach (var vName in new[] { "Gopi", "Secret Person" })
        {
            (await vClient.PostAsJsonAsync(ApiRoutes.Characters, new CharacterUpsertRequest { Name = vName, Description = "A kind person" })).EnsureSuccessStatusCode();
        }

        var vFilms = vKit.OpenFilms("/cartoon-reels?look=cartoon");
        await vFilms.InvokeAsync(() => vFilms.Find("[data-testid=cartoon-story]").Input("Gopi lost his kite."));
        vFilms.WaitForAssertion(() => Assert.NotEmpty(vFilms.FindAll("[data-testid=film-scenes-write]")), ChatPageKit.Wait);
        Assert.Null(Writer(vFilms).Value);
        Assert.True(vFilms.Find("[data-testid=film-scenes-write]").HasAttribute("disabled"));
        await vFilms.InvokeAsync(() => Writer(vFilms).ValueChanged.InvokeAsync(Writer(vFilms).Items.Single(aItem => aItem.Text.Contains("Far Text", StringComparison.Ordinal)).Value));
        Assert.Equal("Write scenes with Far Text", vFilms.Find("[data-testid=film-scenes-write]").TextContent.Trim());
        Assert.Contains("They leave this Mac.", vFilms.Find("[data-testid=film-scenes-line]").TextContent, StringComparison.Ordinal);
        await vKit.Parts.Prompt.DidNotReceiveWithAnyArgs().CompleteAsync(null!, null!);

        await ClickAsync(vFilms, "film-scenes-write");
        vFilms.WaitForAssertion(() => Assert.StartsWith("Title:", Story(vFilms), StringComparison.Ordinal), ChatPageKit.Wait);
        var vSent = JsonSerializer.Serialize(vKit.Parts.Prompt.ReceivedCalls().Single().GetArguments()[0]);
        Assert.Contains("Gopi lost his kite.", vSent, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret Person", vSent, StringComparison.Ordinal);
        Assert.Empty(vKit.Parts.Lm.Asked);
        Assert.Empty(vKit.Parts.Engine.Asked);
    }

    [Fact(DisplayName = "REQ-FN-200 a saved key that cannot be unlocked stops only its own provider, which says why; LM Studio and this app still answer")]
    public async Task ALockedKeyStopsOnlyItsProvider()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        const string cLocked = "A stored provider key could not be unlocked on this computer. Enter the key again on Registry & providers.";
        vKit.Parts.Keys.RetrieveAsync(vKit.Parts.Row.Id).ReturnsForAnyArgs<string?>(_ => throw new InvalidOperationException(cLocked));
        var vEngine = (IChatStudio)vKit.Host.Services.GetService(typeof(IChatStudio))!;

        var vModels = await vEngine.GetModelsAsync(ChatKit.User);

        Assert.Equal(cLocked, vModels.Single(aModel => aModel.Choice.Provider == StudioChatProvider.Connected).Problem?.Message);
        Assert.Null(vModels.Single(aModel => aModel.Choice.Provider == StudioChatProvider.LmStudio).Problem);
        var vPage = vKit.Open();
        await ChooseAsync(vPage, Lm);
        await SendAsync(vPage, "Hello");
        See(vPage, "chat-assistant", "Good morning");
        using var vClient = vKit.Client();
        var vAnswer = (await (await vClient.PostAsJsonAsync($"{ApiRoutes.CartoonReels}/scenes", new { text = "Mira waits.", model = ChatKit.Connected })).Content.ReadFromJsonAsync<FilmScenesAnswer>())!;
        Assert.Equal((null, cLocked), (vAnswer.Text, vAnswer.Problem));
        await vKit.Parts.Prompt.DidNotReceiveWithAnyArgs().CompleteAsync(null!, null!);
    }

    [Fact(DisplayName = "REQ-FN-203 a model inside this app gets room for the scenes, more than for an answer in Chat, and what it writes arrives as it is")]
    public async Task AModelInThisAppWritesAsItLikes()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        const string cBlunt = "{\"title\":\"Blunt\",\"language\":\"English\",\"scenes\":[{\"people\":[\"Mira\"],\"place\":\"A bar\",\"action\":\"Mira slams the glass down, drunk and bleeding.\",\"lines\":[[\"Mira\",\"Go to hell, you damned liar!\"]]}]}";
        vKit.Parts.Engine.Says = [cBlunt];
        using var vClient = vKit.Client();

        var vReply = await vClient.PostAsJsonAsync($"{ApiRoutes.CartoonReels}/scenes", new { text = "Mira is angry.", cartoon = false, model = vKit.Parts.ThisApp });

        var vAnswer = (await vReply.Content.ReadFromJsonAsync<FilmScenesAnswer>())!;
        Assert.Equal("Title: Blunt\nLanguage: English\n\nScene 1\nPeople: Mira\nPlace: A bar\nAction: Mira slams the glass down, drunk and bleeding.\nMira: \"Go to hell, you damned liar!\"", vAnswer.Text);
        var vAsked = Assert.Single(vKit.Parts.Engine.Asked);
        Assert.InRange(vAsked.AnswerTokens!.Value, 1025, 4096);
        Assert.Empty(vKit.Parts.Lm.Asked);
    }

    [Fact(DisplayName = "REQ-FN-203 a story with scenes, an empty one and a request without a model send nothing")]
    public async Task NothingIsSentWithoutAReason()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vClient = vKit.Client();
        foreach (var (vText, vModel, vSays) in new (string, StudioChatModelChoice?, string)[] { (LocalFilmTests.SixShots, ChatKit.LmStudio, "has scenes already"), (" ", ChatKit.LmStudio, "Put in a story first"), ("Mira waits.", null, "Choose who writes the scenes first") })
        {
            var vAnswer = (await (await vClient.PostAsJsonAsync($"{ApiRoutes.CartoonReels}/scenes", new { text = vText, model = vModel })).Content.ReadFromJsonAsync<FilmScenesAnswer>())!;
            Assert.Null(vAnswer.Text);
            Assert.Contains(vSays, vAnswer.Problem, StringComparison.Ordinal);
        }

        Assert.Empty(vKit.Parts.Lm.Asked);
    }

    [Fact(DisplayName = "REQ-UI-221 Make a video and Make a picture open the studio with the answer's own words and the picture of that exchange")]
    public async Task AVideoOrAPictureOutOfAnAnswer()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        vKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4", aVision: true)];
        vKit.Parts.Lm.Says = _ => [FakeLmStudio.Text("A red kite flies over the roof.")];
        using var vClient = vKit.Client();
        var vSaved = await (await vClient.PostAsJsonAsync("/api/v1/images/uploads", new ImageUploadRequest { Kind = "image", Base64Content = Convert.ToBase64String(Dot) })).Content.ReadFromJsonAsync<JsonObject>();
        var vPicture = vSaved!["assetId"]!.GetValue<Guid>();
        var vChat = (await (await vClient.PostAsJsonAsync($"{ApiRoutes.StudioChat}/sessions", new StudioChatSessionRequest { Model = ChatKit.LmStudio })).Content.ReadFromJsonAsync<StudioChatSession>())!;
        var vEngine = (IChatStudio)vKit.Host.Services.GetService(typeof(IChatStudio))!;
        await ChatKit.ToListAsync(vEngine.SendAsync(vChat.SessionId, new StudioChatSendRequest { Text = "What is here?", PictureAssetIds = [vPicture] }, ChatKit.User));
        await ChatKit.ToListAsync(vEngine.SendAsync(vChat.SessionId, new StudioChatSendRequest { Text = "And without it?" }, ChatKit.User));

        foreach (var (vAnswer, vButton, vTo) in new[]
        {
            (0, "chat-make-video", $"/video?prompt=A%20red%20kite%20flies%20over%20the%20roof.&picture={vPicture}"),
            (0, "chat-make-picture", $"/image?prompt=A%20red%20kite%20flies%20over%20the%20roof.&picture={vPicture}"),
            (1, "chat-make-video", "/video?prompt=A%20red%20kite%20flies%20over%20the%20roof."),
        })
        {
            var vPage = vKit.Open();
            See(vPage, "chat-assistant", "A red kite", 2);
            await vPage.InvokeAsync(() => vPage.FindAll($"[data-testid={vButton}]")[vAnswer].ClickAsync(new()));
            Assert.Equal($"{vTo}&chat={vChat.SessionId}", vKit.Address);
        }

        Assert.Equal(2, vKit.Parts.Lm.Asked.Count);
    }

    [Fact(DisplayName = "REQ-UI-220 the link back opens that very chat, not the newest; a chat that was deleted is said, in Chat and in Films")]
    public async Task TheLinkBackOpensThatChat()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vClient = vKit.Client();
        var vOld = await ChatAsync(vKit, "The old chat");
        await ChatAsync(vKit, "The new chat");

        See(vKit.Open($"/chat?chat={vOld}"), "chat-user", "The old chat");

        (await vClient.DeleteAsync($"{ApiRoutes.StudioChat}/sessions/{vOld}")).EnsureSuccessStatusCode();
        var vPage = vKit.Open($"/chat?chat={vOld}");
        See(vPage, "chat-note", "not there any more");
        See(vPage, "chat-user", "The new chat");
        var vFilms = vKit.OpenFilms($"/cartoon-reels?look=live&chat={vOld}&messages=1-2");
        Assert.Contains("That chat is not there any more", vFilms.Find("[data-testid=cartoon-message]").TextContent, StringComparison.Ordinal);
        Assert.Equal(string.Empty, Story(vFilms));
    }

    [Theory(DisplayName = "REQ-UI-220 when a marked message is not in the chat, no part of it is taken, and that is said")]
    [InlineData("1-9")]
    [InlineData("")]
    [InlineData("x")]
    public async Task NoPartIsTakenByMistake(string aPlaces)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vChat = await ChatAsync(vKit, "Hello");
        var vFilms = vKit.OpenFilms($"/cartoon-reels?look=live&chat={vChat}&messages={aPlaces}");
        Assert.Contains("no story was taken", vFilms.Find("[data-testid=cartoon-message]").TextContent, StringComparison.Ordinal);
        Assert.Equal(string.Empty, Story(vFilms));
        Assert.Empty(vFilms.FindAll("[data-testid=film-from-chat]"));
    }

    private static bool IsForScenes(JsonObject aBody) => aBody["messages"]![0]!["content"]!.ToString().StartsWith("You turn a story into the scenes", StringComparison.Ordinal);

    private static string Story(IRenderedComponent<CartoonReels> aFilms) => aFilms.Find("[data-testid=cartoon-story]").GetAttribute("value") ?? string.Empty;

    private static StudioSelect Writer(IRenderedComponent<CartoonReels> aFilms) => aFilms.FindComponents<StudioSelect>().Single(aSelect => aSelect.Instance.TestId == "film-scenes-model").Instance;

    private static async Task ClickAsync<TPage>(IRenderedComponent<TPage> aPage, string aId) where TPage : class, Microsoft.AspNetCore.Components.IComponent
    {
        aPage.WaitForAssertion(() => Assert.False(aPage.Find($"[data-testid={aId}]").HasAttribute("disabled")), ChatPageKit.Wait);
        await aPage.InvokeAsync(() => aPage.Find($"[data-testid={aId}]").ClickAsync(new())).WaitAsync(ChatPageKit.Wait);
    }

    /// <summary>One question and its answer with LM Studio, in a new chat.</summary>
    private static async Task<Guid> ChatAsync(ChatPageKit aKit, string aQuestion)
    {
        var vEngine = (IChatStudio)aKit.Host.Services.GetService(typeof(IChatStudio))!;
        var vChat = await vEngine.CreateSessionAsync(new StudioChatSessionRequest { Model = ChatKit.LmStudio }, ChatKit.User);
        await ChatKit.ToListAsync(vEngine.SendAsync(vChat.SessionId, new StudioChatSendRequest { Text = aQuestion }, ChatKit.User));
        return vChat.SessionId;
    }

    private static async Task<IRenderedComponent<CartoonReels>> ToFilmsAsync(ChatPageKit aKit)
    {
        var vFilms = aKit.OpenFilms($"/cartoon-reels?look=live&chat={await ChatAsync(aKit, "Tell me a story")}&messages=2");
        vFilms.WaitForAssertion(() => Assert.NotEmpty(vFilms.FindAll("[data-testid=film-scenes-write]")), ChatPageKit.Wait);
        return vFilms;
    }

    private static async Task<IReadOnlyList<StudioChatSession>> ChatsAsync(ChatPageKit aKit)
    {
        var vEngine = (IChatStudio)aKit.Host.Services.GetService(typeof(IChatStudio))!;
        var vAll = new List<StudioChatSession>();
        foreach (var vChat in await vEngine.GetSessionsAsync(null, ChatKit.User))
        {
            vAll.Add(await vEngine.GetSessionAsync(vChat.SessionId, ChatKit.User));
        }

        return vAll;
    }
}
