using System.Security.Claims;
using System.Text.Json;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// Make episode routes (BRD-259 to BRD-268) under <c>/api/v1/episodes</c>: read the picked files, the
/// options, the price, make (or carry on), stop, and the runs. Every handler passes the caller's id into the
/// owner-scoped service (BRD-81).
/// </summary>
public static class EpisodeEndpoints
{
    /// <summary>Maps the episode routes.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The same table for chaining.</returns>
    public static WebApplication MapEpisodeEndpoints(this WebApplication aApp)
    {
        var vGroup = aApp.MapGroup(ApiRoutes.Episodes).WithTags("Episodes");
        vGroup.MapPost("read", ReadAsync).WithName("ReadEpisodeFiles");
        vGroup.MapGet("options", OptionsAsync).WithName("EpisodeOptions");
        vGroup.MapPost("quote", QuoteAsync).WithName("QuoteEpisode");
        vGroup.MapPost("plan", PlanAsync).WithName("PlanEpisode");
        vGroup.MapGet("{runId:guid}/steps", StepsAsync).WithName("EpisodeSteps");
        vGroup.MapPost("", StartAsync).WithName("MakeEpisode");
        vGroup.MapPost("stop", StopAsync).WithName("StopEpisode");
        vGroup.MapGet("", ListAsync).WithName("ListEpisodes");
        vGroup.MapPost("{runId:guid}/remake", RemakeAsync).WithName("MakeShotAgain");
        vGroup.MapPost("{runId:guid}/final", FinalAsync).WithName("MakeEpisodeFinal");
        vGroup.MapPost("{runId:guid}/order", OrderAsync).WithName("OrderLeftOutShot");
        return aApp;
    }

    private static Task<IResult> ReadAsync(EpisodeRequest aRequest, ClaimsPrincipal aUser, EpisodeService aService)
    {
        if (UserId(aUser) is null)
        {
            return Task.FromResult(Results.Unauthorized());
        }

        var (_, vView) = aService.Read(aRequest?.Files ?? new List<EpisodeFileText>());
        return Task.FromResult(Results.Ok(vView));
    }

    private static async Task<IResult> OptionsAsync(ClaimsPrincipal aUser, EpisodeService aService, IComfyServerStore aServers, Guid? server, bool? thisMacOnly, CancellationToken aCancellationToken)
    {
        var vUserId = UserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        // REQ-FN-165: the options are read for the ComfyUI server picked (the default when none): its ComfyUI, and its helper's voice and speech check.
        var vServer = await aServers.ResolveAsync(server, aCancellationToken);
        using var vScope = vServer is null ? null : ComfyServerScope.Enter(vServer);
        var vView = await aService.OptionsAsync(vUserId, aCancellationToken, thisMacOnly == true);
        var vList = await aServers.ListAsync(aCancellationToken);
        vView.Servers = vList.Select(aServer => new EpisodeServerOption(aServer.ServerId, aServer.Name, aServer.IsDefault, aServer.HasHelper)).ToList();
        vView.ServerId = vServer?.ServerId;
        vView.LocalLabel = vView.ThisMacReady ? "Local" : vServer is null ? "Local (ComfyUI)" : $"Local (ComfyUI on {vServer.Name})";
        vView.ServerNote = vServer is null
            ? "No ComfyUI server is saved. Add one on Hardware & Setup."
            : vServer.HasHelper
                ? $"Talking shots are made in ComfyUI on this Mac. The voice and the speech check run on {vServer.Name} through its helper. The finished MP4 goes to Movies/TrStudio on this Mac."
                : $"Talking shots are made in ComfyUI on this Mac. {vServer.Name} has no TrStudio helper, so the voice and the speech check run on this Mac too.";
        return Results.Ok(vView);
    }

    /// <summary>The four steps the script will take, and what is missing for them (REQ-UI-214). It starts nothing.</summary>
    private static async Task<IResult> PlanAsync(EpisodeRequest aRequest, ClaimsPrincipal aUser, EpisodeService aService, CancellationToken aCancellationToken)
        => UserId(aUser) is { } vUserId ? Results.Ok(await aService.PlanAsync(aRequest ?? new EpisodeRequest(), vUserId, aCancellationToken)) : Results.Unauthorized();

    /// <summary>The four steps of an episode as they are now.</summary>
    private static async Task<IResult> StepsAsync(Guid runId, ClaimsPrincipal aUser, EpisodeService aService, CancellationToken aCancellationToken)
        => UserId(aUser) is not { } vUserId ? Results.Unauthorized()
            : await aService.StepsAsync(runId, vUserId, aCancellationToken) is { } vSteps ? Results.Ok(vSteps) : Results.NotFound(new { error = "That episode was not found, or it was not made in steps." });

