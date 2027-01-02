using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using TechieRag.Media;
using TrStudio.Engine.Infrastructure.Storage;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>Which TechieRag model a request or a fetch is for (BRD-363).</summary>
public enum TechieRagModel
{
    /// <summary>SD-Turbo: a picture from a line of text.</summary>
    Picture,

    /// <summary>MiniMax H3 (Ref2VA): a shot with sound from pictures, a direction and voice samples.</summary>
    TalkingShot,
}

/// <summary>A picture through TechieRag (BRD-364, BRD-365).</summary>
/// <param name="Prompt">The line of text.</param>
/// <param name="OutputPath">The PNG to write.</param>
/// <param name="Width">Width, a multiple of 64.</param>
/// <param name="Height">Height, a multiple of 64.</param>
/// <param name="Steps">Steps, 1 to 4.</param>
/// <param name="Seed">The seed.</param>
public sealed record TechieRagPicture(string Prompt, string OutputPath, int Width = 512, int Height = 512, int Steps = 4, long Seed = 42)
{
    /// <summary>Whom its pictures show, each real person with the photo; the result's own record says the same.</summary>
    public IReadOnlyList<Characters.DepictedPerson> Shown { get; init; } = [];

    /// <summary>Asked once more when the job has its turn, right before anything is made, and when it is finished: a plain line refuses it, null lets it go.</summary>
    public Func<CancellationToken, Task<string?>>? Refuses { get; init; }
}

/// <summary>A shot through TechieRag (BRD-366, BRD-367): pictures, a direction, and none to three voice samples.</summary>
/// <param name="Prompt">The direction: scene, action, camera and the spoken line in quotes.</param>
/// <param name="Pictures">The reference pictures, Picture 1 first.</param>
/// <param name="Voices">The voice samples, each 2 to 15 seconds, at most three, 15 seconds together.</param>
/// <param name="OutputPath">The MP4 to write.</param>
/// <param name="Seconds">The length, up to 15.</param>
/// <param name="Width">Width, a multiple of 32.</param>
/// <param name="Height">Height, a multiple of 32.</param>
/// <param name="Steps">Denoising steps.</param>
/// <param name="Seed">The seed.</param>
public sealed record TechieRagShot(
    string Prompt, IReadOnlyList<string> Pictures, IReadOnlyList<string> Voices, string OutputPath,
    double Seconds = 5, int Width = 480, int Height = 864, int Steps = 30, long Seed = 42)
{
    /// <summary>Whom its pictures show, each real person with the photo; the result's own record says the same.</summary>
    public IReadOnlyList<Characters.DepictedPerson> Shown { get; init; } = [];

    /// <summary>Asked once more when the job has its turn, right before anything is made, and when it is finished: a plain line refuses it, null lets it go.</summary>
    public Func<CancellationToken, Task<string?>>? Refuses { get; init; }
}

/// <summary>Where a TechieRag job stands, for the screen that asked (BRD-366, BRD-371).</summary>
/// <param name="JobId">The job.</param>
/// <param name="Label">What it makes, in a few words.</param>
/// <param name="State">waiting, fetching, making, done, failed or cancelled.</param>
/// <param name="Line">One plain line for the screen.</param>
/// <param name="Stage">The stage TechieRag reports (fetch, text encoder, denoise, video VAE, FFmpeg …).</param>
/// <param name="Completed">Steps or bytes done in the stage.</param>
/// <param name="Total">The stage's size; 0 when unknown.</param>
/// <param name="FilePath">The finished file.</param>
/// <param name="Seconds">How long the making took, without the wait and the fetch.</param>
public sealed record TechieRagStatus(
    string JobId, string Label, string State, string Line, string? Stage = null, long Completed = 0, long Total = 0,
    string? FilePath = null, double Seconds = 0)
{
    /// <summary>Whether the job has ended.</summary>
    public bool IsOver => State is "done" or "failed" or "cancelled";
}

/// <summary>A request TechieRag refuses before anything is fetched, or a failure, as one plain line (BRD-370).</summary>
public sealed class TechieRagRefusal : Exception
{
    /// <summary>Creates the refusal.</summary>
    /// <param name="aLine">The plain line.</param>
    public TechieRagRefusal(string aLine) : base(aLine)
    {
    }

    /// <summary>Creates the refusal with its cause.</summary>
    /// <param name="aLine">The plain line.</param>
    /// <param name="aInner">The cause.</param>
    public TechieRagRefusal(string aLine, Exception aInner) : base(aLine, aInner)
    {
    }
}

