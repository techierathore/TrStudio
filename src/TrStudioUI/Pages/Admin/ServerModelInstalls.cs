using System.Net.Http.Json;
using TrBlazeUI.Components.Toast;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;

namespace TrStudioUI.Pages.Admin;

/// <summary>
/// The files that go to a ComfyUI server or a rented computer, for Model Library: the picked server, the queue, the cost of the rented computer and
/// the files that were started. It was part of the page until 2 January 2027; the page's boxes and panels share it now.
/// </summary>
/// <param name="aClients">Gives the API client.</param>
/// <param name="aToasts">Shows short messages.</param>
/// <param name="aChanged">Called on the page's own thread when something on the screen changed.</param>
public sealed class ServerModelInstalls(IHttpClientFactory aClients, ToastService aToasts, Func<Func<Task>, Task> aChanged) : IDisposable
{
    private readonly CancellationTokenSource objClosed = new();
    private List<ServerQueueItem> objQueue = [];
    private bool objPolling;
    private bool objQueueUnavailable;
    private Guid? objInstallServerId;
    private ComfyServerPick? objInstallServer;
    private string? objNoHelper;

    /// <summary>The queue, what comes now first.</summary>
    public IReadOnlyList<ServerQueueItem> Queue => objQueue;

    /// <summary>Whether the last look at the queue failed.</summary>
    public bool IsUnavailable => objQueueUnavailable;

    /// <summary>The picked server's id.</summary>
    public Guid? ServerId { get => objInstallServerId; set => objInstallServerId = value; }

    /// <summary>The picked server.</summary>
    public ComfyServerPick? Server => objInstallServer;

    /// <summary>The picked server when it is a rented computer.</summary>
    public ComfyServerPick? Rented => objInstallServer is { IsRunPod: true } vPod && vPod.ServerId == objInstallServerId ? vPod : null;

    /// <summary>The folder on the server.</summary>
    public string Folder { get; set; } = "checkpoints";

    /// <summary>The folders a ComfyUI server has.</summary>
    public static IReadOnlyList<string> Folders { get; } = ["checkpoints", "loras", "vae", "upscale_models", "controlnet", "clip", "unet", "diffusion_models", "text_encoders"];

    /// <summary>Why nothing was started; null when there is nothing to say.</summary>
    public string? Problem => objNoHelper;

    /// <summary>The file picked from a source, and its source.</summary>
    public (FoundModelFile File, ModelSource Source)? Picked { get; private set; }

    /// <summary>The rented computer's cost line while video files are in the queue.</summary>
    public string? CostLine => objQueue.Any(aItem => aItem.IsVideoFile) ? InstallQueueText.Cost(objRentedComputer, DateTime.UtcNow - objCostReadAt) : null;

    /// <summary>The line of a computer that stopped at the money limit.</summary>
    public string? MoneyLimit => objRentedComputer is { State: "Stopped" } vLimited && RentedLines.IsMoneyLimit(vLimited.Note) ? vLimited.Note : null;

    /// <summary>Whether the rented computer is being stopped.</summary>
    public bool IsStopping => objStopping;

    /// <summary>Whether Keep running was pressed.</summary>
    public bool IsKept => objKept;

    /// <summary>Whether the video files cannot be started now, because they are coming already.</summary>
    public bool IsVideoBusy => objStartingVideo || VideoSetActive;

    /// <summary>Whether the queue has something that needs the eye: a file that comes, one that failed, or a line about them.</summary>
    public bool NeedsLook => objQueue.Any(aItem => aItem.IsActive || aItem.State == "failed") || AllFilesInCount is not null || MoneyLimit is not null || objQueueUnavailable;

    /// <summary>Picks a file for the server, with the folder its kind belongs in.</summary>
    /// <param name="aFile">The file.</param>
    /// <param name="aSource">Its source.</param>
    /// <returns>Done when the page shows it.</returns>
    public Task PickAsync(FoundModelFile aFile, ModelSource aSource)
    {
        Picked = (aFile, aSource);
        Folder = Folders.Contains(aFile.Folder) ? aFile.Folder : "checkpoints";
        objNoHelper = null;
        return TellAsync();
    }

    /// <summary>Reads the queue.</summary>
    /// <returns>Done when it was read.</returns>
    public Task LoadAsync() => LoadQueueAsync(Client());

    /// <summary>Lets the page draw what changed.</summary>
    private Task TellAsync() => aChanged(static () => Task.CompletedTask);

