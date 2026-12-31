using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>Make cartoon from the story to the finished file, with stand-ins for every program (phase 5).</summary>
public sealed class CartoonMakerTests
{
    [Fact(DisplayName = "REQ-FN-175 SendsThirtySixScenesAndFortyLinesInOrder")]
    public async Task SendsThirtySixScenesAndFortyLinesInOrder()
    {
        await using var vKit = await CartoonKit.StartAsync();
        await vKit.AddAsync("Gopi", "a blue shirt");
        await vKit.AddAsync("Tara", "a yellow frock");
        // 36 scenes and 40 lines: scenes 5, 10, 15, 20, 25 and 30 have two lines, scenes 7 and 14 have none.
        var vLine = 0;
        string Next(string aBy) => $"{aBy} tells number{++vLine} about thing{vLine * 7}";
        var vScenes = Enumerable.Range(1, 36).Select(aNumber => new
        {
            people = aNumber % 3 == 0 ? new[] { "Tara", "Gopi" } : aNumber % 5 == 0 ? new[] { "Gopi", "Tara" } : new[] { "Gopi" },
            place = $"place-{aNumber} by the river",
            staging = $"hands-{aNumber} on the table",
            props = $"prop-{aNumber}",
            action = $"action-{aNumber} happens",
            lines = aNumber is 7 or 14 ? Array.Empty<string[]>() : aNumber % 5 == 0 && aNumber <= 30
                ? new[] { new[] { "Gopi", Next("Gopi") }, new[] { "Tara", Next("Tara") } }
                : new[] { new[] { "Gopi", Next("Gopi") } }
        }).ToList();
        Assert.Equal(40, vLine);

        var vAnswer = await vKit.MakeAsync(JsonSerializer.Serialize(new { title = "Long story", language = "English", scenes = vScenes }), "long.json");

        Assert.Equal(string.Empty, vAnswer.Problem);
        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        Assert.Equal(36, vKit.Studio.Clips.Count);
        for (var vIndex = 0; vIndex < 36; vIndex++)
        {
            var vRequest = vKit.Studio.Clips[vIndex];
            var vScene = vScenes[vIndex];
            foreach (var vPart in new[] { vScene.place, vScene.staging, vScene.props, vScene.action }.Concat(vScene.lines.Select(aLine => $"\"{aLine[1]}\"")))
            {
                Assert.Contains(vPart, vRequest.Prompt, StringComparison.Ordinal);
            }

            Assert.Equal(vScene.people.Select(aName => "picture of " + aName), vRequest.ReferenceImages.Take(vScene.people.Length).Select(File.ReadAllText));
            Assert.Equal(new[] { "location_set-0.png", "prop_object-0.png" }, vRequest.ReferenceImages.Skip(vScene.people.Length).Select(Path.GetFileName));
            Assert.Equal(vScene.lines.Length, vRequest.ReferenceAudio.Count);
        }

        // Every line once, in the story's order, and all of them before the first clip.
        Assert.Equal(vScenes.SelectMany(aScene => aScene.lines).Select(aLine => aLine[1]), vKit.Studio.Spoken.Select(aItem => aItem.Words));
        Assert.True(vKit.Studio.Log.FindLastIndex(aItem => aItem.StartsWith("speak", StringComparison.Ordinal)) < vKit.Studio.Log.IndexOf("clip"));
        // Every scene is in the joined file, then the closing picture.
        Assert.Equal(37, Assert.Single(vKit.Composer.Calls).Segments.Count);
        Assert.NotNull(vKit.Composer.Calls[0].Segments[^1].PicturePath);
    }

