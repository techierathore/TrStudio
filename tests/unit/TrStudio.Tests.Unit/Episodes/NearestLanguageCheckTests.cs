using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Providers.LocalVoice;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>
/// REQ-FN-163 (9 Dec 2026): a Bhojpuri line is checked as Hindi; a Hindi listener splits its words in other places, so such a line
/// passes on its letter score (70 or more). The scores are the real ones of the Bhojpuri proof in tests/.artifacts/script-bhojpuri/.
/// </summary>
public class NearestLanguageCheckTests
{
    [Theory]
    [InlineData(22, 72, true)]
    [InlineData(40, 81, true)]
    [InlineData(10, 29, false)]
    public void ABhojpuriLinePassesOnItsLetters(int aWords, int aLetters, bool aPasses)
    {
        var vResult = new SpeechCheckResult("heard", aWords, false, aLetters);
        Assert.Equal(aPasses, vResult.Passes(EpisodeLanguages.NearestChecked("Bhojpuri") is not null));
    }

    [Fact]
    public void AHindiLineStillNeedsTheSameWords()
    {
        var vResult = new SpeechCheckResult("heard", 40, false, 90);
        Assert.Null(EpisodeLanguages.NearestChecked("Hindi"));
        Assert.False(vResult.Passes(EpisodeLanguages.NearestChecked("Hindi") is not null));
        Assert.True(new SpeechCheckResult("heard", 90, true, 90).Passes(false));
    }
}
