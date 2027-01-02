using System.Diagnostics;
using System.Runtime.InteropServices;
using TechieRag.Media;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>SD-Turbo with the published TechieRag engine: one picture from words, from the exact file of the version (REQ-FN-191).</summary>
/// <param name="aRun">The native call; TechieRag's own when null. Tests give a tiny one.</param>
public sealed class SdStudioEngine(SdStudioEngine.Run? aRun = null) : ILocalStudioEngine
{
    /// <summary>One picture: model file, words, width, height, steps, seed, result, and a step report that answers whether to stop.</summary>
    public delegate (int Code, string Error) Run(string aModel, string aPrompt, int aWidth, int aHeight, int aSteps, long aSeed, string aOutput, Func<string, int, int, bool> aProgress);

    private readonly Run objRun = aRun ?? TechieRagPictureNative.Run;

    /// <inheritdoc/>
    public string Engine => LocalModelCatalogue.SdEngine;

    /// <inheritdoc/>
    public IReadOnlyList<StudioModelTask> TasksFor(StudioModelVersion aVersion, string? aLinkSource) => aVersion.ModelId != "sd-turbo" || aVersion.Parts.Count != 1 ? [] :
    [
        new StudioModelTask
        {
            Task = GenerationTaskType.TextToImage, TakesPrompt = true, TakesSeed = true,
            Settings = [EngineSettings.Number("Width", "Width", "512", 64, 1024), EngineSettings.Number("Height", "Height", "512", 64, 1024), EngineSettings.Number("Steps", "Steps", "4", 1, 4)],
        },
    ];

    /// <inheritdoc/>
    public StudioError? Refusal(LocalStudioWork aWork) => EngineSettings.Multiple(aWork.Settings, 64);

    /// <inheritdoc/>
    public async Task<LocalStudioMade> MakeAsync(LocalStudioWork aWork, IProgress<LocalStudioStep> aProgress, CancellationToken aCancellationToken)
    {
        var vOutput = aWork.OutputBase + ".png";
        var (vCode, vError) = await Task.Factory.StartNew(
            () => objRun(aWork.Version.Parts[0].LocalPath!, aWork.Prompt, aWork.Settings.Width ?? 512, aWork.Settings.Height ?? 512, aWork.Settings.Steps ?? 4, aWork.Seed ?? 1, vOutput, (aStage, aDone, aTotal) =>
            {
                aProgress.Report(EngineSettings.Step("Drawing", aStage, aDone, aTotal));
                return aCancellationToken.IsCancellationRequested;
            }), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(false);
        aCancellationToken.ThrowIfCancellationRequested();
        return vCode == 0 ? new LocalStudioMade(vOutput) : throw new StudioContractException(new StudioError(StudioErrorCode.EngineFailed, "The picture engine stopped, so nothing was kept. Try again.", true, $"{vCode}: {vError}"));
    }
}

/// <summary>
/// MiniMax H3 with the published TechieRag engine: a clip of up to 15 seconds from pictures, words and voice samples (REQ-FN-191, REQ-FN-197).
/// This form takes no exact first frame and follows no recording. It always makes sound; for a silent clip the sound track is taken off.
/// </summary>
/// <param name="aFreer">Lets a text model outside this app go first, as before every shot (BRD-349).</param>
/// <param name="aRun">The native call; TechieRag's own when null. Tests give a tiny one.</param>
/// <param name="aWithoutSound">Copies a clip without its sound; ffmpeg when null.</param>
public sealed class H3StudioEngine(ITechieRagMemoryFreer? aFreer = null, H3StudioEngine.Run? aRun = null, Func<string, string, CancellationToken, Task>? aWithoutSound = null) : ILocalStudioEngine
{
    /// <summary>One clip: model folder, the work, frames, result, and a step report that answers whether to stop.</summary>
    public delegate (int Code, string Error) Run(string aFolder, LocalStudioWork aWork, int aFrames, string aOutput, Func<string, int, int, bool> aProgress);

    private readonly Run objRun = aRun ?? Native;
    private readonly Func<string, string, CancellationToken, Task> objWithoutSound = aWithoutSound ?? WithoutSoundAsync;

    /// <inheritdoc/>
    public string Engine => LocalModelCatalogue.H3Engine;