    [Fact(DisplayName = "REQ-FN-175 GivesEachSpeakerTheirOwnLineAndAListenerNone")]
    public async Task GivesEachSpeakerTheirOwnLineAndAListenerNone()
    {
        await using var vKit = await PairAsync();
        var vStory = JsonSerializer.Serialize(new { title = "x", language = "Hindi", scenes = new[] { new { people = new[] { "Gopi", "Tara" }, action = "Tara shows the kite.", lines = new[] { new[] { "Tara", "यह लो पतंग" } } } } });
        await vKit.MakeAsync(CartoonKit.TwoScenes());
        await vKit.MakeAsync(vStory);

        var vSecond = vKit.Studio.Clips[1];
        Assert.Contains("the voice of Tara, the same voice and the same words as Audio 2, saying once in Hindi: \"यह लो तुम्हारी पतंग\"", vSecond.Prompt, StringComparison.Ordinal);
        Assert.Contains("Then the voice of Gopi, the same voice and the same words as Audio 1", vSecond.Prompt, StringComparison.Ordinal);
        Assert.Contains("Picture 2 is Tara", vSecond.Prompt, StringComparison.Ordinal);
        Assert.Contains("Tara: a green frock", vSecond.Prompt, StringComparison.Ordinal);
        // Line 2 is Tara's, line 3 is Gopi's; the sounds go in the order of the pictures.
        Assert.Equal(new[] { 3, 2 }, vKit.Studio.ClipSounds[1].Select(aSound => (int)Math.Round(CartoonSound.ReadMono(aSound).Samples[100] * 1000)));
        // Two lines of 2.5 s, about one second of room and the turn between them: 6.9 s, the next step of the program is 175 frames.
        Assert.Equal(175, vSecond.Frames);
        Assert.Equal(90, vKit.Studio.Clips[0].Frames);

        var vListening = vKit.Studio.Clips[2];
        Assert.Single(vListening.ReferenceAudio);
        Assert.Contains("Gopi only listens and keeps the mouth closed", vListening.Prompt, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-179 TellsAnUnknownNameBeforeAnythingIsMade")]
    public async Task TellsAnUnknownNameBeforeAnythingIsMade()
    {
        await using var vKit = await CartoonKit.StartAsync();
        await vKit.AddAsync("Gopi (The Lost Kite)", "a blue shirt");
        var vAnswer = await vKit.MakeAsync(CartoonKit.TwoScenes());
        Assert.Equal("Tara is not in Characters. Add Tara there first; nothing was made.", vAnswer.Problem);
        Assert.Empty(vKit.Studio.Log);
        Assert.Empty(await vKit.Maker.ListAsync(CartoonKit.UserId));
    }

    [Fact(DisplayName = "REQ-FN-180 SpeaksFromTheKeptSampleAndTellsWhoHasNoVoice")]
    public async Task SpeaksFromTheKeptSampleAndTellsWhoHasNoVoice()
    {
        await using var vKit = await CartoonKit.StartAsync();
        await vKit.AddAsync("Gopi", "a blue shirt");
        await vKit.AddAsync("Tara", "a yellow frock", aVoice: false);
        Assert.Contains("Tara speaks in the story but has no voice", (await vKit.MakeAsync(CartoonKit.TwoScenes())).Problem, StringComparison.Ordinal);

        await using var vOther = await PairAsync();
        await vOther.MakeAsync(CartoonKit.TwoScenes());
        Assert.Equal(new[] { "voice of Gopi", "voice of Tara", "voice of Gopi" }, vOther.Studio.Spoken.Select(aItem => System.Text.Encoding.UTF8.GetString(aItem.Sample)));
    }

    [Fact(DisplayName = "REQ-FN-173 SaysInOneLineThatNoTextModelIsChosen")]
    public async Task SaysInOneLineThatNoTextModelIsChosen()
    {
        await using var vKit = await PairAsync();
        Assert.StartsWith("No text model is chosen", (await vKit.MakeAsync("Gopi lost his kite. Tara found it.")).Problem, StringComparison.Ordinal);
        Assert.Empty(vKit.Studio.Log);
    }

    [Fact(DisplayName = "REQ-FN-173 TurnsPlainTextIntoScenesWithTheChosenModel")]
    public async Task TurnsPlainTextIntoScenesWithTheChosenModel()
    {
        await using var vKit = await PairAsync();
        vKit.Text.Model = StubTextModel.Create("Here it is:\n```json\n" + CartoonKit.TwoScenes() + "\n```");
        await vKit.MakeAsync("Gopi lost his kite. Tara found it.");
        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        Assert.Equal("The Lost Kite", vReel.Title);
        Assert.Equal(2, vKit.Studio.Clips.Count);
    }

    [Fact(DisplayName = "REQ-NFR-035 RefusesAnOnlineTextModel")]
    public async Task RefusesAnOnlineTextModel()
    {
        await using var vEngine = await Desktop.DesktopEngine.StartAsync();
        var vServices = vEngine.Host.Services;
        var vRegistry = vServices.GetRequiredService<IRegistryRepository>();
        var vSource = vServices.GetRequiredService<TrStudio.Engine.Domain.Rag.ITextModelSource>();
        var vRow = new RegistryModel { Id = "made-up-online", DisplayName = "Online", Task = GenerationTaskType.TextChat, AddedByUser = true, IsEnabled = true, Endpoint = "https://text.example.com/v1", ChatModel = "any" };
        await vRegistry.UpsertAsync(vRow);
        Assert.StartsWith("No text model is chosen", (await vSource.GetChosenLocalAsync()).Problem, StringComparison.Ordinal);
        await vServices.GetRequiredService<IAppSettingStore>().SetAsync(AppSettingStore.ScriptTextModelKey, vRow.Id);
        var vAnswer = await vSource.GetChosenLocalAsync();
        Assert.Null(vAnswer.Provider);
        Assert.Contains("online service", vAnswer.Problem, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-174 MakesNoSceneWhenALineStaysWrong")]
    public async Task MakesNoSceneWhenALineStaysWrong()
    {
        await using var vKit = await PairAsync();
        vKit.Studio.VoiceSays = (aCount, aWords) => aWords.StartsWith("यह", StringComparison.Ordinal) ? $"कुछ और ही बात {aCount}" : aWords;
        await vKit.MakeAsync(CartoonKit.TwoScenes());
        var vReel = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.Failed, vReel.State);
        Assert.StartsWith("Scene 2: Tara's line", vReel.Message, StringComparison.Ordinal);
        Assert.Empty(vKit.Studio.Clips);
        Assert.Equal(1 + CartoonMaker.Tries, vKit.Studio.Spoken.Count);
    }

    [Fact(DisplayName = "REQ-FN-176 CutsARepeatAtTheEndAndMakesOtherFaultsAgain")]
    public async Task CutsARepeatAtTheEndAndMakesOtherFaultsAgain()
    {
        await using var vKit = await PairAsync();
        // Clip 1 is said twice (cut); clip 2 misses a word and clip 3 is right.
        vKit.Studio.ClipSays = (aCount, aWords) => aCount == 0 ? $"{aWords} {aWords}" : aCount == 1 ? string.Join(' ', aWords.Split(' ').SkipLast(1)) : aWords;
        await vKit.MakeAsync(CartoonKit.TwoScenes());
        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
        Assert.Equal(new long[] { 42, 42, 43 }, vKit.Studio.Clips.Select(aClip => aClip.Seed));
        Assert.InRange(vKit.Composer.Calls[0].Segments[0].Seconds, 1.4, 1.7);
        Assert.Equal(5, vKit.Composer.Calls[0].Segments[1].Seconds);
    }

    [Fact(DisplayName = "REQ-FN-181 NamesTheFailedSceneAndDoesNotSayReady")]
    public async Task NamesTheFailedSceneAndDoesNotSayReady()
    {
        await using var vKit = await PairAsync();
        vKit.Studio.ClipSays = (aCount, aWords) => aCount == 0 ? aWords : "something else entirely";
        await vKit.MakeAsync(CartoonKit.TwoScenes());
        var vReel = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.Failed, vReel.State);
        Assert.StartsWith("Scene 2 could not be made right", vReel.Message, StringComparison.Ordinal);
        Assert.Null(vReel.VideoAssetId);
        Assert.Empty(vKit.Composer.Calls);
        Assert.Equal(1 + CartoonMaker.Tries, vKit.Studio.Clips.Count);

        // Pressed again: only the failed scene is tried, with new seeds.
        vKit.Studio.ClipSays = (_, aWords) => aWords;
        await vKit.MakeAsync(CartoonKit.TwoScenes());
        Assert.Equal(CartoonStates.Ready, (await vKit.OnlyAsync()).State);
        Assert.Equal(142, Assert.Single(vKit.Studio.Clips.Skip(5)).Seed);
        Assert.Equal(3, vKit.Studio.Spoken.Count);
    }

    [Fact(DisplayName = "REQ-FN-181 DoesNotSayReadyWhenTheFileIsShort")]
    public async Task DoesNotSayReadyWhenTheFileIsShort()
    {
        await using var vKit = await PairAsync();
        vKit.Media.FilmIsShortBy = 5;
        await vKit.MakeAsync(CartoonKit.TwoScenes());
        var vReel = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.Failed, vReel.State);
        Assert.StartsWith("The joined file is not right", vReel.Message, StringComparison.Ordinal);
        Assert.Null(vReel.VideoAssetId);
    }

    [Fact(DisplayName = "REQ-FN-181 SaysWhyThereIsNoTune")]
    public async Task SaysWhyThereIsNoTune()
    {
        await using var vKit = await PairAsync();
        vKit.Studio.TuneProblem = "ComfyUI is not running";
        await vKit.MakeAsync(CartoonKit.TwoScenes());
        var vReel = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.Ready, vReel.State);
        Assert.Equal("There is no tune in it: ComfyUI is not running.", vReel.Message);
    }

