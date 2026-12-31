using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Video;
using TrStudio.Tests.Unit.Video;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>
/// Owner findings of 31 Dec 2026, point 4: in a five-second film of one shot the opening and the closing title lay over each other for a
/// second, and at a change of scene two texts shared one picture. Two test films are made from still pictures, with no model, and every
/// finished picture is compared with the same film without words and with one title alone.
/// </summary>
public sealed class TitleOverlapTests
{
    private const int Width = 360;
    private const int Height = 640;
    private const string Opening = "HIDE AND SEEK";
    private const string Closing = "WHO IS UNDER THE BED";

    [Theory(DisplayName = "REQ-UI-178 the opening title is gone before the closing title comes, however short the film is")]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(20)]
    public void TheOpeningTitleGoesFirst(int aSeconds)
    {
        var vOverlays = EpisodePlanner.Overlays(Part((aSeconds, string.Empty)), new HashSet<int> { 1 }, false);

        var vOpening = Assert.Single(vOverlays, aOverlay => aOverlay.Text == Opening);
        var vClosing = Assert.Single(vOverlays, aOverlay => aOverlay.Text == Closing);
        Assert.Equal(0, vOpening.StartSeconds);
        Assert.Equal(aSeconds, vClosing.EndSeconds);
        Assert.True(vOpening.EndSeconds > 0 && vClosing.StartSeconds < vClosing.EndSeconds, "both titles are shown");
        Assert.True(vOpening.EndSeconds < vClosing.StartSeconds, $"the opening title goes at {vOpening.EndSeconds} s, the closing one comes at {vClosing.StartSeconds} s");
        if (aSeconds >= 7)
        {
            Assert.Equal((EpisodePlanner.HookSeconds, aSeconds - EpisodePlanner.ClosingSeconds), (vOpening.EndSeconds, vClosing.StartSeconds));
        }
    }

    [FfmpegFact(DisplayName = "REQ-UI-178 one five-second shot with both titles: no finished picture carries two titles")]
    public async Task OneShotNeverShowsTwoTitles()
        => await ProveAsync("film-1-one-five-second-shot", Part((5, string.Empty)));

    [FfmpegFact(DisplayName = "REQ-UI-178 two scenes with their own texts and both titles: no finished picture carries two, the change of scene included")]
    public async Task TwoScenesNeverShowTwoTitles()
        => await ProveAsync("film-2-two-scenes", Part((3, "THE GARDEN"), (3, "THE BEDROOM")));

    /// <summary>Makes the film as the app does (planner, then joiner) and reads every picture: the words at the top and in the middle, each against the film with one text alone.</summary>
    private static async Task ProveAsync(string aName, EpisodePartInfo aPart)
    {
        var vFolder = Path.Combine(TestTemp.Root, "titles", aName);
        if (Directory.Exists(vFolder))
        {
            Directory.Delete(vFolder, true);
        }

        Directory.CreateDirectory(vFolder);
        var vSegments = new List<EpisodeSegment>();
        foreach (var vShot in aPart.Shots)
        {
            var vStill = Path.Combine(vFolder, $"still-{vShot.ShotNumber}.png");
            using (var vPicture = new Image<Rgba32>(Width, Height, vShot.ShotNumber == 1 ? new Rgba32(25, 60, 25) : new Rgba32(30, 30, 80)))
            {
                await vPicture.SaveAsPngAsync(vStill);
            }

            vSegments.Add(EpisodeSegment.Still(vStill, vShot.Seconds));
        }

        var vTotal = aPart.Shots.Sum(aShot => aShot.Seconds);
        var vMade = aPart.Shots.Select(aShot => aShot.ShotNumber).ToHashSet();
        var vOverlays = EpisodePlanner.Overlays(aPart, vMade, false);
        var vFilm = await FramesAsync(vFolder, "film", vSegments, vOverlays);
        var vPlain = await FramesAsync(vFolder, "plain", vSegments, []);
        Assert.Equal(vTotal * 30, vFilm.Count);

        var vReport = new List<string> { "picture\tseconds\tmiddle of the picture\ttop of the picture" };
        var vTwo = new List<string>();
        var vMiddle = new[] { Opening, Closing };
        var vTop = aPart.Shots.Select(aShot => aShot.OnScreenText).Where(aText => aText.Length > 0).ToArray();
        var vAlone = new Dictionary<string, List<byte[]>>();
        foreach (var vText in vMiddle.Concat(vTop))
        {
            var vKind = vMiddle.Contains(vText) ? EpisodePlanner.TitleKind : "onscreen";
            vAlone[vText] = await FramesAsync(vFolder, "alone", vSegments, [new EpisodeOverlay(0, vTotal + 1, vText, vKind)]);
        }

        for (var vIndex = 0; vIndex < vFilm.Count; vIndex++)
        {
            var vSeen = new[] { (Texts: vMiddle, From: Height * 2 / 5, To: Height * 3 / 5), (Texts: vTop, From: 0, To: Height / 5) }
                .Select(aPlace => aPlace.Texts.Where(aText => Shows(vFilm[vIndex], vPlain[vIndex], vAlone[aText][vIndex], aPlace.Texts.Where(aOther => aOther != aText).Select(aOther => vAlone[aOther][vIndex]).ToList(), aPlace.From, aPlace.To)).ToList())
                .ToList();
            var vAt = vIndex / 30.0;
            vReport.Add(string.Create(CultureInfo.InvariantCulture, $"{vIndex + 1}\t{vAt:0.000}\t{Said(vSeen[0])}\t{Said(vSeen[1])}"));
            if (vSeen.Any(aPlace => aPlace.Count > 1))
            {
                vTwo.Add(string.Create(CultureInfo.InvariantCulture, $"{vIndex + 1} ({vAt:0.000} s)"));
            }
        }

        vReport.Add($"pictures: {vFilm.Count}; pictures with two titles in one place: {vTwo.Count}");
        await File.WriteAllLinesAsync(Path.Combine(vFolder, "pictures.tsv"), vReport);

        Assert.All(vMiddle.Concat(vTop), aText => Assert.Contains(vReport, aLine => aLine.Contains(aText, StringComparison.Ordinal)));
        Assert.True(vTwo.Count == 0, $"{vTwo.Count} of {vFilm.Count} pictures carry two titles in one place: {string.Join(", ", vTwo.Take(3))} … {vTwo.LastOrDefault()}");
    }

    private static string Said(List<string> aTexts) => aTexts.Count == 0 ? "-" : string.Join(" + ", aTexts);

    /// <summary>
    /// Whether a text is on the picture: looked for where only that text has letters. There the picture must differ from the film without words
    /// and from every film with another text alone, so a text that lies under another one's dark band is found too.
    /// </summary>
    private static bool Shows(byte[] aFilm, byte[] aPlain, byte[] aAlone, List<byte[]> aOthers, int aFrom, int aTo)
    {
        var vOwn = 0;
        var vLit = 0;
        for (var vAt = aFrom * Width; vAt < aTo * Width; vAt++)
        {
            if (aAlone[vAt] > 200 && aOthers.All(aOther => aOther[vAt] < 90))
            {
                vOwn++;
                vLit += Math.Abs(aFilm[vAt] - aPlain[vAt]) > 35 && aOthers.All(aOther => Math.Abs(aFilm[vAt] - aOther[vAt]) > 35) ? 1 : 0;
            }
        }

        Assert.True(vOwn > 40, "the text alone has letters of its own to look for");
        return vLit > vOwn / 2;
    }

    /// <summary>Joins the film with the app's own joiner and returns every finished picture as grey values.</summary>
    private static async Task<List<byte[]>> FramesAsync(string aFolder, string aName, List<EpisodeSegment> aSegments, IReadOnlyList<EpisodeOverlay> aOverlays)
    {
        var vPath = Path.Combine(aFolder, aName + ".mp4");
        var vComposer = new FfmpegEpisodeComposer(new FfmpegRunner(NullLogger<FfmpegRunner>.Instance), NullLogger<FfmpegEpisodeComposer>.Instance);
        var vResult = await vComposer.ComposeAsync(new EpisodeComposition(aSegments, aOverlays, Width, Height, vPath));
        Assert.True(vResult.Ok, vResult.Problem);

        using var vProcess = Process.Start(new ProcessStartInfo("ffmpeg", $"-v error -i \"{vPath}\" -fps_mode passthrough -f rawvideo -pix_fmt gray -") { RedirectStandardOutput = true, UseShellExecute = false })!;
        using var vAll = new MemoryStream();
        await vProcess.StandardOutput.BaseStream.CopyToAsync(vAll);
        await vProcess.WaitForExitAsync();
        var vBytes = vAll.ToArray();
        Assert.Equal(0, vBytes.Length % (Width * Height));
        return Enumerable.Range(0, vBytes.Length / (Width * Height)).Select(aIndex => vBytes.AsSpan(aIndex * Width * Height, Width * Height).ToArray()).ToList();
    }

    private static EpisodePartInfo Part(params (int Seconds, string Text)[] aShots) => new()
    {
        Hook = Opening,
        ClosingLine = Closing,
        Shots = aShots.Select((aShot, aIndex) => new EpisodeShotInfo { ShotNumber = aIndex + 1, Seconds = aShot.Seconds, OnScreenText = aShot.Text }).ToList(),
    };
}
