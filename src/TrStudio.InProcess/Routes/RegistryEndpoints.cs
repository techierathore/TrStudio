// Ported from src/TrStudioApi/Endpoints/RegistryEndpoints.cs (phase 3, ADR-015): the same routes, answered in process.
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

using Microsoft.Extensions.DependencyInjection;
using TrStudio.InProcess.Hosting;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// Endpoint mapping for the registry cluster: admin-scoped model/provider registry CRUD with
/// the declarative params-schema round-trip (<c>/api/v1/admin/registry</c>, REQ-FN-006),
/// admin-scoped provider key management over the encrypted key store
/// (<c>/api/v1/admin/providers</c>, REQ-FN-007 — keys are write-only, listings are masked),
/// and the creator-facing selectable-model list (<c>/api/v1/models</c>).
/// </summary>
/// <remarks>
/// OWNED BY: cluster A this wave (registry/providers). Other clusters map their endpoints in
/// their own file.
/// </remarks>
public static class RegistryEndpoints
{
    /// <summary>
    /// Maps the registry, provider-key and model-catalog endpoints onto the application pipeline.
    /// </summary>
    /// <param name="aApp">The web application to map endpoints onto.</param>
    /// <returns>The same application for chaining.</returns>
    public static WebApplication MapRegistryEndpoints(this WebApplication aApp)
    {
        // Creator-facing catalog: enabled models with their params schema; models of disabled
        // providers are hidden (REQ-FN-006/007). Authenticated via the fallback policy.
        aApp.MapGet(ApiRoutes.Models, ListModelsAsync).WithTags("Models").WithName("ListModels");

        // Prompt Studio picker: the registry's enabled text-chat LLM rows only (REQ-FN-074/UI-081).
        // Authenticated (creators, not admin) — same fallback policy as the generation catalog above.
        // The returned RegistryModel shape carries the endpoint/chat-model/vision flag but NEVER an API
        // key (there is no key field on the row — it lives in the encrypted key store keyed by row id).
        aApp.MapGet(ApiRoutes.TextChatModels, ListTextChatModelsAsync).WithTags("Models").WithName("ListTextChatModels");

        var vRegistry = aApp.MapGroup(ApiRoutes.Registry)
            .RequireAuthorization(SpineModule.AdminOnlyPolicy)
            .WithTags("AdminRegistry");

        vRegistry.MapGet("", ListRegistryAsync).WithName("ListRegistryModels");
        vRegistry.MapGet("{aModelId}", GetRegistryModelAsync).WithName("GetRegistryModel");
        vRegistry.MapPut("{aModelId}", UpsertRegistryModelAsync).WithName("UpsertRegistryModel");
        vRegistry.MapPost("{aModelId}/enable", (string aModelId, IRegistryRepository aRepository, CancellationToken aCt)
            => SetRegistryEnabledAsync(aModelId, true, aRepository, aCt)).WithName("EnableRegistryModel");
        vRegistry.MapPost("{aModelId}/disable", (string aModelId, IRegistryRepository aRepository, CancellationToken aCt)
            => SetRegistryEnabledAsync(aModelId, false, aRepository, aCt)).WithName("DisableRegistryModel");
        vRegistry.MapDelete("{aModelId}", DeleteRegistryModelAsync).WithName("DeleteRegistryModel");

        var vProviders = aApp.MapGroup(ApiRoutes.Providers)
            .RequireAuthorization(SpineModule.AdminOnlyPolicy)
            .WithTags("AdminProviders");

        vProviders.MapGet("keys", ListProviderKeysAsync).WithName("ListProviderKeys");
        vProviders.MapPut("keys", UpsertProviderKeyAsync).WithName("UpsertProviderKey");
        vProviders.MapPost("keys/{aProviderName}/enable", (string aProviderName, IProviderKeyRepository aRepository,
                TrStudio.Engine.Infrastructure.Security.DesktopProviderSettings aProviderSettings, CancellationToken aCt)
            => SetProviderKeyEnabledAsync(aProviderName, true, aRepository, aProviderSettings, aCt)).WithName("EnableProviderKey");
        vProviders.MapPost("keys/{aProviderName}/disable", (string aProviderName, IProviderKeyRepository aRepository,
                TrStudio.Engine.Infrastructure.Security.DesktopProviderSettings aProviderSettings, CancellationToken aCt)
            => SetProviderKeyEnabledAsync(aProviderName, false, aRepository, aProviderSettings, aCt)).WithName("DisableProviderKey");
        vProviders.MapDelete("keys/{aProviderName}", DeleteProviderKeyAsync).WithName("DeleteProviderKey");

        return aApp;
    }

