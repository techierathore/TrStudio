using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Threading.Channels;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Chat;
using TrStudio.InProcess;
using TrStudio.InProcess.Hosting;
using TrStudio.InProcess.Routes;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.StudioContracts;
using TrStudioUI.Auth;
using TrStudioUI.Pages.Cartoons;
using TrStudioUI.Pages.Chat;
using TrStudioUI.Services;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>
/// TEST ONLY: the Chat page on the real in-process engine, wired as the integration window would wire it: the module is registered, its routes are
/// mapped, and copies 2 and 3 are stand-ins. LM Studio is a loopback fake on a private port.
/// </summary>
internal sealed class ChatPageKit : IAsyncDisposable
{
    public const string ScriptPath = "./_content/TrStudioUI/Pages/Chat/ChatPage.razor.js";
    private readonly List<BunitContext> objPages = [];

    private ChatPageKit(ChatKit aParts, EngineHost aHost) => (Parts, Host) = (aParts, aHost);

    public ChatKit Parts { get; }

    public EngineHost Host { get; }

    public TalkingVoice Voice { get; private init; } = new();

    /// <summary>A request whose address holds these words waits until the task is done.</summary>
    public (string Words, Task Until)? Holds { get; set; }

    /// <summary>How many requests were held since it was last set to 0.</summary>
    public int Held { get; set; }

    /// <summary>A request whose address ends so is answered with an error and does nothing.</summary>
    public string? Fails { get; set; }

    /// <summary>Only requests of this kind fail; null for all.</summary>
    public HttpMethod? FailsOnly { get; set; }

    /// <summary>What the browser says about the microphone; null lets it run.</summary>
    public string? Microphone { get; set; }

    /// <summary>The page's calls to its script, by name.</summary>
    public BunitJSModuleInterop Script { get; private set; } = default!;

    public static async Task<ChatPageKit> StartAsync(string? aLmAddress = null)
    {
        var vParts = new ChatKit(aLmAddress: aLmAddress);
        var vVoice = new TalkingVoice();
        var vHost = EngineHost.Create(new EngineHostOptions
        {
            DataFolder = Path.Combine(vParts.Folder, "library"),
            KeyProtector = new CountingKeyProtector(),
            StartWorkers = false,
            ExtraSettings = new Dictionary<string, string?> { ["Chat:LmStudio"] = vParts.LmAddress },
            ConfigureServices = aServices =>
            {
                aServices.AddSingleton<IStudioModelLibrary>(vParts.Library);
                aServices.AddSingleton<IHeavyModelQueue>(vParts.Queue);
                aServices.AddSingleton<ILocalTextEngine>(vParts.Engine);
                aServices.AddSingleton<IStudioVoiceService>(vVoice);

                // One connected provider that answers from a stand-in, so nothing can leave this Mac in a test.
                aServices.AddSingleton(vParts.Prompt);
                aServices.AddSingleton(vParts.Registry);
                aServices.AddSingleton(vParts.Keys);
                aServices.AddStudioChatModule();
            },
            MapExtraRoutes = aApp => VoiceRoutes.Map(aApp.MapStudioChatEndpoints()),
        });
        await vHost.StartAsync();
        return new ChatPageKit(vParts, vHost) { Voice = vVoice };
    }

    public HttpClient Client(string aUserId = ChatKit.User)
    {
        var vToken = "t-" + Guid.NewGuid().ToString("N");
        Host.Sessions.SignIn(vToken, aUserId, null, UserRole.Creator);
        var vClient = new HttpClient(new Gate(this) { InnerHandler = new InProcessEngineHandler(Host) }, disposeHandler: true) { BaseAddress = InProcessEngineHandler.BaseAddress };
        vClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", vToken);
        return vClient;
    }

    /// <summary>Opens the page, in a window of its own when none is given.</summary>
    /// <param name="aAddress">The address, as another page would open it.</param>
    /// <param name="aWindow">The window it was open in before, with the user who is signed in there now.</param>
    public IRenderedComponent<ChatPage> Open(string aAddress = "/chat", SignedInWindow? aWindow = null, bool aWait = true)
    {
        var vPage = Show<ChatPage>(aAddress, aWindow ?? new SignedInWindow());
        if (aWait)
        {
            vPage.WaitForAssertion(() => Assert.Empty(vPage.FindAll(".chat-skeleton")), Wait);
        }

        return vPage;
    }

