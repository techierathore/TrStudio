using System.Security.Claims;
using TrStudio.Engine.Domain.Compare;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// Compare pictures and Compare video (REQ-FN-132, REQ-FN-133): the models on offer, the price, start, one
/// comparison, a rating and the saved list. Below <c>local</c> are the comparisons of two versions on this Mac and of two saved
/// results (REQ-UI-217); a failure there answers with a StudioError. Every call is the signed-in user's own (REQ-FN-121).
/// </summary>
public static class ComparisonEndpoints
{
    /// <summary>Maps the comparison endpoints onto the route table.</summary>
    /// <param name="aApp">The web application to map endpoints onto.</param>
    /// <returns>The same application for chaining.</returns>
    public static WebApplication MapComparisonEndpoints(this WebApplication aApp)
    {
        var vGroup = aApp.MapGroup(ApiRoutes.Comparisons).WithTags("Comparisons");
        vGroup.MapGet("models", ModelsAsync).WithName("ListComparisonModels");
        vGroup.MapPost("quote", QuoteAsync).WithName("QuoteComparison");
        vGroup.MapPost("", StartAsync).WithName("StartComparison");
        vGroup.MapGet("", ListAsync).WithName("ListComparisons");
        vGroup.MapGet("{aComparisonId:guid}", GetAsync).WithName("GetComparison");
        vGroup.MapDelete("{aComparisonId:guid}", DeleteAsync).WithName("DeleteComparison");
        vGroup.MapPost("{aComparisonId:guid}/slots/{aSlot}/rating", RateAsync).WithName("RateComparisonSlot");

        var vLocal = vGroup.MapGroup("local");
        vLocal.MapGet("versions", LocalVersionsAsync).WithName("ListLocalComparisonVersions");
        vLocal.MapPost("check", LocalCheckAsync).WithName("CheckLocalComparison");
        vLocal.MapPost("", LocalStartAsync).WithName("StartLocalComparison");
        vLocal.MapPost("saved", LocalSavedAsync).WithName("KeepSavedResultsComparison");
        vLocal.MapGet("", LocalListAsync).WithName("ListLocalComparisons");
        vLocal.MapGet("{aComparisonId:guid}", LocalGetAsync).WithName("GetLocalComparison");
        vLocal.MapPost("{aComparisonId:guid}/stop", LocalStopAsync).WithName("StopLocalComparison");
        vLocal.MapPost("{aComparisonId:guid}/sides/{aSide}/retry", LocalRetryAsync).WithName("RetryLocalComparisonSide");
        vLocal.MapPut("{aComparisonId:guid}/opinion", LocalOpinionAsync).WithName("SetLocalComparisonOpinion");
        return aApp;
    }

    private static string? ResolveUserId(ClaimsPrincipal aUser)
        => aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? aUser.FindFirst("sub")?.Value;

