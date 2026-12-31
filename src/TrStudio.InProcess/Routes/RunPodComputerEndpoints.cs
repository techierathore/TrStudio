using System.Security.Claims;
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Install;
using TrStudio.Models.Services;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Domain.RunPod;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// The RunPod computer running ComfyUI on RunPod &amp; Ops (BRD-321 to BRD-329): Connect with the key, the overview (balance, cards with prices, settings and
/// the computer), Start, Stop, the settings, a fresh look, and the account check that shows nothing runs or bills. Admin-scoped.
/// </summary>
public static class RunPodComputerEndpoints
{
    /// <summary>Maps the routes.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The same table for chaining.</returns>
    public static WebApplication MapRunPodComputerEndpoints(this WebApplication aApp)
    {
        var vGroup = aApp.MapGroup(ApiRoutes.RunPodComputer).RequireAuthorization(SpineModule.AdminOnlyPolicy).WithTags("RunPodComputer");
        vGroup.MapGet("", async (RunPodComputerService aService, AllFailedStop aStop, MoneyLimitStop aLimit, DownloadSpeedFloor aSpeed, IComfyServerStore aServers, IModelInstallService aInstalls, CancellationToken aToken) =>
            Results.Ok(await FillAsync(await aService.GetOverviewAsync(aToken), aStop, aLimit, aSpeed, aServers, aInstalls, aToken))).WithName("GetRunPodComputer");
        // Jarvis, 23 Dec 2026: every video model file failed; the computer stops by itself unless the owner keeps it.
        vGroup.MapPost("keep-running", (AllFailedStop aStop) =>
        {
            aStop.KeepRunning();
            return Results.Ok(new RunPodComputerActionResult { Done = true, Message = "The rented computer keeps running until you press Stop." });
        }).WithName("KeepRunPodComputer");
        vGroup.MapPost("refresh", async (RunPodComputerService aService, AllFailedStop aStop, MoneyLimitStop aLimit, DownloadSpeedFloor aSpeed, IComfyServerStore aServers, IModelInstallService aInstalls, CancellationToken aToken) =>
        {
            // The screen's look is also a moment the money limit is checked, so the stop never waits on the watcher alone.
            await aLimit.CheckAsync(await aService.RefreshAsync(aToken), aToken);
            return Results.Ok(await FillAsync(await aService.GetOverviewAsync(aToken), aStop, aLimit, aSpeed, aServers, aInstalls, aToken));
        }).WithName("RefreshRunPodComputer");
        // BRD-329: the key is pasted on RunPod & Ops. The same Connect as every provider (save, test, switch on only when RunPod
        // accepts it), with RunPod's API address filled from the app's settings file.
        vGroup.MapPost("connect", async (ProviderConnectRequest aRequest, ProviderSetupService aSetup, RunPodOptions aOptions, CancellationToken aToken) =>
            Results.Ok(await aSetup.ConnectAsync("runpod", new ProviderConnectRequest { ApiKey = aRequest?.ApiKey, Address = aOptions.DefaultApiAddress }, aToken))).WithName("ConnectRunPod");
        // Owner, 23 Dec 2026: the Hugging Face key beside the RunPod key. Only whether one is saved ever comes back, never the key.
        vGroup.MapGet("huggingface-key", async (HuggingFaceKey aKey, CancellationToken aToken) =>
            Results.Ok(new ProviderConnectResponse { Key = "huggingface", Connected = await aKey.IsSavedAsync(aToken) })).WithName("GetHuggingFaceKey");
        vGroup.MapPost("huggingface-key", async (ProviderConnectRequest aRequest, HuggingFaceKey aKey, CancellationToken aToken) =>
            Results.Ok(await aKey.SaveAsync(aRequest?.ApiKey, aToken))).WithName("SaveHuggingFaceKey");
        vGroup.MapPost("start",async (RunPodStartRequest aRequest, RunPodComputerService aService, CancellationToken aToken) => Results.Ok(await aService.StartAsync(aRequest?.CardId ?? string.Empty, aToken))).WithName("StartRunPodComputer");
        vGroup.MapPost("stop", async (RunPodComputerService aService, CancellationToken aToken) => Results.Ok(await aService.StopAsync(aCancellationToken: aToken))).WithName("StopRunPodComputer");
        vGroup.MapPost("settings", async (RunPodComputerSettingsRequest aRequest, RunPodComputerService aService, CancellationToken aToken) =>
        {
            var vMessage = await aService.SaveSettingsAsync(aRequest ?? new RunPodComputerSettingsRequest(), aToken);
            return Results.Ok(new RunPodComputerActionResult { Done = vMessage.Length == 0, Message = vMessage.Length == 0 ? "Saved." : vMessage });
        }).WithName("SaveRunPodComputerSettings");
        vGroup.MapGet("account", async (RunPodComputerService aService, CancellationToken aToken) => Results.Ok(await aService.CheckAccountAsync(aToken))).WithName("CheckRunPodAccount");
        vGroup.MapGet("video-models/{aServerId:guid}", async (Guid aServerId, IComfyServerStore aStore, CancellationToken aToken) =>
            Results.Ok((await aStore.ListAsync(aToken)).Where(aServer => aServer.ServerId == aServerId)
                .SelectMany(RentedVideoModels.Available).ToArray())).WithName("RentedVideoModels");
        vGroup.MapPost("video", MakeVideoAsync).WithName("MakeRentedVideo");
        vGroup.MapGet("video/{aRunId:guid}", (Guid aRunId, ClaimsPrincipal aUser, IComfyTestRunService aRuns) =>
        {
            var vUser = aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? aUser.FindFirst("sub")?.Value;
            return vUser is not null && aRuns.Get(aRunId, vUser) is { } vState ? Results.Ok(vState) : Results.NotFound();
        }).WithName("GetRentedVideo");
        return aApp;
    }