    private static async Task<IResult> QuoteAsync(EpisodeRequest aRequest, ClaimsPrincipal aUser, EpisodeService aService, IComfyServerStore aServers, CancellationToken aCancellationToken)
    {
        var vUserId = UserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vPicked = await aServers.ResolveAsync(aRequest?.ComfyServerId, aCancellationToken);
        using var vScope = vPicked is null ? null : ComfyServerScope.Enter(vPicked);
        try
        {
            return Results.Ok(await aService.QuoteAsync(aRequest ?? new EpisodeRequest(), vUserId, aCancellationToken));
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            return Results.Json(new { error = "The price could not be read: " + vException.Message }, statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static async Task<IResult> StartAsync(EpisodeRequest aRequest, ClaimsPrincipal aUser, EpisodeService aService, IComfyServerStore aServers, CancellationToken aCancellationToken)
    {
        var vUserId = UserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        // The runs are made in tasks started inside this scope, so every call of the run goes to the server picked (REQ-FN-165, REQ-FN-167).
        var vPicked = await aServers.ResolveAsync(aRequest?.ComfyServerId, aCancellationToken);
        using var vScope = vPicked is null ? null : ComfyServerScope.Enter(vPicked);
        try
        {
            var vIds = await aService.StartAsync(aRequest ?? new EpisodeRequest(), vUserId, aCancellationToken);
            var vServerId = ComfyServerScope.Current?.ServerId;
            foreach (var vRunId in vIds)
            {
                await aServers.SetRunServerAsync(vRunId, vServerId, aCancellationToken);
            }

            return Results.Ok(new { runIds = vIds });
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
        catch (InvalidOperationException vException)
        {
            return Results.Json(new { error = vException.Message }, statusCode: StatusCodes.Status409Conflict);
        }
    }

    /// <summary>Make this shot again (BRD-298): the body names the shot and says what was wrong in it.</summary>
    private static async Task<IResult> RemakeAsync(Guid runId, RemakeShotRequest aRequest, ClaimsPrincipal aUser, EpisodeService aService, IComfyServerStore aServers, CancellationToken aCancellationToken)
    {
        var vUserId = UserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vPicked = await aServers.ResolveAsync(await aServers.GetRunServerAsync(runId, aCancellationToken), aCancellationToken);
        using var vScope = vPicked is null ? null : ComfyServerScope.Enter(vPicked);
        try
        {
            await aService.RemakeShotAsync(runId, aRequest?.Shot ?? 0, aRequest?.Note, vUserId, aCancellationToken);
            return Results.Ok(new { runId });
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
        catch (InvalidOperationException vException)
        {
            return Results.Json(new { error = vException.Message }, statusCode: StatusCodes.Status409Conflict);
        }
    }

    /// <summary>Make final (BRD-299): every shot again at 768 x 1344, or carry on a stopped final.</summary>
    private static async Task<IResult> FinalAsync(Guid runId, ClaimsPrincipal aUser, EpisodeService aService, IComfyServerStore aServers, CancellationToken aCancellationToken)
    {
        var vUserId = UserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vPicked = await aServers.ResolveAsync(await aServers.GetRunServerAsync(runId, aCancellationToken), aCancellationToken);
        using var vScope = vPicked is null ? null : ComfyServerScope.Enter(vPicked);
        try
        {
            await aService.MakeFinalAsync(runId, vUserId, aCancellationToken);
            return Results.Ok(new { runId });
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
        catch (InvalidOperationException vException)
        {
            return Results.Json(new { error = vException.Message }, statusCode: StatusCodes.Status409Conflict);
        }
    }

    /// <summary>A paid shot that was left out: its order is fetched, or a new one is placed (REQ-NFR-007).</summary>
    private static async Task<IResult> OrderAsync(Guid runId, OrderShotRequest aRequest, ClaimsPrincipal aUser, EpisodeService aService, CancellationToken aCancellationToken)
    {
        if (UserId(aUser) is not { } vUserId)
        {
            return Results.Unauthorized();
        }

        try
        {
            await aService.OrderShotAsync(runId, aRequest.Take, aRequest.NewOrder, vUserId, aCancellationToken);
            return Results.Ok(new { runId });
        }
        catch (InvalidOperationException vException)
        {
            return Results.Json(new { error = vException.Message }, statusCode: StatusCodes.Status409Conflict);
        }
        catch (Exception vException) when (vException is ArgumentException or KeyNotFoundException or TrStudio.Engine.Domain.Venice.VeniceApiException or TrStudio.Engine.Domain.Cost.SpendCapExceededException or TrStudio.Engine.Domain.Safety.SafetyBlockedException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    private static Task<IResult> StopAsync(ClaimsPrincipal aUser, EpisodeService aService)
    {
        var vUserId = UserId(aUser);
        return Task.FromResult(vUserId is null ? Results.Unauthorized() : Results.Ok(new { stopped = aService.Stop(vUserId) }));
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal aUser, EpisodeService aService, IComfyServerStore aServers, CancellationToken aCancellationToken)
    {
        var vUserId = UserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vRuns = await aService.ListAsync(vUserId, aCancellationToken);
        var vViews = new List<Dictionary<string, object?>>();
        foreach (var (vRun, vIndex) in vRuns.Select((aRun, aIndex) => (aRun, aIndex)))
        {
            var vView = ToView(vRun);
            // REQ-FN-165: the run card names the server the run was made on.
            var vRunServer = await aServers.ResolveAsync(await aServers.GetRunServerAsync(vRun.EpisodeRunId, aCancellationToken), aCancellationToken);
            vView["serverName"] = vRunServer?.Name;
            vView["serverLabel"] = LocalEpisodeMaker.OnThisMac(vRun) ? "This Mac" : vRunServer is null ? null : $"Local (ComfyUI on {vRunServer.Name})";
            if (vIndex < 6)
            {
                // BRD-271: every call with its record while it works, and the table's totals at the end.
                var (vRows, vTotals) = await aService.CallTableAsync(vRun);
                vView["calls"] = vRows;
                vView["totals"] = vTotals;
                vView["resolution"] = vRun.Resolution;
                vView["csvPath"] = vRun.OutputPath is null ? null : Path.ChangeExtension(vRun.OutputPath, ".csv");
                vView["finalEstimate"] = await aService.FinalEstimateAsync(vRun, aCancellationToken);
                vView["orders"] = await aService.LeftOutOrdersAsync(vRun, aCancellationToken);
            }

            vViews.Add(vView);
        }

        return Results.Ok(new { busy = aService.IsBusy(vUserId), runs = vViews });
    }

    /// <summary>A run for the screen: the script stays in the library, only counts and states go out.</summary>
    private static Dictionary<string, object?> ToView(EpisodeRun aRun) => new()
    {
        ["runId"] = aRun.EpisodeRunId,
        ["title"] = aRun.Title,
        ["partNumber"] = aRun.PartNumber,
        ["state"] = aRun.State,
        ["message"] = aRun.Message,
        ["orientation"] = aRun.Orientation,
        ["videoModelId"] = aRun.VideoModelId,
        ["isLocal"] = EpisodeService.IsLocalRun(aRun),
        ["shots"] = EpisodeService.ShotsOf(aRun),
        ["talking"] = aRun.Talking,
        ["talkingSize"] = aRun.TalkingSize,
        ["bigShot"] = aRun.BigShot,
        ["styleName"] = aRun.StyleName,
        ["captions"] = aRun.Captions,
        ["music"] = aRun.Music,
        ["language"] = aRun.Language,
        ["checkedAs"] = EpisodeLanguages.CheckedAsNote(aRun.Language),
        ["costUsd"] = aRun.CostUsd,
        ["resultAssetId"] = aRun.ResultAssetId,
        ["outputPath"] = aRun.OutputPath,
        ["width"] = aRun.Width,
        ["height"] = aRun.Height,
        ["durationSeconds"] = aRun.DurationSeconds,
        ["fileBytes"] = aRun.FileBytes,
        ["createdUtc"] = aRun.CreatedUtc,
        ["startedUtc"] = aRun.StartedUtc,
        ["finishedUtc"] = aRun.FinishedUtc,
        ["takes"] = aRun.Takes.Select(aTake => new Dictionary<string, object?>
        {
            ["takeIndex"] = aTake.TakeIndex,
            ["shots"] = JsonSerializer.Deserialize<List<int>>(aTake.ShotsJson),
            ["seconds"] = aTake.Seconds,
            ["state"] = aTake.State,
            ["attempts"] = aTake.Attempts,
            ["costUsd"] = aTake.CostUsd,
            ["note"] = aTake.Note,
            ["startedUtc"] = aTake.StartedUtc,
            ["finishedUtc"] = aTake.FinishedUtc
        }).ToList()
    };

    private static string? UserId(ClaimsPrincipal aUser)
        => aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? aUser.FindFirst("sub")?.Value;
}

/// <summary>What the buttons of a paid shot that was left out send.</summary>
/// <param name="Take">The shot's place in the run.</param>
/// <param name="NewOrder">Whether a new paid order is placed; otherwise the same one is fetched.</param>
public sealed record OrderShotRequest(int Take, bool NewOrder);

/// <summary>What Make this shot again sends: the shot and what was wrong in it (BRD-298).</summary>
public sealed class RemakeShotRequest
{
    /// <summary>The shot's number.</summary>
    public int Shot { get; set; }

    /// <summary>What was wrong, in the creator's words; it goes into that shot's description.</summary>
    public string? Note { get; set; }
}
