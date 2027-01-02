using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.PromptChat;
using TrStudio.Engine.Domain.Rag;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Cartoons;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>
/// The exact request that leaves the Mac for a connected text provider (REQ-FN-203, BRD-393): one instruction, the user's words, and one call for one
/// click. The provider is a listener on this computer; the real connected text service and TechieRag's real client send to it.
/// </summary>
public sealed class ConnectedRequestTests
{
    private const string Plain = "Mira waits for a tram that never comes. Dev brings her tea.";

    [Fact(DisplayName = "REQ-FN-203 Write scenes at a connected provider: one request, the scene instruction is its only system message, the story is the only other one")]
    public async Task ScenesHaveOneInstruction()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vFar = new FarText(CartoonKit.TwoScenes());
        vFar.Answers(vKit);
        using var vClient = vKit.Client();

        var vAnswer = await (await vClient.PostAsJsonAsync($"{ApiRoutes.CartoonReels}/scenes", new { Text = Plain, Cartoon = false, Model = ChatKit.Connected })).Content.ReadFromJsonAsync<JsonObject>();

        Assert.StartsWith("Title:", vAnswer!["text"]!.GetValue<string>(), StringComparison.Ordinal);
        var vSent = Assert.Single(vFar.Asked);
        Assert.Equal(["system", "user"], Roles(vSent));
        Assert.StartsWith("You turn a story into the scenes", Text(vSent, 0), StringComparison.Ordinal);
        Assert.DoesNotContain("generation prompt", vSent.ToJsonString(), StringComparison.Ordinal);
        Assert.Contains(Plain, Text(vSent, 1), StringComparison.Ordinal);
    }

    [Theory(DisplayName = "BRD-393 an ordinary question to a connected provider: the chat's own instruction is the only system message, and none is added when the chat has none")]
    [InlineData(null)]
    [InlineData("Answer in one short sentence.")]
    public async Task ChatHasOnlyItsOwnInstruction(string? aInstruction)
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vFar = new FarText("The tram is late.");
        vFar.Answers(vKit);
        using var vClient = vKit.Client();
        var vChat = (await (await vClient.PostAsJsonAsync($"{ApiRoutes.StudioChat}/sessions", new StudioChatSessionRequest { Model = ChatKit.Connected, Instructions = aInstruction })).Content.ReadFromJsonAsync<StudioChatSession>())!;

        // As the page sends it: the request names the model the page showed.
        using var vAnswer = await vClient.PostAsJsonAsync($"{ApiRoutes.StudioChat}/sessions/{vChat.SessionId}/ask", new { Model = ChatKit.Connected, Request = new StudioChatSendRequest { Text = "Where is the tram?" } });
        Assert.True(vAnswer.IsSuccessStatusCode, await vAnswer.Content.ReadAsStringAsync());
        for (var vWait = 0; vWait < 100 && vFar.Asked.IsEmpty; vWait++)
        {
            await Task.Delay(50);
        }

        var vSent = Assert.Single(vFar.Asked);
        Assert.DoesNotContain("prompt-crafting", vSent.ToJsonString(), StringComparison.Ordinal);
        Assert.True(Roles(vSent).Count(aRole => aRole == "system") <= 1, vSent.ToJsonString());
        Assert.Equal("Where is the tram?", Text(vSent, Roles(vSent).Length - 1));
        if (aInstruction is not null)
        {
            Assert.Contains(aInstruction, Text(vSent, 0), StringComparison.Ordinal);
        }
    }

    [Fact(DisplayName = "REQ-FN-203 a connected provider that writes no scenes is not asked a second time by itself; the next click asks once more")]
    public async Task OneCallForOneClick()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vFar = new FarText("I am sorry, I can not do that.");
        vFar.Answers(vKit);
        using var vClient = vKit.Client();
        for (var vClick = 1; vClick <= 2; vClick++)
        {
            var vAnswer = await (await vClient.PostAsJsonAsync($"{ApiRoutes.CartoonReels}/scenes", new { Text = Plain, Cartoon = false, Model = ChatKit.Connected })).Content.ReadFromJsonAsync<JsonObject>();
            Assert.Null(vAnswer!["text"]);
            Assert.NotEmpty(vAnswer["problem"]!.GetValue<string>());
            Assert.True(vAnswer["canRetry"]!.GetValue<bool>());
            Assert.Equal(vClick, vFar.Asked.Count);
        }
    }

    private static string[] Roles(JsonObject aSent) => [.. aSent["messages"]!.AsArray().Select(aOne => aOne!["role"]!.GetValue<string>())];

    private static string Text(JsonObject aSent, int aIndex) => aSent["messages"]![aIndex]!["content"]!.ToString();

    /// <summary>TEST ONLY: a provider of the OpenAI kind on this computer, which keeps what it was sent.</summary>
    private sealed class FarText : IDisposable
    {
        private readonly LocalListener objHere = LocalListener.Start();
        private readonly string strAnswer;

        public FarText(string aAnswer)
        {
            strAnswer = aAnswer;
            _ = Task.Run(LoopAsync);
        }

        public ConcurrentQueue<JsonObject> Asked { get; } = new();

        /// <summary>The app's connected text service is the real one, and its provider is this listener.</summary>
        public void Answers(ChatPageKit aKit)
        {
            var vRegistry = Substitute.For<IRegistryRepository>();
            vRegistry.GetAsync(null!).ReturnsForAnyArgs(new RegistryModel { Id = "far-text", DisplayName = "Far Text", Task = GenerationTaskType.TextChat, IsEnabled = true, Endpoint = objHere.Root + "/v1", ChatModel = "far-1" });
            var vKeys = Substitute.For<IKeyStore>();
            vKeys.RetrieveAsync(null!).ReturnsForAnyArgs("test-key-not-a-real-one");
            var vReal = new PromptChatService(vRegistry, vKeys, Substitute.For<ILlmTokenTracker>(), Substitute.For<IHttpClientFactory>(), new RagOptions { SyntheticFallback = false }, NullLogger<PromptChatService>.Instance);
            aKit.Parts.Prompt.CompleteAsync(null!, null!).ReturnsForAnyArgs(aCall => vReal.CompleteAsync(aCall.ArgAt<PromptChatCompletionRequest>(0), aCall.ArgAt<string>(1), aCall.ArgAt<CancellationToken>(2)));
        }

        public void Dispose() => objHere.Dispose();

        private async Task LoopAsync()
        {
            try
            {
                while (true)
                {
                    var vCall = await objHere.Listener.GetContextAsync();
                    Asked.Enqueue((await JsonNode.ParseAsync(vCall.Request.InputStream))!.AsObject());
                    var vBytes = Encoding.UTF8.GetBytes(new JsonObject
                    {
                        ["model"] = "far-1",
                        ["choices"] = new JsonArray(new JsonObject { ["index"] = 0, ["finish_reason"] = "stop", ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = strAnswer } }),
                        ["usage"] = new JsonObject { ["prompt_tokens"] = 5, ["completion_tokens"] = 5, ["total_tokens"] = 10 },
                    }.ToJsonString());
                    vCall.Response.ContentType = "application/json";
                    await vCall.Response.OutputStream.WriteAsync(vBytes);
                    vCall.Response.Close();
                }
            }
            catch (Exception vException) when (vException is System.Net.HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                // The test is over.
            }
        }
    }
}
