using System.Security.Claims;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.DependencyInjection;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// The routes of Films (BRD-334 to BRD-346, BRD-376) under <c>/api/v1/cartoon-reels</c>, the address from before the name changed: the plan of a
/// film, the scenes a chosen text model writes for a plain story (REQ-FN-203), make (or go on with) one, the user's films, one film's four steps, one scene made again, and a finished film added (BRD-347). Every handler passes the caller's id into the owner-scoped maker (BRD-81).
/// </summary>
public static class CartoonEndpoints
{
    /// <summary>Maps the routes.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The same table for chaining.</returns>
    public static WebApplication MapCartoonEndpoints(this WebApplication aApp)
    {
        var vGroup = aApp.MapGroup(ApiRoutes.CartoonReels).WithTags("CartoonReels");
        vGroup.MapPost("", MakeAsync).WithName("MakeCartoon");
        vGroup.MapGet("", ListAsync).WithName("ListCartoons");
        vGroup.MapPost("plan", PlanAsync).WithName("PlanFilm");
        vGroup.MapPost("scenes", async (FilmScenesRequest aRequest, ClaimsPrincipal aUser, CartoonMaker aMaker, CancellationToken aStop) =>
            UserId(aUser) is { } vId ? Results.Ok(await aMaker.WriteScenesAsync(aRequest ?? new FilmScenesRequest(), vId, aStop)) : Results.Unauthorized()).WithName("WriteFilmScenes");
        vGroup.MapGet("{reelId:guid}/steps", async (Guid reelId, ClaimsPrincipal aUser, CartoonMaker aMaker, CancellationToken aStop) =>
            UserId(aUser) is not { } vId ? Results.Unauthorized() : await aMaker.StepsAsync(reelId, vId, aStop) is { } vSteps ? Results.Ok(vSteps) : Results.NotFound()).WithName("GetFilmSteps");
        vGroup.MapPost("{reelId:guid}/scenes/{number:int}/again", AgainAsync).WithName("MakeCartoonSceneAgain");
        vGroup.MapPost("films", AddFilmAsync).WithName("AddFinishedFilm");
        var vFilm = aApp.MapGroup(ApiRoutes.FilmSteps).WithTags("FilmSteps");
        vFilm.MapGet("settings", async (ClaimsPrincipal aUser, FilmPlanner aPlanner, CancellationToken aStop) =>
            UserId(aUser) is not null ? Results.Ok(await aPlanner.SettingsAsync(aStop)) : Results.Unauthorized());
        vFilm.MapPost("settings", SaveSettingsAsync).RequireAuthorization(SpineModule.AdminOnlyPolicy);
        vFilm.MapGet("{runId:guid}", async (Guid runId, ClaimsPrincipal aUser, FilmPlanner aPlanner, CancellationToken aStop) =>
        {
            if (UserId(aUser) is not { } vId)
                return Results.Unauthorized();
            var vPlan = await aPlanner.OpenAsync(FilmPlanner.Key(vId, runId), aStop);
            // Each sheet travels once even if ten sequences refer to it.
            return Results.Ok(new { plan = vPlan is null ? null : vPlan with
                { Story = "", Jobs = vPlan.Jobs.Select(aJob => aJob with { Images = aJob.Images.Select(aImage => aImage with { Png = [] }).ToList() }).ToList() } });
        });
        vFilm.MapGet("{runId:guid}/progress", (Guid runId, ClaimsPrincipal aUser, FilmPlanner aPlanner) =>
            UserId(aUser) is { } vId ? Results.Ok(new { message = aPlanner.Progress(FilmPlanner.Key(vId, runId)) }) : Results.Unauthorized());
        return aApp;
    }

    private static async Task<IResult> SaveSettingsAsync(FilmSettings aSettings, FilmPlanner aPlanner, CancellationToken aStop)
    {
        try
        {
            await aPlanner.SaveSettingsAsync(aSettings, aStop);
            return Results.Ok(aSettings);
        }
        catch (InvalidDataException vError)
        {
            return Results.BadRequest(new { message = vError.Message });
        }
    }

    private static async Task<IResult> MakeAsync(FilmMakeRequest aRequest, ClaimsPrincipal aUser, CartoonMaker aMaker, CancellationToken aCancellationToken)
    {
        if (UserId(aUser) is not { } vUserId)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aMaker.MakeAsync(aRequest ?? new FilmMakeRequest(), vUserId, aCancellationToken));
        }
        catch (ArgumentException vWrong)
        {
            return Results.Ok(new CartoonAnswer(null, vWrong.Message));
        }
    }

    private static async Task<IResult> PlanAsync(FilmMakeRequest aRequest, ClaimsPrincipal aUser, CartoonMaker aMaker, CancellationToken aCancellationToken)
    {
        if (UserId(aUser) is not { } vUserId)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aMaker.PlanAsync(aRequest ?? new FilmMakeRequest(), vUserId, aCancellationToken));
        }
        catch (ArgumentException vWrong)
        {
            return Results.BadRequest(new { error = vWrong.Message });
        }
    }

    private static async Task<IResult> ListAsync(ClaimsPrincipal aUser, CartoonMaker aMaker, CancellationToken aCancellationToken)
        => UserId(aUser) is { } vUserId ? Results.Ok(await aMaker.ListAsync(vUserId, aCancellationToken)) : Results.Unauthorized();

    private static async Task<IResult> AgainAsync(Guid reelId, int number, FilmAgainRequest aRequest, ClaimsPrincipal aUser, CartoonMaker aMaker, CancellationToken aCancellationToken)
    {
        if (UserId(aUser) is not { } vUserId)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aMaker.AgainAsync(reelId, number, aRequest?.Wrong, vUserId, aCancellationToken, aRequest?.Rented == true, aRequest?.TechieRag == true, aRequest?.MadeOn));
        }
        catch (ArgumentException vWrong)
        {
            return Results.Ok(new CartoonAnswer(null, vWrong.Message));
        }
    }

    private static async Task<IResult> AddFilmAsync(CartoonFilmRequest aRequest, ClaimsPrincipal aUser, FinishedFilms aFilms, CancellationToken aCancellationToken)
    {
        if (UserId(aUser) is not { } vUserId)
        {
            return Results.Unauthorized();
        }

        // Only a name inside the waiting folder is opened, never a path.
        var vHeld = Path.Combine(CartoonFilmRequest.Folder, Path.GetFileName(aRequest?.HeldFile ?? string.Empty));
        if (!File.Exists(vHeld))
        {
            return Results.Ok(new CartoonAnswer(null, "The video did not arrive. Pick it again."));
        }

        await using var vFile = new FileStream(vHeld, FileMode.Open, FileAccess.Read, FileShare.Read);
        var (_, vReel, vMessage) = await aFilms.AddAsync(aRequest!.Title, aRequest.FileName ?? string.Empty, vFile, vUserId, aCancellationToken);
        return Results.Ok(new CartoonAnswer(vReel, vMessage));
    }

    private static string? UserId(ClaimsPrincipal aUser) => aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? aUser.FindFirst("sub")?.Value;
}
