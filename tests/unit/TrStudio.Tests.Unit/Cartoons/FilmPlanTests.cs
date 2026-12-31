using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Picture = SixLabors.ImageSharp.Image;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Film;
using TrStudio.Models.Contracts;

namespace TrStudio.Tests.Unit.Cartoons;

public sealed class FilmPlanTests
{
    [Fact(DisplayName = "REQ-FN-183 Keep the visual style out of the clay pot and spoken line")]
    public void PreserveMaterialsAndSpeech()
    {
        const string cLine = "I made a clay cartoon.";
        var vScene = new CartoonScene
        {
            People = ["Ami"], Lines = [new("Ami", cLine)],
            Action = "Handmade clay cartoon. She turns a clay pot.", Place = "Stop-motion workshop."
        };
        var vPrompt = CartoonPrompt.Write(vScene, new Dictionary<string, CartoonPerson>
            { ["Ami"] = new("Ami", "Sculpted in brown clay, green apron", null, null) },
            "English", [], FilmLook.Direction(false), false);
        Assert.Contains(cLine, vPrompt);
        var vVisual = vPrompt.Split("Audio:")[0];
        Assert.Contains("clay pot", vVisual);
        Assert.Contains("green apron", vVisual);
        Assert.DoesNotMatch("(?i)cartoon|sculpted|stop-motion", vVisual);
    }

    [Fact(DisplayName = "REQ-FN-183 Prop views contain no wearer or later action")]
    public void OneProduct()
    {
        var vSubject = new FilmSubject { Name = "prop_glasses", Description = "Red round frames, worn on her head in shots 1 to 11 and lowered in shot 12." };
        var vProduct = FilmLook.Product(vSubject);
        Assert.Equal("Red round frames", vProduct.Description);
        var vFront = FilmPictures.Views(vProduct)[0];
        var vGraph = JsonNode.Parse(FilmPictures.Graph(vProduct, vFront, null))!;
        Assert.DoesNotContain("her head", vGraph["74"]!["inputs"]!["text"]!.ToString());
        var vPerson = vSubject with { Name = "character_ami" };
        Assert.Same(vPerson, FilmLook.Product(vPerson));
    }

    private static FilmSequence Sequence(string aLayout, params string[] aNames) => new(aNames, aLayout, "Left hand holds the key.",
        "Listening", "Linen coat", "Only one key", [new(5, "35 mm", "Hand-held", "Eye level", "Turns.", "")],
        "Rain", "Mirrored hand", "Use the left hand.");

    [Fact(DisplayName = "REQ-FN-184 BindActualPicturesInMentionOrder")]
    public void BindPictures()
    {
        var vA = new FilmSheet("character_ali", [], [1, 3, 5]);
        var vB = new FilmSheet("prop_key", [], [2, 4, 6]);
        var vSequence = Sequence("Door left.");
        var vJob = FilmPrompt.Bind("prop_key, character_ali. prop_key!", [vA, vB], vSequence);
        Assert.Equal(new[] { "prop_key", "character_ali" }, vJob.Images.Select(aImage => aImage.Name));
        Assert.Same(vB.Png, vJob.Images[0].Png);
        Assert.Same(vA.Png, vJob.Images[1].Png);
        var vSwap = FilmPrompt.Bind("character_ali prop_key", [vA, vB], vSequence);
        Assert.Same(vA.Png, vSwap.Images[0].Png);
        Assert.Throws<InvalidDataException>(() => FilmPrompt.Bind("prop_keyring", [vA, vB], vSequence));
        Assert.Throws<InvalidDataException>(() => FilmPrompt.Bind("prop_key", [vB, vB], vSequence));
        Assert.Throws<InvalidDataException>(() => FilmPrompt.Bind("prop_key location_house", [vB], vSequence));
        Assert.Throws<InvalidDataException>(() => FilmPrompt.Bind("prop_key", [vB with { Png = [] }], vSequence));
    }

