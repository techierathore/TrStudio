using System.Net.Http.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.LocalVoice;
using TrStudioUI.Auth;
using TrStudioUI.Pages.Voice;

namespace TrStudio.Tests.Unit.Voice;

/// <summary>
/// The voice on the screens (REQ-FN-193, REQ-FN-194): the real components against the real in-process engine with the fake voice; the browser's sound is
/// made up, and its script has its own check in tests/verify/voice-sound.check.mjs.
/// </summary>
public sealed class VoicePageTests
{
    private const string Module = "./_content/TrStudioUI/Pages/Voice/VoiceTalk.razor.js";
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(10);

    [Fact(DisplayName = "REQ-FN-193 Talk says Starting Local voice, opens the microphone only when it listens, lets it go at Stop, and hands over text; nothing is sent or allowed by it")]
    public async Task TalkHearsAndHandsOverText()
    {
        await using var vKit = await StudioVoiceServiceTests.Kit.StartAsync();
        await using var vPage = new Page(vKit.Client);
        vKit.Voice.Mode = "late";
        var vHeard = new List<string>();
        var vTalk = vPage.Context.Render<VoiceTalk>(aSet => aSet.Add(aOne => aOne.SessionId, Guid.NewGuid()).Add(aOne => aOne.Language, "hi").Add(aOne => aOne.OnHeard, vHeard.Add));

        await vTalk.InvokeAsync(() => vTalk.Find("[data-testid=btn-voice-listen]").Click());
        vTalk.WaitForAssertion(() => Assert.Equal("Starting Local voice…", vTalk.Find("[data-testid=text-voice-line]").TextContent), Soon);
        Assert.Equal(0, vPage.Calls("start"));
        vTalk.WaitForAssertion(() => Assert.Equal(1, vPage.Calls("start")), Soon);
        foreach (var vPiece in Tone(5))
        {
            vTalk.Instance.OnSound(vPiece);
        }

        await vTalk.InvokeAsync(() => vTalk.Find("[data-testid=btn-voice-stop-listening]").Click());
        Assert.Equal(1, vPage.Calls("stop"));
        vTalk.WaitForAssertion(() => Assert.Equal(["namaste"], vHeard), Soon);
        vTalk.WaitForAssertion(() => Assert.NotEmpty(vTalk.FindAll("[data-testid=btn-voice-listen]")), Soon);
        Assert.All(vPage.Posts, aPath => Assert.StartsWith("/api/v1/studio/voice/", aPath, StringComparison.Ordinal));
        Assert.Single(vKit.Voice.Log("start"));
    }

    [Theory(DisplayName = "REQ-FN-193 an interrupt, a refused microphone and leaving the page let the microphone go, end the listening on TrStudio's side, and hand over nothing")]
    [InlineData("interrupt")]
    [InlineData("refused")]
    [InlineData("leave")]
    public async Task TalkLetsTheMicrophoneGo(string aHow)
    {
        await using var vKit = await StudioVoiceServiceTests.Kit.StartAsync();
        await using var vPage = new Page(vKit.Client, aHow == "refused" ? "refused" : "open");
        var (vHeard, vSession) = (new List<string>(), Guid.NewGuid());
        var vTalk = vPage.Context.Render<VoiceTalk>(aSet => aSet.Add(aOne => aOne.SessionId, vSession).Add(aOne => aOne.OnHeard, vHeard.Add));
        var vListening = vTalk.InvokeAsync(vTalk.Instance.ListenAsync);
        vTalk.WaitForAssertion(() => Assert.Equal(1, vPage.Calls("start")), Soon);
        if (aHow == "interrupt")
        {
            await vTalk.InvokeAsync(vTalk.Instance.InterruptAsync);
        }
        else if (aHow == "leave")
        {
            await vPage.Context.DisposeComponentsAsync();
        }

        await vListening.WaitAsync(Soon);
        Assert.Equal(1, vPage.Calls("stop"));
        Assert.Empty(vHeard);
        Assert.Contains($"/api/v1/studio/voice/sessions/{vSession:D}/interrupt", vPage.Posts);
        Assert.False(await vKit.Service<TrStudio.Models.Services.IStudioVoiceService>().InterruptAsync(vSession, "user-a"), "nothing runs under this session any more");
        if (aHow == "refused")
        {
            Assert.Contains("Allow it in System Settings", vTalk.Find("[data-testid=text-voice-line]").TextContent, StringComparison.Ordinal);
        }
    }

