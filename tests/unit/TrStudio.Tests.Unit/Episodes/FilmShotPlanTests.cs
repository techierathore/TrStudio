using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Film.Clips;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>Owner brief of 4 Dec 2026: talking film shots (BRD-287 to BRD-290) and the look from the story (BRD-292).</summary>
public sealed class FilmShotPlanTests
{
    private const string TeaStallPremise = "Ten years after she left for Mumbai, Meera comes home to her father Ravi's tea stall in old Pune, days before the city is to remove it.";

    [Theory(DisplayName = "REQ-FN-155 FramesFollowTheShotRule")]
    [InlineData(0.0, 107)]
    [InlineData(4.0, 107)]
    [InlineData(4.5, 124)]
    [InlineData(5.9, 158)]
    [InlineData(14.0, 345)]
    [InlineData(20.0, 345)]
    public void FramesFollowTheShotRule(double aSeconds, int aFrames)
    {
        var vFrames = ClipPlan.FramesFor(aSeconds);
        Assert.Equal(aFrames, vFrames);
        Assert.Equal(0, (vFrames - 5) % 17);
        Assert.InRange(ClipPlan.Seconds(vFrames), 4.0, 15.0);
    }

    [Fact(DisplayName = "REQ-FN-156 OnlyTheThreeSizesAndTheirShapes")]
    public void OnlyTheThreeSizesAndTheirShapes()
    {
        Assert.Equal(new[] { "768x1344", "480x864", "640x640" }, ClipPlan.Sizes.Select(aSize => aSize.Key));
        Assert.All(ClipPlan.Sizes, aSize => Assert.True(ClipPlan.IsValidSize(aSize.Width, aSize.Height)));
        Assert.False(ClipPlan.IsValidSize(800, 1344));
        Assert.False(ClipPlan.IsValidSize(770, 1344));
        Assert.Equal("vertical", ClipPlan.Size("768 × 1344").Orientation);
        Assert.Equal("square", ClipPlan.Size("640x640").Orientation);
        Assert.Equal("480x864", ClipPlan.Size("nonsense").Key);
        Assert.Equal((1080, 1920), EpisodeOrientation.Size("vertical"));
        Assert.Equal((1080, 1080), EpisodeOrientation.Size("square"));
    }

    [Fact(DisplayName = "REQ-FN-157 ShotRunsToItsSpeechWithinTheLimits")]
    public void ShotRunsToItsSpeechWithinTheLimits()
    {
        Assert.Equal(107, ClipPlan.ShotFrames(3, 2.1));
        Assert.Equal(ClipPlan.FramesFor(9.5), ClipPlan.ShotFrames(6, 9.0));
        Assert.True(ClipPlan.MaxSpeechSeconds <= 15.0 && ClipPlan.MaxSpeechSeconds + ClipPlan.SpeechRoomSeconds <= ClipPlan.MaxShotSeconds);
    }

