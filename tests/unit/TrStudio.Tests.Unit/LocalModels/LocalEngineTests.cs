using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using static TrStudio.Models.Contracts.StudioReferenceRole;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>The two engines of this app (REQ-FN-191, REQ-FN-197): what they say they can do, and what they hand to the native code. No model is loaded.</summary>
public sealed class LocalEngineTests : IDisposable
{
    private readonly string strRoot = Directory.CreateDirectory(Path.Combine(TestTemp.Root, "engines-" + Guid.NewGuid().ToString("N"))).FullName;
    private readonly List<LocalStudioStep> objSteps = [];

    public void Dispose() => Directory.Delete(strRoot, true);

    [Fact(DisplayName = "REQ-UI-215 EachEngineClaimsOnlyTheVersionsItReallyRuns")]
    public void Claims()
    {
        var vVersions = LocalModelCatalogue.GetDefinitions("https://huggingface.co").Select(Version).ToArray();
        Assert.Equal([GenerationTaskType.TextToImage], new SdStudioEngine().TasksFor(vVersions.Single(aVersion => aVersion.ModelId == "sd-turbo"), null).Select(aTask => aTask.Task));
        var vH3 = new H3StudioEngine();
        Assert.Equal(2, vVersions.Count(aVersion => aVersion.ModelId == "minimax-h3"));
        var vTalking = Assert.Single(vVersions, aVersion => vH3.TasksFor(aVersion, null).Count > 0);
        Assert.Contains("Ref2VA", vTalking.VersionName);
        Assert.Equal([GenerationTaskType.ImageToVideo, GenerationTaskType.LipSync], vH3.TasksFor(vTalking, null).Select(aTask => aTask.Task));
        Assert.DoesNotContain(vH3.TasksFor(vTalking, null).SelectMany(aTask => aTask.Inputs), aInput => aInput.Role is FirstFrame or LastFrame or Soundtrack or MotionClip or SourceClip);
        Assert.DoesNotContain(vVersions, aVersion => aVersion.ModelId.StartsWith("ltx", StringComparison.Ordinal) && (vH3.TasksFor(aVersion, null).Count > 0 || new SdStudioEngine().TasksFor(aVersion, null).Count > 0));
    }