    private HttpClient Client() => aClients.CreateClient("TrStudioApi");

    private async Task LoadQueueAsync(HttpClient aClient)
    {
        try
        {
            using var vInstalls = await aClient.GetAsync(ApiRoutes.Installs);
            objQueueUnavailable = !vInstalls.IsSuccessStatusCode;
            if (vInstalls.IsSuccessStatusCode)
            {
                var vItems = await vInstalls.Content.ReadFromJsonAsync<List<ModelInstallItem>>();
                objQueue = (vItems ?? new()).Where(aItem => aItem.State != "cancelled")
                    .OrderBy(aItem => aItem.State switch { "downloading" => 0, "queued" => 1, "paused" => 2, "failed" => 3, _ => 4 })
                    .ThenByDescending(aItem => aItem.CreatedUtc).Select(Map).ToList();
            }
        }
        catch
        {
            objQueueUnavailable = true;
        }

        await LoadCostAsync(aClient);
        await TellAsync();
        if (!objPolling && KeepFollowing)
        {
            _ = FollowQueueAsync(aClient);
        }
    }

    private RunPodComputerView? objRentedComputer;
    private DateTime objCostReadAt = DateTime.MinValue;
    private DateTime? objStopsAtUtc;
    private bool objKept;
    private bool objStopping;
    private bool objAllFailedSeen;

    /// <summary>
    /// The queue is followed while a file comes or waits, and also while the rented computer runs with video files in the queue, so the
    /// cost line keeps moving after files fail (Jarvis, 23 Dec 2026).
    /// </summary>
    private bool KeepFollowing => objQueue.Any(aItem => aItem.State is "downloading" or "queued")
        || (objRentedComputer is { State: not "Stopped" } && (objQueue.Any(aItem => aItem.IsVideoFile) || objInstallServer is { IsRunPod: true }));

    private RunPodComputerOverview? objRentedOverview;

    /// <summary>"Ready to install" (Jarvis, 23 Dec 2026): the picked rented computer runs, its ComfyUI answers, and its video model files are not all in.</summary>
    public bool ReadyToInstall => objInstallServer is { IsRunPod: true } && objRentedOverview is { } vOverview
        && RentedLines.ShowsReadyToInstall(objRentedComputer, vOverview.VideoFilesIn, vOverview.VideoFilesTotal, VideoSetActive || vOverview.VideoFilesComing);

    /// <summary>GB of the H3 files still to come to the picked rented computer (REQ-UI-208); all 61.7 before the computer is read.</summary>
    public double H3GbToCome => objRentedOverview?.VideoGbToCome ?? RentedVideoModels.GbOf(RentedVideoModels.For("h3"));

    /// <summary>The count for "All files are in", when every video model file of the install is completed; otherwise null.</summary>
    public int? AllFilesInCount
    {
        get
        {
            // The picked computer's install only, so files of an earlier computer never count.
            var vVideo = objQueue.Where(aItem => aItem.IsVideoFile && (objInstallServerId is null || aItem.ServerId == objInstallServerId)).ToList();
            return RentedLines.ShowsAllFilesIn(vVideo.Count, vVideo.Count(aItem => aItem.State == "completed")) ? vVideo.Count : null;
        }
    }

    /// <summary>The one line when every video file failed while the rented computer still costs money; otherwise null.</summary>
    public string? AllFailedLine
    {
        get
        {
            var vVideo = objQueue.Where(aItem => aItem.IsVideoFile).ToList();
            int? vLeft = objStopsAtUtc is { } vAt ? (int)Math.Ceiling((vAt - DateTime.UtcNow).TotalSeconds) : null;
            return InstallQueueText.AllFailed(vVideo.Count, vVideo.Count(aItem => aItem.State == "failed"), objRentedComputer, vLeft, objKept);
        }
    }

    /// <summary>Stops the rented computer.</summary>
    /// <returns>Done when it was asked.</returns>
    public async Task StopRentedAsync()
    {
        objStopping = true;
        try
        {
            var vClient = Client();
            using var vResponse = await vClient.PostAsync(ApiRoutes.RunPodComputer + "/stop", null);
            var vResult = await vResponse.Content.ReadFromJsonAsync<RunPodComputerActionResult>();
            aToasts.Info(vResult?.Message ?? "Stopped.", "Rented computer");
            objCostReadAt = DateTime.UtcNow.AddSeconds(-20);
            await LoadQueueAsync(vClient);
        }
        catch (Exception vException)
        {
            aToasts.Error("The rented computer could not be stopped: " + vException.Message, "Rented computer");
        }
        finally
        {
            objStopping = false;
            await TellAsync();
        }
    }

