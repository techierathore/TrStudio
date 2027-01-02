using System.Security.Claims;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Film;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// The routes of the look at a film's sheets under <c>/api/v1/film-sheets</c>: the sheets, each view's picture, one sheet made again, and the approval
/// that lets the film go on. Every handler passes the caller's id on, so another user's film is not found.
/// </summary>
public static class FilmSheetEndpoints
{
    /// <summary>Maps the routes.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The same table for chaining.</returns>
    public static WebApplication MapFilmSheetEndpoints(this WebApplication aApp)
    {
        var vGroup = aApp.MapGroup(ApiRoutes.FilmSheets).WithTags("FilmSheets");
        vGroup.MapGet("{reelId:guid}", async (Guid reelId, ClaimsPrincipal aUser, FilmPlanner aPlanner, CancellationToken aStop) =>
            UserId(aUser) is not { } vId ? Results.Unauthorized() : await aPlanner.ReviewAsync(vId, reelId, aStop) is { } vReview ? Results.Ok(vReview) : Results.NotFound()).WithName("GetFilmSheets");
        vGroup.MapGet("{reelId:guid}/pictures/{sheet}/{version:guid}/{view:int}", async (Guid reelId, string sheet, Guid version, int view, ClaimsPrincipal aUser, FilmPlanner aPlanner, CancellationToken aStop) =>
            UserId(aUser) is not { } vId ? Results.Unauthorized() : await aPlanner.SheetPictureAsync(vId, reelId, sheet, version, view, aStop) is { } vPicture ? Results.File(vPicture, "image/png") : Results.NotFound()).WithName("GetFilmSheetPicture");
        vGroup.MapPost("{reelId:guid}/again", async (Guid reelId, FilmSheetRetake aRequest, ClaimsPrincipal aUser, CartoonMaker aMaker, CancellationToken aStop) =>
            UserId(aUser) is { } vId ? Results.Ok(await aMaker.SheetAgainAsync(reelId, aRequest, vId, aStop)) : Results.Unauthorized()).WithName("MakeFilmSheetAgain");
        vGroup.MapPost("{reelId:guid}/approve", async (Guid reelId, FilmSheetApproval aRequest, ClaimsPrincipal aUser, CartoonMaker aMaker, CancellationToken aStop) =>
            UserId(aUser) is { } vId ? Results.Ok(await aMaker.UseSheetsAsync(reelId, aRequest, vId, aStop)) : Results.Unauthorized()).WithName("UseFilmSheets");
        return aApp;
    }

    private static string? UserId(ClaimsPrincipal aUser) => aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? aUser.FindFirst("sub")?.Value;
}
