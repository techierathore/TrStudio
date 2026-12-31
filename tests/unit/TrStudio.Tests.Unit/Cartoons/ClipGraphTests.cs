using System.Text.Json.Nodes;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Film.Clips;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>The one ComfyUI workflow behind every shot, and the plain line when ComfyUI misses something.</summary>
public sealed class ClipGraphTests
{
    private static ClipRequest Shot(double aSeconds) => new("The woman looks round.", ["tara.png", "room.png"], [], 480, 864, (int)(aSeconds * 24), 42, "clip.mp4")
    {
        Opening = "She sits.", Closing = "Now she looks right.", Settling = "Now she looks back.", Motion = "She turns her head."
    };

    private static JsonObject Graph(ClipRequest aShot, params (string?, string, double)[] aTurns)
        => JsonNode.Parse(ClipGraph.Write(aShot, new ClipInputs(["tara.png", "room.png"], "room.png", aTurns)))!.AsObject();

    private static List<JsonNode> Of(JsonObject aGraph, string aType)
        => aGraph.Where(aNode => aNode.Value!["class_type"]!.ToString() == aType).Select(aNode => aNode.Value!["inputs"]!).ToList();

    [Theory(DisplayName = "REQ-FN-179 ASilentShotIsAChainOfShortMovementsWithDifferentEnds")]
    [InlineData(2.5)]
    [InlineData(5)]
    [InlineData(10)]
    public void ASilentShotIsAChainOfShortMovementsWithDifferentEnds(double aSeconds)
    {
        var vGraph = Graph(Shot(aSeconds));
        var vParts = Of(vGraph, "EmptyLTXVLatentVideo").Select(aNode => aNode["length"]!.GetValue<int>()).ToList();
        Assert.All(vParts, aLength => Assert.True(aLength <= 65 && aLength % 8 == 1));
        var vFrames = vParts.Sum(aLength => aLength - 1) + 1;
        Assert.InRange(vFrames, aSeconds * 24, (aSeconds * 24) + 9);
        for (var vPart = 0; vPart < vParts.Count; vPart++)
        {
            Assert.NotEqual(vGraph[$"silent-part{vPart}-first-in"]!["inputs"]!["image"]!.ToJsonString(), vGraph[$"silent-part{vPart}-last-in"]!["inputs"]!["image"]!.ToJsonString());
        }

        Assert.Empty(Of(vGraph, ClipGraph.SpeakNode));
        AssertLinksHold(vGraph);
    }

    [Fact(DisplayName = "REQ-FN-179 ALineIsSpokenInTheDirectedPictureWithItsOwnSound")]
    public void ALineIsSpokenInTheDirectedPictureWithItsOwnSound()
    {
        var vGraph = Graph(Shot(5), ("tara.png", "line.wav", 3));
        Assert.Equal("opening", Of(vGraph, ClipGraph.AvatarNode).Single()["image"]![0]!.ToString());
        Assert.Equal("line.wav", Of(vGraph, "LoadAudio").Single()["audio"]!.ToString());
        Assert.Equal("line0", vGraph["clip"]!["inputs"]!["audio"]![0]!.ToString());
        Assert.Equal(25, vGraph["clip"]!["inputs"]!["fps"]!.GetValue<double>());
        AssertLinksHold(vGraph);
    }

    [Fact(DisplayName = "REQ-FN-179 SeveralSpeakersEachTalkInTheirOwnPictureAndAnUnseenVoiceKeepsLipsStill")]
    public void SeveralSpeakersEachTalkInTheirOwnPictureAndAnUnseenVoiceKeepsLipsStill()
    {
        var vGraph = Graph(Shot(5) with { People = 2 }, ("tara.png", "a.wav", 2), ("ravi.png", "b.wav", 2), ("tara.png", "c.wav", 2), (null, "d.wav", 2));
        Assert.Equal(2, Of(vGraph, ClipGraph.AvatarNode).Count);
        Assert.Equal(3, Of(vGraph, ClipGraph.SpeakNode).Count);
        Assert.Equal(3, Of(vGraph, "AudioConcat").Count);
        AssertLinksHold(vGraph);
    }