    private static async Task<IResult> MakeVideoAsync(RentedVideoRequest aRequest, ClaimsPrincipal aUser, RentedClips aClips, CancellationToken aToken)
    {
        var vUser = aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? aUser.FindFirst("sub")?.Value;
        return string.IsNullOrWhiteSpace(vUser)
            ? Results.Unauthorized()
            : Results.Ok(await aClips.StartAsync(aRequest, vUser, null, aToken));
    }

    /// <summary>
    /// What the screens' fixed lines read (Jarvis, 23 Dec 2026, <see cref="RentedLines"/>): the stop-by-itself time, the money limit, and how
    /// many video model files are on the running computer and whether one still comes.
    /// </summary>
    private static async Task<RunPodComputerOverview> FillAsync(RunPodComputerOverview aOverview, AllFailedStop aStop, MoneyLimitStop aLimit,
        DownloadSpeedFloor aSpeed, IComfyServerStore aServers, IModelInstallService aInstalls, CancellationToken aToken)
    {
        aOverview.AllFailedStopAtUtc = aStop.StopsAtUtc;
        aOverview.AllFailedKept = aStop.Kept;
        aOverview.MoneyLimit = aLimit.Limit;
        // REQ-UI-208: the files counted are those of the model the shots ask for (H3 for every cartoon and film shot), or the ones queued.
        var vWanted = RentedVideoModels.For("h3");
        aOverview.VideoFilesTotal = vWanted.Count;
        aOverview.VideoGbToCome = RentedVideoModels.GbOf(vWanted);
        if (aOverview.Computer is { State: not "Stopped", ServerId: { } vServerId })
        {
            // REQ-UI-209: only the running computer's own rows and its own last look count (a new computer starts with none).
            var vServer = (await aServers.ListAsync(aToken)).FirstOrDefault(aOne => aOne.ServerId == vServerId);
            if (vServer?.LastTestedUtc < DateTime.UtcNow.AddSeconds(-aOverview.Computer.RanSeconds - 60))
            {
                vServer = null; // a file list read before this computer started is another computer's
            }

            var vVideo = (await aInstalls.ListAsync(aToken)).Where(aOne => aOne.SourceId == Guid.Empty && aOne.ServerId == vServerId).ToList();
            if (vVideo.Count > 0)
            {
                vWanted = RentedVideoModels.Files.Where(aFile => vVideo.Any(aOne => aOne.FileName == aFile.FileName)).ToList();
            }

            var vIn = vWanted.Where(aFile => vVideo.Any(aOne => aOne.FileName == aFile.FileName && aOne.State == "completed")
                || vServer?.LastTest?.Files.GetValueOrDefault(aFile.Folder)?.Contains(aFile.FileName, StringComparer.Ordinal) == true).ToList();
            aOverview.VideoFilesTotal = vWanted.Count;
            aOverview.VideoFilesIn = vIn.Count;
            aOverview.VideoGbToCome = RentedVideoModels.GbOf(vWanted.Except(vIn));
            aOverview.VideoFilesComing = vVideo.Any(aOne => aOne.State is "queued" or "downloading");
            // The slowest total speed seen, once past the first GB (a download's first seconds are always slow).
            var vComing = vVideo.Where(aOne => aOne.State == "downloading").ToList();
            if (vComing.Sum(aOne => aOne.DownloadedBytes) > 1_000_000_000)
            {
                aSpeed.Seen(vComing.Sum(aOne => aOne.SpeedBytesPerSec ?? 0) / 1_000_000);
            }
        }

        aOverview.SlowestMbps = aSpeed.Mbps;
        return aOverview;
    }
}
