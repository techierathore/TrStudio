// Ported from src/TrStudioApi/Endpoints/SpineEndpoints.cs (phase 3, ADR-015): the same routes, answered in process.
using System.Security.Claims;
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Progress;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Repositories;

using Microsoft.Extensions.DependencyInjection;
using TrStudio.InProcess.Hosting;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// Endpoint mapping for the spine cluster: generation jobs (<c>/api/v1/jobs</c> — submit,
/// poll, result, list, cancel: the identical sequence for every provider, REQ-FN-002), the
/// generation log with one-click reproduce (<c>/api/v1/generation-log</c>, REQ-FN-018), the
/// admin-guarded Hangfire dashboard (REQ-FN-003) and the SignalR progress bridge (REQ-FN-005).
/// </summary>
/// <remarks>
/// OWNED BY: cluster A (spine). Only that cluster edits this file; other clusters map their
/// endpoints in their own file.
/// </remarks>
public static class SpineEndpoints
{
    /// <summary>
    /// Maps the spine endpoints onto the application pipeline and bridges the engine's
    /// progress broadcaster onto the SignalR progress hub.
    /// </summary>
    /// <param name="aApp">The web application to map endpoints onto.</param>
    /// <returns>The same application for chaining.</returns>
    public static WebApplication MapSpineEndpoints(this WebApplication aApp)
    {
        // Phase 3: no SignalR hub; the screens read job status from the in-process routes.
        var vJobs = aApp.MapGroup(ApiRoutes.Jobs).WithTags("Jobs");

        vJobs.MapPost("", SubmitJobAsync).WithName("SubmitJob");
        vJobs.MapGet("", ListJobsAsync).WithName("ListJobs");
        vJobs.MapGet("{aJobId:guid}", GetJobStatusAsync).WithName("GetJobStatus");
        vJobs.MapGet(ApiRoutes.PaidOrders, ListPaidOrdersAsync).WithName("ListPaidOrders");
        vJobs.MapGet("{aJobId:guid}/result", GetJobResultAsync).WithName("GetJobResult");
        vJobs.MapPost("{aJobId:guid}/cancel", CancelJobAsync).WithName("CancelJob");
        vJobs.MapPost("{aJobId:guid}" + ApiRoutes.FetchOrder, FetchOrderAsync).WithName("FetchOrder");
        vJobs.MapPost("{aJobId:guid}" + ApiRoutes.NewOrder, NewOrderAsync).WithName("NewOrder");

        var vLog = aApp.MapGroup(ApiRoutes.GenerationLog).WithTags("GenerationLog");
        vLog.MapGet("", ListGenerationLogAsync).WithName("ListGenerationLog");
        vLog.MapPost("{aLogId:guid}/reproduce", ReproduceFromLogAsync).WithName("ReproduceFromLog");

        // Phase 3: the Hangfire dashboard is set aside (no web server, no Hangfire).

        return aApp;
    }

    private static async Task<IResult> SubmitJobAsync(
        JobSubmitRequest aRequest,
        ClaimsPrincipal aUser,
        IJobOrchestrator aOrchestrator,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        return await AnswerAsync(async () => await aOrchestrator.SubmitAsync(aRequest, vUserId, aCancellationToken));
    }

    /// <summary>Sends a job and says plainly why one is not sent.</summary>
    private static async Task<IResult> AnswerAsync(Func<Task<JobSubmitResponse?>> aSend, bool aGoneIsConflict = false)
    {
        try
        {
            return await aSend() is { } vResponse ? Results.Ok(vResponse) : Results.NotFound();
        }
        catch (TrStudio.Engine.Domain.Safety.SafetyBlockedException vException)
        {
            // SAFE-01..06 / FN-056..063: a non-disableable safety floor refused the submission. This is
            // a deliberate 403 (never a 500) — the job was persisted Blocked and audited before enqueue.
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "SAFETY_BLOCKED",
                detail: vException.Message,
                extensions: new Dictionary<string, object?> { ["floor"] = vException.Floor.ToString() });
        }
        catch (KeyNotFoundException vException)
        {
            return aGoneIsConflict ? Results.Conflict(new { error = vException.Message }) : Results.NotFound(new { error = vException.Message });
        }
        catch (TrStudio.Engine.Domain.Cost.SpendCapExceededException vException)
        {
            // REQ-FN-029/NFR-007: an over-cap submit is blocked with an actionable payment-required
            // problem rather than being silently enqueued.
            return Results.Problem(statusCode: StatusCodes.Status402PaymentRequired, title: vException is TrStudio.Engine.Domain.Cost.BalanceShortException ? "BALANCE_SHORT" : "SPEND_CAP_EXCEEDED", detail: vException.Message);
        }
        catch (TrStudio.Engine.Domain.Venice.VeniceApiException vException)
        {
            // Phase 2 (BRD-119): Venice refused the price call before anything was sent; its own text is
            // returned word for word and the job is already recorded as Failed with the same text.
            return Results.Problem(
                statusCode: StatusCodes.Status502BadGateway,
                title: "PROVIDER_FAILED",
                detail: vException.Message,
                extensions: new Dictionary<string, object?> { ["hint"] = vException.RemediationHint, ["providerStatus"] = vException.StatusCode });
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    private static async Task<IResult> ListJobsAsync(
        ClaimsPrincipal aUser,
        IJobOrchestrator aOrchestrator,
        CancellationToken aCancellationToken,
        int aPage = 1,
        int aPageSize = 50)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vPage = await aOrchestrator.ListAsync(vUserId, aPage, aPageSize, aCancellationToken);
        return Results.Ok(vPage);
    }