    [Fact(DisplayName = "REQ-FN-179 APlainLineSaysWhatComfyUiMisses")]
    public void APlainLineSaysWhatComfyUiMisses()
    {
        static JsonObject Files(string aInput, params string[] aFiles) => new()
        {
            ["input"] = new JsonObject { ["required"] = new JsonObject { [aInput] = new JsonArray(new JsonArray(aFiles.Select(aFile => (JsonNode)aFile).ToArray())) } }
        };
        Assert.Contains(FilmPictures.Klein, FilmClips.Missing(new JsonObject()));
        var vNodes = new JsonObject
        {
            ["UNETLoader"] = Files("unet_name", FilmPictures.Klein), ["CLIPLoader"] = Files("clip_name", FilmPictures.Encoder, ClipGraph.MoverText),
            ["VAELoader"] = Files("vae_name", FilmPictures.Vae), ["CheckpointLoaderSimple"] = Files("ckpt_name", ClipGraph.Mover)
        };
        Assert.Contains(FilmClips.TalkingNodeAddress, FilmClips.Missing(vNodes));
        vNodes[ClipGraph.AvatarNode] = new JsonObject();
        vNodes[ClipGraph.SpeakNode] = new JsonObject();
        Assert.Null(FilmClips.Missing(vNodes));
    }

    [Fact(DisplayName = "REQ-FN-179 OnlyAThingThePersonWearsIsLeftToThePersonsSheet")]
    public void OnlyAThingThePersonWearsIsLeftToThePersonsSheet()
    {
        Assert.True(FilmPlanner.IsWorn("prop_red_glasses", "a potter with big red round glasses on her head"));
        Assert.False(FilmPlanner.IsWorn("prop_clay_pot", "a potter with big red round glasses on her head"));
        Assert.Equal("Tara is 42 years old. ", FilmPlanner.Age("Tara", "a cheerful 42-year-old Indian woman"));
        Assert.Empty(FilmPlanner.Age("Tara", "a potter"));
    }

    [Fact(DisplayName = "REQ-FN-158 WhoSpeaksFacesTheCamera")]
    public void WhoSpeaksFacesTheCamera()
    {
        var vText = FilmPlanner.FacingCamera("Medium shot. Tara sits behind the blue table facing the camera, her head tipped down toward the right side of the picture, both hands flat on the tabletop. " +
            "Her eyes are lowered to the pot and her look is mildly amused, with her lips closed. Her eyes are bare.");
        Assert.DoesNotContain("tipped", vText);
        Assert.DoesNotContain("lowered", vText);
        Assert.Contains("both hands flat", vText);
        Assert.Contains("her look is mildly amused", vText);
        Assert.Contains("Her eyes are bare.", vText);
        Assert.EndsWith("the eyes look into the lens.", vText);
        Assert.EndsWith("the eyes look a little past it.", FilmPlanner.FacingCamera("Close-up. Sunil sits.", true));
    }

    [Fact(DisplayName = "REQ-FN-184 AMovementThatSlidesAwayAndComesBackIsBroken")]
    public void AMovementThatSlidesAwayAndComesBackIsBroken()
    {
        static byte[] Frame(int aLevel)
        {
            using var vImage = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.L8>(8, 8, new SixLabors.ImageSharp.PixelFormats.L8((byte)aLevel));
            using var vStream = new MemoryStream();
            SixLabors.ImageSharp.ImageExtensions.SaveAsPng(vImage, vStream);
            return vStream.ToArray();
        }

        Assert.True(ClipWatch.Score([.. Enumerable.Range(0, 9).Select(aAt => Frame(100 + (aAt * 3)))], [8]) <= ClipWatch.Limit);
        Assert.True(ClipWatch.Score([.. new[] { 100, 112, 124, 136, 148, 136, 124, 112, 104 }.Select(Frame)], [8]) > ClipWatch.Limit);
        Assert.True(ClipWatch.Score([.. new[] { 100, 100, 100, 100, 130, 130, 130, 130, 130 }.Select(Frame)], [8]) > ClipWatch.Limit);
    }

    private static void AssertLinksHold(JsonObject aGraph)
        => Assert.All(aGraph.SelectMany(aNode => aNode.Value!["inputs"]!.AsObject()).Where(aInput => aInput.Value is JsonArray), aInput => Assert.True(aGraph.ContainsKey(aInput.Value![0]!.ToString())));
}
