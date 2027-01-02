using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Venice;
using TrStudio.Engine.Infrastructure.Jobs;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;
using TrStudioUI.Pages.Episodes;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>A stand-in episode joiner: records what it was asked and writes a small file.</summary>
internal sealed class FakeEpisodeComposer : IEpisodeComposer
{
    public string Name => "fake episode joiner";

    public bool IsAvailable => true;

    public List<EpisodeComposition> Calls { get; } = new();

    public Task<EpisodeComposeResult> ComposeAsync(EpisodeComposition aComposition, CancellationToken aCancellationToken = default)
    {
        Calls.Add(aComposition);
        File.WriteAllBytes(aComposition.OutputPath, aComposition.Segments.Where(aSegment => aSegment.ClipPath is not null).SelectMany(aSegment => File.ReadAllBytes(aSegment.ClipPath!)).ToArray());
        return Task.FromResult(new EpisodeComposeResult(true, aComposition.Segments.Sum(aSegment => aSegment.Seconds), aComposition.Width, aComposition.Height, null));
    }
}

/// <summary>Sample Lekhak files in both forms (the shape of docs/reference/Lekhak-Episode*.cs.txt).</summary>
internal static class LekhakSamples
{
    public const string MeeraLook = "a 28-year-old Indian woman with shoulder-length black hair, a mustard cotton kurta and small silver earrings";
    public const string RaviLook = "a 60-year-old Indian man with a grey beard, round glasses and a brown shawl";

    public static string Json(bool aWithCharacters = true, int aShots = 4) => JsonSerializer.Serialize(new
    {
        shapeVersion = 1,
        seriesId = 42,
        title = "The Tea Stall",
        language = "English",
        rating = "U",
        premise = "A daughter returns to her father's tea stall.",
        characters = aWithCharacters
            ? new object[] { new { name = "Meera", look = MeeraLook }, new { name = "Ravi", look = RaviLook } }
            : Array.Empty<object>(),
        plan = new[] { "She comes home.", "He forgives." },
        parts = new[]
        {
            new
            {
                partNumber = 1,
                hook = "She left ten years ago.",
                shots = Enumerable.Range(1, aShots).Select(aIndex => new
                {
                    shotNumber = aIndex,
                    seen = aIndex % 2 == 1 || !aWithCharacters
                        ? $"Dawn at a tea stall in Pune. {(aWithCharacters ? "Meera, " + MeeraLook + "," : "A woman")} walks in, shot {aIndex}."
                        : $"Ravi, {RaviLook}, pours tea, shot {aIndex}.",
                    characters = aWithCharacters ? new[] { aIndex % 2 == 1 ? "Meera" : "Ravi" } : Array.Empty<string>(),
                    spoken = aIndex == 3 ? string.Empty : $"Line {aIndex}, \"quoted\".",
                    spokenBy = aIndex == 3 ? null : aIndex == 4 ? "voice-over" : aWithCharacters ? (aIndex % 2 == 1 ? "Meera" : "Ravi") : "voice-over",
                    onScreenText = aIndex == 1 ? "Pune, 6 a.m." : null,
                    seconds = 4
                }).ToArray(),
                closingLine = "Will he speak to her?",
                totalSeconds = aShots * 4
            }
        }
    });

    public const string PartText = """
        PART 2 (14 seconds)
        HOOK: He kept her cup.

        SHOT 1 (5 seconds)
        SEEN: Ravi, a 60-year-old Indian man with a grey beard, round glasses and a brown shawl, holds a chipped cup.
        SPOKEN (Ravi): I never threw it away.
        ON SCREEN: Ten years later

        SHOT 2 (4 seconds)
        SEEN: Close on the cup in his hands.

        SHOT 3 (5 seconds)
        SEEN: Meera smiles through tears.
        SPOKEN (voice-over): Some things wait.

        CLOSING LINE: Tomorrow, the truth.
        """;

    public const string SeriesText = """
        The Tea Stall
        English · U · 2 parts planned

        PREMISE: A daughter returns to her father's tea stall.

        CHARACTERS
        - Meera: a 28-year-old Indian woman with shoulder-length black hair, a mustard cotton kurta and small silver earrings
        - Ravi: a 60-year-old Indian man with a grey beard, round glasses and a brown shawl

        PLAN
        1. She comes home.
        2. He forgives.

        ----------------------------------------
        PART 1 (8 seconds)
        HOOK: She left ten years ago.

        SHOT 1 (4 seconds)
        SEEN: Meera, a 28-year-old Indian woman with shoulder-length black hair, a mustard cotton kurta and small silver earrings, walks in.
        SPOKEN (Meera): Baba?

        SHOT 2 (4 seconds)
        SEEN: Ravi, a 60-year-old Indian man with a grey beard, round glasses and a brown shawl, looks up.
        SPOKEN (Ravi): Meera.

        CLOSING LINE: Will he speak to her?
        """;
}

