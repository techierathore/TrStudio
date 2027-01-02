using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Voice;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.InProcess.Routes;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.LocalVoice;
using TrStudio.Tests.Unit.StudioContracts;

namespace TrStudio.Tests.Unit.Voice;

/// <summary>
/// The app's own voice as the screens use it (REQ-FN-193, REQ-FN-194): speaking, listening, interrupt and consent, over the real in-process engine and
/// its database, with real helper processes that have made-up engines, and disposable recordings.
/// </summary>
public sealed class StudioVoiceServiceTests
{
    private const string UserId = "user-a";

    [Fact(DisplayName = "REQ-FN-193 speaking gives Starting, the sound and one end, and the finished speech is kept as a playable file only when it was asked for")]
    public async Task SpeaksAndKeeps()
    {
        await using var vKit = await Kit.StartAsync();

        var vSaid = await vKit.SpeakAsync(new StudioSpeakRequest { Text = "namaste ji", VoiceId = "hi-meera", Language = "hi" });
        Assert.Equal([StudioSpeakEventKind.Starting, StudioSpeakEventKind.Audio, StudioSpeakEventKind.Audio, StudioSpeakEventKind.Completed], vSaid.Select(aEvent => aEvent.Kind));
        Assert.Equal([1L, 2L, 3L, 4L], vSaid.Select(aEvent => aEvent.Sequence));
        Assert.True(vSaid[^1] is { AssetId: null, Seconds: > 0.09 and < 0.11 });

        var vKept = (await vKit.SpeakAsync(new StudioSpeakRequest { Text = "namaste ji", VoiceId = "hi-meera", Language = "hi", KeepInLibrary = true }))[^1];
        var vAsset = await vKit.Service<IAssetRepository>().GetAsync(vKept.AssetId!.Value, UserId);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(await File.ReadAllBytesAsync(vAsset!.StoragePath), 0, 4));
        Assert.Single(vKit.Voice.Log("load"));
    }

    [Fact(DisplayName = "REQ-FN-193 an interrupt ends the user's own session at once, keeps nothing, and touches no other session or user")]
    public async Task AnInterruptEndsOneSession()
    {
        await using var vKit = await Kit.StartAsync();
        var vService = vKit.Service<IStudioVoiceService>();
        var vSession = Guid.NewGuid();
        var vKinds = new List<StudioSpeakEventKind>();
        await foreach (var vEvent in vService.SpeakAsync(new StudioSpeakRequest { SessionId = vSession, Text = "one slow two", VoiceId = "hi-meera", KeepInLibrary = true }, UserId))
        {
            vKinds.Add(vEvent.Kind);
            if (vEvent.Kind == StudioSpeakEventKind.Audio)
            {
                Assert.False(await vService.InterruptAsync(vSession, "somebody-else"));
                Assert.False(await vService.InterruptAsync(Guid.NewGuid(), UserId));
                Assert.True(await vService.InterruptAsync(vSession, UserId));
            }
        }

        Assert.Equal([StudioSpeakEventKind.Starting, StudioSpeakEventKind.Audio, StudioSpeakEventKind.Interrupted], vKinds);
        Assert.Equal(0L, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"GeneratedAsset\" WHERE \"Kind\" = 'audio'"));
        Assert.False(await vService.InterruptAsync(vSession, UserId));
        Assert.Equal(StudioSpeakEventKind.Completed, (await vKit.SpeakAsync(new StudioSpeakRequest { Text = "next", VoiceId = "hi-meera" }))[^1].Kind);
        Assert.Single(vKit.Voice.Log("start"));
    }

    [Fact(DisplayName = "REQ-FN-193 when the caller's own token is cancelled the stream throws and gives no last event; what is wrong with a request is told before there is a stream")]
    public async Task TheCallersCancelThrows()
    {
        await using var vKit = await Kit.StartAsync();
        var vService = vKit.Service<IStudioVoiceService>();
        using var vStop = new CancellationTokenSource();
        var vLast = false;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var vEvent in vService.SpeakAsync(new StudioSpeakRequest { Text = "one slow", VoiceId = "hi-meera" }, UserId, vStop.Token))
            {
                vLast |= vEvent.IsLast;
                if (vEvent.Kind == StudioSpeakEventKind.Audio)
                {
                    await vStop.CancelAsync();
                }
            }
        });
        Assert.False(vLast);

        Assert.Equal(StudioErrorCode.InvalidRequest, Assert.Throws<StudioContractException>(() => vService.SpeakAsync(new StudioSpeakRequest { Text = " ", VoiceId = "hi-meera" }, UserId)).Error.Code);
        Assert.Equal(StudioErrorCode.InvalidRequest, Assert.Throws<StudioContractException>(() => vService.SpeakAsync(new StudioSpeakRequest { Text = "x" }, UserId)).Error.Code);
        Assert.Equal(StudioErrorCode.PermissionDenied, Assert.Throws<StudioContractException>(() => vService.SpeakAsync(new StudioSpeakRequest { Text = "x", VoiceId = "hi-meera" }, "")).Error.Code);
    }

    [Fact(DisplayName = "REQ-FN-193 listening takes the microphone's sound after Listening, tells a sentence at a pause, and ends with the whole text")]
    public async Task Listens()
    {
        await using var vKit = await Kit.StartAsync();
        var vMicrophone = new Microphone(2, 1);
        var vHeard = await ToListAsync(vKit.Service<IStudioVoiceService>().ListenAsync(new StudioListenRequest { SessionId = Guid.NewGuid(), Language = "hi" }, vMicrophone.SoundAsync(), UserId));

        Assert.Equal([StudioListenEventKind.Starting, StudioListenEventKind.Listening], vHeard.Take(2).Select(aEvent => aEvent.Kind));
        Assert.Equal(2, vHeard.Count(aEvent => aEvent.Kind == StudioListenEventKind.Final));
        Assert.True(vHeard[^1] is { Kind: StudioListenEventKind.Completed, Text: "namaste namaste", Language: "hi" });
        Assert.Equal(Enumerable.Range(1, vHeard.Count).Select(aOne => (long)aOne), vHeard.Select(aEvent => aEvent.Sequence));
        Assert.True(vMicrophone.Released);
    }

    [Theory(DisplayName = "REQ-FN-193 the microphone is let go when listening is interrupted, cancelled, left by its reader, or the voice crashes")]
    [InlineData("interrupt")]
    [InlineData("cancel")]
    [InlineData("leave")]
    [InlineData("crash")]
    public async Task TheMicrophoneIsAlwaysLetGo(string aHow)
    {
        await using var vKit = await Kit.StartAsync();
        var vService = vKit.Service<IStudioVoiceService>();
        var (vMicrophone, vSession) = (new Microphone(int.MaxValue, 0), Guid.NewGuid());
        using var vStop = new CancellationTokenSource();
        StudioListenEvent? vLast = null;
        try
        {
            await foreach (var vEvent in vService.ListenAsync(new StudioListenRequest { SessionId = vSession }, vMicrophone.SoundAsync(), UserId, vStop.Token))
            {
                vLast = vEvent;
                if (vEvent.Kind != StudioListenEventKind.Partial)
                {
                    continue;
                }

                if (aHow == "leave")
                {
                    break;
                }

                if (aHow == "cancel")
                {
                    await vStop.CancelAsync();
                }
                else if (aHow == "crash")
                {
                    vKit.Voice.Runtime.KillNow();
                }
                else
                {
                    Assert.True(await vService.InterruptAsync(vSession, UserId));
                }
            }
        }
        catch (OperationCanceledException) when (aHow == "cancel")
        {
            // That is how a caller's own cancel ends it.
        }

        await OwnVoiceRuntimeTests.UntilAsync(() => vMicrophone.Released);
        Assert.Equal(aHow switch { "interrupt" => StudioListenEventKind.Interrupted, "crash" => StudioListenEventKind.Failed, _ => StudioListenEventKind.Partial }, vLast!.Kind);
        Assert.True(await vKit.SpeaksAsync("hi-meera"));
    }

    [Fact(DisplayName = "REQ-FN-194 a cloned voice speaks with its consent, and without one nothing starts and no sound is given")]
    public async Task AClonedVoiceNeedsItsConsent()
    {
        await using var vKit = await Kit.StartAsync();
        var (vClone, vHash) = await vKit.CloneAsync(null, "a disposable recording");
        Assert.True(await vKit.SpeaksAsync(vClone));
        Assert.StartsWith("copy 22 ", vKit.Voice.Log("speak").Single(), StringComparison.Ordinal);
        var vStarts = vKit.Voice.Log("speak").Length;

        await vKit.ConsentAsync(null, vHash, false);

        var vRefused = await vKit.SpeakAsync(new StudioSpeakRequest { Text = "namaste", VoiceId = vClone });
        Assert.Equal([StudioSpeakEventKind.Starting, StudioSpeakEventKind.Failed], vRefused.Select(aEvent => aEvent.Kind));
        Assert.Equal(StudioErrorCode.ConsentMissing, vRefused[^1].Error!.Code);
        Assert.Equal(vStarts, vKit.Voice.Log("speak").Length);
        Assert.Equal(StudioErrorCode.NotFound, (await vKit.SpeakAsync(new StudioSpeakRequest { Text = "namaste", VoiceId = vClone }, "user-b"))[^1].Error!.Code);
    }

    [Fact(DisplayName = "REQ-FN-194 a consent taken back while the voice waits for its turn, or while it speaks, stops it there, and nothing is kept")]
    public async Task ALateWithdrawalStopsTheVoice()
    {
        await using var vKit = await Kit.StartAsync();
        var vTara = await vKit.CharacterAsync("Tara");
        var (vClone, vHash) = await vKit.CloneAsync(vTara, "a disposable recording");

        // While it waits.
        var vTurn = await vKit.Voice.Queue!.EnterAsync(new HeavyModelWork { UserId = "somebody", ModelVersionId = "a-picture-model" });
        var vWaiting = vKit.SpeakAsync(new StudioSpeakRequest { Text = "waiting", VoiceId = vClone, KeepInLibrary = true });
        await OwnVoiceRuntimeTests.UntilAsync(() => vKit.Voice.Queue.GetEntries(UserId).Count == 2);
        await vKit.ConsentAsync(vTara, vHash, false);
        await vTurn.DisposeAsync();
        Assert.Equal(StudioErrorCode.ConsentMissing, (await vWaiting)[^1].Error!.Code);
        Assert.Empty(vKit.Voice.Log("speak"));

        // While it speaks: the piece that was given stays, the next one is not given.
        await Task.Delay(15);
        await vKit.ConsentAsync(vTara, vHash, true);
        var vKinds = new List<StudioSpeakEventKind>();
        await foreach (var vEvent in vKit.Service<IStudioVoiceService>().SpeakAsync(new StudioSpeakRequest { Text = "one slow two", VoiceId = vClone, KeepInLibrary = true }, UserId))
        {
            vKinds.Add(vEvent.Kind);
            if (vEvent.Kind == StudioSpeakEventKind.Audio)
            {
                await vKit.ConsentAsync(vTara, vHash, false);
            }
        }

        Assert.Equal([StudioSpeakEventKind.Starting, StudioSpeakEventKind.Audio, StudioSpeakEventKind.Failed], vKinds);
        Assert.Equal(0L, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"GeneratedAsset\" WHERE \"ModelId\" = 'chatterbox'"));
    }

    [Fact(DisplayName = "REQ-FN-194 a kept recording whose bytes were changed on the disk neither speaks nor makes a clone")]
    public async Task ChangedBytesAreRefused()
    {
        await using var vKit = await Kit.StartAsync();
        var (vClone, vHash) = await vKit.CloneAsync(null, "a disposable recording");
        var vFile = Directory.EnumerateFiles(vKit.Engine.Folder, vHash + ".sound", SearchOption.AllDirectories).Single();
        Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(vFile, "x"));
        File.SetUnixFileMode(vFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        await File.WriteAllTextAsync(vFile, "somebody else's voice");

        Assert.Equal(StudioErrorCode.BytesChanged, (await vKit.SpeakAsync(new StudioSpeakRequest { Text = "namaste", VoiceId = vClone }))[^1].Error!.Code);
        var vAgain = await vKit.PostAsync<VoiceCloneResponse>("voice/clone", new VoiceCloneRequest { VoiceName = "again", IsRealPerson = true, NotACharacter = true, RecordingHash = vHash, SampleReference = VoiceSampleStore.Mark + vHash });
        Assert.True(vAgain is { Blocked: true, Status: "SampleChanged" });
        Assert.Empty(vKit.Voice.Log("speak"));
    }

    [Fact(DisplayName = "REQ-FN-194 a character speaks in its own recording only with the card's consent for those very bytes")]
    public async Task ACharactersVoice()
    {
        await using var vKit = await Kit.StartAsync();
        var vTara = await vKit.CharacterAsync("Tara");
        async Task<StudioSpeakEvent> SayAsync() => (await vKit.SpeakAsync(new StudioSpeakRequest { Text = "namaste", CharacterId = vTara.CharacterId }))[^1];
        Assert.Equal(StudioErrorCode.ConsentMissing, (await SayAsync()).Error!.Code);

        await vKit.Service<CharacterVoiceConsentService>().GiveAsync(vTara.CharacterId, vTara.VoiceSampleAssetId!.Value, UserId);
        Assert.Equal(StudioSpeakEventKind.Completed, (await SayAsync()).Kind);

        var vAsset = await vKit.Service<IAssetRepository>().GetAsync(vTara.VoiceSampleAssetId.Value, UserId);
        await File.WriteAllTextAsync(vAsset!.StoragePath, "somebody else's voice");
        Assert.Equal(StudioErrorCode.BytesChanged, (await SayAsync()).Error!.Code);
        Assert.Null((await vKit.Service<CharacterVoiceConsentService>().GetAsync(vTara.CharacterId, UserId)).GivenUtc);
    }

    [Fact(DisplayName = "REQ-FN-194 a character saved before today, whose recording was not checked, is silent until the card's one tick, and never speaks from another recording put in its place")]
    public async Task AnOldCharactersVoice()
    {
        await using var vKit = await Kit.StartAsync();
        var vTara = await vKit.CharacterAsync("Tara");
        await vKit.Service<IConsentRepository>().InsertAsync(new ConsentEvidence
        {
            EvidenceId = Guid.NewGuid(), UserId = UserId, SubjectReference = TrStudio.Engine.Domain.Media.TechieRag.TechieRagSafety.VoiceSubjectOf(vTara.CharacterId, vTara.VoiceSampleAssetId!.Value),
            Modality = ConsentModality.Voice, EvidenceType = "from before", ConsentGranted = true, CreatedUtc = DateTime.UtcNow,
        });
        async Task<StudioSpeakEvent> SayAsync() => (await vKit.SpeakAsync(new StudioSpeakRequest { Text = "namaste", CharacterId = vTara.CharacterId }))[^1];

        Assert.Equal(StudioErrorCode.ConsentMissing, (await SayAsync()).Error!.Code);
        Assert.NotNull((await vKit.Service<CharacterVoiceConsentService>().GetAsync(vTara.CharacterId, UserId)).GivenBeforeUtc);
        await vKit.Service<CharacterVoiceConsentService>().GiveAsync(vTara.CharacterId, vTara.VoiceSampleAssetId!.Value, UserId);
        Assert.Equal(StudioSpeakEventKind.Completed, (await SayAsync()).Kind);

        var vAsset = await vKit.Service<IAssetRepository>().GetAsync(vTara.VoiceSampleAssetId.Value, UserId);
        await File.WriteAllTextAsync(vAsset!.StoragePath, "somebody else's voice");
        Assert.Equal(StudioErrorCode.BytesChanged, (await SayAsync()).Error!.Code);
    }

    [Fact(DisplayName = "REQ-FN-193 Voice studio's Generate speaks for real, a tone the voice cannot take is said to be left out, and a failure gives its reason and no made-up sound")]
    public async Task GenerateSpeaksForReal()
    {
        await using var vKit = await Kit.StartAsync();
        var vMade = await vKit.PostAsync<VoiceSynthesizeResponse>("voice/synthesize", new VoiceSynthesizeRequest { Text = "namaste", VoiceId = "hi-meera", Language = "hi", Emotion = "khush", Speed = 1.5 });
        Assert.True(vMade is { Degraded: false, Mode: "synthesized", AssetId: not null, DurationSeconds: > 0 });
        Assert.Equal("TrStudio Local voice", vMade.ResolvedModel);
        Assert.Equal(["speed:1.5"], vMade.AppliedControls);
        Assert.Equal(["emotion:khush"], vMade.UnsupportedControls);

        var vFailed = await vKit.PostAsync<VoiceSynthesizeResponse>("voice/synthesize", new VoiceSynthesizeRequest { Text = "fail", VoiceId = "hi-meera", Language = "hi" });
        Assert.True(vFailed is { Degraded: true, AssetId: null, Message.Length: > 0 });
    }

    [Fact(DisplayName = "REQ-FN-193 over the app's routes: a stream starts, is read in pages, is another user's secret, and ends with an interrupt; nobody is served without signing in")]
    public async Task TheRoutes()
    {
        await using var vKit = await Kit.StartAsync();
        var vSession = Guid.NewGuid();
        var vStarted = await vKit.PostAsync<StudioStreamStarted>("studio/voice/speak", new StudioSpeakRequest { SessionId = vSession, Text = "one slow two", VoiceId = "hi-meera" });
        var vPath = $"{ApiRoutes.StudioVoice}/speak/{vStarted.StreamId}/events";
        using var vTheirs = vKit.Engine.Client(vKit.Engine.SignIn(UserRole.Creator, "user-b"));
        var vRefused = await vTheirs.GetAsync(vPath + "?after=0");
        Assert.Equal((HttpStatusCode.NotFound, StudioErrorCode.NotFound), (vRefused.StatusCode, (await vRefused.Content.ReadFromJsonAsync<StudioError>())!.Code));
        using var vNobody = vKit.Engine.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await vNobody.GetAsync($"{ApiRoutes.StudioVoice}/status")).StatusCode);

        var (vEvents, vAfter, vEnded) = (new List<StudioSpeakEvent>(), 0L, false);
        var vUntil = DateTime.UtcNow.AddSeconds(15);
        while (!vEnded && DateTime.UtcNow < vUntil)
        {
            var vPage = (await vKit.Client.GetFromJsonAsync<StudioEventPage<StudioSpeakEvent>>($"{vPath}?after={vAfter}"))!;
            vEvents.AddRange(vPage.Events);
            (vAfter, vEnded) = (vPage.Next, vPage.Ended);
            if (vPage.Events.Any(aEvent => aEvent.Kind == StudioSpeakEventKind.Audio))
            {
                Assert.True(await vKit.PostAsync<bool>($"studio/voice/sessions/{vSession}/interrupt", new { }));
            }

            await Task.Delay(30);
        }

        Assert.Equal([StudioSpeakEventKind.Starting, StudioSpeakEventKind.Audio, StudioSpeakEventKind.Interrupted], vEvents.Select(aEvent => aEvent.Kind));
        Assert.Equal([1L, 2L, 3L], vEvents.Select(aEvent => aEvent.Sequence));

        var vListen = await vKit.PostAsync<StudioStreamStarted>("studio/voice/listen", new StudioListenRequest { SessionId = vSession, Language = "hi" });
        var vPieces = new Microphone(1, 0).Pieces().ToArray();
        for (var vPiece = 0; vPiece < vPieces.Length; vPiece++)
        {
            var vSent = await vKit.Client.PostAsJsonAsync($"{ApiRoutes.StudioVoice}/listen/{vListen.StreamId}/audio", new StudioListenAudio(vPiece + 1, vPieces[vPiece], vPiece == vPieces.Length - 1));
            Assert.Equal(HttpStatusCode.NoContent, vSent.StatusCode);
        }

        StudioEventPage<StudioListenEvent>? vHeard = null;
        await OwnVoiceRuntimeTests.UntilAsync(() => (vHeard = vKit.Client.GetFromJsonAsync<StudioEventPage<StudioListenEvent>>($"{ApiRoutes.StudioVoice}/listen/{vListen.StreamId}/events?after=0").GetAwaiter().GetResult())!.Ended);
        Assert.True(vHeard!.Events[^1] is { Kind: StudioListenEventKind.Completed, Text: "namaste" });

        Assert.Equal(StudioVoiceState.Stopped, (await vKit.PostAsync<StudioVoiceStatus>("studio/voice/stop", new { })).State);
        Assert.Empty(await vKit.Voice.SurvivorsAsync());
    }

    [Fact(DisplayName = "REQ-FN-193 when the app's engine ends, also in the middle of a line, no helper is left")]
    public async Task TheVoiceEndsWithTheApp()
    {
        await using var vKit = await Kit.StartAsync();
        var vLine = vKit.SpeakAsync(new StudioSpeakRequest { Text = "helper stubborn", VoiceId = "hi-meera" });
        await OwnVoiceRuntimeTests.UntilAsync(() => vKit.Voice.Log("child").Length == 1);

        await vKit.Engine.DisposeAsync();

        Assert.Empty(await vKit.Voice.SurvivorsAsync());
        Assert.True((await vLine)[^1].IsLast);
    }

    private static async Task<List<T>> ToListAsync<T>(IAsyncEnumerable<T> aEvents)
    {
        var vAll = new List<T>();
        await foreach (var vEvent in aEvents)
        {
            vAll.Add(vEvent);
        }

        return vAll;
    }

    /// <summary>A made-up microphone: sentences of a tone with a pause after each.</summary>
    private sealed class Microphone(int aSentences, int aPauses)
    {
        public bool Released { get; private set; }

        public IEnumerable<byte[]> Pieces()
        {
            for (var vSentence = 0; vSentence < aSentences; vSentence++)
            {
                for (var vPiece = 0; vPiece < (aPauses == 0 && aSentences > 1 ? 30 : 5) + (aPauses * 9); vPiece++)
                {
                    var vLoud = aPauses == 0 || vPiece < 5;
                    yield return Enumerable.Range(0, 1600).SelectMany(aAt => BitConverter.GetBytes((short)(vLoud ? 9000 * Math.Sin(aAt * 0.1) : 0))).ToArray();
                }
            }
        }

        public async IAsyncEnumerable<ReadOnlyMemory<byte>> SoundAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken aCancellationToken = default)
        {
            try
            {
                foreach (var vPiece in Pieces())
                {
                    await Task.Delay(aSentences == int.MaxValue ? 10 : 1, aCancellationToken);
                    yield return vPiece;
                }
            }
            finally
            {
                Released = true;
            }
        }
    }

    /// <summary>The app's engine with its own voice wired in as integration will, over the fake component.</summary>
    internal sealed class Kit : IAsyncDisposable
    {
        private Kit(DesktopEngine aEngine, FakeVoice aVoice)
        {
            (Engine, Voice) = (aEngine, aVoice);
            Client = aEngine.Client(aEngine.SignIn(UserRole.Creator, UserId));
        }

        public DesktopEngine Engine { get; }

        public FakeVoice Voice { get; }

        public HttpClient Client { get; }

        public static async Task<Kit> StartAsync()
        {
            var vVoice = new FakeVoice();
            var vEngine = await DesktopEngine.StartAsync(aConfigure: aServices =>
            {
                aServices.AddStudioVoiceModule();
                aServices.AddSingleton(vVoice.Runtime);
                aServices.AddSingleton(vVoice.Engine);
            });
            vEngine.Host.Routes.MapStudioVoiceEndpoints();
            return new Kit(vEngine, vVoice);
        }

        public T Service<T>()
            where T : notnull => Engine.Host.Services.GetRequiredService<T>();

        public Task<List<StudioSpeakEvent>> SpeakAsync(StudioSpeakRequest aRequest, string aUser = UserId) => ToListAsync(Service<IStudioVoiceService>().SpeakAsync(aRequest, aUser));

        public async Task<bool> SpeaksAsync(string aVoice) => (await SpeakAsync(new StudioSpeakRequest { Text = "namaste", VoiceId = aVoice }))[^1].Kind == StudioSpeakEventKind.Completed;

        public async Task<T> PostAsync<T>(string aRoute, object aBody)
        {
            var vResponse = await Client.PostAsJsonAsync("/api/v1/" + aRoute, aBody);
            return (await vResponse.Content.ReadFromJsonAsync<T>())!;
        }

        public async Task ConsentAsync(Character? aPerson, string aHash, bool aGranted)
            => Assert.True((await PostAsync<VoiceConsentResponse>("voice/consent", new VoiceConsentRequest { CharacterId = aPerson?.CharacterId, NotACharacter = aPerson is null, RecordingHash = aHash, ConsentGranted = aGranted })).Recorded);

        public async Task<(string Voice, string Hash)> CloneAsync(Character? aPerson, string aSound)
        {
            var vKept = await PostAsync<VoiceSampleKept>("voice/samples", new VoiceSampleUpload { Content = Encoding.UTF8.GetBytes(aSound) });
            await ConsentAsync(aPerson, vKept.RecordingHash, true);
            var vClone = await PostAsync<VoiceCloneResponse>("voice/clone", new VoiceCloneRequest
            {
                VoiceName = "a voice", IsRealPerson = true, CharacterId = aPerson?.CharacterId, NotACharacter = aPerson is null, RecordingHash = vKept.RecordingHash, SampleReference = vKept.SampleReference,
            });
            Assert.False(vClone.Blocked, vClone.Message);
            return (vClone.CloneId!.Value.ToString("D"), vKept.RecordingHash);
        }

        public async Task<Character> CharacterAsync(string aName)
        {
            var vVoice = Guid.NewGuid();
            var vPath = Path.Combine(Engine.Folder, vVoice.ToString("N") + ".wav");
            await File.WriteAllBytesAsync(vPath, [1, 2, 3]);
            await Service<IAssetRepository>().InsertAsync(new GeneratedAsset
            {
                AssetId = vVoice, JobId = Guid.NewGuid(), UserId = UserId, Kind = "audio", StoragePath = vPath, ParamsJson = "{}", ModelId = CharacterVoiceOrigin.RecordingModelId, CreatedUtc = DateTime.UtcNow,
            });
            var vCharacter = new Character
            {
                CharacterId = Guid.NewGuid(), UserId = UserId, Name = aName, Realism = CharacterRealism.Stylized, AgeChoice = CharacterAge.Adult, ReferenceAssetsJson = "[]",
                VoiceSampleAssetId = vVoice, VoiceSampleSeconds = 3, CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
            };
            await Service<ICharacterRepository>().InsertAsync(vCharacter);
            return vCharacter;
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await Engine.DisposeAsync();
            await Voice.DisposeAsync();
        }
    }
}
