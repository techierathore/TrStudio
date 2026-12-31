using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Install;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Workers.Install;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Infrastructure.Install;

/// <summary>
/// The model install service (REQ-FN-011): a persistent install queue over the "ModelInstall"
/// table with start/pause/resume/cancel, RESUMABLE downloads (HTTP Range into a .partial file,
/// renamed on completion), size/licence surfacing before install, live speed tracking, and the
/// destination default rule (&gt;10 GB → RunPod network volume, else the local models dir).
/// </summary>
public class ModelInstallService : IModelInstallService, IInstallPreviewService
{
    private readonly IModelInstallRepository objInstallRepository;
    private readonly IModelSourceRepository objSourceRepository;
    private readonly IModelSourceTokenStore objTokenStore;
    private readonly IInstallDownloader objDownloader;
    private readonly InstallDestinationPlanner objDestinationPlanner;
    private readonly IHttpClientFactory objHttpClientFactory;
    private readonly ILogger<ModelInstallService> objLogger;
    private readonly ServerModelInstaller? objServerInstaller;
    private readonly IComfyServerResolver? objServers;
    private readonly HuggingFaceKey? objHuggingFace;
    private readonly AllFailedStop? objAllFailedStop;
    private readonly ConcurrentDictionary<Guid, InstallRuntime> objActiveInstalls = new();
    private readonly SemaphoreSlim objVideoQueue = new(1, 1);
    private readonly SemaphoreSlim objVideoTransfer = new(1, 1);