    /// <inheritdoc/>
    public IReadOnlyList<StudioModelTask> TasksFor(StudioModelVersion aVersion, string? aLinkSource)
    {
        // Only the talking form in TechieRag's own layout; the other forms wait for an engine that runs them.
        if (aVersion.ModelId != "minimax-h3" || aVersion.Format != "safetensors" || !aVersion.Parts.Any(aPart => aPart.FileName.StartsWith("Ref2VA/", StringComparison.Ordinal)))
        {
            return [];
        }

        var vClip = new StudioModelTask
        {
            Task = GenerationTaskType.ImageToVideo, TakesPrompt = true, TakesSeed = true, MakesSound = true,
            Inputs = [new StudioModelInput(StudioReferenceRole.Reference, 1, 9), new StudioModelInput(StudioReferenceRole.VoiceSample, 0, 3)],
            Settings =
            [
                EngineSettings.Number("Width", "Width", "480", 64, 1280), EngineSettings.Number("Height", "Height", "864", 64, 1280), EngineSettings.Number("Seconds", "Length in seconds", "5", 1, 15, "float"),
                EngineSettings.Number("Steps", "Steps", "30", 1, 50), new ModelParamSpec { Key = nameof(StudioGenerationSettings.WithSound), Type = "bool", Label = "With sound", DefaultValue = "true" },
            ],
        };
        return [vClip, vClip with { Task = GenerationTaskType.LipSync, Inputs = [new StudioModelInput(StudioReferenceRole.Reference, 1, 9), new StudioModelInput(StudioReferenceRole.VoiceSample, 1, 3)] }];
    }

    /// <inheritdoc/>
    public StudioError? Refusal(LocalStudioWork aWork) =>
        EngineSettings.Multiple(aWork.Settings, 32) ?? (string.IsNullOrWhiteSpace(aWork.Prompt) ? new StudioError(StudioErrorCode.InvalidRequest, "Write the direction: scene, action, camera and what is said.") : EnginePictures.Problem(aWork) ?? VoiceProblem(aWork));

    /// <inheritdoc/>
    public (StudioGenerationSettings Settings, IReadOnlyList<StudioSettingDifference> Differences) Settle(GenerationTaskType aTask, StudioGenerationSettings aSettings)
    {
        // The engine makes 24 frames a second and only whole steps of frames; the length that comes out is said before it starts.
        var vAsked = aSettings.Seconds ?? 5;
        var vReal = Math.Round(MediaGenerator.FramesFor(vAsked) / 24.0, 2);
        return Math.Abs(vReal - vAsked) < 0.005 ? (aSettings, [])
            : (aSettings with { Seconds = vReal }, [new StudioSettingDifference(nameof(StudioGenerationSettings.Seconds), Text(vAsked), Text(vReal), "The engine makes whole steps of frames.")]);
    }

    /// <inheritdoc/>
    public async Task<LocalStudioMade> MakeAsync(LocalStudioWork aWork, IProgress<LocalStudioStep> aProgress, CancellationToken aCancellationToken)
    {
        if (aFreer is not null)
        {
            aProgress.Report(new LocalStudioStep("Letting the text model go first.", null));
            await aFreer.FreeAsync(aCancellationToken).ConfigureAwait(false);
        }

        var vPart = aWork.Version.Parts.First(aOne => aOne.FileName.StartsWith("Ref2VA/", StringComparison.Ordinal));
        var vFolder = vPart.LocalPath![..^(vPart.FileName.Length + 1)];
        var vOutput = aWork.OutputBase + ".mp4";
        var vIsSilent = aWork.Settings.WithSound == false;
        var vMade = vIsSilent ? aWork.OutputBase + "-sound.mp4" : vOutput;
        using var vPictures = await EnginePictures.PrepareAsync(aWork, aCancellationToken).ConfigureAwait(false);
        var (vCode, vError) = await Task.Factory.StartNew(
            () => objRun(vFolder, vPictures.Work, MediaGenerator.FramesFor(aWork.Settings.Seconds ?? 5), vMade, (aStage, aDone, aTotal) =>
            {
                aProgress.Report(EngineSettings.Step("Making the clip", aStage, aDone, aTotal));
                return aCancellationToken.IsCancellationRequested;
            }), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(false);
        aCancellationToken.ThrowIfCancellationRequested();
        if (vCode != 0 || !File.Exists(vMade))
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.EngineFailed, "The video engine stopped, so nothing was kept. Try again.", true, $"{vCode}: {vError}"));
        }

        if (vIsSilent)
        {
            aProgress.Report(new LocalStudioStep("Taking the sound off.", null));
            await objWithoutSound(vMade, vOutput, aCancellationToken).ConfigureAwait(false);
            File.Delete(vMade);
        }