    private static async Task<IResult> GetJobStatusAsync(
        Guid aJobId,
        ClaimsPrincipal aUser,
        IJobOrchestrator aOrchestrator,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vStatus = await aOrchestrator.GetStatusAsync(aJobId, vUserId, aCancellationToken);
        return vStatus is null ? Results.NotFound() : Results.Ok(vStatus);
    }

    private static async Task<IResult> GetJobResultAsync(
        Guid aJobId,
        ClaimsPrincipal aUser,
        IJobOrchestrator aOrchestrator,
        IGenerationLogRepository aLogRepository,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vAssets = await aOrchestrator.GetResultAsync(aJobId, vUserId, aCancellationToken);
        if (vAssets is null)
        {
            return Results.NotFound();
        }

        var vResponses = vAssets.Select(aAsset => new AssetResponse
        {
            AssetId = aAsset.AssetId,
            JobId = aAsset.JobId,
            Kind = aAsset.Kind,
            StoragePath = aAsset.StoragePath,
            ThumbnailPath = aAsset.ThumbnailPath,
            Width = aAsset.Width,
            Height = aAsset.Height,
            ModelId = aAsset.ModelId,
            ProjectId = aAsset.ProjectId,
            SeedUsed = aAsset.SeedUsed,
            CreatedUtc = aAsset.CreatedUtc,
            // The result names its style (REQ-FN-135) and its ComfyUI server (REQ-FN-165) from these.
            ParamsJson = aAsset.ParamsJson
        }).ToList();

        // REQ-UI-086: say which provider made each asset (Image studio badges a Venice tile from it),
        // the same run details the gallery and history calls attach.
        return Results.Ok(await WorkspaceEndpoints.WithRunInfoAsync(vResponses, vUserId, aLogRepository, aCancellationToken));
    }

    private static async Task<IResult> CancelJobAsync(
        Guid aJobId,
        ClaimsPrincipal aUser,
        IJobOrchestrator aOrchestrator,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vCancelled = await aOrchestrator.CancelAsync(aJobId, vUserId, aCancellationToken);
        return vCancelled switch
        {
            null => Results.NotFound(),
            false => Results.Conflict(new { error = "The job has already completed." }),
            true => Results.Ok(new { cancelled = true })
        };
    }

    /// <summary>The user's click on 'Fetch the same order': it costs nothing.</summary>
    private static async Task<IResult> FetchOrderAsync(Guid aJobId, ClaimsPrincipal aUser, IJobOrchestrator aOrchestrator, CancellationToken aCancellationToken)
    {
        if (ResolveUserId(aUser) is not { } vUserId)
        {
            return Results.Unauthorized();
        }

        return await aOrchestrator.FetchAgainAsync(aJobId, vUserId, aCancellationToken) switch
        {
            null => Results.NotFound(),
            false => Results.Conflict(new { error = "There is no order to fetch for this job." }),
            true => Results.Ok(new { fetching = true })
        };
    }

    /// <summary>The paid orders that ended without a result here, for the notice in the studios.</summary>
    private static async Task<IResult> ListPaidOrdersAsync(ClaimsPrincipal aUser, IJobOrchestrator aOrchestrator, CancellationToken aCancellationToken) =>
        ResolveUserId(aUser) is { } vUserId ? Results.Ok(await aOrchestrator.ListPaidOrdersAsync(vUserId, aCancellationToken)) : Results.Unauthorized();

    /// <summary>The user's click on 'Place a new paid order'.</summary>
    private static async Task<IResult> NewOrderAsync(Guid aJobId, ClaimsPrincipal aUser, IJobOrchestrator aOrchestrator, CancellationToken aCancellationToken) =>
        ResolveUserId(aUser) is { } vUserId ? await AnswerAsync(() => aOrchestrator.OrderAgainAsync(aJobId, vUserId, aCancellationToken)) : Results.Unauthorized();

    private static async Task<IResult> ListGenerationLogAsync(
        ClaimsPrincipal aUser,
        TrStudio.Models.Repositories.IGenerationLogRepository aLogRepository,
        TrStudio.Engine.Domain.Registry.IProviderConnectionService aConnections,
        CancellationToken aCancellationToken,
        int aPage = 1,
        int aPageSize = 50)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vPage = await aLogRepository.ListAsync(vUserId, aPage, aPageSize, aCancellationToken);

        // REQ-UI-138 / REQ-UI-115: a test model's row never shows in the shipped app.
        if (!(await aConnections.SnapshotAsync(aCancellationToken)).ShowTestRows)
        {
            var vKept = vPage.Items.Where(aEntry => !TrStudio.Engine.Domain.Registry.ProviderConnectionSnapshot.IsTestModelId(aEntry.ModelId)).ToList();
            vPage.TotalCount -= vPage.Items.Count - vKept.Count;
            vPage.Items = vKept;
        }

        return Results.Ok(vPage);
    }

    private static async Task<IResult> ReproduceFromLogAsync(
        Guid aLogId,
        ClaimsPrincipal aUser,
        IJobOrchestrator aOrchestrator,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        return await AnswerAsync(() => aOrchestrator.ReproduceAsync(aLogId, vUserId, aCancellationToken), aGoneIsConflict: true);
    }

    private static string? ResolveUserId(ClaimsPrincipal aUser)
        => aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value
           ?? aUser.FindFirst("sub")?.Value;
}
