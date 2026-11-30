using System.Security.Claims;
using TrStudio.Engine.Domain.Compare;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// Compare pictures and Compare video (REQ-FN-132, REQ-FN-133): the models on offer, the price, start, one
/// comparison, a rating and the saved list. Every call is the signed-in user's own (REQ-FN-121).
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
}