    [Theory(DisplayName = "REQ-NFR-036 RejectRemoteAndAmbiguousAddresses")]
    [InlineData("https://provider.example/v1")]
    [InlineData("http://192.168.1.100:8188")]
    [InlineData("http://127.0.0.1@provider.example")]
    [InlineData("http://localhost.evil.test:8188")]
    [InlineData("file:///tmp/film")]
    public void LocalOnly(string aAddress)
    {
        Assert.Throws<InvalidDataException>(() => FilmHttp.Local(aAddress));
        Assert.Equal("http://127.0.0.1:8188", FilmHttp.Local("http://localhost:8188/"));
    }

    [Fact(DisplayName = "REQ-FN-184 MissingLocationOrUndeclaredNameStopsBeforeDrawing")]
    public void MissingSheets()
    {
        var vStory = new CartoonStory();
        vStory.Scenes.Add(new() { Place = "workshop", People = ["Ami"], Action = "Looks up." });
        var vDraft = new FilmDraft("Sony Venice", [new() { Name = "character_ami", Description = "Ami in an apron" }],
            [Sequence("Window left.", "character_ami", "prop_clock")]);
        Assert.Contains("location", Assert.Throws<InvalidDataException>(() => FilmPrompt.Validate(vDraft, vStory)).Message);
        vDraft.Subjects.Add(new() { Name = "location_shop", Description = "Workshop" });
        Assert.Contains("prop_clock", Assert.Throws<InvalidDataException>(() => FilmPrompt.Validate(vDraft, vStory)).Message);
    }

    [Fact(DisplayName = "REQ-UI-205 ApprovedShotTimingAndDialogueOverrideTheWriter")]
    public void SuppliedShots()
    {
        var vStory = new CartoonStory();
        vStory.Scenes.Add(new() { Seconds = 4, Action = "Looks left." });
        vStory.Scenes.Add(new() { Seconds = 6, Action = "Turns.", Lines = [new("Ami", "कहाँ?")] });
        var vSequence = Sequence("Window left.");
        var vDraft = new FilmDraft("ARRI Alexa", [new() { Name = "character_ami", Description = "Blue coat" }],
            [vSequence with { Shots = [vSequence.Shots[0], vSequence.Shots[0]] }]);
        FilmPrompt.Validate(vDraft, vStory);
        var vText = FilmPrompt.Compile(vDraft, vDraft.Sequences[0]);
        Assert.Contains("SHOT 1 (0–4 s)", vText);
        Assert.Contains("SHOT 2 (4–10 s)", vText);
        Assert.Equal(2, vText.Split("कहाँ?").Length);
        Assert.Equal(2, vText.Split("LAYOUT").Length);
        Assert.Equal(2, vText.Split("CONTINUITY").Length);
        Assert.StartsWith("CAMERA & LOOK:", vText.Split('\n')[^1]);
        Assert.DoesNotContain(vSequence.Fix, vText);
    }

