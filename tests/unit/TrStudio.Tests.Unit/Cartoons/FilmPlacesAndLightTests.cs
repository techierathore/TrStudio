using System.Collections.Concurrent;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Film.Local;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using LocalKit = TrStudio.Tests.Unit.Cartoons.LocalFilmTests.LocalKit;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>
/// The light of a realistic film comes from its story, a place that is named again is the right one, and who speaks is seen speaking. Every check is on
/// the words and the pictures that reach the stand-in engine, not on what the code meant to send.
/// </summary>
public sealed class FilmPlacesAndLightTests
{
    /// <summary>A living room, two shots in the kitchen, back to the living room, and "the same place" after each.</summary>
    private const string cTwoRooms = """
        Title: Tea for two
        Language: English
        Characters:
        Mira: a woman of 34 with a short black bob and a green cardigan
        Dev: a man of 41 with a trimmed beard and a blue shirt

        Scene 1
        People: Dev
        Place: Dev's living room in the evening, one warm table lamp by the sofa.
        Hands: Both hands rest on his knees.
        Action: Dev looks into the camera.
        Dev: "Good evening to you all."

        Scene 2
        People: Mira
        Place: A narrow kitchen with yellow tiles, morning sun through the window.
        Action: Mira pours two glasses of tea.
        Mira: "I made two glasses of tea."

        Scene 3
        People: Mira
        Place: The same place.
        Action: Mira puts the spoon beside the left glass.
        Seconds: 4

        Scene 4
        People: Dev
        Place: Back in the living room.
        Action: Dev counts the empty glasses twice.
        Dev: "So where did my tea go?"

        Scene 5
        People: Dev
        Place: The same place.
        Action: Dev scratches his beard.
        Seconds: 4
        """;

    private const string cLiving = "Dev's living room in the evening, one warm table lamp by the sofa";
    private const string cKitchen = "A narrow kitchen with yellow tiles, morning sun through the window";

