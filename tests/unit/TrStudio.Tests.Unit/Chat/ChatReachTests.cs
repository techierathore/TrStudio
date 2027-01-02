using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TechieRag;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Cost;
using TrStudio.Engine.Domain.Image;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Progress;
using TrStudio.Engine.Domain.Providers;
using TrStudio.Engine.Domain.Rag;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Domain.Venice;
using TrStudio.Engine.Providers;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Cartoons;
using TrStudio.Tests.Unit.Venice;
using TrStudioUI.Navigation;
using TrStudioUI.Pages.Cartoons;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>Where the words and pictures of a chat may go (REQ-UI-220, REQ-UI-221, REQ-FN-203), checked where a job or a question is sent, and what stays in Films.</summary>
public sealed class ChatReachTests
{
    private static readonly RegistryModel VeniceWords = new() { Id = "venice-words", DisplayName = "Venice Words", Task = GenerationTaskType.TextChat, ProviderKind = ProviderKind.TextLlm, IsEnabled = true, Endpoint = "https://api.venice.ai/api/v1", ChatModel = "v-1" };

    private static ChatKit Kit(Action<IServiceCollection>? aMore = null)
    {
        var vKit = new ChatKit(aMore: aMore);
        vKit.Registry.ListAsync(true).ReturnsForAnyArgs([vKit.Row, VeniceWords]);
        vKit.Registry.GetAsync("venice-words", Arg.Any<CancellationToken>()).Returns(VeniceWords);
        vKit.Keys.RetrieveAsync("venice-words", Arg.Any<CancellationToken>()).Returns("test-key-not-a-real-one");
        return vKit;
    }

    private static RegistryModel Model(ProviderKind aKind) => new() { Id = "m-" + aKind, DisplayName = "Model " + aKind, Task = GenerationTaskType.TextToImage, ProviderKind = aKind, IsEnabled = true, IsReady = true, Params = [new ModelParamSpec { Key = "prompt", Type = "text", Required = true }] };

    private static string Words(Guid? aChat) => ChatMaterial.With("{\"prompt\":\"a lamp\"}", aChat);

    [Fact(DisplayName = "REQ-UI-221 words of a chat go to this Mac or to the provider chosen in that chat now, and to no other; typed words are free")]
    public async Task OnlyTheChatsOwnProvider()
    {
        await using var vKit = Kit();
        var vRule = vKit.Services.GetRequiredService<IChatReachRule>();
        var vHere = (await vKit.OpenAsync()).SessionId;
        var vVenice = (await vKit.OpenAsync(new StudioChatModelChoice { Provider = StudioChatProvider.Connected, ModelId = "venice-words" })).SessionId;

        foreach (var vKind in new[] { ProviderKind.Venice, ProviderKind.RunPod, ProviderKind.HeyGen })
        {
            Assert.Null(await vRule.RefusalAsync(Model(vKind), Words(null), ChatKit.User));
            Assert.Contains("is not the provider chosen in that chat. Nothing was sent.", await vRule.RefusalAsync(Model(vKind), Words(vHere), ChatKit.User), StringComparison.Ordinal);
            Assert.NotNull(await vRule.RefusalAsync(Model(vKind), Words(Guid.NewGuid()), ChatKit.User));
        }

        Assert.Null(await vRule.RefusalAsync(Model(ProviderKind.Venice), Words(vVenice), ChatKit.User));
        Assert.Contains("RunPod is not the provider chosen in that chat (Venice is)", await vRule.RefusalAsync(Model(ProviderKind.RunPod), Words(vVenice), ChatKit.User), StringComparison.Ordinal);
        Assert.NotNull(await vRule.RefusalAsync(Model(ProviderKind.Venice), Words(vVenice), "somebody-else"));
        foreach (var vChat in new Guid?[] { null, vHere, vVenice })
        {
            Assert.Null(await vRule.RefusalAsync(Model(ProviderKind.OnnxLocal), Words(vChat), ChatKit.User));
        }

        // The choice of now counts, not the one of the moment the studio was opened.
        await vKit.Chat.ChooseModelAsync(vVenice, ChatKit.LmStudio, ChatKit.User);
        Assert.NotNull(await vRule.RefusalAsync(Model(ProviderKind.Venice), Words(vVenice), ChatKit.User));
    }

