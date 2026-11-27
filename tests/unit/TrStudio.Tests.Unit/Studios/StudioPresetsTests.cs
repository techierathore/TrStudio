using System.Text.Json;
using TrStudioUI.Navigation;

namespace TrStudio.Tests.Unit.Studios;

/// <summary>
/// REQ-FN-127 / REQ-UI-136 / REQ-UI-140 / REQ-UI-141: the pure rules behind Library presets, the
/// active style on the picture request, the Library search and the Prompt Studio token labels.
/// </summary>
public class StudioPresetsTests
{
    private static readonly Guid PresetId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    /// <summary>REQ-FN-127: the Library carries a preset id in the address and the studio reads it.</summary>
    [Fact(DisplayName = "REQ-FN-127 StudioReadsPresetIdFromAddress")]
    public void StudioReadsPresetIdFromAddress()
    {
        Assert.Equal(PresetId, StudioPresets.ReadPresetId($"http://localhost/image?preset={PresetId}"));
        Assert.Null(StudioPresets.ReadPresetId("http://localhost/image"));
        Assert.Null(StudioPresets.ReadPresetId("http://localhost/image?preset=nope"));
    }

    /// <summary>REQ-FN-127: the picture request's prompt carries the style text that is on.</summary>
    [Fact(DisplayName = "REQ-FN-127 PictureRequestPromptCarriesActiveStyle")]
    public void PictureRequestPromptCarriesActiveStyle()
    {
        var vText = new Dictionary<string, string?> { ["prompt"] = "a tea stall at dawn", ["negative_prompt"] = "blur" };
        var vNumbers = new Dictionary<string, double> { ["steps"] = 20 };
        var vFlags = new Dictionary<string, bool> { ["hdr"] = true };

        using var vWith = JsonDocument.Parse(StudioPresets.BuildParamsJson(vText, vNumbers, vFlags, "cinematic night light, no text"));
        using var vWithout = JsonDocument.Parse(StudioPresets.BuildParamsJson(vText, vNumbers, vFlags, null));

        Assert.Equal("a tea stall at dawn, cinematic night light, no text", vWith.RootElement.GetProperty("prompt").GetString());
        Assert.Equal("a tea stall at dawn", vWithout.RootElement.GetProperty("prompt").GetString());
        Assert.Equal("blur", vWith.RootElement.GetProperty("negative_prompt").GetString());
        Assert.Equal(20, vWith.RootElement.GetProperty("steps").GetDouble());
    }

    /// <summary>REQ-FN-127: the style text is added to the video prompt; an empty style changes nothing.</summary>
    [Theory(DisplayName = "REQ-FN-127 StyleTextIsAddedToPrompt")]
    [InlineData("a boat", "watercolour", "a boat, watercolour")]
    [InlineData("a boat.", "watercolour", "a boat, watercolour")]
    [InlineData("a boat", "", "a boat")]
    [InlineData("a boat", null, "a boat")]
    [InlineData("", "watercolour", "watercolour")]
    public void StyleTextIsAddedToPrompt(string aPrompt, string? aStyle, string aExpected) =>
        Assert.Equal(aExpected, StudioPresets.ApplyStyle(aPrompt, aStyle));

    /// <summary>REQ-FN-128: Save style stores a Style preset under the API's style-preset type.</summary>
    [Fact(DisplayName = "REQ-FN-128 SavedStyleUsesStylePresetType")]
    public void SavedStyleUsesStylePresetType() =>
        Assert.Equal("style-preset", StudioPresets.StyleType);

    /// <summary>REQ-UI-136: the Library search finds a preset by one of its tags.</summary>
    [Fact(DisplayName = "REQ-UI-136 LibrarySearchFindsPresetByTag")]
    public void LibrarySearchFindsPresetByTag()
    {
        var vTags = new[] { "hindi", "explainer" };

        Assert.True(StudioPresets.SearchMatches("Agent vs Chatbot", "A chatbot answers.", vTags, "HINDI"));
        Assert.True(StudioPresets.SearchMatches("Agent vs Chatbot", "A chatbot answers.", vTags, " explainer "));
        Assert.False(StudioPresets.SearchMatches("Agent vs Chatbot", "A chatbot answers.", vTags, "diwali"));
        Assert.True(StudioPresets.SearchMatches("x", "y", vTags, ""));
    }

    /// <summary>REQ-UI-140: the chat's count and the month's count read differently.</summary>
    [Fact(DisplayName = "REQ-UI-140 ChatAndMonthTokenLabelsDiffer")]
    public void ChatAndMonthTokenLabelsDiffer()
    {
        Assert.Equal("this chat: 612 tokens", StudioPresets.ChatTokensLabel(612));
        Assert.Equal("1,323 tokens this month", StudioPresets.MonthTokensLabel(1323));
    }

    /// <summary>REQ-UI-141: a studio opened with a new prompt does not reopen the last picture or clip.</summary>
    [Theory(DisplayName = "REQ-UI-141 NewPromptArrivalClearsOldResult")]
    [InlineData("http://localhost/image?prompt=a%20new%20prompt", false)]
    [InlineData("http://localhost/video?prompt=x", false)]
    [InlineData("http://localhost/image", true)]
    [InlineData("http://localhost/image?preset=11111111-2222-3333-4444-555555555555", true)]
    public void NewPromptArrivalClearsOldResult(string aUri, bool aExpectedReopen) =>
        Assert.Equal(aExpectedReopen, StudioPresets.ShouldReopenLastRun(aUri));
}