/// <summary>Lets a large local text model go before a TechieRag shot, as before pictures (BRD-349, BRD-371).</summary>
public interface ITechieRagMemoryFreer
{
    /// <summary>Unloads the local text model when one is loaded.</summary>
    /// <param name="aCancellationToken">Cancels the request.</param>
    Task FreeAsync(CancellationToken aCancellationToken);
}

/// <summary>
/// TechieRag's pictures and shots inside TrStudio's own program (ADR-076, ADR-077). One <see cref="MediaGenerator"/>
/// for the app; one picture or shot at a time, a second waits and says so (BRD-371). Everything made stays on this
/// Mac; the only thing sent out is the model fetch from Hugging Face (BRD-372).
/// </summary>
public interface ITechieRagMedia
{
    /// <summary>The folder TechieRag's models live in, in the owner's real home.</summary>
    string ModelRoot { get; }

    /// <summary>The folder of one model.</summary>
    /// <param name="aModel">The model.</param>
    /// <returns>The folder.</returns>
    string ModelFolder(TechieRagModel aModel);

    /// <summary>Checks on disk only, without fetching, that a model's files are there and readable.</summary>
    /// <param name="aModel">The model.</param>
    /// <returns>Null when ready; otherwise what is wrong, in one line.</returns>
    string? CheckOnDisk(TechieRagModel aModel);

    /// <summary>Starts a picture in the background.</summary>
    /// <returns>The job id.</returns>
    string StartPicture(TechieRagPicture aRequest, string aLabel);

    /// <summary>Starts a shot in the background.</summary>
    /// <returns>The job id.</returns>
    string StartShot(TechieRagShot aRequest, string aLabel);

    /// <summary>Makes a picture and waits for it.</summary>
    Task<TechieRagStatus> MakePictureAsync(TechieRagPicture aRequest, string aLabel, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken);

    /// <summary>Makes a shot and waits for it.</summary>
    Task<TechieRagStatus> MakeShotAsync(TechieRagShot aRequest, string aLabel, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken);

    /// <summary>Where a job stands.</summary>
    /// <returns>The status, or null for an unknown job.</returns>
    TechieRagStatus? Get(string aJobId);

    /// <summary>The model folders a picture or a shot works in or waits for now, so nothing is removed or fetched beside it.</summary>
    /// <returns>The folders; none when nothing runs or waits.</returns>
    IReadOnlyList<string> FoldersInUse() => [];

    /// <summary>Cancels a job: a picture finishes, a shot stops at the engine's next step.</summary>
    /// <returns>Whether the job was known and still running.</returns>
    bool Cancel(string aJobId);

    /// <summary>The checks TechieRag makes before fetching, as one plain line, or null when the request may go.</summary>
    string? CheckShot(TechieRagShot aRequest);

    /// <summary>The checks TechieRag makes before fetching, as one plain line, or null when the request may go.</summary>
    string? CheckPicture(TechieRagPicture aRequest);
}

/// <inheritdoc cref="ITechieRagMedia"/>
public sealed class TechieRagMedia : ITechieRagMedia
{
    private static readonly string[] FfmpegFolders = ["/opt/homebrew/bin", "/usr/local/bin", "/usr/bin"];
    private readonly SemaphoreSlim objGate = new(1, 1);
    private readonly TrStudio.Engine.Domain.Comfy.ComfyRunGate objHeavy;
    private readonly SdStudioEngine.Run? objDraw;

    /// <summary>The files each model needs here, with their exact sizes, from the app's own pinned lists.</summary>
    private static readonly Lazy<Dictionary<TechieRagModel, (string Name, long Size)[]>> cWhole = new(() =>
    {
        var vLists = ModelSources.LocalModelCatalogue.GetDefinitions(string.Empty);
        (string, long)[] Files(string aEngine, string aBelow) => [.. vLists.First(aList => aList.Engine == aEngine).Files.Where(aFile => aFile.FileName.StartsWith(aBelow, StringComparison.Ordinal)).Select(aFile => (aFile.FileName, aFile.SizeBytes!.Value))];
        return new() { [TechieRagModel.Picture] = Files(ModelSources.LocalModelCatalogue.SdEngine, string.Empty), [TechieRagModel.TalkingShot] = Files(ModelSources.LocalModelCatalogue.H3Engine, "Ref2VA/") };
    });
    private readonly ConcurrentDictionary<string, TechieRagStatus> objJobs = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> objCancels = new();
    private readonly ConcurrentDictionary<string, TechieRagModel> objModels = new();
    private readonly ITechieRagMemoryFreer? objFreer;
    private readonly ILogger<TechieRagMedia> objLogger;
    private volatile string? strRunning;

