using TrStudio.Models.Contracts;
using TrStudioUI.Pages.Avatar;

namespace TrStudio.Tests.Unit.Sequences;

/// <summary>The Multi-shot tab's rows, quality prices and joined-video facts (REQ-UI-154, REQ-FN-134).</summary>
public class MultiShotScreenRulesTests
{
    [Fact(DisplayName = "REQ-UI-154 every shot state has its own row word, bar fill and colour")]
    public void Req_UI_154_ShotRows()
    {
        Assert.Equal(new ShotRow("Waiting", 0, false, "muted"), MultiShotRules.RowFor("Pending"));
        Assert.Equal(new ShotRow("Making", 60, true, "active"), MultiShotRules.RowFor("Running"));
        Assert.Equal(new ShotRow("Done", 100, false, "success"), MultiShotRules.RowFor("Succeeded"));
        Assert.Equal(new ShotRow("Failed", 100, false, "danger"), MultiShotRules.RowFor("Failed"));
        Assert.Equal("Waiting", MultiShotRules.RowFor(null).Label);
    }

    [Fact(DisplayName = "REQ-UI-154 the joined video shows its pixel size, length as m:ss and file size in MB")]
    public void Req_UI_154_JoinedFacts()
    {
        Assert.Equal("480 × 270 px", MultiShotRules.SizeText(480, 270));
        Assert.Equal("not known", MultiShotRules.SizeText(null, null));
        Assert.Equal("1:05", MultiShotRules.LengthText(65));
        Assert.Equal("0:12", MultiShotRules.LengthText(12.2));
        Assert.Equal("not known", MultiShotRules.LengthText(null));
        Assert.Equal("1.5 MB", MultiShotRules.FileSizeText(1_572_864));
        Assert.Equal("not known", MultiShotRules.FileSizeText(null));
        // No stored length: the shots' own lengths add up.
        Assert.Equal(10, MultiShotRules.LengthOrEstimate(null, "5s", 2));
        Assert.Equal(7.5, MultiShotRules.LengthOrEstimate(7.5, "5s", 2));
    }

    [Fact(DisplayName = "REQ-FN-134 the quality list offers 480p, 720p and 1080p, each with the price of the whole multi-shot")]
    public void Req_FN_134_QualityListHasPrices()
    {
        var vNone = MultiShotRules.QualityOptions(new Dictionary<string, decimal>());
        Assert.Equal(new[] { "480p", "720p", "1080p" }, vNone.Select(aOption => aOption.Label));

        // Wan 3.0 per second: 0.065, 0.13, 0.26; three shots of 5 seconds.
        var vPrices = new Dictionary<string, decimal> { ["480p"] = 0.975m, ["720p"] = 1.95m, ["1080p"] = 3.90m };
        var vOptions = MultiShotRules.QualityOptions(vPrices);
        Assert.Equal(new[] { "480p — $0.98", "720p — $1.95", "1080p — $3.90" }, vOptions.Select(aOption => aOption.Label));
        Assert.Equal(new[] { "480p", "720p", "1080p" }, vOptions.Select(aOption => aOption.Value));
    }

    [Fact(DisplayName = "REQ-UI-154 the joiner's length is stored with the asset and read back with its file size")]
    public void Req_UI_154_DurationReadFromProvenance()
    {
        Assert.Equal(12.5, AssetResponse.ReadDurationSeconds("{\"Joiner\":\"x\",\"DurationSeconds\":12.5}"));
        Assert.Null(AssetResponse.ReadDurationSeconds("{\"DurationSeconds\":0}"));
        Assert.Null(AssetResponse.ReadDurationSeconds("not json"));
        Assert.Null(AssetResponse.ReadDurationSeconds(null));
    }
}
