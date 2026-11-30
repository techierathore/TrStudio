using System.Security.Claims;
using System.Text.Json;
using TrStudio.Engine.Domain.Episodes;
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
        vGroup.MapPost("", StartAsync).WithName("MakeEpisode");
        vGroup.MapPost("stop", StopAsync).WithName("StopEpisode");
        vGroup.MapGet("", ListAsync).WithName("ListEpisodes");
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

    private static async Task<IResult> OptionsAsync(ClaimsPrincipal aUser, EpisodeService aService, CancellationToken aCancellationToken)
    {
        var vUserId = UserId(aUser);
        return vUserId is null ? Results.Unauthorized() : Results.Ok(await aService.OptionsAsync(vUserId, aCancellationToken));
    }

    private static async Task<IResult> QuoteAsync(EpisodeRequest aRequest, ClaimsPrincipal aUser, EpisodeService aService, CancellationToken aCancellationToken)
    {
        var vUserId = UserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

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

    private static async Task<IResult> StartAsync(EpisodeRequest aRequest, ClaimsPrincipal aUser, EpisodeService aService, CancellationToken aCancellationToken)
    {
        var vUserId = UserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            var vIds = await aService.StartAsync(aRequest ?? new EpisodeRequest(), vUserId, aCancellationToken);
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

    private static Task<IResult> StopAsync(ClaimsPrincipal aUser, EpisodeService aService)
    {
        var vUserId = UserId(aUser);
        return Task.FromResult(vUserId is null ? Results.Unauthorized() : Results.Ok(new { stopped = aService.Stop(vUserId) }));
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal aUser, EpisodeService aService, CancellationToken aCancellationToken)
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
            if (vIndex < 6)
            {
                // BRD-271: every call with its record while it works, and the table's totals at the end.
                var (vRows, vTotals) = await aService.CallTableAsync(vRun);
                vView["calls"] = vRows;
                vView["totals"] = vTotals;
                vView["resolution"] = vRun.Resolution;
                vView["csvPath"] = vRun.OutputPath is null ? null : Path.ChangeExtension(vRun.OutputPath, ".csv");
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
        ["styleName"] = aRun.StyleName,
        ["captions"] = aRun.Captions,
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
