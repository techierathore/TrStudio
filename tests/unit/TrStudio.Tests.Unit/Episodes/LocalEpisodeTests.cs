using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Video;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Jobs;
using TrStudio.Engine.Infrastructure.Setup;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;
using TrStudioUI.Pages.Episodes;
using TrStudio.Tests.Unit.Video;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>The pure rules of Make episode on Local (REQ-FN-150, REQ-FN-151, REQ-FN-154).</summary>
public class LocalEpisodePlanTests
{
    /// <summary>REQ-FN-151: a call asks for seconds x 24 + 1 frames rounded up to 4n + 1, at most 121; a longer shot is several calls.</summary>
    [Theory(DisplayName = "REQ-FN-151 FramesAndPartsFollowTheRule")]
    [InlineData(1, 25)]
    [InlineData(2, 49)]
    [InlineData(3, 73)]
    [InlineData(4, 97)]
    [InlineData(5, 121)]
    public void FramesFollowTheRule(int aSeconds, int aFrames)
    {
        Assert.Equal(aFrames, LocalEpisodePlan.Frames(aSeconds));
        Assert.Equal(0, (LocalEpisodePlan.Frames(aSeconds) - 1) % 4);
        Assert.Equal(121, LocalEpisodePlan.Frames(9));
        Assert.Equal(new[] { 5, 3 }, LocalEpisodePlan.Parts(8).Select(aPart => aPart.Seconds));
        Assert.Equal(new[] { 121, 73 }, LocalEpisodePlan.Parts(8).Select(aPart => aPart.Frames));
        Assert.Equal(new[] { 5, 5, 2 }, LocalEpisodePlan.Parts(12).Select(aPart => aPart.Seconds));
        Assert.Single(LocalEpisodePlan.Parts(5));
        Assert.Equal((1280, 704), LocalEpisodePlan.ClipSize("horizontal"));
        Assert.Equal((704, 1280), LocalEpisodePlan.ClipSize("vertical"));
    }

    /// <summary>REQ-FN-154: the voice is the speaker's name in lower case; a voice-over uses the first character shown, else the narrator; the language and seed are fixed.</summary>
    [Fact(DisplayName = "REQ-FN-154 VoiceKeyLanguageAndSeedAreFixed")]
    public void VoiceKeyLanguageAndSeedAreFixed()
    {
        EpisodeShotInfo Shot(string? aBy, params string[] aCharacters) => new() { ShotNumber = 1, Seen = "x", Spoken = "y", SpokenBy = aBy, Characters = aCharacters, Seconds = 3 };

        Assert.Equal("meera", LocalEpisodePlan.VoiceKey(Shot("Meera", "Meera")));
        Assert.Equal("ravi", LocalEpisodePlan.VoiceKey(Shot("voice-over", "Ravi", "Meera")));
        Assert.Equal("narrator", LocalEpisodePlan.VoiceKey(Shot("voice-over")));
        Assert.Equal("hi", LocalEpisodePlan.LanguageCode("Hindi"));
        Assert.Equal("en", LocalEpisodePlan.LanguageCode("English"));
        Assert.Equal(LocalEpisodePlan.StableSeed("meera"), LocalEpisodePlan.StableSeed("Meera"));
        Assert.NotEqual(LocalEpisodePlan.StableSeed("meera"), LocalEpisodePlan.StableSeed("ravi"));
        Assert.True(LocalEpisodePlan.StableSeed("meera") > 0);
    }

    /// <summary>REQ-FN-150: a shot starts from the speaking character's picture when they are on screen, else from its first character; a shot of nobody has none.</summary>
    [Fact(DisplayName = "REQ-FN-150 ShotStartsFromTheSpeakingCharacter")]
    public void ShotStartsFromTheSpeakingCharacter()
    {
        EpisodeShotInfo Shot(string? aBy, params string[] aCharacters) => new() { ShotNumber = 1, Seen = "x", SpokenBy = aBy, Characters = aCharacters, Seconds = 3 };

        Assert.Equal("Ravi", LocalEpisodePlan.ReferenceCharacter(Shot("ravi", "Meera", "Ravi")));
        Assert.Equal("Meera", LocalEpisodePlan.ReferenceCharacter(Shot("voice-over", "Meera", "Ravi")));
        Assert.Equal("Meera", LocalEpisodePlan.ReferenceCharacter(Shot("Ravi", "Meera")));
        Assert.Null(LocalEpisodePlan.ReferenceCharacter(Shot(null)));
    }

    /// <summary>REQ-FN-154: a shot is as long as its speech when that is longer than the script's seconds.</summary>
    [Fact(DisplayName = "REQ-FN-154 ShotRunsToTheSpeechLength")]
    public void ShotRunsToTheSpeechLength()
    {
        Assert.Equal(3, LocalEpisodePlan.ShotSeconds(3, 2.1m));
        Assert.Equal(4, LocalEpisodePlan.ShotSeconds(3, 3.2m));
        Assert.Equal(3, LocalEpisodePlan.ShotSeconds(3, null));
    }

    /// <summary>The Hindi copy of the proof script is read, with its language and its Hindi lines.</summary>
    [Fact(DisplayName = "REQ-FN-154 HindiProofScriptIsRead")]
    public void HindiProofScriptIsRead()
    {
        var vRoot = AppContext.BaseDirectory;
        while (vRoot is not null && !File.Exists(Path.Combine(vRoot, "tests", "verify", "fixtures", "the-tea-stall-part-1-hindi.json")))
        {
            vRoot = Path.GetDirectoryName(vRoot);
        }

        Assert.NotNull(vRoot);
        var vText = File.ReadAllText(Path.Combine(vRoot!, "tests", "verify", "fixtures", "the-tea-stall-part-1-hindi.json"));
        var vResult = EpisodeScriptReader.Read(vText, "the-tea-stall-part-1-hindi.json");

        Assert.True(vResult.Ok, string.Join(" ", vResult.Faults));
        Assert.Equal("Hindi", vResult.File!.Language);
        Assert.Equal("hi", LocalEpisodePlan.LanguageCode(vResult.File.Language));
        var vShots = vResult.File.Parts[0].Shots;
        Assert.Equal(4, vShots.Count);
        Assert.Equal("बाबा? मैं हूँ।", vShots[0].Spoken);
        Assert.Equal("कुछ चीज़ें इंतज़ार करती हैं।", vShots[3].Spoken);
    }
}

