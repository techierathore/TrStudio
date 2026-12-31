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
public sealed record TechieRagPicture(string Prompt, string OutputPath, int Width = 512, int Height = 512, int Steps = 4, long Seed = 42);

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
    double Seconds = 5, int Width = 480, int Height = 864, int Steps = 30, long Seed = 42);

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

/// <summary>Gives the Hugging Face key saved on RunPod & Ops, if there is one (BRD-359, BRD-363).</summary>
public interface ITechieRagKeySource
{
    /// <summary>Reads the saved key.</summary>
    /// <returns>The key, or null.</returns>
    Task<string?> GetHuggingFaceKeyAsync();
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

    /// <summary>Starts Get for a model (Model Library): fetches whatever files are missing.</summary>
    /// <returns>The job id.</returns>
    string StartFetch(TechieRagModel aModel);

    /// <summary>Makes a picture and waits for it.</summary>
    Task<TechieRagStatus> MakePictureAsync(TechieRagPicture aRequest, string aLabel, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken);

    /// <summary>Makes a shot and waits for it.</summary>
    Task<TechieRagStatus> MakeShotAsync(TechieRagShot aRequest, string aLabel, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken);

    /// <summary>Where a job stands.</summary>
    /// <returns>The status, or null for an unknown job.</returns>
    TechieRagStatus? Get(string aJobId);

    /// <summary>The last Get of a model, if any.</summary>
    /// <returns>The status, or null.</returns>
    TechieRagStatus? LastFetch(TechieRagModel aModel);

    /// <summary>Cancels a job: a fetch stops at once, a picture finishes, a shot stops at the engine's next step.</summary>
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
    private readonly ConcurrentDictionary<string, TechieRagStatus> objJobs = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> objCancels = new();
    private readonly ConcurrentDictionary<TechieRagModel, string> objFetches = new();
    private readonly ITechieRagKeySource? objKeys;
    private readonly ITechieRagMemoryFreer? objFreer;
    private readonly ILogger<TechieRagMedia> objLogger;
    private volatile string? strRunning;

    /// <summary>Creates the service.</summary>
    /// <param name="aLogger">The log.</param>
    /// <param name="aKeys">The saved Hugging Face key, if the host has a key store.</param>
    /// <param name="aFreer">Lets a local text model go before a shot.</param>
    /// <param name="aModelRoot">The model root; the owner's ~/Library/Application Support/TechieRag/models when null.</param>
    /// <param name="aHeavy">The app's one-heavy-model gate; the shared one when null.</param>
    public TechieRagMedia(ILogger<TechieRagMedia> aLogger, ITechieRagKeySource? aKeys = null, ITechieRagMemoryFreer? aFreer = null, string? aModelRoot = null,
        TrStudio.Engine.Domain.Comfy.ComfyRunGate? aHeavy = null)
    {
        objHeavy = aHeavy ?? TrStudio.Engine.Domain.Comfy.ComfyRunGate.Shared;
        objLogger = aLogger;
        objKeys = aKeys;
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
                return $"Not on this Mac yet: {vFolder}. Press Get on Model Library.";
            }

            if (aModel == TechieRagModel.Picture)
            {
                var vFile = Directory.EnumerateFiles(vFolder, "*.safetensors").FirstOrDefault();
                if (vFile is null)
                {
                    return $"The picture model file is not in {vFolder}. Press Get on Model Library.";
                }

                using var vStream = File.OpenRead(vFile);
                return vStream.Length < 4_000_000_000 ? $"The picture model file is not whole ({vStream.Length / 1_000_000} MB). Press Get to carry on." : null;
            }

