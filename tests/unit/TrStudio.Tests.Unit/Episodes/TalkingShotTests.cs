using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Providers.LocalVoice;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>
/// Owner correction of 9 Dec 2026 (BRD-303, BRD-305): a talking film shot is one call with every person's picture, a voice clip for
/// each speaker (that shot's own line spoken by the Local voice in that character's voice) and none for a listener; a recorded line is never
/// laid over a clip; a clip with wrong words is made once more, then the shot is left out.
/// </summary>
public sealed class TalkingShotTests
{
    private static EpisodeShotInfo TwoSpeakers(params string[] aCharacters) => new()
    {
        ShotNumber = 2,
        Seen = "Avik sits at the table; Papa holds a book.",
        Characters = aCharacters,
        Spoken = "Papa, I am home. Welcome back, beta.",
        SpokenBy = "Avik",
        SpokenLines = new[] { new ShotLine("Avik", "Papa, I am home."), new ShotLine("Papa", "Welcome back, beta.") },
        Seconds = 8
    };

    [Fact(DisplayName = "REQ-FN-155 EachSpeakerGetsAPictureAndAClipAndAListenerOnlyAPicture")]
    public void EachSpeakerGetsAPictureAndAClipAndAListenerOnlyAPicture()
    {
        var vShot = TwoSpeakers("Avik", "Papa", "Meera");

        var vSpeakers = ShotDirection.Speakers(vShot);
        Assert.Equal(new[] { "Avik", "Papa" }, vSpeakers.Select(aSpeaker => aSpeaker.Name));
        Assert.All(vSpeakers, aSpeaker => Assert.True(aSpeaker.OnScreen));
        Assert.Equal(new[] { "avik", "papa" }, vSpeakers.Select(aSpeaker => aSpeaker.VoiceKey));
        Assert.Equal(new[] { "Avik", "Papa", "Meera" }, ShotDirection.PictureOrder(vShot));

        var vVoices = vSpeakers.Select(aSpeaker => new ClipPlan.ShotVoice(aSpeaker.Name, aSpeaker.Words, aSpeaker.OnScreen, true)).ToList();
        var vPrompt = ClipPlan.ShotPrompt("Avik and Papa at the table.", Array.Empty<(string, string)>(), new[] { "Avik", "Papa", "Meera" }, vVoices,
            vShot.Lines.Select(aLine => (aLine.By, aLine.Words)).ToList(), "Hindi", null);
        Assert.Contains("Picture 1 is Avik, Picture 2 is Papa, Picture 3 is Meera.", vPrompt);
        Assert.Contains("Audio 1 is Avik's line, Audio 2 is Papa's line.", vPrompt);
        Assert.DoesNotContain("Audio 3", vPrompt);
        Assert.Contains("lips matching the voice in Audio 2", vPrompt);
        Assert.Contains("Meera listens with the mouth closed.", vPrompt);
        Assert.True(vPrompt.IndexOf("Avik says \"Papa, I am home.\"", StringComparison.Ordinal) < vPrompt.IndexOf("Papa says \"Welcome back, beta.\"", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "REQ-FN-155 OneSpeakersSeveralLinesAreOneClipAndAVoiceOverIsNotShown")]
    public void OneSpeakersSeveralLinesAreOneClipAndAVoiceOverIsNotShown()
    {
        var vShot = new EpisodeShotInfo
        {
            ShotNumber = 3, Seen = "Avik at the door.", Characters = new[] { "Avik", "Papa" }, Spoken = "One. Two. Three.", SpokenBy = "Avik", Seconds = 6,
            SpokenLines = new[] { new ShotLine("Avik", "One."), new ShotLine("Papa", "Two."), new ShotLine("Avik", "Three."), new ShotLine("voice-over", "Years later.") }
        };

        var vSpeakers = ShotDirection.Speakers(vShot);

        Assert.Equal(new[] { "Avik", "Papa", "voice-over" }, vSpeakers.Select(aSpeaker => aSpeaker.Name));
        Assert.Equal("One. Three.", vSpeakers[0].Words);
        Assert.False(vSpeakers[2].OnScreen);
        Assert.Equal("avik", vSpeakers[2].VoiceKey);
        Assert.Equal(new[] { "Avik", "Papa" }, ShotDirection.PictureOrder(vShot));
    }

    [Fact(DisplayName = "REQ-UI-185 TwoSpeakersAreFramedOneAtATime")]
    public void TwoSpeakersAreFramedOneAtATime()
    {
        var vDirected = ShotDirection.Direct(TwoSpeakers("Avik", "Papa"));

        Assert.True(vDirected.LipSync);
        Assert.Contains("one speaker at a time", vDirected.Camera);
        Assert.DoesNotContain("together", vDirected.Camera);
        Assert.DoesNotContain("all faces", vDirected.Camera);
        Assert.False(vDirected.Wide);
    }

    [Fact(DisplayName = "REQ-FN-155 EachSpeakersClipWaitsThroughTheLinesBeforeIt")]
    public void EachSpeakersClipWaitsThroughTheLinesBeforeIt()
    {
        const int vRate = 8000;
        var vVoice = new byte[44 + (vRate * 2)];
        System.Text.Encoding.ASCII.GetBytes("RIFF").CopyTo(vVoice, 0);
        BitConverter.GetBytes(vVoice.Length - 8).CopyTo(vVoice, 4);
        System.Text.Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(vVoice, 8);
        BitConverter.GetBytes(16).CopyTo(vVoice, 16);
        BitConverter.GetBytes((short)1).CopyTo(vVoice, 20);
        BitConverter.GetBytes((short)1).CopyTo(vVoice, 22);
        BitConverter.GetBytes(vRate).CopyTo(vVoice, 24);
        BitConverter.GetBytes(vRate * 2).CopyTo(vVoice, 28);
        BitConverter.GetBytes((short)2).CopyTo(vVoice, 32);
        BitConverter.GetBytes((short)16).CopyTo(vVoice, 34);
        System.Text.Encoding.ASCII.GetBytes("data").CopyTo(vVoice, 36);
        BitConverter.GetBytes(vRate * 2).CopyTo(vVoice, 40);
        Array.Fill(vVoice, (byte)7, 44, vRate * 2);

        var vPlaced = ClipAudio.Place(vVoice, 1.0, 3.0)!;

        Assert.Equal(44 + (3 * vRate * 2), vPlaced.Length);
        Assert.All(vPlaced.Skip(44).Take(vRate * 2), aByte => Assert.Equal(0, aByte));
        Assert.All(vPlaced.Skip(44 + (vRate * 2)).Take(vRate * 2), aByte => Assert.Equal(7, aByte));
        Assert.All(vPlaced.Skip(44 + (2 * vRate * 2)), aByte => Assert.Equal(0, aByte));
        Assert.Equal(3.0, LocalEpisodePlan.WavSeconds(vPlaced), 3);
        Assert.Null(ClipAudio.Place(new byte[10], 1, 2));
    }

    [Fact(DisplayName = "REQ-FN-155 ASpokenLineInTheScriptTextAddsToItsShot")]
    public void ASpokenLineInTheScriptTextAddsToItsShot()
    {
        const string vText = "The Tea Stall\nEnglish · Part 1\nPART 1\nHOOK: Home.\nSHOT 1 (8 seconds)\nSEEN: Avik and Papa at the table.\nSPOKEN (Avik): Papa, I am home.\nSPOKEN (Papa): Welcome back, beta.\nCLOSING LINE: Done.\n";

        var vRead = EpisodeScriptReader.Read(vText, "a.txt");

        Assert.Empty(vRead.Faults);
        var vShot = vRead.File!.Parts[0].Shots[0];
        Assert.Equal(2, vShot.Lines.Count);
        Assert.Equal("Papa", vShot.Lines[1].By);
        Assert.Equal("Avik", vShot.SpokenBy);
        Assert.Equal("Papa, I am home. Welcome back, beta.", vShot.Spoken);
    }

    [Fact(DisplayName = "REQ-FN-158 InFilmShotsEachPlaceOpensSilentAndWideAndATalkIsOneShot")]
    public void InFilmShotsEachPlaceOpensSilentAndWideAndATalkIsOneShot()
    {
        var vPart = new EpisodePartInfo
        {
            PartNumber = 1,
            Shots = new[]
            {
                new EpisodeShotInfo { ShotNumber = 1, Seen = "Wide shot: the living room.", Characters = new[] { "Avik" }, Seconds = 5 },
                new EpisodeShotInfo { ShotNumber = 2, Seen = "Avik sits.", Characters = new[] { "Avik" }, Spoken = "Papa, I am home.", SpokenBy = "Avik", Seconds = 4 },
                new EpisodeShotInfo { ShotNumber = 3, Seen = "Papa looks up.", Characters = new[] { "Papa" }, Spoken = "Welcome back.", SpokenBy = "Papa", Seconds = 4 },
                new EpisodeShotInfo { ShotNumber = 4, Seen = "Wide shot: the kitchen.", Characters = new[] { "Papa" }, Seconds = 4 }
            }
        };

        var vPlanned = ClipShotPlan.Plan(vPart);

        Assert.Equal(3, vPlanned.Shots.Count);
        Assert.Equal(new[] { 1, 2, 3 }, vPlanned.Shots.Select(aShot => aShot.ShotNumber));
        var vOpener = vPlanned.Shots[0];
        Assert.True(vOpener.OpensPlace);
        Assert.Equal(new[] { "Avik", "Papa" }, vOpener.Characters);
        Assert.Equal(string.Empty, vOpener.Spoken);
        var vDirected = ShotDirection.Direct(vOpener);
        Assert.True(vDirected.Wide);
        Assert.False(vDirected.LipSync);
        Assert.Contains("wide shot of everyone", vDirected.Camera);
        var vTalk = vPlanned.Shots[1];
        Assert.Equal(new[] { "Avik", "Papa" }, vTalk.Characters);
        Assert.Equal(new[] { "Avik", "Papa" }, vTalk.Lines.Select(aLine => aLine.By));
        Assert.Equal(8, vTalk.Seconds);
        Assert.True(vPlanned.Shots[2].OpensPlace);

        var vPrompt = ClipPlan.ShotPrompt(vDirected.Description, Array.Empty<(string, string)>(), vOpener.Characters, Array.Empty<ClipPlan.ShotVoice>(), Array.Empty<(string, string)>(), "Hindi", null, vDirected.Camera, vDirected.Wide);
        Assert.Contains("No one speaks", vPrompt);
        Assert.DoesNotContain("never a wide shot", vPrompt);
        Assert.Contains("no speech", vPrompt);
    }

    [Fact(DisplayName = "REQ-FN-158 ATalkIsNotJoinedPastTheLongestShot")]
    public void ATalkIsNotJoinedPastTheLongestShot()
    {
        var vShots = Enumerable.Range(1, 4).Select(aNumber => new EpisodeShotInfo
        {
            ShotNumber = aNumber, Seen = aNumber == 1 ? "Wide shot: a room." : "They talk.", Characters = new[] { "Avik", "Papa" },
            Spoken = aNumber == 1 ? string.Empty : "Line " + aNumber, SpokenBy = aNumber == 3 ? "Papa" : "Avik", Seconds = 8
        }).ToList();

        var vPlanned = ClipShotPlan.Plan(new EpisodePartInfo { PartNumber = 1, Shots = vShots });

        Assert.All(vPlanned.Shots, aShot => Assert.InRange(aShot.Seconds, 1, 15));
        Assert.Equal(vShots.Skip(1).SelectMany(aShot => aShot.Lines).Select(aLine => aLine.Words), vPlanned.Shots.SelectMany(aShot => aShot.Lines).Select(aLine => aLine.Words));
    }

    [Fact(DisplayName = "REQ-FN-162 AShotHasNoRecordedVoiceTrackOnAComfyUiClip")]
    public void AShotHasNoRecordedVoiceTrackOnAComfyUiClip()
    {
        // The step list for a run on the Local ComfyUI video model holds no voice step at all: only film shots are given voice clips.
        var vPart = new EpisodePartInfo { PartNumber = 1, Shots = new[] { new EpisodeShotInfo { ShotNumber = 1, Seen = "Avik.", Characters = new[] { "Avik" }, Spoken = "Hi.", SpokenBy = "Avik", Seconds = 4 } } };
        var vFile = new EpisodeScriptFile { Title = "t", Parts = new[] { vPart } };

        var vComfy = LocalEpisodePlan.Steps(vFile, vPart, true, new HashSet<string>(), new HashSet<string>(), false);
        var vFilmShot = LocalEpisodePlan.Steps(vFile, vPart, true, new HashSet<string>(), new HashSet<string>(), true);

        Assert.DoesNotContain(vComfy, aStep => aStep.Key.StartsWith("voice:", StringComparison.Ordinal));
        Assert.Contains(vFilmShot, aStep => aStep.Key == "voice:1");
        Assert.Equal("voice:1:s2", LocalEpisodeMaker.SpeakerVoiceStep(1, 2));
        Assert.Equal("voice:1", LocalEpisodeMaker.SpeakerVoiceStep(1, 1));
        Assert.Equal(2, LocalEpisodeMaker.ClipTries);
    }
}

/// <summary>
/// A talking episode made end to end with stand-ins for the voice, the speech check and the film maker
/// (REQ-FN-155, REQ-UI-185, REQ-UI-186, REQ-FN-162): the real engine and store, each shot's request kept.
/// </summary>
public sealed class TalkingShotRunTests
{
    private const string Hi = "बाबा, मैं हूँ।";
    private const string Back = "आओ बेटा।";