    [Fact(DisplayName = "REQ-FN-157 LongLineIsSplitAtSentencesWithNoWordLost")]
    public void LongLineIsSplitAtSentencesWithNoWordLost()
    {
        const string vLine = "बाबा, मैं वापस आ गई हूँ। दस साल बाद। आपकी चाय की खुश्बू वैसी ही है। पर यह दुकान अब हटने वाली है?";
        Assert.Equal(1, ClipPlan.PiecesFor(12));
        Assert.Equal(2, ClipPlan.PiecesFor(20));
        var vPieces = ClipPlan.SplitLine(vLine, 2);
        Assert.Equal(2, vPieces.Count);
        Assert.EndsWith("।", vPieces[0]);
        Assert.Equal(vLine.Split(' ', StringSplitOptions.RemoveEmptyEntries), vPieces.SelectMany(aPiece => aPiece.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        Assert.Single(ClipPlan.SplitLine(vLine, 1));
        Assert.Equal(3, ClipPlan.SplitLine("one two three", 3).Count);
    }

    [Fact(DisplayName = "REQ-UI-177 EstimateUsesTheMeasuredRate")]
    public void EstimateUsesTheMeasuredRate()
    {
        var vDraft = ClipPlan.Size("480x864");
        var (vMinutes, vText) = ClipPlan.Estimate(new[] { (1, 6.0, vDraft), (2, 6.0, vDraft) }, new Dictionary<string, decimal>());
        Assert.Equal(12 * 0.6m, vMinutes);
        Assert.StartsWith("About 8 min", vText);

        var (vKept, _) = ClipPlan.Estimate(new[] { (1, 10.0, vDraft) }, new Dictionary<string, decimal> { ["480x864"] = 3m });
        Assert.Equal(30m, vKept);

        // Every size is drawn alike, so the largest takes the same time.
        var (vBig, vBigMeasured) = ClipPlan.MinutesPerSecond(ClipPlan.LargestSize, null);
        Assert.True(vBigMeasured);
        Assert.Equal(0.6m, vBig);
    }

    [Fact(DisplayName = "REQ-FN-155 PromptNamesThePictureTheVoiceAndTheFullLook")]
    public void PromptNamesThePictureTheVoiceAndTheFullLook()
    {
        const string vLook = "a 28-year-old Maharashtrian woman, fair wheatish complexion, oval face";
        var vPrompt = ClipPlan.Prompt("Meera stands at the tea stall at dawn.", new[] { ("Meera", vLook) }, new[] { "Meera" }, "Meera", "बाबा, मैं वापस आ गई हूँ।", "Hindi", null);
        Assert.Contains("Picture 1", vPrompt);
        Assert.Contains("Audio 1", vPrompt);
        Assert.Contains(vLook, vPrompt);
        Assert.Contains("बाबा, मैं वापस आ गई हूँ।", vPrompt);
        Assert.Contains("Indian web series", vPrompt);
    }

    [Fact(DisplayName = "REQ-UI-179 MeerasLookComesFromTheStory")]
    public void MeerasLookComesFromTheStory()
    {
        var vLook = CharacterLook.Compose("Meera", "Meera, a 28-year-old Indian woman with shoulder-length black hair, a mustard cotton kurta, blue jeans and small silver earrings", TeaStallPremise);
        Assert.StartsWith("a 28-year-old Maharashtrian woman, fair wheatish complexion, oval face, large dark eyes, straight nose, shoulder-length black hair, slim, mustard cotton kurta", vLook);
        Assert.Contains("small silver earrings", vLook);
        Assert.EndsWith("a warm natural smile", vLook);
    }

    [Fact(DisplayName = "REQ-UI-179 RavisLookComesFromTheStory")]
    public void RavisLookComesFromTheStory()
    {
        var vLook = CharacterLook.Compose("Ravi", "Ravi, a 62-year-old Indian man with a short grey beard, round glasses and a brown wool shawl", TeaStallPremise);
        Assert.Equal("a 62-year-old Maharashtrian man, wheatish complexion, lean kind face, short grey beard, short grey hair, round glasses, brown wool shawl, a calm warm expression", vLook);
        Assert.Equal("Indian", CharacterLook.RegionOf("A story with no place named."));
        Assert.Equal("Pune", CharacterLook.PlaceOf(TeaStallPremise));
    }

    [Fact(DisplayName = "REQ-FN-155 FilmClipKeepsItsOwnRecordInTheCsv")]
    public void FilmClipKeepsItsOwnRecordInTheCsv()
    {
        var vSent = new DateTime(2026, 12, 4, 6, 50, 0, DateTimeKind.Utc);
        var vCall = new EpisodeCall
        {
            CallIndex = 11, Kind = "video", Label = "Shot 1 clip (ComfyUI, 480 × 864)", Attempt = 1, JobId = Guid.Empty,
            StepKey = "clip:1:1", ModelId = "ComfyUI film shots 480x864", SentUtc = vSent, ReceivedUtc = vSent.AddMinutes(23.6),
            DurationMs = (long)TimeSpan.FromMinutes(23.6).TotalMilliseconds, PeakMemoryGb = 10.5m, Outcome = "succeeded"
        };

        var vRow = Assert.Single(EpisodeCallTable.Rows(new[] { vCall }, Array.Empty<TrStudio.Models.Entities.GenerationLogEntry>()));

        Assert.Equal("succeeded", vRow.Outcome);
        Assert.Equal("ComfyUI film shots 480x864", vRow.ModelId);
        Assert.Equal(vCall.DurationMs, vRow.TimeTakenMs);
        Assert.Equal(0m, vRow.PricePaidUsd);
    }
}