/// <summary>Reading Lekhak files and planning the calls (REQ-FN-141, REQ-UI-163, REQ-FN-143, REQ-FN-144).</summary>
public class EpisodeScriptTests
{
    /// <summary>REQ-FN-141: the JSON file is read with its characters, shots, speech and on-screen text.</summary>
    [Fact(DisplayName = "REQ-FN-141 JsonFileIsRead")]
    public void JsonFileIsRead()
    {
        var vResult = EpisodeScriptReader.Read(LekhakSamples.Json(), "tea-stall.json");

        Assert.True(vResult.Ok, string.Join(" ", vResult.Faults));
        var vFile = vResult.File!;
        Assert.Equal("The Tea Stall", vFile.Title);
        Assert.Equal("lekhak-42", vFile.SeriesKey);
        Assert.Equal(new[] { "Meera", "Ravi" }, vFile.Characters.Select(aCharacter => aCharacter.Name));
        var vPart = Assert.Single(vFile.Parts);
        Assert.Equal(4, vPart.Shots.Count);
        Assert.Equal("Pune, 6 a.m.", vPart.Shots[0].OnScreenText);
        Assert.Equal("Meera", vPart.Shots[0].SpokenBy);
        Assert.Equal(16, vPart.TotalSeconds);
    }

    /// <summary>REQ-FN-141: a part in Lekhak's text form is read, with speakers, silent shots and on-screen text.</summary>
    [Fact(DisplayName = "REQ-FN-141 PartTextIsRead")]
    public void PartTextIsRead()
    {
        var vResult = EpisodeScriptReader.Read(LekhakSamples.PartText, "part-2.txt");

        Assert.True(vResult.Ok, string.Join(" ", vResult.Faults));
        var vPart = Assert.Single(vResult.File!.Parts);
        Assert.Equal(2, vPart.PartNumber);
        Assert.Equal("He kept her cup.", vPart.Hook);
        Assert.Equal("Tomorrow, the truth.", vPart.ClosingLine);
        Assert.Equal(new[] { 5, 4, 5 }, vPart.Shots.Select(aShot => aShot.Seconds));
        Assert.Equal("Ravi", vPart.Shots[0].SpokenBy);
        Assert.Equal("I never threw it away.", vPart.Shots[0].Spoken);
        Assert.Equal("Ten years later", vPart.Shots[0].OnScreenText);
        Assert.Equal(string.Empty, vPart.Shots[1].Spoken);
        Assert.Equal("voice-over", vPart.Shots[2].SpokenBy);
    }

    /// <summary>REQ-FN-141: a whole series in text form gives its characters, and each shot names the characters whose look it carries.</summary>
    [Fact(DisplayName = "REQ-FN-141 SeriesTextGivesCharactersAndShotCharacters")]
    public void SeriesTextGivesCharactersAndShotCharacters()
    {
        var vResult = EpisodeScriptReader.Read(LekhakSamples.SeriesText, "series.txt");

        Assert.True(vResult.Ok, string.Join(" ", vResult.Faults));
        Assert.Equal("The Tea Stall", vResult.File!.Title);
        Assert.Equal(2, vResult.File.Characters.Count);
        var vPart = Assert.Single(vResult.File.Parts);
        Assert.Equal(new[] { "Meera" }, vPart.Shots[0].Characters);
        Assert.Equal(new[] { "Ravi" }, vPart.Shots[1].Characters);
    }

    /// <summary>REQ-FN-141: a file that is not Lekhak's says so in plain words; a long story is not held to Lekhak's old 3 to 6 shots.</summary>
    [Fact(DisplayName = "REQ-FN-141 BadFileSaysWhyAndLongStoryIsAccepted")]
    public void BadFileSaysWhyAndLongStoryIsAccepted()
    {
        Assert.False(EpisodeScriptReader.Read("hello there", "notes.txt").Ok);
        Assert.Contains("not valid JSON", EpisodeScriptReader.Read("{ nope", "x.json").Faults[0]);
        var vLong = EpisodeScriptReader.Read(LekhakSamples.Json(true, 150), "long.json");
        Assert.True(vLong.Ok, string.Join(" ", vLong.Faults));
        Assert.Equal(150, vLong.File!.Parts[0].Shots.Count);
    }

