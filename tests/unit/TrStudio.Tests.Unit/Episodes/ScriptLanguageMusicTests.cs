using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using NSubstitute;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Video;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Video;
using TrStudioUI.Pages.Episodes;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>A Lekhak file with staging and a second language in both forms.</summary>
internal static class StagedSamples
{
    public const string Json = """
        {
          "shapeVersion": 1, "seriesId": 7, "title": "Papa and the Book", "language": "Hindi",
          "characters": [ { "name": "Papa", "look": "a 55-year-old Indian man in a grey kurta" }, { "name": "Avik", "look": "a 10-year-old Indian boy in a blue shirt" } ],
          "parts": [ { "partNumber": 1, "hook": "A quiet evening.", "closingLine": "Good night.", "shots": [
            { "shotNumber": 1, "seen": "Papa reads on the sofa.", "characters": ["Papa"], "spoken": "Aaj kitaab padhenge.", "spokenBy": "Papa", "seconds": 5,
              "place": "the living room at night",
              "staging": "Papa holds one open book in both hands; one tablet, on the sofa.",
              "actions": [ "Papa turns a page", { "who": "Avik", "does": "puts down the tablet", "looksAt": "Papa" } ],
              "words": { "Bhojpuri": "Aaj kitaab padhab." } },
            { "shotNumber": 2, "seen": "Avik listens.", "characters": ["Avik"], "spoken": "Hum bhi padhenge.", "spokenBy": "Avik", "seconds": 5 }
          ] } ]
        }
        """;

    public const string Text = """
        Papa and the Book
        Hindi · U · 1 part planned

        CHARACTERS
        - Papa: a 55-year-old Indian man in a grey kurta

        PART 1 (5 seconds)
        HOOK: A quiet evening.

        SHOT 1 (5 seconds)
        SEEN: Papa reads on the sofa.
        PLACE: the living room at night
        STAGING: Papa holds one open book in both hands; one tablet, on the sofa.
        DOES (Papa): turns a page, looking at Avik
        SPOKEN (Papa): Aaj kitaab padhenge.
        SPOKEN IN BHOJPURI (Papa): Aaj kitaab padhab.

        CLOSING LINE: Good night.
        """;
}

/// <summary>REQ-UI-187: the script file says place, staging and actions; an old file still opens; shots without staging are listed.</summary>
public class ScriptStagingTests
{
    [Fact(DisplayName = "REQ-UI-187 JsonScriptCarriesPlaceStagingAndActions")]
    public void JsonScriptCarriesPlaceStagingAndActions()
    {
        var vResult = EpisodeScriptReader.Read(StagedSamples.Json, "papa.json");

        Assert.True(vResult.Ok, string.Join(" ", vResult.Faults));
        var vShot = vResult.File!.Parts[0].Shots[0];
        Assert.Equal("the living room at night", vShot.Place);
        Assert.Contains("one open book in both hands", vShot.Staging, StringComparison.Ordinal);
        Assert.Equal(new[] { "Papa turns a page", "Avik puts down the tablet, looking at Papa" }, vShot.Actions);
    }

    [Fact(DisplayName = "REQ-UI-187 TextScriptCarriesPlaceStagingAndActions")]
    public void TextScriptCarriesPlaceStagingAndActions()
    {
        var vResult = EpisodeScriptReader.Read(StagedSamples.Text, "papa.txt");

        Assert.True(vResult.Ok, string.Join(" ", vResult.Faults));
        var vShot = vResult.File!.Parts[0].Shots[0];
        Assert.Equal("the living room at night", vShot.Place);
        Assert.StartsWith("Papa holds one open book", vShot.Staging, StringComparison.Ordinal);
        Assert.Equal("Papa turns a page, looking at Avik", Assert.Single(vShot.Actions));
        Assert.Equal("Aaj kitaab padhenge.", vShot.Spoken);
    }

