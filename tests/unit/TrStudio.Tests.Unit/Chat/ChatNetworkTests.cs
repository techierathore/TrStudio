using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Net;
using Bunit;
using Microsoft.AspNetCore.Components;
using NSubstitute;
using TrStudio.Models.Contracts;
using TrStudio.Tests.Unit.Media;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>
/// REQ-NFR-039 (BRD-395): every connection this program opens and every name it looks up are recorded while the page is used by clicks on the real
/// in-process engine. Runs alone, so no other test's connections are counted.
/// </summary>
[Collection(NetworkWatchCollection.Name)]
public sealed class ChatNetworkTests
{
    [Fact(DisplayName = "REQ-NFR-039 a whole visit to Chat in local mode makes zero calls outside this Mac: both local providers, speech in and out, memory, a persona, tools, compare, export, a failure and an import full of addresses")]
    public async Task LocalChatCallsNobodyOutside()
    {
        using var vWatch = new Watch();
        await using var vKit = await ChatPageKit.StartAsync();
        (vKit.Voice.Hears, vKit.Voice.Speaks) = ("How are you", [[1, 0]]);
        vKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4", aTools: true)];
        vKit.Parts.Lm.Says = aBody => aBody["tools"] is not null && aBody["messages"]!.AsArray().Last()!["role"]!.ToString() != "tool"
            ? [FakeLmStudio.Tool("c", "search-chats", "{\"words\":\"kite\"}")] : [FakeLmStudio.Text("Good morning")];
        var vPage = vKit.Open();
        await ChatPageTests.ChooseAsync(vPage, "LM Studio: Test lm-text (q4 gguf)");
        await ChatPageTests.SpeakAnswersAsync(vPage);
        await ChatPageTests.SendAsync(vPage, "Look at https://outside.example.test/page and tell me");
        ChatPageTests.See(vPage, "chat-assistant", "Good morning");
        for (var vTry = 0; vTry < 200 && vKit.Script.Invocations["play"].Count == 0; vTry++)
        {
            await Task.Delay(20);
        }

        Assert.NotEmpty(vKit.Script.Invocations["play"]);

        await vPage.Find("[data-testid=chat-tab-memory]").ClickAsync(new());
        await vPage.Find("[data-testid=chat-memory-text]").InputAsync(new ChangeEventArgs { Value = "See https://outside.example.test/memory" });
        await vPage.Find("[data-testid=chat-remember]").ClickAsync(new());
        ChatPageTests.See(vPage, "chat-memory-line", "outside.example.test/memory");
        await vPage.Find("[data-testid=chat-tab-people]").ClickAsync(new());
        await vPage.Find("[data-testid=chat-persona-name]").InputAsync(new ChangeEventArgs { Value = "Asha" });
        await vPage.Find("[data-testid=chat-persona-text]").InputAsync(new ChangeEventArgs { Value = "You know https://outside.example.test/card" });
        await vPage.Find("[data-testid=chat-persona-save]").ClickAsync(new());
        ChatPageTests.See(vPage, "chat-people", "Asha");
        await vPage.Find("[data-testid=chat-tab-files]").ClickAsync(new());
        await vPage.Find("[data-testid=chat-export-text]").ClickAsync(new());
        ChatPageTests.See(vPage, "chat-exported", "Saved at");
        await vPage.Find("[data-testid=chat-tab-tools]").ClickAsync(new());
        await vPage.Find("[data-testid=chat-tool-search-chats]").ClickAsync(new());
        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=chat-use-tools]")), ChatPageKit.Wait);
        await vPage.Find("[data-testid=chat-use-tools]").ClickAsync(new());
        await ChatPageTests.SendAsync(vPage, "Search", false);
        ChatPageTests.See(vPage, "chat-tool-question", "Search my other chats");
        await vPage.Find("[data-testid=chat-tool-yes]").ClickAsync(new());
        ChatPageTests.See(vPage, "chat-assistant", "Good morning", 2);

        var vTalking = vPage.Find("[data-testid=chat-microphone]").ClickAsync(new());
        ChatPageTests.See(vPage, "chat-microphone", "Done talking");
        await vPage.Find("[data-testid=chat-microphone]").ClickAsync(new());
        await vTalking.WaitAsync(ChatPageKit.Wait);

        await ChatPageTests.ChooseAsync(vPage, "This app: Small text onnx r1 (r1 onnx)");
        Assert.Empty(vPage.FindAll("[data-testid=chat-use-tools]"));
        await ChatPageTests.SendAsync(vPage, "And you?");
        ChatPageTests.See(vPage, "chat-assistant", "From this app", 3);