    [Fact(DisplayName = "REQ-FN-191 ThePictureEngineGetsTheExactFileTheSeedAndTheStop")]
    public async Task Picture()
    {
        (string Model, string Prompt, int Width, int Height, int Steps, long Seed)? vGot = null;
        using var vStop = new CancellationTokenSource();
        var vStopped = false;
        var vEngine = new SdStudioEngine((aModel, aPrompt, aWidth, aHeight, aSteps, aSeed, aOutput, aProgress) =>
        {
            vGot = (aModel, aPrompt, aWidth, aHeight, aSteps, aSeed);
            Assert.False(aProgress("sampling", 1, 2));
            if (aPrompt == "stop")
            {
                vStop.Cancel();
                vStopped = aProgress("sampling", 2, 2);
            }

            File.WriteAllBytes(aOutput, TinyMedia.Png(aWidth, aHeight));
            return aPrompt == "fail" ? (3, "no memory") : (0, string.Empty);
        });
        var vWork = Work(GenerationTaskType.TextToImage, "a kite") with { Settings = new StudioGenerationSettings { Width = 128, Height = 64, Steps = 2 } };
        Assert.Equal(Path.Combine(strRoot, "out.png"), (await vEngine.MakeAsync(vWork, Tell(), default)).FilePath);
        Assert.Equal((Path.Combine(strRoot, "Ref2VA", "a.safetensors"), "a kite", 128, 64, 2, 9L), vGot);
        Assert.Equal(new LocalStudioStep("Drawing: sampling, 1 of 2.", 50), objSteps[0]);
        Assert.Equal("3: no memory", (await Assert.ThrowsAsync<StudioContractException>(() => vEngine.MakeAsync(vWork with { Prompt = "fail" }, Tell(), default))).Error.Detail);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => vEngine.MakeAsync(vWork with { Prompt = "stop" }, Tell(), vStop.Token));
        Assert.True(vStopped);
        Assert.Null(vEngine.Refusal(vWork));
        Assert.Equal(StudioErrorCode.InvalidRequest, vEngine.Refusal(vWork with { Settings = new StudioGenerationSettings { Width = 100, Height = 64 } })!.Code);
    }

    [Fact(DisplayName = "REQ-FN-191 TheClipEngineGetsTheFolderTheFramesAndTheReferencesAndASilentClipLosesItsSound")]
    public async Task Clip()
    {
        (string Folder, int Frames, string[] Pictures, string[] Voices)? vGot = null;
        var vEngine = new H3StudioEngine(null, (aFolder, aWork, aFrames, aOutput, aProgress) =>
        {
            vGot = (aFolder, aFrames, [.. aWork.Files(Reference)], [.. aWork.Files(VoiceSample)]);
            aProgress("denoise", 3, 4);
            File.WriteAllBytes(aOutput, TinyMedia.Mp4(64, 64, 2, true));
            return (0, string.Empty);
        }, async (aFrom, aTo, aStop) =>
        {
            Assert.True(MadeFile.HasSound(aFrom));
            await File.WriteAllBytesAsync(aTo, TinyMedia.Mp4(64, 64, 2, false), aStop);
        });
        var vWork = Work(GenerationTaskType.ImageToVideo, "she waves", (Reference, "p1.png"), (VoiceSample, "v.wav"), (Reference, "p2.png")) with { Settings = new StudioGenerationSettings { Width = 64, Height = 96, Seconds = 2, WithSound = true } };
        var (vSettled, vDifferences) = vEngine.Settle(vWork.Task, vWork.Settings);
        Assert.Equal(TechieRagFrames(2), vSettled.Seconds!.Value, 2);
        Assert.Equal(vSettled.Seconds == 2 ? 0 : 1, vDifferences.Count);
        Assert.True(MadeFile.HasSound((await vEngine.MakeAsync(vWork, Tell(), default)).FilePath));
        Assert.Equal(strRoot, vGot!.Value.Folder);
        Assert.Equal(["p1.png", "p2.png"], vGot.Value.Pictures.Select(aPath => Path.GetFileName(aPath)));
        Assert.Equal(["v.wav"], vGot.Value.Voices.Select(aPath => Path.GetFileName(aPath)));
        vWork.Settings.WithSound = false;
        var vSilent = await vEngine.MakeAsync(vWork, Tell(), default);
        Assert.False(MadeFile.HasSound(vSilent.FilePath));
        Assert.DoesNotContain(Directory.EnumerateFiles(strRoot), aFile => aFile.EndsWith("-sound.mp4", StringComparison.Ordinal));

        File.WriteAllBytes(Path.Combine(strRoot, "v.wav"), TinyMedia.Wav(3));
        Assert.Null(vEngine.Refusal(vWork));
        Assert.Equal(StudioErrorCode.InvalidRequest, vEngine.Refusal(vWork with { Prompt = " " })!.Code);
        File.WriteAllBytes(Path.Combine(strRoot, "v.wav"), TinyMedia.Wav(1));
        Assert.Equal(StudioErrorCode.InputNotSupported, vEngine.Refusal(vWork)!.Code);
    }

    [Fact(DisplayName = "REQ-FN-191 AWebPictureReachesTheEngineAsPngWithTheSameDotsAndAnUnreadableOneIsRefusedFirst")]
    public async Task WebPictures()
    {
        var vWeb = Path.Combine(strRoot, "p1.webp");
        using (var vDrawn = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(24, 16))
        {
            vDrawn[3, 5] = new SixLabors.ImageSharp.PixelFormats.Rgba32(200, 30, 90);
            await using var vFile = File.Create(vWeb);
            await vDrawn.SaveAsync(vFile, new SixLabors.ImageSharp.Formats.Webp.WebpEncoder { FileFormat = SixLabors.ImageSharp.Formats.Webp.WebpFileFormatType.Lossless });
        }

        File.WriteAllBytes(Path.Combine(strRoot, "p2.png"), TinyMedia.Png(16, 16));
        var vBefore = File.ReadAllBytes(vWeb);
        string[] vGot = [];
        var vEngine = new H3StudioEngine(null, (_, aWork, _, aOutput, _) =>
        {
            vGot = [.. aWork.Files(Reference)];
            using var vSeen = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(vGot[0]);
            Assert.Equal((24, 16, new SixLabors.ImageSharp.PixelFormats.Rgba32(200, 30, 90)), (vSeen.Width, vSeen.Height, vSeen[3, 5]));
            Assert.Equal([0x89, 0x50, 0x4E, 0x47], File.ReadAllBytes(vGot[0])[..4]);
            File.WriteAllBytes(aOutput, TinyMedia.Mp4(64, 64, 2, true));
            return (0, string.Empty);
        });
        var vWork = Work(GenerationTaskType.ImageToVideo, "she waves", (Reference, "p1.webp"), (Reference, "p2.png")) with { Settings = new StudioGenerationSettings { Width = 64, Height = 96, Seconds = 2 } };
        Assert.Null(vEngine.Refusal(vWork));
        await vEngine.MakeAsync(vWork, Tell(), default);
        Assert.Equal(Path.Combine(strRoot, "p2.png"), vGot[1]);
        Assert.False(File.Exists(vGot[0]));
        Assert.Equal(vBefore, File.ReadAllBytes(vWeb));

        // A phone's HEIC photo: said before the work starts, not after minutes of loading.
        File.WriteAllBytes(Path.Combine(strRoot, "p2.png"), [0, 0, 0, 24, .. "ftypheic"u8, 0, 0, 0, 0]);
        Assert.Equal(StudioErrorCode.InputNotSupported, vEngine.Refusal(vWork)?.Code);
    }

    [Fact(DisplayName = "REQ-NFR-039 ThePublishedPictureEngineAnswersADirectCallAndAMissingFileIsAPlainFailure")]
    public async Task TheNativeCallIsBound()
    {
        // The carried library itself, with a file that is not there: it proves the call fits, and loads nothing.
        var vError = await Assert.ThrowsAsync<StudioContractException>(() => new SdStudioEngine().MakeAsync(Work(GenerationTaskType.TextToImage, "a kite") with { Settings = new StudioGenerationSettings { Width = 64, Height = 64, Steps = 1 } }, Tell(), default));
        Assert.Equal(StudioErrorCode.EngineFailed, vError.Error.Code);
        Assert.False(File.Exists(Path.Combine(strRoot, "out.png")));
    }

    private static double TechieRagFrames(double aSeconds) => Math.Round(global::TechieRag.Media.MediaGenerator.FramesFor(aSeconds) / 24.0, 2);

    private static StudioModelVersion Version(LocalModelDefinition aDefinition) => new()
    {
        ModelId = aDefinition.ModelId, VersionName = aDefinition.VersionName, Format = aDefinition.Format, Engine = aDefinition.Engine, Parts = [.. aDefinition.Files.Select(aFile => new StudioModelPart { FileName = aFile.FileName })],
    };

    private Now Tell() => new(objSteps);

    private LocalStudioWork Work(GenerationTaskType aTask, string aPrompt, params (StudioReferenceRole Role, string Name)[] aInputs) => new()
    {
        Version = new StudioModelVersion { VersionId = "v", ModelName = "Tiny", Parts = [new StudioModelPart { FileName = "Ref2VA/a.safetensors", LocalPath = Path.Combine(strRoot, "Ref2VA", "a.safetensors") }] },
        Task = aTask, Prompt = aPrompt, Seed = 9, OutputBase = Path.Combine(strRoot, "out"), Inputs = [.. aInputs.Select(aInput => new LocalStudioInput(aInput.Role, Path.Combine(strRoot, aInput.Name)))],
    };

    private sealed class Now(List<LocalStudioStep> aSteps) : IProgress<LocalStudioStep>
    {
        public void Report(LocalStudioStep value) => aSteps.Add(value);
    }
}