    [Fact(DisplayName = "REQ-UI-187 AFileWithoutStagingStillOpens")]
    public void AFileWithoutStagingStillOpens()
    {
        var vJson = EpisodeScriptReader.Read(LekhakSamples.Json(), "old.json");
        var vText = EpisodeScriptReader.Read(LekhakSamples.PartText, "old.txt");

        Assert.True(vJson.Ok);
        Assert.True(vText.Ok);
        Assert.All(vJson.File!.Parts[0].Shots, aShot => Assert.Equal(string.Empty, aShot.Staging));
        Assert.All(vJson.File.Parts[0].Shots, aShot => Assert.Empty(aShot.Actions));
        Assert.Equal(1, vJson.File.Languages.Count);
    }

    [Fact(DisplayName = "REQ-UI-187 TheRequestCarriesTheStaging")]
    public void TheRequestCarriesTheStaging()
    {
        var vShot = EpisodeScriptReader.Read(StagedSamples.Json, "papa.json").File!.Parts[0].Shots[0];

        var vText = EpisodeLanguages.StagingText(vShot);

        Assert.Contains("Place: the living room at night.", vText, StringComparison.Ordinal);
        Assert.Contains("Where things and hands are: Papa holds one open book in both hands; one tablet, on the sofa.", vText, StringComparison.Ordinal);
        Assert.Contains("Before speaking: Papa turns a page; Avik puts down the tablet, looking at Papa.", vText, StringComparison.Ordinal);
        Assert.Equal(string.Empty, EpisodeLanguages.StagingText(new EpisodeShotInfo { ShotNumber = 9, Seen = "x", Seconds = 4 }));
    }

    [Fact(DisplayName = "REQ-UI-187 ShotsWithoutStagingAreListedBeforeMakeEpisode")]
    public void ShotsWithoutStagingAreListedBeforeMakeEpisode()
    {
        var vFile = EpisodeScriptReader.Read(StagedSamples.Json, "papa.json").File!;

        var vMissing = EpisodeLanguages.ShotsWithoutStaging(vFile);

        Assert.Equal(new[] { "Part 1, shot 2" }, vMissing);
        Assert.Equal("Shot 2 does not say where the things and hands are. Add it to the script, or make the episode as it is.", EpisodeScreenRules.StagingMissing(vMissing));
        Assert.Equal("Shots 4 and 6 do not say where the things and hands are. Add it to the script, or make the episode as it is.", EpisodeScreenRules.StagingMissing(new[] { "Part 1, shot 4", "Part 1, shot 6" }));
        Assert.Equal(string.Empty, EpisodeScreenRules.StagingMissing(Array.Empty<string>()));
    }

    [Fact(DisplayName = "REQ-UI-187 TheReadViewListsTheShotsLackingStaging")]
    public async Task TheReadViewListsTheShotsLackingStaging()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        var vService = vEngine.Host.Services.GetService(typeof(EpisodeService)) as EpisodeService;

        var (_, vView) = vService!.Read(new[] { new EpisodeFileText { Name = "papa.json", Text = StagedSamples.Json } });

        Assert.Equal(new[] { "Part 1, shot 2" }, vView.NoStaging);
        Assert.Equal(new[] { "Hindi", "Bhojpuri" }, vView.Languages);
    }
}

/// <summary>REQ-FN-163 and REQ-UI-189: a second language of the same script, and where each language's voice comes from.</summary>
public class SecondLanguageTests
{
    [Fact(DisplayName = "REQ-FN-163 LinesCarryWordsInSeveralLanguages")]
    public void LinesCarryWordsInSeveralLanguages()
    {
        var vFile = EpisodeScriptReader.Read(StagedSamples.Json, "papa.json").File!;
        var vText = EpisodeScriptReader.Read(StagedSamples.Text, "papa.txt").File!;

        Assert.Equal("Aaj kitaab padhab.", vFile.Parts[0].Shots[0].Translations["bhojpuri"][0].Words);
        Assert.Equal("Papa", vFile.Parts[0].Shots[0].Translations["Bhojpuri"][0].By);
        Assert.Equal("Aaj kitaab padhab.", vText.Parts[0].Shots[0].Translations["Bhojpuri"][0].Words);
        Assert.Equal(new[] { "Hindi", "Bhojpuri" }, vFile.Languages);
    }