        return new LocalStudioMade(vOutput);
    }

    /// <summary>What is wrong with the voice samples, for every engine that takes them; null when nothing is.</summary>
    internal static StudioError? VoiceProblem(LocalStudioWork aWork)
    {
        var vVoices = aWork.Files(StudioReferenceRole.VoiceSample);
        if (vVoices.Count == 0)
        {
            return null;
        }

        try
        {
            var vLengths = vVoices.Select(TechieRagMedia.SoundLength).ToArray();
            return vLengths.Any(aLength => aLength is null) ? new StudioError(StudioErrorCode.InputNotSupported, "A voice sample cannot be read as sound. Pick a WAV or MP3 file of 2 to 15 seconds.")
                : vLengths.Any(aLength => aLength is < 2 or > 15) || vLengths.Sum() > 15 ? new StudioError(StudioErrorCode.InputNotSupported, "Each voice sample must be 2 to 15 seconds, and all together at most 15.") : null;
        }
        catch (TechieRagRefusal vNo)
        {
            return new StudioError(StudioErrorCode.InputNotSupported, vNo.Message);
        }
    }

    private static (int Code, string Error) Native(string aFolder, LocalStudioWork aWork, int aFrames, string aOutput, Func<string, int, int, bool> aProgress)
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.ModelIncompatible, "This version needs a Mac with Apple Silicon."));
        }

        try
        {
            TechieRagNative.PrepareH3(TechieRagMedia.ProgramPath("ffmpeg"), TechieRagMedia.ProgramPath("ffprobe"));
        }
        catch (TechieRagRefusal vNo)
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.EngineFailed, vNo.Message, true), vNo);
        }

        if (TechieRagNative.CheckH3(aFolder) is { } vWrong)
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.ModelNotReady, "The engine cannot read this version's files. Look again in Model Library.", false, vWrong));
        }

        return TechieRagNative.RunH3(aFolder, aWork.Prompt, aWork.Settings.Width ?? 480, aWork.Settings.Height ?? 864, aFrames, aWork.Settings.Steps ?? 30, unchecked((ulong)(aWork.Seed ?? 1)), aOutput,
            aWork.Files(StudioReferenceRole.Reference), aWork.Files(StudioReferenceRole.VoiceSample), true, aProgress);
    }

    private static async Task WithoutSoundAsync(string aFrom, string aTo, CancellationToken aCancellationToken)
    {
        var vStart = new ProcessStartInfo(TechieRagMedia.ProgramPath("ffmpeg")) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var vArgument in new[] { "-v", "error", "-nostdin", "-y", "-i", aFrom, "-map", "0:v:0", "-c", "copy", "-an", "-movflags", "+faststart", aTo })
        {
            vStart.ArgumentList.Add(vArgument);
        }

        using var vProcess = Process.Start(vStart) ?? throw new InvalidOperationException("ffmpeg did not start.");
        try
        {
            var vSays = vProcess.StandardError.ReadToEndAsync(aCancellationToken);
            await vProcess.StandardOutput.ReadToEndAsync(aCancellationToken).ConfigureAwait(false);
            await vProcess.WaitForExitAsync(aCancellationToken).ConfigureAwait(false);
            if (vProcess.ExitCode != 0)
            {
                throw new StudioContractException(new StudioError(StudioErrorCode.EngineFailed, "The clip was made, but its sound could not be taken off, so it was not kept.", true, await vSays.ConfigureAwait(false)));
            }
        }
        finally
        {
            if (!vProcess.HasExited)
            {
                vProcess.Kill(true);
            }
        }
    }

    private static string Text(double aNumber) => aNumber.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>What both engines say about settings and steps.</summary>
internal static class EngineSettings
{
    public static ModelParamSpec Number(string aKey, string aLabel, string aDefault, double aMinimum, double aMaximum, string aType = "int") => new() { Key = aKey, Label = aLabel, Type = aType, DefaultValue = aDefault, Min = aMinimum, Max = aMaximum };

    public static StudioError? Multiple(StudioGenerationSettings aSettings, int aStep) =>
        aSettings.Width % aStep is null or 0 && aSettings.Height % aStep is null or 0 ? null : new StudioError(StudioErrorCode.InvalidRequest, $"Width and height must be multiples of {aStep}.");

    public static LocalStudioStep Step(string aVerb, string aStage, int aDone, int aTotal) =>
        aTotal > 0 ? new LocalStudioStep($"{aVerb}: {aStage}, {aDone} of {aTotal}.", (int)Math.Clamp(100.0 * aDone / aTotal, 0, 100)) : new LocalStudioStep($"{aVerb}: {aStage}.", null);
}
