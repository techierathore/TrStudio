using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// The list of ComfyUI servers (REQ-UI-192, BRD-314, ADR-054): list, add or edit, remove, make default and Test, all admin-scoped on
/// Hardware &amp; Setup; and <c>pick</c>, the short list (name, default, helper or not, never an address or key) every signed-in creator's
/// "ComfyUI server" pick reads (REQ-FN-165).
/// </summary>
public static class ComfyServerEndpoints
{
    /// <summary>Maps the routes.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The same table for chaining.</returns>
    public static WebApplication MapComfyServerEndpoints(this WebApplication aApp)
    {
        aApp.MapGet(ApiRoutes.ComfyServers + "/pick", PickAsync).RequireAuthorization().WithTags("ComfyServers").WithName("ComfyServerPick");
        var vGroup = aApp.MapGroup(ApiRoutes.ComfyServers).RequireAuthorization(SpineModule.AdminOnlyPolicy).WithTags("ComfyServers");
        vGroup.MapGet("", ListAsync).WithName("ListComfyServers");
        vGroup.MapPost("", SaveAsync).WithName("SaveComfyServer");
        vGroup.MapDelete("{aServerId:guid}", RemoveAsync).WithName("RemoveComfyServer");
        vGroup.MapPost("{aServerId:guid}/default", DefaultAsync).WithName("MakeComfyServerDefault");
        vGroup.MapPost("{aServerId:guid}/test", TestAsync).WithName("TestComfyServer");
        return aApp;
    }

    private static async Task<IResult> PickAsync(IComfyServerStore aStore, CancellationToken aCancellationToken)
        => Results.Ok((await aStore.ListAsync(aCancellationToken)).Where(aServer => !aServer.IsStopped).Select(aServer => new ComfyServerPick(aServer.ServerId, aServer.Name, aServer.IsDefault, aServer.HasHelper, aServer.RunPodPodId.Length > 0, !(Uri.TryCreate(aServer.Address, UriKind.Absolute, out var vAddress) && vAddress.IsLoopback),
            !HomeNetworkBlock.IsOwnMachine(aServer.Address) || (aServer.HasHelper && !HomeNetworkBlock.IsOwnMachine(aServer.HelperAddress)))));

    private static async Task<IResult> ListAsync(IComfyServerStore aStore, CancellationToken aCancellationToken)
        => Results.Ok(await aStore.ListAsync(aCancellationToken));

    private static async Task<IResult> SaveAsync(ComfyServerSaveRequest aRequest, IComfyServerStore aStore, ComfyUiOptions aOptions, CancellationToken aCancellationToken)
    {
        var vResult = await aStore.SaveAsync(aRequest ?? new ComfyServerSaveRequest(), aCancellationToken);
        if (vResult.Saved)
        {
            await aStore.LoadDefaultIntoAsync(aOptions, aCancellationToken);
        }

        return Results.Ok(vResult);
    }

    private static async Task<IResult> RemoveAsync(Guid aServerId, IComfyServerStore aStore, ComfyUiOptions aOptions, CancellationToken aCancellationToken)
    {
        var vMessage = await aStore.RemoveAsync(aServerId, aCancellationToken);
        if (vMessage.Length == 0)
        {
            var vDefault = await aStore.ResolveAsync(null, aCancellationToken);
            aOptions.BaseUrl = vDefault?.Address ?? string.Empty;
        }

        return Results.Ok(new { removed = vMessage.Length == 0, message = vMessage });
    }

    private static async Task<IResult> DefaultAsync(Guid aServerId, IComfyServerStore aStore, ComfyUiOptions aOptions, CancellationToken aCancellationToken)
    {
        if (!await aStore.MakeDefaultAsync(aServerId, aCancellationToken))
        {
            return Results.NotFound();
        }

        await aStore.LoadDefaultIntoAsync(aOptions, aCancellationToken);
        return Results.Ok(new { ok = true });
    }

    private static async Task<IResult> TestAsync(Guid aServerId, ComfyServerService aService, IComfyServerStore aStore, ComfyUiOptions aOptions, CancellationToken aCancellationToken)
    {
        var vResult = await aService.TestAsync(aServerId, aCancellationToken);
        // A test that answers may have made this server the default (REQ-UI-197).
        await aStore.LoadDefaultIntoAsync(aOptions, aCancellationToken);
        return vResult is null ? Results.NotFound() : Results.Ok(vResult);
    }
}