    private static string TwoPeopleScript() => LocalEpisodeRunTests.Kit.TalkScript(
        ("Wide shot: the tea stall at dawn.", new[] { "Meera", "Ravi" }, null, string.Empty, 5),
        ("Meera walks in and stands by the counter.", new[] { "Meera", "Ravi" }, "Meera", Hi, 4),
        ("Ravi looks up from the stove.", new[] { "Ravi", "Meera" }, "Ravi", Back, 4),
        ("Wide shot: the street outside.", new[] { "Ravi" }, null, string.Empty, 4));

    [Fact(DisplayName = "REQ-UI-185 ATalkOfTwoPeopleIsOneCallWithBothPicturesAndBothClipsInOrder")]
    public async Task ATalkOfTwoPeopleIsOneCallWithBothPicturesAndBothClipsInOrder()
    {
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync(aServices => aServices.AddSingleton<SpeechCheckClient>(new LocalEpisodeRunTests.FakeSpeech()));
        vKit.UseFakeClips();

        await vKit.MakeAsync(vKit.FilmBody(TwoPeopleScript()));
        var vRun = await vKit.WaitAsync();

        Assert.True(vRun.GetProperty("state").GetString() == "Succeeded", vRun.GetProperty("message").ToString());
        // Each place opens silent and wide (one call without a voice), the talk is one call, the street is a silent opener again.
        var vCalls = vKit.Clips;
        Assert.Equal(3, vCalls.Count);
        Assert.Empty(vCalls[0].ReferenceAudio);
        Assert.Equal(2, vCalls[0].ReferenceImages.Count);
        var vTalk = vCalls[1];
        Assert.Equal(2, vTalk.ReferenceImages.Count);
        Assert.Equal(2, vTalk.ReferenceAudio.Count);
        var vPrompt = vTalk.Prompt;
        Assert.Contains("Picture 1 is Meera, Picture 2 is Ravi", vPrompt);
        Assert.Contains("Audio 1 is Meera's line, Audio 2 is Ravi's line", vPrompt);
        Assert.True(vPrompt.IndexOf(Hi, StringComparison.Ordinal) < vPrompt.IndexOf(Back, StringComparison.Ordinal));
        Assert.Contains("No one speaks", vCalls[0].Prompt);
        // Each speaker's clip is that shot's own line spoken in that character's voice.
        Assert.Equal(new[] { (Hi, "meera"), (Back, "ravi") }, vKit.Voice.Lines.Select(aLine => (aLine.Text, aLine.Key)));
        var vFrames = vTalk.Frames;
        Assert.InRange(ClipPlan.Seconds(vFrames), 4.0, 15.0);
    }