    private const string NoKeyMessage = "This provider cannot be switched on until its key is saved.";

    private static async Task<IResult> ListModelsAsync(IModelCatalogService aCatalog, bool? all, CancellationToken aCancellationToken)
    {
        // Phase 2: creator-facing picker rows (provider kind, ability flags, allowed values) — the
        // provider's own model id never leaves the admin surface. ?all=true: also the models whose
        // provider is not connected, for naming past results (Gallery, Comparison), never for picking.
        var vModels = all == true
            ? await aCatalog.ListKnownAsync(aCancellationToken)
            : await aCatalog.ListVisibleAsync(aCancellationToken);
        return Results.Ok(vModels.Select(CatalogModelMapper.ToResponse).ToList());
    }

    private static async Task<IResult> ListTextChatModelsAsync(IModelCatalogService aCatalog, CancellationToken aCancellationToken)
    {
        var vModels = await aCatalog.ListTextChatAsync(aCancellationToken);
        return Results.Ok(vModels);
    }

    private static async Task<IResult> ListRegistryAsync(IModelCatalogService aCatalog, CancellationToken aCancellationToken)
    {
        // REQ-UI-115/116: no test rows; every row says whether its provider is connected.
        var vModels = await aCatalog.ListForAdminAsync(aCancellationToken);
        return Results.Ok(vModels);
    }

    private static async Task<IResult> GetRegistryModelAsync(string aModelId, IRegistryRepository aRepository, CancellationToken aCancellationToken)
    {
        var vModel = await aRepository.GetAsync(aModelId, aCancellationToken);
        return vModel is null ? Results.NotFound() : Results.Ok(vModel);
    }

    private static async Task<IResult> UpsertRegistryModelAsync(
        string aModelId,
        RegistryModelUpsertRequest aRequest,
        IRegistryRepository aRepository,
        CancellationToken aCancellationToken)
    {
        if (string.IsNullOrWhiteSpace(aRequest.Model.Id))
        {
            aRequest.Model.Id = aModelId;
        }

        if (!string.Equals(aRequest.Model.Id, aModelId, StringComparison.Ordinal))
        {
            return Results.BadRequest(new { error = "The route model id and body model id must match." });
        }

        await aRepository.UpsertAsync(aRequest.Model, aCancellationToken);
        var vStored = await aRepository.GetAsync(aModelId, aCancellationToken);
        return Results.Ok(vStored);
    }

    private static async Task<IResult> SetRegistryEnabledAsync(
        string aModelId,
        bool aIsEnabled,
        IRegistryRepository aRepository,
        CancellationToken aCancellationToken)
    {
        var vModel = await aRepository.GetAsync(aModelId, aCancellationToken);
        if (vModel is null)
        {
            return Results.NotFound();
        }

        await aRepository.SetEnabledAsync(aModelId, aIsEnabled, aCancellationToken);
        return Results.Ok(new { id = aModelId, isEnabled = aIsEnabled });
    }

