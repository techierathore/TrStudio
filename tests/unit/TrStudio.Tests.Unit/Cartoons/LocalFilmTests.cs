using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Film.Local;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>REQ-FN-195, REQ-UI-214 and REQ-FN-192 in Films: a story with scenes becomes a film with this Mac's own engines and no other program.</summary>
public sealed class LocalFilmTests
{
    private const string cUser = CartoonKit.UserId;

    /// <summary>Six shots by two invented adults; the second one is silent.</summary>
    internal const string SixShots = """
        Title: The Last Tram
        Language: English
        Characters:
        Mira: a woman of 34 with a short black bob, a grey wool coat and a red scarf
        Dev: a man of 41 with a trimmed beard, round glasses and a dark green jacket

        Scene 1
        People: Mira
        Place: An empty tram stop at night, one yellow lamp.
        Action: Mira looks along the empty rails.
        Mira: "The last tram left a minute ago."

        Scene 2
        People: Mira
        Place: The same tram stop.
        Action: Mira sits down on the bench and pulls her scarf closer.
        Seconds: 6

        Scene 3
        People: Dev, Mira
        Place: The same tram stop.
        Action: Dev walks in from the left with two paper cups.
        Dev: "I saved one of these for you."

        Scene 4
        People: Mira, Dev
        Place: The same tram stop.
        Action: Mira takes a cup with her right hand.
        Mira: "You always know when I am late."

        Scene 5
        People: Dev
        Place: The same tram stop.
        Action: Dev points along the street.
        Dev: "We can walk home along the river."

        Scene 6
        People: Mira, Dev
        Place: A river path with street lamps.
        Action: They walk side by side.
        Mira: "Then let us take the long way."
        """;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AStoryWithScenesBecomesAFilmWithoutAnotherProgram(bool aCartoon)
    {
        await using var vKit = await LocalKit.StartAsync();

        var vAnswer = await vKit.MakeAsync(SixShots, aCartoon);

        Assert.Empty(vAnswer.Problem);
        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        // Sheets, first pictures and clips, and nothing of ComfyUI, the text model or a rented computer.
        Assert.Empty(vKit.Films.Studio.Log);
        Assert.Empty(vKit.Films.Studio.Spoken);
        Assert.Empty(vKit.Films.Studio.FirstPictures);
        Assert.Equal(5, vKit.Voice.Spoken.Count);
        Assert.Equal(5, vKit.Generation.Of(GenerationTaskType.LipSync).Count);
        var vSilent = Assert.Single(vKit.Generation.Of(GenerationTaskType.ImageToVideo));
        Assert.Equal(StudioReferenceRole.FirstFrame, Assert.Single(vSilent.References).Role);
        Assert.Contains("Nobody speaks", vSilent.Prompt, StringComparison.Ordinal);
        Assert.All(vKit.Generation.Of(GenerationTaskType.LipSync), aRequest => Assert.Contains(aRequest.References, aReference => aReference.Role == StudioReferenceRole.Soundtrack));
        var vFilm = Assert.Single(vKit.Films.Composer.Calls);
        // A cartoon has its closing picture after the six shots; a film with realistic people ends on the sixth.
        Assert.Equal(aCartoon ? 7 : 6, vFilm.Segments.Count);
        // Two invented people, one woman and one man: two different voices, each the same in all of its lines.
        var vVoices = vKit.Voice.Spoken.GroupBy(aLine => aLine.VoiceId).ToList();
        Assert.Equal(2, vVoices.Count);
        Assert.All(vKit.Voice.Spoken, aLine => Assert.Null(aLine.CharacterId));
        Assert.Equal("trstudio-local-film", vKit.Films.Engine.Host.Services.GetRequiredService<IAssetRepository>().GetAsync(vReel.VideoAssetId!.Value, cUser, CancellationToken.None).Result!.ModelId);
    }

    [Fact]
    public async Task EverythingMissingIsNamedBeforeAnythingIsMade()
    {
        await using var vKit = await LocalKit.StartAsync();
        vKit.Library.Versions.Remove(LocalFakes.Moving);
        vKit.Library.Versions.Remove(LocalFakes.Talking);

        var vAnswer = await vKit.MakeAsync(SixShots, false);

        Assert.Null(vAnswer.Reel);
        Assert.Equal("Talking shots need a video version that makes a face speak a given sound. Silent shots need a video version that starts from a picture. Get them in Model Library; nothing was started.", vAnswer.Problem);
        Assert.Empty(vKit.Generation.Asked);
        Assert.Empty(vKit.Voice.Spoken);
        Assert.Empty(await vKit.Films.Maker.ListAsync(cUser));
        // A story without a silent shot does not ask for the silent version.
        vKit.Library.Versions.Add(LocalFakes.Talking);
        Assert.Empty((await vKit.MakeAsync(SixShots.Replace("Seconds: 6", "Mira: \"It is cold.\"", StringComparison.Ordinal), false)).Problem);
    }

    [Fact(DisplayName = "REQ-UI-203 a version that is here and was not read through yet is not called missing: the film says which one waits for Check files")]
    public async Task AVersionThatWaitsForItsCheckIsNamed()
    {
        await using var vKit = await LocalKit.StartAsync();
        vKit.Library.Versions.Remove(LocalFakes.Moving);
        vKit.Library.Versions.Add(LocalFakes.Moving with { Readiness = StudioModelReadiness.Unknown, Parts = [new StudioModelPart { FileName = "m.gguf", LocalPath = "/models/m.gguf", Sha256 = new string('a', 64) }] });

        var vAnswer = await vKit.MakeAsync(SixShots, false);

        Assert.Null(vAnswer.Reel);
        Assert.Contains("is here for silent shots", vAnswer.Problem, StringComparison.Ordinal);
        Assert.Contains("press Check files", vAnswer.Problem, StringComparison.Ordinal);
        Assert.DoesNotContain("Get ", vAnswer.Problem, StringComparison.Ordinal);
        Assert.Empty(vKit.Generation.Asked);
    }