    /// <summary>REQ-UI-163: shots are packed into calls of at most 15 s whose asked lengths waste the fewest seconds.</summary>
    [Fact(DisplayName = "REQ-UI-163 ShotsArePackedIntoFewestPaidSeconds")]
    public void ShotsArePackedIntoFewestPaidSeconds()
    {
        Assert.Equal(new[] { 4 }, EpisodePlanner.Split(new[] { 4, 3, 3, 5 }));
        Assert.Equal(new[] { 2 }, EpisodePlanner.Split(new[] { 7, 7 }));
        Assert.Equal(new[] { 1, 1 }, EpisodePlanner.Split(new[] { 9, 9 }));
        Assert.Equal(10, EpisodePlanner.ModelLengthFor(10));
        Assert.Equal(15, EpisodePlanner.ModelLengthFor(11));
        Assert.Equal(30, EpisodePlanner.ModelLengthFor(40));
        Assert.Equal(new[] { 1 }, EpisodePlanner.Split(new[] { 22 }));
        var vSplit = EpisodePlanner.Split(Enumerable.Repeat(5, 150).ToList());
        Assert.Equal(150, vSplit.Sum());
        Assert.Equal(50, vSplit.Count);
    }

    /// <summary>REQ-UI-163: each call's prompt is in the multi-shot form with every shot's spoken line as its speech.</summary>
    [Fact(DisplayName = "REQ-UI-163 PromptCarriesTimingAndSpeech")]
    public void PromptCarriesTimingAndSpeech()
    {
        var vFile = EpisodeScriptReader.Read(LekhakSamples.Json(), "x.json").File!;
        var vTakes = EpisodePlanner.Plan(vFile, vFile.Parts[0], "black and white pencil sketch", EpisodeOrientation.Horizontal);

        Assert.Equal(new[] { 1, 2, 3 }, vTakes[0].ShotNumbers);
        Assert.Equal(12, vTakes[0].Seconds);
        Assert.Equal(15, vTakes[0].ModelSeconds);
        var vPrompt = vTakes[0].Prompt;
        Assert.Contains("Look: black and white pencil sketch.", vPrompt);
        Assert.Contains("Wide 16:9", vPrompt);
        Assert.Contains("Meera is the person in @Image1; Ravi is the person in @Image2.", vPrompt);
        Assert.Contains("0-4s: ", vPrompt);
        Assert.Contains("4-8s: ", vPrompt);
        Assert.Contains("8-12s: ", vPrompt);
        Assert.Contains("Meera says only: \"Line 1, 'quoted'.\"", vPrompt);
        Assert.Contains("Ravi says only: \"Line 2, 'quoted'.\"", vPrompt);
        Assert.Contains("No one speaks.", vPrompt);
        Assert.Contains("A calm narrator's voice-over says only: \"Line 4", vTakes[1].Prompt);
        Assert.Contains("no subtitles", vPrompt);
    }

    /// <summary>REQ-FN-143: horizontal is 1920 by 1080 and the default; vertical is 1080 by 1920.</summary>
    [Fact(DisplayName = "REQ-FN-143 HorizontalIsTheDefault")]
    public void HorizontalIsTheDefault()
    {
        Assert.Equal((1920, 1080), EpisodeOrientation.Size(null));
        Assert.Equal((1920, 1080), EpisodeOrientation.Size("horizontal"));
        Assert.Equal((1080, 1920), EpisodeOrientation.Size("vertical"));
        Assert.Equal("16:9", EpisodeOrientation.Aspect("anything"));
        Assert.Equal("9:16", EpisodeOrientation.Aspect("vertical"));
        Assert.Contains("Vertical 9:16", EpisodePlanner.Prompt(Array.Empty<EpisodeShotInfo>(), Array.Empty<string>(), null, "vertical"));
    }