        await vPage.Find("[data-testid=chat-tab-compare]").ClickAsync(new());
        await ChatPageTests.PickAsync(vPage, "chat-compare-first", "This app: Small text onnx r1 (r1 onnx)");
        await ChatPageTests.PickAsync(vPage, "chat-compare-second", "LM Studio: Test lm-text (q4 gguf)");
        await vPage.Find("[data-testid=chat-compare-question]").InputAsync(new ChangeEventArgs { Value = "Which?" });
        await vPage.Find("[data-testid=chat-compare-ask]").ClickAsync(new());
        ChatPageTests.See(vPage, "chat-compare-side", "From this app");
        ChatPageTests.See(vPage, "chat-compare-side", "Good morning", 2);

        vKit.Parts.Engine.LoadFails = new StudioError(StudioErrorCode.EngineFailed, "It could not be loaded.", true);
        await ChatPageTests.SendAsync(vPage, "Again");
        ChatPageTests.See(vPage, "chat-error", "could not be loaded");

        await vPage.Find("[data-testid=chat-tab-files]").ClickAsync(new());
        ChatPageTests.Pick(vPage, "conversations.json", """
            [{"uuid":"1","name":"Old","chat_messages":[{"sender":"human","text":"Open https://outside.example.test/a ![x](https://outside.example.test/x.png) <img src='https://outside.example.test/y.png'>","files":[{"file_name":"https://outside.example.test/z.pdf"}]},{"sender":"assistant","text":"No."}]}]
            """);
        ChatPageTests.See(vPage, "chat-import-result", "1 chat from Claude with 2 messages");
        await vPage.FindAll("[data-testid=chat-open]").Single(aButton => aButton.TextContent.Contains("Old", StringComparison.Ordinal)).ClickAsync(new());
        ChatPageTests.See(vPage, "chat-user", "outside.example.test/x.png");
        Assert.Empty(vPage.FindAll(".chat-thread img"));

        // The recorder works: it saw the talk with the fake LM Studio on this Mac.
        Assert.NotEmpty(vWatch.Connections);
        Assert.All(vWatch.Connections, aAddress => Assert.True(IPAddress.IsLoopback(aAddress), $"{aAddress} is outside this Mac"));
        Assert.Empty(vWatch.Names);
        await vKit.Parts.Prompt.DidNotReceiveWithAnyArgs().CompleteAsync(null!, null!);
    }

    [Fact(DisplayName = "REQ-NFR-039 a remote choice is named on the model line and on every button that sends to it")]
    public async Task ARemoteChoiceIsNamed()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        var vPage = vKit.Open();
        Assert.Equal("Send", vPage.Find("[data-testid=chat-send]").TextContent.Trim());
        await ChatPageTests.ChooseAsync(vPage, "Connected: Far Text · leaves this Mac");
        Assert.Equal("Send to Far Text", vPage.Find("[data-testid=chat-send]").TextContent.Trim());
        ChatPageTests.See(vPage, "chat-model-line", "They leave this Mac.");
        await ChatPageTests.SendAsync(vPage, "Hello");
        ChatPageTests.See(vPage, "chat-assistant", "From the connected one");
        Assert.Equal("Answer again to Far Text", vPage.Find("[data-testid=chat-retry]").TextContent.Trim());
        await vPage.Find("[data-testid=chat-tab-compare]").ClickAsync(new());
        await ChatPageTests.PickAsync(vPage, "chat-compare-first", "Connected: Far Text · leaves this Mac");
        ChatPageTests.See(vPage, "chat-compare-ask", "sends to Far Text");
    }

    /// <summary>Records the address of every connection that is started and every name that is looked up.</summary>
    private sealed class Watch : EventListener
    {
        public ConcurrentQueue<IPAddress> Connections { get; } = new();

        public ConcurrentQueue<string> Names { get; } = new();

        protected override void OnEventSourceCreated(EventSource aSource)
        {
            if (aSource.Name is "System.Net.Sockets" or "System.Net.NameResolution")
            {
                EnableEvents(aSource, EventLevel.Informational);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs aEvent)
        {
            var vText = aEvent.Payload?.Count > 0 ? aEvent.Payload[0]?.ToString() ?? string.Empty : string.Empty;
            if (aEvent.EventName == "ConnectStart")
            {
                var vBytes = vText[(vText.IndexOf('{') + 1)..vText.IndexOf('}')].Split(',').Select(byte.Parse).ToArray();
                Connections.Enqueue(new IPAddress(vText.StartsWith("InterNetworkV6", StringComparison.Ordinal) ? vBytes[6..22] : vBytes[2..6]));
            }
            else if (aEvent.EventName == "ResolutionStart" && vText.Length > 0)
            {
                // An empty name is this Mac's own: the test's own listener (FakeLmStudio) looks it up when it starts.
                Names.Enqueue(vText);
            }
        }
    }
}