    [Fact(DisplayName = "REQ-UI-203 a voice or listening version that is here and only waits for Check files is named the same way, and one that is not here is still to get")]
    public async Task AVoiceThatWaitsForItsCheckIsNamed()
    {
        await using var vKit = await LocalKit.StartAsync();
        StudioModelVersion Heard(string aId, StudioModelReadiness aState, string? aPath) => LocalFakes.Moving with
        {
            VersionId = aId, ModelName = "Listener", VersionName = aId, Kind = StudioModelKind.SpeechIn, Tasks = [], Readiness = aState,
            Parts = [new StudioModelPart { FileName = "m.bin", LocalPath = aPath, Sha256 = new string('b', 64) }],
        };
        vKit.Library.Versions.Add(Heard("large", StudioModelReadiness.Unknown, "/models/m.bin"));

        var vAnswer = await vKit.MakeAsync(SixShots, false);

        Assert.Null(vAnswer.Reel);
        Assert.Contains("Listener large is here for the check of the spoken words", vAnswer.Problem, StringComparison.Ordinal);
        Assert.Contains("press Check files", vAnswer.Problem, StringComparison.Ordinal);
        Assert.DoesNotContain("Get ", vAnswer.Problem, StringComparison.Ordinal);
        Assert.Empty(vKit.Generation.Asked);

        vKit.Library.Versions[^1] = Heard("large", StudioModelReadiness.Available, null);
        Assert.Contains("needs a listening version. Get one in Model Library", (await vKit.MakeAsync(SixShots, false)).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStoryWithoutScenesIsRefusedAndNoTextModelIsAsked()
    {
        await using var vKit = await LocalKit.StartAsync();
        vKit.Films.Text.Model = StubTextModel.Create("{}");

        var vAnswer = await vKit.MakeAsync("Mira waits for a tram that never comes.", false);

        Assert.Equal(FilmMakeRequest.NeedsScenes, vAnswer.Problem);
        Assert.Null(vAnswer.Reel);

        // REQ-FN-203: the plan refuses nothing; it says the scenes come first, and still asks nobody.
        var vPlan = await vKit.Films.Maker.PlanAsync(LocalKit.Ask("Mira waits for a tram that never comes.", false), cUser);
        Assert.True(vPlan.Plain);
        Assert.Equal((string.Empty, "becomes scenes first"), (vPlan.Missing, vPlan.Steps[0].Text));
    }

    [Theory(DisplayName = "REQ-UI-220 words out of a chat never go to the settings' text model by themselves, whatever the film is made on")]
    [InlineData(FilmMadeOn.Local)]
    [InlineData(FilmMadeOn.Comfy)]
    [InlineData(FilmMadeOn.TechieRag)]
    [InlineData(null)]
    public async Task WordsOfAChatWaitForTheButton(string? aMadeOn)
    {
        await using var vKit = await LocalKit.StartAsync();
        vKit.Films.Text.Model = StubTextModel.Create(CartoonKit.TwoScenes());

        var vAnswer = await vKit.MakeAsync(new FilmMakeRequest { Text = "Mira waits for a tram that never comes.", Cartoon = true, MadeOn = aMadeOn, FromChat = new FilmFromChat(Guid.NewGuid(), "Trams") });

        Assert.Equal(FilmMakeRequest.NeedsScenes, vAnswer.Problem);
        Assert.Empty(await vKit.Films.Maker.ListAsync(cUser));
    }

    [Fact(DisplayName = "REQ-UI-220 a film made out of a chat keeps the chat it came from")]
    public async Task AFilmKeepsItsChat()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vFrom = new FilmFromChat(Guid.NewGuid(), "The last tram");

        await vKit.MakeAsync(LocalKit.Ask(SixShots, false) with { FromChat = vFrom });

        var vReel = await vKit.OnlyAsync();
        Assert.Equal((CartoonStates.Ready, vFrom), (vReel.State, vReel.FromChat));
        Assert.Equal(SixShots, vReel.SourceText);
    }

    [Fact]
    public async Task AFailedShotSaysTheEnginesReasonAndMakeFilmGoesOnWithOnlyThatShot()
    {
        await using var vKit = await LocalKit.StartAsync();
        vKit.Generation.Fails = aRequest => aRequest.Task == GenerationTaskType.ImageToVideo ? new StudioError(StudioErrorCode.EngineFailed, "The engine ran out of memory.") : null;

        await vKit.MakeAsync(SixShots, true);

        var vStopped = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.Failed, vStopped.State);
        var vFailed = Assert.Single(vStopped.Scenes, aScene => aScene.State == CartoonStates.Failed);
        Assert.Equal(2, vFailed.Number);
        Assert.Contains("ran out of memory", vFailed.Note, StringComparison.Ordinal);
        Assert.Empty(vKit.Films.Composer.Calls);
        var vSteps = (await vKit.Films.Maker.StepsAsync(vStopped.Id, cUser))!.Steps;
        Assert.Equal("5 of 6, 1 not right", vSteps[2].Text);
        Assert.Equal("done", vSteps[1].State);

        var vBefore = vKit.Generation.Asked.Count;
        vKit.Generation.Fails = _ => null;
        await vKit.MakeAsync(SixShots, true);

        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
        // The sheets, the lines, the other clips and the first picture of the failed shot are used again.
        var vMade = Assert.Single(vKit.Generation.Asked.Skip(vBefore));
        Assert.Equal(GenerationTaskType.ImageToVideo, vMade.Task);
        Assert.Equal(5, vKit.Voice.Spoken.Count);
    }

    [Fact]
    public async Task AFilmGoesOnAfterTheAppWasClosed()
    {
        var vFolder = Directory.CreateTempSubdirectory("trstudio-local-film").FullName;
        int vBefore;
        // The listener knows a tone only from the voice that spoke it, so the same voice is there after the restart.
        var vVoice = new FakeLocalVoice();
        await using (var vFirst = await LocalKit.StartAsync(vFolder, aVoice: vVoice))
        {
            vFirst.Films.Engine.KeepFolder = true;
            var vReached = new TaskCompletionSource();
            vFirst.Generation.Before = async (aRequest, aStop) =>
            {
                if (aRequest.Label.EndsWith("scene 4", StringComparison.Ordinal))
                {
                    vReached.TrySetResult();
                    await Task.Delay(Timeout.Infinite, aStop);
                }
            };
            Assert.Empty((await vFirst.Films.Maker.MakeAsync(LocalKit.Ask(SixShots, false), cUser)).Problem);
            await vReached.Task.WaitAsync(TimeSpan.FromSeconds(8));
            await vFirst.Films.Maker.StopAsync(CancellationToken.None);
            // Closing the app ends the engine's own job too.
            Assert.Single(vFirst.Generation.Cancelled);
            vBefore = vFirst.Generation.Asked.Count;
        }

        Assert.True(vBefore > 8);
        await using var vAgain = await LocalKit.StartAsync(vFolder, aVoice: vVoice);
        var vWaiting = await vAgain.OnlyAsync();
        Assert.NotEqual(CartoonStates.Making, vWaiting.State);
        Assert.Equal(3, vWaiting.Scenes.Count(aScene => aScene.State == CartoonStates.Done));

        await vAgain.MakeAsync(SixShots, false);

        Assert.Equal(CartoonStates.Ready, (await vAgain.OnlyAsync()).State);
        Assert.Equal(5, vVoice.Spoken.Count);
        Assert.DoesNotContain(vAgain.Generation.Asked, aRequest => aRequest.Task == GenerationTaskType.TextToImage);
        Assert.Equal(3, vAgain.Generation.Asked.Count(aRequest => aRequest.Task is GenerationTaskType.LipSync or GenerationTaskType.ImageToVideo));
    }