    [Fact(DisplayName = "REQ-FN-155 AListenerGetsAPictureAndNoClip")]
    public async Task AListenerGetsAPictureAndNoClip()
    {
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync(aServices => aServices.AddSingleton<SpeechCheckClient>(new LocalEpisodeRunTests.FakeSpeech()));
        vKit.UseFakeClips();
        var vScript = LocalEpisodeRunTests.Kit.TalkScript(("Meera talks to her father at the stall.", new[] { "Meera", "Ravi" }, "Meera", Hi, 5));

        await vKit.MakeAsync(vKit.FilmBody(vScript));
        var vRun = await vKit.WaitAsync();

        Assert.True(vRun.GetProperty("state").GetString() == "Succeeded", vRun.GetProperty("message").ToString());
        var vCall = Assert.Single(vKit.Clips);
        Assert.Equal(2, vCall.ReferenceImages.Count);
        Assert.Single(vCall.ReferenceAudio);
        var vPrompt = vCall.Prompt;
        Assert.Contains("Audio 1 is Meera's line.", vPrompt);
        Assert.DoesNotContain("Audio 2", vPrompt);
        Assert.Contains("Ravi listens with the mouth closed.", vPrompt);
        Assert.Single(vKit.Voice.Lines);
    }

    [Fact(DisplayName = "REQ-UI-186 AClipThatSaysWrongWordsIsMadeOnceMoreWithAnotherSeed")]
    public async Task AClipThatSaysWrongWordsIsMadeOnceMoreWithAnotherSeed()
    {
        var vSpeech = new LocalEpisodeRunTests.FakeSpeech { HearClip = (aText, aCheck) => aCheck == 1 ? new SpeechCheckResult("कुछ और ही", 25, false) : new SpeechCheckResult(aText, 100, true) };
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync(aServices => aServices.AddSingleton<SpeechCheckClient>(vSpeech));
        vKit.UseFakeClips();
        var vScript = LocalEpisodeRunTests.Kit.TalkScript(("Meera talks to her father at the stall.", new[] { "Meera", "Ravi" }, "Meera", Hi, 5));

        await vKit.MakeAsync(vKit.FilmBody(vScript));
        var vRun = await vKit.WaitAsync();

        Assert.Equal("Succeeded", vRun.GetProperty("state").GetString());
        var vCalls = vKit.Clips;
        Assert.Equal(2, vCalls.Count);
        Assert.NotEqual(vCalls[0].Seed, vCalls[1].Seed);
        var vVideoCalls = vRun.GetProperty("calls").EnumerateArray().Where(aCall => aCall.GetProperty("kind").GetString() == "video").ToList();
        Assert.Equal(2, vVideoCalls.Count);
        Assert.StartsWith("Speech check: words differ (25%)", vVideoCalls[0].GetProperty("note").GetString());
        Assert.StartsWith("Speech check: words right", vVideoCalls[1].GetProperty("note").GetString());
    }

