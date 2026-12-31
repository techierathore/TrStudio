using System.Text.Json.Nodes;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Providers;
using TrStudio.Models.Contracts;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>
/// Jarvis, 23 Dec 2026: the third paid try was refused because the shot's own values replaced the line that carried the first picture. These
/// tests build the real job the app sends to the rented computer for an H3 shot, through the same code the app runs, and check every field
/// the rented computer's MiniMax H3 workflow needs (ComfyUI's comfy_extras/nodes_minimax_h3.py and its "Image to Video (MiniMax H3)" blueprint).
/// Nothing is rented or sent.
/// </summary>
public sealed class CartoonRentedJobTests
{
    // The four people of the test library test-owner-run, as their cards say (Character.Description).
    private static readonly Dictionary<string, CartoonPerson> cCast = new(StringComparer.OrdinalIgnoreCase)
    {
        ["papa"] = new("papa", "a bald father of forty with black rectangular glasses and light stubble, in a blue shirt and blue jeans", "papa.png", null),
        ["avik"] = new("avik", "a small three-year-old boy with short dark wavy hair, in a dark grey fleece jacket with bright green zips and blue jeans", "avik.png", null),
        ["dadi"] = new("dadi", "a grandmother of sixty-five with grey hair pulled back, in a maroon flower-print saree over a grey blouse", "dadi.png", null),
        ["nakul"] = new("nakul", "a tall slim fifteen-year-old boy with deep brown skin, short black hair and black glasses, a plain forehead, in a plain black T-shirt", "nakul.png", null)
    };

    /// <summary>~/FamilyCartoon/reel-06/story.json when this Mac has it, else the copy kept beside this test.</summary>
    private static string StoryPath()
    {
        var vHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "FamilyCartoon", "reel-06", "story.json");
        if (File.Exists(vHome))
        {
            return vHome;
        }

        var vFolder = new DirectoryInfo(AppContext.BaseDirectory);
        while (vFolder is not null && !File.Exists(Path.Combine(vFolder.FullName, "Cartoons", "reel-06-story.json")))
        {
            vFolder = vFolder.Parent;
        }