    [Fact]
    public async Task OneSceneMadeAgainStaysOnThisMacAndKeepsTheOthers()
    {
        await using var vKit = await LocalKit.StartAsync();
        await vKit.MakeAsync(SixShots, true);
        var vReel = await vKit.OnlyAsync();
        var vBefore = vKit.Generation.Asked.Count;

        var vAnswer = await vKit.Films.Maker.AgainAsync(vReel.Id, 2, "She must sit still", cUser, aMadeOn: FilmMadeOn.Local);
        await vKit.Films.Maker.IdleAsync();

        Assert.Empty(vAnswer.Problem);
        var vMade = vKit.Generation.Asked.Skip(vBefore).ToList();
        Assert.All(vMade, aRequest => Assert.Contains("scene 2", aRequest.Label, StringComparison.Ordinal));
        Assert.Contains("She must sit still", vMade[^1].Prompt, StringComparison.Ordinal);
        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
        Assert.Equal(2, vKit.Films.Composer.Calls.Count);
        Assert.Empty(vKit.Films.Studio.Log);
    }

    [Fact]
    public async Task AWrongLineIsSpokenAgainAndNeverPutIntoAShot()
    {
        await using var vKit = await LocalKit.StartAsync();
        vKit.Voice.Says = (aCount, aWords) => aCount == 0 ? "something else entirely" : aWords;

        await vKit.MakeAsync(SixShots, true);

        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
        Assert.Equal(6, vKit.Voice.Spoken.Count);
        Assert.NotEqual(vKit.Voice.Spoken[0].Speed, vKit.Voice.Spoken[1].Speed);
    }

    [Fact(DisplayName = "REQ-FN-183 a talking shot with a word too many is made again, and the page says all the time why, with the words that were heard")]
    public async Task ASecondTrySaysWhy()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vWrite = vKit.Generation.Make;
        var (vTalks, vLines) = (0, new List<string>());
        vKit.Generation.Before = async (aRequest, _) =>
        {
            if (aRequest.Task == GenerationTaskType.LipSync && ++vTalks <= 2)
            {
                vLines.Add((await vKit.OnlyAsync()).Message);
            }
        };
        vKit.Generation.Make = async (aRequest, aFiles, aPath) =>
        {
            var vMade = await vWrite(aRequest, aFiles, aPath);
            if (aRequest.Task == GenerationTaskType.LipSync && vTalks == 1)
            {
                // The first clip holds its words, a pause, and the words again.
                var (vSamples, vRate) = CartoonSound.ReadMono(await File.ReadAllBytesAsync(vMade));
                await File.WriteAllBytesAsync(vMade, CartoonSound.Write([.. vSamples, .. new float[vRate], .. vSamples], 1, vRate));
            }

            return vMade;
        };

        await vKit.MakeAsync(SixShots, false);

        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
        Assert.DoesNotContain("try", vLines[0], StringComparison.Ordinal);
        Assert.Matches("^Making scene 1 of 6, try 2, because .+ \\(heard: \".+\"\\): Working", vLines[1]);
        // Nothing but the language stands between "says" and the words, or the engine speaks it too.
        Assert.All(vKit.Generation.Of(GenerationTaskType.LipSync), aShot => Assert.Matches(@" says in English: “", aShot.Prompt));
        Assert.DoesNotContain(vKit.Generation.Asked, aShot => aShot.Prompt.Contains("says once", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AVoiceThatIsOnlyHeardIsLaidUnderASilentShot()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vStory = JsonSerializer.Serialize(new
        {
            title = "The Letter", language = "English", look = new Dictionary<string, string> { ["Mira"] = "a woman of 34 in a grey coat", ["Dev"] = "a man of 41 with glasses" },
            scenes = new object[] { new { people = new[] { "Mira" }, place = "A small kitchen.", action = "Mira reads a letter.", lines = new[] { new[] { "Dev", "By the time you read this I am at sea" } } } },
        });

        await vKit.MakeAsync(vStory, false);

        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
        Assert.Empty(vKit.Generation.Of(GenerationTaskType.LipSync));
        Assert.Single(vKit.Generation.Of(GenerationTaskType.ImageToVideo));
        // The film's own sound carries the line, though the clip is silent.
        var (vSamples, _) = CartoonSound.ReadMono(Assert.Single(vKit.Films.Composer.Sounds));
        Assert.True(vSamples.Max() > 0.05);
    }

    /// <summary>The story with a nine-second silent shot on a version that makes five seconds at most.</summary>
    private static readonly string Long = SixShots.Replace("Seconds: 6", "Seconds: 9", StringComparison.Ordinal);

    private static async Task<LocalKit> ShortKitAsync()
    {
        var vKit = await LocalKit.StartAsync();
        vKit.Library.Versions.Remove(LocalFakes.Moving);
        vKit.Library.Versions.Add(LocalFakes.ShortMoving);
        return vKit;
    }

    [Fact]
    public async Task ALongSilentShotIsMadeInPartsThatFollowEachOtherAndKeepsItsLength()
    {
        await using var vKit = await ShortKitAsync();
        var vNoor = await vKit.AddInventedAsync("Mira", CharacterRealism.Photoreal);

        await vKit.MakeAsync(Long, false);

        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        var vParts = vKit.Generation.Of(GenerationTaskType.ImageToVideo);
        Assert.Equal([4.5, 4.5], vParts.Select(aPart => aPart.Settings.Seconds!.Value));
        Assert.Equal(["part 1 of 2", "part 2 of 2"], vParts.Select(aPart => aPart.Label[^11..]));
        // The second part starts from the very last picture of the first, and it still says whom it shows.
        var vStart = Assert.Single(vParts[1].References);
        Assert.Equal(LocalFakes.HashOf(vKit.Media.Lasts[0]), vStart.Sha256);
        Assert.NotEqual(vParts[0].References[0].Sha256, vStart.Sha256);
        Assert.Equal(vNoor, vStart.CharacterId);
        Assert.Equal(2, Assert.Single(vKit.Joiner.Joined).Count);
        Assert.Equal(9, Assert.Single(vKit.Films.Composer.Calls).Segments[1].Seconds, 1);
    }

    [Fact]
    public async Task ThePlanSaysHowManyPartsALongSilentShotHas()
    {
        await using var vKit = await ShortKitAsync();

        Assert.StartsWith("Shot 2 lasts 9 seconds and is made in 2 parts. Each part starts from the last picture of the one before.", (await vKit.Films.Maker.PlanAsync(LocalKit.Ask(Long, false), cUser)).Parts, StringComparison.Ordinal);
        Assert.Empty((await vKit.Films.Maker.PlanAsync(LocalKit.Ask(SixShots.Replace("Seconds: 6", "Seconds: 5", StringComparison.Ordinal), false), cUser)).Parts);
        Assert.Empty(vKit.Generation.Asked);
    }

    [Fact]
    public async Task AClipShorterThanTheStoryIsNeverTakenInSilence()
    {
        await using var vKit = await ShortKitAsync();
        var vMake = vKit.Generation.Make;
        vKit.Generation.Make = (aRequest, aFiles, aPath) => vMake(aRequest.Task == GenerationTaskType.ImageToVideo ? aRequest with { Settings = aRequest.Settings with { Seconds = 2 } } : aRequest, aFiles, aPath);

        await vKit.MakeAsync(Long, false);

        var vReel = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.Failed, vReel.State);
        Assert.Contains("Test Short Moving made 4 seconds and the story gives it 9", vReel.Message, StringComparison.Ordinal);
        Assert.Empty(vKit.Films.Composer.Calls);
    }