    /// <summary>REQ-FN-144: the hook and closing line are cards; on-screen text always shows; spoken lines show only with Captions.</summary>
    [Fact(DisplayName = "REQ-FN-144 CaptionsOnlyWhenTicked")]
    public void CaptionsOnlyWhenTicked()
    {
        var vPart = EpisodeScriptReader.Read(LekhakSamples.Json(), "x.json").File!.Parts[0];
        var vAll = new HashSet<int> { 1, 2, 3, 4 };

        var vOff = EpisodePlanner.Overlays(vPart, vAll, false);
        Assert.Equal(2, vOff.Count(aOverlay => aOverlay.Kind == EpisodePlanner.TitleKind));
        Assert.Contains(vOff, aOverlay => aOverlay.Kind == "onscreen" && aOverlay.Text == "Pune, 6 a.m." && aOverlay.StartSeconds == 0);
        Assert.DoesNotContain(vOff, aOverlay => aOverlay.Kind == "caption");

        var vOn = EpisodePlanner.Overlays(vPart, vAll, true);
        Assert.Equal(3, vOn.Count(aOverlay => aOverlay.Kind == "caption"));
        var vSkipped = EpisodePlanner.Overlays(vPart, new HashSet<int> { 1, 2 }, true);
        var vTwoShots = vPart.Shots.Where(aShot => aShot.ShotNumber is 1 or 2).Sum(aShot => aShot.Seconds);
        Assert.Equal(EpisodePlanner.TitleKind, vSkipped.Last().Kind);
        Assert.Equal(vTwoShots, vSkipped.Last().EndSeconds);
    }

    /// <summary>REQ-UI-178: no black card: the hook is drawn over the start of the first shot and the closing line over the end of the last.</summary>
    [Fact(DisplayName = "REQ-UI-178 HookAndClosingAreOverTheShotsNotBlack")]
    public void HookAndClosingAreOverTheShotsNotBlack()
    {
        var vPart = EpisodeScriptReader.Read(LekhakSamples.Json(), "x.json").File!.Parts[0];
        var vAll = vPart.Shots.Select(aShot => aShot.ShotNumber).ToHashSet();
        var vTotal = vPart.Shots.Where(aShot => aShot.Seconds > 0).Sum(aShot => aShot.Seconds);
        var vOverlays = EpisodePlanner.Overlays(vPart, vAll, false);

        Assert.DoesNotContain(vOverlays, aOverlay => aOverlay.Kind == "card");
        var vHook = vOverlays.First(aOverlay => aOverlay.Text == vPart.Hook);
        Assert.Equal(0, vHook.StartSeconds);
        Assert.True(vHook.EndSeconds <= vTotal);
        var vClosing = vOverlays.Last(aOverlay => aOverlay.Text == vPart.ClosingLine);
        Assert.Equal(vTotal, vClosing.EndSeconds);
        Assert.True(vClosing.StartSeconds >= 0);
        Assert.Equal((1080, 1080), EpisodeOrientation.Size(EpisodeOrientation.Square));
        Assert.Equal(EpisodeOrientation.Square, EpisodeOrientation.Normalise("square"));
    }

    /// <summary>REQ-UI-164: the screen's words: price on the button, Carry on when calls are kept, state words and sizes.</summary>
    [Fact(DisplayName = "REQ-UI-164 ScreenWordsAndPrice")]
    public void ScreenWordsAndPrice()
    {
        Assert.Equal("Make episode — $1.30", EpisodeScreenRules.MakeLabel(1.3m, 0));
        Assert.Equal("Carry on — $0.65", EpisodeScreenRules.MakeLabel(0.65m, 2));
        Assert.Equal("Make episode", EpisodeScreenRules.MakeLabel(null, 0));
        Assert.Equal("Making", EpisodeScreenRules.TakeWord("Running"));
        Assert.Equal("Left out", EpisodeScreenRules.TakeWord("Skipped"));
        Assert.Equal("ms-bar-active", EpisodeScreenRules.TakeBar("Running"));
        Assert.Equal("8:05", EpisodeScreenRules.Length(485));
        Assert.Equal("1.0 MB", EpisodeScreenRules.FileSize(1048576));
        Assert.Equal("Shots 1–3", EpisodeScreenRules.Shots(new[] { 1, 2, 3 }));
        Assert.True(EpisodeScreenRules.IsScriptFile("Part 1.JSON"));
        Assert.False(EpisodeScreenRules.IsScriptFile("cover.png"));
        Assert.Equal("~/Movies/TrStudio", EpisodeScreenRules.Folder("/Users/x/Library/Containers/com.techierathore.trstudio/Data/Movies/TrStudio"));
    }
}

/// <summary>Make episode on the real engine over a stand-in Venice (REQ-FN-142, REQ-FN-145, REQ-FN-146, REQ-UI-165).</summary>
public class EpisodeRunTests
{
    private const string UserId = "user-a";

    private sealed class Kit : IAsyncDisposable
    {
        private Kit(DesktopEngine aEngine, FakeVeniceHandler aVenice, FakeEpisodeComposer aComposer)
        {
            Engine = aEngine;
            Venice = aVenice;
            Composer = aComposer;
            Client = aEngine.Client(aEngine.SignIn(UserRole.Creator, UserId));
        }