    [Fact(DisplayName = "REQ-FN-183 no realistic film is given daylight by itself: night, one lamp and street lamps reach the sheets, the first pictures and the clips")]
    public async Task TheLightIsTheStorysOwn()
    {
        await using var vKit = await LocalKit.StartAsync();

        await vKit.MakeAsync(LocalFilmTests.SixShots, false);

        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
        Assert.DoesNotContain(vKit.Generation.Asked, aRequest => aRequest.Prompt.Contains("daylight", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(vKit.Generation.Asked, aRequest => aRequest.Prompt.Contains("soft natural light", StringComparison.OrdinalIgnoreCase));
        foreach (var vScene in Enumerable.Range(1, 5))
        {
            Assert.All(Scene(vKit, vScene), aRequest => Assert.Contains("at night, one yellow lamp", aRequest.Prompt, StringComparison.Ordinal));
        }

        Assert.All(Scene(vKit, 6), aRequest => Assert.Contains("with street lamps", aRequest.Prompt, StringComparison.Ordinal));
        Assert.Contains("The light is as the story has it: at night, one yellow lamp.", First(vKit, 2).Prompt, StringComparison.Ordinal);
        Assert.Contains("The light is as the story has it: with street lamps.", First(vKit, 6).Prompt, StringComparison.Ordinal);
        // The sheet of the place is drawn in that light too, and not in a natural one.
        var vStop = vKit.Generation.Asked.Where(aRequest => aRequest.Label.Contains("location_", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(vStop);
        Assert.All(vStop, aRequest => Assert.DoesNotContain("natural light", aRequest.Prompt, StringComparison.OrdinalIgnoreCase));
        // The words the page shows say the same.
        var vText = Assert.IsType<FilmResult>(await vKit.PlanOfAsync()).Jobs.Select(aJob => aJob.Text).ToList();
        Assert.Contains("at night, one yellow lamp", vText[0], StringComparison.Ordinal);
        Assert.All(vText, aText => Assert.DoesNotContain("daylight", aText, StringComparison.OrdinalIgnoreCase));
    }

    [Fact(DisplayName = "REQ-FN-183 a story that says nothing about the light gets one plain wording, the same in every shot")]
    public async Task AStoryWithoutLightGetsPlainLight()
    {
        await using var vKit = await LocalKit.StartAsync();

        await vKit.MakeAsync(LocalFilmTests.SixShots.Replace("An empty tram stop at night, one yellow lamp.", "A tram stop.", StringComparison.Ordinal).Replace("A river path with street lamps.", "A river path.", StringComparison.Ordinal), false);

        Assert.All(Enumerable.Range(1, 6), aScene => Assert.Contains("Plain, even light that suits the place.", First(vKit, aScene).Prompt, StringComparison.Ordinal));
        Assert.DoesNotContain(vKit.Generation.Asked, aRequest => aRequest.Prompt.Contains("daylight", StringComparison.OrdinalIgnoreCase));
    }

    [Theory(DisplayName = "REQ-FN-183 the light of a place stays until the story changes it, and then the new one stays")]
    [InlineData("The same kitchen.", "", "by one candle", "by one candle")]
    [InlineData("The same kitchen, early the next morning.", "", "early the next morning", "early the next morning")]
    [InlineData("The same kitchen.", "At dawn Mira opens the door.", "At dawn", "At dawn")]
    public async Task TheLightStaysUntilTheStoryChangesIt(string aSecond, string aAction, string aNow, string aAfter)
    {
        var vPlan = await PlanAsync([("A small kitchen lit by one candle.", ""), (aSecond, aAction), ("The same kitchen.", "")]);

        Assert.Single(vPlan.Sheets.Distinct());
        Assert.Contains("by one candle", vPlan.Openings[0], StringComparison.Ordinal);
        Assert.Contains(aNow, vPlan.Openings[1], StringComparison.OrdinalIgnoreCase);
        Assert.Contains(aAfter, vPlan.Openings[2], StringComparison.OrdinalIgnoreCase);
        Assert.Contains("A small kitchen", vPlan.Openings[2], StringComparison.Ordinal);
        if (aNow != "by one candle")
        {
            Assert.DoesNotContain("candle", vPlan.Openings[1] + vPlan.Openings[2], StringComparison.Ordinal);
        }
    }

    [Fact(DisplayName = "REQ-FN-183 back from the kitchen it is the living room again, with its own words, light and sheet, in the first picture, the silent and the talking shot")]
    public async Task APlaceNamedAgainIsTheRightOne()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vFiles = Keep(vKit);

        await vKit.MakeAsync(cTwoRooms, false);

        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
        // Two rooms, so two sheets of a place.
        var vWide = vFiles.Keys.Where(aLabel => aLabel.Contains("location_", StringComparison.Ordinal) && aLabel.EndsWith("Wide", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, vWide.Count);
        var vLivingSheet = vFiles[vWide.Single(aLabel => aLabel.Contains("living_room", StringComparison.Ordinal))];
        var vKitchenSheet = vFiles[vWide.Single(aLabel => aLabel.Contains("kitchen", StringComparison.Ordinal))];
        foreach (var (vScene, vWords, vOther, vSheet) in new[]
        {
            (1, cLiving, "kitchen", vLivingSheet), (2, cKitchen, "living room", vKitchenSheet), (3, cKitchen, "living room", vKitchenSheet),
            (4, cLiving, "kitchen", vLivingSheet), (5, cLiving, "kitchen", vLivingSheet),
        })
        {
            Assert.Equal(2, Scene(vKit, vScene).Count);
            Assert.All(Scene(vKit, vScene), aRequest =>
            {
                Assert.Contains(vWords, aRequest.Prompt, StringComparison.Ordinal);
                Assert.DoesNotContain(vOther, aRequest.Prompt, StringComparison.OrdinalIgnoreCase);
            });
            Assert.Contains(First(vKit, vScene).References, aReference => aReference.Sha256 == vSheet);
        }

        // What is new in a shot goes along word for word.
        Assert.All(Scene(vKit, 1), aRequest => Assert.Contains("Both hands rest on his knees.", aRequest.Prompt, StringComparison.Ordinal));
        Assert.All(Scene(vKit, 3), aRequest => Assert.Contains("Mira puts the spoon beside the left glass.", aRequest.Prompt, StringComparison.Ordinal));
        Assert.All(Scene(vKit, 4), aRequest => Assert.Contains("Dev counts the empty glasses twice.", aRequest.Prompt, StringComparison.Ordinal));
        Assert.Contains("“So where did my tea go?”", Clip(vKit, 4).Prompt, StringComparison.Ordinal);
        Assert.Equal(["Good evening to you all.", "I made two glasses of tea.", "So where did my tea go?"], vKit.Voice.Spoken.Select(aLine => aLine.Text));
    }

    [Theory(DisplayName = "REQ-FN-183 which place the words of a scene mean")]
    // Each row: the places of the scenes, and for every scene the number of the scene whose place it is.
    [InlineData("A living room.|A kitchen.|The same place.", "1|2|2")]
    [InlineData("A living room.|A kitchen.|Back in the living room.|The same place.", "1|2|1|1")]
    [InlineData("A living room with a fireplace.|A kitchen.|The same place.", "1|2|2")]
    [InlineData("A living room.|A kitchen.|The same room.", "1|2|2")]
    [InlineData("A living room.|A river path.|The same room.", "1|2|1")]
    [InlineData("A living room.|A kitchen.|The living room again.|Same location as before.", "1|2|1|1")]
    [InlineData("Dev's living room, evening.|Mira's kitchen.|Dev's living room.|Mira's kitchen.", "1|2|1|2")]
    [InlineData("A living room.|A kitchen.|Back in Dev's living room.", "1|2|1")]
    [InlineData("A kitchen with a view of the garden.|The garden.", "1|2")]
    [InlineData("A kitchen.|The kitchen of the neighbours.|The same kitchen.", "1|2|2")]
    [InlineData("A kitchen.|Another kitchen.|The same place as in scene 1.", "1|2|1")]
    [InlineData("A hospital corridor.|The hospital.", "1|2")]
    [InlineData("A living room.||A kitchen.|", "1|1|3|3")]
    [InlineData("A tram stop.|Outside the tram stop.", "1|2")]
    [InlineData("Room 1.|Room 2.|The same room.|Room 1.", "1|2|2|1")]
    public async Task TheRightPlaceIsMeant(string aPlaces, string aMeant)
    {
        var vPlan = await PlanAsync([.. aPlaces.Split('|').Select(aPlace => (aPlace, string.Empty))]);

        var vMeant = aMeant.Split('|').Select(int.Parse).ToList();
        Assert.Equal(vMeant.Select(aScene => vPlan.Sheets[aScene - 1]), vPlan.Sheets);
        Assert.Equal(vMeant.Distinct().Count(), vPlan.Sheets.Distinct().Count());
        for (var vIndex = 0; vIndex < vMeant.Count; vIndex++)
        {
            Assert.Contains(aPlaces.Split('|')[vMeant[vIndex] - 1].TrimEnd('.'), vPlan.Openings[vIndex], StringComparison.Ordinal);
        }
    }

    [Fact(DisplayName = "REQ-FN-183 a scene cut into parts keeps its place in every part")]
    public void EveryPartOfAScene()
    {
        var vStory = new CartoonStory { Scenes = [new() { Number = 1, Place = "A living room." }, new() { Number = 2, Place = "A kitchen, one candle." }, new() { Number = 3, People = ["Mira"], Place = "The same place.", Lines = [new("Mira", "One."), new("Mira", "Two.")] }] };
        StoryPlaces.Settle(vStory);

        var vParts = vStory.Scenes[2].Lines.Select(aLine => CartoonParts.Part(vStory.Scenes[2], [aLine])).ToList();

        Assert.All(vParts, aPart => Assert.Contains("A kitchen, one candle.", CartoonPrompt.Shot(aPart, [], false), StringComparison.Ordinal));
    }

    [Theory(DisplayName = "REQ-FN-183 the light a place's words name, and the place without it")]
    [InlineData("An empty tram stop at night, one yellow lamp", "at night, one yellow lamp", "An empty tram stop")]
    [InlineData("A bright kitchen with light blue tiles", "bright", "A kitchen with light blue tiles")]
    [InlineData("A table with a lamp and three chairs", "with a lamp", "A table and three chairs")]
    [InlineData("A shop, lit only by two candles on the counter", "lit only by two candles on the counter", "A shop")]
    [InlineData("A street in the rain, neon signs, late at night", "neon signs, late at night", "A street in the rain")]
    [InlineData("A hall of traffic lights", "", "A hall of traffic lights")]
    [InlineData("An evening gown shop", "", "An evening gown shop")]
    [InlineData("A light, airy room", "", "A light, airy room")]
    [InlineData("एक छोटा कमरा, रात", "रात", "एक छोटा कमरा")]
    public void TheLightIsToldFromThePlace(string aPlace, string aLight, string aBare) => Assert.Equal((aLight, aBare), (StoryLight.Of(aPlace), StoryLight.Without(aPlace)));

    [Fact(DisplayName = "REQ-FN-183 what a scene adds to a known place is kept word for word beside that place")]
    public async Task NewWordsOfAKnownPlaceAreKept()
    {
        var vPlan = await PlanAsync([("An empty tram stop at night, one yellow lamp.", ""), ("The same tram stop, now with a broken umbrella on the bench.", "")]);

        Assert.Single(vPlan.Sheets.Distinct());
        Assert.Contains("An empty tram stop at night, one yellow lamp.", vPlan.Openings[1], StringComparison.Ordinal);
        Assert.Contains("now with a broken umbrella on the bench", vPlan.Openings[1], StringComparison.Ordinal);
    }

    [Theory(DisplayName = "REQ-FN-183 who speaks is in the picture from the first moment to the last with the mouth to be seen, in the words and the pictures the talking engine gets")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhoSpeaksIsSeenSpeaking(bool aOnlyReferences)
    {
        await using var vKit = await LocalKit.StartAsync();
        if (aOnlyReferences)
        {
            // Like MiniMax H3 on this Mac: it takes pictures to follow and voice samples, and no exact first picture.
            vKit.Library.Versions.Remove(LocalFakes.Talking);
            vKit.Library.Versions.Add(LocalFakes.Version("test-references", "Test References", StudioModelKind.Video, new StudioModelTask
            {
                Task = GenerationTaskType.LipSync, TakesPrompt = true, TakesSeed = true, MakesSound = true,
                Inputs = [new(StudioReferenceRole.Reference, 1, 9), new(StudioReferenceRole.VoiceSample, 1, 3)], Settings = [LocalFakes.Number("Seconds", 1, 14)],
            }));
            var vWrite = vKit.Generation.Make;
            vKit.Generation.Make = async (aRequest, aFiles, aPath) =>
            {
                if (aRequest.Task != GenerationTaskType.LipSync)
                {
                    return await vWrite(aRequest, aFiles, aPath);
                }

                await File.WriteAllBytesAsync(aPath + ".mp4", aFiles[aRequest.References.ToList().FindIndex(aReference => aReference.Role == StudioReferenceRole.VoiceSample)]);
                return aPath + ".mp4";
            };
        }

        var vFiles = Keep(vKit);
        await vKit.MakeAsync(LocalFilmTests.SixShots, false);

        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
        var vPlaces = vFiles.Where(aFile => aFile.Key.Contains("location_", StringComparison.Ordinal)).Select(aFile => aFile.Value).ToList();
        foreach (var (vScene, vSpeaker, vSeen) in new[] { (1, "Mira", new[] { "Mira" }), (3, "Dev", ["Dev", "Mira"]), (4, "Mira", ["Mira", "Dev"]), (5, "Dev", ["Dev"]), (6, "Mira", ["Mira", "Dev"]) })
        {
            var vClip = Clip(vKit, vScene);
            Assert.Equal(GenerationTaskType.LipSync, vClip.Task);
            var vPictures = vClip.References.Where(aReference => aReference.Role == StudioReferenceRole.Reference).ToList();
            // The scene's own first picture goes first, then the face of everyone seen, in the order of the words; the empty place never goes along.
            Assert.Equal(vFiles.Single(aFile => aFile.Key.EndsWith($"scene {vScene}, first picture", StringComparison.Ordinal)).Value, vPictures[0].Sha256);
            Assert.Equal(vSeen.Select(aName => vFiles.Single(aFile => aFile.Key.Contains($"character_{aName.ToLowerInvariant()}", StringComparison.Ordinal) && aFile.Key.EndsWith("Face", StringComparison.Ordinal)).Value), vPictures.Skip(1).Select(aReference => aReference.Sha256));
            Assert.DoesNotContain(vPictures, aReference => vPlaces.Contains(aReference.Sha256!));
            // The engine is told what each picture is, and the person stands before the place in the words: the last film began on "An empty tram stop".
            Assert.StartsWith("Picture 1 is how the shot looks at its very start.", vClip.Prompt, StringComparison.Ordinal);
            Assert.All(vSeen.Select((aName, aIndex) => $"Picture {aIndex + 2} is {aName}."), aText => Assert.Contains(aText, vClip.Prompt, StringComparison.Ordinal));
            var vRule = $"{vSpeaker} is in the picture from the first moment to the last, with the face to the camera and the mouth clearly visible the whole time.";
            Assert.Contains(vRule, vClip.Prompt, StringComparison.Ordinal);
            Assert.True(vClip.Prompt.IndexOf(vRule, StringComparison.Ordinal) < vClip.Prompt.IndexOf(vScene == 6 ? "A river path" : "An empty tram stop", StringComparison.Ordinal), vClip.Prompt);
            Assert.Contains($"{vSpeaker} is in the picture, near the camera.", First(vKit, vScene).Prompt, StringComparison.Ordinal);
            Assert.Contains("the face is turned", First(vKit, vScene).Prompt, StringComparison.Ordinal);
        }

        // The story's own action and line stay as written.
        Assert.Contains("Mira looks along the empty rails.", Clip(vKit, 1).Prompt, StringComparison.Ordinal);
        Assert.Contains("“The last tram left a minute ago.”", Clip(vKit, 1).Prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("from the first moment to the last", Clip(vKit, 2).Prompt, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-183 the words for the other programs ask for the speaker's face too when the film gives its own directions")]
    public void TheWrittenRequestAsksForTheFace()
    {
        var vCast = new Dictionary<string, CartoonPerson> { ["Mira"] = new("Mira", "a woman of 34", null, null), ["Dev"] = new("Dev", "a man of 41", null, null) };
        var vScene = new CartoonScene { People = ["Mira", "Dev"], Place = "A kitchen.", Action = "Mira turns to the window.", Lines = [new("Mira", "It is late.")] };

        var vWords = CartoonPrompt.Write(vScene, vCast, "English", [], FilmLook.Direction(false), false);

        Assert.Contains("Mira is in the picture from the first moment to the last, with the face to the camera and the mouth clearly visible the whole time.", vWords, StringComparison.Ordinal);
        Assert.DoesNotContain("Dev is in the picture from the first", vWords, StringComparison.Ordinal);
        Assert.Contains("Mira turns to the window.", vWords, StringComparison.Ordinal);
        // A camera movement the story asks for is not taken away.
        vScene.Action = "The camera comes slowly closer.";
        Assert.DoesNotContain("The camera stands still", CartoonPrompt.Shot(vScene, [], false), StringComparison.Ordinal);
        vScene.Lines = [new("Papa", "Who is there?")];
        Assert.DoesNotContain("from the first moment to the last", CartoonPrompt.Write(vScene, new Dictionary<string, CartoonPerson>(vCast) { ["Papa"] = new("Papa", "", null, null) }, "English", [], FilmLook.Direction(false), false), StringComparison.Ordinal);
    }

    [Theory(DisplayName = "REQ-FN-183 the age of the story reaches the sheet and every first picture, in the ways people write it")]
    [InlineData("a woman of 34 with a short black bob")]
    [InlineData("34-year-old woman with a short black bob")]
    [InlineData("a woman, 34 years old, short black bob")]
    [InlineData("a woman aged 34, short black bob")]
    public async Task TheAgeReachesTheSheetAndTheShots(string aLook)
    {
        await using var vKit = await LocalKit.StartAsync();

        await vKit.MakeAsync(LocalFilmTests.SixShots.Replace("a woman of 34 with a short black bob, a grey wool coat and a red scarf", aLook, StringComparison.Ordinal), false);

        var vSheet = vKit.Generation.Asked.Where(aRequest => aRequest.Label.Contains("character_mira", StringComparison.Ordinal)).ToList();
        Assert.Equal(3, vSheet.Count);
        Assert.All(vSheet, aRequest => Assert.Contains("34 years old", aRequest.Prompt, StringComparison.Ordinal));
        // "Fine lines" is a word for wrinkles; it was asked of everybody, whatever the age.
        Assert.DoesNotContain(vKit.Generation.Asked, aRequest => aRequest.Prompt.Contains("fine lines", StringComparison.OrdinalIgnoreCase));
        Assert.All(new[] { 1, 2, 3, 4, 6 }, aScene => Assert.Contains("Mira is 34 years old.", First(vKit, aScene).Prompt, StringComparison.Ordinal));
    }

    private static List<StudioGenerationRequest> Scene(LocalKit aKit, int aScene) => aKit.Generation.Asked.Where(aRequest => aRequest.Label.Contains($"scene {aScene}", StringComparison.Ordinal)).ToList();

    private static StudioGenerationRequest First(LocalKit aKit, int aScene) => Scene(aKit, aScene).Single(aRequest => aRequest.Label.EndsWith("first picture", StringComparison.Ordinal));

    private static StudioGenerationRequest Clip(LocalKit aKit, int aScene) => Scene(aKit, aScene).Single(aRequest => !aRequest.Label.EndsWith("first picture", StringComparison.Ordinal));

    /// <summary>The fingerprint of every file the engine makes, by the job's label.</summary>
    private static ConcurrentDictionary<string, string> Keep(LocalKit aKit)
    {
        var vFiles = new ConcurrentDictionary<string, string>();
        var vWrite = aKit.Generation.Make;
        aKit.Generation.Make = async (aRequest, aFiles, aPath) =>
        {
            var vMade = await vWrite(aRequest, aFiles, aPath);
            vFiles[aRequest.Label] = LocalFakes.HashOf(await File.ReadAllBytesAsync(vMade));
            return vMade;
        };
        return vFiles;
    }

    /// <summary>The sheet of the place and the first picture's words for each scene, from the writer that needs no model.</summary>
    private static async Task<(List<string> Sheets, List<string> Openings)> PlanAsync(IReadOnlyList<(string Place, string Action)> aScenes)
    {
        var vStory = new CartoonStory
        {
            Title = "Rooms", Scenes = [.. aScenes.Select((aScene, aIndex) => new CartoonScene { Number = aIndex + 1, People = ["Mira"], Place = aScene.Place, Action = aScene.Action.Length > 0 ? aScene.Action : "Mira waits." })],
        };
        var vWriter = new LocalFilmWriter();
        var vDraft = await vWriter.WriteAsync(FilmPlanner.Input(vStory, false, FilmPlanner.CharacterNames(vStory), _ => "a woman of 34"), null, string.Empty, null, CancellationToken.None);
        var vMoments = await vWriter.MomentsAsync(vStory, vDraft, CancellationToken.None);
        return (vDraft.Sequences.SelectMany(aSequence => aSequence.Shots.Select(_ => aSequence.Names.Single(aName => aName.StartsWith("location_", StringComparison.Ordinal)))).ToList(), vMoments.Select(aMoment => aMoment.Opening).ToList());
    }
}