    [Theory(DisplayName = "REQ-UI-221 who a provider is goes by its address: a text model somebody named Venice at another address is not Venice, and Venice is Venice whatever its model is called")]
    [InlineData("Venice", "https://text.example.com/v1", false)]
    [InlineData("venice", "https://api.venice.ai.example.com/api/v1", false)]
    [InlineData("Venice", "http://api.venice.ai/api/v1", false)]
    [InlineData("Words of mine", "https://api.venice.ai/api/v1", true)]
    public async Task VeniceIsAnAddress(string aName, string aAddress, bool aIsVenice)
    {
        await using var vKit = Kit();
        var vRow = new RegistryModel { Id = "named", DisplayName = aName, Task = GenerationTaskType.TextChat, ProviderKind = ProviderKind.TextLlm, IsEnabled = true, Endpoint = aAddress, ChatModel = "v-1" };
        vKit.Registry.ListAsync(true).ReturnsForAnyArgs([vKit.Row, vRow]);
        vKit.Registry.GetAsync("named", Arg.Any<CancellationToken>()).Returns(vRow);
        vKit.Keys.RetrieveAsync("named", Arg.Any<CancellationToken>()).Returns("test-key-not-a-real-one");
        var vChat = (await vKit.OpenAsync(new StudioChatModelChoice { Provider = StudioChatProvider.Connected, ModelId = "named" })).SessionId;

        var vNo = await vKit.Services.GetRequiredService<IChatReachRule>().RefusalAsync(Model(ProviderKind.Venice), Words(vChat), ChatKit.User);

        Assert.Equal(aIsVenice, vNo is null);
        Assert.True(aIsVenice || vNo!.Contains($"({aName} at {new Uri(aAddress).Host} is)", StringComparison.Ordinal), vNo);
    }