    [Fact(DisplayName = "REQ-FN-163 TheSecondLanguageKeepsCharactersAndStaging")]
    public void TheSecondLanguageKeepsCharactersAndStaging()
    {
        var vFile = EpisodeScriptReader.Read(StagedSamples.Text, "papa.txt").File!;

        var vSecond = EpisodeLanguages.Localize(vFile, "Bhojpuri");

        Assert.Empty(vSecond.Missing);
        var vShot = vSecond.File.Parts[0].Shots[0];
        Assert.Equal("Bhojpuri", vSecond.File.Language);
        Assert.Equal("Aaj kitaab padhab.", vShot.Spoken);
        Assert.Equal("Papa", vShot.SpokenBy);
        Assert.Equal(vFile.Parts[0].Shots[0].Staging, vShot.Staging);
        Assert.Equal(vFile.Parts[0].Shots[0].Characters, vShot.Characters);
        Assert.Equal(vFile.SeriesKey, vSecond.File.SeriesKey);
        Assert.Same(vFile, EpisodeLanguages.Localize(vFile, "hindi").File);
        Assert.Same(vFile, EpisodeLanguages.Localize(vFile, null).File);
    }

    [Fact(DisplayName = "REQ-FN-163 MissingLinesAreRefusedWithTheShotsNamed")]
    public async Task MissingLinesAreRefusedWithTheShotsNamed()
    {
        var vFile = EpisodeScriptReader.Read(StagedSamples.Json, "papa.json").File!;

        var vSecond = EpisodeLanguages.Localize(vFile, "Bhojpuri");

        Assert.Equal(new[] { "Part 1, shot 2" }, vSecond.Missing);
        await using var vEngine = await DesktopEngine.StartAsync();
        var vService = (EpisodeService)vEngine.Host.Services.GetService(typeof(EpisodeService))!;
        var vError = await Assert.ThrowsAsync<ArgumentException>(() => vService.StartAsync(
            new EpisodeRequest { Files = { new EpisodeFileText { Name = "papa.json", Text = StagedSamples.Json } }, VideoModelId = "local", Language = "Bhojpuri" }, "user-lang"));
        Assert.Contains("no Bhojpuri lines", vError.Message, StringComparison.Ordinal);
        Assert.Contains("Part 1, shot 2", vError.Message, StringComparison.Ordinal);
        var vNone = EpisodeLanguages.Localize(vFile, "Marathi");
        Assert.Equal(2, vNone.Missing.Count);
    }

