using TrStudio.Engine.Domain.Venice;
using TrStudio.Models.Entities;

namespace TrStudio.Tests.Unit.Venice;

/// <summary>
/// REQ-FN-139: Venice's docs list no watermark switch for /image/edit, /image/multi-edit or /image/upscale
/// (their schemas refuse unknown fields), so those bodies must not carry hide_watermark; only /image/generate does (REQ-FN-130).
/// </summary>
public class VeniceWatermarkBodyTests
{
    /// <summary>REQ-FN-139: edit, multi-edit and upscale bodies carry no hide_watermark field.</summary>
    [Fact(DisplayName = "REQ-FN-139 EditAndUpscaleBodiesCarryNoWatermarkField")]
    public void EditAndUpscaleBodiesCarryNoWatermarkField()
    {
        var vModel = new RegistryModel { ProviderModelId = "firered-image-edit" };
        var vParams = new VeniceJobParams { Prompt = "make it blue", Scale = 2 };

        var (vEdit, vMultiFlag) = VeniceRequestBuilder.ImageToImage(vModel, vParams, true, new[] { "data:image/png;base64,AA==" });
        var (vMulti, vMultiFlag2) = VeniceRequestBuilder.ImageToImage(vModel, vParams, true, new[] { "data:image/png;base64,AA==", "data:image/png;base64,BB==" });
        var vUpscale = VeniceRequestBuilder.Upscale(vParams, "AA==");

        Assert.False(vMultiFlag);
        Assert.True(vMultiFlag2);
        Assert.False(vEdit.ContainsKey("hide_watermark"));
        Assert.False(vMulti.ContainsKey("hide_watermark"));
        Assert.False(vUpscale.ContainsKey("hide_watermark"));
        Assert.True(VeniceRequestBuilder.TextToImage(vModel, vParams, 1, true, Array.Empty<string>())["hide_watermark"]!.GetValue<bool>());
    }
}