    [Fact(DisplayName = "REQ-FN-177 MakesOnlyTheNamedSceneAgainAndKeepsTheOldVideo")]
    public async Task MakesOnlyTheNamedSceneAgainAndKeepsTheOldVideo()
    {
        await using var vKit = await PairAsync();
        await vKit.MakeAsync(CartoonKit.TwoScenes());
        var vOld = await vKit.OnlyAsync();

        // The new clip never gets right: the old video stays, playable, and the scene is named.
        vKit.Studio.ClipSays = (_, _) => "something else entirely";
        Assert.Equal(string.Empty, (await vKit.Maker.AgainAsync(vOld.Id, 2, "the kite must be in her left hand", CartoonKit.UserId)).Problem);
        Assert.Equal(vOld.VideoAssetId, (await vKit.OnlyAsync()).VideoAssetId);
        await vKit.Maker.IdleAsync();
        var vFailed = await vKit.OnlyAsync();
        Assert.Equal((CartoonStates.Failed, vOld.VideoAssetId), (vFailed.State, vFailed.VideoAssetId));
        Assert.Equal("film 1", await File.ReadAllTextAsync(vOld.OutputPath!));
        Assert.Equal(2 + CartoonMaker.Tries, vKit.Studio.Clips.Count);
        Assert.All(vKit.Studio.Clips.Skip(2), aClip => Assert.Contains("Most important, get this right: the kite must be in her left hand.", aClip.Prompt, StringComparison.Ordinal));

        // Pressed again with a good clip: the new video takes the same file's place.
        vKit.Studio.ClipSays = (_, aWords) => aWords;
        await vKit.MakeAsync(CartoonKit.TwoScenes());
        var vNew = await vKit.OnlyAsync();
        Assert.Equal(CartoonStates.Ready, vNew.State);
        Assert.NotEqual(vOld.VideoAssetId, vNew.VideoAssetId);
        Assert.Equal(vOld.OutputPath, vNew.OutputPath);
        Assert.Equal("film 2", await File.ReadAllTextAsync(vNew.OutputPath!));
        Assert.Equal(vKit.Composer.Calls[0].Segments[0].ClipPath, vKit.Composer.Calls[1].Segments[0].ClipPath);
        Assert.NotEqual(vKit.Composer.Calls[0].Segments[1].ClipPath, vKit.Composer.Calls[1].Segments[1].ClipPath);
    }

