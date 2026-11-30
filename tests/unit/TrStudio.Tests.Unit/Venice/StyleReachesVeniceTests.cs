using System.Text.Json;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudioUI.Navigation;

namespace TrStudio.Tests.Unit.Venice;

/// <summary>
/// REQ-FN-135: proves the style words travel from the studio's params all the way into the body sent to
/// Venice's picture call, and that the run keeps the style's name so the result and Gallery can show it.
/// </summary>
public sealed class StyleReachesVeniceTests : IDisposable
{
    private const string GenerateAnswer = "{\"id\":\"g1\",\"images\":[\"{0}\"]}";
    private const string StyleWords = "black and white pencil sketch, heavy cross-hatching";

    private readonly VeniceTestKit objKit = new();

    /// <summary>The style chip's text, added by the studio, is inside the prompt Venice receives; without a style it is not.</summary>
    [Fact(DisplayName = "REQ-FN-135 StyleWordsReachVeniceImageRequest")]
    public async Task StyleWordsReachVeniceImageRequest()
    {
        var vModel = objKit.AddModel(GenerationTaskType.TextToImage, "test-image-model");
        objKit.Handler.Json("image/generate", GenerateAnswer.Replace("{0}", Convert.ToBase64String(VeniceTestKit.Png(32, 32))));
        var vText = new Dictionary<string, string?> { ["prompt"] = "a tea stall at dawn" };
        var vNone = new Dictionary<string, double>();
        var vFlags = new Dictionary<string, bool>();
        var vProvider = objKit.CreateProvider();

        await vProvider.SubmitAsync(VeniceTestKit.Job(vModel, StudioPresets.BuildParamsJson(vText, vNone, vFlags, StyleWords, "Pencil test")), CancellationToken.None);
        await vProvider.SubmitAsync(VeniceTestKit.Job(vModel, StudioPresets.BuildParamsJson(vText, vNone, vFlags, null, null)), CancellationToken.None);

        var vRequests = objKit.Handler.To("image/generate");
        Assert.Equal(2, vRequests.Count);
        using var vWith = JsonDocument.Parse(vRequests[0].Body!);
        using var vWithout = JsonDocument.Parse(vRequests[1].Body!);
        Assert.Contains(StyleWords, vWith.RootElement.GetProperty("prompt").GetString());
        Assert.StartsWith("a tea stall at dawn", vWith.RootElement.GetProperty("prompt").GetString());
        Assert.Equal("a tea stall at dawn", vWithout.RootElement.GetProperty("prompt").GetString());
    }

    /// <summary>The params keep the style's name, and it can be read back for the result card and the Gallery.</summary>
    [Fact(DisplayName = "REQ-FN-135 RunParamsNameTheStyle")]
    public void RunParamsNameTheStyle()
    {
        var vText = new Dictionary<string, string?> { ["prompt"] = "a boat" };
        var vOn = StudioPresets.BuildParamsJson(vText, new Dictionary<string, double>(), new Dictionary<string, bool>(), StyleWords, "Pencil test");
        var vOff = StudioPresets.BuildParamsJson(vText, new Dictionary<string, double>(), new Dictionary<string, bool>(), null, "Pencil test");

        Assert.Equal("Pencil test", StudioPresets.ReadStyleName(vOn));
        Assert.Null(StudioPresets.ReadStyleName(vOff));
        Assert.Null(StudioPresets.ReadStyleName(null));
        Assert.Null(StudioPresets.ReadStyleName("not json"));
    }

    /// <inheritdoc />
    public void Dispose() => objKit.Dispose();
}