    [Fact(DisplayName = "REQ-FN-163 TheLanguageIsInTheFileNames")]
    public void TheLanguageIsInTheFileNames()
    {
        Assert.Equal("Papa and the Book - Part 1 - 480x864", EpisodeOutput.FileName("Papa and the Book", 1, "480x864"));
        Assert.Equal("Papa and the Book - Part 1 - Bhojpuri - 480x864", EpisodeOutput.FileName("Papa and the Book", 1, "480x864", "Bhojpuri"));
        var vFile = EpisodeScriptReader.Read(StagedSamples.Json, "papa.json").File!;
        Assert.StartsWith("Papa and the Book — Part 1 (Bhojpuri)", EpisodeDescription.For(vFile, vFile.Parts[0], "Bhojpuri"), StringComparison.Ordinal);
        Assert.StartsWith("Papa and the Book — Part 1\n", EpisodeDescription.For(vFile, vFile.Parts[0]), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-189 BhojpuriIsHeardAsHindi")]
    public void BhojpuriIsHeardAsHindi()
    {
        Assert.Equal("hi", LocalEpisodePlan.LanguageCode("Bhojpuri"));
        Assert.Equal("Hindi", EpisodeLanguages.NearestChecked("Bhojpuri"));
        Assert.Null(EpisodeLanguages.NearestChecked("Hindi"));
        Assert.Equal("Bhojpuri lines are checked as Hindi, the nearest language the speech check knows.", EpisodeLanguages.CheckedAsNote("Bhojpuri"));
        Assert.Null(EpisodeLanguages.CheckedAsNote(null));
    }

    private sealed class MemorySettings : IAppSettingStore
    {
        public Dictionary<string, string> Values { get; } = new();

        public Task<string?> GetAsync(string aKey, CancellationToken aCancellationToken = default)
            => Task.FromResult(Values.TryGetValue(aKey, out var vValue) ? vValue : null);

        public Task SetAsync(string aKey, string aValue, CancellationToken aCancellationToken = default)
        {
            Values[aKey] = aValue;
            return Task.CompletedTask;
        }
    }

    [Fact(DisplayName = "REQ-UI-189 EachLanguageNamesWhereItsVoiceComesFrom")]
    public async Task EachLanguageNamesWhereItsVoiceComesFrom()
    {
        var vStore = new MemorySettings();
        var vDefault = new LocalVoiceClient(Substitute.For<IHttpClientFactory>(), new LocalVoiceOptions { BaseUrl = "http://voice.example:1" });
        var vSettings = new LanguageVoiceSettings(vStore, Substitute.For<IHttpClientFactory>(), vDefault);

        Assert.Same(vDefault, await vSettings.ClientForAsync("Bhojpuri"));
        await vSettings.SaveAsync("Bhojpuri", "http://bhojpuri.example:2/");
        var vOwn = await vSettings.ClientForAsync("Bhojpuri");
        Assert.NotSame(vDefault, vOwn);
        Assert.Equal("http://bhojpuri.example:2", vOwn.BaseUrl);
        Assert.Same(vDefault, await vSettings.ClientForAsync("Hindi"));

        var vRows = await vSettings.ListAsync();
        Assert.Equal(new[] { "Hindi", "Bhojpuri" }, vRows.Select(aRow => aRow.Language));
        Assert.Equal("Hindi", vRows[1].CheckedAs);
        Assert.True(vRows[1].NearestUsed);
        Assert.Equal("http://bhojpuri.example:2", vRows[1].Address);
        Assert.False(vRows[0].NearestUsed);

        await vSettings.SaveAsync("Bhojpuri", string.Empty);
        Assert.Same(vDefault, await vSettings.ClientForAsync("Bhojpuri"));
        await Assert.ThrowsAsync<LocalVoiceException>(() => vSettings.SaveAsync("Bhojpuri", "not an address"));
    }
}

/// <summary>REQ-UI-188: the tune under the whole episode.</summary>
public class MusicTests
{
    [Fact(DisplayName = "REQ-UI-188 TheTuneIsLowAndLowerWhileSomeoneSpeaks")]
    public void TheTuneIsLowAndLowerWhileSomeoneSpeaks()
    {
        var vMusic = new EpisodeMusic("tune.mp3", new[] { (4.0, 8.0), (12.0, 15.0) });

        Assert.Equal(EpisodeMusic.Level, vMusic.LevelAt(2));
        Assert.Equal(EpisodeMusic.Ducked, vMusic.LevelAt(5));
        Assert.Equal(EpisodeMusic.Level, vMusic.LevelAt(9));
        Assert.True(EpisodeMusic.Ducked < EpisodeMusic.Level);
        Assert.True(EpisodeMusic.Level < 0.3);
    }

    [Fact(DisplayName = "REQ-UI-188 TheTuneFadesInAndOutAndDucksUnderSpeech")]
    public void TheTuneFadesInAndOutAndDucksUnderSpeech()
    {
        var vMusic = new EpisodeMusic("tune.mp3", new[] { (6.0, 10.0) });

        var vRamps = vMusic.Ramps(20);

        Assert.Equal(0, vRamps[0].Start);
        Assert.Equal(0, vRamps[0].From);
        Assert.Equal(EpisodeMusic.Level, vRamps[0].To);
        Assert.Equal(20, vRamps[^1].End, 6);
        Assert.Equal(0, vRamps[^1].To);
        Assert.Contains(vRamps, aRamp => aRamp.To == EpisodeMusic.Ducked);
        Assert.Contains(vRamps, aRamp => aRamp.Start >= 6 && aRamp.End <= 10 && aRamp.From == EpisodeMusic.Ducked && aRamp.To == EpisodeMusic.Ducked);
        for (var vIndex = 1; vIndex < vRamps.Count; vIndex++)
        {
            Assert.Equal(vRamps[vIndex - 1].End, vRamps[vIndex].Start, 6);
            Assert.Equal(vRamps[vIndex - 1].To, vRamps[vIndex].From, 6);
        }
    }

    [Fact(DisplayName = "REQ-UI-188 SpeechWindowsAreTheShotsWithLines")]
    public void SpeechWindowsAreTheShotsWithLines()
    {
        var vFile = EpisodeScriptReader.Read(StagedSamples.Json, "papa.json").File!;
        var vPart = new EpisodePartInfo
        {
            PartNumber = 1,
            Shots = new[]
            {
                new EpisodeShotInfo { ShotNumber = 1, Seen = "a", Seconds = 4 },
                vFile.Parts[0].Shots[0],
                new EpisodeShotInfo { ShotNumber = 3, Seen = "c", Seconds = 4 },
                vFile.Parts[0].Shots[1]
            }.Select((aShot, aIndex) => new EpisodeShotInfo { ShotNumber = aIndex + 1, Seen = aShot.Seen, Spoken = aShot.Spoken, SpokenBy = aShot.SpokenBy, Seconds = aShot.Seconds }).ToList()
        };
        var vRun = new EpisodeRun();
        for (var vIndex = 1; vIndex <= 4; vIndex++)
        {
            vRun.Takes.Add(new EpisodeTake { TakeIndex = vIndex, ShotsJson = $"[{vIndex}]", Seconds = 4 });
        }

        var vWindows = EpisodeRunner.SpeechWindows(vRun, vPart, new HashSet<int> { 1, 2, 4 }, new Dictionary<int, double> { [1] = 4, [2] = 6, [4] = 5 });

        Assert.Equal(new[] { (4.0, 10.0), (10.0, 15.0) }, vWindows);
    }

    private static string ObjectInfo(bool aNodes, string[] aCheckpoints) => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["CheckpointLoaderSimple"] = new { input = new { required = new { ckpt_name = new object[] { aCheckpoints } } } },
        ["KSampler"] = new { }
    }.Concat(aNodes ? new Dictionary<string, object> { ["TextEncodeAceStepAudio1.5"] = new { }, ["EmptyAceStep1.5LatentAudio"] = new { } } : new()).ToDictionary(aPair => aPair.Key, aPair => aPair.Value));

