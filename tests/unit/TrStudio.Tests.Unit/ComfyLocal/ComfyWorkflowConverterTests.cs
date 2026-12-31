using System.Text.Json.Nodes;
using TrStudio.Engine.Domain.Comfy;

namespace TrStudio.Tests.Unit.ComfyLocal;

/// <summary>
/// The UI-format to API-format converter, run on ComfyUI's own templates and the owner's saved workflow. The expected graphs
/// are the hand-written ones the night run sent to a real ComfyUI (comfy_run.py), so a pass here means the converter writes
/// the graph that is known to run.
/// </summary>
public class ComfyWorkflowConverterTests
{
    private readonly ComfyWorkflowConverter objConverter = new();

    private ComfyConversion Convert(string aFixture, bool aRevive = false)
        => objConverter.Convert(ComfyFixtures.Text(aFixture), ComfyFixtures.Catalog(), new ComfyConvertOptions { ReviveBypassedLoaders = aRevive });

    private static void AssertSame(List<string> aExpected, List<string> aActual)
        => Assert.True(aExpected.SequenceEqual(aActual), "expected:\n" + string.Join("\n", aExpected) + "\nactual:\n" + string.Join("\n", aActual));

    [Fact]
    public void DetectsTheFormat()
    {
        Assert.Equal("ui", ComfyWorkflowConverter.DetectFormat(ComfyFixtures.Text("flux3-saved.json")));
        Assert.Equal("api", ComfyWorkflowConverter.DetectFormat(ComfyFixtures.Text("expected_wan.json")));
        Assert.Equal("unknown", ComfyWorkflowConverter.DetectFormat("not json"));
        Assert.Equal("unknown", ComfyWorkflowConverter.DetectFormat("[1,2]"));
    }

    [Fact]
    public void AnApiGraphComesBackUnchanged()
    {
        var vText = ComfyFixtures.Text("expected_k4t2i.json");
        var vResult = objConverter.Convert(vText, null);

        Assert.True(vResult.Ok);
        Assert.Equal("api", vResult.Format);
        Assert.Equal(vText, vResult.ApiJson);
    }

    [Fact]
    public void TextToImageTemplate_MatchesTheGraphThatRan()
    {
        var vResult = Convert("image_flux2_klein_text_to_image.json");

        Assert.True(vResult.Ok, vResult.Error);
        var vGraph = JsonNode.Parse(vResult.ApiJson)!.AsObject();
        AssertSame(ComfyFixtures.Signatures(ComfyFixtures.Json("expected_k4t2i.json")), ComfyFixtures.Signatures(vGraph));

        // The bypassed second variant (distilled) and the note are gone; the inner nodes carry the instance prefix.
        Assert.DoesNotContain(vGraph, aPair => aPair.Key.StartsWith("77:", StringComparison.Ordinal));
        Assert.DoesNotContain(vGraph, aPair => aPair.Value!["class_type"]!.ToString() == "MarkdownNote");
        Assert.Equal("flux-2-klein-base-4b.safetensors", vGraph["75:70"]!["inputs"]!["unet_name"]!.ToString());
        Assert.Equal("qwen_3_4b.safetensors", vGraph["75:71"]!["inputs"]!["clip_name"]!.ToString());
        Assert.Equal("flux2", vGraph["75:71"]!["inputs"]!["type"]!.ToString());
        // The prompt box on the page feeds the inner text encoder.
        Assert.Equal("76", vGraph["75:74"]!["inputs"]!["text"]![0]!.ToString());
        Assert.StartsWith("A hedgehog", vGraph["76"]!["inputs"]!["value"]!.ToString());
        // The re-roll word after the seed is skipped, not read as the next value.
        Assert.Equal(0, vGraph["75:73"]!["inputs"]!["noise_seed"]!.GetValue<int>());
        Assert.Equal(20, vGraph["75:62"]!["inputs"]!["steps"]!.GetValue<int>());
    }

    [Fact]
    public void ImageEditTemplate_MatchesTheGraphThatRan()
    {
        var vResult = Convert("image_flux2_klein_image_edit_4b_base.json");

        Assert.True(vResult.Ok, vResult.Error);
        var vGraph = JsonNode.Parse(vResult.ApiJson)!.AsObject();
        AssertSame(ComfyFixtures.Signatures(ComfyFixtures.Json("expected_k4edit.json"), "unet_name", "vae_name", "width", "height"), ComfyFixtures.Signatures(vGraph, "unet_name", "vae_name", "width", "height"));

        // Only the picture that feeds the live variant stays; the one for the bypassed variant is pruned.
        Assert.Equal(1, vGraph.Count(aPair => aPair.Value!["class_type"]!.ToString() == "LoadImage"));
        Assert.Equal("robed_women.png", vGraph["76"]!["inputs"]!["image"]!.ToString());
    }