/// <summary>
/// Make episode on Local with a stand-in ComfyUI job pipeline and a stand-in voice (REQ-FN-150, REQ-FN-151, REQ-UI-174,
/// REQ-UI-175, REQ-FN-152, REQ-FN-154): the real engine and store, nothing sent to a real ComfyUI.
/// </summary>
public class LocalEpisodeRunTests
{
    private const string UserId = "user-a";

    /// <summary>A stand-in job pipeline: makes a file at once for every job, writes the call's record (price 0, memory) and keeps what was sent.</summary>
    internal sealed class FakeComfyOrchestrator : IJobOrchestrator
    {
        private readonly Func<IServiceProvider> objServices;
        private readonly object objLock = new();
        private int objBusy;

        public FakeComfyOrchestrator(Func<IServiceProvider> aServices)
        {
            objServices = aServices;
        }

        public List<(string ModelId, JsonElement Params, DateTime At)> Sent { get; } = new();

        public int MaxAtOnce { get; private set; }

        public Action<int>? AfterClip { get; set; }

        public async Task<JobSubmitResponse> SubmitAsync(JobSubmitRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
        {
            var vNow = Interlocked.Increment(ref objBusy);
            MaxAtOnce = Math.Max(MaxAtOnce, vNow);
            try
            {
                var vJobId = Guid.NewGuid();
                var vParams = JsonDocument.Parse(aRequest.ParamsJson).RootElement.Clone();
                int vClips;
                lock (objLock)
                {
                    Sent.Add((aRequest.ModelId, vParams, DateTime.UtcNow));
                    vClips = Sent.Count(aSent => aSent.ModelId == "local-video");
                }

                var vServices = objServices();
                var vKind = aRequest.Task == GenerationTaskType.ImageToVideo ? "video" : "image";
                var vPath = Path.Combine(Path.GetTempPath(), "trstudio-fake-comfy", $"{vJobId:N}.{(vKind == "video" ? "mp4" : "png")}");
                Directory.CreateDirectory(Path.GetDirectoryName(vPath)!);
                await File.WriteAllBytesAsync(vPath, Encoding.ASCII.GetBytes("fake " + vKind + " " + aRequest.ModelId), aCancellationToken);
                await vServices.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset
                {
                    AssetId = Guid.NewGuid(), JobId = vJobId, UserId = aUserId, Kind = vKind, StoragePath = vPath,
                    ModelId = aRequest.ModelId, ParamsJson = aRequest.ParamsJson, CreatedUtc = DateTime.UtcNow
                }, aCancellationToken);
                var vSent = DateTime.UtcNow;
                await vServices.GetRequiredService<IGenerationLogRepository>().InsertAsync(new GenerationLogEntry
                {
                    LogId = Guid.NewGuid(), JobId = vJobId, UserId = aUserId, ModelId = aRequest.ModelId, Tier = aRequest.Tier, ParamsJson = aRequest.ParamsJson,
                    CostEstimate = 0m, ActualCost = 0m, DurationMs = 1500, Outcome = "succeeded", ProviderKind = "ComfyUi",
                    RequestSentUtc = vSent, AnswerReceivedUtc = vSent.AddMilliseconds(1500), PeakMemoryGb = vKind == "video" ? 21.4m : 12.5m, PeakVramGb = 9m, CreatedUtc = vSent
                }, aCancellationToken);
                if (aRequest.ModelId == "local-video")
                {
                    if (vClips == HoldClip)
                    {
                        lock (objLock)
                        {
                            Held.Add(vJobId);
                        }
                    }

                    AfterClip?.Invoke(vClips);
                }

                return new JobSubmitResponse { JobId = vJobId, CostEstimate = null };
            }
            finally
            {
                Interlocked.Decrement(ref objBusy);
            }
        }

        /// <summary>The clip (1-based) whose job stays Running until it is released; 0 for none.</summary>
        public int HoldClip { get; set; }

        public HashSet<Guid> Held { get; } = new();

        public TaskCompletionSource Polled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release()
        {
            lock (objLock)
            {
                Held.Clear();
            }
        }

        public Task<JobStatusResponse?> GetStatusAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default)
        {
            bool vHeld;
            lock (objLock)
            {
                vHeld = Held.Contains(aJobId);
            }

            if (vHeld)
            {
                Polled.TrySetResult();
            }

            return Task.FromResult<JobStatusResponse?>(new JobStatusResponse { JobId = aJobId, State = vHeld ? JobState.Running : JobState.Succeeded, Progress = vHeld ? 50 : 100 });
        }