    /// <summary>Opens Films in a window of its own, at the address a button of the Chat page goes to.</summary>
    public IRenderedComponent<CartoonReels> OpenFilms(string aAddress, SignedInWindow? aWindow = null)
    {
        var vPage = Show<CartoonReels>(aAddress, aWindow ?? new SignedInWindow());
        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=cartoon-story]")), Wait);
        return vPage;
    }

    /// <summary>Where the window that was opened last is now.</summary>
    public string Address => new Uri(objPages[^1].Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri).PathAndQuery;

    private IRenderedComponent<TPage> Show<TPage>(string aAddress, SignedInWindow vSession) where TPage : class, Microsoft.AspNetCore.Components.IComponent
    {
        var vWindow = new BunitContext();
        objPages.Add(vWindow);
        vWindow.JSInterop.Mode = JSRuntimeMode.Loose;
        Script = vWindow.JSInterop.SetupModule(ScriptPath);
        Script.Mode = JSRuntimeMode.Loose;
        Script.Setup<string?>("startMicrophone", _ => true).SetResult(Microphone);
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => Client(vSession.UserId));
        vWindow.Services.AddSingleton(vFactory);
        vWindow.Services.AddSingleton<IAuthSession>(vSession);
        vWindow.Services.AddSingleton(Substitute.For<IFileReveal>());
        vWindow.Services.AddTrBlazeUIPrimitives();
        vWindow.Services.AddScoped<ToastService>();
        vWindow.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo(aAddress);
        return vWindow.Render<TPage>();
    }

    public static TimeSpan Wait { get; } = TimeSpan.FromSeconds(6);

    /// <summary>The user speaks: the page's script hands a piece of sound to the page.</summary>
    public void Hear(byte[] aSound)
    {
        var vPage = Script.Invocations["startMicrophone"][^1].Arguments[0]!;
        var vVoice = vPage.GetType().GetProperty("Value")!.GetValue(vPage)!;
        vVoice.GetType().GetMethod("OnSound")!.Invoke(vVoice, [aSound]);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var vPage in objPages)
        {
            await vPage.DisposeAsync();
        }

        await Host.DisposeAsync();
        await Parts.DisposeAsync();
    }

    private sealed class Gate(ChatPageKit aKit) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            if (aKit.Holds is { } vHold && aRequest.RequestUri!.PathAndQuery.Contains(vHold.Words, StringComparison.Ordinal))
            {
                aKit.Held++;
                await vHold.Until.WaitAsync(aCancellationToken);
            }

            return aKit.Fails is { } vEnd && aRequest.RequestUri!.AbsolutePath.EndsWith(vEnd, StringComparison.Ordinal) && (aKit.FailsOnly ?? aRequest.Method) == aRequest.Method
                ? new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError) { Content = JsonContent.Create(new StudioError(StudioErrorCode.EngineFailed, "It could not be saved: test.", true)) }
                : await base.SendAsync(aRequest, aCancellationToken);
        }
    }
}

/// <summary>TEST ONLY: one window of the app with whoever is signed in there now. It stays when a page is left.</summary>
internal sealed class SignedInWindow : IAuthSession
{
    public string UserId { get; set; } = ChatKit.User;

    /// <summary>What has to end before the session says who is signed in. In the Mac app it says so at once.</summary>
    public Task Reads { get; set; } = Task.CompletedTask;

    public async Task<AuthSessionState?> GetAsync()
    {
        await Reads;
        return new AuthSessionState("t", "r", UserId, UserRole.Creator, "/");
    }

    public Task<string?> GetTokenAsync() => Task.FromResult<string?>("t");

    /// <summary>What has to end before the sign-in is read.</summary>
    public Task Loads { get; set; } = Task.CompletedTask;

    public async Task<bool> EnsureLoadedAsync()
    {
        await Loads;
        return true;
    }

    public Task SetAsync(LoginResponse aSession, string? aEmail = null) => Task.CompletedTask;

    public Task ClearAsync() => Task.CompletedTask;
}

/// <summary>TEST ONLY: the voice stand-in, which can also go on speaking until it is interrupted.</summary>
internal sealed class TalkingVoice : IStudioVoiceService
{
    private readonly StandInVoice objVoice = new();
    private readonly TaskCompletionSource objInterrupted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string? Hears { get => objVoice.Hears; set => objVoice.Hears = value; }

    public IReadOnlyList<byte[]>? Speaks { get => objVoice.Speaks; set => objVoice.Speaks = value; }

    public bool GoesOn { get; set; }

    public Task<StudioVoiceStatus> GetStatusAsync(CancellationToken aCancellationToken = default) => objVoice.GetStatusAsync(aCancellationToken);

    public Task<StudioVoiceStatus> StartAsync(CancellationToken aCancellationToken = default) => objVoice.StartAsync(aCancellationToken);

    public Task<StudioVoiceStatus> StopAsync(CancellationToken aCancellationToken = default) => objVoice.StopAsync(aCancellationToken);

    public IAsyncEnumerable<StudioListenEvent> ListenAsync(StudioListenRequest aRequest, IAsyncEnumerable<ReadOnlyMemory<byte>> aAudio, string aUserId, CancellationToken aCancellationToken = default) =>
        objVoice.ListenAsync(aRequest, aAudio, aUserId, aCancellationToken);

