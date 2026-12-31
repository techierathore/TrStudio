using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Video;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Video;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>Make this shot again (BRD-298), Draft then final (BRD-299) and the hook and closing words drawn as pictures (BRD-291).</summary>
public sealed class RemakeFinalTests
{
    private const string UserId = "user-remake";

    private sealed class Kit : IAsyncDisposable
    {
        private Kit(DesktopEngine aEngine)
        {
            Engine = aEngine;
            Client = aEngine.Client(aEngine.SignIn(UserRole.Creator, UserId));
        }

        public DesktopEngine Engine { get; }

        public HttpClient Client { get; }

        public IServiceProvider Services => Engine.Host.Services;

        public static async Task<Kit> StartAsync()
            => new(await DesktopEngine.StartAsync(aConfigure: aServices =>
            {
                aServices.AddSingleton<IEpisodeComposer>(new FakeEpisodeComposer());
                // The run stops before any shot is made, so what was set aside can be read.
                FakeFilmClips.Add(aServices, new(), () => "Film shots are not set up.");
            }));

        /// <summary>A finished draft with talking film shots of four shots at 480 x 864: every shot made, each with a voice line and a clip call.</summary>
        public async Task<Guid> SeedDraftAsync()
        {
            var vService = Services.GetRequiredService<EpisodeService>();
            var (vFile, _) = vService.Read(new[] { new EpisodeFileText { Name = "tea.json", Text = LekhakSamples.Json(false) } });
            var vSingle = new EpisodeScriptFile { Title = vFile!.Title, SeriesId = vFile.SeriesId, Language = vFile.Language, Premise = vFile.Premise, Characters = vFile.Characters, Parts = new[] { vFile.Parts[0] } };
            var vRun = new EpisodeRun
            {
                EpisodeRunId = Guid.NewGuid(), UserId = UserId, RunKey = "draft-key", SeriesKey = vFile.SeriesKey, Title = vFile.Title, PartNumber = 1,
                ScriptJson = JsonSerializer.Serialize(vSingle, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                Orientation = "vertical", VideoModelId = "local", Resolution = "480x864", Voice = "local", Talking = ClipPlan.TalkingChoice, TalkingSize = "480x864",
                State = EpisodeStates.Succeeded, CreatedUtc = DateTime.UtcNow, FinishedUtc = DateTime.UtcNow, ResultAssetId = Guid.NewGuid(), OutputPath = "/tmp/x.mp4", Width = 1080, Height = 1920
            };
            foreach (var vShot in vSingle.Parts[0].Shots)
            {
                vRun.Takes.Add(new EpisodeTake
                {
                    EpisodeRunId = vRun.EpisodeRunId, TakeIndex = vShot.ShotNumber, UserId = UserId, ShotsJson = $"[{vShot.ShotNumber}]", Prompt = vShot.Seen,
                    Seconds = 4, ModelSeconds = 4, State = EpisodeStates.Succeeded, AssetId = Guid.NewGuid()
                });
            }

            var vRepository = Services.GetRequiredService<IEpisodeRepository>();
            await vRepository.InsertAsync(vRun);
            foreach (var vShot in vSingle.Parts[0].Shots)
            {
                foreach (var (vKey, vLabel) in new[] { ($"voice:{vShot.ShotNumber}", $"Shot {vShot.ShotNumber} voice"), ($"clip:{vShot.ShotNumber}:1", $"Shot {vShot.ShotNumber} clip (ComfyUI, 480 × 864)") })
                {
                    await vRepository.AddCallAsync(new EpisodeCall
                    {
                        EpisodeRunId = vRun.EpisodeRunId, UserId = UserId, JobId = Guid.Empty, Kind = vKey.StartsWith("voice", StringComparison.Ordinal) ? "voice" : "video",
                        TakeIndex = vShot.ShotNumber, StepKey = vKey, Label = vLabel, AssetId = Guid.NewGuid(), Outcome = "succeeded", CreatedUtc = DateTime.UtcNow
                    });
                }
            }

            return vRun.EpisodeRunId;
        }

        public async Task<JsonElement> RunAsync(Guid aRunId)
        {
            await Services.GetRequiredService<EpisodeRunner>().IdleAsync();
            var vList = JsonDocument.Parse(await Client.GetStringAsync("/api/v1/episodes")).RootElement.Clone();
            return vList.GetProperty("runs").EnumerateArray().First(aRun => aRun.GetProperty("runId").GetGuid() == aRunId);
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await Engine.DisposeAsync();
        }
    }