    [Fact(DisplayName = "REQ-UI-186 AClipWrongTwiceLeavesItsShotOutAndTheRunCardSaysWhatWasHeard")]
    public async Task AClipWrongTwiceLeavesItsShotOutAndTheRunCardSaysWhatWasHeard()
    {
        var vSpeech = new LocalEpisodeRunTests.FakeSpeech { HearClip = (aText, _) => aText.Contains("Back", StringComparison.Ordinal) || aText == Back ? new SpeechCheckResult("दूद उबल गया", 30, false) : new SpeechCheckResult(aText, 100, true) };
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync(aServices => aServices.AddSingleton<SpeechCheckClient>(vSpeech));
        vKit.UseFakeClips();
        var vScript = LocalEpisodeRunTests.Kit.TalkScript(
            ("Meera talks at the stall.", new[] { "Meera" }, "Meera", Hi, 5),
            ("Wide shot: the street.", new[] { "Ravi" }, null, string.Empty, 4),
            ("Ravi answers.", new[] { "Ravi" }, "Ravi", Back, 5));

        await vKit.MakeAsync(vKit.FilmBody(vScript));
        var vRun = await vKit.WaitAsync();

        Assert.Equal("Succeeded", vRun.GetProperty("state").GetString());
        var vMessage = vRun.GetProperty("message").GetString()!;
        Assert.Contains("shot(s) 3", vMessage);
        Assert.Contains("दूद उबल गया", vMessage);
        Assert.Contains("twice", vMessage);
        // Meera's shot and the street are made once each; Ravi's shot twice, then left out.
        Assert.Equal(4, vKit.Clips.Count);
        var vShots = vRun.GetProperty("shots").EnumerateArray().Select(aShot => aShot.GetProperty("state").GetString()).ToList();
        Assert.Equal(new[] { "Succeeded", "Succeeded", "Skipped" }, vShots);
        var vComposition = Assert.Single(vKit.Composer.Calls);
        Assert.Equal(2, vComposition.Segments.Count(aSegment => aSegment.ClipPath is not null));
    }

    [Fact(DisplayName = "REQ-FN-162 AShotWithALineIsNotMadeOnAComfyUiVideoModelAndNoVoiceTrackIsMixed")]
    public async Task AShotWithALineIsNotMadeOnAComfyUiVideoModelAndNoVoiceTrackIsMixed()
    {
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync();
        var vScript = LocalEpisodeRunTests.Kit.TalkScript(
            ("Meera talks at the stall.", new[] { "Meera" }, "Meera", Hi, 3),
            ("The street at dawn.", new[] { "Ravi" }, null, string.Empty, 3));

        await vKit.MakeAsync(vKit.Body("local", vScript));
        var vRun = await vKit.WaitAsync();

        Assert.Equal("Succeeded", vRun.GetProperty("state").GetString());
        Assert.Contains("cannot speak", vRun.GetProperty("message").GetString());
        Assert.Empty(vKit.Voice.Lines);
        Assert.Equal(1, vKit.Orchestrator.Sent.Count(aSent => aSent.ModelId == "local-video"));
        var vComposition = Assert.Single(vKit.Composer.Calls);
        Assert.True(vComposition.Voices is null || vComposition.Voices.Count == 0);
    }
}