    [Fact(DisplayName = "REQ-FN-178 GoesOnFromTheLastFinishedSceneAfterTheAppWasClosed")]
    public async Task GoesOnFromTheLastFinishedSceneAfterTheAppWasClosed()
    {
        var vFirst = await PairAsync();
        vFirst.Engine.KeepFolder = true;
        var vInSecond = new TaskCompletionSource();
        vFirst.Studio.BeforeClip = async (aCount, aStop) =>
        {
            if (aCount == 1)
            {
                vInSecond.SetResult();
                await Task.Delay(Timeout.Infinite, aStop);
            }
        };
        await vFirst.Maker.MakeAsync(new CartoonMakeRequest(null, CartoonKit.TwoScenes(), "kite.json", Cartoon: true), CartoonKit.UserId);
        await vInSecond.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await vFirst.DisposeAsync();

        await using var vSecond = await CartoonKit.StartAsync(vFirst.Engine.Folder);
        var vStopped = await vSecond.OnlyAsync();
        Assert.Equal(CartoonStates.Stopped, vStopped.State);
        Assert.Equal(CartoonStates.Done, vStopped.Scenes[0].State);
        await vSecond.MakeAsync(vStopped.SourceText, vStopped.FileName);
        Assert.Equal(CartoonStates.Ready, (await vSecond.OnlyAsync()).State);
        Assert.Single(vSecond.Studio.Clips);
        Assert.Empty(vSecond.Studio.Spoken);
        Assert.Equal(3, Assert.Single(vSecond.Composer.Calls).Segments.Count);
    }

