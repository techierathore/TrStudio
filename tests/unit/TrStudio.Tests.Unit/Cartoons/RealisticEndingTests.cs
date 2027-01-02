using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using SixLabors.ImageSharp.PixelFormats;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Film.Local;
using TrStudio.Engine.Domain.Video;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using Picture = SixLabors.ImageSharp.Image;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>A film with realistic people ends on its last scene: no yellow picture, no seconds for it, and the page promises what comes out (film of 1 Jan 2027, point 6). Cartoons end as before.</summary>
public sealed partial class RealisticEndingTests
{
    private const string cUser = CartoonKit.UserId;

    /// <summary>One talking and one silent shot by an invented adult; the tags stand for a closing line.</summary>
    private const string cStory = """
        Title: The Last Tram
        Language: English
        Characters:
        Mira: a woman of 34 with a short black bob, a grey wool coat and a red scarf

        Scene 1
        People: Mira
        Place: An empty tram stop at night, one yellow lamp.
        Action: Mira looks along the empty rails.
        Mira: "The last tram left a minute ago."

        Scene 2
        People: Mira
        Place: The same tram stop.
        Action: Mira sits down on the bench.
        Seconds: 6
        """;

    private const string cClosing = "Tomorrow she walks.";

    private static readonly StudioModelVersion cMusic = LocalFakes.Version("test-music", "Test Music", StudioModelKind.Music,
        new StudioModelTask { Task = GenerationTaskType.TextToMusic, TakesPrompt = true, TakesSeed = true, Settings = [LocalFakes.Number("Seconds", 1, 120)] });

    [Theory(DisplayName = "REQ-FN-181 a realistic film is its scenes and nothing more, a cartoon keeps its closing picture, and the page promises the seconds that come out")]
    [InlineData(false, 2)]
    [InlineData(true, 3)]
    public async Task TheEndBelongsToTheLook(bool aCartoon, int aParts)
    {
        await using var vKit = await StartAsync(new FakeLocalGenerationHolder());
        var vAsk = new FilmMakeRequest { Text = cStory, Cartoon = aCartoon, MadeOn = FilmMadeOn.Local };
        if (aCartoon)
        {
            await vKit.AddAsync("Mira", "a woman of 34 with a short black bob", aVoice: false);
        }

        var vPlan = await vKit.Maker.PlanAsync(vAsk, cUser);
        Assert.Empty(vPlan.Missing);
        Assert.Empty((await vKit.Maker.MakeAsync(vAsk, cUser)).Problem);
        await vKit.Maker.IdleAsync();

        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        var vFilm = Assert.Single(vKit.Composer.Calls);
        Assert.Equal(aParts, vFilm.Segments.Count);
        Assert.Equal(aCartoon, vFilm.Segments[^1].PicturePath is not null);
        var vScenes = vFilm.Segments.Where(aSegment => aSegment.ClipPath is not null).Sum(aSegment => aSegment.Seconds);
        Assert.Equal(vScenes + (aCartoon ? CartoonClosingPicture.Seconds : 0), vReel.DurationSeconds!.Value, 3);
        // The sound is as long as the picture, and the tune is asked for that length and no longer.
        Assert.Equal(vReel.DurationSeconds.Value, (Assert.Single(vKit.Composer.Sounds).Length - 44) / 4.0 / CartoonTrack.Rate, 2);
        Assert.Equal(vReel.DurationSeconds.Value, Assert.Single(vKit.Generation.Of(GenerationTaskType.TextToMusic)).Settings.Seconds!.Value, 2);
        // What was promised before, and what the finished film says of itself.
        Assert.InRange(Seconds(vPlan), vReel.DurationSeconds.Value - 1, vReel.DurationSeconds.Value + 1);
        Assert.Equal(Math.Round(vReel.DurationSeconds.Value), Seconds((await vKit.Maker.StepsAsync(vReel.Id, cUser))!));
    }