        public Task<PagedResult<JobStatusResponse>> ListAsync(string aUserId, int aPage, int aPageSize, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<GeneratedAsset>?> GetResultAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

        public Task<bool?> CancelAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<PaidOrderView>> ListPaidOrdersAsync(string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

        public Task<bool?> FetchAgainAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

        public Task<JobSubmitResponse?> OrderAgainAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

        public Task<JobSubmitResponse?> ReproduceAsync(Guid aLogId, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();
    }

    /// <summary>A stand-in voice: records every line, answers with a small WAV, never touches a server.</summary>
    internal sealed class FakeVoice : LocalVoiceClient
    {
        public FakeVoice() : base(null!, new LocalVoiceOptions())
        {
        }

        public List<(string Text, string Language, string Key, long? Seed)> Lines { get; } = new();

        public bool Ready { get; set; } = true;

        public override Task<LocalVoiceHealth> CheckAsync(CancellationToken aCancellationToken = default)
            => Task.FromResult(Ready
                ? new LocalVoiceHealth { Reachable = true, Ready = true, Model = "fake-parler", Message = "ready" }
                : new LocalVoiceHealth { Message = "No local voice server answers at http://127.0.0.1:8190." });

        public override Task<LocalVoiceSpeech> SpeakAsync(string aText, string aLanguage, string aVoiceKey, long? aSeed = null, CancellationToken aCancellationToken = default)
        {
            Lines.Add((aText, aLanguage, aVoiceKey, aSeed));
            var vWav = new byte[44 + 1000];
            Encoding.ASCII.GetBytes("RIFF").CopyTo(vWav, 0);
            // A line of 6.2 seconds makes a shot of 3 seconds run to 7 seconds; every other line is 2 seconds.
            return Task.FromResult(new LocalVoiceSpeech { Wav = vWav, AudioSeconds = aText.Contains("long", StringComparison.Ordinal) ? 6.2 : 2.0, GenerationSeconds = 1, VoiceKey = aVoiceKey, Speaker = "fake", Seed = aSeed ?? 0 });
        }
    }

    /// <summary>A stand-in speech check (BRD-297): answers each sound from a rule, never touches the owner's service.</summary>
    internal sealed class FakeSpeech : SpeechCheckClient
    {
        public FakeSpeech() : base(null!, new LocalVoiceOptions())
        {
        }

        /// <summary>The verdict for a sound: the line's words and the number of the check so far (from 1).</summary>
        public Func<string, int, SpeechCheckResult> Hear { get; set; } = (aText, _) => new SpeechCheckResult(aText, 100, true);

        /// <summary>The verdict for a finished clip's sound (REQ-UI-186); the voice line's <see cref="Hear"/> when not set.</summary>
        public Func<string, int, SpeechCheckResult>? HearClip { get; set; }

        /// <summary>The words each finished clip was checked against, in order.</summary>
        public List<string> ClipChecks { get; } = new();

        public bool Up { get; set; } = true;

        public int Checks { get; private set; }

        public override Task<SpeechCheckHealth> CheckAsync(CancellationToken aCancellationToken = default)
            => Task.FromResult(new SpeechCheckHealth { Reachable = Up, Ready = Up, Message = Up ? "ready" : "No speech check answers." });

        public override Task<SpeechCheckResult> CheckSoundAsync(byte[] aAudio, string aText, string aLanguage, CancellationToken aCancellationToken = default)
            => Task.FromResult(Hear(aText, ++Checks));

        public override Task<SpeechCheckResult> CheckFileAsync(string aPath, string aText, string aLanguage, CancellationToken aCancellationToken = default)
        {
            ClipChecks.Add(aText);
            ++Checks;
            return Task.FromResult((HearClip ?? Hear)(aText, ClipChecks.Count));
        }
    }

    internal sealed class FakeMemory : ILocalMemoryProbe
    {
        public Task<decimal?> ReadUsedGbAsync(CancellationToken aCancellationToken) => Task.FromResult<decimal?>(8.3m);
    }

    internal sealed class FakeJoiner : IClipJoiner
    {
        public int FramesRead { get; private set; }

        public string Name => "fake joiner";

        public bool IsAvailable => true;

        public Task<ClipJoinResult> JoinAsync(IReadOnlyList<string> aInputPaths, string aOutputPath, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

        public Task<byte[]> LastFrameAsync(string aVideoPath, CancellationToken aCancellationToken = default)
        {
            FramesRead++;
            return Task.FromResult(new byte[] { 137, 80, 78, 71, 1, 2, 3 });
        }

        public Task<double> DurationSecondsAsync(string aVideoPath, CancellationToken aCancellationToken = default) => Task.FromResult(5.0);
    }

    internal sealed class ComfyAnswers : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"system\":{\"comfyui_version\":\"0.3.0\"}}", Encoding.UTF8, "application/json") });
    }

    internal sealed class Kit : IAsyncDisposable
    {
        private Kit(DesktopEngine aEngine)
        {
            Engine = aEngine;
            Client = aEngine.Client(aEngine.SignIn(UserRole.Creator, UserId));
        }

        public DesktopEngine Engine { get; }

        public HttpClient Client { get; }

        public FakeComfyOrchestrator Orchestrator { get; private set; } = null!;

        public FakeVoice Voice { get; private set; } = null!;

        public FakeEpisodeComposer Composer { get; private set; } = null!;

        public FakeJoiner Joiner { get; private set; } = null!;

        /// <summary>The shots the stand-in film maker was asked for, in order.</summary>
        public List<ClipRequest> Clips { get; private init; } = null!;

        private string? objClipsProblem = "Film shots are not set up.";

        /// <summary>Lets the stand-in film maker say it is ready.</summary>
        private string? objPictureProblem = "Film shots are not set up.";

        public void UseFakeClips() => (objClipsProblem, objPictureProblem) = (null, null);

        /// <summary>ComfyUI has the first picture's files but lacks what film shots need (the talking node).</summary>
        public void ClipsProblem(string aProblem) => (objClipsProblem, objPictureProblem) = (aProblem, null);

        /// <summary>The request for an episode with talking film shots at 480 x 864, with the Local voice.</summary>
        public object FilmBody(string aScript) => new
        {
            files = new[] { new { name = "tea-hi.json", text = aScript } },
            videoModelId = "local",
            talking = "h3",
            talkingSize = "480x864",
            pictureModelId = "local-pic-a",
            orientation = "vertical",
            captions = false,
            voice = "local"
        };

        /// <summary>A script of two people (Meera and Ravi) from the given shots: (seen, characters, spoken by, words, seconds).</summary>
        public static string TalkScript(params (string Seen, string[] Characters, string? By, string Words, int Seconds)[] aShots) => JsonSerializer.Serialize(new
        {
            shapeVersion = 1,
            seriesId = 78,
            title = "The Tea Stall",
            language = "Hindi",
            characters = new object[] { new { name = "Meera", look = LekhakSamples.MeeraLook }, new { name = "Ravi", look = LekhakSamples.RaviLook } },
            parts = new[]
            {
                new
                {
                    partNumber = 1,
                    hook = "She left ten years ago.",
                    shots = aShots.Select((aShot, aIndex) => new { shotNumber = aIndex + 1, seen = aShot.Seen, characters = aShot.Characters, spoken = aShot.Words, spokenBy = aShot.By, seconds = aShot.Seconds }).ToArray(),
                    closingLine = "Will he forgive her?"
                }
            }
        });

        public static async Task<Kit> StartAsync(Action<IServiceCollection>? aMore = null)
        {
            var vComposer = new FakeEpisodeComposer();
            var vClips = new List<ClipRequest>();
            Kit? vMade = null;
            var vVoice = new FakeVoice();
            var vJoiner = new FakeJoiner();
            IServiceProvider? vServices = null;
            var vOrchestrator = new FakeComfyOrchestrator(() => vServices!);
            var vEngine = await DesktopEngine.StartAsync(aConfigure: aServices =>
            {
                aServices.AddHttpClient(ComfyUiConnector.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new ComfyAnswers());
                aServices.AddSingleton<IEpisodeComposer>(vComposer);
                aServices.AddSingleton<IJobOrchestrator>(vOrchestrator);
                aServices.AddSingleton<LocalVoiceClient>(vVoice);
                aServices.AddSingleton<ILocalMemoryProbe>(new FakeMemory());
                aServices.AddSingleton<IClipJoiner>(vJoiner);
                aServices.AddSingleton(new InAppJobRunnerOptions { WorkerCount = 1, RetryDelays = Array.Empty<TimeSpan>() });
                FakeFilmClips.Add(aServices, vClips, () => vMade?.objClipsProblem, () => vMade?.objPictureProblem);
                aMore?.Invoke(aServices);
            });
            vServices = vEngine.Host.Services;
            var vKit = new Kit(vEngine) { Clips = vClips, Orchestrator = vOrchestrator, Voice = vVoice, Composer = vComposer, Joiner = vJoiner };
            await vServices.GetRequiredService<IAppSettingStore>().SetAsync(AppSettingStore.ComfyUiBaseUrlKey, "http://127.0.0.1:8188");
            vMade = vKit;
            var vRegistry = vServices.GetRequiredService<IRegistryRepository>();
            foreach (var (vId, vName, vTask) in new[]
            {
                ("local-pic-a", "FLUX.2 klein 4B", GenerationTaskType.TextToImage),
                ("local-pic-b", "FLUX 3 Image Klein", GenerationTaskType.TextToImage),
                ("local-face", "FLUX.2 klein 4B edit", GenerationTaskType.ImageToImage),
                ("local-video", "Wan 2.2 5B", GenerationTaskType.ImageToVideo)
            })
            {
                await vRegistry.UpsertAsync(new RegistryModel
                {
                    Id = vId, DisplayName = vName, Task = vTask, ProviderKind = ProviderKind.ComfyUi, Tier = GenerationTier.Fast,
                    SafetyClass = SafetyClass.SyntheticDefault, IsReady = true, IsEnabled = true, AddedByUser = true
                });
            }

            return vKit;
        }

        /// <summary>Two characters; four shots: Meera 3 s, Ravi 8 s (two calls), nobody 4 s, Ravi 3 s; silent unless asked to speak (a ComfyUI clip cannot speak, REQ-FN-162): then Meera and Ravi speak, a voice-over in the empty street and a long voice-over over Ravi.</summary>
        public static string Script(string aLanguage = "Hindi", bool aSpoken = false) => JsonSerializer.Serialize(new
        {
            shapeVersion = 1,
            seriesId = 77,
            title = "The Tea Stall",
            language = aLanguage,
            characters = new object[] { new { name = "Meera", look = LekhakSamples.MeeraLook }, new { name = "Ravi", look = LekhakSamples.RaviLook } },
            parts = new[]
            {
                new
                {
                    partNumber = 1,
                    hook = "She left ten years ago.",
                    shots = new object[]
                    {
                        new { shotNumber = 1, seen = "Meera walks in.", characters = new[] { "Meera" }, spoken = aSpoken ? "बाबा? मैं हूँ।" : "", spokenBy = aSpoken ? "Meera" : null, seconds = 3 },
                        new { shotNumber = 2, seen = "Ravi looks up slowly.", characters = new[] { "Ravi" }, spoken = aSpoken ? "मीरा।" : "", spokenBy = aSpoken ? "Ravi" : null, seconds = 8 },
                        new { shotNumber = 3, seen = "The empty street at dawn.", characters = Array.Empty<string>(), spoken = aSpoken ? "सुबह हो गई।" : "", spokenBy = aSpoken ? "voice-over" : null, seconds = 4 },
                        new { shotNumber = 4, seen = "Ravi pours tea.", characters = new[] { "Ravi" }, spoken = aSpoken ? "long कुछ चीज़ें इंतज़ार करती हैं।" : "", spokenBy = aSpoken ? "voice-over" : null, seconds = 3 }
                    },
                    closingLine = "Will he forgive her?"
                }
            }
        });

        public object Body(string aVoice = "local", string? aScript = null) => new
        {
            files = new[] { new { name = "tea-hi.json", text = aScript ?? Script() } },
            videoModelId = "local",
            pictureModelId = "local-pic-a",
            orientation = "horizontal",
            captions = false,
            voice = aVoice
        };

        public async Task<JsonElement> MakeAsync(object aBody, bool aExpectOk = true)
        {
            var vResponse = await Client.PostAsJsonAsync("/api/v1/episodes", aBody);
            var vText = await vResponse.Content.ReadAsStringAsync();
            Assert.True(!aExpectOk || vResponse.IsSuccessStatusCode, $"make answered {(int)vResponse.StatusCode}: {vText}");
            return JsonDocument.Parse(vText).RootElement.Clone();
        }

        public async Task<JsonElement> WaitAsync()
        {
            await Engine.Host.Services.GetRequiredService<EpisodeRunner>().IdleAsync();
            var vList = JsonDocument.Parse(await Client.GetStringAsync("/api/v1/episodes")).RootElement.Clone();
            return vList.GetProperty("runs")[0];
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await Engine.DisposeAsync();
        }
    }

    /// <summary>REQ-UI-180: a voice line with wrong words is made again with a new seed; the try that is right is kept and the verdict shows on its call.</summary>
    [Fact(DisplayName = "REQ-UI-180 WrongVoiceLineIsMadeAgainWithANewSeed")]
    public async Task WrongVoiceLineIsMadeAgainWithANewSeed()
    {
        var vTries = 0;
        var vSpeech = new FakeSpeech { Hear = (aText, _) => aText == "बाबा? मैं हूँ।" && ++vTries <= 2 ? new SpeechCheckResult("कुछ और", 20, false) : new SpeechCheckResult(aText, 100, true) };
        await using var vKit = await Kit.StartAsync(aServices => aServices.AddSingleton<SpeechCheckClient>(vSpeech));
        vKit.UseFakeClips();

        await vKit.MakeAsync(vKit.FilmBody(Kit.Script(aSpoken: true)));
        var vRun = await vKit.WaitAsync();

        Assert.True(vRun.GetProperty("state").GetString() == "Succeeded", vRun.GetProperty("message").ToString());
        var vFirstLine = vKit.Voice.Lines.Where(aLine => aLine.Text == "बाबा? मैं हूँ।").ToList();
        Assert.Equal(3, vFirstLine.Count);
        Assert.Equal(3, vFirstLine.Select(aLine => aLine.Seed).Distinct().Count());
        var vVoiceCall = vRun.GetProperty("calls").EnumerateArray().First(aCall => aCall.GetProperty("stepKey").GetString() == "voice:1");
        Assert.StartsWith("Speech check: words right (100%)", vVoiceCall.GetProperty("note").GetString());
        Assert.Equal("succeeded", vVoiceCall.GetProperty("outcome").GetString());
    }

    /// <summary>REQ-UI-180: a line still wrong after three tries fails the step, says what was heard, and no video is made from it.</summary>
    [Fact(DisplayName = "REQ-UI-180 VoiceLineWrongThreeTimesFailsWithWhatWasHeard")]
    public async Task VoiceLineWrongThreeTimesFailsWithWhatWasHeard()
    {
        var vSpeech = new FakeSpeech { Hear = (_, _) => new SpeechCheckResult("दूद उबल गया", 30, false) };
        await using var vKit = await Kit.StartAsync(aServices => aServices.AddSingleton<SpeechCheckClient>(vSpeech));
        vKit.UseFakeClips();

        await vKit.MakeAsync(vKit.FilmBody(Kit.Script(aSpoken: true)));
        var vRun = await vKit.WaitAsync();

        Assert.Equal("Failed", vRun.GetProperty("state").GetString());
        Assert.Contains("Shot 1 voice: heard 'दूद उबल गया' (30%)", vRun.GetProperty("message").GetString());
        Assert.Equal(3, vKit.Voice.Lines.Count);
        Assert.Equal(3, vSpeech.Checks);
        Assert.Empty(vKit.Clips);
        var vFailed = vRun.GetProperty("calls").EnumerateArray().Last(aCall => aCall.GetProperty("stepKey").GetString() == "voice:1");
        Assert.Equal("failed", vFailed.GetProperty("outcome").GetString());
        Assert.StartsWith("Speech check: failed after 3 tries (30%), heard \"दूद उबल गया\"", vFailed.GetProperty("note").GetString());
    }

    /// <summary>REQ-UI-180: when the speech check does not answer, the run says so once and carries on unchecked.</summary>
    [Fact(DisplayName = "REQ-UI-180 SpeechCheckDownIsSaidOnceAndTheRunCarriesOn")]
    public async Task SpeechCheckDownIsSaidOnceAndTheRunCarriesOn()
    {
        var vSpeech = new FakeSpeech { Up = false };
        await using var vKit = await Kit.StartAsync(aServices => aServices.AddSingleton<SpeechCheckClient>(vSpeech));
        vKit.UseFakeClips();

        await vKit.MakeAsync(vKit.FilmBody(Kit.Script(aSpoken: true)));
        var vRun = await vKit.WaitAsync();

        Assert.True(vRun.GetProperty("state").GetString() == "Succeeded", vRun.GetProperty("message").ToString());
        var vMessage = vRun.GetProperty("message").GetString()!;
        Assert.Contains("does not answer", vMessage);
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(vMessage, "does not answer").Count);
        Assert.Equal(0, vSpeech.Checks);
        Assert.All(vRun.GetProperty("calls").EnumerateArray().Where(aCall => aCall.GetProperty("kind").GetString() == "voice"),
            aCall => Assert.Equal("Speech check: not checked", aCall.GetProperty("note").GetString()));
    }

    /// <summary>REQ-FN-150, REQ-FN-151, REQ-FN-162, REQ-UI-175, REQ-UI-174: two characters give 2 character pictures, 4 shot pictures, 5 clip calls (one shot runs over 5 s); a ComfyUI clip cannot speak, so no voice is made or mixed; every record is price 0 with memory; calls ran one at a time; the file is 1920 x 1080.</summary>
    [Fact(DisplayName = "REQ-FN-150 LocalEpisodeMakesPicturesAndClipsWithNoVoiceTrack")]
    public async Task LocalEpisodeMakesPicturesAndClipsWithNoVoiceTrack()
    {
        await using var vKit = await Kit.StartAsync();

        await vKit.MakeAsync(vKit.Body());
        var vRun = await vKit.WaitAsync();

        Assert.True(vRun.GetProperty("state").GetString() == "Succeeded", vRun.GetProperty("message").ToString());
        var vSent = vKit.Orchestrator.Sent;
        // 2 character pictures first, on the chosen character-picture model, each with its fixed seed.
        Assert.Equal(new[] { "local-pic-a", "local-pic-a" }, vSent.Take(2).Select(aSent => aSent.ModelId));
        Assert.Contains("Front-facing portrait", vSent[0].Params.GetProperty("prompt").GetString());
        Assert.Equal(LocalEpisodePlan.StableSeed("Meera"), vSent[0].Params.GetProperty("seed").GetInt64());
        // 3 shot pictures through the keep-the-face model, one from the picture model (the shot with nobody), 6 clip calls.
        Assert.Equal(3, vSent.Count(aSent => aSent.ModelId == "local-face"));
        Assert.Equal(3, vSent.Count(aSent => aSent.ModelId == "local-pic-a"));
        Assert.Equal(5, vSent.Count(aSent => aSent.ModelId == "local-video"));
        Assert.Equal(11, vSent.Count);
        Assert.Equal(1, vKit.Orchestrator.MaxAtOnce);

        var vRepository = vKit.Engine.Host.Services.GetRequiredService<IEpisodeRepository>();
        var vMeera = (await vRepository.GetCharacterAsync("lekhak-77", "Meera", UserId))!.PictureAssetId!.Value;
        var vRavi = (await vRepository.GetCharacterAsync("lekhak-77", "Ravi", UserId))!.PictureAssetId!.Value;
        var vFaces = vSent.Where(aSent => aSent.ModelId == "local-face").Select(aSent => aSent.Params).ToList();
        Assert.Equal(new[] { vMeera, vRavi, vRavi }, vFaces.Select(aFace => aFace.GetProperty("referenceAssetId").GetGuid()));
        Assert.All(vFaces, aFace =>
        {
            Assert.EndsWith("Keep this person's face, hair and clothes exactly.", aFace.GetProperty("prompt").GetString());
            Assert.Equal(1280, aFace.GetProperty("width").GetInt32());
            Assert.Equal(704, aFace.GetProperty("height").GetInt32());
        });
        var vClips = vSent.Where(aSent => aSent.ModelId == "local-video").Select(aSent => aSent.Params).ToList();
        Assert.Equal(new[] { 73, 121, 73, 97, 73 }, vClips.Select(aClip => aClip.GetProperty("length").GetInt32()));
        Assert.All(vClips, aClip => Assert.Equal((1280, 704), (aClip.GetProperty("width").GetInt32(), aClip.GetProperty("height").GetInt32())));
        // The second call of a long shot starts from the last frame of the one before (a stored picture), not from the shot picture.
        Assert.Equal(1, vKit.Joiner.FramesRead);
        Assert.NotEqual(vClips[1].GetProperty("sourceAssetId").GetGuid(), vClips[2].GetProperty("sourceAssetId").GetGuid());

        // REQ-FN-162: no voice is made and no separate voice track is mixed into the file.
        Assert.Empty(vKit.Voice.Lines);

        // The finished file: 1920 x 1080; each shot as long as the script says.
        var vComposition = Assert.Single(vKit.Composer.Calls);
        Assert.Equal((1920, 1080), (vComposition.Width, vComposition.Height));
        Assert.Equal(new double[] { 3, 5, 3, 4, 3 }, vComposition.Segments.Where(aSegment => aSegment.ClipPath is not null).Select(aSegment => aSegment.Seconds));
        Assert.True(vComposition.Voices is null || vComposition.Voices.Count == 0);
        Assert.Equal(1920, vRun.GetProperty("width").GetInt32());
        Assert.Equal(0m, vRun.GetProperty("costUsd").GetDecimal());
    }

    /// <summary>REQ-UI-175: every call (pictures, clips, voice lines) is a row of the call table and of the .csv with price 0, sent, received, time taken and memory.</summary>
    [Fact(DisplayName = "REQ-UI-175 EveryLocalCallFillsTheRecord")]
    public async Task EveryLocalCallFillsTheRecord()
    {
        await using var vKit = await Kit.StartAsync();
        await vKit.MakeAsync(vKit.Body());
        var vRun = await vKit.WaitAsync();

        var vCalls = vRun.GetProperty("calls").EnumerateArray().ToList();
        Assert.Equal(11, vCalls.Count);
        Assert.Equal(6, vCalls.Count(aCall => aCall.GetProperty("kind").GetString() == "picture"));
        Assert.Equal(5, vCalls.Count(aCall => aCall.GetProperty("kind").GetString() == "video"));
        Assert.Equal(0, vCalls.Count(aCall => aCall.GetProperty("kind").GetString() == "voice"));
        Assert.All(vCalls, aCall =>
        {
            Assert.Equal(0m, aCall.GetProperty("priceShownUsd").GetDecimal());
            Assert.Equal(0m, aCall.GetProperty("pricePaidUsd").GetDecimal());
            Assert.NotEqual(JsonValueKind.Null, aCall.GetProperty("requestSentUtc").ValueKind);
            Assert.NotEqual(JsonValueKind.Null, aCall.GetProperty("answerReceivedUtc").ValueKind);
            Assert.NotEqual(JsonValueKind.Null, aCall.GetProperty("timeTakenMs").ValueKind);
            Assert.NotEqual(JsonValueKind.Null, aCall.GetProperty("peakMemoryGb").ValueKind);
            Assert.Equal("succeeded", aCall.GetProperty("outcome").GetString());
        });
        Assert.Equal(21.4m, vCalls.First(aCall => aCall.GetProperty("kind").GetString() == "video").GetProperty("peakMemoryGb").GetDecimal());
        Assert.Equal(11, vRun.GetProperty("totals").GetProperty("calls").GetInt32());
        Assert.Equal(0m, vRun.GetProperty("totals").GetProperty("pricePaidUsd").GetDecimal());

        var vCsv = File.ReadAllText(Path.ChangeExtension(vRun.GetProperty("outputPath").GetString()!, ".csv"));
        Assert.Contains("Peak memory GB", vCsv);
        Assert.Contains("Shot 2 clip, part 1 of 2", vCsv);
        Assert.Contains(",21.4", vCsv);
        Assert.Contains("Local balance before USD", vCsv);
    }

    /// <summary>REQ-FN-152: a stop after the second clip, then Make episode again, makes only what is left: no picture, clip or voice line is made twice.</summary>
    [Fact(DisplayName = "REQ-FN-152 CarryOnAfterAStopRemakesNothing")]
    public async Task CarryOnAfterAStopRemakesNothing()
    {
        await using var vKit = await Kit.StartAsync();
        var vService = vKit.Engine.Host.Services.GetRequiredService<EpisodeService>();
        vKit.Orchestrator.AfterClip = aClip =>
        {
            if (aClip == 2)
            {
                vService.Stop(UserId);
            }
        };

        await vKit.MakeAsync(vKit.Body());
        var vStopped = await vKit.WaitAsync();

        Assert.Equal("Stopped", vStopped.GetProperty("state").GetString());
        var vSentBefore = vKit.Orchestrator.Sent.Count;
        Assert.Equal(6, vSentBefore);
        Assert.Empty(vKit.Voice.Lines);

        vKit.Orchestrator.AfterClip = null;
        var vQuote = JsonDocument.Parse(await (await vKit.Client.PostAsJsonAsync("/api/v1/episodes/quote", vKit.Body())).Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(0m, vQuote.GetProperty("totalUsd").GetDecimal());
        Assert.True(vQuote.GetProperty("callsKept").GetInt32() >= 5);

        await vKit.MakeAsync(vKit.Body());
        var vDone = await vKit.WaitAsync();

        Assert.Equal(vStopped.GetProperty("runId").GetGuid(), vDone.GetProperty("runId").GetGuid());
        Assert.Equal("Succeeded", vDone.GetProperty("state").GetString());
        // 11 calls in all: the 6 sent before the stop were not sent again; no voice line is made on ComfyUI.
        Assert.Equal(11, vKit.Orchestrator.Sent.Count);
        Assert.Equal(2, vKit.Orchestrator.Sent.Count(aSent => aSent.Params.TryGetProperty("prompt", out var vPrompt) && vPrompt.GetString()!.Contains("Front-facing portrait")));
        Assert.Empty(vKit.Voice.Lines);
        Assert.Equal(11, vDone.GetProperty("calls").GetArrayLength());
        Assert.Single(vKit.Composer.Calls);
    }

    /// <summary>REQ-FN-152, REQ-UI-174: a clip sent before the stop is looked at when the run carries on; it is waited for, not sent again.</summary>
    [Fact(DisplayName = "REQ-FN-152 ClipSentBeforeTheStopIsWaitedForNotSentAgain")]
    public async Task ClipSentBeforeTheStopIsWaitedForNotSentAgain()
    {
        await using var vKit = await Kit.StartAsync();
        var vService = vKit.Engine.Host.Services.GetRequiredService<EpisodeService>();
        vKit.Orchestrator.HoldClip = 2;

        await vKit.MakeAsync(vKit.Body());
        await vKit.Orchestrator.Polled.Task.WaitAsync(TimeSpan.FromSeconds(20));
        vService.Stop(UserId);
        var vStopped = await vKit.WaitAsync();
        Assert.Equal("Stopped", vStopped.GetProperty("state").GetString());
        var vSentBefore = vKit.Orchestrator.Sent.Count;
        Assert.Equal(6, vSentBefore);

        vKit.Orchestrator.Release();
        await vKit.MakeAsync(vKit.Body());
        var vDone = await vKit.WaitAsync();

        Assert.Equal("Succeeded", vDone.GetProperty("state").GetString());
        Assert.Equal(11, vKit.Orchestrator.Sent.Count);
        Assert.Equal(5, vKit.Orchestrator.Sent.Count(aSent => aSent.ModelId == "local-video"));
    }

    /// <summary>REQ-UI-174: Local shows the pictures models, the keep-the-face and video models and the voice; it no longer says it makes no sound; the price is 0.</summary>
    [Fact(DisplayName = "REQ-UI-174 LocalOptionsShowTheModelsAndTheVoice")]
    public async Task LocalOptionsShowTheModelsAndTheVoice()
    {
        await using var vKit = await Kit.StartAsync();

        var vOptions = JsonDocument.Parse(await vKit.Client.GetStringAsync("/api/v1/episodes/options")).RootElement;
        Assert.True(vOptions.GetProperty("localAvailable").GetBoolean());
        Assert.Equal(new[] { "FLUX 3 Image Klein", "FLUX.2 klein 4B" }, vOptions.GetProperty("localPictureModels").EnumerateArray().Select(aModel => aModel.GetProperty("name").GetString()!).OrderBy(aName => aName, StringComparer.Ordinal));
        Assert.Equal("FLUX.2 klein 4B edit", vOptions.GetProperty("localKeepFaceName").GetString());
        Assert.Equal("Wan 2.2 5B", vOptions.GetProperty("localVideoName").GetString());
        Assert.True(vOptions.GetProperty("localVoiceReady").GetBoolean());
        Assert.Contains("1280 x 704", vOptions.GetProperty("localSizeNote").GetString());
        Assert.Contains("1920 x 1080", vOptions.GetProperty("localSizeNote").GetString());
        var vNote = vOptions.GetProperty("localNote").GetString()!;
        Assert.DoesNotContain("no sound", vNote);
        Assert.Contains("$0.00", vNote);

        var vQuote = JsonDocument.Parse(await (await vKit.Client.PostAsJsonAsync("/api/v1/episodes/quote", vKit.Body())).Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(0m, vQuote.GetProperty("totalUsd").GetDecimal());
        // 2 pictures, 4 shot pictures, 5 clip calls by the script's seconds (REQ-FN-162: a ComfyUI clip has no voice line).
        Assert.Equal(11, vQuote.GetProperty("callsToMake").GetInt32());
        Assert.Equal(2, vQuote.GetProperty("newCharacters").GetInt32());
        Assert.Equal("1280x704", vQuote.GetProperty("resolution").GetString());
        Assert.Empty(vKit.Orchestrator.Sent);
    }

    /// <summary>Codex check of 30 Dec 2026, F1: TechieRag's choice was hidden when ComfyUI lacked the talking node.</summary>
    [Fact(DisplayName = "REQ-RAG-013 Episodes offers This Mac (TechieRag) for talking shots whenever TechieRag is ready, also without ComfyUI's talking node")]
    public async Task TechieRagIsOfferedWithoutTheTalkingNode()
    {
        var vRag = NSubstitute.Substitute.For<TrStudio.Engine.Domain.Media.TechieRag.ITechieRagMedia>();
        NSubstitute.SubstituteExtensions.Returns(vRag.CheckOnDisk(NSubstitute.Arg.Any<TrStudio.Engine.Domain.Media.TechieRag.TechieRagModel>()), (string?)null);
        await using var vKit = await Kit.StartAsync(aServices => aServices.AddSingleton(vRag));
        vKit.ClipsProblem("ComfyUI does not have the talking node. In ComfyUI open Manager, choose Install via Git URL.");

        var vOptions = JsonDocument.Parse(await vKit.Client.GetStringAsync("/api/v1/episodes/options")).RootElement;
        var vMake = await vKit.Client.PostAsJsonAsync("/api/v1/episodes", new
        {
            files = new[] { new { name = "tea-hi.json", text = Kit.Script(aSpoken: true) } }, videoModelId = "local", pictureModelId = "local-pic-a", orientation = "vertical",
            captions = false, voice = "local", talking = ClipPlan.TechieRagChoice, talkingSize = "480x864",
        });

        Assert.True(vOptions.GetProperty("techieRagReady").GetBoolean());
        Assert.False(vOptions.GetProperty("clipsReady").GetBoolean());
        Assert.True(vOptions.GetProperty("localAvailable").GetBoolean());
        Assert.DoesNotContain("talking node", await vMake.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        // Owner run of 31 Dec 2026, in the installed app: the run itself stopped with "ComfyUI does not have the
        // talking node" because the maker checked ComfyUI's talking node again once the run began.
        var vRun = await vKit.WaitAsync();
        Assert.DoesNotContain("talking node", vRun.GetRawText(), StringComparison.Ordinal);
    }

    /// <summary>Astra check of 31 Dec 2026, point 1: the safety check judged "Meera" while the episode used "Meera (The Tea Stall)".</summary>
    [Fact(DisplayName = "REQ-UI-212 an Episodes TechieRag shot asks the consent of the character the episode uses, not another of the same name")]
    public async Task TheConsentAskedIsThatOfTheCharacterUsed()
    {
        var vRag = NSubstitute.Substitute.For<TrStudio.Engine.Domain.Media.TechieRag.ITechieRagMedia>();
        NSubstitute.SubstituteExtensions.Returns(vRag.CheckOnDisk(NSubstitute.Arg.Any<TrStudio.Engine.Domain.Media.TechieRag.TechieRagModel>()), (string?)null);
        await using var vKit = await Kit.StartAsync(aServices => aServices.AddSingleton(vRag));
        vKit.UseFakeClips();
        var vServices = vKit.Engine.Host.Services;
        var vCharacters = vServices.GetRequiredService<TrStudio.Models.Services.ICharacterService>();
        var vConsent = vServices.GetRequiredService<TrStudio.Models.Services.IConsentService>();
        foreach (var vName in new[] { "Meera", "Ravi" })
        {
            // The plain name has face and voice consent; the episode's own "Name (The Tea Stall)" has none.
            await vCharacters.CreateAsync(new CharacterUpsertRequest { Name = vName, Description = "a real person", IsRealPerson = true, IsAdult = true }, UserId, CancellationToken.None);
            await vCharacters.CreateAsync(new CharacterUpsertRequest { Name = $"{vName} (The Tea Stall)", Description = "a real person", IsRealPerson = true, IsAdult = true }, UserId, CancellationToken.None);
            foreach (var vModality in new[] { ConsentModality.Face, ConsentModality.Voice })
            {
                await vConsent.RecordAsync(new ConsentRecordRequest { SubjectReference = vName, Modality = vModality, EvidenceType = "signed form", ConsentGranted = true }, UserId, CancellationToken.None);
            }
        }

        var vMake = await vKit.Client.PostAsJsonAsync("/api/v1/episodes", new
        {
            files = new[] { new { name = "tea-hi.json", text = Kit.Script(aSpoken: true) } }, videoModelId = "local", pictureModelId = "local-pic-a", orientation = "vertical",
            captions = false, voice = "local", talking = ClipPlan.TechieRagChoice, talkingSize = "480x864",
        });
        vMake.EnsureSuccessStatusCode();
        var vRun = (await vKit.WaitAsync()).GetRawText();

        Assert.Contains("(The Tea Stall)", vRun, StringComparison.Ordinal);
        Assert.Contains("consent", vRun, StringComparison.Ordinal);
        // Only shot 3, the empty street with a voice-over and nobody in it, may go to TechieRag; Meera's and Ravi's shots are refused.
        var vAsked = NSubstitute.SubstituteExtensions.ReceivedCalls(vRag).Where(aCall => aCall.GetMethodInfo().Name == "MakeShotAsync")
            .Select(aCall => ((TrStudio.Engine.Domain.Media.TechieRag.TechieRagShot)aCall.GetArguments()[0]!).Prompt).ToList();
        Assert.All(vAsked, aPrompt => Assert.Contains("street", aPrompt, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>REQ-FN-154: with the voice server not answering, Local voice says how to start it and nothing is sent; no voice still works.</summary>
    [Fact(DisplayName = "REQ-FN-154 VoiceServerDownSaysHowToStartIt")]
    public async Task VoiceServerDownSaysHowToStartIt()
    {
        await using var vKit = await Kit.StartAsync();
        vKit.Voice.Ready = false;

        var vOptions = JsonDocument.Parse(await vKit.Client.GetStringAsync("/api/v1/episodes/options")).RootElement;
        Assert.False(vOptions.GetProperty("localVoiceReady").GetBoolean());
        Assert.Contains("own voice, which starts by itself", vOptions.GetProperty("localVoiceNote").GetString());

        var vQuote = await vKit.Client.PostAsJsonAsync("/api/v1/episodes/quote", vKit.Body());
        Assert.Equal(HttpStatusCode.BadRequest, vQuote.StatusCode);
        Assert.Contains("own voice, which starts by itself", await vQuote.Content.ReadAsStringAsync());
        var vMake = await vKit.MakeAsync(vKit.Body(), false);
        Assert.Contains("which starts by itself", vMake.GetProperty("error").GetString());
        Assert.Empty(vKit.Orchestrator.Sent);

        var vNoVoice = JsonDocument.Parse(await (await vKit.Client.PostAsJsonAsync("/api/v1/episodes/quote", vKit.Body("none"))).Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(11, vNoVoice.GetProperty("callsToMake").GetInt32());
    }

    /// <summary>REQ-UI-174: a Local call that waits for ComfyUI says so on its bar.</summary>
    [Fact(DisplayName = "REQ-UI-174 WaitingCallSaysWaitingForComfyUI")]
    public void WaitingCallSaysWaitingForComfyUi()
    {
        Assert.Equal("Waiting for ComfyUI", EpisodeScreenRules.TakeWord("Running", LocalEpisodePlan.WaitingNote));
        Assert.Equal("Making", EpisodeScreenRules.TakeWord("Running", null));
        Assert.Equal("ms-bar-muted", EpisodeScreenRules.TakeBar("Running", LocalEpisodePlan.WaitingNote));
        Assert.Equal(0, EpisodeScreenRules.TakeFill("Running", LocalEpisodePlan.WaitingNote));
        Assert.Equal("21.4 GB", EpisodeScreenRules.Memory(21.4m));
        Assert.Equal("—", EpisodeScreenRules.Memory(null));
    }

    /// <summary>REQ-FN-154: with the real ffmpeg, a spoken line is placed at its shot's start in the finished file and can be heard there, not before.</summary>
    [FfmpegFact(DisplayName = "REQ-FN-154 SpokenLineIsMixedInAtItsShotStart")]
    public async Task SpokenLineIsMixedInAtItsShotStart()
    {
        var vFolder = Path.Combine(TestTemp.Root, "trstudio-local-voice-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(vFolder);
        var vClipA = FfmpegCli.MakeClip(vFolder, "a", 2.0);
        var vClipB = FfmpegCli.MakeClip(vFolder, "b", 2.0);
        var vWav = Path.Combine(vFolder, "line.wav");
        using (var vMake = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ffmpeg", $"-y -f lavfi -i sine=frequency=440:duration=1 \"{vWav}\"") { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false })!)
        {
            vMake.StandardError.ReadToEnd();
            vMake.WaitForExit();
        }

        var vComposer = new FfmpegEpisodeComposer(new FfmpegRunner(Microsoft.Extensions.Logging.Abstractions.NullLogger<FfmpegRunner>.Instance), Microsoft.Extensions.Logging.Abstractions.NullLogger<FfmpegEpisodeComposer>.Instance);
        var vOutput = Path.Combine(vFolder, "out.mp4");
        var vResult = await vComposer.ComposeAsync(new EpisodeComposition(
            new[] { EpisodeSegment.Clip(vClipA, 2), EpisodeSegment.Clip(vClipB, 2) }, Array.Empty<EpisodeOverlay>(), 320, 180, vOutput,
            new[] { new EpisodeVoice(vWav, 2.0) }));

        Assert.True(vResult.Ok, vResult.Problem);
        Assert.Equal(4.0, vResult.DurationSeconds, 0.3);
        // The first 2 seconds are silent; the line is heard between 2 and 3 seconds.
        Assert.True(LoudestDb(vOutput, 0, 1.8) < -60, "the first shot should be silent");
        Assert.True(LoudestDb(vOutput, 2.1, 0.8) > -30, "the line should be heard at the second shot's start");
        Directory.Delete(vFolder, true);
    }

    private static double LoudestDb(string aPath, double aStart, double aSeconds)
    {
        var vArgs = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"-hide_banner -ss {aStart} -t {aSeconds} -i \"{aPath}\" -vn -af volumedetect -f null -");
        using var vProcess = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ffmpeg", vArgs) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false })!;
        var vText = vProcess.StandardError.ReadToEnd();
        vProcess.WaitForExit();
        var vMatch = System.Text.RegularExpressions.Regex.Match(vText, @"max_volume: (-?[0-9.]+|-inf) dB");
        return vMatch.Success && double.TryParse(vMatch.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var vDb) ? vDb : -999;
    }
}