    /// <summary>Creates the service.</summary>
    /// <param name="aLogger">The log.</param>
    /// <param name="aFreer">Lets a local text model go before a shot.</param>
    /// <param name="aModelRoot">The model root; the owner's ~/Library/Application Support/TechieRag/models when null.</param>
    /// <param name="aHeavy">The app's one-heavy-model gate; the shared one when null.</param>
    public TechieRagMedia(ILogger<TechieRagMedia> aLogger, ITechieRagMemoryFreer? aFreer = null, string? aModelRoot = null,
        TrStudio.Engine.Domain.Comfy.ComfyRunGate? aHeavy = null, SdStudioEngine.Run? aDraw = null)
    {
        objDraw = aDraw;
        objHeavy = aHeavy ?? TrStudio.Engine.Domain.Comfy.ComfyRunGate.Shared;
        objLogger = aLogger;
        objFreer = aFreer;
        ModelRoot = aModelRoot ?? Path.Combine(MacHome.RealHome(), "Library", "Application Support", "TechieRag", "models");
    }

    /// <inheritdoc/>
    public string ModelRoot { get; }

    /// <summary>The package model behind each TrStudio model.</summary>
    /// <param name="aModel">The model.</param>
    /// <returns>The package's model.</returns>
    public static MediaModel PackageModel(TechieRagModel aModel) =>
        aModel == TechieRagModel.Picture ? MediaModel.SdTurbo : MediaModel.MiniMaxH3Talking;

    /// <inheritdoc/>
    public string ModelFolder(TechieRagModel aModel) => PackageModel(aModel).GetDirectory(ModelRoot);

    /// <inheritdoc/>
    public string? CheckOnDisk(TechieRagModel aModel)
    {
        var vFolder = ModelFolder(aModel);
        try
        {
            if (!Directory.Exists(vFolder))
            {
                return $"Not on this Mac yet: {vFolder}. Press Download in Model Library.";
            }

            if (aModel == TechieRagModel.Picture)
            {
                var vPicture = PictureFile();
                return !vPicture.Exists ? $"The picture model file is not in {vFolder}. Press Download in Model Library."
                    : vPicture.Length != cWhole.Value[TechieRagModel.Picture][0].Size ? $"The picture model file is not whole ({vPicture.Length / 1_000_000} MB). Press Download in Model Library to carry on." : null;
            }

            // The engine reads only the heads, so a file that was cut off is found by its size here.
            var vCut = cWhole.Value[aModel].Count(aFile => new FileInfo(Path.Combine(vFolder, aFile.Name)) is var vHere && (!vHere.Exists || vHere.Length != aFile.Size));
            return vCut > 0 ? $"{vCut} {(vCut == 1 ? "file" : "files")} of the talking-shot model {(vCut == 1 ? "is" : "are")} missing or not whole in {vFolder}. Press Download in Model Library to carry on." : TechieRagNative.CheckH3(vFolder);
        }
        catch (UnauthorizedAccessException)
        {
            return $"TrStudio may not read {vFolder}.";
        }
        catch (DllNotFoundException vException)
        {
            return $"TechieRag's shot engine is missing from the app: {vException.Message}";
        }
    }

    /// <inheritdoc/>
    public string? CheckPicture(TechieRagPicture aRequest)
    {
        if (string.IsNullOrWhiteSpace(aRequest.Prompt))
        {
            return "Type what the picture shows.";
        }

        if (aRequest.Width <= 0 || aRequest.Height <= 0 || aRequest.Width % 64 != 0 || aRequest.Height % 64 != 0)
        {
            return "The size must be a multiple of 64 (512 by 512 at first).";
        }

        return aRequest.Steps is < 1 or > 4 ? "SD-Turbo needs 1 to 4 steps." : null;
    }