    [Theory(DisplayName = "REQ-FN-181 a closing line the writer wrote is not lost: a realistic film shows it low over the end of its last scene, a cartoon on its closing picture")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWrittenClosingLineIsKept(bool aCartoon)
    {
        await using var vKit = await StartAsync(new FakeLocalGenerationHolder());
        if (aCartoon)
        {
            await vKit.AddAsync("Mira", "a woman of 34 with a short black bob", aVoice: false);
        }

        await vKit.Maker.MakeAsync(new FilmMakeRequest { Text = cStory + "\nOn screen: 23:40\nEnd: " + cClosing, Cartoon = aCartoon, MadeOn = FilmMadeOn.Local }, cUser);
        await vKit.Maker.IdleAsync();

        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        var vFilm = Assert.Single(vKit.Composer.Calls);
        var vShown = vFilm.Overlays.Where(aOverlay => aOverlay.Text == cClosing).ToList();
        Assert.Contains(vFilm.Overlays, aOverlay => aOverlay is { Text: "23:40", Kind: "onscreen" });
        if (aCartoon)
        {
            Assert.Empty(vShown);
            return;
        }

        // Not in the middle, where a face is, and not at the top, where the scene's own words stand; never before the last scene.
        var vLine = Assert.Single(vShown);
        Assert.Equal("caption", vLine.Kind);
        Assert.Equal(vReel.DurationSeconds!.Value, vLine.EndSeconds, 3);
        Assert.Equal(Math.Max(vFilm.Segments[0].Seconds, vLine.EndSeconds - EpisodePlanner.ClosingSeconds), vLine.StartSeconds, 3);
    }

    [Fact(DisplayName = "REQ-FN-181 a text model asked for a realistic film's scenes makes up no closing line; for a cartoon it still writes one")]
    public void NoClosingLineIsMadeUp()
    {
        Assert.Contains("\"end_text\":\"the story's own closing line, or empty when it has none\"", CartoonWriter.Instruction([], false, false), StringComparison.Ordinal);
        Assert.Contains("\"end_text\":\"one short closing line in the story's language\"", CartoonWriter.Instruction([], true, false), StringComparison.Ordinal);
    }

    [Theory(DisplayName = "REQ-FN-181 the older way through the settings' text model makes up no closing line for a realistic film either")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSettingsModelIsNotAskedForOne(bool aCartoon)
    {
        await using var vKit = await StartAsync(new FakeLocalGenerationHolder());
        await vKit.AddAsync("Gopi", "a blue shirt", aVoice: true);
        await vKit.AddAsync("Tara", "a yellow frock", aVoice: true);
        vKit.Text.Model = AskedModel.Create(CartoonKit.TwoScenes(), out var vTold);

        await vKit.Maker.MakeAsync(new FilmMakeRequest { Text = "Gopi lost his kite. Tara found it.", Cartoon = aCartoon }, cUser);
        await vKit.Maker.IdleAsync();

        Assert.Contains(aCartoon ? "one short closing line in the story's language" : "the story's own closing line, or empty when it has none", vTold[0], StringComparison.Ordinal);
    }

    [Theory(DisplayName = "REQ-FN-181 the real join: the last picture, the sound and the length of a realistic film are those of its last scene")]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task TheRealJoinEndsOnTheLastScene(bool aCartoon, bool aClosing)
    {
        var vFfmpeg = new FfmpegRunner(NullLogger<FfmpegRunner>.Instance);
        Assert.True(vFfmpeg.IsAvailable, "ffmpeg is needed on this computer for this test");
        var vMedia = new FfmpegCartoonMedia(vFfmpeg);
        await using var vKit = await StartAsync(new FakeLocalGenerationHolder { Ffmpeg = vFfmpeg }, aServices =>
        {
            aServices.Replace(ServiceDescriptor.Singleton<ICartoonMedia>(vMedia));
            aServices.Replace(ServiceDescriptor.Singleton<IEpisodeComposer>(new FfmpegEpisodeComposer(vFfmpeg, NullLogger<FfmpegEpisodeComposer>.Instance)));
        });
        if (aCartoon)
        {
            await vKit.AddAsync("Mira", "a woman of 34 with a short black bob", aVoice: false);
        }

        await vKit.Maker.MakeAsync(new FilmMakeRequest { Text = aClosing ? cStory + "\nEnd: " + cClosing : cStory, Cartoon = aCartoon, MadeOn = FilmMadeOn.Local }, cUser);
        await vKit.Maker.IdleAsync();

        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        var vPath = (await vKit.Engine.Host.Services.GetRequiredService<IAssetRepository>().GetAsync(vReel.VideoAssetId!.Value, cUser))!.StoragePath;
        var vFacts = await vMedia.MeasureAsync(vPath);
        var vTalks = vKit.Generation.TalkSeconds;
        Assert.InRange(vFacts.Seconds, vTalks + 6 + (aCartoon ? CartoonClosingPicture.Seconds : 0) - 0.25, vTalks + 6 + (aCartoon ? CartoonClosingPicture.Seconds : 0) + 0.25);

        // The talking clip is red, the silent one blue; the closing picture of a cartoon is yellow at its edge.
        using var vLast = Picture.Load<Rgb24>((await vMedia.FramesAsync(vPath, 72, 128))!.Last);
        Assert.Equal((1080, 1920), (vLast.Width, vLast.Height));
        if (aCartoon)
        {
            Assert.True(vLast[20, 20] is { R: > 230, G: > 210, B: < 200 }, vLast[20, 20].ToString());
        }
        else
        {
            foreach (var (vX, vY) in new[] { (20, 20), (540, 200), (540, 960), (1060, 1900) })
            {
                Assert.True(vLast[vX, vY] is { B: > 180, R: < 60, G: < 60 }, $"{vX},{vY}: {vLast[vX, vY]}");
            }

            // The writer's closing line stands low in the picture, in white.
            var vWhite = Enumerable.Range(1200, 700).Any(aRow => Enumerable.Range(100, 880).Any(aColumn => vLast[aColumn, aRow] is { R: > 220, G: > 220, B: > 220 }));
            Assert.Equal(aClosing, vWhite);
        }

        // Spoken once, then the tune to the very end of the last scene.
        var vSound = (await vMedia.ReadSoundAsync(vPath))!;
        Assert.InRange(vSound.Seconds, vFacts.Seconds - 0.1, vFacts.Seconds + 0.1);
        Assert.InRange(Loud(vSound, 0.5, vTalks - 0.5), CartoonSound.TargetLoudness - 2, CartoonSound.TargetLoudness + 2);
        Assert.InRange(Loud(vSound, vFacts.Seconds - 3, vFacts.Seconds - 1.2), CartoonSound.TargetLoudness - 6, CartoonSound.TargetLoudness);
    }

    private static double Loud(CartoonTrack aTrack, double aFrom, double aTo) => CartoonSound.Loudness(new CartoonTrack(aTrack.Samples[((int)(aFrom * CartoonTrack.Rate) * 2)..((int)(aTo * CartoonTrack.Rate) * 2)]));

    private static double Seconds(FilmPlanView aPlan) => double.Parse(Number().Match(aPlan.Steps[3].Text).Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\d+(?:\.\d+)?")]
    private static partial Regex Number();

    private static async Task<EndingKit> StartAsync(FakeLocalGenerationHolder aHolder, Action<IServiceCollection>? aConfigure = null)
    {
        CartoonKit? vFilms = null;
        var vLibrary = new FakeLocalLibrary();
        vLibrary.Versions.Add(cMusic);
        var vGeneration = new FakeLocalGeneration(() => vFilms!.Engine.Host.Services.GetRequiredService<IAssetRepository>(), () => vFilms!.Engine.Folder);
        var vWrite = vGeneration.Make;
        vGeneration.Make = (aRequest, aFiles, aPath) => aHolder.WriteAsync(aRequest, aFiles, aPath, vWrite);
        vFilms = await CartoonKit.StartAsync(aConfigure: aServices =>
        {
            aServices.Replace(ServiceDescriptor.Singleton<ICartoonMedia>(aProvider => new FakeLocalMedia((FakeCartoonComposer)aProvider.GetRequiredService<IEpisodeComposer>())));
            aServices.Replace(ServiceDescriptor.Singleton<IClipJoiner>(new FakeLocalJoiner()));
            aServices.RemoveAll<IStudioModelLibrary>();
            aServices.RemoveAll<IStudioGenerationService>();
            aServices.RemoveAll<IStudioVoiceService>();
            aServices.AddSingleton<IStudioModelLibrary>(vLibrary);
            aServices.AddSingleton<IStudioGenerationService>(vGeneration);
            aServices.AddSingleton<IStudioVoiceService>(new FakeLocalVoice());
            aConfigure?.Invoke(aServices);
        });
        return new EndingKit(vFilms, vGeneration, aHolder);
    }

    /// <summary>Makes the clips: stand-ins, or with ffmpeg tiny real ones, red for a talking shot and blue for a silent one.</summary>
    private sealed class FakeLocalGenerationHolder
    {
        public IFfmpegRunner? Ffmpeg { get; init; }

        public double TalkSeconds { get; private set; }

        public async Task<string> WriteAsync(StudioGenerationRequest aRequest, IReadOnlyList<byte[]> aFiles, string aPath, Func<StudioGenerationRequest, IReadOnlyList<byte[]>, string, Task<string>> aElse)
        {
            if (aRequest.Task == GenerationTaskType.TextToMusic)
            {
                await File.WriteAllBytesAsync(aPath + ".wav", CartoonSound.Write([.. Enumerable.Range(0, (int)(aRequest.Settings.Seconds!.Value * LocalFakes.Rate)).Select(aAt => (float)(0.3 * Math.Sin(2 * Math.PI * 200 * aAt / LocalFakes.Rate)))], 1, LocalFakes.Rate));
                return aPath + ".wav";
            }

            if (Ffmpeg is null || aRequest.Task is not (GenerationTaskType.LipSync or GenerationTaskType.ImageToVideo))
            {
                return await aElse(aRequest, aFiles, aPath);
            }

            var vTalks = aRequest.Task == GenerationTaskType.LipSync;
            var vSound = string.Empty;
            var vSeconds = aRequest.Settings.Seconds!.Value;
            if (vTalks)
            {
                vSound = aPath + "-line.wav";
                await File.WriteAllBytesAsync(vSound, aFiles[aRequest.References.ToList().FindIndex(aReference => aReference.Role == StudioReferenceRole.Soundtrack)]);
                TalkSeconds = vSeconds;
            }

            var vRun = await Ffmpeg.RunAsync(string.Create(CultureInfo.InvariantCulture, $"-y -v error -f lavfi -i color=c={(vTalks ? "red" : "blue")}:s=240x432:r=24:d={vSeconds} {(vTalks ? $"-i \"{vSound}\" -af apad -c:a aac -t {vSeconds}" : string.Empty)} -c:v libx264 -pix_fmt yuv420p \"{aPath}.mp4\""));
            Assert.True(vRun.Succeeded, vRun.StdErr);
            return aPath + ".mp4";
        }
    }

    /// <summary>The films' test kit together with what was asked of the engines.</summary>
    private sealed class EndingKit(CartoonKit aFilms, FakeLocalGeneration aGeneration, FakeLocalGenerationHolder aHolder) : IAsyncDisposable
    {
        public CartoonMaker Maker => aFilms.Maker;

        public FakeCartoonComposer Composer => aFilms.Composer;

        public Desktop.DesktopEngine Engine => aFilms.Engine;

        public Asked Generation { get; } = new(aGeneration, aHolder);

        public FakeTextModel Text => aFilms.Text;

        public Task AddAsync(string aName, string aLook, bool aVoice) => aFilms.AddAsync(aName, aLook, aVoice: aVoice);

        public Task<CartoonReelView> OnlyAsync() => aFilms.OnlyAsync();

        public ValueTask DisposeAsync() => aFilms.DisposeAsync();
    }

    /// <summary>A stand-in text model that keeps what it was told.</summary>
    public class AskedModel : System.Reflection.DispatchProxy
    {
        private readonly List<string> objTold = [];
        private string objAnswer = string.Empty;

        public static TechieRag.Abstractions.ILlmProvider Create(string aAnswer, out List<string> aTold)
        {
            var vModel = Create<TechieRag.Abstractions.ILlmProvider, AskedModel>();
            var vSelf = (AskedModel)(object)vModel;
            (vSelf.objAnswer, aTold) = (aAnswer, vSelf.objTold);
            return vModel;
        }

        protected override object? Invoke(System.Reflection.MethodInfo? aMethod, object?[]? aArguments)
        {
            if (aMethod?.Name != "ChatAsync")
            {
                return null;
            }

            objTold.AddRange(((IEnumerable<TechieRag.Models.ChatMessage>)aArguments![0]!).Select(aTurn => aTurn.Content ?? string.Empty));
            return Task.FromResult(new TechieRag.Models.LlmResponse { Content = objAnswer, Usage = null! });
        }
    }

    private sealed class Asked(FakeLocalGeneration aGeneration, FakeLocalGenerationHolder aHolder)
    {
        public double TalkSeconds => aHolder.TalkSeconds;

        public List<StudioGenerationRequest> Of(GenerationTaskType aTask) => aGeneration.Of(aTask);
    }
}