    [Theory(DisplayName = "REQ-UI-221 an own machine is this Mac or one on the home network: a ComfyUI computer on the internet gets nothing of a chat, rented or not")]
    [InlineData("http://127.0.0.1:8188", true)]
    [InlineData("http://192.168.1.20:8188", true)]
    [InlineData("http://studio.local:8188", true)]
    [InlineData("https://comfy.example.com", false)]
    [InlineData("http://203.0.113.9:8188", false)]
    public async Task OwnIsAnAddressToo(string aAddress, bool aIsOwn)
    {
        await using var vKit = Kit();
        var vHere = (await vKit.OpenAsync()).SessionId;
        var vServer = new TrStudio.Engine.Domain.Comfy.ComfyServerContext(Guid.NewGuid(), "Card", aAddress, string.Empty, string.Empty);
        var vServers = Substitute.For<TrStudio.Engine.Domain.Comfy.IComfyServerResolver>();
        vServers.ResolveAsync(null, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(vServer);
        var vRule = ActivatorUtilities.CreateInstance<ChatReachRule>(vKit.Services, vServers);

        var vNo = await vRule.RefusalAsync(Model(ProviderKind.ComfyUi), Words(vHere), ChatKit.User);

        Assert.Equal(aIsOwn, vNo is null);
        Assert.True(aIsOwn || vNo!.Contains("Nothing was sent.", StringComparison.Ordinal), vNo);
    }

    [Theory(DisplayName = "REQ-UI-221 the address a ComfyUI job is sent to is the one that is asked about: a computer that moved to the internet after the first check gets nothing of a chat; typed words go where the computer is")]
    [InlineData(true, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public async Task ComfyUiMovesBeforeTheSending(bool aFromChat, bool aIsInTheList, bool aIsMoved)
    {
        const string cOwn = "http://192.168.1.20:8188", cFar = "https://comfy.example.com";
        var (vOptions, vServers, vId) = (new ComfyUiOptions { BaseUrl = cOwn }, Substitute.For<IComfyServerResolver>(), Guid.NewGuid());
        var vAddress = cOwn;
        vServers.ResolveAsync(null, Arg.Any<CancellationToken>()).ReturnsForAnyArgs(_ => aIsInTheList ? new ComfyServerContext(vId, "Card", vAddress, string.Empty, string.Empty) : null);
        await using var vKit = Kit(aServices => aServices.AddSingleton(vServers).AddSingleton(vOptions));
        var vModel = Model(ProviderKind.ComfyUi);
        vModel.WorkflowRef = vId.ToString();
        vKit.Registry.GetAsync(vModel.Id, Arg.Any<CancellationToken>()).Returns(vModel);
        var vWorkflows = Substitute.For<IComfyWorkflowRepository>();
        vWorkflows.GetVersionAsync(vId, Arg.Any<CancellationToken>()).Returns(new ComfyWorkflowVersion
        {
            VersionId = vId, GraphJson = "{\"6\":{\"class_type\":\"CLIPTextEncode\",\"inputs\":{\"text\":\"\"}}}", MappedParamsJson = "[{\"key\":\"prompt\",\"type\":\"string\",\"nodeInput\":\"6.text\"}]",
        });

        // Without a list the one address of the settings changes while the job already waits for its turn.
        var vDoor = new ComfyDoor(() => vOptions.BaseUrl = aIsMoved && !aIsInTheList ? cFar : vOptions.BaseUrl);
        var vProvider = ActivatorUtilities.CreateInstance<ComfyUiProvider>(vKit.Services, vWorkflows, new ComfyGraphBuilder(), new ComfyDependencyScanner(new ComfyWorkflowParser()), vDoor, new ComfyRunGate());
        var vParams = Words(aFromChat ? (await vKit.OpenAsync()).SessionId : null);
        Assert.Null(await vKit.Services.GetRequiredService<IChatReachRule>().RefusalAsync(vModel, vParams, ChatKit.User));

        vAddress = aIsMoved ? cFar : cOwn;
        var vJob = new GenerationJob { JobId = Guid.NewGuid(), UserId = ChatKit.User, ModelId = vModel.Id, Task = vModel.Task, ParamsJson = vParams, CreatedUtc = DateTime.UtcNow };
        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        var vEnd = await vProvider.GetStatusAsync(vJob.JobId, CancellationToken.None);
        for (var vTry = 0; vTry < 1500 && vEnd.State == JobState.Running; vTry++)
        {
            await Task.Delay(10);
            vEnd = await vProvider.GetStatusAsync(vJob.JobId, CancellationToken.None);
        }

        Assert.Equal(JobState.Failed, vEnd.State);
        var vWords = vDoor.Seen.Where(aOne => aOne.Body.Contains("a lamp", StringComparison.Ordinal)).Select(aOne => aOne.Host).ToList();
        if (aFromChat && aIsInTheList && aIsMoved)
        {
            Assert.Empty(vDoor.Seen);
            Assert.True(vEnd.NothingOrdered);
            Assert.Contains("on the internet, not one of your own. Nothing was sent.", vEnd.FailureMessage, StringComparison.Ordinal);
            return;
        }

        // One address for the whole job: the one that was asked about.
        var vHost = new Uri(aFromChat ? cOwn : cFar).Host;
        Assert.Equal([vHost], vWords);
        Assert.All(vDoor.Seen, aOne => Assert.Equal(vHost, aOne.Host));
    }

    /// <summary>TEST ONLY: a ComfyUI at whatever address is called. It takes a job and says that it failed; something happens when it is called first.</summary>
    private sealed class ComfyDoor(Action aFirst) : HttpMessageHandler, IHttpClientFactory
    {
        private int objCalls;

        public System.Collections.Concurrent.ConcurrentQueue<(string Host, string Body)> Seen { get; } = new();

        public HttpClient CreateClient(string aName) => new(this, false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            Seen.Enqueue((aRequest.RequestUri!.Host, aRequest.Content is null ? string.Empty : await aRequest.Content.ReadAsStringAsync(aCancellationToken)));
            if (Interlocked.Increment(ref objCalls) == 1)
            {
                aFirst();
            }

            var vPath = aRequest.RequestUri.AbsolutePath;
            var vSays = vPath.StartsWith("/queue", StringComparison.Ordinal) ? "{\"queue_running\":[],\"queue_pending\":[]}"
                : vPath.StartsWith("/prompt", StringComparison.Ordinal) ? "{\"prompt_id\":\"p-1\",\"number\":1,\"node_errors\":{}}"
                : vPath.StartsWith("/history", StringComparison.Ordinal) ? "{\"p-1\":{\"status\":{\"status_str\":\"error\",\"completed\":false,\"messages\":[]},\"outputs\":{}}}" : "{}";
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(vSays, System.Text.Encoding.UTF8, "application/json") };
        }
    }

    [Theory(DisplayName = "REQ-UI-221 the address a Venice order is sent to is the one that is asked about: when it became another one after the first check, nothing of a chat goes there; typed words do")]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    public async Task VeniceMovesBeforeTheSending(bool aIsClip, bool aFromChat, bool aIsMoved)
    {
        using var vVenice = new VeniceTestKit();
        var vAddress = VeniceWords.Endpoint!;
        vVenice.ProviderKeys.GetInfoAsync("Venice", Arg.Any<CancellationToken>()).Returns(_ => new ProviderKeyInfo { ProviderName = "Venice", IsEnabled = true, BaseUrl = vAddress });
        var vReader = new VeniceConnectionReader(vVenice.ProviderKeys, vVenice.KeyStore);
        await using var vKit = Kit(aServices => aServices.AddSingleton<IVeniceConnectionReader>(vReader));
        var vModel = vVenice.AddModel(aIsClip ? GenerationTaskType.TextToVideo : GenerationTaskType.TextToImage, "v-made-up");
        var vProvider = ActivatorUtilities.CreateInstance<VeniceProvider>(vKit.Services, vVenice.Registry, vReader, new VeniceClient(vVenice.HttpClientFactory), new VeniceAssetIo(vVenice.Assets, vVenice.Characters, vVenice.AssetStorage, new ImageProcessor()), vVenice.SafetyPolicy);
        var vParams = Words(aFromChat ? (await vKit.OpenAsync(new StudioChatModelChoice { Provider = StudioChatProvider.Connected, ModelId = "venice-words" })).SessionId : null);
        Assert.Null(await vKit.Services.GetRequiredService<IChatReachRule>().RefusalAsync(vModel, vParams, ChatKit.User));

        vAddress = aIsMoved ? "https://venice.example.com/api/v1" : vAddress;
        var vJob = VeniceTestKit.Job(vModel, vParams);
        vJob.UserId = ChatKit.User;
        await vProvider.SubmitAsync(vJob, CancellationToken.None);

        var vEnd = await vProvider.GetStatusAsync(vJob.JobId, CancellationToken.None);
        Assert.Equal(JobState.Failed, vEnd.State);
        if (aFromChat && aIsMoved)
        {
            Assert.Empty(vVenice.Handler.Requests);
            Assert.True(vEnd.NothingOrdered);
            Assert.Contains("is not the provider chosen in that chat", vEnd.FailureMessage, StringComparison.Ordinal);
            Assert.Contains("Nothing was sent.", vEnd.FailureMessage, StringComparison.Ordinal);
            return;
        }

        Assert.Contains(vVenice.Handler.Requests, aRequest => aRequest.Body?.Contains("a lamp", StringComparison.Ordinal) == true);
        Assert.All(vVenice.Handler.Requests, aRequest => Assert.Equal(new Uri(vAddress).Host, aRequest.Uri.Host));
    }

    [Theory(DisplayName = "REQ-UI-221 a studio's request and a repeated one are checked when they are sent: a refused one makes no job and reaches nobody")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARefusedJobReachesNobody(bool aRepeated)
    {
        await using var vKit = Kit();
        var vHere = (await vKit.OpenAsync()).SessionId;
        var vVenice = (await vKit.OpenAsync(new StudioChatModelChoice { Provider = StudioChatProvider.Connected, ModelId = "venice-words" })).SessionId;
        var (vJobs, vLog, vCatalog, vResolver, vQueue, vProvider, vLedger, vSafety) = (Substitute.For<IJobRepository>(), Substitute.For<IGenerationLogRepository>(), Substitute.For<IModelCatalogService>(), Substitute.For<IProviderResolver>(), Substitute.For<IJobQueue>(), Substitute.For<IGenerationProvider>(), Substitute.For<ISpendLedger>(), Substitute.For<ISafetyPipeline>());
        var vCost = new CostOptions();
        vLedger.EvaluateAsync(0m).ReturnsForAnyArgs(new SpendGuardResult(0m, vCost.MonthlyCapUsd, 0m, false, false, null));
        vSafety.PreCheckAsync(null!).ReturnsForAnyArgs(SafetyDecision.Allow());
        vCatalog.GetVisibleAsync(null!).ReturnsForAnyArgs(Model(ProviderKind.Venice));
        vResolver.Resolve(null!).ReturnsForAnyArgs(vProvider);
        vProvider.EstimateCostAsync(null!, default).ReturnsForAnyArgs(0m);
        var vSender = new JobOrchestrator(vJobs, Substitute.For<IAssetRepository>(), vLog, vCatalog, vResolver, vQueue, Substitute.For<IProgressNotifier>(), Substitute.For<ICostEstimator>(), vLedger, vSafety, vCost, NullLogger<JobOrchestrator>.Instance, aChatReach: vKit.Services.GetRequiredService<IChatReachRule>());

        async Task SendAsync(Guid? aChat)
        {
            if (!aRepeated)
            {
                await vSender.SubmitAsync(new JobSubmitRequest { ModelId = "m-Venice", Task = GenerationTaskType.TextToImage, Tier = GenerationTier.Premium, ParamsJson = Words(aChat) }, ChatKit.User);
                return;
            }

            var vRow = new GenerationLogEntry { LogId = Guid.NewGuid(), UserId = ChatKit.User, ModelId = "m-Venice", Tier = GenerationTier.Premium, ParamsJson = Words(aChat) };
            vLog.GetAsync(vRow.LogId, ChatKit.User, Arg.Any<CancellationToken>()).Returns(vRow);
            Assert.NotNull(await vSender.ReproduceAsync(vRow.LogId, ChatKit.User));
        }

        var vNo = await Assert.ThrowsAsync<ArgumentException>(() => SendAsync(vHere));
        Assert.Contains("Nothing was sent.", vNo.Message, StringComparison.Ordinal);
        Assert.Empty(vQueue.ReceivedCalls());
        Assert.DoesNotContain(vJobs.ReceivedCalls(), aCall => aCall.GetMethodInfo().Name == nameof(IJobRepository.InsertAsync));

        await SendAsync(vVenice);
        await SendAsync(null);
        Assert.Equal(2, vQueue.ReceivedCalls().Count());
    }

    [Fact(DisplayName = "REQ-FN-203 scenes for a story from a chat: another provider on the internet is refused by the engine and gets nothing; the chat's own one is asked")]
    public async Task ScenesGoOnlyToTheChatsProvider()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        vKit.Parts.Prompt.CompleteAsync(null!, null!).ReturnsForAnyArgs(new PromptChatCompletionResult { Content = CartoonKit.TwoScenes(), Mode = "live" });
        using var vClient = vKit.Client();
        async Task<JsonObject> WriteAsync(StudioChatModelChoice? aChatModel, Guid? aGone = null)
        {
            var vChat = aGone ?? (aChatModel is null ? (Guid?)null : (await (await vClient.PostAsJsonAsync($"{ApiRoutes.StudioChat}/sessions", new StudioChatSessionRequest { Model = aChatModel })).Content.ReadFromJsonAsync<StudioChatSession>())!.SessionId);
            return (await (await vClient.PostAsJsonAsync($"{ApiRoutes.CartoonReels}/scenes", new { Text = "Gopi lost his kite.", Cartoon = true, Model = ChatKit.Connected, FromChat = vChat is { } vId ? new FilmFromChat(vId, "A chat") : null })).Content.ReadFromJsonAsync<JsonObject>())!;
        }

        foreach (var vNo in new[] { await WriteAsync(ChatKit.LmStudio), await WriteAsync(null, Guid.NewGuid()) })
        {
            Assert.Null(vNo["text"]);
            Assert.Contains("Far Text is not the model chosen in that chat. Nothing was sent.", vNo["problem"]!.GetValue<string>(), StringComparison.Ordinal);
        }

        await vKit.Parts.Prompt.DidNotReceiveWithAnyArgs().CompleteAsync(null!, null!);
        Assert.NotNull((await WriteAsync(ChatKit.Connected))["text"]);
        Assert.NotNull((await WriteAsync(null))["text"]);
        await vKit.Parts.Prompt.ReceivedWithAnyArgs(2).CompleteAsync(null!, null!);
    }

    [Theory(DisplayName = "REQ-FN-203 TechieRag's own repeats are off for a provider on the internet and stay for the user's own machines")]
    [InlineData("https://api.example.test/v1", true)]
    [InlineData("https://api.anthropic.com", true)]
    [InlineData("not an address", true)]
    [InlineData("http://127.0.0.1:1234/v1", false)]
    [InlineData("http://localhost:1234/v1", false)]
    [InlineData("http://192.168.1.20:1234/v1", false)]
    public void OnlineIsAskedOnce(string aAddress, bool aOnce)
    {
        var vBuilder = new TechieRagBuilder();
        var (vBefore, vAfter) = (-1, -1);
        vBuilder.WithResilience(aTries => vBefore = aTries.MaxRetries);
        TextCalls.AskOnceOnline(vBuilder, aAddress);
        vBuilder.WithResilience(aTries => vAfter = aTries.MaxRetries);
        Assert.True(vBefore > 0);
        Assert.Equal(aOnce ? 0 : vBefore, vAfter);
    }

    [Theory(DisplayName = "REQ-UI-221 a studio's button names who gets the words, and a chat's words may go only where the chat allows")]
    [InlineData(ProviderKind.Venice, " with Venice", true, false)]
    [InlineData(ProviderKind.RunPod, " with RunPod", false, false)]
    [InlineData(ProviderKind.HeyGen, " with HeyGen", false, false)]
    [InlineData(ProviderKind.OnnxLocal, "", true, true)]
    [InlineData(ProviderKind.TechieRag, "", true, true)]
    [InlineData(ProviderKind.ComfyUi, "", true, true)]
    public void TheButtonNamesThePlace(ProviderKind aKind, string aWith, bool aMayFromVenice, bool aMayFromThisMac)
    {
        var vPlace = StudioPlace.Of(new CatalogModelResponse { Id = "m", DisplayName = "M", ProviderKind = aKind });
        Assert.Equal(aWith, vPlace.With);
        Assert.Equal(aMayFromVenice, new StudioChat(Guid.NewGuid(), "Venice").May(vPlace));
        Assert.Equal(aMayFromThisMac, new StudioChat(Guid.NewGuid(), null).May(vPlace));
    }

    [Fact(DisplayName = "REQ-UI-220 what is begun in Films is kept in the window for its user only, and is gone after signing out")]
    public async Task SigningOutForgetsTheFilm()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vWindow = new SignedInWindow();
        await LeaveAsync(vKit.OpenFilms("/cartoon-reels?look=live", vWindow), "A lamp stands on a table.");
        Assert.Equal("A lamp stands on a table.", Story(vKit.OpenFilms("/cartoon-reels", vWindow)));
        Assert.Equal(string.Empty, Story(vKit.OpenFilms("/cartoon-reels")));
        Assert.Equal(string.Empty, Story(vKit.OpenFilms("/cartoon-reels", new SignedInWindow { UserId = "another" })));
        vWindow.UserId = "another";
        Assert.Equal(string.Empty, Story(vKit.OpenFilms("/cartoon-reels", vWindow)));
        vWindow.UserId = ChatKit.User;

        typeof(CartoonReels).Assembly.GetType("TrStudioUI.Pages.Cartoons.FilmDrafts", true)!.GetMethod("Forget")!.Invoke(null, [vWindow]);
        Assert.Equal(string.Empty, Story(vKit.OpenFilms("/cartoon-reels", vWindow)));

        // Sign out does that before the session ends.
        var vMenu = File.ReadAllText(Path.Combine(TrStudio.Tests.Unit.Venice.RepoPaths.Root, "src", "TrStudioUI", "Layout", "MainLayout.razor"));
        var vOut = vMenu[vMenu.IndexOf("Task SignOutAsync()", StringComparison.Ordinal)..];
        Assert.InRange(vOut.IndexOf("FilmDrafts.Forget(AuthSession)", StringComparison.Ordinal), 1, vOut.IndexOf("AuthSession.ClearAsync()", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "REQ-UI-220 no story is replaced without a way back: the typed one and the chat's one can both be brought back after a third took their place, and one goes only when it is thrown away")]
    public async Task EveryStoryAsideIsKept()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        vKit.Parts.Lm.Says = _ => [FakeLmStudio.Text("Mira waits at the stop.")];
        using var vClient = vKit.Client();
        var vSession = (await (await vClient.PostAsJsonAsync($"{ApiRoutes.StudioChat}/sessions", new StudioChatSessionRequest { Model = ChatKit.LmStudio })).Content.ReadFromJsonAsync<StudioChatSession>())!;
        await ChatKit.ToListAsync(((IChatStudio)vKit.Host.Services.GetService(typeof(IChatStudio))!).SendAsync(vSession.SessionId, new StudioChatSendRequest { Text = "Write a story" }, ChatKit.User));
        var vWindow = new SignedInWindow();
        await LeaveAsync(vKit.OpenFilms("/cartoon-reels?look=live", vWindow), "A lamp stands on a table.");

        var vFilms = vKit.OpenFilms($"/cartoon-reels?look=live&chat={vSession.SessionId}&messages=2", vWindow);
        Assert.Equal("Mira waits at the stop.", Story(vFilms));
        Assert.Single(vFilms.FindAll("[data-testid=film-aside]"));
        await vFilms.InvokeAsync(() => vFilms.Find("[data-testid=film-clear]").Click());
        Assert.Equal(string.Empty, Story(vFilms));
        Assert.Equal(2, vFilms.FindAll("[data-testid=film-aside]").Count);

        // Each comes back whole; what stood there instead is kept too.
        foreach (var vStory in new[] { "A lamp stands on a table.", "Mira waits at the stop.", "A lamp stands on a table." })
        {
            var vAt = vFilms.FindAll("[data-testid=film-aside]").ToList().FindIndex(aRow => aRow.TextContent.Contains(vStory[..10], StringComparison.Ordinal));
            Assert.True(vAt >= 0, vStory);
            await vFilms.InvokeAsync(() => vFilms.FindAll("[data-testid=film-bring-back]")[vAt].Click());
            vFilms.WaitForAssertion(() => Assert.Equal(vStory, Story(vFilms)), ChatPageKit.Wait);
            Assert.Single(vFilms.FindAll("[data-testid=film-aside]"));
            Assert.Equal(vStory.StartsWith("Mira", StringComparison.Ordinal), vFilms.FindAll("[data-testid=film-from-chat]").Count == 1);
        }

        // Leaving the page keeps both, and only the button throws one away.
        await vFilms.InvokeAsync(() => ((IDisposable)vFilms.Instance).Dispose());
        vFilms = vKit.OpenFilms("/cartoon-reels", vWindow);
        Assert.Equal("A lamp stands on a table.", Story(vFilms));
        await vFilms.InvokeAsync(() => vFilms.Find("[data-testid=film-aside-remove]").Click());
        Assert.Empty(vFilms.FindAll("[data-testid=film-aside]"));
        Assert.Equal("A lamp stands on a table.", Story(vFilms));
    }

    private static async Task LeaveAsync(IRenderedComponent<CartoonReels> aFilms, string aStory)
    {
        await aFilms.InvokeAsync(() => aFilms.Find("[data-testid=cartoon-story]").Input(aStory));
        await aFilms.InvokeAsync(() => ((IDisposable)aFilms.Instance).Dispose());
    }

    private static string Story(IRenderedComponent<CartoonReels> aFilms) => aFilms.Find("[data-testid=cartoon-story]").GetAttribute("value") ?? string.Empty;
}
