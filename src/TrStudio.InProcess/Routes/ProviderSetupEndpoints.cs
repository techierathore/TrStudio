using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Registry;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// Registry and Providers and the provider screen (owner run of 22 Nov 2026, point 3; BRD-204 to BRD-211).
/// Admin only. No route returns a key.
/// </summary>
public static class ProviderSetupEndpoints
{
    /// <summary>Maps the routes.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The route table.</returns>
    public static WebApplication MapProviderSetupEndpoints(this WebApplication aApp)
    {
        var vGroup = aApp.MapGroup(ApiRoutes.ProviderSetup)
            .RequireAuthorization(SpineModule.AdminOnlyPolicy)
            .WithTags("AdminProviderSetup");

        vGroup.MapGet("", async (ProviderSetupService aService, CancellationToken aCt) => Results.Ok(await aService.ListAsync(aCt)))
            .WithName("ListProviderSetup");
        vGroup.MapGet("{aKey}", async (string aKey, bool? aLive, ProviderSetupService aService, CancellationToken aCt) =>
                await aService.ModelsAsync(aKey, aLive ?? true, aCt) is { } vModels ? Results.Ok(vModels) : Results.NotFound())
            .WithName("GetProviderSetup");
        vGroup.MapPost("{aKey}/connect", async (string aKey, ProviderConnectRequest aRequest, ProviderSetupService aService, CancellationToken aCt) =>
                Results.Ok(await aService.ConnectAsync(aKey, aRequest, aCt)))
            .WithName("ConnectProvider");
        vGroup.MapPost("{aKey}/disconnect", async (string aKey, ProviderSetupService aService, CancellationToken aCt) =>
                await aService.DisconnectAsync(aKey, aCt) ? Results.NoContent() : Results.NotFound())
            .WithName("DisconnectProvider");
        vGroup.MapPost("{aKey}/models", async (string aKey, ProviderModelAddRequest aRequest, ProviderSetupService aService, CancellationToken aCt) =>
            {
                var (vModel, vProblem) = await aService.AddModelAsync(aKey, aRequest, aCt);
                return vModel is null ? Results.BadRequest(new { error = vProblem }) : Results.Ok(vModel);
            })
            .WithName("AddProviderModel");
        vGroup.MapDelete("{aKey}/models/{aRegistryId}", async (string aKey, string aRegistryId, ProviderSetupService aService, CancellationToken aCt) =>
                await aService.RemoveModelAsync(aRegistryId, aCt) ? Results.NoContent() : Results.NotFound())
            .WithName("RemoveProviderModel");

        var vText = aApp.MapGroup(ApiRoutes.ScriptTextModel)
            .RequireAuthorization(SpineModule.AdminOnlyPolicy)
            .WithTags("AdminProviderSetup");
        vText.MapGet("", async (ProviderSetupService aService, CancellationToken aCt) => Results.Ok(await aService.ScriptTextModelAsync(aCt)))
            .WithName("GetScriptTextModel");
        vText.MapPut("", async (ScriptTextModelRequest aRequest, ProviderSetupService aService, CancellationToken aCt) =>
                await aService.ChooseScriptTextModelAsync(aRequest.ModelId, aCt)
                    ? Results.Ok(await aService.ScriptTextModelAsync(aCt))
                    : Results.BadRequest(new { error = "Choose one of the text models of a connected provider." }))
            .WithName("ChooseScriptTextModel");

        return aApp;
    }
}