    /// <summary>Keeps the rented computer running.</summary>
    /// <returns>Done when it was asked.</returns>
    public async Task KeepRentedAsync()
    {
        try
        {
            var vClient = Client();
            using var vResponse = await vClient.PostAsync(ApiRoutes.RunPodComputer + "/keep-running", null);
            objKept = vResponse.IsSuccessStatusCode;
            objStopsAtUtc = objKept ? null : objStopsAtUtc;
            await TellAsync();
        }
        catch (Exception vException)
        {
            aToasts.Error("Keep running did not reach the app: " + vException.Message, "Rented computer");
        }
    }

    /// <summary>The rented computer's cost, read every 15 seconds while video model files are in the queue.</summary>
    private async Task LoadCostAsync(HttpClient aClient)
    {
        var vVideo = objQueue.Where(aItem => aItem.IsVideoFile).ToList();
        var vAllFailed = vVideo.Count > 0 && vVideo.All(aItem => aItem.State == "failed");
        // The moment every file has failed, the computer and its stop-by-itself time are read at once, not up to 15 seconds later.
        var vJustFailed = vAllFailed && !objAllFailedSeen;
        objAllFailedSeen = vAllFailed;
        if ((vVideo.Count == 0 && objInstallServer is not { IsRunPod: true }) || (!vJustFailed && DateTime.UtcNow - objCostReadAt < TimeSpan.FromSeconds(vAllFailed && objStopsAtUtc is not null ? 5 : 15)))
        {
            return;
        }

        try
        {
            var vOverview = await aClient.GetFromJsonAsync<RunPodComputerOverview>(ApiRoutes.RunPodComputer);
            objCostReadAt = DateTime.UtcNow;
            objRentedComputer = vOverview?.Computer;
            objRentedOverview = vOverview;
            objStopsAtUtc = vOverview?.AllFailedStopAtUtc;
            objKept = vOverview?.AllFailedKept == true;
        }
        catch
        {
            // RunPod not reachable: the line goes rather than showing an old cost.
            objCostReadAt = DateTime.UtcNow;
            objRentedComputer = null;
        }
    }