    /// <inheritdoc/>
    public string? CheckShot(TechieRagShot aRequest)
    {
        if (string.IsNullOrWhiteSpace(aRequest.Prompt))
        {
            return "Write the direction: scene, action, camera and what is said.";
        }

        if (aRequest.Pictures.Count == 0)
        {
            return "Pick at least one picture: TechieRag needs a picture of the people in the shot.";
        }

        if (aRequest.Pictures.Count > 9)
        {
            return "TechieRag takes at most nine pictures in one shot.";
        }

        if (aRequest.Voices.Count > 3)
        {
            return "TechieRag takes at most three voice samples in one shot.";
        }

        if (aRequest.Seconds is <= 0 or > 15)
        {
            return "A shot is at most 15 seconds.";
        }

        if (aRequest.Width <= 0 || aRequest.Height <= 0 || aRequest.Width % 32 != 0 || aRequest.Height % 32 != 0)
        {
            return "The size must be a multiple of 32 (480 by 864 at first).";
        }

        var vMissing = aRequest.Pictures.Concat(aRequest.Voices).FirstOrDefault(f => !File.Exists(f));
        if (vMissing is not null)
        {
            return $"The file is not there: {Path.GetFileName(vMissing)}.";
        }

        double vTogether = 0;
        foreach (var vVoice in aRequest.Voices)
        {
            // Codex review of 30 Dec 2026, finding 5: every sample is measured before the shot, an MP3 as well as a WAV; one that cannot be
            // read is refused, because the direct call to the shot engine (TR-RAG-012) does not check it again.
            double? vLength;
            try
            {
                vLength = SoundSeconds(vVoice);
            }
            catch (TechieRagRefusal vNoProgram)
            {
                return vNoProgram.Message;
            }

            if (vLength is null)
            {
                return $"The voice sample {Path.GetFileName(vVoice)} cannot be read as sound. Pick a WAV or MP3 file of 2 to 15 seconds.";
            }

            if (vLength < 2 || vLength > 15)
            {
                return $"The voice sample {Path.GetFileName(vVoice)} is {vLength:0.0} seconds: each must be 2 to 15 seconds.";
            }

            vTogether += vLength.Value;
        }

        if (vTogether > 15)
        {
            return $"The voice samples are {vTogether:0.0} seconds together: at most 15.";
        }

        return !RuntimeInformation.ProcessArchitecture.Equals(Architecture.Arm64)
            ? "A talking shot needs a Mac with Apple Silicon."
            : null;
    }

    /// <inheritdoc/>
    public string StartPicture(TechieRagPicture aRequest, string aLabel)
    {
        var vId = NewJob(aLabel, TechieRagModel.Picture);
        _ = Task.Run(() => RunPictureAsync(vId, aRequest, null, objCancels[vId].Token));
        return vId;
    }

    /// <inheritdoc/>
    public string StartShot(TechieRagShot aRequest, string aLabel)
    {
        var vId = NewJob(aLabel, TechieRagModel.TalkingShot);
        _ = Task.Run(() => RunShotAsync(vId, aRequest, null, objCancels[vId].Token));
        return vId;
    }

    /// <inheritdoc/>
    public async Task<TechieRagStatus> MakePictureAsync(TechieRagPicture aRequest, string aLabel, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken)
    {
        var vId = NewJob(aLabel, TechieRagModel.Picture);
        using var vLinked = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken, objCancels[vId].Token);
        return await RunPictureAsync(vId, aRequest, aProgress, vLinked.Token).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<TechieRagStatus> MakeShotAsync(TechieRagShot aRequest, string aLabel, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken)
    {
        var vId = NewJob(aLabel, TechieRagModel.TalkingShot);
        using var vLinked = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken, objCancels[vId].Token);
        return await RunShotAsync(vId, aRequest, aProgress, vLinked.Token).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public TechieRagStatus? Get(string aJobId) => objJobs.TryGetValue(aJobId, out var vStatus) ? vStatus : null;

    /// <inheritdoc/>
    public IReadOnlyList<string> FoldersInUse() => [.. objModels.Where(aJob => Get(aJob.Key) is { IsOver: false }).Select(aJob => aJob.Value).Distinct().Select(ModelFolder)];

    /// <inheritdoc/>
    public bool Cancel(string aJobId)
    {
        if (!objCancels.TryGetValue(aJobId, out var vCancel) || Get(aJobId) is not { IsOver: false })
        {
            return false;
        }

        vCancel.Cancel();
        return true;
    }

    private string NewJob(string aLabel, TechieRagModel aModel)
    {
        var vId = "trag-" + Guid.NewGuid().ToString("N")[..12];
        objModels[vId] = aModel;
        objCancels[vId] = new CancellationTokenSource();
        objJobs[vId] = new TechieRagStatus(vId, aLabel, "waiting", "Waiting to start.");
        return vId;
    }

    private void Set(string aId, TechieRagStatus aStatus, IProgress<TechieRagStatus>? aProgress)
    {
        objJobs[aId] = aStatus;
        aProgress?.Report(aStatus);
    }

