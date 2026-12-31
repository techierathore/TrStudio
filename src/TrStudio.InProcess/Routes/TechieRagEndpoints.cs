using System.Security.Claims;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// TechieRag in the app (BRD-363 to BRD-372): the two models on Model Library with Get, a picture, a shot, where a job
/// stands, and Cancel. Everything runs in this program on this Mac.
/// </summary>
public static class TechieRagEndpoints
{
    /// <summary>Maps the routes.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The same table for chaining.</returns>
    public static WebApplication MapTechieRagEndpoints(this WebApplication aApp)
    {
        var vGroup = aApp.MapGroup(ApiRoutes.TechieRag).RequireAuthorization().WithTags("TechieRag");
        vGroup.MapGet("models", (ITechieRagMedia aMedia) => Results.Ok(new[] { TechieRagModel.Picture, TechieRagModel.TalkingShot }.Select(aModel => Model(aMedia, aModel)).ToArray()))
            .WithName("TechieRagModels");
        vGroup.MapPost("models/{aModel}/get", (string aModel, ITechieRagMedia aMedia) =>
        {
            if (Parse(aModel) is not { } vModel)
            {
                return Results.NotFound();
            }

            aMedia.StartFetch(vModel);
            return Results.Ok(Model(aMedia, vModel));
        }).WithName("TechieRagGet");
        vGroup.MapPost("models/{aModel}/cancel", (string aModel, ITechieRagMedia aMedia) =>
        {
            if (Parse(aModel) is not { } vModel)
            {
                return Results.NotFound();
            }

            if (aMedia.LastFetch(vModel) is { } vFetch)
            {
                aMedia.Cancel(vFetch.JobId);
            }

            return Results.Ok(Model(aMedia, vModel));
        }).WithName("TechieRagCancelGet");
        vGroup.MapPost("picture", async (TechieRagPictureRequest aRequest, ClaimsPrincipal aUser, TechieRagStudio aStudio) =>
            User(aUser) is { } vUser ? Results.Ok(await aStudio.StartPictureAsync(aRequest ?? new TechieRagPictureRequest(), vUser)) : Results.Unauthorized())
            .WithName("TechieRagPicture");
        vGroup.MapPost("shot", async (TechieRagShotRequest aRequest, ClaimsPrincipal aUser, TechieRagStudio aStudio) =>
            User(aUser) is { } vUser ? Results.Ok(await aStudio.StartShotAsync(aRequest ?? new TechieRagShotRequest(), vUser)) : Results.Unauthorized())
            .WithName("TechieRagShot");
        vGroup.MapPost("avatar", async (TechieRagAvatarRequest aRequest, ClaimsPrincipal aUser, TechieRagStudio aStudio) =>
            User(aUser) is { } vUser ? Results.Ok(await aStudio.StartAvatarAsync(aRequest?.CharacterId ?? Guid.Empty, aRequest?.Script ?? string.Empty, vUser)) : Results.Unauthorized())
            .WithName("TechieRagAvatar");
        vGroup.MapGet("jobs/{aJobId}", (string aJobId, ClaimsPrincipal aUser, TechieRagStudio aStudio) =>
            User(aUser) is { } vUser && aStudio.Get(aJobId, vUser) is { } vView ? Results.Ok(vView) : Results.NotFound())
            .WithName("TechieRagJob");
        vGroup.MapPost("jobs/{aJobId}/cancel", (string aJobId, ClaimsPrincipal aUser, TechieRagStudio aStudio) =>
            User(aUser) is { } vUser ? Results.Ok(new { cancelled = aStudio.Cancel(aJobId, vUser) }) : Results.Unauthorized())
            .WithName("TechieRagCancel");
        return aApp;
    }

    private static TechieRagModel? Parse(string aModel) => aModel switch
    {
        "picture" => TechieRagModel.Picture,
        "shot" => TechieRagModel.TalkingShot,
        _ => null,
    };

    private static TechieRagModelView Model(ITechieRagMedia aMedia, TechieRagModel aModel) => new()
    {
        Model = aModel == TechieRagModel.Picture ? "picture" : "shot",
        Name = aModel == TechieRagModel.Picture ? "Picture model · SD-Turbo" : "Talking-shot model · MiniMax H3",
        Folder = aMedia.ModelFolder(aModel),
        Fetch = aMedia.LastFetch(aModel) is { } vFetch ? TechieRagStudio.View(vFetch) : null,
        Ready = aMedia.CheckOnDisk(aModel) is null,
    };

    private static string? User(ClaimsPrincipal aUser) =>
        aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? aUser.FindFirst("sub")?.Value;
}