    [Fact(DisplayName = "REQ-UI-200 TheRoutesAnswerOnlyTheOwner")]
    public async Task TheRoutesAnswerOnlyTheOwner()
    {
        await using var vKit = await PairAsync();
        await vKit.MakeAsync(CartoonKit.TwoScenes());
        var vMine = vKit.Engine.Client(vKit.Engine.SignIn(UserRole.Creator, CartoonKit.UserId));
        var vOther = vKit.Engine.Client(vKit.Engine.SignIn(UserRole.Creator, "someone-else"));
        var vReel = Assert.Single((await vMine.GetFromJsonAsync<List<CartoonReelView>>(ApiRoutes.CartoonReels))!);
        Assert.Empty((await vOther.GetFromJsonAsync<List<CartoonReelView>>(ApiRoutes.CartoonReels))!);
        var vAgain = await vOther.PostAsJsonAsync($"{ApiRoutes.CartoonReels}/{vReel.Id:D}/scenes/1/again", new CartoonAgainRequest("x"));
        Assert.Equal("That scene was not found.", (await vAgain.Content.ReadFromJsonAsync<CartoonAnswer>())!.Problem);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, (await vKit.Engine.Client().GetAsync(ApiRoutes.CartoonReels)).StatusCode);
    }

    [Fact(DisplayName = "REQ-FN-175 TheVideoProgramTakesAShortCartoonSceneAndEpisodesStaysAsItWas")]
    public void TheVideoProgramTakesAShortCartoonSceneAndEpisodesStaysAsItWas()
    {
        Assert.Equal(73, CartoonPrompt.Frames(2));
        Assert.Equal(107, ClipPlan.FramesFor(2));
        Assert.Equal(0, (CartoonPrompt.Frames(6.2) - 5) % 17);
    }

    private static async Task<CartoonKit> PairAsync()
    {
        var vKit = await CartoonKit.StartAsync();
        await vKit.AddAsync("Gopi", "a blue shirt");
        await vKit.AddAsync("Tara", "a yellow frock");
        return vKit;
    }

    /// <summary>Codex review of 30 Dec 2026, finding 3: a scene too long for one shot was refused with "split it"; BRD-369 makes it in parts.</summary>
    [Fact(DisplayName = "REQ-RAG-013 a scene too long for one shot is made in parts in order, at line boundaries, with every word and speaker kept")]
    public async Task ALongSceneIsMadeInParts()
    {
        await using var vKit = await CartoonKit.StartAsync();
        await vKit.AddAsync("Gopi", "a blue shirt");
        await vKit.AddAsync("Tara", "a yellow frock");
        var vLines = Enumerable.Range(1, 6).Select(aNumber => new[] { aNumber % 2 == 1 ? "Gopi" : "Tara", $"line number{aNumber} about kite{aNumber}" }).ToArray();
        var vStory = JsonSerializer.Serialize(new
        {
            title = "Long talk", language = "English",
            scenes = new object[] { new { people = new[] { "Gopi", "Tara" }, place = "A rooftop.", staging = "Both stand.", action = "They talk.", lines = vLines } },
        });

        var vAnswer = await vKit.MakeAsync(vStory, "long-talk.json");

        Assert.Equal(string.Empty, vAnswer.Problem);
        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        Assert.Equal(vLines.Select(aLine => aLine[1]), vKit.Studio.Spoken.Select(aSpoken => aSpoken.Words));
        Assert.True(vKit.Studio.Clips.Count >= 2, $"{vKit.Studio.Clips.Count} clip(s)");
        // Every line is in exactly one part, the parts keep the story's order, and each part fits one shot.
        var vAt = 0;
        foreach (var vClip in vKit.Studio.Clips)
        {
            var vIn = vLines.Select((aLine, aIndex) => (aLine, aIndex)).Where(aItem => vClip.Prompt.Contains(aItem.aLine[1], StringComparison.Ordinal)).Select(aItem => aItem.aIndex).ToList();
            Assert.NotEmpty(vIn);
            Assert.Equal(Enumerable.Range(vAt, vIn.Count), vIn);
            vAt += vIn.Count;
        }

        Assert.Equal(vLines.Length, vAt);
        Assert.Equal(vKit.Studio.Clips.Count, vReel.Scenes.Count);
    }

    [Fact(DisplayName = "REQ-RAG-013 one line too long for one shot is split at its sentences, by the same speaker, in order")]
    public async Task ALongLineIsSplitAtSentences()
    {
        await using var vKit = await CartoonKit.StartAsync();
        await vKit.AddAsync("Gopi", "a blue shirt");
        vKit.Studio.SpeakSeconds = aWords => 5.5 * Math.Max(1, aWords.Count(aChar => aChar is '.' or '?' or '!'));
        const string Long = "Ek do teen char. Paanch chhe saat? Aath nau das!";
        var vStory = JsonSerializer.Serialize(new
        {
            title = "Counting", language = "English",
            scenes = new object[] { new { people = new[] { "Gopi" }, place = "A wall.", staging = "Gopi faces the wall.", action = "Gopi counts.", lines = new[] { new[] { "Gopi", Long } } } },
        });

        var vAnswer = await vKit.MakeAsync(vStory, "counting.json");

        Assert.Equal(string.Empty, vAnswer.Problem);
        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        Assert.Contains("Ek do teen char.", vKit.Studio.Spoken.Select(aSpoken => aSpoken.Words));
        Assert.Contains("Aath nau das!", vKit.Studio.Spoken.Select(aSpoken => aSpoken.Words));
        var vSaid = string.Join(" ", vKit.Studio.Clips.SelectMany(aClip => new[] { "Ek do teen char.", "Paanch chhe saat?", "Aath nau das!" }.Where(aSentence => aClip.Prompt.Contains(aSentence, StringComparison.Ordinal))));
        Assert.Equal(Long, vSaid);
        Assert.True(vKit.Studio.Clips.Count >= 2);
    }

    [Fact(DisplayName = "REQ-RAG-013 when one speaker's line is split, every sentence and the next speaker's line keep their own voice")]
    public async Task ASplitLineKeepsEachSpeakersVoice()
    {
        await using var vKit = await CartoonKit.StartAsync();
        await vKit.AddAsync("Gopi", "a blue shirt");
        await vKit.AddAsync("Tara", "a yellow frock");
        vKit.Studio.SpeakSeconds = aWords => 5.5 * Math.Max(1, aWords.Count(aChar => aChar is '.' or '?' or '!'));
        var vStory = JsonSerializer.Serialize(new
        {
            title = "Counting", language = "English",
            scenes = new object[]
            {
                new { people = new[] { "Gopi", "Tara" }, place = "A wall.", staging = "Gopi faces the wall.", action = "Gopi counts, Tara hides.",
                    lines = new[] { new[] { "Gopi", "Ek do teen char. Paanch chhe saat? Aath nau das!" }, new[] { "Tara", "Main yahan chhupi hoon." } } },
            },
        });

        await vKit.MakeAsync(vStory, "counting.json");

        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
        string Voice(string aWords) => System.Text.Encoding.UTF8.GetString(vKit.Studio.Spoken.Last(aSpoken => aSpoken.Words == aWords).Sample);
        Assert.Equal("voice of Gopi", Voice("Ek do teen char."));
        Assert.Equal("voice of Gopi", Voice("Paanch chhe saat?"));
        Assert.Equal("voice of Gopi", Voice("Aath nau das!"));
        Assert.Equal("voice of Tara", Voice("Main yahan chhupi hoon."));
    }

    [Fact(DisplayName = "REQ-FN-176 the same wrong saying heard on both voice tries is not taken as the line's words")]
    public async Task TheSameWrongSayingTwiceIsNotApproved()
    {
        await using var vKit = await CartoonKit.StartAsync();
        await vKit.AddAsync("Gopi", "a blue shirt");
        await vKit.AddAsync("Tara", "a yellow frock");
        vKit.Studio.VoiceSays = (_, aWords) => aWords == LongThanks ? "धन्यवाद तारा भैया आप बहुत अच्छी हो" : aWords;

        await vKit.MakeAsync(ThanksStory(), "kite.json");

        var vReel = await vKit.OnlyAsync();
        Assert.NotEqual(CartoonStates.Ready, vReel.State);
        Assert.Empty(vKit.Studio.Clips);
    }

    [Fact(DisplayName = "REQ-FN-176 the listener's own spelling of a story name, in the same place and heard twice the same, is still accepted")]
    public async Task AListenersSpellingOfANameIsAccepted()
    {
        await using var vKit = await CartoonKit.StartAsync();
        await vKit.AddAsync("Gopi", "a blue shirt");
        await vKit.AddAsync("Tara", "a yellow frock");
        vKit.Studio.VoiceSays = (_, aWords) => aWords == LongThanks ? "धन्यवाद टैरा दीदी आप बहुत अच्छी हो" : aWords;

        await vKit.MakeAsync(ThanksStory(), "kite.json");

        var vReel = await vKit.OnlyAsync();
        Assert.True(vReel.State == CartoonStates.Ready, vReel.Message);
    }

    private const string LongThanks = "धन्यवाद तारा दीदी आप बहुत अच्छी हो";

    private static string ThanksStory() => JsonSerializer.Serialize(new
    {
        title = "The Lost Kite",
        language = "Hindi",
        scenes = new object[]
        {
            new { people = new[] { "Gopi", "Tara" }, place = "A rooftop.", staging = "Tara holds a red kite.", action = "Gopi smiles.", lines = new[] { new[] { "Gopi", LongThanks } } },
        },
    });

    [Theory(DisplayName = "REQ-FN-176 only a story name may differ, in its own place, with no word missing or added")]
    [InlineData("धन्यवाद तारा दीदी", "धन्यवाद टैरा दीदी", true)]
    [InlineData("धन्यवाद तारा दीदी", "धन्यवाद तारा भैया", false)]
    [InlineData("धन्यवाद तारा दीदी", "धन्यवाद दीदी टैरा", false)]
    [InlineData("धन्यवाद तारा दीदी", "धन्यवाद टैरा दीदी जी", false)]
    [InlineData("come here Gopi", "come here Gopee", true)]
    // Astra check of 31 Dec 2026, point 3: the heard word must be like the name that was said, and never another cast member's name.
    [InlineData("come here Gopi", "come here Ravi", false)]
    [InlineData("come here Gopi", "come here Tara", false)]
    [InlineData("धन्यवाद तारा दीदी", "धन्यवाद गोपी दीदी", false)]
    public void OnlyNamesMayDiffer(string aSaid, string aHeard, bool aAllowed) =>
        Assert.Equal(aAllowed, CartoonWords.OnlyNamesDiffer(aSaid, aHeard, ["Gopi", "Tara", "तारा"]));

    [Fact(DisplayName = "REQ-FN-176 another cast member's name is refused even where it looks like the name that was said")]
    public void AnotherCastNameIsRefused()
    {
        Assert.False(CartoonWords.OnlyNamesDiffer("come here Gopi", "come here Gopu", ["Gopi", "Gopu"]));
        Assert.False(CartoonWords.OnlyNamesDiffer("आओ गोपी", "आओ गोपू", ["गोपी", "गोपू"]));
        Assert.True(CartoonWords.OnlyNamesDiffer("come here Gopi", "come here Gopee", ["Gopi", "Gopu"]));

        // The whole-line check too: ordinary likeness takes Gopu for Gopi (75%), the cast's names do not.
        var vGopu = new CartoonHeard([new HeardWord("come", 0, 0.3), new HeardWord("here", 0.4, 0.7), new HeardWord("Gopu", 0.8, 1.1)], []);
        Assert.False(CartoonWords.Judge("come here Gopi", vGopu, null, ["Gopi", "Gopu"]).Ok);
        Assert.True(CartoonWords.Judge("come here Gopi", vGopu).Ok);
    }
}