            return TechieRagNative.CheckH3(vFolder);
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
        var vId = NewJob(aLabel);
        _ = Task.Run(() => RunPictureAsync(vId, aRequest, null, objCancels[vId].Token));
        return vId;
    }

    /// <inheritdoc/>
    public string StartShot(TechieRagShot aRequest, string aLabel)
    {
        var vId = NewJob(aLabel);
        _ = Task.Run(() => RunShotAsync(vId, aRequest, null, objCancels[vId].Token));
        return vId;
    }

    /// <inheritdoc/>
    public string StartFetch(TechieRagModel aModel)
    {
        if (objFetches.TryGetValue(aModel, out var vOld) && objJobs.TryGetValue(vOld, out var vOldStatus) && !vOldStatus.IsOver)
        {
            return vOld;
        }

        var vId = NewJob(aModel == TechieRagModel.Picture ? "Get SD-Turbo" : "Get MiniMax H3");
        objFetches[aModel] = vId;
        _ = Task.Run(() => RunFetchAsync(vId, aModel, objCancels[vId].Token));
        return vId;
    }

    /// <inheritdoc/>
    public async Task<TechieRagStatus> MakePictureAsync(TechieRagPicture aRequest, string aLabel, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken)
    {
        var vId = NewJob(aLabel);
        using var vLinked = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken, objCancels[vId].Token);
        return await RunPictureAsync(vId, aRequest, aProgress, vLinked.Token).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<TechieRagStatus> MakeShotAsync(TechieRagShot aRequest, string aLabel, IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken)
    {
        var vId = NewJob(aLabel);
        using var vLinked = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken, objCancels[vId].Token);
        return await RunShotAsync(vId, aRequest, aProgress, vLinked.Token).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public TechieRagStatus? Get(string aJobId) => objJobs.TryGetValue(aJobId, out var vStatus) ? vStatus : null;

    /// <inheritdoc/>
    public TechieRagStatus? LastFetch(TechieRagModel aModel) =>
        objFetches.TryGetValue(aModel, out var vId) ? Get(vId) : null;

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

    private string NewJob(string aLabel)
    {
        var vId = "trag-" + Guid.NewGuid().ToString("N")[..12];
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

    private async Task<MediaGenerator> GeneratorAsync()
    {
        string? vKey = null;
        if (objKeys is not null)
        {
            try
            {
                vKey = await objKeys.GetHuggingFaceKeyAsync().ConfigureAwait(false);
            }
            catch (Exception vException)
            {
                objLogger.LogWarning("The Hugging Face key could not be read: {Kind}", vException.GetType().Name);
            }
        }

        return new MediaGenerator(new MediaGeneratorOptions { ModelRoot = ModelRoot, HuggingFaceToken = string.IsNullOrWhiteSpace(vKey) ? null : vKey });
    }

    private Progress<MediaProgress> Reporter(string aId, string aVerb, IProgress<TechieRagStatus>? aProgress)
    {
        var vLabel = objJobs[aId].Label;
        return new Progress<MediaProgress>(p =>
        {
            var vFetch = p.Stage.Contains("download", StringComparison.OrdinalIgnoreCase) || p.Stage.Contains("fetch", StringComparison.OrdinalIgnoreCase);
            var vLine = vFetch
                ? $"Fetching {p.Detail ?? "the model"}: {p.Completed / 1_000_000:N0} of {(p.Total > 0 ? (p.Total / 1_000_000).ToString("N0") : "?")} MB."
                : p.Total > 0 ? $"{aVerb}: {p.Stage} {p.Completed} of {p.Total}." : $"{aVerb}: {p.Stage}.";
            Set(aId, new TechieRagStatus(aId, vLabel, vFetch ? "fetching" : "making", vLine, p.Stage, p.Completed, p.Total), aProgress);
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
            Set(aId, new TechieRagStatus(aId, vLabel, "making", "Drawing the picture."), aProgress);
            var vGenerator = await GeneratorAsync().ConfigureAwait(false);
            var vResult = await vGenerator.GeneratePictureAsync(
                new PictureRequest
                {
                    Prompt = aRequest.Prompt,
                    OutputPath = aRequest.OutputPath,
                    Model = MediaModel.SdTurbo,
                    Width = aRequest.Width,
                    Height = aRequest.Height,
                    Steps = aRequest.Steps,
                    GuidanceScale = 1,
                    Seed = aRequest.Seed,
                },
                Reporter(aId, "Drawing", aProgress),
                aCancellationToken).ConfigureAwait(false);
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

            var vGenerator = await GeneratorAsync().ConfigureAwait(false);
            var vReporter = Reporter(aId, "Making the shot", aProgress);
            var vRequest = new VideoRequest
            {
                Prompt = aRequest.Prompt,
                Pictures = aRequest.Pictures,
                Voices = aRequest.Voices,
                OutputPath = aRequest.OutputPath,
                Model = MediaModel.MiniMaxH3Talking,
                Width = aRequest.Width,
                Height = aRequest.Height,
                Seconds = aRequest.Seconds,
                Steps = aRequest.Steps,
                Seed = aRequest.Seed,
                LowMemory = true,
            };
            MediaResult vResult;
            try
            {
                vResult = await vGenerator.GenerateVideoAsync(vRequest, vReporter, aCancellationToken).ConfigureAwait(false);
            }
            catch (PlatformNotSupportedException) when (OperatingSystem.IsMacCatalyst() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
            {
                // TR-RAG-012: the package asks IsMacOS(), false in the Mac app on the same Mac. Same engine, same call.
                objLogger.LogInformation("TechieRag refused the Mac app (TR-RAG-012); calling its H3 engine directly.");
                vResult = await RunShotInMacAppAsync(vGenerator, aId, vRequest, vReporter, aProgress, aCancellationToken).ConfigureAwait(false);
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

    private async Task<MediaResult> RunShotInMacAppAsync(
        MediaGenerator aGenerator, string aId, VideoRequest aRequest, IProgress<MediaProgress> aReporter,
        IProgress<TechieRagStatus>? aProgress, CancellationToken aCancellationToken)
    {
        await aGenerator.EnsureModelAsync(MediaModel.MiniMaxH3Talking, aReporter, aCancellationToken).ConfigureAwait(false);
        var vFolder = ModelFolder(TechieRagModel.TalkingShot);
        TechieRagNative.PrepareH3(FindProgram("ffmpeg"), FindProgram("ffprobe"));
        var vOutput = Path.GetFullPath(aRequest.OutputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(vOutput)!);
        var vFrames = MediaGenerator.FramesFor(aRequest.Seconds);
        var vWatch = Stopwatch.StartNew();
        var (vCode, vError) = await Task.Factory.StartNew(
            () => TechieRagNative.RunH3(vFolder, aRequest.Prompt, aRequest.Width, aRequest.Height, vFrames, aRequest.Steps,
                unchecked((ulong)aRequest.Seed), vOutput, aRequest.Pictures, aRequest.Voices, aRequest.LowMemory,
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
    }

    private async Task RunFetchAsync(string aId, TechieRagModel aModel, CancellationToken aCancellationToken)
    {
        var vLabel = objJobs[aId].Label;
        try
        {
            Set(aId, new TechieRagStatus(aId, vLabel, "fetching", "Asking Hugging Face which files the model has."), null);
            var vGenerator = await GeneratorAsync().ConfigureAwait(false);
            await vGenerator.EnsureModelAsync(PackageModel(aModel), Reporter(aId, "Fetching", null), aCancellationToken).ConfigureAwait(false);
            var vProblem = CheckOnDisk(aModel);
            if (vProblem is not null)
            {
                Fail(aId, vProblem, null);
                return;
            }

            Set(aId, new TechieRagStatus(aId, vLabel, "done", $"Ready: {ModelFolder(aModel)}", FilePath: ModelFolder(aModel)), null);
        }
        catch (OperationCanceledException)
        {
            Set(aId, new TechieRagStatus(aId, vLabel, "cancelled", "Stopped. Get carries on from where it stopped."), null);
        }
        catch (Exception vException)
        {
            Fail(aId, Plain(vException), null);
        }
    }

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