    [Fact(DisplayName = "REQ-FN-193 an answer is spoken piece by piece in the chosen voice, Stop speaking is silent at once, and nothing more is played")]
    public async Task TalkSpeaksAndIsInterrupted()
    {
        await using var vKit = await StudioVoiceServiceTests.Kit.StartAsync();
        await using var vPage = new Page(vKit.Client);
        var vTalk = vPage.Context.Render<VoiceTalk>(aSet => aSet.Add(aOne => aOne.SessionId, Guid.NewGuid()).Add(aOne => aOne.Language, "hi").Add(aOne => aOne.VoiceId, "hi-meera"));
        vTalk.WaitForAssertion(() => Assert.True(vTalk.FindAll("[data-testid=select-voice] option").Count > 1), Soon);

        await vTalk.InvokeAsync(() => vTalk.Instance.SpeakAsync("namaste ji")).WaitAsync(Soon);
        Assert.Equal((2, 1), (vPage.Calls("add"), vPage.Calls("finish")));
        Assert.True(vTalk.Instance.IsSpeaking, "the sound still plays");
        await vTalk.InvokeAsync(vTalk.Instance.OnSpoken);
        Assert.False(vTalk.Instance.IsSpeaking);

        var vSpeaking = vTalk.InvokeAsync(() => vTalk.Instance.SpeakAsync("one slow two"));
        vTalk.WaitForAssertion(() => Assert.Equal(3, vPage.Calls("add")), Soon);
        var vSilent = vPage.Calls("stop");
        await vTalk.InvokeAsync(() => vTalk.Find("[data-testid=btn-voice-stop-speaking]").Click());
        await vSpeaking.WaitAsync(Soon);
        Assert.Equal((3, vSilent + 1), (vPage.Calls("add"), vPage.Calls("stop")));
        Assert.Single(vKit.Voice.Log("start"));
    }