    [Fact(DisplayName = "REQ-UI-188 TheComfyCardSaysWhetherAceStepIsThere")]
    public void TheComfyCardSaysWhetherAceStepIsThere()
    {
        var vThere = EpisodeMusicMaker.ReadState(ObjectInfo(true, new[] { "RealVisXL_V5.0_fp16.safetensors", "ace_step_1.5_turbo_aio.safetensors" }));
        var vNoFile = EpisodeMusicMaker.ReadState(ObjectInfo(true, new[] { "RealVisXL_V5.0_fp16.safetensors" }));
        var vNoNodes = EpisodeMusicMaker.ReadState(ObjectInfo(false, new[] { "ace_step_1.5_turbo_aio.safetensors" }));
        var vBad = EpisodeMusicMaker.ReadState("not json");

        Assert.True(vThere.Present);
        Assert.Equal("ace_step_1.5_turbo_aio.safetensors", vThere.Checkpoint);
        Assert.Contains("ACE-Step is in ComfyUI", vThere.Note, StringComparison.Ordinal);
        Assert.False(vNoFile.Present);
        Assert.Contains("model file is not in", vNoFile.Note, StringComparison.Ordinal);
        Assert.False(vNoNodes.Present);
        Assert.Contains("does not have the ACE-Step 1.5 nodes", vNoNodes.Note, StringComparison.Ordinal);
        Assert.False(vBad.Present);
    }