    /// <summary>While a download runs, the queue is read again every two seconds, so progress moves without a click.</summary>
    private async Task FollowQueueAsync(HttpClient aClient)
    {
        objPolling = true;
        try
        {
            while (!objClosed.IsCancellationRequested && KeepFollowing)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), objClosed.Token);
                await aChanged(() => LoadQueueAsync(aClient));
            }
        }
        catch (OperationCanceledException)
        {
            // The screen was left.
        }
        finally
        {
            objPolling = false;
        }
    }

    /// <inheritdoc />
    public void Dispose() => objClosed.Cancel();

    /// <summary>
    /// How a model of the server list stands, read from the real queue: a running or waiting file shows its progress, a paused one shows paused, a completed
    /// main file is on the server it was sent to. Otherwise a model over 10 GB needs the network volume and a smaller one can be downloaded.
    /// </summary>
    /// <param name="aRow">The model.</param>
    /// <returns>The state and its words.</returns>
    public (ServerModelState Kind, string Label) StateOf(ServerModel aRow)
    {
        foreach (var vPart in aRow.Parts)
        {
            var vItem = objQueue.FirstOrDefault(aItem => aItem.IsActive &&
                string.Equals(aItem.ModelName, vPart.Reference, StringComparison.OrdinalIgnoreCase));
            if (vItem is null)
            {
                continue;
            }

            return vItem.State switch
            {
                "paused" => (ServerModelState.Paused, "Paused"),
                "queued" => (ServerModelState.Coming, "Waiting"),
                _ => (ServerModelState.Coming, $"Downloading {vItem.Progress:0}%"),
            };
        }

        var vMain = aRow.Parts[0].Reference;
        if (objQueue.Any(aItem => aItem.State == "completed" && string.Equals(aItem.ModelName, vMain, StringComparison.OrdinalIgnoreCase)))
        {
            return (ServerModelState.Installed, "On the server");
        }

        return aRow.SizeGb > ServerModelList.NetworkVolumeThresholdGb
            ? (ServerModelState.NeedsVolume, "Needs a RunPod volume")
            : (ServerModelState.Available, "Can be downloaded");
    }

    private bool objStartingVideo;
    private bool VideoSetActive => objQueue.Any(aItem => aItem.IsVideoFile && aItem.ServerId == objInstallServerId &&
        aItem.State is "queued" or "downloading");

    /// <summary>Takes the server that was picked.</summary>
    /// <param name="aPick">The server.</param>
    /// <returns>Done when a rented computer was read.</returns>
    public async Task PickServerAsync(ComfyServerPick? aPick)
    {
        objInstallServer = aPick;
        objInstallServerId = aPick?.ServerId;
        objNoHelper = null;
        if (aPick is { IsRunPod: true })
        {
            // The rented computer is read at once, so "Ready to install" shows without waiting for the next look.
            objCostReadAt = DateTime.MinValue;
            await LoadQueueAsync(Client());
        }
    }

    /// <summary>Starts the public video files on the picked rented computer.</summary>
    /// <param name="aModel">wan or all; null for MiniMax H3.</param>
    /// <returns>Done when it was asked.</returns>
    public async Task InstallVideoModelsAsync(string? aModel)
    {
        if (objStartingVideo || VideoSetActive || objInstallServer is not { IsRunPod: true } vPod || vPod.ServerId != objInstallServerId)
        {
            return;
        }

        objStartingVideo = true;
        objNoHelper = null;
        await TellAsync();
        try
        {
            var (vItems, vProblem) = await AskAsync<List<ModelInstallItem>>(Client(), aClient =>
                aClient.PostAsync($"{ApiRoutes.Installs}/video-models/{vPod.ServerId:D}" + (aModel is "wan" or "all" ? $"?model={aModel}" : string.Empty), content: null));
            if (vItems is null)
            {
                objNoHelper = vProblem ?? "Could not queue the video models.";
            }
            else
            {
                aToasts.Success($"Queued {vItems.Count} video model files on {vPod.Name}.", "Model Library");
            }

            await LoadQueueAsync(Client());
        }
        finally
        {
            objStartingVideo = false;
            await TellAsync();
        }
    }

    /// <summary>Downloads the picked file to the chosen server, into the chosen folder.</summary>
    /// <returns>Done when it was asked.</returns>
    public Task InstallPickedAsync() => Picked is not { File: var vFile, Source: var vSource }
        ? Task.CompletedTask
        : StartInstallAsync(new ModelInstallStartRequest
        {
            ModelName = vFile.DownloadUrl,
            SourceId = vSource.SourceId,
            ServerId = objInstallServerId,
            Folder = Folder,
            FileName = vFile.FileName
        }, vFile.FileName);

    /// <summary>Starts a resumable download of the model's main file from its source, then reads the queue again.</summary>
    /// <param name="aRow">The model.</param>
    /// <param name="aSource">Its source, which is on.</param>
    /// <returns>Done when it was asked.</returns>
    public Task InstallAsync(ServerModel aRow, ModelSource aSource) =>
        StartInstallAsync(new ModelInstallStartRequest { ModelName = aRow.Parts[0].Reference, SourceId = aSource.SourceId, ServerId = objInstallServerId, Folder = Folder }, aRow.Name);

    /// <summary>Asks the engine to start an install; a server that cannot download says why beside the pick.</summary>
    private async Task StartInstallAsync(ModelInstallStartRequest aRequest, string aName)
    {
        objNoHelper = null;

        var vClient = Client();
        try
        {
            var vResponse = await vClient.PostAsJsonAsync(ApiRoutes.Installs, aRequest);
            if (vResponse.IsSuccessStatusCode)
            {
                await LoadQueueAsync(vClient);
                aToasts.Success($"Queued \"{aName}\" for download.", "Model Library");
                return;
            }

            if (vResponse.StatusCode == System.Net.HttpStatusCode.Conflict)
            {
                // No helper, or a silent one: nothing was downloaded; the plain sentence is shown beside the pick.
                var vProblem = await vResponse.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>();
                objNoHelper = (string?)vProblem?["detail"] ?? "Nothing was downloaded.";
                await TellAsync();
                return;
            }

            aToasts.Error($"Could not start \"{aName}\" ({(int)vResponse.StatusCode}).", "Model Library");
        }
        catch (Exception vException)
        {
            aToasts.Error($"Could not start \"{aName}\": {vException.Message}", "Model Library");
        }
    }

    /// <summary>Pauses, resumes or cancels a file, then reads the queue again.</summary>
    /// <param name="aItem">The file.</param>
    /// <param name="aAction">pause, resume or cancel.</param>
    /// <returns>Done when it was asked.</returns>
    public async Task ControlAsync(ServerQueueItem aItem, string aAction)
    {
        var vClient = Client();
        try
        {
            var vResponse = await vClient.PostAsync($"{ApiRoutes.Installs}/{aItem.InstallId}/{aAction}", content: null);
            if (!vResponse.IsSuccessStatusCode)
            {
                aToasts.Error($"{aItem.DisplayName}: {aAction} failed ({(int)vResponse.StatusCode}).", "Downloads");
                return;
            }
        }
        catch (Exception vException)
        {
            aToasts.Error($"{aItem.DisplayName}: {aAction} failed — {vException.Message}", "Downloads");
            return;
        }

        await LoadQueueAsync(vClient);
        aToasts.Show($"{aItem.DisplayName}: {aAction} requested.", "Downloads");
    }

    /// <summary>Where an install lands, in words: the server and its folder, the RunPod network volume or this machine's disk.</summary>
    private static string DestinationLabel(string aDestination) =>
        aDestination.Contains("ComfyUI models/", StringComparison.Ordinal) ? aDestination
        : aDestination.Contains("runpod", StringComparison.OrdinalIgnoreCase) ? "RunPod network volume" : "local disk";

    private static ServerQueueItem Map(ModelInstallItem aItem)
    {
        var vState = aItem.State.ToLowerInvariant();
        var vProgress = InstallQueueText.Percent(aItem);
        var vTone = vState switch
        {
            "paused" or "failed" => "badge-warn",
            "completed" => "badge-ok",
            _ => "badge-brand"
        };

        // Owner, 23 Dec 2026: the true size and speed; a waiting file says Waiting, never an earlier install's numbers.
        var vSizeLabel = InstallQueueText.Size(aItem);

        return new ServerQueueItem
        {
            InstallId = aItem.InstallId,
            ServerId = aItem.ServerId,
            IsVideoFile = aItem.SourceId == Guid.Empty,
            ErrorMessage = aItem.ErrorMessage,
            HasTotal = aItem.TotalBytes is > 0 && vState != "queued",
            ModelName = aItem.ModelName,
            DisplayName = Uri.IsWellFormedUriString(aItem.ModelName, UriKind.Absolute) && !string.IsNullOrWhiteSpace(aItem.FileName)
                ? aItem.FileName
                : DisplayNameOf(aItem.ModelName),
            State = vState,
            StateLabel = vState,
            StateTone = vTone,
            Progress = vProgress,
            ShowProgress = vState is "downloading" or "paused" or "queued" or "failed",
            SizeLabel = vSizeLabel,
            Destination = DestinationLabel(aItem.Destination)
        };
    }

    /// <summary>The queue's name for an install: the name of that file in the list, else its reference.</summary>
    private static string DisplayNameOf(string aReference) =>
        ServerModelList.Models.SelectMany(aRow => aRow.Parts).FirstOrDefault(aPart =>
            string.Equals(aPart.Reference, aReference, StringComparison.OrdinalIgnoreCase))?.QueueName ?? aReference;

    /// <summary>One call to the engine: the answer, or the plain sentence saying why there is none.</summary>
    /// <param name="aClient">The API client.</param>
    /// <param name="aCall">The call.</param>
    /// <returns>The answer or the sentence.</returns>
    public static async Task<(T? Answer, string? Problem)> AskAsync<T>(HttpClient aClient, Func<HttpClient, Task<HttpResponseMessage>> aCall) where T : class
    {
        try
        {
            using var vResponse = await aCall(aClient);
            if (vResponse.IsSuccessStatusCode)
            {
                return (await vResponse.Content.ReadFromJsonAsync<T>(), null);
            }

            var vProblem = await vResponse.Content.ReadFromJsonAsync<System.Text.Json.Nodes.JsonObject>();
            return (null, (string?)vProblem?["detail"] ?? $"That did not work ({(int)vResponse.StatusCode}).");
        }
        catch (Exception vException) when (vException is HttpRequestException or System.Text.Json.JsonException or InvalidOperationException or TaskCanceledException)
        {
            return (null, "That did not work. Try again in a moment.");
        }
    }
}
