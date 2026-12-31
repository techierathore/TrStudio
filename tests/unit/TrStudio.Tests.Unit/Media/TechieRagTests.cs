using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudioUI.Pages.Avatar;

namespace TrStudio.Tests.Unit.Media;

/// <summary>TechieRag inside TrStudio (phase 5, BRD-363 to BRD-372, owner answers of 29 Dec 2026). Nothing here fetches or loads a model.</summary>
public sealed class TechieRagTests : IDisposable
{
    private readonly string strFolder = Directory.CreateTempSubdirectory("trstudio-techierag-tests-").FullName;

    public void Dispose() => Directory.Delete(strFolder, true);

    [Fact(DisplayName = "REQ-FN-189 ASecondJobWaitsSaysForWhichAndStartsByItselfWhenTheFirstEnds")]
    public async Task ASecondJobWaitsAndStartsByItself()
    {
        var vFreer = new HoldingFreer();
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, null, vFreer, Path.Combine(strFolder, "models"), new ComfyRunGate());
        var vFirst = vMedia.StartShot(Shot("first.mp4"), "Cartoon \"Hide and seek\", scene 2");
        await vFreer.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var vSecond = vMedia.StartShot(Shot("second.mp4"), "Video studio shot");
        var vWaiting = await UntilAsync(() => vMedia.Get(vSecond) is { State: "waiting", Line: var vLine } && vLine.StartsWith("Waiting for the one before", StringComparison.Ordinal));
        Assert.True(vWaiting);
        Assert.Equal("Waiting for the one before: Cartoon \"Hide and seek\", scene 2. It starts by itself when that one is finished.", vMedia.Get(vSecond)!.Line);
        Assert.Equal(1, vFreer.Count);