    /// <summary>Waits for the one before (BRD-371); the job says so while it waits.</summary>
    private async Task EnterAsync(string aId, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken)
    {
        var vLabel = objJobs[aId].Label;
        if (!objGate.Wait(0))
        {
            var vBefore = strRunning is { } vRunning && objJobs.TryGetValue(vRunning, out var vRun) ? vRun.Label : "another picture or shot";
            Set(aId, new TechieRagStatus(aId, vLabel, "waiting", $"Waiting for the one before: {vBefore}. It starts by itself when that one is finished."), aProgress);
            await objGate.WaitAsync(aCancellationToken).ConfigureAwait(false);
        }

        // One heavy model in memory at a time (BRD-371, ADR-077): a ComfyUI picture or clip of this app finishes first.
        if (objHeavy.IsHeld)
        {
            Set(aId, new TechieRagStatus(aId, vLabel, "waiting", "Waiting for ComfyUI to finish the picture or clip it is making. It starts by itself when that one is finished."), aProgress);
        }

        try
        {
            await objHeavy.WaitAsync(aCancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            objGate.Release();
            throw;
        }

        strRunning = aId;
    }

    private void Leave(string aId)
    {
        if (strRunning == aId)
        {
            strRunning = null;
        }

        objHeavy.Release();
        objGate.Release();
    }

    private Progress<MediaProgress> Reporter(string aId, string aVerb, IProgress<TechieRagStatus>? aProgress)
    {
        var vLabel = objJobs[aId].Label;
        return new Progress<MediaProgress>(p =>
        {
            // The check counts bytes, and a row of eleven digits tells nobody anything.
            var vLine = p.Stage == "check" ? $"Checking the model's files{(p.Total > 0 ? $": {100 * p.Completed / p.Total} %" : string.Empty)}."
                : p.Total > 0 ? $"{aVerb}: {p.Stage} {p.Completed} of {p.Total}." : $"{aVerb}: {p.Stage}.";
            Set(aId, new TechieRagStatus(aId, vLabel, "making", vLine, p.Stage, p.Completed, p.Total), aProgress);
        });
    }

    private async Task<TechieRagStatus> RunPictureAsync(string aId, TechieRagPicture aRequest, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken)
    {
        var vLabel = objJobs[aId].Label;
        var vRefused = CheckPicture(aRequest);
        if (vRefused is not null)
        {
            return Fail(aId, vRefused, aProgress);
        }

        try
        {
            await EnterAsync(aId, aProgress, aCancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return Cancelled(aId, aProgress);
        }

        try
        {
            // What was allowed when it was asked for may have been taken back while it waited (BRD-379, BRD-382).
            if (aRequest.Refuses is { } vAsk && await vAsk(aCancellationToken).ConfigureAwait(false) is { } vNo)
            {
                return Fail(aId, vNo, aProgress, aRequest.OutputPath);
            }

            OnlyFromHere(TechieRagModel.Picture);
            Set(aId, new TechieRagStatus(aId, vLabel, "making", "Drawing the picture."), aProgress);
            var vResult = await DrawAsync(aRequest, Reporter(aId, "Drawing", aProgress), aCancellationToken).ConfigureAwait(false);
            // The engine worked for a while; what was taken back meanwhile keeps the result from being used (REQ-FN-192).
            if (aRequest.Refuses is { } vStill && await vStill(CancellationToken.None).ConfigureAwait(false) is { } vLate)
            {
                return Fail(aId, TechieRagSafety.Late(vLate), aProgress, aRequest.OutputPath);
            }

            return Done(aId, vResult.FilePath, vResult.Elapsed.TotalSeconds, aProgress);
        }
        catch (OperationCanceledException)
        {
            return Cancelled(aId, aProgress);
        }
        catch (Exception vException)
        {
            return Fail(aId, Plain(vException), aProgress, aRequest.OutputPath);
        }
        finally
        {
            Leave(aId);
        }
    }

    private async Task<TechieRagStatus> RunShotAsync(string aId, TechieRagShot aRequest, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken)
    {
        var vLabel = objJobs[aId].Label;
        var vRefused = CheckShot(aRequest);
        if (vRefused is not null)
        {
            return Fail(aId, vRefused, aProgress);
        }

        try
        {
            await EnterAsync(aId, aProgress, aCancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return Cancelled(aId, aProgress);
        }

        try
        {
            if (objFreer is not null)
            {
                Set(aId, new TechieRagStatus(aId, vLabel, "making", "Letting the local text model go first."), aProgress);
                try
                {
                    await objFreer.FreeAsync(aCancellationToken).ConfigureAwait(false);
                }
                catch (Exception vException) when (vException is not OperationCanceledException)
                {
                    objLogger.LogWarning("The local text model could not be let go: {Message}", vException.Message);
                }
            }

            // What was allowed when it was asked for may have been taken back while it waited (BRD-379, BRD-382).
            if (aRequest.Refuses is { } vAsk && await vAsk(aCancellationToken).ConfigureAwait(false) is { } vNo)
            {
                return Fail(aId, vNo, aProgress, aRequest.OutputPath);
            }

            OnlyFromHere(TechieRagModel.TalkingShot);
            var vResult = await ShootAsync(aRequest, Reporter(aId, "Making the shot", aProgress), aCancellationToken).ConfigureAwait(false);
            // The engine worked for a while; what was taken back meanwhile keeps the result from being used (REQ-FN-192).
            if (aRequest.Refuses is { } vStill && await vStill(CancellationToken.None).ConfigureAwait(false) is { } vLate)
            {
                return Fail(aId, TechieRagSafety.Late(vLate), aProgress, aRequest.OutputPath);
            }

            return Done(aId, vResult.FilePath, vResult.Elapsed.TotalSeconds, aProgress);
        }
        catch (OperationCanceledException)
        {
            return Cancelled(aId, aProgress, aRequest.OutputPath);
        }
        catch (Exception vException)
        {
            return Fail(aId, Plain(vException), aProgress, aRequest.OutputPath);
        }
        finally
        {
            Leave(aId);
        }
    }

    /// <summary>
    /// A picture or a shot is made only from files that are whole here. TechieRag's own calls fetch what is missing by themselves, so they are not used for making
    /// any more: only Model Library downloads (REQ-FN-196).
    /// </summary>
    private void OnlyFromHere(TechieRagModel aModel)
    {
        if (CheckOnDisk(aModel) is { } vMissing)
        {
            throw new TechieRagRefusal(vMissing.Contains("Press Download", StringComparison.Ordinal) ? vMissing : $"{vMissing} Press Download in Model Library.");
        }
    }

    private FileInfo PictureFile() => new(Path.Combine(ModelFolder(TechieRagModel.Picture), cWhole.Value[TechieRagModel.Picture][0].Name));

    /// <summary>TechieRag's picture engine with the one file that was checked.</summary>
    private async Task<MediaResult> DrawAsync(TechieRagPicture aRequest, IProgress<MediaProgress> aReporter, CancellationToken aCancellationToken)
    {
        var vOutput = Path.GetFullPath(aRequest.OutputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(vOutput)!);
#if TECHIERAG_MODEL_STORE
        if (objDraw is null)
        {
            return await ExactlyAsync("sd-turbo", new PictureFromTextInput { Prompt = aRequest.Prompt, OutputPath = vOutput, Width = aRequest.Width, Height = aRequest.Height, Steps = aRequest.Steps, Seed = aRequest.Seed }, aReporter, aCancellationToken).ConfigureAwait(false);
        }
#endif
        var vDraw = objDraw ?? TechieRagPictureNative.Run;
        var vWatch = Stopwatch.StartNew();
        var (vCode, vError) = await Task.Factory.StartNew(
            () => vDraw(PictureFile().FullName, aRequest.Prompt, aRequest.Width, aRequest.Height, aRequest.Steps, aRequest.Seed, vOutput, (aStage, aDone, aTotal) =>
            {
                aReporter.Report(new MediaProgress(aStage, aDone, aTotal));
                return aCancellationToken.IsCancellationRequested;
            }), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(false);
        aCancellationToken.ThrowIfCancellationRequested();
        return vCode == 0 && File.Exists(vOutput) ? new MediaResult(vOutput, vWatch.Elapsed) : throw new MediaGenerationException($"The picture engine failed ({vCode}): {vError}");
    }

    /// <summary>TechieRag's shot engine with the folder that was checked; the same call the Mac app needed already (TR-RAG-012).</summary>
    private async Task<MediaResult> ShootAsync(TechieRagShot aRequest, IProgress<MediaProgress> aReporter, CancellationToken aCancellationToken)
    {
        if (!(OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst()) || RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
        {
            throw new PlatformNotSupportedException();
        }

        var vFolder = ModelFolder(TechieRagModel.TalkingShot);
        TechieRagNative.PrepareH3(FindProgram("ffmpeg"), FindProgram("ffprobe"));
        var vOutput = Path.GetFullPath(aRequest.OutputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(vOutput)!);
#if TECHIERAG_MODEL_STORE
        return await ExactlyAsync("minimax-h3-ref2va-bf16", new TalkingClipInput
        {
            Prompt = aRequest.Prompt, OutputPath = vOutput, Width = aRequest.Width, Height = aRequest.Height, Seconds = aRequest.Seconds, Steps = aRequest.Steps, Seed = aRequest.Seed,
            Pictures = aRequest.Pictures, Voices = aRequest.Voices,
        }, aReporter, aCancellationToken).ConfigureAwait(false);
#else
        var vFrames = MediaGenerator.FramesFor(aRequest.Seconds);
        var vWatch = Stopwatch.StartNew();
        var (vCode, vError) = await Task.Factory.StartNew(
            () => TechieRagNative.RunH3(vFolder, aRequest.Prompt, aRequest.Width, aRequest.Height, vFrames, aRequest.Steps,
                unchecked((ulong)aRequest.Seed), vOutput, aRequest.Pictures, aRequest.Voices, true,
                (aStage, aDone, aTotal) =>
                {
                    aReporter.Report(new MediaProgress(aStage, aDone, aTotal));
                    return aCancellationToken.IsCancellationRequested;
                }),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(false);
        vWatch.Stop();
        aCancellationToken.ThrowIfCancellationRequested();
        if (vCode != 0 || !File.Exists(vOutput))
        {
            throw new MediaGenerationException($"The video engine failed ({vCode}): {vError}");
        }

        return new MediaResult(vOutput, vWatch.Elapsed);
#endif
    }

#if TECHIERAG_MODEL_STORE
    /// <summary>
    /// Makes it with one exact version (REQ-FN-196): the package reads every file through once, keeps the record, and holds the files while it works, so a file of
    /// the right size with other bytes is refused before the engine starts. It never downloads.
    /// </summary>
    private async Task<MediaResult> ExactlyAsync(string aVersion, MediaInput aInput, IProgress<MediaProgress> aReporter, CancellationToken aCancellationToken)
    {
        try
        {
            return await MediaGeneratorFactory.CreateForVersion(aVersion, new MediaGeneratorOptions { ModelRoot = ModelRoot }).GenerateAsync(aInput, aReporter, aCancellationToken).ConfigureAwait(false);
        }
        catch (MediaModelException vNo)
        {
            throw new TechieRagRefusal($"{TechieRagModelStore.ErrorOf(vNo).Message} Press Check files on Model Library to see which file it is.");
        }
    }
#endif

    private TechieRagStatus Done(string aId, string aFile, double aSeconds, IProgress<TechieRagStatus>? aProgress)
    {
        var vStatus = new TechieRagStatus(aId, objJobs[aId].Label, "done", $"Ready in {Minutes(aSeconds)}.", FilePath: aFile, Seconds: aSeconds);
        Set(aId, vStatus, aProgress);
        objLogger.LogInformation("TechieRag {Label} made in {Seconds:0.0} s: {File}", vStatus.Label, aSeconds, aFile);
        return vStatus;
    }

    private TechieRagStatus Cancelled(string aId, IProgress<TechieRagStatus>? aProgress, string? aHalfMade = null)
    {
        RemoveHalfMade(aHalfMade);
        var vStatus = new TechieRagStatus(aId, objJobs[aId].Label, "cancelled", "Cancelled. Nothing was kept.");
        Set(aId, vStatus, aProgress);
        return vStatus;
    }

    private TechieRagStatus Fail(string aId, string aLine, IProgress<TechieRagStatus>? aProgress, string? aHalfMade = null)
    {
        RemoveHalfMade(aHalfMade);
        var vStatus = new TechieRagStatus(aId, objJobs[aId].Label, "failed", aLine);
        Set(aId, vStatus, aProgress);
        objLogger.LogWarning("TechieRag {Label} failed: {Line}", vStatus.Label, aLine);
        return vStatus;
    }

    private static void RemoveHalfMade(string? aPath)
    {
        try
        {
            if (aPath is not null && File.Exists(aPath))
            {
                File.Delete(aPath);
            }
        }
        catch (IOException)
        {
        }
    }

    /// <summary>One plain line for what TechieRag refused or failed on (BRD-370).</summary>
    /// <param name="aException">What was thrown.</param>
    /// <returns>The line.</returns>
    public static string Plain(Exception aException) => aException switch
    {
        TechieRagRefusal vRefusal => vRefusal.Message,
        PlatformNotSupportedException => "A talking shot needs a Mac with Apple Silicon.",
        ArgumentException vArgument => StripParameter(vArgument.Message),
        MediaGenerationException vEngine when vEngine.Message.Contains("ffmpeg was not found", StringComparison.OrdinalIgnoreCase)
            || vEngine.Message.Contains("ffprobe was not found", StringComparison.OrdinalIgnoreCase) =>
            "FFmpeg is not installed. Install it (brew install ffmpeg) and press Make again.",
        MediaGenerationException vEngine => vEngine.Message,
        DllNotFoundException vMissing => $"TechieRag's engine is missing from the app: {vMissing.Message}",
        HttpRequestException vHttp => $"The model could not be fetched from Hugging Face: {vHttp.Message}",
        IOException vIo when vIo.Message.Contains("space", StringComparison.OrdinalIgnoreCase) => $"The disk is full: {vIo.Message}",
        _ => aException.Message,
    };

    private static string StripParameter(string aMessage)
    {
        var vAt = aMessage.IndexOf(" (Parameter '", StringComparison.Ordinal);
        return vAt > 0 ? aMessage[..vAt] : aMessage;
    }

    private static string Minutes(double aSeconds) =>
        aSeconds < 90 ? $"{aSeconds:0} seconds" : $"{aSeconds / 60:0.0} minutes";

    // The app reads no environment variable (REQ-NFR-018): FFmpeg is looked for in the usual folders only.
    private static string FindProgram(string aProgram)
    {
        return FfmpegFolders.Select(f => Path.Combine(f, aProgram)).FirstOrDefault(File.Exists)
            ?? throw new TechieRagRefusal("FFmpeg is not installed. Install it (brew install ffmpeg) and press Make again.");
    }

    /// <summary>The length of a sound file in seconds: a WAV from its header, any other (MP3 included) by ffprobe; null when it cannot be read.</summary>
    private static double? SoundSeconds(string aPath) => WavSeconds(aPath) ?? ProbedSeconds(aPath);

    /// <summary>The same measure for the engines that take one exact version.</summary>
    internal static double? SoundLength(string aPath) => SoundSeconds(aPath);

    /// <summary>The same search for ffmpeg and ffprobe for the engines that take one exact version.</summary>
    internal static string ProgramPath(string aProgram) => FindProgram(aProgram);

    /// <summary>The length ffprobe reads, or null when it reads no sound.</summary>
    private static double? ProbedSeconds(string aPath)
    {
        var vProbe = FindProgram("ffprobe");
        var vStart = new ProcessStartInfo(vProbe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var vArgument in new[] { "-v", "error", "-select_streams", "a:0", "-show_entries", "stream=duration:format=duration", "-of", "default=nw=1:nk=1", aPath })
        {
            vStart.ArgumentList.Add(vArgument);
        }

        using var vProcess = Process.Start(vStart);
        if (vProcess is null)
        {
            return null;
        }

        var vOutput = vProcess.StandardOutput.ReadToEnd();
        vProcess.StandardError.ReadToEnd();
        if (!vProcess.WaitForExit(15000) || vProcess.ExitCode != 0)
        {
            return null;
        }

        return vOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(aLine => double.TryParse(aLine, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var vSeconds) ? vSeconds : (double?)null)
            .FirstOrDefault(aSeconds => aSeconds is > 0);
    }

    /// <summary>The length of a WAV from its header; null when the file is no WAV.</summary>
    /// <exception cref="TechieRagRefusal">The header says more sound than the file holds: the file was cut off.</exception>
    private static double? WavSeconds(string aPath)
    {
        try
        {
            if (!aPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            using var vStream = File.OpenRead(aPath);
            using var vReader = new BinaryReader(vStream);
            if (new string(vReader.ReadChars(4)) != "RIFF")
            {
                return null;
            }

            vReader.ReadInt32();
            vReader.ReadChars(4);
            int vByteRate = 0;
            while (vStream.Position + 8 <= vStream.Length)
            {
                var vId = new string(vReader.ReadChars(4));
                var vSize = vReader.ReadInt32();
                if (vId == "fmt ")
                {
                    vReader.ReadInt16();
                    vReader.ReadInt16();
                    vReader.ReadInt32();
                    vByteRate = vReader.ReadInt32();
                    vStream.Position += vSize - 12;
                }
                else if (vId == "data")
                {
                    // Astra check of 31 Dec 2026, point 5: a header that says more sound than the file holds is a file cut off, and is refused
                    // outright; measuring only what is there let a five-second sample cut to three pass. A recorder that streams writes 0 or
                    // FFFFFFFF as the size, and then the sound really there is measured.
                    var vPresent = vStream.Length - vStream.Position;
                    var vClaimed = (uint)vSize;
                    if (vClaimed is not 0 and not 0xFFFFFFFF && vClaimed > vPresent)
                    {
                        throw new TechieRagRefusal(vByteRate > 0
                            ? $"The voice sample {Path.GetFileName(aPath)} is cut off: its header says {(double)vClaimed / vByteRate:0.0} seconds of sound, but the file holds {(double)vPresent / vByteRate:0.0}. Pick the whole recording, a WAV or MP3 of 2 to 15 seconds."
                            : $"The voice sample {Path.GetFileName(aPath)} is cut off. Pick the whole recording, a WAV or MP3 of 2 to 15 seconds.");
                    }

                    var vData = vClaimed is 0 or 0xFFFFFFFF ? vPresent : vClaimed;
                    return vByteRate > 0 && vData > 0 ? (double)vData / vByteRate : null;
                }
                else
                {
                    vStream.Position += vSize + (vSize & 1);
                }
            }
        }
        catch (IOException)
        {
        }

        return null;
    }
}
