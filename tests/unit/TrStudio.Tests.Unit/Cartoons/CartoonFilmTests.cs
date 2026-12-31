using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Video;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>The film's sound and the real join with ffmpeg (REQ-FN-181).</summary>
public sealed class CartoonFilmTests
{
    [Fact(DisplayName = "REQ-FN-181 BringsEverySceneToTheSameLoudness")]
    public void BringsEverySceneToTheSameLoudness()
    {
        var vFilm = CartoonSound.Film(new[] { new CartoonPassage(Tone(3, 0.02f), 3), new CartoonPassage(Tone(3, 0.6f), 3), new CartoonPassage(null, 2) }, null);
        Assert.Equal(44 + (8 * CartoonTrack.Rate * 4), vFilm.Length);
        var vAll = Stereo(vFilm);
        var vQuiet = CartoonSound.Loudness(new CartoonTrack(vAll[..(3 * CartoonTrack.Rate * 2)]));
        var vLoud = CartoonSound.Loudness(new CartoonTrack(vAll[(3 * CartoonTrack.Rate * 2)..(6 * CartoonTrack.Rate * 2)]));
        Assert.InRange(vQuiet, CartoonSound.TargetLoudness - 0.7, CartoonSound.TargetLoudness + 0.7);
        Assert.InRange(vLoud, CartoonSound.TargetLoudness - 0.7, CartoonSound.TargetLoudness + 0.7);
        Assert.True(vAll.Max(Math.Abs) <= CartoonSound.Limit + 0.001f);
        Assert.Equal(0, vAll[^100]);
    }

    [Fact(DisplayName = "REQ-FN-181 KeepsTheTuneUnderTheVoicesAndHeardUnderTheClosingPicture")]
    public void KeepsTheTuneUnderTheVoices()
    {
        // A tune that starts loud and is very soft where the closing picture comes, as a real one was on 17 Dec 2026.
        var vTune = new CartoonTrack(Tone(4, 0.4f).Samples.Concat(Tone(4, 0.02f).Samples).ToArray());
        var vPassages = new[] { new CartoonPassage(Tone(4, 0.3f), 4), new CartoonPassage(null, 4) };
        var vWith = Stereo(CartoonSound.Film(vPassages, vTune));
        var vWithout = Stereo(CartoonSound.Film(vPassages, null));
        var vOnlyTune = vWith.Zip(vWithout, (aOne, aOther) => aOne - aOther).ToArray();
        var vUnder = CartoonSound.Loudness(new CartoonTrack(vOnlyTune[(1 * CartoonTrack.Rate * 2)..(3 * CartoonTrack.Rate * 2)]));
        Assert.InRange(vUnder, CartoonSound.TargetLoudness - 22, CartoonSound.TargetLoudness - 14);

        // Under the closing picture the tune is all there is to hear, so it is nearly as loud as the scenes.
        var vAlone = CartoonSound.Loudness(new CartoonTrack(vWith[(5 * CartoonTrack.Rate * 2)..(7 * CartoonTrack.Rate * 2)]));
        Assert.InRange(vAlone, CartoonSound.TargetLoudness - 4, CartoonSound.TargetLoudness - 2);
    }

    [Fact(DisplayName = "REQ-FN-181 JoinsClipsAndTheClosingPictureIntoAMeasuredFile")]
    public async Task JoinsClipsAndTheClosingPictureIntoAMeasuredFile()
    {
        var vFfmpeg = new FfmpegRunner(NullLogger<FfmpegRunner>.Instance);
        Assert.True(vFfmpeg.IsAvailable, "ffmpeg is needed on this computer for this test");
        var vFolder = Path.Combine(TestTemp.Root, "cartoon-film-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(vFolder);
        var vClip = Path.Combine(vFolder, "clip.mp4");
        await vFfmpeg.RunAsync($"-y -f lavfi -i testsrc=s=480x864:r=24:d=3 -f lavfi -i sine=f=300:d=3 -c:v libx264 -pix_fmt yuv420p -c:a aac \"{vClip}\"");
        var vMedia = new FfmpegCartoonMedia(vFfmpeg);
        var vFacts = await vMedia.MeasureAsync(vClip);
        Assert.Equal((true, 480, 864, true), (vFacts.Ok, vFacts.Width, vFacts.Height, vFacts.HasSound));
        var vSound = await vMedia.ReadSoundAsync(vClip);
        Assert.InRange(vSound!.Seconds, 2.9, 3.2);

        var vPicture = Path.Combine(vFolder, "closing.png");
        await CartoonClosingPicture.WriteAsync(vPicture, "धन्यवाद तारा दीदी", 1080, 1920);
        var vWav = Path.Combine(vFolder, "sound.wav");
        await File.WriteAllBytesAsync(vWav, CartoonSound.Film(new[] { new CartoonPassage(vSound, 3), new CartoonPassage(vSound, 1.5), new CartoonPassage(null, 3.6) }, null));
        var vFilm = Path.Combine(vFolder, "film.mp4");
        var vResult = await new FfmpegEpisodeComposer(vFfmpeg, NullLogger<FfmpegEpisodeComposer>.Instance).ComposeAsync(new EpisodeComposition(
            new[] { EpisodeSegment.Clip(vClip, 3) with { Muted = true }, EpisodeSegment.Clip(vClip, 1.5) with { Muted = true }, EpisodeSegment.Still(vPicture, 3.6) },
            Array.Empty<EpisodeOverlay>(), 1080, 1920, vFilm, new[] { new EpisodeVoice(vWav, 0) }));
        Assert.True(vResult.Ok, vResult.Problem);
        var vMade = await vMedia.MeasureAsync(vFilm);
        Assert.Equal((1080, 1920, true), (vMade.Width, vMade.Height, vMade.HasSound));
        Assert.InRange(vMade.Seconds, 8.0, 8.3);
        // The sound is the levelled track alone: the clips' own sound is not heard a second time.
        Assert.InRange(CartoonSound.Loudness((await vMedia.ReadSoundAsync(vFilm))!), CartoonSound.TargetLoudness - 1.5, CartoonSound.TargetLoudness + 1.5);
    }

    private static CartoonTrack Tone(double aSeconds, float aLevel)
        => new(Enumerable.Range(0, (int)(aSeconds * CartoonTrack.Rate)).SelectMany(aFrame => Enumerable.Repeat((float)(Math.Sin(aFrame * 2 * Math.PI * 440 / CartoonTrack.Rate) * aLevel), 2)).ToArray());

    private static float[] Stereo(byte[] aWav)
        => Enumerable.Range(0, (aWav.Length - 44) / 2).Select(aIndex => BitConverter.ToInt16(aWav, 44 + (aIndex * 2)) / 32767f).ToArray();
}