    [Fact(DisplayName = "REQ-FN-193 in a build without the voice routes Talk says so and leaves no microphone open")]
    public async Task TalkWithoutTheRoutesSaysSo()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false);
        await using var vPage = new Page(vEngine.Client(vEngine.SignIn(UserRole.Creator, "user-a")), aHasRoutes: false);
        var vTalk = vPage.Context.Render<VoiceTalk>(aSet => aSet.Add(aOne => aOne.SessionId, Guid.NewGuid()).Add(aOne => aOne.ShowChoices, false));
        await vTalk.InvokeAsync(vTalk.Instance.ListenAsync).WaitAsync(Soon);
        Assert.Contains("not available", vTalk.Find("[data-testid=text-voice-line]").TextContent, StringComparison.Ordinal);
        Assert.Equal((0, 1, false), (vPage.Calls("start"), vPage.Calls("stop"), vTalk.Instance.IsListening));
    }

    [Fact(DisplayName = "REQ-FN-193 Generate voice says Starting Local voice while it starts, finishes that one click, and Play plays the clip's own sound")]
    public async Task GenerateStartsTheVoiceAndPlays()
    {
        await using var vKit = await StudioVoiceServiceTests.Kit.StartAsync();
        await using var vPage = new Page(vKit.Client);
        vKit.Voice.Mode = "late";
        var vStudio = vPage.Studio();
        Assert.Contains("Local voice", vStudio.Find("[data-testid=voice-list]").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("IndicF5", vStudio.Markup, StringComparison.Ordinal);
        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=field-3]").Input("namaste ji"));
        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=btn-generate-voice]").Click());
        vStudio.WaitForAssertion(() => Assert.Equal("Starting Local voice…", vStudio.Find("[data-testid=text-voice-doing]").TextContent), Soon);
        vStudio.WaitForAssertion(() => Assert.False(vStudio.Find("[data-testid=btn-pause]").HasAttribute("disabled")), Soon);
        Assert.Equal(1L, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"GeneratedAsset\" WHERE \"Kind\" = 'audio'"));
        Assert.Single(vKit.Voice.Log("start"));

        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=btn-pause]").Click());
        vStudio.WaitForAssertion(() => Assert.Contains("Pause", vStudio.Find("[data-testid=btn-pause]").TextContent, StringComparison.Ordinal), Soon);
        Assert.StartsWith("data:audio/", (string)vPage.Arguments("play")[0]!, StringComparison.Ordinal);
        await vStudio.InvokeAsync(() => vStudio.Instance.OnClipMoved(0.1, false));
        Assert.Contains("Play", vStudio.Find("[data-testid=btn-pause]").TextContent, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "REQ-FN-190 Try it in Models opens Voice with exactly that version: it speaks or listens with that one, and a version that is gone is named, with none in its place")]
    [InlineData("speaker--1", "Say it", "/speak")]
    [InlineData("listener--1", "Talk", "/listen")]
    [InlineData("copier--1", "cloned", null)]
    [InlineData("gone--1", "gone", null)]
    [InlineData("half--1", "gone", null)]
    public async Task TryItUsesTheExactVersion(string aVersion, string aHow, string? aPath)
    {
        await using var vKit = await StudioVoiceServiceTests.Kit.StartAsync();
        var vSpeaks = new StudioModelTask { Task = GenerationTaskType.TextToSpeech, TakesPrompt = true };
        StudioModelVersion Voice(string aId, StudioModelKind aKind, params StudioModelTask[] aTasks) => new() { VersionId = aId, ModelId = aId, ModelName = "Voice " + aId, Kind = aKind, Tasks = aTasks, Readiness = StudioModelReadiness.Verified, BytesLeft = 0 };
        await using var vPage = new Page(vKit.Client)
        {
            Versions =
            [
                Voice("speaker--1", StudioModelKind.SpeechOut, vSpeaks), Voice("other--1", StudioModelKind.SpeechOut, vSpeaks), Voice("listener--1", StudioModelKind.SpeechIn, new StudioModelTask { Task = GenerationTaskType.SpeechToText }),
                Voice("copier--1", StudioModelKind.SpeechOut, vSpeaks with { Inputs = [new StudioModelInput(StudioReferenceRole.VoiceSample, 1, 1)] }), Voice("half--1", StudioModelKind.SpeechOut, vSpeaks) with { BytesLeft = 9 },
            ],
        };
        vPage.Context.Services.GetRequiredService<NavigationManager>().NavigateTo("/voice?version=" + aVersion);
        var vStudio = vPage.Studio();
        vStudio.WaitForAssertion(() => vStudio.Find("[data-testid=voice-version]"), Soon);
        var vSays = vStudio.Find("[data-testid=voice-version]").TextContent;
        if (aHow == "gone")
        {
            Assert.Contains("not on this Mac any more", vSays, StringComparison.Ordinal);
            Assert.Contains("Nothing was chosen for you", vSays, StringComparison.Ordinal);
            Assert.Empty(vStudio.FindAll("[data-testid=btn-say-with-version]"));
            return;
        }

        Assert.Contains("Voice " + aVersion, vSays, StringComparison.Ordinal);
        if (aHow == "cloned")
        {
            Assert.Contains("Choose a cloned voice", vSays, StringComparison.Ordinal);
            Assert.Empty(vStudio.FindAll("[data-testid=btn-say-with-version]"));
            return;
        }

        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=field-3]").Input("namaste ji"));
        await vStudio.InvokeAsync(() => vStudio.Find(aHow == "Talk" ? "[data-testid=btn-voice-listen]" : "[data-testid=btn-say-with-version]").Click());
        vStudio.WaitForAssertion(() => Assert.Contains(vPage.Bodies, aBody => aBody.Path.EndsWith(aPath!, StringComparison.Ordinal)), Soon);
        Assert.All(vPage.Bodies.Where(aBody => aBody.Path.EndsWith(aPath!, StringComparison.Ordinal)), aBody => Assert.Contains($"\"modelVersionId\":\"{aVersion}\"", aBody.Body, StringComparison.Ordinal));
        if (aHow == "Say it")
        {
            vStudio.WaitForAssertion(() => Assert.True(vPage.Calls("add") > 0), Soon);
        }
    }

    [Fact(DisplayName = "REQ-FN-193 Stop ends the voice that is being made; nothing is kept and the next click works")]
    public async Task StopEndsWhatIsMade()
    {
        await using var vKit = await StudioVoiceServiceTests.Kit.StartAsync();
        await using var vPage = new Page(vKit.Client);
        var vStudio = vPage.Studio();
        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=field-3]").Input("one slow slow slow two"));
        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=btn-generate-voice]").Click());
        await OwnVoiceRuntimeTests.UntilAsync(() => vKit.Voice.Log("speak").Length == 1);
        vStudio.WaitForAssertion(() => vStudio.Find("[data-testid=btn-stop-voice]"), Soon);
        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=btn-stop-voice]").Click());
        vStudio.WaitForAssertion(() => Assert.False(vStudio.Find("[data-testid=btn-generate-voice]").HasAttribute("disabled")), Soon);
        Assert.Equal(0L, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"GeneratedAsset\" WHERE \"Kind\" = 'audio'"));

        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=field-3]").Input("two"));
        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=btn-generate-voice]").Click());
        vStudio.WaitForAssertion(() => Assert.False(vStudio.Find("[data-testid=btn-pause]").HasAttribute("disabled")), Soon);
    }

    [Theory(DisplayName = "REQ-FN-194 Withdraw in Voice studio, for an adult, a child and someone who is not a character: the clone can no longer be chosen, the record and its day stay on the page")]
    [InlineData(null, "Someone who is not a character")]
    [InlineData(CharacterAge.Adult, "Tara")]
    [InlineData(CharacterAge.Under18, "Chintu")]
    public async Task WithdrawOnThePage(CharacterAge? aAge, string aPerson)
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false);
        await using var vPage = new Page(vEngine.Client(vEngine.SignIn(UserRole.Creator, "user-a")));
        var vOwner = "someone";
        if (aAge is { } vAge)
        {
            var vId = Guid.NewGuid();
            await vEngine.Host.Services.GetRequiredService<ICharacterRepository>().InsertAsync(new Character
            {
                CharacterId = vId, UserId = "user-a", Name = aPerson, Realism = CharacterRealism.Stylized, AgeChoice = vAge, ReferenceAssetsJson = "[]", CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
            });
            vOwner = vId.ToString("D");
        }

        var vStudio = vPage.Studio();
        Assert.NotEmpty(vStudio.FindAll("[data-testid=text-voice-consents-none]"));
        vStudio.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("a disposable recording", "aawaaz.wav", null, "audio/wav"));
        vStudio.WaitForAssertion(() => Assert.False(vStudio.Find("[data-testid=select-clone-voice-of]").HasAttribute("disabled")), Soon);
        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=select-clone-voice-of]").Change(vOwner));
        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=field-this-is-a-synthetic-char]").Click());
        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=btn-create-clone-blocked-until-c]").Click());
        vStudio.WaitForAssertion(() => Assert.Single(vStudio.FindAll("[data-testid=voice-clone-usable]")), Soon);
        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=voice-clone-usable]").Click());
        Assert.Equal("true", vStudio.Find("[data-testid=voice-clone-usable]").GetAttribute("aria-pressed"));
        var vRow = vStudio.Find("[data-testid=voice-consent-row]").TextContent;
        Assert.Contains(aPerson, vRow, StringComparison.Ordinal);
        Assert.Contains("aawaaz", vRow, StringComparison.Ordinal);

        await vStudio.InvokeAsync(() => vStudio.Find("[data-testid=btn-withdraw-consent]").Click());

        vStudio.WaitForAssertion(() => Assert.Contains("Withdrawn on", vStudio.Find("[data-testid=text-voice-consent-withdrawn]").TextContent, StringComparison.Ordinal), Soon);
        Assert.Empty(vStudio.FindAll("[data-testid=btn-withdraw-consent]"));
        Assert.Empty(vStudio.FindAll("[data-testid=voice-clone-usable]"));
        Assert.NotEmpty(vStudio.FindAll("[data-testid=badge-gated]"));
        Assert.DoesNotContain(vStudio.FindAll("[aria-pressed=true]"), aOne => aOne.TextContent.Contains("aawaaz", StringComparison.Ordinal));
        Assert.Equal(2L, vEngine.Scalar("SELECT COUNT(*) FROM \"VoiceConsentEvidence\""));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM \"VoiceClone\""));
    }

    private static IEnumerable<byte[]> Tone(int aPieces)
        => Enumerable.Range(0, aPieces).Select(_ => Enumerable.Range(0, 1600).SelectMany(aAt => BitConverter.GetBytes((short)(9000 * Math.Sin(aAt * 0.1)))).ToArray());

    /// <summary>A made-up browser around the real component: it counts what the component asks of the sound script.</summary>
    private sealed class Page : IAsyncDisposable
    {
        private readonly Watch objWatch;

        public Page(HttpClient aClient, string aMicrophone = "open", bool aHasRoutes = true)
        {
            objWatch = new Watch(aClient, aHasRoutes);
            Context.JSInterop.Mode = JSRuntimeMode.Loose;
            var vScript = Context.JSInterop.SetupModule(Module);
            vScript.Mode = JSRuntimeMode.Loose;
            foreach (var vPart in new[] { "openMicrophone", "openSpeaker", "openClip" })
            {
                var vMade = vScript.SetupModule(vPart, _ => true);
                vMade.Mode = JSRuntimeMode.Loose;
                vMade.Setup<int>("rate").SetResult(16000);
                vMade.Setup<string>("start").SetResult(aMicrophone);
                vMade.Setup<bool>("play", _ => true).SetResult(true);
            }

            var vFactory = Substitute.For<IHttpClientFactory>();
            vFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(objWatch, disposeHandler: false) { BaseAddress = aClient.BaseAddress });
            var vSession = Substitute.For<IAuthSession>();
            vSession.EnsureLoadedAsync().Returns(Task.FromResult(true));
            Context.Services.AddSingleton(vFactory);
            Context.Services.AddSingleton(vSession);
            Context.Services.AddScoped<ToastService>();
            Context.Services.AddTrBlazeUIPrimitives();
        }

        public BunitContext Context { get; } = new();

        /// <summary>The paths that were posted to.</summary>
        public string[] Posts => objWatch.Paths.ToArray();

        /// <summary>What was posted, with its path.</summary>
        public (string Path, string Body)[] Bodies => objWatch.Bodies.ToArray();

        /// <summary>The versions Models has; null asks the engine.</summary>
        public StudioModelVersion[]? Versions { get => objWatch.Versions; set => objWatch.Versions = value; }

        public int Calls(string aWhat) => Context.JSInterop.Invocations.Count(aCall => aCall.Identifier == aWhat);

        public IReadOnlyList<object?> Arguments(string aWhat) => Context.JSInterop.Invocations.Last(aCall => aCall.Identifier == aWhat).Arguments;

        public IRenderedComponent<VoiceStudio> Studio()
        {
            var vStudio = Context.Render<VoiceStudio>();
            vStudio.WaitForAssertion(() => Assert.NotEmpty(vStudio.FindAll("[data-testid=badge-selected]")), Soon);
            return vStudio;
        }

        public ValueTask DisposeAsync() => Context.DisposeAsync();

        private sealed class Watch(HttpClient aClient, bool aHasRoutes) : HttpMessageHandler
        {
            public System.Collections.Concurrent.ConcurrentQueue<string> Paths { get; } = new();

            public System.Collections.Concurrent.ConcurrentQueue<(string Path, string Body)> Bodies { get; } = new();

            public StudioModelVersion[]? Versions { get; set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
            {
                if (aRequest.Method == HttpMethod.Post)
                {
                    Paths.Enqueue(aRequest.RequestUri!.AbsolutePath);
                    if (aRequest.Content is JsonContent vJson)
                    {
                        Bodies.Enqueue((aRequest.RequestUri.AbsolutePath, await vJson.ReadAsStringAsync(aCancellationToken)));
                    }
                }

                if (Versions is not null && aRequest.Method == HttpMethod.Get && aRequest.RequestUri!.AbsolutePath == TrStudio.Models.ApiRoutes.StudioModels)
                {
                    return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = JsonContent.Create(new StudioModelCatalogue { Versions = [.. Versions], ReadUtc = DateTime.UtcNow }) };
                }

                if (!aHasRoutes && aRequest.RequestUri!.AbsolutePath.Contains("/studio/voice", StringComparison.Ordinal))
                {
                    return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
                }

                using var vCopy = new HttpRequestMessage(aRequest.Method, aRequest.RequestUri) { Content = aRequest.Content };
                return await aClient.SendAsync(vCopy, aCancellationToken);
            }
        }
    }
}
