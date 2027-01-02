using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>The routes in the shape the frozen contract gives them, and streams that end.</summary>
public sealed class ChatRouteTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact(DisplayName = "REQ-UI-216 a message starts a stream whose pages are numbered and end once; another user gets NotFound everywhere")]
    public async Task AStreamIsReadByNumber()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        using var vMine = vKit.Client();
        using var vTheirs = vKit.Client("somebody-else");
        var vSession = await (await vMine.PostAsJsonAsync($"{ApiRoutes.StudioChat}/sessions", new StudioChatSessionRequest { Model = ChatKit.LmStudio })).Content.ReadFromJsonAsync<StudioChatSession>(Json);
        var vRoute = $"{ApiRoutes.StudioChat}/sessions/{vSession!.SessionId}";
        var vStarted = await (await vMine.PostAsJsonAsync($"{vRoute}/messages", new StudioChatSendRequest { Text = "Hello" })).Content.ReadFromJsonAsync<StudioStreamStarted>(Json);
        var vEvents = $"{vRoute}/answers/{vStarted!.StreamId}/events";

        var vAll = new List<StudioChatEvent>();
        var vPage = new StudioEventPage<StudioChatEvent>([], 0, false);
        for (var vTry = 0; vTry < 200 && !vPage.Ended; vTry++)
        {
            vPage = (await vMine.GetFromJsonAsync<StudioEventPage<StudioChatEvent>>($"{vEvents}?after={vPage.Next}", Json))!;
            vAll.AddRange(vPage.Events);
            await Task.Delay(20);
        }

        Assert.Equal(Enumerable.Range(1, vAll.Count).Select(aNumber => (long)aNumber), vAll.Select(aEvent => aEvent.Sequence));
        Assert.Equal((StudioChatEventKind.Completed, "Good morning"), (vAll[^1].Kind, vAll[^1].Message!.Text));
        Assert.True((await vMine.GetFromJsonAsync<StudioEventPage<StudioChatEvent>>($"{vEvents}?after={vPage.Next}", Json))!.Ended);

        foreach (var vAsked in new[] { vRoute, vEvents, $"{vRoute}/details", $"{vRoute}/export?kind=Json" })
        {
            await IsAsync(await vTheirs.GetAsync(vAsked), HttpStatusCode.NotFound, StudioErrorCode.NotFound);
        }

        await IsAsync(await vTheirs.PostAsJsonAsync($"{vRoute}/messages", new StudioChatSendRequest { Text = "x" }), HttpStatusCode.NotFound, StudioErrorCode.NotFound);
        await IsAsync(await vTheirs.PostAsync($"{vRoute}/stop", null), HttpStatusCode.NotFound, StudioErrorCode.NotFound);
        await IsAsync(await vTheirs.DeleteAsync(vRoute), HttpStatusCode.NotFound, StudioErrorCode.NotFound);
        Assert.Equal(HttpStatusCode.NoContent, (await vMine.DeleteAsync(vRoute)).StatusCode);
    }

    [Fact(DisplayName = "REQ-UI-216 failures come back as a StudioError with the contract's status, and without a sign-in nothing is answered")]
    public async Task FailuresHaveTheirStatus()
    {
        await using var vKit = await ChatPageKit.StartAsync();
        vKit.Parts.Lm.Hangs = true;
        using var vMine = vKit.Client();
        var vSession = await (await vMine.PostAsJsonAsync($"{ApiRoutes.StudioChat}/sessions", new StudioChatSessionRequest { Model = ChatKit.LmStudio })).Content.ReadFromJsonAsync<StudioChatSession>(Json);
        var vMessages = $"{ApiRoutes.StudioChat}/sessions/{vSession!.SessionId}/messages";
        await IsAsync(await vMine.PostAsJsonAsync(vMessages, new StudioChatSendRequest()), HttpStatusCode.BadRequest, StudioErrorCode.InvalidRequest);
        await IsAsync(await vMine.PostAsJsonAsync(vMessages, new StudioChatSendRequest { Text = "x", Effort = "high" }), HttpStatusCode.Conflict, StudioErrorCode.InputNotSupported);
        vKit.Parts.Lm.Models = [FakeLmStudio.Model("lm-text", "gguf", "q4", aTools: true)];
        await IsAsync(await vMine.PostAsJsonAsync(vMessages, new StudioChatSendRequest { Text = "x", AllowedTools = ["search-chats"] }), HttpStatusCode.Forbidden, StudioErrorCode.PermissionDenied);
        Assert.Equal(HttpStatusCode.OK, (await vMine.PostAsJsonAsync(vMessages, new StudioChatSendRequest { Text = "x" })).StatusCode);
        await IsAsync(await vMine.PostAsJsonAsync(vMessages, new StudioChatSendRequest { Text = "y" }), HttpStatusCode.Conflict, StudioErrorCode.InUse);
        Assert.True(await (await vMine.PostAsync($"{ApiRoutes.StudioChat}/sessions/{vSession.SessionId}/stop", null)).Content.ReadFromJsonAsync<bool>(Json));

        vMine.DefaultRequestHeaders.Authorization = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await vMine.GetAsync($"{ApiRoutes.StudioChat}/sessions")).StatusCode);
    }

    [Fact(DisplayName = "REQ-UI-216 a stream nobody reads for five minutes is ended and dropped, and what was written is saved")]
    public async Task AnUnreadStreamIsDropped()
    {
        await using var vKit = new ChatKit();
        vKit.Lm.Hangs = true;
        var vSession = await vKit.OpenAsync();
        var vClock = new HandClock();
        await using var vStreams = new ChatStreams(vClock);
        var vStream = await vStreams.StartAsync(vSession.SessionId, ChatKit.User, aStop => vKit.Chat.SendAsync(vSession.SessionId, new StudioChatSendRequest { Text = "Hello" }, ChatKit.User, aStop));
        await UntilAsync(() => Task.FromResult(vStreams.Read(vSession.SessionId, vStream, 0, ChatKit.User).Events.Any(aEvent => aEvent.Kind == StudioChatEventKind.Text)));

        vClock.Ring();
        Assert.Equal(StudioErrorCode.NotFound, Assert.Throws<StudioContractException>(() => vStreams.Read(vSession.SessionId, vStream, 0, ChatKit.User)).Error.Code);
        await UntilAsync(async () => (await vKit.Chat.GetSessionAsync(vSession.SessionId, ChatKit.User)).Messages.Any(aMessage => aMessage is { Role: "assistant", IsWhole: false, Text: "Good " }));
        await vKit.Chat.DeleteSessionAsync(vSession.SessionId, ChatKit.User);
    }

    private static async Task UntilAsync(Func<Task<bool>> aIsThere)
    {
        for (var vTry = 0; vTry < 250; vTry++)
        {
            if (await aIsThere())
            {
                return;
            }

            await Task.Delay(20);
        }

        Assert.Fail("It did not come in 5 seconds.");
    }

    private static async Task IsAsync(HttpResponseMessage aResponse, HttpStatusCode aStatus, StudioErrorCode aCode)
    {
        Assert.Equal(aStatus, aResponse.StatusCode);
        Assert.Equal(aCode, (await aResponse.Content.ReadFromJsonAsync<StudioError>(Json))!.Code);
    }

    /// <summary>A clock whose timers ring when the test says so.</summary>
    private sealed class HandClock : TimeProvider
    {
        private readonly List<Action> objTimers = [];

        public void Ring() => objTimers.ForEach(aTimer => aTimer());

        public override ITimer CreateTimer(TimerCallback aCallback, object? aState, TimeSpan aDueTime, TimeSpan aPeriod)
        {
            objTimers.Add(() => aCallback(aState));
            return new Still();
        }

        private sealed class Still : ITimer
        {
            public bool Change(TimeSpan aDueTime, TimeSpan aPeriod) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