    [Fact(DisplayName = "REQ-UI-188 TheGraphMakesOneInstrumentalTuneOfTheEpisodesLength")]
    public void TheGraphMakesOneInstrumentalTuneOfTheEpisodesLength()
    {
        var vGraph = JsonDocument.Parse(EpisodeMusicMaker.Graph("ace_step_1.5_turbo_aio.safetensors", 62.4, 99)).RootElement;

        Assert.Equal("ace_step_1.5_turbo_aio.safetensors", vGraph.GetProperty("1").GetProperty("inputs").GetProperty("ckpt_name").GetString());
        var vEncode = vGraph.GetProperty("3").GetProperty("inputs");
        Assert.Equal("[Instrumental]", vEncode.GetProperty("lyrics").GetString());
        Assert.Equal(62.4, vEncode.GetProperty("duration").GetDouble(), 3);
        Assert.Equal(62.4, vGraph.GetProperty("5").GetProperty("inputs").GetProperty("seconds").GetDouble(), 3);
        Assert.Contains("no vocals", vEncode.GetProperty("tags").GetString(), StringComparison.Ordinal);
        Assert.Equal("SaveAudioMP3", vGraph.GetProperty("8").GetProperty("class_type").GetString());
        Assert.Equal(600, JsonDocument.Parse(EpisodeMusicMaker.Graph("x", 5000, 1)).RootElement.GetProperty("5").GetProperty("inputs").GetProperty("seconds").GetDouble());
    }

    private static double LoudestDb(string aPath, double aStart, double aSeconds)
    {
        var vArgs = string.Create(CultureInfo.InvariantCulture, $"-hide_banner -ss {aStart} -t {aSeconds} -i \"{aPath}\" -vn -af volumedetect -f null -");
        using var vProcess = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ffmpeg", vArgs) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false })!;
        var vText = vProcess.StandardError.ReadToEnd();
        vProcess.WaitForExit();
        var vMatch = System.Text.RegularExpressions.Regex.Match(vText, @"max_volume: (-?[0-9.]+|-inf) dB");
        return vMatch.Success && double.TryParse(vMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var vDb) ? vDb : -999;
    }

    /// <summary>REQ-UI-188: with the real ffmpeg, a tune plays under the whole file, is quieter while someone speaks, and fades out at the end.</summary>
    [FfmpegFact(DisplayName = "REQ-UI-188 TheTunePlaysUnderTheWholeFileAndDucksUnderSpeech")]
    public async Task TheTunePlaysUnderTheWholeFileAndDucksUnderSpeech()
    {
        var vFolder = Path.Combine(TestTemp.Root, "trstudio-music-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(vFolder);
        var vClip = FfmpegCli.MakeClip(vFolder, "a", 16.0);
        var vTune = Path.Combine(vFolder, "tune.wav");
        using (var vMake = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ffmpeg", $"-y -f lavfi -i sine=frequency=330:duration=20 \"{vTune}\"") { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false })!)
        {
            vMake.StandardError.ReadToEnd();
            vMake.WaitForExit();
        }

        var vComposer = new FfmpegEpisodeComposer(new FfmpegRunner(Microsoft.Extensions.Logging.Abstractions.NullLogger<FfmpegRunner>.Instance), Microsoft.Extensions.Logging.Abstractions.NullLogger<FfmpegEpisodeComposer>.Instance);
        var vOutput = Path.Combine(vFolder, "out.mp4");
        var vResult = await vComposer.ComposeAsync(new EpisodeComposition(
            new[] { EpisodeSegment.Clip(vClip, 16) }, Array.Empty<EpisodeOverlay>(), 320, 180, vOutput, null,
            new EpisodeMusic(vTune, new[] { (5.0, 8.0) })));

        Assert.True(vResult.Ok, vResult.Problem);
        var vOpening = LoudestDb(vOutput, 0.0, 0.3);
        var vPlain = LoudestDb(vOutput, 2.5, 1.5);
        var vSpeech = LoudestDb(vOutput, 5.6, 1.5);
        var vLater = LoudestDb(vOutput, 9.0, 1.5);
        var vEnd = LoudestDb(vOutput, 15.8, 0.2);
        Assert.True(vPlain > -50, $"the tune should be heard under the file ({vPlain} dB)");
        Assert.True(vSpeech < vPlain - 6, $"the tune should be quieter while someone speaks ({vSpeech} dB against {vPlain} dB)");
        Assert.True(vLater > vSpeech + 6, $"the tune should come back after the line ({vLater} dB)");
        Assert.True(vOpening < vPlain - 6, $"the tune should fade in ({vOpening} dB)");
        Assert.True(vEnd < vPlain - 6, $"the tune should fade out ({vEnd} dB)");
        Directory.Delete(vFolder, true);
    }
}