    private static async Task<IResult> ModelsAsync(string kind, ModelComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
        => ResolveUserId(aUser) is null ? Results.Unauthorized() : Results.Ok(await aService.ModelsAsync(kind, aCancellationToken));

    private static async Task<IResult> QuoteAsync(ComparisonRequest aRequest, ModelComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
        => ResolveUserId(aUser) is { } vUser ? Results.Ok(await aService.QuoteAsync(aRequest, vUser, aCancellationToken)) : Results.Unauthorized();

    private static async Task<IResult> StartAsync(ComparisonRequest aRequest, ModelComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
    {
        if (ResolveUserId(aUser) is not { } vUser)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aService.StartAsync(aRequest, vUser, aCancellationToken));
        }
        catch (ComparisonPriceNotConfirmedException vException)
        {
            return Results.Conflict(new { error = vException.Message, totalUsd = vException.TotalUsd });
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    private static async Task<IResult> ListAsync(string kind, ModelComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
        => ResolveUserId(aUser) is { } vUser ? Results.Ok(await aService.ListAsync(kind, vUser, aCancellationToken)) : Results.Unauthorized();

    private static async Task<IResult> GetAsync(Guid aComparisonId, ModelComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
    {
        if (ResolveUserId(aUser) is not { } vUser)
        {
            return Results.Unauthorized();
        }

        var vView = await aService.GetAsync(aComparisonId, vUser, aCancellationToken);
        return vView is null ? Results.NotFound() : Results.Ok(vView);
    }

    private static async Task<IResult> RateAsync(Guid aComparisonId, string aSlot, ComparisonRatingRequest aRequest, ModelComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
    {
        if (ResolveUserId(aUser) is not { } vUser)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aService.RateAsync(aComparisonId, aSlot, aRequest.Rating, vUser, aCancellationToken));
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    /// <summary>REQ-FN-136: deletes one of the caller's saved comparisons and the results nothing else shows.</summary>
    private static async Task<IResult> DeleteAsync(Guid aComparisonId, TrStudio.Engine.Domain.Library.LibraryDeletionService aDeletion, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
    {
        if (ResolveUserId(aUser) is not { } vUser)
        {
            return Results.Unauthorized();
        }

        return await aDeletion.DeleteComparisonAsync(aComparisonId, vUser, aCancellationToken) ? Results.NoContent() : Results.NotFound();
    }

    // ---- two versions on this Mac, and two saved results (REQ-UI-217) ----

    private static Task<IResult> LocalVersionsAsync(string kind, LocalComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
        => AnswerAsync(aUser, async _ => await aService.VersionsAsync(kind, aCancellationToken));

    private static Task<IResult> LocalCheckAsync(LocalComparisonRequest aRequest, LocalComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
        => AnswerAsync(aUser, async aUserId => await aService.CheckAsync(aRequest, aUserId, aCancellationToken));

    private static Task<IResult> LocalStartAsync(LocalComparisonRequest aRequest, LocalComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
        => AnswerAsync(aUser, async aUserId => await aService.StartAsync(aRequest, aUserId, aCancellationToken));

    private static Task<IResult> LocalSavedAsync(LocalSavedRequest aRequest, LocalComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
        => AnswerAsync(aUser, async aUserId => await aService.KeepSavedAsync(aRequest, aUserId, aCancellationToken));

    private static Task<IResult> LocalListAsync(string kind, LocalComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
        => AnswerAsync(aUser, async aUserId => await aService.ListAsync(kind, aUserId, aCancellationToken));

    private static Task<IResult> LocalGetAsync(Guid aComparisonId, LocalComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
        => AnswerAsync(aUser, async aUserId => await aService.GetAsync(aComparisonId, aUserId, aCancellationToken));

    private static Task<IResult> LocalStopAsync(Guid aComparisonId, LocalComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
        => AnswerAsync(aUser, async aUserId => await aService.StopAsync(aComparisonId, aUserId, aCancellationToken));

    private static Task<IResult> LocalRetryAsync(Guid aComparisonId, string aSide, LocalComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
        => AnswerAsync(aUser, async aUserId => await aService.RetryAsync(aComparisonId, aSide, aUserId, aCancellationToken));

    private static Task<IResult> LocalOpinionAsync(Guid aComparisonId, LocalOpinion aOpinion, LocalComparisonService aService, ClaimsPrincipal aUser, CancellationToken aCancellationToken)
        => AnswerAsync(aUser, async aUserId => await aService.SetOpinionAsync(aComparisonId, aOpinion, aUserId, aCancellationToken));

    /// <summary>Answers for the signed-in user; a studio failure goes back as its StudioError with the contract's status.</summary>
    private static async Task<IResult> AnswerAsync(ClaimsPrincipal aUser, Func<string, Task<object>> aCall)
    {
        if (ResolveUserId(aUser) is not { } vUser)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aCall(vUser));
        }
        catch (StudioContractException vException)
        {
            return Results.Json(vException.Error, statusCode: vException.Error.Code switch
            {
                StudioErrorCode.NotFound => StatusCodes.Status404NotFound,
                StudioErrorCode.PermissionDenied => StatusCodes.Status403Forbidden,
                StudioErrorCode.InvalidRequest => StatusCodes.Status400BadRequest,
                _ => StatusCodes.Status409Conflict,
            });
        }
    }
}