    /// <summary>REQ-UI-181: the note goes into shot 2's description only, only shot 2's clip is set aside and its take made again; the other shots' clips, voices and takes are kept.</summary>
    [Fact(DisplayName = "REQ-UI-181 OnlyThePickedShotIsSetAsideToBeMadeAgain")]
    public async Task OnlyThePickedShotIsSetAsideToBeMadeAgain()
    {
        await using var vKit = await Kit.StartAsync();
        var vRunId = await vKit.SeedDraftAsync();

        var vResponse = await vKit.Client.PostAsJsonAsync($"/api/v1/episodes/{vRunId}/remake", new { shot = 2, note = "The kettle is empty; show the milk boiling." });
        Assert.True(vResponse.IsSuccessStatusCode, await vResponse.Content.ReadAsStringAsync());
        await vKit.RunAsync(vRunId);

        var vRepository = vKit.Services.GetRequiredService<IEpisodeRepository>();
        var vRun = (await vRepository.GetAsync(vRunId, UserId))!;
        var vScript = JsonSerializer.Deserialize<EpisodeScriptFile>(vRun.ScriptJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Contains("Correction to make: The kettle is empty; show the milk boiling.", vScript.Parts[0].Shots.Single(aShot => aShot.ShotNumber == 2).Seen);
        Assert.All(vScript.Parts[0].Shots.Where(aShot => aShot.ShotNumber != 2), aShot => Assert.DoesNotContain("Correction", aShot.Seen));
        var vCalls = await vRepository.ListCallsAsync(vRunId, UserId);
        Assert.Equal("old|clip:2:1", vCalls.Single(aCall => aCall.Label.StartsWith("Shot 2 clip", StringComparison.Ordinal)).StepKey);
        Assert.Contains("(replaced)", vCalls.Single(aCall => aCall.StepKey == "old|clip:2:1").Label);
        Assert.Equal(new[] { "clip:1:1", "clip:3:1", "clip:4:1" }, vCalls.Where(aCall => aCall.StepKey!.StartsWith("clip:", StringComparison.Ordinal)).Select(aCall => aCall.StepKey));
        Assert.Equal(4, vCalls.Count(aCall => aCall.StepKey!.StartsWith("voice:", StringComparison.Ordinal) && aCall.AssetId is not null));
        Assert.Equal(EpisodeStates.Pending, vRun.Takes.Single(aTake => aTake.TakeIndex == 2).State);
        Assert.All(vRun.Takes.Where(aTake => aTake.TakeIndex != 2), aTake => Assert.Equal(EpisodeStates.Succeeded, aTake.State));
        Assert.Equal("480x864", vRun.TalkingSize);
    }

    /// <summary>REQ-UI-181: a second note on the same shot replaces the first; an empty note and a shot not in the episode are refused in plain words.</summary>
    [Fact(DisplayName = "REQ-UI-181 NoteReplacesTheEarlierOneAndEmptyNoteIsRefused")]
    public async Task NoteReplacesTheEarlierOneAndEmptyNoteIsRefused()
    {
        await using var vKit = await Kit.StartAsync();
        var vRunId = await vKit.SeedDraftAsync();

        var vEmpty = await vKit.Client.PostAsJsonAsync($"/api/v1/episodes/{vRunId}/remake", new { shot = 1, note = "  " });
        Assert.Equal(HttpStatusCode.BadRequest, vEmpty.StatusCode);
        Assert.Contains("Write what was wrong in shot 1", await vEmpty.Content.ReadAsStringAsync());
        var vMissing = await vKit.Client.PostAsJsonAsync($"/api/v1/episodes/{vRunId}/remake", new { shot = 9, note = "x" });
        Assert.Equal(HttpStatusCode.BadRequest, vMissing.StatusCode);

        await vKit.Client.PostAsJsonAsync($"/api/v1/episodes/{vRunId}/remake", new { shot = 1, note = "First note" });
        await vKit.RunAsync(vRunId);
        await vKit.Client.PostAsJsonAsync($"/api/v1/episodes/{vRunId}/remake", new { shot = 1, note = "Second note" });
        await vKit.RunAsync(vRunId);

        var vRun = (await vKit.Services.GetRequiredService<IEpisodeRepository>().GetAsync(vRunId, UserId))!;
        var vSeen = JsonSerializer.Deserialize<EpisodeScriptFile>(vRun.ScriptJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Parts[0].Shots[0].Seen;
        Assert.Contains("Correction to make: Second note.", vSeen);
        Assert.DoesNotContain("First note", vSeen);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(vSeen, "Correction to make"));
    }

    /// <summary>REQ-UI-182: the run card shows the estimate before Make final starts, from the measured rate at 768 x 1344.</summary>
    [Fact(DisplayName = "REQ-UI-182 FinalEstimateComesFromTheMeasuredRate")]
    public async Task FinalEstimateComesFromTheMeasuredRate()
    {
        await using var vKit = await Kit.StartAsync();
        var vRunId = await vKit.SeedDraftAsync();
        await vKit.Services.GetRequiredService<IAppSettingStore>().SetAsync(ClipPlan.RateKey("768x1344"), "13.2");

        var vRun = await vKit.RunAsync(vRunId);

        var vEstimate = vRun.GetProperty("finalEstimate").GetString()!;
        Assert.Contains("768 × 1344", vEstimate);
        Assert.Contains("13.2 min a second (measured)", vEstimate);
        Assert.StartsWith("About ", vEstimate);
        Assert.True(vRun.GetProperty("isLocal").GetBoolean());
        Assert.Equal(4, vRun.GetProperty("shots").GetArrayLength());
    }

    /// <summary>REQ-UI-182: Make final sets every clip aside and every take back, at 768 x 1344, with a key of its own; the voices stay; and it refuses a final already made.</summary>
    [Fact(DisplayName = "REQ-UI-182 MakeFinalRemakesEveryShotAt768By1344")]
    public async Task MakeFinalRemakesEveryShotAt768By1344()
    {
        await using var vKit = await Kit.StartAsync();
        var vRunId = await vKit.SeedDraftAsync();

        var vResponse = await vKit.Client.PostAsync($"/api/v1/episodes/{vRunId}/final", null);
        Assert.True(vResponse.IsSuccessStatusCode, await vResponse.Content.ReadAsStringAsync());
        await vKit.RunAsync(vRunId);

        var vRepository = vKit.Services.GetRequiredService<IEpisodeRepository>();
        var vRun = (await vRepository.GetAsync(vRunId, UserId))!;
        Assert.Equal("768x1344", vRun.TalkingSize);
        Assert.Equal("768x1344", vRun.Resolution);
        Assert.Equal("vertical", vRun.Orientation);
        Assert.NotEqual("draft-key", vRun.RunKey);
        Assert.Equal((1080, 1920), EpisodeOrientation.Size(vRun.Orientation));
        Assert.All(vRun.Takes, aTake => Assert.Equal(EpisodeStates.Pending, aTake.State));
        var vCalls = await vRepository.ListCallsAsync(vRunId, UserId);
        Assert.Equal(4, vCalls.Count(aCall => aCall.StepKey!.StartsWith("old|clip:", StringComparison.Ordinal)));
        Assert.DoesNotContain(vCalls, aCall => aCall.StepKey!.StartsWith("clip:", StringComparison.Ordinal));
        Assert.Equal(4, vCalls.Count(aCall => aCall.StepKey!.StartsWith("voice:", StringComparison.Ordinal) && aCall.AssetId is not null));
        Assert.Equal("The Tea Stall - Part 1 - 768x1344", EpisodeOutput.FileName(vRun.Title, vRun.PartNumber, vRun.Resolution));

        // A final that was made is not made again; a draft without film shots cannot be made final.
        vRun.State = EpisodeStates.Succeeded;
        await vRepository.UpdateRunAsync(vRun);
        var vAgain = await vKit.Client.PostAsync($"/api/v1/episodes/{vRunId}/final", null);
        Assert.Equal(HttpStatusCode.BadRequest, vAgain.StatusCode);
        Assert.Contains("already final", await vAgain.Content.ReadAsStringAsync());
    }

    /// <summary>REQ-UI-178: the hook is drawn into a transparent picture the size of the frame, in a font with Devanagari: the corners stay clear and the middle holds the words.</summary>
    [Fact(DisplayName = "REQ-UI-178 HookWordsAreDrawnIntoATransparentPicture")]
    public async Task HookWordsAreDrawnIntoATransparentPicture()
    {
        if (!EpisodeTextPicture.IsAvailable)
        {
            return;
        }

        var vPath = Path.Combine(TestTemp.Root, "trstudio-words-tests", Guid.NewGuid().ToString("N"), "hook.png");
        Assert.True(await EpisodeTextPicture.WriteAsync(vPath, "बाबा, मैं वापस आ गई हूँ।", 1080, 1920, EpisodePlanner.TitleKind));

        using var vImage = await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(vPath);
        Assert.Equal((1080, 1920), (vImage.Width, vImage.Height));
        Assert.Equal(0, vImage[2, 2].A);
        Assert.Equal(0, vImage[1077, 1917].A);
        var vOpaque = 0;
        var vWhite = 0;
        for (var vY = 860; vY < 1060; vY++)
        {
            for (var vX = 0; vX < 1080; vX += 2)
            {
                var vPixel = vImage[vX, vY];
                vOpaque += vPixel.A > 0 ? 1 : 0;
                vWhite += vPixel is { R: > 230, G: > 230, B: > 230, A: > 200 } ? 1 : 0;
            }
        }

        Assert.True(vOpaque > 2000, "the words and their box should fill the middle of the frame");
        Assert.True(vWhite > 150, "the letters should be drawn in white");
        Directory.Delete(Path.GetDirectoryName(vPath)!, true);
    }

    /// <summary>REQ-UI-178: with the real ffmpeg, the words of the hook are on the first frame and gone after their seconds, whether ffmpeg has its text filter or not.</summary>
    [FfmpegFact(DisplayName = "REQ-UI-178 HookWordsShowOverTheFirstShotThenGo")]
    public async Task HookWordsShowOverTheFirstShotThenGo()
    {
        var vFolder = Path.Combine(TestTemp.Root, "trstudio-words-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(vFolder);
        var vClip = FfmpegCli.MakeClip(vFolder, "a", 3.0);
        var vComposer = new FfmpegEpisodeComposer(new FfmpegRunner(Microsoft.Extensions.Logging.Abstractions.NullLogger<FfmpegRunner>.Instance), Microsoft.Extensions.Logging.Abstractions.NullLogger<FfmpegEpisodeComposer>.Instance);
        var vPlain = Path.Combine(vFolder, "plain.mp4");
        var vWords = Path.Combine(vFolder, "words.mp4");
        var vSegments = new[] { EpisodeSegment.Clip(vClip, 3) };
        Assert.True((await vComposer.ComposeAsync(new EpisodeComposition(vSegments, Array.Empty<EpisodeOverlay>(), 360, 640, vPlain))).Ok);
        var vResult = await vComposer.ComposeAsync(new EpisodeComposition(vSegments, new[] { new EpisodeOverlay(0, 1.5, "She left ten years ago.", EpisodePlanner.TitleKind) }, 360, 640, vWords));

        Assert.True(vResult.Ok, vResult.Problem);
        Assert.False(Directory.Exists(Path.Combine(vFolder, "words.words")), "the word pictures are removed after the join");
        Assert.True(await Difference(vFolder, vPlain, vWords, 0.3) > 3.0, "the first frame should carry the hook's words");
        Assert.True(await Difference(vFolder, vPlain, vWords, 2.5) < 1.5, "the words should be gone after their seconds");
        Directory.Delete(vFolder, true);
    }

    /// <summary>The mean difference per colour value between the same moment of two files.</summary>
    private static async Task<double> Difference(string aFolder, string aFirst, string aSecond, double aAt)
    {
        var vA = Frame(aFolder, aFirst, aAt, "a");
        var vB = Frame(aFolder, aSecond, aAt, "b");
        using var vImageA = await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(vA);
        using var vImageB = await SixLabors.ImageSharp.Image.LoadAsync<Rgba32>(vB);
        double vTotal = 0;
        for (var vY = 0; vY < vImageA.Height; vY++)
        {
            for (var vX = 0; vX < vImageA.Width; vX++)
            {
                var vPixelA = vImageA[vX, vY];
                var vPixelB = vImageB[vX, vY];
                vTotal += Math.Abs(vPixelA.R - vPixelB.R) + Math.Abs(vPixelA.G - vPixelB.G) + Math.Abs(vPixelA.B - vPixelB.B);
            }
        }

        return vTotal / (vImageA.Width * vImageA.Height * 3d);
    }

    private static string Frame(string aFolder, string aPath, double aAt, string aTag)
    {
        var vOut = Path.Combine(aFolder, $"frame-{aTag}-{aAt.ToString("0.0", CultureInfo.InvariantCulture)}.png");
        var vArgs = string.Create(CultureInfo.InvariantCulture, $"-y -hide_banner -ss {aAt} -i \"{aPath}\" -frames:v 1 \"{vOut}\"");
        using var vProcess = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ffmpeg", vArgs) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false })!;
        vProcess.StandardOutput.ReadToEnd();
        vProcess.StandardError.ReadToEnd();
        vProcess.WaitForExit();
        return vOut;
    }
}