    [Fact]
    public void VideoTemplate_MatchesTheGraphThatRan_WhenThePictureIsSwitchedOn()
    {
        var vResult = Convert("video_wan2_2_5B_ti2v.json", aRevive: true);

        Assert.True(vResult.Ok, vResult.Error);
        var vGraph = JsonNode.Parse(vResult.ApiJson)!.AsObject();
        AssertSame(ComfyFixtures.Signatures(ComfyFixtures.Json("expected_wan.json"), "sampler_name"), ComfyFixtures.Signatures(vGraph, "sampler_name"));
        Assert.Equal("uni_pc", vGraph["3"]!["inputs"]!["sampler_name"]!.ToString());
        Assert.Equal("umt5_xxl_fp8_e4m3fn_scaled.safetensors", vGraph["38"]!["inputs"]!["clip_name"]!.ToString());
        Assert.Equal(121, vGraph["55"]!["inputs"]!["length"]!.GetValue<int>());
        Assert.Equal(898471028164125L, vGraph["3"]!["inputs"]!["seed"]!.GetValue<long>());
        // A save step with a nested choice: format auto, and the codec under it.
        Assert.Equal("auto", vGraph["58"]!["inputs"]!["format"]!.ToString());
        Assert.Equal("auto", vGraph["58"]!["inputs"]!["format.codec"]!.ToString());
        Assert.Equal("video/ComfyUI", vGraph["58"]!["inputs"]!["filename_prefix"]!.ToString());
    }

    [Fact]
    public void VideoTemplate_LeavesThePictureOut_WhenItStaysBypassed()
    {
        var vResult = Convert("video_wan2_2_5B_ti2v.json");

        Assert.True(vResult.Ok, vResult.Error);
        var vGraph = JsonNode.Parse(vResult.ApiJson)!.AsObject();
        Assert.DoesNotContain(vGraph, aPair => aPair.Value!["class_type"]!.ToString() == "LoadImage");
        Assert.Null(vGraph["55"]!["inputs"]!["start_image"]);
    }

    [Fact]
    public void SavedWorkflow_InlinesTheSubgraphWithTheValuesTypedOnTheInstance()
    {
        var vResult = Convert("flux3-saved.json");

        Assert.True(vResult.Ok, vResult.Error);
        var vGraph = JsonNode.Parse(vResult.ApiJson)!.AsObject();

        // Values typed on the subgraph instance win over the inner node's own.
        var vSampler = vGraph["18:7"]!["inputs"]!.AsObject();
        Assert.Equal(605452029419059L, vSampler["seed"]!.GetValue<long>());
        Assert.Equal(16, vSampler["steps"]!.GetValue<int>());
        Assert.Equal("euler", vSampler["sampler_name"]!.ToString());
        Assert.Equal("simple", vSampler["scheduler"]!.ToString());
        Assert.Equal("flux3-image-klein-bf16.safetensors", vGraph["18:1"]!["inputs"]!["unet_name"]!.ToString());
        Assert.Equal("qwen3vl_4b_bf16.safetensors", vGraph["18:2"]!["inputs"]!["clip_name"]!.ToString());

        // The size comes from the resolution box outside the subgraph, through the instance's wires.
        Assert.Equal("19", vGraph["18:6"]!["inputs"]!["width"]![0]!.ToString());
        Assert.Equal(1, vGraph["18:6"]!["inputs"]!["height"]![1]!.GetValue<int>());

        // The prompt box inside the subgraph gets the text typed on the instance; the output goes to the save step.
        Assert.StartsWith("A cinematic, Dutch angle", vGraph["18:17"]!["inputs"]!["value"]!.ToString());
        Assert.Equal("18:8", vGraph["9"]!["inputs"]!["images"]![0]!.ToString());

        // The layout-prompt preview chain that does not feed the picture is left out.
        Assert.DoesNotContain(vGraph, aPair => aPair.Value!["class_type"]!.ToString() is "CreateBoundingBoxes" or "Flux3LayoutPrompt");

        // A text generator with a choice that opens more settings keeps them under the choice's name.
        var vGenerate = vGraph["18:11"]!["inputs"]!.AsObject();
        Assert.Equal(3584, vGenerate["max_length"]!.GetValue<int>());
        Assert.Equal("on", vGenerate["sampling_mode"]!.ToString());
        Assert.Equal(0.95, vGenerate["sampling_mode.top_p"]!.GetValue<double>());
        Assert.Equal("off", vGenerate["mtp"]!.ToString());
    }