        // The first ends: the second goes on by itself, with nobody pressing anything (the freer is called for it).
        Assert.True(vMedia.Cancel(vFirst));
        Assert.True(await UntilAsync(() => vFreer.Count == 2));
        Assert.Equal("cancelled", (await UntilStateAsync(vMedia, vFirst)).State);
        Assert.True(vMedia.Cancel(vSecond));
        Assert.Equal("cancelled", (await UntilStateAsync(vMedia, vSecond)).State);
        Assert.False(File.Exists(Path.Combine(strFolder, "first.mp4")));
        Assert.False(File.Exists(Path.Combine(strFolder, "second.mp4")));
    }

    [Fact(DisplayName = "REQ-FN-189 ATechieRagJobWaitsForAComfyUIPictureOrClipSoOneHeavyModelIsInMemory")]
    public async Task ATechieRagJobWaitsForComfyUI()
    {
        var vHeavy = new ComfyRunGate();
        await vHeavy.WaitAsync(CancellationToken.None);
        var vFreer = new HoldingFreer();
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, null, vFreer, Path.Combine(strFolder, "models"), vHeavy);
        var vJob = vMedia.StartShot(Shot("third.mp4"), "Video studio shot");
        Assert.True(await UntilAsync(() => vMedia.Get(vJob)?.Line.StartsWith("Waiting for ComfyUI", StringComparison.Ordinal) == true));
        Assert.Equal(0, vFreer.Count);

        vHeavy.Release();
        Assert.True(await UntilAsync(() => vFreer.Count == 1));
        Assert.True(vHeavy.IsHeld);
        vMedia.Cancel(vJob);
        Assert.Equal("cancelled", (await UntilStateAsync(vMedia, vJob)).State);
        Assert.True(await UntilAsync(() => !vHeavy.IsHeld));
    }

    [Fact(DisplayName = "REQ-UI-212 ARefusedShotNamesWhatIsWrongInOnePlainLine")]
    public void ARefusedShotNamesWhatIsWrong()
    {
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, aModelRoot: Path.Combine(strFolder, "models"));
        var vShot = Shot("x.mp4");
        Assert.Null(vMedia.CheckShot(vShot));
        Assert.Equal("Pick at least one picture: TechieRag needs a picture of the people in the shot.", vMedia.CheckShot(vShot with { Pictures = [] }));
        Assert.Equal("TechieRag takes at most three voice samples in one shot.", vMedia.CheckShot(vShot with { Voices = [.. Enumerable.Repeat(vShot.Voices[0], 4)] }));
        Assert.Equal("A shot is at most 15 seconds.", vMedia.CheckShot(vShot with { Seconds = 16 }));
        Assert.Equal("The size must be a multiple of 32 (480 by 864 at first).", vMedia.CheckShot(vShot with { Width = 500 }));
        Assert.StartsWith("The voice sample long.wav is 16.0 seconds", vMedia.CheckShot(vShot with { Voices = [Wav("long.wav", 16)] }));
        Assert.StartsWith("The voice samples are 18.0 seconds together", vMedia.CheckShot(vShot with { Voices = [Wav("a.wav", 9), Wav("b.wav", 9)] }));
        Assert.Equal("The size must be a multiple of 64 (512 by 512 at first).", vMedia.CheckPicture(new TechieRagPicture("Avik", "p.png", 500)));
        Assert.Equal("FFmpeg is not installed. Install it (brew install ffmpeg) and press Make again.",
            TechieRagMedia.Plain(new TechieRag.Media.MediaGenerationException("ffmpeg was not found on PATH")));
        Assert.Equal("A talking shot needs a Mac with Apple Silicon.", TechieRagMedia.Plain(new PlatformNotSupportedException()));
    }

    [Fact(DisplayName = "REQ-RAG-015 ALongScriptIsSplitInWholeSentencesOfAtMost15SecondsWithNothingDropped")]
    public void ALongScriptIsSplitInWholeSentences()
    {
        var vScript = string.Join(" ", Enumerable.Range(1, 12).Select(aIndex => $"This is sentence number {aIndex} of the little story about the hidden boy."));
        var vParts = TechieRagParts.Split(vScript);
        Assert.True(vParts.Count > 1);
        Assert.All(vParts, aPart => Assert.True(TechieRagParts.SecondsOf(aPart) <= TechieRagParts.MostSeconds));
        Assert.All(vParts, aPart => Assert.EndsWith(".", aPart));
        Assert.Equal(vScript.Split(' ', StringSplitOptions.RemoveEmptyEntries), string.Join(" ", vParts).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact(DisplayName = "REQ-RAG-014 KeptVoiceSamplesAreCutSoAllTogetherLastAtMost15Seconds")]
    public void KeptVoiceSamplesAreCut()
    {
        var vShare = TechieRagParts.ShareOf(3);
        Assert.True(vShare * 3 <= 15);
        var vCut = TechieRagParts.Fit(Wav("papa.wav", 41), vShare, strFolder);
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, aModelRoot: Path.Combine(strFolder, "models"));
        Assert.Null(vMedia.CheckShot(Shot("y.mp4") with { Voices = [vCut, vCut, vCut] }));
    }

    [Fact(DisplayName = "REQ-RAG-013 ATalkingSceneTiesEachLineToItsSpeakersPictureAndVoice")]
    public void ATalkingSceneTiesEachLine()
    {
        var vScene = new CartoonScene
        {
            Number = 2,
            People = ["Papa", "Avik"],
            Place = "The living room with a yellow curtain",
            Action = "Papa looks around the room",
            Lines = [new CartoonLine("Papa", "अविक कहाँ है?"), new CartoonLine("Avik", "ढूँढो!")],
        };
        var vCast = new Dictionary<string, CartoonPerson>(StringComparer.OrdinalIgnoreCase)
        {
            ["Papa"] = new("Papa", "a 40-year-old Indian man", Png("papa.png"), File.ReadAllBytes(Wav("papa-kept.wav", 20))),
            ["Avik"] = new("Avik", "a 5-year-old Indian boy", Png("avik.png"), null),
        };
        var vShot = TechieRagCartoon.Shot(vScene, vCast, "Hindi", [], true, Png("first.png"), [Wav("papa-lines.wav", 3), Wav("avik-lines.wav", 3)], 6, strFolder, Path.Combine(strFolder, "scene2.mp4"), 42);

        Assert.Equal(3, vShot.Pictures.Count);
        Assert.Equal(2, vShot.Voices.Count);
        Assert.Contains("Picture 2 is Papa.", vShot.Prompt);
        Assert.Contains("Papa (Picture 2) says once, in Hindi, in the voice of Audio 1, exactly: \"अविक कहाँ है?\"", vShot.Prompt);
        Assert.Contains("Avik (Picture 3) says once, in Hindi, in the voice of Audio 2, exactly: \"ढूँढो!\"", vShot.Prompt);
        Assert.Equal((480, 864, 6d), (vShot.Width, vShot.Height, vShot.Seconds));
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, aModelRoot: Path.Combine(strFolder, "models"));
        Assert.Null(vMedia.CheckShot(vShot));
    }

    [Fact(DisplayName = "REQ-RAG-010 SDTurboAndH3AreOneMoreModelAndTodaysDefaultStays")]
    public void TheModelsAreAddedNotReplacing()
    {
        var vRows = ServerModelRegistryRepository.TechieRagRows;
        Assert.Contains(vRows, aRow => aRow.Id == TechieRagModels.PictureId && aRow.DisplayName == "SD-Turbo · This Mac (TechieRag)" && aRow.ProviderKind == ProviderKind.TechieRag);
        Assert.Contains(vRows, aRow => aRow.Id == TechieRagModels.ShotId && aRow.DisplayName == "MiniMax H3 · This Mac (TechieRag)");
        Assert.All(vRows, aRow => Assert.True(aRow.AddedByUser && aRow.IsEnabled));

        var vListed = CharacterPictureChoice.Listed([Model("venice-flux", "Venice Flux", ProviderKind.Venice), Model(TechieRagModels.PictureId, "SD-Turbo · This Mac (TechieRag)", ProviderKind.TechieRag)]);
        Assert.Equal(2, vListed.Count);
        Assert.Equal("venice-flux", CharacterPictureChoice.StartOn(vListed, null));
        Assert.Equal(TechieRagModels.PictureId, CharacterPictureChoice.StartOn(vListed, TechieRagModels.PictureId));
    }

    [Fact(DisplayName = "REQ-RAG-015 AvatarStudioHasThisMacTechieRagAsOneMoreChoice")]
    public void AvatarHasOneMoreChoice()
    {
        Assert.Equal("This Mac (TechieRag)", AvatarModelFilter.Choices[^1]);
        Assert.True(AvatarModelFilter.Choices.Length >= 3);
        var vModels = AvatarModelFilter.ModelsFor([Model(TechieRagModels.ShotId, "MiniMax H3 · This Mac (TechieRag)", ProviderKind.TechieRag)], AvatarModelFilter.TechieRagChoice);
        Assert.Single(vModels);
    }

    [Fact(DisplayName = "REQ-RAG-013 ShotsMadeOnOffersThreeChoices")]
    public void ShotsMadeOnHasThreeChoices()
    {
        Assert.Equal(["techierag", "thismac", "rented"], new[] { CartoonShotsOn.TechieRag, CartoonShotsOn.Comfy, CartoonShotsOn.Rented });
        Assert.True(new CartoonMakeRequest("t", "story", null, true, null, true).TechieRag);
        Assert.Null(new CartoonMakeRequest("t", "story", null).TechieRag);
    }

    /// <summary>Owner run 29 Dec 2026: the reel's line read "denoise enqueue 0 of 30" for a whole shot, because a new step is not a new stage.</summary>
    [Fact(DisplayName = "REQ-RAG-013 TheCartoonLineFollowsTheStepsOfAStage")]
    public void TheCartoonLineFollowsTheSteps()
    {
        var vAt = new DateTime(2026, 12, 29, 20, 0, 0, DateTimeKind.Utc);
        Assert.True(TechieRagCartoon.SaveLine(null, null, DateTime.MinValue, "running/denoise", "denoise 0 of 30", vAt));
        Assert.False(TechieRagCartoon.SaveLine("running/denoise", "denoise 0 of 30", vAt, "running/denoise", "denoise 1 of 30", vAt.AddSeconds(2)));
        Assert.True(TechieRagCartoon.SaveLine("running/denoise", "denoise 0 of 30", vAt, "running/denoise", "denoise 3 of 30", vAt.AddSeconds(6)));
        Assert.False(TechieRagCartoon.SaveLine("running/denoise", "denoise 3 of 30", vAt, "running/denoise", "denoise 3 of 30", vAt.AddMinutes(1)));
        Assert.True(TechieRagCartoon.SaveLine("running/denoise", "denoise 29 of 30", vAt, "running/decode", "video VAE load 1 of 36", vAt.AddSeconds(1)));
    }

    /// <summary>Codex review of 30 Dec 2026, finding 2: an episode made by ComfyUI was shown again after the maker was changed to TechieRag.</summary>
    [Fact(DisplayName = "REQ-RAG-013 TheMakerOfTheTalkingShotsBelongsToTheEpisodesRunKey")]
    public void TheMakerBelongsToTheRunKey()
    {
        var vComfy = TrStudio.Engine.Domain.Episodes.EpisodeService.LocalKey("sdxl", null, "local", "480x864", true, false, null, null, false, true);
        var vRag = TrStudio.Engine.Domain.Episodes.EpisodeService.LocalKey("sdxl", null, "local", "480x864", true, true, null, null, false, true);
        Assert.NotEqual(vComfy, vRag);
        Assert.Equal(vRag, TrStudio.Engine.Domain.Episodes.EpisodeService.LocalKey("sdxl", null, "local", "480x864", true, true, null, null, false, true));
    }

    /// <summary>Codex review of 30 Dec 2026, finding 5: only WAV samples were measured, so an MP3 of any length went to the direct shot call.</summary>
    [TrStudio.Tests.Unit.Video.FfmpegFact(DisplayName = "REQ-UI-212 EveryVoiceSampleMp3IncludedIsMeasuredBeforeTheShotAndRefusedOutside2To15Seconds")]
    public void EveryMp3SampleIsMeasured()
    {
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, null, null, Path.Combine(strFolder, "models"), new ComfyRunGate());
        TechieRagShot With(params string[] aVoices) =>
            new("Picture 1 says: \"Hello\"", [Png("p1.png")], aVoices, Path.Combine(strFolder, "out.mp4"), 5, 480, 864);

        var vLong = Mp3("long.mp3", 20);
        Assert.Contains("long.mp3", vMedia.CheckShot(With(vLong)), StringComparison.Ordinal);
        Assert.Contains("2 to 15 seconds", vMedia.CheckShot(With(vLong)), StringComparison.Ordinal);
        Assert.Contains("together", vMedia.CheckShot(With(Mp3("a.mp3", 8), Mp3("b.mp3", 8))), StringComparison.Ordinal);
        var vBroken = Path.Combine(strFolder, "broken.mp3");
        File.WriteAllBytes(vBroken, [1, 2, 3, 4, 5]);
        Assert.Contains("cannot be read", vMedia.CheckShot(With(vBroken)), StringComparison.Ordinal);
        Assert.Null(vMedia.CheckShot(With(Mp3("good.mp3", 6), Wav("good.wav", 4))));
    }

    /// <summary>Codex review of 30 Dec 2026, finding 4: a 5 second TechieRag clip came back as 1 second and 16:9 when Video studio was opened again.</summary>
    [Fact(DisplayName = "REQ-RAG-012 VideoStudioReadsAClipsTrueLengthAndShapeForOldAndNewClips")]
    public void VideoStudioReadsTheTrueLengthAndShape()
    {
        // A TechieRag clip kept today: its measured length and its size.
        var vNew = new AssetResponse { Width = 480, Height = 864, DurationSeconds = 5.04, ParamsJson = "{\"prompt\":\"x\",\"seconds\":5,\"width\":480,\"height\":864}" };
        Assert.Equal((5.04, "5:9"), TrStudioUI.Services.ClipFacts.Read(vNew));
        // A TechieRag clip kept before this repair: no length stored, so the length it was made for, and its size.
        var vOld = new AssetResponse { Width = 480, Height = 864, ParamsJson = "{\"prompt\":\"x\",\"seconds\":4.5,\"width\":480,\"height\":864}" };
        Assert.Equal((4.5, "5:9"), TrStudioUI.Services.ClipFacts.Read(vOld));
        // A ComfyUI or paid clip reads as before.
        var vComfy = new AssetResponse { ParamsJson = "{\"durationSeconds\":10,\"aspectRatio\":\"16:9\"}" };
        Assert.Equal((10d, "16:9"), TrStudioUI.Services.ClipFacts.Read(vComfy));
        Assert.Equal("4.5", TrStudioUI.Services.ClipFacts.Text(4.5));
        Assert.Equal("5", TrStudioUI.Services.ClipFacts.Text(5.04));
    }

    [TrStudio.Tests.Unit.Video.FfmpegFact(DisplayName = "REQ-RAG-012 AClipsLengthIsMeasuredFromTheMp4ItselfSoAnOldClipShowsItsTrueLength")]
    public void AClipsLengthIsMeasured()
    {
        var vPath = Path.Combine(strFolder, "five.mp4");
        using (var vProcess = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/opt/homebrew/bin/ffmpeg",
            ["-v", "error", "-y", "-f", "lavfi", "-i", "color=c=blue:s=480x864:r=24", "-t", "5", "-pix_fmt", "yuv420p", vPath]) { RedirectStandardError = true })!)
        {
            vProcess.WaitForExit();
        }

        Assert.InRange(TrStudio.Engine.Infrastructure.Storage.Mp4Facts.Seconds(vPath) ?? 0, 4.9, 5.1);
        Assert.Null(TrStudio.Engine.Infrastructure.Storage.Mp4Facts.Seconds(Png("not-a-clip.png")));
    }

    [TrStudio.Tests.Unit.Video.FfmpegFact(DisplayName = "REQ-RAG-012 a clip's shape and length come from the clip itself, not from what was saved with it")]
    public void TheShapeComesFromTheClip()
    {
        var vPath = Path.Combine(strFolder, "tall.mp4");
        using (var vProcess = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/opt/homebrew/bin/ffmpeg",
            ["-v", "error", "-y", "-f", "lavfi", "-i", "color=c=blue:s=480x864:r=24", "-t", "5", "-pix_fmt", "yuv420p", vPath]) { RedirectStandardError = true })!)
        {
            vProcess.WaitForExit();
        }

        var vSaved = new TrStudio.Models.Entities.GeneratedAsset
        {
            AssetId = Guid.NewGuid(), Kind = "video", StoragePath = vPath, Width = 1280, Height = 720, ParamsJson = "{\"durationSeconds\":1,\"aspectRatio\":\"16:9\"}",
            ProvenanceJson = "{\"DurationSeconds\":1}",
        };

        var vAnswer = TrStudio.InProcess.Routes.WorkspaceEndpoints.ToAssetResponse(vSaved);

        Assert.Equal((480, 864), (vAnswer.Width, vAnswer.Height));
        Assert.InRange(vAnswer.DurationSeconds ?? 0, 4.9, 5.1);
        Assert.Equal("5:9", TrStudioUI.Services.ClipFacts.Read(vAnswer).Aspect);
    }

    [Fact(DisplayName = "REQ-UI-212 a WAV cut off after a good header is measured by its real sound and refused")]
    public void ACutOffWavIsRefused()
    {
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, null, null, Path.Combine(strFolder, "models"), new ComfyRunGate());
        var vFull = Wav("cut.wav", 5);
        var vBytes = File.ReadAllBytes(vFull);
        File.WriteAllBytes(vFull, vBytes.Take(44 + 16000 * 2).ToArray());

        var vProblem = vMedia.CheckShot(new("Picture 1 says: \"Hello\"", [Png("p1.png")], [vFull], Path.Combine(strFolder, "out.mp4"), 5, 480, 864));

        Assert.NotNull(vProblem);
        Assert.Contains("cut.wav", vProblem, StringComparison.Ordinal);
    }

    /// <summary>Astra check of 31 Dec 2026, point 5: a five-second WAV cut to three seconds passed, since only the bytes present were measured.</summary>
    [Fact(DisplayName = "REQ-UI-212 a WAV whose header says more sound than the file holds is refused as cut off; streaming sizes 0 and FFFFFFFF still work")]
    public void AWavShorterThanItsHeaderIsRefused()
    {
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, null, null, Path.Combine(strFolder, "models"), new ComfyRunGate());
        var vCut = Wav("five-cut-to-three.wav", 5);
        File.WriteAllBytes(vCut, File.ReadAllBytes(vCut).Take(44 + (16000 * 2 * 3)).ToArray());
        var vZero = Streaming("zero.wav", 4, 0);
        var vOpen = Streaming("open.wav", 4, unchecked((int)0xFFFFFFFF));

        var vProblem = vMedia.CheckShot(new("Picture 1 says: \"Hello\"", [Png("p1.png")], [vCut], Path.Combine(strFolder, "out.mp4"), 5, 480, 864));

        Assert.NotNull(vProblem);
        Assert.Contains("five-cut-to-three.wav", vProblem, StringComparison.Ordinal);
        Assert.Contains("cut off", vProblem, StringComparison.Ordinal);
        Assert.Null(vMedia.CheckShot(new("Picture 1 says: \"Hello\"", [Png("p2.png")], [vZero], Path.Combine(strFolder, "out2.mp4"), 4, 480, 864)));
        Assert.Null(vMedia.CheckShot(new("Picture 1 says: \"Hello\"", [Png("p3.png")], [vOpen], Path.Combine(strFolder, "out3.mp4"), 4, 480, 864)));
    }

    /// <summary>A WAV whose header gives the data size a recorder writes while it streams (0 or FFFFFFFF).</summary>
    private string Streaming(string aName, double aSeconds, int aDataSize)
    {
        var vPath = Wav(aName, aSeconds);
        var vBytes = File.ReadAllBytes(vPath);
        BitConverter.GetBytes(aDataSize).CopyTo(vBytes, 40);
        File.WriteAllBytes(vPath, vBytes);
        return vPath;
    }

    private string Mp3(string aName, double aSeconds)
    {
        var vPath = Path.Combine(strFolder, aName);
        using var vProcess = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/opt/homebrew/bin/ffmpeg",
            ["-v", "error", "-y", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=16000", "-t", aSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture), vPath]) { RedirectStandardError = true })!;
        vProcess.WaitForExit();
        return vPath;
    }

    private TechieRagShot Shot(string aName) =>
        new("Picture 1 looks into the camera and says: \"Hello\"", [Png("p1.png")], [Wav("v1.wav", 3)], Path.Combine(strFolder, aName));

    private string Png(string aName)
    {
        var vPath = Path.Combine(strFolder, aName);
        File.WriteAllBytes(vPath, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        return vPath;
    }

    private string Wav(string aName, double aSeconds)
    {
        const int Rate = 16000;
        var vData = (int)(Rate * aSeconds) * 2;
        using var vStream = new MemoryStream();
        using (var vWriter = new BinaryWriter(vStream, Encoding.ASCII, true))
        {
            vWriter.Write("RIFF"u8.ToArray());
            vWriter.Write(36 + vData);
            vWriter.Write("WAVEfmt "u8.ToArray());
            vWriter.Write(16);
            vWriter.Write((short)1);
            vWriter.Write((short)1);
            vWriter.Write(Rate);
            vWriter.Write(Rate * 2);
            vWriter.Write((short)2);
            vWriter.Write((short)16);
            vWriter.Write("data"u8.ToArray());
            vWriter.Write(vData);
            vWriter.Write(new byte[vData]);
        }

        var vPath = Path.Combine(strFolder, aName);
        File.WriteAllBytes(vPath, vStream.ToArray());
        return vPath;
    }

    private static CatalogModelResponse Model(string aId, string aName, ProviderKind aKind) => new()
    {
        Id = aId,
        DisplayName = aName,
        ProviderKind = aKind,
        Task = aId == TechieRagModels.ShotId ? GenerationTaskType.ImageToVideo : GenerationTaskType.TextToImage,
        IsEnabled = true,
    };

    private static async Task<bool> UntilAsync(Func<bool> aCondition)
    {
        for (var vTry = 0; vTry < 200 && !aCondition(); vTry++)
        {
            await Task.Delay(50);
        }

        return aCondition();
    }

    private static async Task<TechieRagStatus> UntilStateAsync(TechieRagMedia aMedia, string aJobId)
    {
        await UntilAsync(() => aMedia.Get(aJobId)?.IsOver == true);
        return aMedia.Get(aJobId)!;
    }

    /// <summary>Holds the shot at "letting the text model go" until it is cancelled, so no model is ever fetched.</summary>
    private sealed class HoldingFreer : ITechieRagMemoryFreer
    {
        private int intCount;

        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Count => Volatile.Read(ref intCount);

        public async Task FreeAsync(CancellationToken aCancellationToken)
        {
            Interlocked.Increment(ref intCount);
            Entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, aCancellationToken);
        }
    }
}