        public DesktopEngine Engine { get; }

        public FakeVeniceHandler Venice { get; }

        public FakeEpisodeComposer Composer { get; }

        public HttpClient Client { get; }

        public static async Task<Kit> StartAsync(FakeVeniceHandler aVenice)
        {
            var vComposer = new FakeEpisodeComposer();
            var vEngine = await DesktopEngine.StartAsync(aConfigure: aServices =>
            {
                aServices.AddHttpClient(VeniceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => aVenice);
                aServices.AddSingleton<IEpisodeComposer>(vComposer);
                // No ComfyUI answers in these tests, so no film shot can be made either.
                FakeFilmClips.Add(aServices, new(), () => "ComfyUI is not connected.");
                aServices.AddSingleton(new InAppJobRunnerOptions { WorkerCount = 1, RetryDelays = Array.Empty<TimeSpan>() });
            });
            await vEngine.Host.Services.GetRequiredService<IKeyStore>().StoreAsync("Venice", VeniceTestKit.StoredKey);
            await vEngine.Host.Services.GetRequiredService<IProviderKeyRepository>().SetBaseUrlAsync("Venice", VeniceTestKit.StoredBaseUrl);
            vEngine.Scalar("UPDATE \"RegistryModel\" SET \"IsEnabled\" = 1 WHERE \"RegistryModelId\" IN ('venice-wan3-r2v', 'venice-wan3-i2v')");
            return new Kit(vEngine, aVenice, vComposer);
        }

        public object Body(string aJson, bool aCaptions = false) => new
        {
            files = new[] { new { name = "tea.json", text = aJson } },
            videoModelId = EpisodeService.ReferenceModelId,
            orientation = "horizontal",
            captions = aCaptions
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

    private static FakeVeniceHandler Venice(int aClips = 6, bool aFailFirstQueue = false)
    {
        var vVenice = new FakeVeniceHandler();
        vVenice.Json("video/quote", "{\"quote\":0.98}");
        if (aFailFirstQueue)
        {
            vVenice.Json("video/queue", "{\"error\":\"busy\"}", System.Net.HttpStatusCode.InternalServerError);
            vVenice.Json("video/queue", "{\"error\":\"busy\"}", System.Net.HttpStatusCode.InternalServerError);
        }

        vVenice.Json("video/queue", "{\"model\":\"wan-3-0-reference-to-video\",\"queue_id\":\"q-ep\"}");
        for (byte vClip = 1; vClip <= aClips; vClip++)
        {
            vVenice.Binary("video/retrieve", new byte[] { 0, 0, 0, 24, 102, 116, 121, 112, vClip }, "video/mp4");
        }

        vVenice.Json("video/complete", "{\"success\":true}");
        return vVenice;
    }