    /// <summary>
    /// Initialises the service.
    /// </summary>
    /// <param name="aInstallRepository">Persistent install-row repository.</param>
    /// <param name="aSourceRepository">Model source repository.</param>
    /// <param name="aTokenStore">Encrypted source-token store (tokens are used for auth headers only).</param>
    /// <param name="aDownloader">Resumable downloader.</param>
    /// <param name="aDestinationPlanner">Destination default-rule planner.</param>
    /// <param name="aHttpClientFactory">Factory for the licence-probe HTTP client.</param>
    /// <param name="aLogger">Logger for install diagnostics.</param>
    /// <param name="aServerInstaller">Installs onto a ComfyUI server through its helper (REQ-FN-166).</param>
    /// <param name="aServers">Finds a ComfyUI server by id.</param>
    /// <param name="aHuggingFace">The owner's Hugging Face key, used for the video models when one is saved.</param>
    /// <param name="aAllFailedStop">Stops the rented computer by itself when every video model file failed.</param>
    public ModelInstallService(
        IModelInstallRepository aInstallRepository,
        IModelSourceRepository aSourceRepository,
        IModelSourceTokenStore aTokenStore,
        IInstallDownloader aDownloader,
        InstallDestinationPlanner aDestinationPlanner,
        IHttpClientFactory aHttpClientFactory,
        ILogger<ModelInstallService> aLogger,
        ServerModelInstaller? aServerInstaller = null,
        IComfyServerResolver? aServers = null,
        HuggingFaceKey? aHuggingFace = null,
        AllFailedStop? aAllFailedStop = null)
    {
        objHuggingFace = aHuggingFace;
        objAllFailedStop = aAllFailedStop;
        objServerInstaller = aServerInstaller;
        objServers = aServers;
        objInstallRepository = aInstallRepository;
        objSourceRepository = aSourceRepository;
        objTokenStore = aTokenStore;
        objDownloader = aDownloader;
        objDestinationPlanner = aDestinationPlanner;
        objHttpClientFactory = aHttpClientFactory;
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public async Task<ModelInstallItem> StartInstallAsync(string aModelName, Guid aSourceId, string aDestination, CancellationToken aCancellationToken = default)
    {
        var vSource = await RequireSourceAsync(aSourceId, aCancellationToken).ConfigureAwait(false);
        if (!vSource.IsEnabled)
        {
            throw new InvalidOperationException($"Model source '{vSource.Name}' is disabled — enable it before installing models from it.");
        }

        var vUrl = ResolveDownloadUrl(vSource.BaseUrl, aModelName);
        var vToken = await TokenForAsync(vSource, vUrl, aCancellationToken).ConfigureAwait(false);
        var vProbe = await TryProbeAsync(vUrl, vToken, aCancellationToken).ConfigureAwait(false);

        var vItem = new ModelInstallItem
        {
            InstallId = Guid.NewGuid(),
            ModelName = aModelName,
            SourceId = aSourceId,
            DownloadUrl = vUrl,
            TotalBytes = vProbe?.ContentLength,
            DownloadedBytes = 0,
            State = InstallStates.Queued,
            Destination = objDestinationPlanner.PlanDestination(vProbe?.ContentLength, aDestination),
            CreatedUtc = DateTime.UtcNow
        };
        await objInstallRepository.InsertAsync(vItem, aCancellationToken).ConfigureAwait(false);
        LaunchDownload(vItem.InstallId);
        return vItem;
    }

    /// <inheritdoc />
    public async Task<ModelInstallItem> StartServerInstallAsync(string aModelName, Guid aSourceId, Guid? aServerId, string? aFolder, string? aFileName, CancellationToken aCancellationToken = default)
    {
        var vSource = await RequireSourceAsync(aSourceId, aCancellationToken).ConfigureAwait(false);
        if (!vSource.IsEnabled)
        {
            throw new InvalidOperationException($"Model source '{vSource.Name}' is disabled — enable it before installing models from it.");
        }

        var vServer = objServers is null ? null : await objServers.ResolveAsync(aServerId, aCancellationToken).ConfigureAwait(false);
        if (vServer is null || objServerInstaller is null || (aServerId.HasValue && vServer.ServerId != aServerId))
        {
            throw new InvalidOperationException("No ComfyUI server is saved. Add one on Hardware & Setup, then install again. Nothing was downloaded.");
        }

        var vFolder = string.IsNullOrWhiteSpace(aFolder) ? "checkpoints" : aFolder.Trim();
        var vReason = await objServerInstaller.NoDownloadReasonAsync(vServer, vFolder, aCancellationToken).ConfigureAwait(false);
        if (vReason is not null)
        {
            // Nothing is queued and nothing is downloaded, never onto this Mac.
            throw new InvalidOperationException(vReason);
        }

        var vUrl = ResolveDownloadUrl(vSource.BaseUrl, aModelName);
        var vToken = await TokenForAsync(vSource, vUrl, aCancellationToken).ConfigureAwait(false);
        var vProbe = await TryProbeAsync(vUrl, vToken, aCancellationToken).ConfigureAwait(false);
        var vItem = new ModelInstallItem
        {
            InstallId = Guid.NewGuid(),
            ModelName = aModelName,
            SourceId = aSourceId,
            DownloadUrl = vUrl,
            TotalBytes = vProbe?.ContentLength,
            State = InstallStates.Queued,
            Destination = $"{vServer.Name} · ComfyUI models/{vFolder}",
            ServerId = vServer.ServerId,
            ServerName = vServer.Name,
            Folder = vFolder,
            FileName = string.IsNullOrWhiteSpace(aFileName) ? ServerModelInstaller.FileNameOf(vUrl) : aFileName.Trim(),
            CreatedUtc = DateTime.UtcNow
        };
        await objInstallRepository.InsertAsync(vItem, aCancellationToken).ConfigureAwait(false);
        LaunchDownload(vItem.InstallId);
        return vItem;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ModelInstallItem>> StartVideoModelsAsync(Guid aServerId, CancellationToken aCancellationToken = default, string aModel = "h3")
    {
        await objVideoQueue.WaitAsync(aCancellationToken).ConfigureAwait(false);
        try
        {
            var vServer = objServers is null ? null : await objServers.ResolveAsync(aServerId, aCancellationToken).ConfigureAwait(false);
            if (aServerId == Guid.Empty || vServer is not { IsRunPod: true } || vServer.ServerId != aServerId || objServerInstaller is null)
            {
                throw new InvalidOperationException("Select a running RunPod computer to install video models.");
            }

            // REQ-UI-208: only the files of the model the shots ask for, the biggest first; the H3 node is checked only for H3.
            var vPublicSet = aModel == "all";
            var vFiles = vPublicSet ? RentedVideoModels.Files : RentedVideoModels.For(aModel);
            var vJob = vPublicSet ? ServerModelInstaller.PublicJob(vServer.RunPodPodId) : null;
            var vReason = await objServerInstaller.NoDownloadReasonAsync(vServer, vFiles[0].Folder, aCancellationToken).ConfigureAwait(false)
                ?? (aModel == "wan" ? null : await objServerInstaller.NoH3NodeReasonAsync(vServer, aCancellationToken).ConfigureAwait(false));
            if (vReason is not null)
            {
                throw new InvalidOperationException(vReason);
            }

            // ModelInstall requires a source FK. This disabled internal row never participates in search or authentication.
            if (await objSourceRepository.GetAsync(Guid.Empty, aCancellationToken).ConfigureAwait(false) is null)
            {
                await objSourceRepository.UpsertAsync(new ModelSource
                {
                    SourceId = Guid.Empty,
                    Name = "TrStudio · public RunPod video models",
                    Kind = ModelSourceKind.CustomUrl,
                    BaseUrl = new Uri(RentedVideoModels.Files[0].DownloadUrl).GetLeftPart(UriPartial.Authority),
                    IsEnabled = false
                }, aCancellationToken).ConfigureAwait(false);
            }

            objAllFailedStop?.Reset();
            var vExisting = await objInstallRepository.ListAsync(aCancellationToken).ConfigureAwait(false);
            var vItems = new List<ModelInstallItem>();
            foreach (var vFile in vFiles)
            {
                var vItem = vExisting.FirstOrDefault(aRow => aRow.SourceId == Guid.Empty && aRow.ServerId == aServerId &&
                    aRow.Folder == vFile.Folder && aRow.FileName == vFile.FileName && aRow.DownloadUrl == vFile.DownloadUrl);
                if (vItem is null)
                {
                    vItem = new ModelInstallItem
                    {
                        InstallId = Guid.NewGuid(), ModelName = vFile.FileName, SourceId = Guid.Empty,
                        DownloadUrl = vFile.DownloadUrl, Folder = vFile.Folder, FileName = vFile.FileName,
                        Destination = $"{vServer.Name} · ComfyUI models/{vFile.Folder}",
                        ServerId = aServerId, ServerName = vServer.Name, CreatedUtc = DateTime.UtcNow,
                        State = InstallStates.Queued, HelperJobId = vJob
                    };
                    await objInstallRepository.InsertAsync(vItem, aCancellationToken).ConfigureAwait(false);
                }
                else if (!objActiveInstalls.ContainsKey(vItem.InstallId))
                {
                    // A previously confirmed file may have been removed. The pod skips existing files and confirms again.
                    // A new start shows nothing of the last one (a waiting file once showed "1.2 / 1.2 GB · 100%"): its size is asked again.
                    vItem.DownloadedBytes = 0;
                    vItem.TotalBytes = null;
                    vItem.SpeedBytesPerSec = null;
                    vItem.HelperJobId = vJob;
                    vItem.Destination = $"{vServer.Name} · ComfyUI models/{vFile.Folder}";
                    vItem.ServerName = vServer.Name;
                    await PersistStateAsync(vItem, InstallStates.Queued, null, aCancellationToken).ConfigureAwait(false);
                }

                vItems.Add(vItem);
                LaunchDownload(vItem.InstallId);
            }

            return vItems;
        }
        finally
        {
            objVideoQueue.Release();
        }
    }

    /// <inheritdoc />
    public async Task PauseAsync(Guid aInstallId, CancellationToken aCancellationToken = default)
    {
        var vItem = await RequireInstallAsync(aInstallId, aCancellationToken).ConfigureAwait(false);
        if (objActiveInstalls.TryGetValue(aInstallId, out var vRuntime))
        {
            vRuntime.IsPauseRequested = true;
            vRuntime.Cts.Cancel();
            return;
        }

        if (vItem.State is InstallStates.Downloading or InstallStates.Queued)
        {
            await PersistStateAsync(vItem, InstallStates.Paused, null, aCancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task ResumeAsync(Guid aInstallId, CancellationToken aCancellationToken = default)
    {
        var vItem = await RequireInstallAsync(aInstallId, aCancellationToken).ConfigureAwait(false);
        if (objActiveInstalls.ContainsKey(aInstallId))
        {
            return;
        }

        if (vItem.State is not (InstallStates.Paused or InstallStates.Failed or InstallStates.Queued or InstallStates.Downloading))
        {
            throw new InvalidOperationException($"Install '{vItem.ModelName}' is {vItem.State} and cannot be resumed.");
        }

        if (vItem.SourceId == Guid.Empty)
        {
            objAllFailedStop?.Reset();
        }

        await PersistStateAsync(vItem, InstallStates.Queued, null, aCancellationToken).ConfigureAwait(false);
        LaunchDownload(aInstallId);
    }

    /// <inheritdoc />
    public async Task CancelAsync(Guid aInstallId, CancellationToken aCancellationToken = default)
    {
        var vItem = await RequireInstallAsync(aInstallId, aCancellationToken).ConfigureAwait(false);
        if (objActiveInstalls.TryGetValue(aInstallId, out var vRuntime))
        {
            vRuntime.IsPauseRequested = false;
            vRuntime.Cts.Cancel();
            return;
        }

        DeletePartialFile(vItem);
        await PersistStateAsync(vItem, InstallStates.Cancelled, null, aCancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ModelInstallItem>> ListAsync(CancellationToken aCancellationToken = default)
    {
        var vItems = await objInstallRepository.ListAsync(aCancellationToken).ConfigureAwait(false);
        foreach (var vItem in vItems)
        {
            await NormalizeOrphanAsync(vItem, aCancellationToken).ConfigureAwait(false);
        }

        return vItems;
    }

    /// <inheritdoc />
    public async Task<ModelInstallItem> PreviewAsync(string aModelName, Guid aSourceId, CancellationToken aCancellationToken = default)
    {
        var vSource = await RequireSourceAsync(aSourceId, aCancellationToken).ConfigureAwait(false);
        var vUrl = ResolveDownloadUrl(vSource.BaseUrl, aModelName);
        var vToken = await TokenForAsync(vSource, vUrl, aCancellationToken).ConfigureAwait(false);
        var vProbe = await TryProbeAsync(vUrl, vToken, aCancellationToken).ConfigureAwait(false);
        var vLicense = vSource.Kind == ModelSourceKind.HuggingFace
            ? await TryProbeHuggingFaceLicenseAsync(vSource.BaseUrl, aModelName, vToken, aCancellationToken).ConfigureAwait(false)
            : null;

        return new ModelInstallItem
        {
            InstallId = Guid.Empty,
            ModelName = aModelName,
            SourceId = aSourceId,
            DownloadUrl = vUrl,
            TotalBytes = vProbe?.ContentLength,
            State = "preview",
            Destination = objDestinationPlanner.PlanDestination(vProbe?.ContentLength, null),
            LicenseName = vLicense,
            CreatedUtc = DateTime.UtcNow
        };
    }

    /// <summary>
    /// Resolves the download URL for a model reference: an absolute http(s) URL wins, anything
    /// else is appended to the source base URL.
    /// </summary>
    /// <param name="aBaseUrl">The source base URL.</param>
    /// <param name="aModelName">The model reference (absolute URL or relative path).</param>
    /// <returns>The absolute download URL.</returns>
    public static string ResolveDownloadUrl(string aBaseUrl, string aModelName)
    {
        if (Uri.TryCreate(aModelName, UriKind.Absolute, out var vAbsolute)
            && (vAbsolute.Scheme == Uri.UriSchemeHttp || vAbsolute.Scheme == Uri.UriSchemeHttps))
        {
            return aModelName;
        }

        return $"{aBaseUrl.TrimEnd('/')}/{aModelName.TrimStart('/')}";
    }

    /// <summary>
    /// The source's token, only for an address on the source's own website: a pasted address elsewhere (REQ-UI-199)
    /// is downloaded without it.
    /// </summary>
    private async Task<string?> TokenForAsync(ModelSource aSource, string aUrl, CancellationToken aCancellationToken)
    {
        var vSameHost = Uri.TryCreate(aSource.BaseUrl, UriKind.Absolute, out var vBase)
            && Uri.TryCreate(aUrl, UriKind.Absolute, out var vTarget)
            && string.Equals(vBase.Authority, vTarget.Authority, StringComparison.OrdinalIgnoreCase);
        return vSameHost ? await objTokenStore.GetTokenAsync(aSource.SourceId, aCancellationToken).ConfigureAwait(false) : null;
    }

    private void LaunchDownload(Guid aInstallId)
    {
        var vRuntime = new InstallRuntime();
        if (!objActiveInstalls.TryAdd(aInstallId, vRuntime))
        {
            return;
        }

        _ = Task.Run(() => RunDownloadAsync(aInstallId, vRuntime), CancellationToken.None);
    }

    private async Task RunDownloadAsync(Guid aInstallId, InstallRuntime aRuntime)
    {
        ModelInstallItem? vItem = null;
        try
        {
            vItem = await objInstallRepository.GetAsync(aInstallId, CancellationToken.None).ConfigureAwait(false);
            if (vItem is null)
            {
                return;
            }

            if (vItem.SourceId == Guid.Empty)
            {
                // Keep the set queued while one transfer at a time uses the pod's command endpoint.
                await objVideoTransfer.WaitAsync(aRuntime.Cts.Token).ConfigureAwait(false);
                try
                {
                    // The size first, so the queue shows how much of the file is still to come.
                    vItem.TotalBytes ??= (await TryProbeAsync(vItem.DownloadUrl, null, aRuntime.Cts.Token).ConfigureAwait(false))?.ContentLength;
                    vItem.DownloadedBytes = 0;
                    vItem.SpeedBytesPerSec = null;
                    await PersistStateAsync(vItem, InstallStates.Downloading, null, CancellationToken.None).ConfigureAwait(false);
                    // Signed in when the owner saved a Hugging Face key; as before without one.
                    var vKey = objHuggingFace is null || ServerModelInstaller.IsPublicJob(vItem)
                        ? null : await objHuggingFace.ForAsync(vItem.DownloadUrl, aRuntime.Cts.Token).ConfigureAwait(false);
                    await RunServerDownloadAsync(vItem, vKey, aRuntime).ConfigureAwait(false);
                }
                finally
                {
                    objVideoTransfer.Release();
                }

                return;
            }

            await PersistStateAsync(vItem, InstallStates.Downloading, null, CancellationToken.None).ConfigureAwait(false);
            var vSource = await objSourceRepository.GetAsync(vItem.SourceId, CancellationToken.None).ConfigureAwait(false);
            var vToken = vSource is null ? null : await TokenForAsync(vSource, vItem.DownloadUrl, CancellationToken.None).ConfigureAwait(false);
            if (vItem.ServerId is not null)
            {
                await RunServerDownloadAsync(vItem, vToken, aRuntime).ConfigureAwait(false);
                return;
            }

            Directory.CreateDirectory(vItem.Destination);

            var vTargetPath = ResolveTargetFilePath(vItem);
            var vProgressSink = new Progress<InstallDownloadProgress>(aSample => PersistProgress(vItem, aSample));
            var vResult = await objDownloader.DownloadAsync(
                new InstallDownloadRequest { Url = vItem.DownloadUrl, TargetFilePath = vTargetPath, BearerToken = vToken },
                vProgressSink,
                aRuntime.Cts.Token).ConfigureAwait(false);

            vItem.TotalBytes = vResult.TotalBytes;
            vItem.DownloadedBytes = vResult.TotalBytes;
            vItem.SpeedBytesPerSec = null;
            await PersistStateAsync(vItem, InstallStates.Completed, null, CancellationToken.None).ConfigureAwait(false);
            objLogger.LogInformation("Model install {InstallId} completed: {Target}", aInstallId, vTargetPath);
        }
        catch (OperationCanceledException)
        {
            await HandleCancellationAsync(vItem, aRuntime).ConfigureAwait(false);
        }
        catch (HttpRequestException vHttpException)
        {
            await HandleFailureAsync(vItem, MapHttpError(vHttpException)).ConfigureAwait(false);
        }
        catch (Exception vException)
        {
            objLogger.LogError(vException, "Model install {InstallId} failed", aInstallId);
            await HandleFailureAsync(vItem, $"The download failed unexpectedly: {vException.Message}. Resume the install to retry — completed bytes are kept.").ConfigureAwait(false);
        }
        finally
        {
            objActiveInstalls.TryRemove(aInstallId, out _);
            aRuntime.Cts.Dispose();
            if (vItem is { SourceId: var vSource } && vSource == Guid.Empty)
            {
                await CheckAllFailedAsync(vItem.ServerId).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// When every video model file of the rented computer has failed, the computer is stopped by itself after the seconds of the settings
    /// file, unless the owner presses Keep running (Jarvis, 23 Dec 2026).
    /// </summary>
    private async Task CheckAllFailedAsync(Guid? aServerId)
    {
        if (objAllFailedStop is null)
        {
            return;
        }

        try
        {
            var vSet = (await objInstallRepository.ListAsync(CancellationToken.None).ConfigureAwait(false))
                .Where(aRow => aRow.SourceId == Guid.Empty && aRow.ServerId == aServerId && aRow.State != InstallStates.Cancelled)
                .ToList();
            if (vSet.Count > 0 && vSet.All(aRow => aRow.State == InstallStates.Failed && !objActiveInstalls.ContainsKey(aRow.InstallId)))
            {
                objLogger.LogWarning("Every video model file failed on server {Server}; the rented computer stops in {Seconds} s unless kept", aServerId, objAllFailedStop.Seconds);
                objAllFailedStop.AllFailed();
            }
        }
        catch (Exception vException)
        {
            objLogger.LogWarning(vException, "Could not check whether every video model file failed");
        }
    }

    /// <summary>The install runs on the server's helper (REQ-FN-166): nothing is written on this machine.</summary>
    private async Task RunServerDownloadAsync(ModelInstallItem aItem, string? aToken, InstallRuntime aRuntime)
    {
        var vServer = objServers is null ? null : await objServers.ResolveAsync(aItem.ServerId, CancellationToken.None).ConfigureAwait(false);
        if (vServer is null || objServerInstaller is null || vServer.ServerId != aItem.ServerId ||
            (aItem.SourceId == Guid.Empty && !vServer.IsRunPod) ||
            (ServerModelInstaller.IsPublicJob(aItem) && aItem.HelperJobId != ServerModelInstaller.PublicJob(vServer.RunPodPodId)))
        {
            await HandleFailureAsync(aItem, "That ComfyUI server is no longer in the list, so nothing was downloaded. Add it again on Hardware & Setup, then resume.").ConfigureAwait(false);
            return;
        }

        var vProblem = await objServerInstaller.RunAsync(aItem, vServer, aToken, aChanged => PersistProgressAsync(aChanged), aRuntime.Cts.Token).ConfigureAwait(false);
        if (vProblem is null)
        {
            aItem.SpeedBytesPerSec = null;
            await PersistStateAsync(aItem, InstallStates.Completed, null, CancellationToken.None).ConfigureAwait(false);
            objLogger.LogInformation("Model install {InstallId} completed on {Server}: {Folder}/{File}", aItem.InstallId, vServer.Name, aItem.Folder, aItem.FileName);
            return;
        }

        aItem.SpeedBytesPerSec = null;
        await PersistStateAsync(aItem, InstallStates.Failed, vProblem, CancellationToken.None).ConfigureAwait(false);
    }

    private Task PersistProgressAsync(ModelInstallItem aItem) => objInstallRepository.UpdateAsync(aItem, CancellationToken.None);

    private async Task HandleCancellationAsync(ModelInstallItem? aItem, InstallRuntime aRuntime)
    {
        if (aItem is null)
        {
            return;
        }

        aItem.DownloadedBytes = GetPartialLength(aItem);
        aItem.SpeedBytesPerSec = null;
        if (aRuntime.IsPauseRequested)
        {
            await PersistStateAsync(aItem, InstallStates.Paused, null, CancellationToken.None).ConfigureAwait(false);
            return;
        }

        DeletePartialFile(aItem);
        aItem.DownloadedBytes = 0;
        await PersistStateAsync(aItem, InstallStates.Cancelled, null, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task HandleFailureAsync(ModelInstallItem? aItem, string aActionableMessage)
    {
        if (aItem is null)
        {
            return;
        }

        aItem.DownloadedBytes = GetPartialLength(aItem);
        aItem.SpeedBytesPerSec = null;
        await PersistStateAsync(aItem, InstallStates.Failed, aActionableMessage, CancellationToken.None).ConfigureAwait(false);
    }

    private void PersistProgress(ModelInstallItem aItem, InstallDownloadProgress aSample)
    {
        aItem.DownloadedBytes = aSample.DownloadedBytes;
        aItem.TotalBytes = aSample.TotalBytes ?? aItem.TotalBytes;
        aItem.SpeedBytesPerSec = aSample.SpeedBytesPerSec;
        try
        {
            objInstallRepository.UpdateAsync(aItem, CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception vException)
        {
            objLogger.LogWarning(vException, "Persisting install progress for {InstallId} failed", aItem.InstallId);
        }
    }

    private async Task PersistStateAsync(ModelInstallItem aItem, string aState, string? aErrorMessage, CancellationToken aCancellationToken)
    {
        aItem.State = aState;
        aItem.ErrorMessage = aErrorMessage;
        await objInstallRepository.UpdateAsync(aItem, aCancellationToken).ConfigureAwait(false);
    }

    private async Task NormalizeOrphanAsync(ModelInstallItem aItem, CancellationToken aCancellationToken)
    {
        var vIsOrphan = (aItem.State == InstallStates.Downloading || (aItem.SourceId == Guid.Empty && aItem.State == InstallStates.Queued))
            && !objActiveInstalls.ContainsKey(aItem.InstallId);
        if (vIsOrphan)
        {
            aItem.DownloadedBytes = GetPartialLength(aItem);
            aItem.SpeedBytesPerSec = null;
            await PersistStateAsync(aItem, InstallStates.Paused, null, aCancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<ModelSource> RequireSourceAsync(Guid aSourceId, CancellationToken aCancellationToken)
    {
        var vSource = await objSourceRepository.GetAsync(aSourceId, aCancellationToken).ConfigureAwait(false);
        return vSource ?? throw new InvalidOperationException($"Model source '{aSourceId}' was not found — add it under admin → sources first.");
    }

    private async Task<ModelInstallItem> RequireInstallAsync(Guid aInstallId, CancellationToken aCancellationToken)
    {
        var vItem = await objInstallRepository.GetAsync(aInstallId, aCancellationToken).ConfigureAwait(false);
        return vItem ?? throw new InvalidOperationException($"Install '{aInstallId}' was not found.");
    }

    private async Task<InstallProbeResult?> TryProbeAsync(string aUrl, string? aToken, CancellationToken aCancellationToken)
    {
        try
        {
            return await objDownloader.ProbeAsync(aUrl, aToken, aCancellationToken).ConfigureAwait(false);
        }
        catch (Exception vException)
        {
            objLogger.LogWarning(vException, "Size probe failed for {Url}", aUrl);
            return null;
        }
    }

    private async Task<string?> TryProbeHuggingFaceLicenseAsync(string aBaseUrl, string aModelName, string? aToken, CancellationToken aCancellationToken)
    {
        try
        {
            var vSegments = aModelName.TrimStart('/').Split('/');
            if (vSegments.Length < 2)
            {
                return null;
            }

            var vApiUrl = $"{aBaseUrl.TrimEnd('/')}/api/models/{vSegments[0]}/{vSegments[1]}";
            var vClient = objHttpClientFactory.CreateClient(InstallDownloader.HttpClientName);
            using var vRequest = new HttpRequestMessage(HttpMethod.Get, vApiUrl);
            if (!string.IsNullOrWhiteSpace(aToken))
            {
                vRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", aToken);
            }

            using var vResponse = await vClient.SendAsync(vRequest, aCancellationToken).ConfigureAwait(false);
            if (!vResponse.IsSuccessStatusCode)
            {
                return null;
            }

            var vJson = JObject.Parse(await vResponse.Content.ReadAsStringAsync(aCancellationToken).ConfigureAwait(false));
            return vJson["cardData"]?["license"]?.ToString() ?? vJson["license"]?.ToString();
        }
        catch (Exception vException)
        {
            objLogger.LogDebug(vException, "Hugging Face licence probe failed for {ModelName}", aModelName);
            return null;
        }
    }

    private static string MapHttpError(HttpRequestException aException) => aException.StatusCode switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
            "The source rejected the download (401/403) — add or update the source API token, and accept the model licence on the source site if required.",
        HttpStatusCode.NotFound =>
            "The model file was not found (404) — check the model name/path against the source repository.",
        HttpStatusCode.TooManyRequests =>
            "The source rate-limited the download (429) — wait a few minutes and resume the install.",
        _ =>
            $"The download failed ({aException.StatusCode?.ToString() ?? "network error"}) — check the connection and resume the install; completed bytes are kept."
    };

    private static string ResolveTargetFilePath(ModelInstallItem aItem)
    {
        var vFileName = FileNameFromUrl(aItem.DownloadUrl);
        return Path.Combine(aItem.Destination, vFileName);
    }

    private static string FileNameFromUrl(string aUrl)
    {
        var vUri = new Uri(aUrl);
        var vName = Path.GetFileName(vUri.AbsolutePath);
        return string.IsNullOrWhiteSpace(vName) ? "model.bin" : vName;
    }

    private static long GetPartialLength(ModelInstallItem aItem)
    {
        if (aItem.ServerId is not null)
        {
            return aItem.DownloadedBytes;
        }

        var vPartialPath = ResolveTargetFilePath(aItem) + ".partial";
        return File.Exists(vPartialPath) ? new FileInfo(vPartialPath).Length : aItem.DownloadedBytes;
    }

    private void DeletePartialFile(ModelInstallItem aItem)
    {
        if (aItem.ServerId is not null)
        {
            // The part lives on the server, where its helper keeps it for a resume; nothing is on this machine.
            return;
        }

        var vPartialPath = ResolveTargetFilePath(aItem) + ".partial";
        try
        {
            if (File.Exists(vPartialPath))
            {
                File.Delete(vPartialPath);
            }
        }
        catch (Exception vException)
        {
            objLogger.LogWarning(vException, "Could not delete partial file {Path}", vPartialPath);
        }
    }

    /// <summary>
    /// Per-install runtime handle: the cancellation source and whether the cancel is a pause.
    /// </summary>
    private sealed class InstallRuntime
    {
        public CancellationTokenSource Cts { get; } = new();

        public bool IsPauseRequested { get; set; }
    }
}