    [Fact]
    public void WithoutComfyUi_TheSavedNamesAreUsedAndAnUnnamedNodeIsReported()
    {
        var vResult = objConverter.Convert(ComfyFixtures.Text("flux3-saved.json"), null);

        Assert.True(vResult.Ok, vResult.Error);
        var vGraph = JsonNode.Parse(vResult.ApiJson)!.AsObject();
        Assert.Equal("euler", vGraph["18:7"]!["inputs"]!["sampler_name"]!.ToString());
        Assert.Equal(605452029419059L, vGraph["18:7"]!["inputs"]!["seed"]!.GetValue<long>());
    }

    [Fact]
    public void AMutedNodeIsDropped_AndABypassedNodePassesItsInputOn()
    {
        const string Workflow = """
        {"nodes":[
          {"id":1,"type":"LoadImage","mode":0,"inputs":[],"outputs":[{"name":"IMAGE","type":"IMAGE","links":[1]}],"widgets_values":["a.png","image"]},
          {"id":2,"type":"ImageScaleToTotalPixels","mode":4,"inputs":[{"name":"image","type":"IMAGE","link":1}],"outputs":[{"name":"IMAGE","type":"IMAGE","links":[2]}],"widgets_values":["nearest-exact",1,1]},
          {"id":3,"type":"Reroute","mode":0,"inputs":[{"name":"","type":"*","link":2}],"outputs":[{"name":"","type":"IMAGE","links":[3]}]},
          {"id":4,"type":"SaveImage","mode":0,"inputs":[{"name":"images","type":"IMAGE","link":3}],"outputs":[],"widgets_values":["x"]},
          {"id":5,"type":"SaveImage","mode":2,"inputs":[{"name":"images","type":"IMAGE","link":null}],"outputs":[],"widgets_values":["y"]},
          {"id":6,"type":"Note","mode":0,"inputs":[],"outputs":[],"widgets_values":["hello"]}
        ],"links":[[1,1,0,2,0,"IMAGE"],[2,2,0,3,0,"IMAGE"],[3,3,0,4,0,"IMAGE"]]}
        """;

        var vResult = objConverter.Convert(Workflow, ComfyFixtures.Catalog());

        Assert.True(vResult.Ok, vResult.Error);
        var vGraph = JsonNode.Parse(vResult.ApiJson)!.AsObject();
        Assert.Equal(new[] { "1", "4" }, vGraph.Select(aPair => aPair.Key).OrderBy(aKey => aKey).ToArray());
        Assert.Equal("1", vGraph["4"]!["inputs"]!["images"]![0]!.ToString());
    }

    [Fact]
    public void AFrontendPrimitiveNodeBecomesTheValueInEachTarget()
    {
        const string Workflow = """
        {"nodes":[
          {"id":1,"type":"PrimitiveNode","mode":0,"inputs":[],"outputs":[{"name":"INT","type":"INT","links":[1,2]}],"widgets_values":[704,"fixed"]},
          {"id":2,"type":"EmptyFlux2LatentImage","mode":0,"inputs":[{"name":"width","type":"INT","widget":{"name":"width"},"link":1},{"name":"height","type":"INT","widget":{"name":"height"},"link":2}],"outputs":[{"name":"LATENT","type":"LATENT","links":[3]}],"widgets_values":[1,1,1]},
          {"id":3,"type":"VAEDecode","mode":0,"inputs":[{"name":"samples","type":"LATENT","link":3},{"name":"vae","type":"VAE","link":null}],"outputs":[{"name":"IMAGE","type":"IMAGE","links":[4]}]},
          {"id":4,"type":"SaveImage","mode":0,"inputs":[{"name":"images","type":"IMAGE","link":4}],"outputs":[],"widgets_values":["x"]}
        ],"links":[[1,1,0,2,0,"INT"],[2,1,0,2,1,"INT"],[3,2,0,3,0,"LATENT"],[4,3,0,4,0,"IMAGE"]]}
        """;

        var vResult = objConverter.Convert(Workflow, ComfyFixtures.Catalog());

        var vGraph = JsonNode.Parse(vResult.ApiJson)!.AsObject();
        Assert.Equal(704, vGraph["2"]!["inputs"]!["width"]!.GetValue<int>());
        Assert.Equal(704, vGraph["2"]!["inputs"]!["height"]!.GetValue<int>());
        Assert.DoesNotContain(vGraph, aPair => aPair.Value!["class_type"]!.ToString() == "PrimitiveNode");
    }

    [Fact]
    public void AWorkflowWithNothingToSaveIsRefusedInPlainWords()
    {
        var vResult = objConverter.Convert("{\"nodes\":[{\"id\":1,\"type\":\"Note\",\"mode\":0}],\"links\":[]}", ComfyFixtures.Catalog());

        Assert.False(vResult.Ok);
        Assert.Contains("nothing to run", vResult.Error);
    }
}