    private static async Task<IResult> DeleteRegistryModelAsync(string aModelId, IRegistryRepository aRepository, CancellationToken aCancellationToken)
    {
        var vModel = await aRepository.GetAsync(aModelId, aCancellationToken);
        if (vModel is null)
        {
            return Results.NotFound();
        }

        await aRepository.DeleteAsync(aModelId, aCancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> ListProviderKeysAsync(IKeyStore aKeyStore, CancellationToken aCancellationToken)
    {
        var vKeys = await aKeyStore.ListMaskedAsync(aCancellationToken);
        return Results.Ok(vKeys);
    }

    private static async Task<IResult> UpsertProviderKeyAsync(
        ProviderKeyUpsertRequest aRequest,
        IKeyStore aKeyStore,
        IProviderKeyRepository aRepository,
        TrStudio.Engine.Infrastructure.Security.DesktopProviderSettings aProviderSettings,
        TrStudio.Engine.Infrastructure.Security.IKeyProtector aKeyProtector,
        CancellationToken aCancellationToken)
    {
        if (string.IsNullOrWhiteSpace(aRequest.ProviderName))
        {
            return Results.BadRequest(new { error = "ProviderName is required." });
        }

        var vBaseUrl = string.IsNullOrWhiteSpace(aRequest.BaseUrl) ? null : aRequest.BaseUrl.Trim();
        if (vBaseUrl is not null
            && (!Uri.TryCreate(vBaseUrl, UriKind.Absolute, out var vUri) || (vUri.Scheme != Uri.UriSchemeHttps && vUri.Scheme != Uri.UriSchemeHttp)))
        {
            return Results.BadRequest(new { error = "BaseUrl must be an absolute http(s) address." });
        }

        // The key may be left blank to change only the address or the enabled flag of a stored provider.
        var vExisting = await aRepository.GetInfoAsync(aRequest.ProviderName, aCancellationToken);
        if (string.IsNullOrWhiteSpace(aRequest.ApiKey) && vExisting is null)
        {
            return Results.BadRequest(new { error = "ApiKey is required the first time a provider is saved." });
        }

        // Write-only: the raw key goes into the AES-GCM key store and is never echoed back.
        if (!string.IsNullOrWhiteSpace(aRequest.ApiKey))
        {
            try
            {
                await aKeyStore.StoreAsync(aRequest.ProviderName, aRequest.ApiKey, aCancellationToken);
            }
            catch (Exception vException) when (vException is not OperationCanceledException and not ArgumentException)
            {
                // Owner run 16 Nov 2026: an unsigned Mac build is refused by the Keychain ("MissingEntitlement").
                // Say so plainly, naming the protection; the key itself is never echoed.
                return Results.Json(new
                {
                    error = $"The key was not saved: {aKeyProtector.Description} refused to protect it ({vException.Message}). "
                        + "On a Mac this happens when the app is not signed; a signed build keeps keys."
                }, statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        }

        // REQ-FN-118: a provider with no stored key cannot be switched on.
        if (!await aRepository.SetEnabledAsync(aRequest.ProviderName, aRequest.IsEnabled, aCancellationToken) && aRequest.IsEnabled)
        {
            return Results.Json(new { error = NoKeyMessage }, statusCode: StatusCodes.Status409Conflict);
        }

        if (vBaseUrl is not null || aRequest.BaseUrl is not null)
        {
            await aRepository.SetBaseUrlAsync(aRequest.ProviderName, vBaseUrl, aCancellationToken);
        }

        // Phase 3 (ADR-020): the RunPod endpoint id or closed-API vendor beside the key, then reload the
        // providers' settings so the saved key is used on the next call without a restart.
        if (aRequest.Account is not null)
        {
            await aProviderSettings.SaveAccountAsync(aRequest.ProviderName, aRequest.Account, aCancellationToken);
        }

        await aProviderSettings.RefreshAsync(aCancellationToken);

        var vMasked = (await aKeyStore.ListMaskedAsync(aCancellationToken))
            .FirstOrDefault(aInfo => aInfo.ProviderName == aRequest.ProviderName);
        return Results.Ok(vMasked);
    }

    private static async Task<IResult> SetProviderKeyEnabledAsync(
        string aProviderName,
        bool aIsEnabled,
        IProviderKeyRepository aRepository,
        TrStudio.Engine.Infrastructure.Security.DesktopProviderSettings aProviderSettings,
        CancellationToken aCancellationToken)
    {
        // REQ-FN-118: a provider with no stored key cannot be switched on (switching off is always allowed).
        if (aIsEnabled && string.IsNullOrEmpty(await aRepository.GetEncryptedAsync(aProviderName, aCancellationToken)))
        {
            return (await aRepository.GetInfoAsync(aProviderName, aCancellationToken)) is null
                ? Results.NotFound()
                : Results.Json(new { error = NoKeyMessage }, statusCode: StatusCodes.Status409Conflict);
        }

        var vUpdated = await aRepository.SetEnabledAsync(aProviderName, aIsEnabled, aCancellationToken);
        // A disabled key stops being used, an enabled one starts, on the next call (REQ-FN-098).
        await aProviderSettings.RefreshAsync(aCancellationToken);
        return vUpdated
            ? Results.Ok(new { providerName = aProviderName, isEnabled = aIsEnabled })
            : Results.NotFound();
    }

    private static async Task<IResult> DeleteProviderKeyAsync(
        string aProviderName,
        IKeyStore aKeyStore,
        TrStudio.Engine.Infrastructure.Security.DesktopProviderSettings aProviderSettings,
        CancellationToken aCancellationToken)
    {
        await aKeyStore.DeleteAsync(aProviderName, aCancellationToken);
        // A removed key is not used again: the providers' settings drop it now, not at the next start (REQ-FN-116).
        await aProviderSettings.RefreshAsync(aCancellationToken);
        return Results.NoContent();
    }
}
