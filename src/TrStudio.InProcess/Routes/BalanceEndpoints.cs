using System.Security.Claims;
using TrStudio.Engine.Domain.Cost;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.InProcess.Hosting;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// <c>GET /api/v1/balance?modelId=…</c> or <c>?provider=…</c> (owner brief of 30 Nov 2026, BRD-273 and BRD-274): the
/// provider's balance for the Registry tile and for every screen that shows a price before sending. A provider that
/// gives none answers "not given by the provider", never a zero.
/// </summary>
public static class BalanceEndpoints
{
    /// <summary>Maps the balance route.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The same table.</returns>
    public static WebApplication MapBalanceEndpoints(this WebApplication aApp)
    {
        aApp.MapGet(ApiRoutes.Balance, ReadAsync).WithTags("Balance").WithName("ProviderBalance");
        return aApp;
    }

    private static async Task<IResult> ReadAsync(ClaimsPrincipal aUser, IProviderBalanceReader aReader, IModelCatalogService aCatalog, CancellationToken aCancellationToken, [FromQuery(Name = "modelId")] string? aModelId = null, [FromQuery(Name = "provider")] string? aProvider = null)
    {
        if ((aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? aUser.FindFirst("sub")?.Value) is null)
        {
            return Results.Unauthorized();
        }

        if (!string.IsNullOrWhiteSpace(aModelId))
        {
            var vKnown = await aCatalog.ListKnownAsync(aCancellationToken);
            var vModel = vKnown.FirstOrDefault(aModel => string.Equals(aModel.Id, aModelId, StringComparison.OrdinalIgnoreCase));
            return vModel is null
                ? Results.Ok(ProviderBalanceResponse.NotGiven("Provider"))
                : Results.Ok(await aReader.ReadForModelAsync(vModel, false, aCancellationToken));
        }

        return Enum.TryParse<ProviderKind>(aProvider, true, out var vKind)
            ? Results.Ok(await aReader.ReadAsync(vKind, false, aCancellationToken))
            : Results.Ok(ProviderBalanceResponse.NotGiven(aProvider ?? "Provider"));
    }
}