    [Fact(DisplayName = "REQ-FN-183 RedrawOneViewAndKeepEverythingElse")]
    public async Task RetakesAsync()
    {
        var vRoot = Path.Combine(TestTemp.Root, "film-" + Guid.NewGuid().ToString("N"));
        var vSettings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["Storage:AssetsRoot"] = vRoot }).Build();
        var vFake = new Studio();
        var vPlanner = new FilmPlanner(vSettings, vFake, vFake);
        try
        {
            var vFirst = await vPlanner.RunAsync("one", new("make", "One morning"), default);
            Assert.Null(await vPlanner.OpenAsync("two", default));
            Assert.Equal(6, vFake.Calls.Count);
            Assert.Equal("Front", vFake.Calls[0].Label);
            Assert.Equal(vFake.Calls[0].Result, vFake.Calls[1].Reference);
            Assert.Equal(vFake.Calls[0].Result, vFake.Calls[2].Reference);
            var vPng = vFirst.Sheets[0].Png;
            var vInfo = Picture.Identify(vPng);
            Assert.Equal(vInfo.Width * 2, vInfo.Height * 3);
            var vAgain = await vPlanner.RunAsync("one", new("sheet", "One morning", Sheet: "character_ami", View: 2, Revision: vFirst.Revision), default);
            Assert.Equal(7, vFake.Calls.Count);
            Assert.Equal("Back", vFake.Calls[^1].Label);
            Assert.Equal(vFirst.Sheets[1].Png, vAgain.Sheets[1].Png);
            Assert.NotEqual(vPng, vAgain.Sheets[0].Png);
            Assert.Equal(vAgain.Sheets[0].Png, vAgain.Jobs[0].Images.Single().Png);
            using var vBefore = Picture.Load<Rgb24>(vPng);
            using var vAfter = Picture.Load<Rgb24>(vAgain.Sheets[0].Png);
            Assert.Equal(vBefore[256, 512], vAfter[256, 512]);
            Assert.Equal(vBefore[768, 512], vAfter[768, 512]);
            Assert.NotEqual(vBefore[1280, 512], vAfter[1280, 512]);
            var vRedo = await vPlanner.RunAsync("one", new("prompt", "One morning", Sequence: 1, Revision: vAgain.Revision), default);
            Assert.Equal(vFirst.Jobs[0].Text, vRedo.Jobs[0].Text);
            Assert.NotEqual(vFirst.Jobs[1].Text, vRedo.Jobs[1].Text);
            Assert.Equal(7, vFake.Calls.Count);
            vFake.Fail = true;
            await Assert.ThrowsAsync<InvalidDataException>(() => vPlanner.RunAsync("one",
                new("sheet", "One morning", Sheet: "character_ami", Revision: vRedo.Revision), default));
            var vOpen = await new FilmPlanner(vSettings, vFake, vFake).OpenAsync("one", default);
            Assert.Equal(vAgain.Sheets[0].Png, vOpen!.Jobs[0].Images.Single().Png);
            foreach (var vFile in Directory.GetFiles(vRoot, "prop_key.png", SearchOption.AllDirectories)) File.Delete(vFile);
            Assert.Empty((await vPlanner.OpenAsync("one", default))!.Jobs);
        }
        finally
        {
            if (Directory.Exists(vRoot)) Directory.Delete(vRoot, true);
        }
    }

    [Fact(DisplayName = "REQ-FN-183 EditGraphUsesUploadedReferenceAndCorrectSize")]
    public void EditGraph()
    {
        var vSubject = new FilmSubject { Name = "location_shop", Description = "Shop", Details = "clock;tray" };
        var vViews = FilmPictures.Views(vSubject);
        Assert.Equal(new[] { "Wide", "Reverse", "clock", "tray" }, vViews.Select(aView => aView.Label));
        var vGraph = JsonNode.Parse(FilmPictures.Graph(vSubject, vViews[2], "upload-3.png"))!;
        Assert.Equal("upload-3.png", vGraph["76"]!["inputs"]!["image"]!.ToString());
        Assert.Equal("124", vGraph["63"]!["inputs"]!["positive"]![0]!.ToString());
        Assert.Equal(vViews[2].Width, vGraph["62"]!["inputs"]!["width"]!.GetValue<int>());
    }

    internal sealed class Studio : IFilmPictures, IFilmWriter
    {
        internal List<(string Label, byte[]? Reference, byte[] Result)> Calls { get; } = [];
        internal bool Fail { get; set; }

        public Task<byte[]> MakeAsync(FilmSubject aSubject, FilmView aView, byte[]? aReference, CancellationToken aStop)
        {
            if (Fail) throw new InvalidDataException("Interrupted edit");
            using var vImage = new Image<Rgb24>(32, 32, new Rgb24((byte)(30 * Calls.Count), 0, 160));
            using var vBuffer = new MemoryStream();
            vImage.SaveAsPng(vBuffer);
            var vResult = vBuffer.ToArray();
            Calls.Add((aView.Label, aReference, vResult));
            return Task.FromResult(vResult);
        }

        public Task<FilmDraft> WriteAsync(string aStory, List<FilmSubject>? aSubjects, string aCamera, FilmSequence? aRedo, CancellationToken aStop, FilmSettings? aSettings = null)
            => Task.FromResult(new FilmDraft("ARRI Alexa",
                [new() { Name = "character_ami", Description = "Ami" }, new() { Name = "prop_key", Description = "Key" }],
                aRedo is null ? [Sequence("Window left.", "character_ami"), Sequence("Door right.", "prop_key")]
                    : [aRedo with { Sound = "Clock ticks." }]));
    }
}