    public async IAsyncEnumerable<StudioSpeakEvent> SpeakAsync(StudioSpeakRequest aRequest, string aUserId, [EnumeratorCancellation] CancellationToken aCancellationToken = default)
    {
        await foreach (var vEvent in objVoice.SpeakAsync(aRequest, aUserId, aCancellationToken))
        {
            if (vEvent.IsLast && GoesOn)
            {
                await objInterrupted.Task.WaitAsync(aCancellationToken);
                yield return new StudioSpeakEvent { Sequence = vEvent.Sequence, Kind = StudioSpeakEventKind.Interrupted };
                yield break;
            }

            yield return vEvent;
        }
    }

    public Task<bool> InterruptAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        objInterrupted.TrySetResult();
        return objVoice.InterruptAsync(aSessionId, aUserId, aCancellationToken);
    }
}

/// <summary>TEST ONLY: copy 3's voice routes in the shape the contract gives them, over the voice stand-in.</summary>
internal static class VoiceRoutes
{
    public static void Map(WebApplication aApp)
    {
        var vGroup = aApp.MapGroup(ApiRoutes.StudioVoice).RequireAuthorization();
        var vStreams = new ConcurrentDictionary<Guid, ConcurrentQueue<IStudioEvent>>();
        var vSound = new ConcurrentDictionary<Guid, Channel<ReadOnlyMemory<byte>>>();
        vGroup.MapPost(StudioRoutes.VoiceListen, (StudioListenRequest aRequest, ClaimsPrincipal aUser, IStudioVoiceService aVoice) =>
        {
            var vId = Guid.NewGuid();
            var vPieces = vSound[vId] = Channel.CreateUnbounded<ReadOnlyMemory<byte>>();
            return Results.Ok(Start(vStreams, vId, aVoice.ListenAsync(aRequest, vPieces.Reader.ReadAllAsync(), User(aUser))));
        });
        vGroup.MapPost(StudioRoutes.VoiceListenAudio, (Guid aStreamId, StudioListenAudio aSound) =>
        {
            vSound[aStreamId].Writer.TryWrite(aSound.Audio);
            if (aSound.IsLast)
            {
                vSound[aStreamId].Writer.TryComplete();
            }

            return Results.NoContent();
        });
        vGroup.MapGet(StudioRoutes.VoiceListenEvents, (Guid aStreamId, long? aAfter) => Results.Ok(Page<StudioListenEvent>(vStreams[aStreamId], aAfter ?? 0)));
        vGroup.MapPost(StudioRoutes.VoiceSpeak, (StudioSpeakRequest aRequest, ClaimsPrincipal aUser, IStudioVoiceService aVoice) =>
            Results.Ok(Start(vStreams, Guid.NewGuid(), aVoice.SpeakAsync(aRequest, User(aUser)))));
        vGroup.MapGet(StudioRoutes.VoiceSpeakEvents, (Guid aStreamId, long? aAfter) => Results.Ok(Page<StudioSpeakEvent>(vStreams[aStreamId], aAfter ?? 0)));
        vGroup.MapPost(StudioRoutes.VoiceInterrupt, async (Guid aSessionId, ClaimsPrincipal aUser, IStudioVoiceService aVoice) =>
        {
            var vHit = await aVoice.InterruptAsync(aSessionId, User(aUser));
            foreach (var vPieces in vSound.Values)
            {
                vPieces.Writer.TryComplete();
            }

            return Results.Ok(vHit);
        });
    }

    private static string User(ClaimsPrincipal aUser) => (aUser.FindFirst(ClaimTypes.NameIdentifier) ?? aUser.FindFirst("sub"))!.Value;

    private static StudioStreamStarted Start<TEvent>(ConcurrentDictionary<Guid, ConcurrentQueue<IStudioEvent>> aStreams, Guid aId, IAsyncEnumerable<TEvent> aEvents) where TEvent : IStudioEvent
    {
        var vKept = aStreams[aId] = new ConcurrentQueue<IStudioEvent>();
        _ = Task.Run(async () =>
        {
            await foreach (var vEvent in aEvents)
            {
                vKept.Enqueue(vEvent);
            }
        });
        return new StudioStreamStarted(aId);
    }

    private static StudioEventPage<TEvent> Page<TEvent>(ConcurrentQueue<IStudioEvent> aAll, long aAfter) where TEvent : IStudioEvent
    {
        var vNew = aAll.Where(aEvent => aEvent.Sequence > aAfter).Cast<TEvent>().ToArray();
        return new StudioEventPage<TEvent>(vNew, vNew.Length > 0 ? vNew[^1].Sequence : aAfter, vNew.Length > 0 && vNew[^1].IsLast);
    }
}