        return vFolder is null
            ? Path.Combine(AppContext.BaseDirectory, "reel-06-story.json")
            : Path.Combine(vFolder.FullName, "Cartoons", "reel-06-story.json");
    }

    private static JsonObject H3(JsonObject aGraph)
        => aGraph.Single(aPair => (string)aPair.Value!["class_type"]! == "MiniMaxH3ImageToVideo").Value!["inputs"]!.AsObject();

    private static JsonObject Node(JsonObject aGraph, string aType)
        => aGraph.Single(aPair => (string)aPair.Value!["class_type"]! == aType).Value!["inputs"]!.AsObject();

    [Fact(DisplayName = "REQ-UI-206 the real H3 job of reel 06's first speaking scene carries the picture, the line, the voice, the length and the size")]
    public void Reel06FirstSpeakingScene()
    {
        var vRead = CartoonStoryReader.Read(File.ReadAllText(StoryPath()), "story.json");
        var vStory = Assert.IsType<CartoonStory>(vRead.Story);
        var vScene = vStory.Scenes.First(aScene => aScene.Lines.Count > 0);
        var vLine = vScene.Lines[0];
        var vServer = new ComfyServerContext(Guid.NewGuid(), "RunPod RTX PRO 6000", "https://pod-8188.proxy.runpod.net", string.Empty, string.Empty, "password", "pod1");
        var vPicture = Guid.NewGuid();
        // The line's approved voice is about 2.6 seconds long.
        var vVoiceSeconds = new[] { 2.6 };

        // The same three steps the app runs: Cartoon reels' shot, the rented clip's run, the run service's job.
        var (vRequest, vShot) = CartoonMaker.RentedJob(vStory, vScene, vVoiceSeconds, [], cCast, true, vServer.ServerId, vPicture);
        var vRun = RentedClips.Workflow(vRequest, vShot, vServer);
        var (vPlan, vParams) = ComfyTestRunService.Prepare(new ComfyParamMapper(new ComfyWorkflowParser()), vRun);

        // Picture: the job names the first picture, so it is uploaded, and the graph's LoadImage gets the uploaded name and feeds first_frame.
        var vSpec = Assert.Single(vPlan.PictureSpecs);
        Assert.True(vSpec.Required);
        Assert.Equal(RentedVideoGraph.FirstPictureKey, vSpec.NodeInput);
        Assert.Equal(vPicture, ComfyParamApplier.PictureId(vSpec, ComfyParamApplier.ParseParams(vParams)));
        var vGraph = ComfyParamApplier.BuildGraph(new ComfyGraphBuilder(), vRun.WorkflowJson, vPlan.Specs, vParams,
            new Dictionary<string, string> { [vSpec.Key] = "trstudio-first-uploaded.png" }, vPlan.Seed);
        Assert.Equal("LoadImage", (string)vGraph["40"]!["class_type"]!);
        Assert.Equal("trstudio-first-uploaded.png", (string)vGraph["40"]!["inputs"]!["image"]!);
        var vH3 = H3(vGraph);
        Assert.Equal("40", (string)vH3["first_frame"]![0]!);

        // Line: the words, exactly once, in the story's language.
        var vPrompt = (string)vH3["prompt"]!;
        Assert.StartsWith("<Picture 1> ", vPrompt, StringComparison.Ordinal);
        Assert.Equal(1, CountOf(vPrompt, "“" + vLine.Words + "”"));
        Assert.Contains("in Hindi, exactly:", vPrompt, StringComparison.Ordinal);

        // Voice: H3 takes no voice sample, so the speaker is described by the age and sex on the card.
        Assert.Contains("papa (a bald father of forty with black rectangular glasses and light stubble) says once", vPrompt, StringComparison.OrdinalIgnoreCase);
        // The child who only listens (named in the copy beside this test; the owner's own story on his Mac names him otherwise).
        Assert.Matches(@"(?i)\b\w+ only listens and keeps the mouth closed", vPrompt);

        // Length: on H3's 17 × k + 5 grid, long enough for the voice and a second of room, at most ten seconds.
        var vLength = (int)vH3["length"]!;
        Assert.Equal(5, vLength % 17);
        Assert.True(vLength >= (vVoiceSeconds.Sum() + CartoonPrompt.RoomSeconds) * 24, $"{vLength} frames do not hold the voice");
        Assert.InRange(vLength, RentedVideoGraph.H3ShortestFrames, RentedVideoGraph.H3MostFrames);

        // Size: upright 576 × 1024, both on the node's step of 32.
        Assert.Equal((576, 1024), ((int)vH3["width"]!, (int)vH3["height"]!));
        Assert.Equal((0, 0), ((int)vH3["width"]! % 32, (int)vH3["height"]! % 32));

        // Every input the H3 node requires is there, and every link points at a node of the graph.
        foreach (var vNeeded in new[] { "clip", "vae", "prompt", "width", "height", "length" })
        {
            Assert.True(vH3.ContainsKey(vNeeded), $"the H3 node has no {vNeeded}");
        }

        foreach (var (vId, vNode) in vGraph)
        {
            foreach (var (vInput, vValue) in vNode!["inputs"]!.AsObject())
            {
                if (vValue is JsonArray { Count: 2 } vLink && vLink[0] is JsonValue vTarget && vTarget.TryGetValue<string>(out var vTargetId))
                {
                    Assert.True(vGraph.ContainsKey(vTargetId), $"node {vId}'s {vInput} points at node {vTargetId}, which is not there");
                }
            }
        }

        // The files the graph loads are the files Install video models puts on the rented computer.
        Assert.Equal(RentedVideoModels.H3Model.FileName, (string)Node(vGraph, "UNETLoader")["unet_name"]!);
        Assert.Equal(RentedVideoModels.H3Text.FileName, (string)Node(vGraph, "CLIPLoader")["clip_name"]!);
        Assert.Equal("minimax", (string)Node(vGraph, "CLIPLoader")["type"]!);
        var vVaes = vGraph.Where(aPair => (string)aPair.Value!["class_type"]! == "VAELoader").Select(aPair => (string)aPair.Value!["inputs"]!["vae_name"]!).ToList();
        Assert.Equal(new[] { RentedVideoModels.H3Video.FileName, RentedVideoModels.H3Audio.FileName }, vVaes);
        Assert.Equal("minimax_h3_video_vae_fp16.safetensors", RentedVideoModels.H3Video.FileName);
        Assert.Equal(24.0, (double)Node(vGraph, "CreateVideo")["fps"]!);
        Assert.Equal("res_multistep", (string)Node(vGraph, "KSamplerSelect")["sampler_name"]!);

        // The job names the rented computer, so a run re-attached after a restart is asked there and not on this Mac.
        Assert.Equal(vServer.ServerId, ComfyUiProvider.ReadServerId(vParams));
        // The clip's own values are kept beside the plan's.
        var vJob = ComfyParamApplier.ParseParams(vParams);
        Assert.Equal(vRequest.SpokenLine, (string)vJob["spokenLine"]!);
        Assert.Equal(Math.Round(vLength / 24.0, 1), (double)vJob["durationSeconds"]!);
        Assert.Equal("9:16", (string)vJob["aspectRatio"]!);
    }

    [Fact(DisplayName = "REQ-UI-206 a value of the clip never replaces the plan's picture or seed, and a clip value named node.input is left out")]
    public void ClipValuesCannotReplaceThePlan()
    {
        var vJob = JsonNode.Parse(ComfyTestRunService.JobParams("""{"40.image":"A","seed":7}""", """{"40.image":"B","seed":9,"14.length":1,"prompt":"p"}"""))!.AsObject();

        Assert.Equal("A", (string)vJob["40.image"]!);
        Assert.Equal(7, (int)vJob["seed"]!);
        Assert.False(vJob.ContainsKey("14.length"));
        Assert.Equal("p", (string)vJob["prompt"]!);
    }

    [Theory(DisplayName = "REQ-UI-206 a shot's length is on MiniMax H3's grid of 17 x k + 5 frames, between 56 and 243")]
    [InlineData(1.0, 56)]
    [InlineData(2.0, 56)]
    [InlineData(3.6, 90)]
    [InlineData(10.0, 243)]
    [InlineData(20.0, 243)]
    public void LengthOnTheGrid(double aSeconds, int aFrames)
    {
        Assert.Equal(aFrames, RentedVideoGraph.H3Frames(aSeconds));
        Assert.Equal(5, RentedVideoGraph.H3Frames(aSeconds) % 17);
    }

    [Fact(DisplayName = "REQ-UI-206 Video Studio's rented H3 clip also names the rented computer in its job")]
    public void VideoStudioClipNamesItsComputer()
    {
        var vServer = new ComfyServerContext(Guid.NewGuid(), "RunPod", "https://pod-8188.proxy.runpod.net", string.Empty, string.Empty, "password", "pod1");
        var vRun = RentedClips.Workflow(new RentedVideoRequest(vServer.ServerId, "h3", "A woman waves.", "Hello."), null, vServer);
        var (_, vParams) = ComfyTestRunService.Prepare(new ComfyParamMapper(new ComfyWorkflowParser()), vRun);

        Assert.Equal(vServer.ServerId, ComfyUiProvider.ReadServerId(vParams));
        Assert.Equal(RentedVideoGraph.H3MostFrames, (int)H3(JsonNode.Parse(vRun.WorkflowJson)!.AsObject())["length"]!);
    }

    private static int CountOf(string aText, string aPart)
    {
        var vCount = 0;
        for (var vAt = aText.IndexOf(aPart, StringComparison.Ordinal); vAt >= 0; vAt = aText.IndexOf(aPart, vAt + aPart.Length, StringComparison.Ordinal))
        {
            vCount++;
        }

        return vCount;
    }
}
