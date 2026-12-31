using TrStudio.Engine.Domain.Episodes;
using TrStudioUI.Pages.Episodes;

namespace TrStudio.Tests.Unit.Episodes;

public sealed class RunCardRulesTests
{
    /// <summary>Owner run of 31 Dec 2026: a TechieRag run's shot was named "Shot 1 of 1 (ComfyUI, 480 × 864)".</summary>
    [Fact(DisplayName = "REQ-UI-212 AShotSaysWhoMakesIt")]
    public void AShotSaysWhoMakesIt()
    {
        Assert.Equal("Shot 1 of 1 (ComfyUI, 480 × 864)", EpisodeScreenRules.ShotName(1, 1, "480 × 864", null, null));
        Assert.Equal("Shot 1 of 1 (This Mac, TechieRag)", EpisodeScreenRules.ShotName(1, 1, "480 × 864", "techierag", "Shot 1 of 1 · This Mac (TechieRag), 121 frames · started 01:20"));
        Assert.Equal("Shot 2 of 3 (ComfyUI, 480 × 864)", EpisodeScreenRules.ShotName(2, 3, "480 × 864", "techierag", "Shot 2 of 3 · ComfyUI, 480 × 864, 49 frames · started 01:30"));
        Assert.Equal("Shot 1 of 1 (TechieRag when it speaks, else ComfyUI)", EpisodeScreenRules.ShotName(1, 1, "480 × 864", "techierag", null));
    }

    [Fact(DisplayName = "REQ-UI-180 CarriedOnVoiceStepNeverRepeatsASeed")]
    public void CarriedOnVoiceStepNeverRepeatsASeed()
    {
        var vFirst = Enumerable.Range(0, LocalEpisodeMaker.SpeechTries).Select(aTry => LocalEpisodeMaker.VoiceSeed(1000, 0) + aTry).ToList();
        var vCarried = Enumerable.Range(0, LocalEpisodeMaker.SpeechTries).Select(aTry => LocalEpisodeMaker.VoiceSeed(1000, 1) + aTry).ToList();
        var vThird = Enumerable.Range(0, LocalEpisodeMaker.SpeechTries).Select(aTry => LocalEpisodeMaker.VoiceSeed(1000, 2) + aTry);
        Assert.Equal(1000, vFirst[0]);
        Assert.Empty(vFirst.Intersect(vCarried));
        Assert.Empty(vFirst.Concat(vCarried).Intersect(vThird));
    }

    [Fact(DisplayName = "REQ-UI-181 RemakeShowsOnlyOnAShotWithAFinishedClip")]
    public void RemakeShowsOnlyOnAShotWithAFinishedClip()
    {
        var vCalls = new (string?, string?)[] { ("clip:1:1", "succeeded"), ("clip:2:1", "failed"), ("replaced:clip:3:1", "succeeded"), ("voice:3", "succeeded") };
        Assert.True(RunCardRules.ShotHasClip(vCalls, 1));
        Assert.False(RunCardRules.ShotHasClip(vCalls, 2));
        Assert.False(RunCardRules.ShotHasClip(vCalls, 3));
        Assert.False(RunCardRules.ShotHasClip([], 1));
    }

    [Fact(DisplayName = "REQ-UI-182 MakeFinalShowsOnlyOnAFinishedDraft")]
    public void MakeFinalShowsOnlyOnAFinishedDraft()
    {
        Assert.True(RunCardRules.ShowMakeFinal("Succeeded", "480x864", "768x1344"));
        Assert.False(RunCardRules.ShowMakeFinal("Stopped", "480x864", "768x1344"));
        Assert.False(RunCardRules.ShowMakeFinal("Failed", null, "768x1344"));
        Assert.False(RunCardRules.ShowMakeFinal("Succeeded", "768x1344", "768x1344"));
    }
}