    [Fact]
    public async Task ALongHeardVoiceGetsASilentShotInPartsAsLongAsTheVoice()
    {
        await using var vKit = await ShortKitAsync();
        const string vWords = "By the time you read this letter I am far out at sea and the harbour lights are gone from my window";

        await vKit.MakeAsync(SixShots.Replace("Seconds: 6", $"Dev: \"{vWords}\"", StringComparison.Ordinal), false);

        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        Assert.Equal(2, vKit.Generation.Of(GenerationTaskType.ImageToVideo).Count);
        Assert.True(Assert.Single(vKit.Films.Composer.Calls).Segments[1].Seconds >= vKit.Voice.Seconds(vWords), "the shot is as long as its voice");
    }

    [Theory]
    [InlineData(1, 2, 2)]
    [InlineData(2, 3, 3)]
    [InlineData(9, 3, 2)]
    public async Task ASilentShotWhosePictureJumpsIsMadeAgainAtMostTwiceAndTheBestIsKept(int aBroken, int aMade, int aKept)
    {
        await using var vKit = await LocalKit.StartAsync();
        // Tries that stay broken jump by 40, 25 and 60: the second is the best of them.
        vKit.Media.Jumps = aLook => aLook <= aBroken ? new[] { 40, 25, 60 }[aLook - 1] : 0;

        await vKit.MakeAsync(SixShots, false);

        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        var vTries = vKit.Generation.Of(GenerationTaskType.ImageToVideo);
        Assert.Equal(aMade, vTries.Count);
        Assert.Equal(aMade, vTries.Select(aTry => aTry.Seed).Distinct().Count());
        // Each stand-in clip carries its own number as a hum, so the kept one is known by it.
        Assert.Equal(aKept, vKit.KeptTry(vReel));
        Assert.Equal(aBroken > 2, vReel.Scenes[1].Note.Contains("slid or jumped on all 3 tries; the best one is kept", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnAgreementTakenBackBetweenTwoPartsStopsTheShotThere()
    {
        await using var vKit = await ShortKitAsync();
        var vMira = await vKit.AddRealAsync("Mira", "a photo of Mira", true);
        vKit.Generation.Before = async (aRequest, _) =>
        {
            if (aRequest.Label.EndsWith("part 1 of 2", StringComparison.Ordinal))
            {
                await vKit.BreakAsync(vMira, "withdrawn");
            }
        };

        await vKit.MakeAsync(Long, false);

        Assert.Equal(CartoonStates.Failed, (await vKit.OnlyAsync()).State);
        Assert.Contains("only the cartoon look can be used", (await vKit.OnlyAsync()).Message, StringComparison.Ordinal);
        Assert.DoesNotContain(vKit.Generation.Asked, aRequest => aRequest.Label.EndsWith("part 2 of 2", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("withdrawn", 1)]
    [InlineData("other photo", 1)]
    [InlineData("withdrawn", 2)]
    public async Task ASecondPersonOnASilentShotIsAskedForWhenTheQueueLetsItInAndNothingIsMade(string aChange, int aPart)
    {
        await using var vKit = await ShortKitAsync();
        var vMira = await vKit.AddRealAsync("Mira", "a photo of Mira", true);
        var vDev = await vKit.AddRealAsync("Dev", "a photo of Dev", true);
        // The clip goes with one picture, and that picture names Mira only. Dev changes while the job waits, once for the first and once for the second part.
        vKit.Generation.Before = async (aRequest, _) =>
        {
            if (aRequest.Label.EndsWith($"part {aPart} of 2", StringComparison.Ordinal))
            {
                await vKit.BreakAsync(vDev, aChange);
            }
        };

        await vKit.MakeAsync(BothIn(Long), false);

        var vReel = await vKit.OnlyAsync();
        Assert.Equal((CartoonStates.Failed, CartoonStates.Failed), (vReel.State, vReel.Scenes[1].State));
        Assert.Contains("Dev is from a photo", vReel.Message, StringComparison.Ordinal);
        var vAssets = vKit.Films.Engine.Host.Services.GetRequiredService<IAssetRepository>();
        Assert.Equal(aPart - 1, vKit.Generation.Made.Count(aRequest => aRequest.Task == GenerationTaskType.ImageToVideo));
        Assert.Equal(aPart - 1, (await vAssets.ListAsync(new AssetFilterRequest { Kind = "video", PageSize = 50 }, cUser)).Items.Count(aAsset => aAsset.ModelId == LocalFakes.ShortMoving.VersionId));
        Assert.Empty(vKit.Films.Composer.Calls);
        // The picture that went along says itself whom it shows.
        var vStart = Assert.Single(vKit.Generation.Of(GenerationTaskType.ImageToVideo)[^1].References);
        var vOnIt = DepictedPeople.Of(await vAssets.GetAsync(vStart.AssetId, cUser));
        Assert.Equal([vMira, vDev], vOnIt.Select(aOne => aOne.CharacterId));
        Assert.All(vOnIt, aOne => Assert.True(aOne is { IsReal: true, PhotoHash.Length: 64 }));
    }

    [Fact]
    public async Task ASilentShotWithTwoPeopleWhoAgreedIsMade()
    {
        await using var vKit = await ShortKitAsync();
        await vKit.AddRealAsync("Mira", "a photo of Mira", true);
        await vKit.AddRealAsync("Dev", "a photo of Dev", true);

        await vKit.MakeAsync(BothIn(Long), false);

        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
        Assert.Equal(2, vKit.Generation.Made.Count(aRequest => aRequest.Task == GenerationTaskType.ImageToVideo));
        // The finished film says whom it shows and from which photo, so it is asked for again when it is used for something else.
        var vFilm = await vKit.Films.Engine.Host.Services.GetRequiredService<IAssetRepository>().GetAsync((await vKit.OnlyAsync()).VideoAssetId!.Value, cUser);
        Assert.Equal(new[] { "a photo of Dev", "a photo of Mira" }.Select(aPhoto => LocalFakes.HashOf(Encoding.UTF8.GetBytes(aPhoto))).Order(), DepictedPeople.Of(vFilm).Where(aOne => aOne.IsReal).Select(aOne => aOne.PhotoHash).Order());
    }

    [Fact]
    public async Task EachPartOfALongSilentShotGetsItsOwnActionAndThePlanShowsTheSameWords()
    {
        await using var vKit = await ShortKitAsync();
        var vStory = Long.Replace("Mira sits down on the bench and pulls her scarf closer.", "Mira sits down on the bench and pulls her scarf closer. She breathes out slowly.", StringComparison.Ordinal);

        var vPlan = (await vKit.Films.Maker.PlanAsync(LocalKit.Ask(vStory, false), cUser)).Parts;
        await vKit.MakeAsync(vStory, false);

        Assert.Equal("Shot 2 lasts 9 seconds and is made in 2 parts. Each part starts from the last picture of the one before.\nShot 2, part 1: Mira sits down on the bench and pulls her scarf closer.\nShot 2, part 2: She breathes out slowly.", vPlan);
        var vWords = vKit.Generation.Of(GenerationTaskType.ImageToVideo).Select(aPart => aPart.Prompt).ToList();
        Assert.Equal(2, vWords.Count);
        Assert.Contains("Mira sits down on the bench", vWords[0], StringComparison.Ordinal);
        Assert.DoesNotContain("breathes out", vWords[0], StringComparison.Ordinal);
        Assert.Contains("She breathes out slowly", vWords[1], StringComparison.Ordinal);
        Assert.DoesNotContain("sits down", vWords[1], StringComparison.Ordinal);
        Assert.All(vWords, aText => Assert.Contains("every mouth stays closed", aText, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Mira waits.", 1, "Mira waits.")]
    [InlineData("Mira sits down. She breathes out. She looks up.", 2, "Mira sits down. She breathes out.|She looks up.")]
    [InlineData("Mr. Rao stands up, then walks to the door.", 2, "Mr. Rao stands up.|Then walks to the door.")]
    [InlineData("\u092e\u0940\u0930\u093e \u092c\u0948\u0920\u0924\u0940 \u0939\u0948\u0964 \u0935\u0939 \u0926\u0947\u0916\u0924\u0940 \u0939\u0948\u0964", 2, "\u092e\u0940\u0930\u093e \u092c\u0948\u0920\u0924\u0940 \u0939\u0948\u0964|\u0935\u0939 \u0926\u0947\u0916\u0924\u0940 \u0939\u0948\u0964")]
    [InlineData("Mira sits down", 2, "Only the beginning of this movement: Mira sits down.|This movement has begun already. From here it goes on to its end and does not start again: Mira sits down.")]
    [InlineData("Mira sits down.", 3, "Only the beginning of this movement: Mira sits down.|This movement has begun already. From here it goes on, does not start again and does not end yet: Mira sits down.|This movement has begun already. From here it goes on to its end and does not start again: Mira sits down.")]
    [InlineData("", 2, "|")]
    public void AnActionIsSharedOutOverThePartsInItsOrder(string aAction, int aParts, string aWords)
        => Assert.Equal(aWords.Split('|'), TrStudio.Engine.Domain.Film.Local.SilentParts.Actions(aAction, aParts));

    [Theory]
    [InlineData("", "Mira sits down. She breathes out. An empty tram stop at night.", "Mira sits down. An empty tram stop at night.|She breathes out. An empty tram stop at night.")]
    [InlineData("", "An empty tram stop at night. Mira sits down.", "Only the beginning of this movement: Mira sits down. An empty tram stop at night.|This movement has begun already. From here it goes on to its end and does not start again: Mira sits down. An empty tram stop at night.")]
    [InlineData("", "The door opens. The lamp goes off.", "The door opens.|The lamp goes off.")]
    [InlineData("A tram stop.", "Mira sits down. The lamp goes off.", "Mira sits down.|The lamp goes off.")]
    public void APlaceInsideTheActionStaysWithEveryPart(string aPlace, string aAction, string aWords)
        => Assert.Equal(aWords.Split('|'), TrStudio.Engine.Domain.Film.Local.SilentParts.Actions(new CartoonScene { People = ["Mira"], Place = aPlace, Action = aAction }, 2));

    private static string BothIn(string aStory)
    {
        var vAt = aStory.IndexOf("People: Mira\n", aStory.IndexOf("Scene 2", StringComparison.Ordinal), StringComparison.Ordinal);
        return aStory.Remove(vAt, "People: Mira\n".Length).Insert(vAt, "People: Mira, Dev\n");
    }

    [Fact]
    public async Task ThePlanShowsFourStepsAndStartsNothing()
    {
        await using var vKit = await LocalKit.StartAsync();

        var vPlan = await vKit.Films.Maker.PlanAsync(LocalKit.Ask(SixShots, false), cUser);

        Assert.Equal(["Story", "Sheets", "Shots", "Film"], vPlan.Steps.Select(aStep => aStep.Name));
        Assert.Equal(["read", "4 planned", "6 planned"], vPlan.Steps.Take(3).Select(aStep => aStep.Text));
        Assert.StartsWith("about ", vPlan.Steps[3].Text, StringComparison.Ordinal);
        Assert.Equal(["Mira", "Dev"], vPlan.People);
        Assert.Empty(vPlan.Missing);
        vKit.Library.Versions.Remove(LocalFakes.Moving);
        Assert.Equal("Silent shots need a video version that starts from a picture. Get one in Model Library; nothing was started.", (await vKit.Films.Maker.PlanAsync(LocalKit.Ask(SixShots, false), cUser)).Missing);
        Assert.Empty(vKit.Generation.Asked);
        Assert.Equal(StudioVoiceState.Stopped, vKit.Voice.Status.State);
        Assert.Empty(await vKit.Films.Maker.ListAsync(cUser));

        await vKit.MakeAsync(SixShots.Replace("Seconds: 6", "Mira: \"It is cold.\"", StringComparison.Ordinal), false);
        var vSteps = (await vKit.Films.Maker.StepsAsync((await vKit.OnlyAsync()).Id, cUser))!;
        Assert.All(vSteps.Steps, aStep => Assert.Equal("done", aStep.State));
        Assert.Equal(FilmMadeOn.Local, vSteps.MadeOn);
        Assert.Null(await vKit.Films.Maker.StepsAsync((await vKit.OnlyAsync()).Id, "someone-else"));
    }

    [Fact]
    public async Task ASavedRealisticPersonGivesTheirPictureAndARealOneNeedsTheirAgreement()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vPhoto = await vKit.AddRealAsync("Dev", "photo of Dev", aAgreed: true);

        await vKit.MakeAsync(SixShots, false);

        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
        var vDev = vKit.Generation.Of(GenerationTaskType.ImageToImage).Where(aRequest => aRequest.References.Any(aReference => aReference.Sha256 == LocalFakes.HashOf(Encoding.UTF8.GetBytes("photo of Dev")))).ToList();
        Assert.NotEmpty(vDev);
        // Every picture that shows Dev says so, down to the clips: no engine takes a real face for an invented one.
        Assert.All(vKit.Generation.Asked.Where(aRequest => aRequest.Label.Contains("scene 5", StringComparison.Ordinal)), aRequest =>
            Assert.Contains(aRequest.References, aReference => aReference.CharacterId == vPhoto && aReference.PersonName == "Dev"));
        Assert.All(vKit.Generation.Asked.Where(aRequest => aRequest.Label.Contains("scene 1", StringComparison.Ordinal)), aRequest =>
            Assert.DoesNotContain(aRequest.References, aReference => aReference.PersonName is not null));
    }

    [Theory]
    [InlineData("never")]
    [InlineData("withdrawn")]
    [InlineData("other photo")]
    [InlineData("age chosen again")]
    [InlineData("under 18")]
    public async Task WithoutAdultAndACurrentAgreementNoRealisticFilmStarts(string aWhy)
    {
        await using var vKit = await LocalKit.StartAsync();
        var vDev = await vKit.AddRealAsync("Dev", "photo of Dev", aWhy != "never");
        await vKit.BreakAsync(vDev, aWhy);

        var vAnswer = await vKit.MakeAsync(SixShots, false);

        Assert.Null(vAnswer.Reel);
        Assert.Contains("Dev", vAnswer.Problem, StringComparison.Ordinal);
        Assert.Contains("only the cartoon look can be used", vAnswer.Problem, StringComparison.Ordinal);
        Assert.Contains("only the cartoon look can be used", (await vKit.Films.Maker.PlanAsync(LocalKit.Ask(SixShots, false), cUser)).Missing, StringComparison.Ordinal);
        Assert.Empty(vKit.Generation.Asked);
    }

    [Fact]
    public async Task AnAgreementTakenBackInTheMiddleStopsTheFilmAndNoFurtherShotShowsThatPerson()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vDev = await vKit.AddRealAsync("Dev", "photo of Dev", true);
        vKit.Generation.Before = async (aRequest, _) =>
        {
            if (aRequest.Label.EndsWith("scene 2", StringComparison.Ordinal))
            {
                await vKit.BreakAsync(vDev, "withdrawn");
            }
        };

        await vKit.MakeAsync(SixShots, false);

        var vReel = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.Failed, vReel.State);
        Assert.DoesNotContain(vKit.Generation.Asked, aRequest => aRequest.Label.Contains("scene 3", StringComparison.Ordinal) || aRequest.Label.Contains("scene 5", StringComparison.Ordinal));
        Assert.Contains("agreed", vReel.Scenes.Single(aScene => aScene.Number == 3).Note, StringComparison.Ordinal);
        // The same story goes on neither by the button nor by one scene made again.
        Assert.Contains("only the cartoon look", (await vKit.MakeAsync(SixShots, false)).Problem, StringComparison.Ordinal);
        Assert.Contains("only the cartoon look", (await vKit.Films.Maker.AgainAsync(vReel.Id, 1, "too dark", cUser, aMadeOn: FilmMadeOn.Local)).Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("nothing")]
    [InlineData("other photo and agreed to")]
    [InlineData("deleted")]
    public async Task AFilmGoesOnOnlyWithThePhotoItWasBegunWith(string aChange)
    {
        await using var vKit = await LocalKit.StartAsync();
        var vDev = await vKit.AddRealAsync("Dev", "photo of Dev", true);
        vKit.Generation.Before = async (aRequest, _) =>
        {
            if (aRequest.Label.EndsWith("scene 4", StringComparison.Ordinal))
            {
                await vKit.BreakAsync(vDev, "withdrawn");
            }
        };
        await vKit.MakeAsync(SixShots, false);
        Assert.Equal(CartoonStates.Failed, (await vKit.OnlyAsync()).State);
        vKit.Generation.Before = (_, _) => Task.CompletedTask;
        await Task.Delay(5);
        await vKit.BreakAsync(vDev, aChange == "nothing" ? "agreed again" : aChange);
        var vAsked = vKit.Generation.Asked.Count;

        var vAnswer = await vKit.MakeAsync(SixShots, false);

        var vReel = await vKit.OnlyAsync();
        if (aChange == "nothing")
        {
            Assert.True(vReel.State == CartoonStates.Ready, vAnswer.Problem + vReel.Message);
            return;
        }

        // Its sheets and its finished scenes show Dev from the photo of before; the agreement to the new one does not cover them.
        Assert.NotEqual(CartoonStates.Ready, vReel.State);
        Assert.Contains("begun with", vAnswer.Problem + vReel.Message, StringComparison.Ordinal);
        Assert.Equal(vAsked, vKit.Generation.Asked.Count);
    }

    [Fact]
    public async Task ThePickedPersonIsUsedForTheStorysNameAndACartoonOneIsRefused()
    {
        await using var vKit = await LocalKit.StartAsync();
        var vNoor = await vKit.AddInventedAsync("Noor", CharacterRealism.Photoreal);
        var vToon = await vKit.AddInventedAsync("Bunny", CharacterRealism.Stylized);

        var vRefused = await vKit.MakeAsync(LocalKit.Ask(SixShots, false) with { Cast = new() { ["Mira"] = vToon } });
        Assert.Contains("Bunny is a cartoon character", vRefused.Problem, StringComparison.Ordinal);
        await vKit.MakeAsync(LocalKit.Ask(SixShots, false) with { Cast = new() { ["Mira"] = vNoor } });

        Assert.True((await vKit.OnlyAsync()).State == CartoonStates.Ready, (await vKit.OnlyAsync()).Message);
        Assert.Contains(vKit.Generation.Asked, aRequest => aRequest.References.Any(aReference => aReference.CharacterId == vNoor));
        Assert.DoesNotContain(vKit.Generation.Asked, aRequest => aRequest.References.Any(aReference => aReference.PersonName is not null));
    }

    [Fact]
    public async Task ADifferentWayIsNeverTakenInSilence()
    {
        await using var vKit = await LocalKit.StartAsync(aWithEngines: false);

        var vAnswer = await vKit.MakeAsync(SixShots, true);

        Assert.Equal("TrStudio's own film engines are not in this build. Choose another computer under Made on; nothing was started.", vAnswer.Problem);
        Assert.Empty(vKit.Films.Studio.Log);
        await Assert.ThrowsAsync<ArgumentException>(() => vKit.Films.Maker.MakeAsync(LocalKit.Ask(SixShots, true) with { MadeOn = "somewhere" }, cUser));
    }

    [Fact]
    public async Task ARealClipsPicturesAreReadAndABrokenMovementIsToldFromAGoodOne()
    {
        var vFfmpeg = new TrStudio.Engine.Domain.Video.FfmpegRunner(Microsoft.Extensions.Logging.Abstractions.NullLogger<TrStudio.Engine.Domain.Video.FfmpegRunner>.Instance);
        Assert.True(vFfmpeg.IsAvailable, "ffmpeg is needed on this computer for this test");
        var vFolder = Directory.CreateTempSubdirectory("trstudio-frames-test-").FullName;
        try
        {
            // Two seconds of grey with a small box that moves; in the broken one the whole picture is white for three pictures in the middle.
            var (vGood, vBroken) = (Path.Combine(vFolder, "good.mp4"), Path.Combine(vFolder, "broken.mp4"));
            const string cBox = "drawbox=x='mod(t*90,200)':y=300:w=30:h=30:color=red:t=fill";
            await vFfmpeg.RunAsync($"-y -v error -f lavfi -i color=c=gray:s=240x432:r=24:d=2 -vf \"{cBox}\" -c:v libx264 -pix_fmt yuv420p \"{vGood}\"");
            await vFfmpeg.RunAsync($"-y -v error -f lavfi -i color=c=gray:s=240x432:r=24:d=2 -vf \"{cBox},drawbox=x=0:y=0:w=iw:h=ih:color=white:t=fill:enable='between(n,20,22)',drawbox=x=0:y=0:w=iw:h=ih:color=blue:t=fill:enable='eq(n,47)'\" -c:v libx264 -pix_fmt yuv420p \"{vBroken}\"");
            var vMedia = new FfmpegCartoonMedia(vFfmpeg);
            async Task<(double Score, CartoonFrames Frames)> LookAsync(string aPath)
            {
                var vFrames = (await vMedia.FramesAsync(aPath, TrStudio.Engine.Domain.Film.Clips.ClipWatch.Width, TrStudio.Engine.Domain.Film.Clips.ClipWatch.Height))!;
                return (TrStudio.Engine.Domain.Film.Clips.ClipWatch.Score(vFrames.Small, [vFrames.Small.Count - 1]), vFrames);
            }

            var (vGoodLook, vBrokenLook) = (await LookAsync(vGood), await LookAsync(vBroken));

            Assert.Equal((48, 48), (vGoodLook.Frames.Small.Count, vBrokenLook.Frames.Small.Count));
            Assert.InRange(vGoodLook.Score, 0, 0.5);
            Assert.True(vBrokenLook.Score > TrStudio.Engine.Domain.Film.Clips.ClipWatch.Limit, $"scored {vBrokenLook.Score}");
            // Only the very last picture is blue, so it is that one and not one shortly before it.
            using var vLast = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgb24>(vBrokenLook.Frames.Last);
            Assert.Equal((240, 432), (vLast.Width, vLast.Height));
            Assert.True(vLast[120, 100] is { B: > 200, R: < 60 }, vLast[120, 100].ToString());
            Assert.Null(await vMedia.FramesAsync(Path.Combine(vFolder, "none.mp4"), 72, 128));
        }
        finally
        {
            Directory.Delete(vFolder, true);
        }
    }

    /// <summary>The films' own test kit with the engines of this Mac put in, and a guard that no address is called.</summary>
    internal sealed class LocalKit : IAsyncDisposable
    {
        public required CartoonKit Films { get; init; }

        public required FakeLocalLibrary Library { get; init; }

        public required FakeLocalGeneration Generation { get; init; }

        public required FakeLocalVoice Voice { get; init; }

        public FakeLocalMedia Media => (FakeLocalMedia)Films.Engine.Host.Services.GetRequiredService<ICartoonMedia>();

        public required FakeLocalJoiner Joiner { get; init; }

        /// <summary>Which try of the silent shot the film holds, by the loudness its stand-in clip was given.</summary>
        public int KeptTry(CartoonReelView aReel)
        {
            var vClip = Films.Composer.Calls[^1].Segments[aReel.Scenes.ToList().FindIndex(aScene => aScene.Number == 2)].ClipPath!;
            return (int)Math.Round(CartoonSound.ReadMono(File.ReadAllBytes(vClip)).Samples.Max() * 1000);
        }

        public static async Task<LocalKit> StartAsync(string? aFolder = null, bool aWithEngines = true, FakeLocalVoice? aVoice = null)
        {
            var vLibrary = new FakeLocalLibrary();
            var vVoice = aVoice ?? new FakeLocalVoice();
            CartoonKit? vFilms = null;
            var vJoiner = new FakeLocalJoiner();
            var vGeneration = new FakeLocalGeneration(() => vFilms!.Engine.Host.Services.GetRequiredService<IAssetRepository>(), () => vFilms!.Engine.Folder);
            vFilms = await CartoonKit.StartAsync(aFolder, aConfigure: aServices =>
            {
                aServices.Replace(ServiceDescriptor.Singleton<ICartoonMedia>(aProvider => new FakeLocalMedia((FakeCartoonComposer)aProvider.GetRequiredService<TrStudio.Engine.Domain.Episodes.IEpisodeComposer>())));
                aServices.Replace(ServiceDescriptor.Singleton<TrStudio.Engine.Domain.Video.IClipJoiner>(vJoiner));
                aServices.RemoveAll<IStudioModelLibrary>();
                aServices.RemoveAll<IStudioGenerationService>();
                aServices.RemoveAll<IStudioVoiceService>();
                if (aWithEngines)
                {
                    aServices.AddSingleton<IStudioModelLibrary>(vLibrary);
                    aServices.AddSingleton<IStudioGenerationService>(vGeneration);
                    aServices.AddSingleton<IStudioVoiceService>(vVoice);
                }

                // A writer that asks a text model has no place here.
                aServices.Replace(ServiceDescriptor.Singleton<IFilmWriter>(new NoWriter()));
                aServices.Replace(ServiceDescriptor.Singleton<IFilmPictures>(new NoPictures()));
            });
            vGeneration.Refusal = (aRequest, aUser) => LocalFakes.RefusalAsync(vFilms.Engine.Host.Services, aRequest, aUser);
            return new LocalKit { Films = vFilms, Library = vLibrary, Generation = vGeneration, Voice = vVoice, Joiner = vJoiner };
        }

        public static FilmMakeRequest Ask(string aText, bool aCartoon) => new() { Text = aText, Cartoon = aCartoon, MadeOn = FilmMadeOn.Local };

        public Task<CartoonAnswer> MakeAsync(string aText, bool aCartoon) => MakeAsync(Ask(aText, aCartoon));

        public async Task<CartoonAnswer> MakeAsync(FilmMakeRequest aRequest)
        {
            // The cartoon look takes its people from Characters; the realistic one makes up whoever is not saved.
            if (aRequest.Cartoon == true && (await Films.Engine.Host.Services.GetRequiredService<ICharacterRepository>().ListAsync(cUser)).Count == 0)
            {
                await Films.AddAsync("Mira", "a woman of 34 with a short black bob", aVoice: false);
                await Films.AddAsync("Dev", "a man of 41 with a trimmed beard", aVoice: false);
            }

            var vAnswer = await Films.Maker.MakeAsync(aRequest, cUser);
            await Films.Maker.IdleAsync();
            return vAnswer;
        }

        public Task<CartoonReelView> OnlyAsync() => Films.OnlyAsync();

        /// <summary>The saved sheets and shots of the one film.</summary>
        public async Task<FilmResult?> PlanOfAsync() => await Films.Engine.Host.Services.GetRequiredService<FilmPlanner>().OpenAsync(FilmPlanner.Key(cUser, (await OnlyAsync()).Id), CancellationToken.None);

        public async Task<Guid> AddRealAsync(string aName, string aPhoto, bool aAgreed)
        {
            var vServices = Films.Engine.Host.Services;
            var vId = Guid.NewGuid();
            await vServices.GetRequiredService<ICharacterRepository>().InsertAsync(new Character
            {
                CharacterId = vId, UserId = cUser, Name = aName, Description = "a man of 41 with a trimmed beard", Realism = CharacterRealism.Photoreal, IsRealPerson = true,
                ReferenceAssetsJson = "[]", CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
            });
            await PhotoAsync(vId, aPhoto);
            if (aAgreed)
            {
                var vCard = vServices.GetRequiredService<CharacterLikenessService>();
                Assert.True((await vCard.AgreeAsync(vId, (await vCard.GetAsync(vId, cUser)).PhotoHash, true, true, cUser)).Allowed);
            }

            return vId;
        }

        public async Task BreakAsync(Guid aCharacterId, string aWhy)
        {
            var vServices = Films.Engine.Host.Services;
            var vCharacters = vServices.GetRequiredService<ICharacterRepository>();
            switch (aWhy)
            {
                case "withdrawn":
                    await Task.Delay(5);
                    Assert.False((await vServices.GetRequiredService<CharacterLikenessService>().WithdrawAsync(aCharacterId, cUser)).Allowed);
                    break;
                case "other photo":
                    await PhotoAsync(aCharacterId, "another photo of Dev");
                    break;
                case "other photo and agreed to" or "agreed again":
                    if (aWhy != "agreed again")
                    {
                        await PhotoAsync(aCharacterId, "another photo of Dev");
                    }

                    var vCard = vServices.GetRequiredService<CharacterLikenessService>();
                    Assert.True((await vCard.AgreeAsync(aCharacterId, (await vCard.GetAsync(aCharacterId, cUser)).PhotoHash, true, true, cUser)).Allowed);
                    break;
                case "deleted":
                    await vCharacters.DeleteAsync(aCharacterId, cUser);
                    break;
                case "age chosen again" or "under 18":
                    await Task.Delay(5);
                    var vCharacter = (await vCharacters.GetAsync(aCharacterId, cUser))!;
                    (vCharacter.AgeChoice, vCharacter.AgeChosenUtc) = (aWhy == "under 18" ? CharacterAge.Under18 : CharacterAge.Adult, DateTime.UtcNow);
                    await vCharacters.UpdateAsync(vCharacter, cUser);
                    break;
            }
        }

        public async Task<Guid> AddInventedAsync(string aName, CharacterRealism aLook)
        {
            var vId = Guid.NewGuid();
            await Films.Engine.Host.Services.GetRequiredService<ICharacterRepository>().InsertAsync(new Character
            {
                CharacterId = vId, UserId = cUser, Name = aName, Description = "a woman of 34 with a short black bob", Realism = aLook,
                ReferenceAssetsJson = JsonSerializer.Serialize(new[] { await KeepAsync("made-up picture of " + aName) }), CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
            });
            return vId;
        }

        private async Task PhotoAsync(Guid aCharacterId, string aPhoto)
        {
            var vCharacters = Films.Engine.Host.Services.GetRequiredService<ICharacterRepository>();
            var vPhoto = await KeepAsync(aPhoto);
            await vCharacters.SetPhotoAsync(aCharacterId, vPhoto, cUser);
            var vCharacter = (await vCharacters.GetAsync(aCharacterId, cUser))!;
            vCharacter.ReferenceAssetsJson = JsonSerializer.Serialize(new[] { vPhoto });
            await vCharacters.UpdateAsync(vCharacter, cUser);
        }

        private async Task<Guid> KeepAsync(string aContent)
        {
            var vId = Guid.NewGuid();
            var vPath = Path.Combine(Films.Engine.Folder, vId.ToString("N") + ".png");
            await File.WriteAllTextAsync(vPath, aContent);
            await Films.Engine.Host.Services.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset { AssetId = vId, UserId = cUser, Kind = "image", StoragePath = vPath, ModelId = "character-picture", CreatedUtc = DateTime.UtcNow });
            return vId;
        }

        public ValueTask DisposeAsync() => Films.DisposeAsync();
    }

    private sealed class NoWriter : IFilmWriter
    {
        public Task<FilmDraft> WriteAsync(string aStory, List<FilmSubject>? aSubjects, string aCamera, FilmSequence? aRedo, CancellationToken aStop, FilmSettings? aSettings = null)
            => throw new InvalidOperationException("The text model was asked.");
    }

    private sealed class NoPictures : IFilmPictures
    {
        public Task<byte[]> MakeAsync(FilmSubject aSubject, FilmView aView, byte[]? aReference, CancellationToken aStop) => throw new InvalidOperationException("ComfyUI was asked.");
    }
}