    /// <summary>REQ-UI-165: an episode of four shots becomes two calls with voice, joined with the hook and closing cards into a 1920 by 1080 file written to the output folder with its text file.</summary>
    [Fact(DisplayName = "REQ-UI-165 EpisodeIsMadeJoinedAndWritten")]
    public async Task EpisodeIsMadeJoinedAndWritten()
    {
        await using var vKit = await Kit.StartAsync(Venice());

        var vQuote = JsonDocument.Parse(await (await vKit.Client.PostAsJsonAsync("/api/v1/episodes/quote", vKit.Body(LekhakSamples.Json(false)))).Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(2, vQuote.GetProperty("callsToMake").GetInt32());
        Assert.Equal(1.96m, vQuote.GetProperty("totalUsd").GetDecimal());

        await vKit.MakeAsync(vKit.Body(LekhakSamples.Json(false)));
        var vRun = await vKit.WaitAsync();

        Assert.Equal("Succeeded", vRun.GetProperty("state").GetString());
        var vQueued = vKit.Venice.To("video/queue").Select(aRequest => JsonDocument.Parse(aRequest.Body!).RootElement).ToList();
        Assert.Equal(2, vQueued.Count);
        Assert.True(vQueued.All(aBody => aBody.GetProperty("audio").GetBoolean()));
        Assert.Equal("16:9", vQueued[0].GetProperty("aspect_ratio").GetString());
        Assert.Equal("15s", vQueued[0].GetProperty("duration").GetString());
        Assert.Contains("says only:", vQueued[0].GetProperty("prompt").GetString());
        var vComposition = Assert.Single(vKit.Composer.Calls);
        Assert.Equal((1920, 1080), (vComposition.Width, vComposition.Height));
        // BRD-291 (4 Dec 2026): no black card; the hook and the closing line are written over the first and last shots.
        Assert.All(vComposition.Segments, aSegment => Assert.NotNull(aSegment.ClipPath));
        Assert.Contains(vComposition.Overlays, aOverlay => aOverlay.Kind == EpisodePlanner.TitleKind && aOverlay.Text == "She left ten years ago." && aOverlay.StartSeconds == 0);
        Assert.Contains(vComposition.Overlays, aOverlay => aOverlay.Kind == EpisodePlanner.TitleKind && aOverlay.Text == "Will he speak to her?");
        Assert.Equal(new double[] { 12, 4 }, vComposition.Segments.Where(aSegment => aSegment.ClipPath is not null).Select(aSegment => aSegment.Seconds));
        Assert.DoesNotContain(vComposition.Overlays, aOverlay => aOverlay.Kind == "caption");
        var vOutput = vRun.GetProperty("outputPath").GetString()!;
        Assert.True(File.Exists(vOutput), vOutput);
        Assert.Equal("The Tea Stall - Part 1 - 720p.mp4", Path.GetFileName(vOutput));
        Assert.StartsWith(vKit.Engine.Folder, vOutput);
        Assert.Contains("The Tea Stall — Part 1", File.ReadAllText(Path.ChangeExtension(vOutput, ".txt")));
        Assert.Equal(1920, vRun.GetProperty("width").GetInt32());
        Assert.True(vRun.GetProperty("resultAssetId").GetGuid() != Guid.Empty);
    }

    /// <summary>REQ-FN-146: pressing Make episode again after a stop sends only the unfinished calls; the finished one is not paid twice; an episode already made sends nothing.</summary>
    [Fact(DisplayName = "REQ-FN-146 CarryOnSendsOnlyUnfinishedCalls")]
    public async Task CarryOnSendsOnlyUnfinishedCalls()
    {
        await using var vKit = await Kit.StartAsync(Venice());
        var vBody = vKit.Body(LekhakSamples.Json(false));
        var vService = vKit.Engine.Host.Services.GetRequiredService<EpisodeService>();
        var vRepository = vKit.Engine.Host.Services.GetRequiredService<IEpisodeRepository>();

        // A run whose first call finished before a stop, as the store keeps it.
        await vKit.MakeAsync(vBody);
        var vFirst = await vKit.WaitAsync();
        var vRunId = vFirst.GetProperty("runId").GetGuid();
        var vRun = (await vRepository.GetAsync(vRunId, UserId))!;
        vRun.State = EpisodeStates.Stopped;
        vRun.ResultAssetId = null;
        vRun.Takes[1].State = EpisodeStates.Pending;
        vRun.Takes[1].AssetId = null;
        vRun.Takes[1].JobId = null;
        vRun.Takes[1].Attempts = 0;
        await vRepository.UpdateRunAsync(vRun);
        await vRepository.UpdateTakeAsync(vRun.Takes[1]);
        var vSentBefore = vKit.Venice.To("video/queue").Count;

        var vQuote = await vService.QuoteAsync(JsonSerializer.Deserialize<EpisodeRequest>(JsonSerializer.Serialize(vBody), new JsonSerializerOptions(JsonSerializerDefaults.Web))!, UserId);
        Assert.Equal(1, vQuote.CallsToMake);
        Assert.Equal(1, vQuote.CallsKept);

        await vKit.MakeAsync(vBody);
        var vCarried = await vKit.WaitAsync();
        Assert.Equal(vRunId, vCarried.GetProperty("runId").GetGuid());
        Assert.Equal("Succeeded", vCarried.GetProperty("state").GetString());
        Assert.Equal(vSentBefore + 1, vKit.Venice.To("video/queue").Count);

        // Already made with the same choices: nothing is sent.
        var vAgain = await vKit.MakeAsync(vBody, false);
        Assert.Contains("already made", vAgain.GetProperty("error").GetString());
        Assert.Equal(vSentBefore + 1, vKit.Venice.To("video/queue").Count);
    }

    /// <summary>REQ-FN-145, REQ-NFR-007: a paid call that fails is never sent a second time by itself; the user's click on the shot places the new order, and the episode is put together again with it.</summary>
    [Fact(DisplayName = "REQ-FN-145 REQ-NFR-007 a paid shot that failed is ordered once, left out with its note, and ordered again only by the user's click")]
    public async Task FailedPaidCallWaitsForTheUser()
    {
        var vVenice = Failing(1);
        await using var vKit = await Kit.StartAsync(vVenice);

        var vRunId = (await vKit.MakeAsync(vKit.Body(LekhakSamples.Json(false)))).GetProperty("runIds")[0].GetGuid();
        var vRun = await vKit.WaitAsync();
        Assert.Equal(2, vKit.Venice.To("video/queue").Count);
        Assert.Equal(("Succeeded", "Skipped", 1), (vRun.GetProperty("state").GetString(), vRun.GetProperty("takes")[0].GetProperty("state").GetString(), vRun.GetProperty("takes")[0].GetProperty("attempts").GetInt32()));
        Assert.Contains("Left out: ", vRun.GetProperty("message").GetString());
        var vFirst = vRun.GetProperty("takes")[0].GetProperty("takeIndex").GetInt32();
        Assert.Contains("Venice may already have charged for this order.", vRun.GetProperty("takes")[0].GetProperty("note").GetString());
        var vOrder = vRun.GetProperty("orders").GetProperty(vFirst.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(("Venice", true, true), (vOrder.GetProperty("paidTo").GetString(), vOrder.GetProperty("canFetchOrder").GetBoolean(), vOrder.GetProperty("mayBeCharged").GetBoolean()));

        // A shot that is in the episode has no order to place again.
        Assert.False((await vKit.Client.PostAsJsonAsync($"/api/v1/episodes/{vRunId}/order", new { take = vFirst + 1, newOrder = true })).IsSuccessStatusCode);
        Assert.Equal(2, vKit.Venice.To("video/queue").Count);

        (await vKit.Client.PostAsJsonAsync($"/api/v1/episodes/{vRunId}/order", new { take = vFirst, newOrder = true })).EnsureSuccessStatusCode();
        vRun = await vKit.WaitAsync();
        Assert.Equal(3, vKit.Venice.To("video/queue").Count);
        Assert.Equal(("Succeeded", "Succeeded", 2), (vRun.GetProperty("state").GetString(), vRun.GetProperty("takes")[0].GetProperty("state").GetString(), vRun.GetProperty("takes")[0].GetProperty("attempts").GetInt32()));
        Assert.Equal(2, vKit.Composer.Calls[^1].Segments.Count(aSegment => aSegment.ClipPath is not null));
    }

    /// <summary>REQ-NFR-007: the order of a shot that was left out is fetched under its own number; nothing new is ordered.</summary>
    [Fact(DisplayName = "REQ-NFR-007 a paid shot that was left out is fetched again under its number: no new order")]
    public async Task LeftOutShotIsFetched()
    {
        await using var vKit = await Kit.StartAsync(Failing(1));
        var vRunId = (await vKit.MakeAsync(vKit.Body(LekhakSamples.Json(false)))).GetProperty("runIds")[0].GetGuid();
        var vShot = (await vKit.WaitAsync()).GetProperty("takes")[0];
        Assert.Equal("Skipped", vShot.GetProperty("state").GetString());

        (await vKit.Client.PostAsJsonAsync($"/api/v1/episodes/{vRunId}/order", new { take = vShot.GetProperty("takeIndex").GetInt32(), newOrder = false })).EnsureSuccessStatusCode();
        var vRun = await vKit.WaitAsync();
        Assert.Equal(2, vKit.Venice.To("video/queue").Count);
        Assert.Equal(("Succeeded", "Succeeded"), (vRun.GetProperty("state").GetString(), vRun.GetProperty("takes")[0].GetProperty("state").GetString()));
    }

    private static FakeVeniceHandler Failing(int aTimes)
    {
        var vVenice = new FakeVeniceHandler();
        vVenice.Json("video/quote", "{\"quote\":0.98}");
        vVenice.Json("video/queue", "{\"model\":\"wan-3-0-reference-to-video\",\"queue_id\":\"q-ep\"}");
        for (var vTime = 0; vTime < aTimes; vTime++)
        {
            vVenice.Json("video/retrieve", "{\"status\":\"FAILED\",\"error\":\"content filtered\"}", System.Net.HttpStatusCode.BadRequest);
        }

        for (byte vClip = 1; vClip <= 4; vClip++)
        {
            vVenice.Binary("video/retrieve", new byte[] { 0, 0, 0, 24, 102, 116, 121, 112, vClip }, "video/mp4");
        }

        vVenice.Json("video/complete", "{\"success\":true}");
        return vVenice;
    }

    /// <summary>REQ-FN-145: a call that fails is left out with a note and the episode still finishes with the other shots.</summary>
    [Fact(DisplayName = "REQ-FN-145 FailedCallIsLeftOutAndEpisodeFinishes")]
    public async Task FailedCallIsLeftOutAndEpisodeFinishes()
    {
        await using var vKit = await Kit.StartAsync(Failing(1));

        await vKit.MakeAsync(vKit.Body(LekhakSamples.Json(false), true));
        var vRun = await vKit.WaitAsync();

        Assert.Equal("Succeeded", vRun.GetProperty("state").GetString());
        var vTakes = vRun.GetProperty("takes").EnumerateArray().ToList();
        Assert.Equal("Skipped", vTakes[0].GetProperty("state").GetString());
        Assert.False(string.IsNullOrWhiteSpace(vTakes[0].GetProperty("note").GetString()));
        var vComposition = Assert.Single(vKit.Composer.Calls);
        Assert.Single(vComposition.Segments, aSegment => aSegment.ClipPath is not null);
        Assert.Contains(vComposition.Overlays, aOverlay => aOverlay.Kind == "caption");
    }

    /// <summary>REQ-FN-142: a character's picture made earlier for the series is reused and sent with every call it is in; no picture is made again.</summary>
    [Fact(DisplayName = "REQ-FN-142 CharacterPictureIsReusedAndSentAsReference")]
    public async Task CharacterPictureIsReusedAndSentAsReference()
    {
        await using var vKit = await Kit.StartAsync(Venice());
        var vServices = vKit.Engine.Host.Services;
        var vRepository = vServices.GetRequiredService<IEpisodeRepository>();
        foreach (var vName in new[] { "Meera", "Ravi" })
        {
            var vPicture = Path.Combine(vKit.Engine.Folder, vName + ".png");
            await File.WriteAllBytesAsync(vPicture, VeniceTestKit.Png(32, 32));
            var vAssetId = Guid.NewGuid();
            await vServices.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset
            {
                AssetId = vAssetId,
                JobId = Guid.NewGuid(),
                UserId = UserId,
                Kind = "image",
                StoragePath = vPicture,
                ModelId = "stub-echo",
                CreatedUtc = DateTime.UtcNow
            });
            await vRepository.SaveCharacterAsync(new EpisodeCharacter { UserId = UserId, SeriesKey = "lekhak-42", Name = vName, Look = "x", PictureAssetId = vAssetId, CreatedUtc = DateTime.UtcNow.AddDays(-1) });
        }

        await vKit.MakeAsync(vKit.Body(LekhakSamples.Json(true)));
        var vRun = await vKit.WaitAsync();

        Assert.Equal("Succeeded", vRun.GetProperty("state").GetString());
        Assert.Empty(vKit.Venice.To("image/generate"));
        var vFirst = JsonDocument.Parse(vKit.Venice.To("video/queue")[0].Body!).RootElement;
        Assert.Equal(2, vFirst.GetProperty("reference_image_urls").GetArrayLength());
        Assert.Contains("@Image1", vFirst.GetProperty("prompt").GetString());
    }

    /// <summary>REQ-UI-166: Local with no ComfyUI answering says so and sends nothing.</summary>
    [Fact(DisplayName = "REQ-UI-166 LocalWithoutComfyUiSaysSo")]
    public async Task LocalWithoutComfyUiSaysSo()
    {
        await using var vKit = await Kit.StartAsync(Venice());
        var vOptions = JsonDocument.Parse(await vKit.Client.GetStringAsync("/api/v1/episodes/options")).RootElement;
        // REQ-FN-195: this Mac's own engines need no ComfyUI, so Local can be chosen; the way through ComfyUI is still refused with its reason.
        Assert.True(vOptions.GetProperty("thisMacReady").GetBoolean());
        Assert.True(vOptions.GetProperty("localAvailable").GetBoolean());
        Assert.False(vOptions.GetProperty("localVideoAvailable").GetBoolean());
        Assert.False(vOptions.GetProperty("clipsReady").GetBoolean());
        Assert.Contains("ComfyUI", vOptions.GetProperty("clipsNote").GetString());
        Assert.Equal(EpisodeService.ReferenceModelId, vOptions.GetProperty("videoModels")[0].GetProperty("id").GetString());

        var vBody = new { files = new[] { new { name = "tea.json", text = LekhakSamples.Json(false) } }, videoModelId = "local" };
        var vAnswer = await vKit.MakeAsync(vBody, false);
        Assert.Contains("ComfyUI", vAnswer.GetProperty("error").GetString());
        Assert.Empty(vKit.Venice.To("video/queue"));
    }
}
