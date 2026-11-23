using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Registry;

/// <summary>
/// Default <see cref="IModelCatalogService"/>: joins the registry with the provider-key store
/// so a disabled provider hides its models from the creator-facing list (REQ-FN-007), while
/// providers with no stored key (local execution) stay visible.
/// </summary>
public class ModelCatalogService : IModelCatalogService
{
    private readonly IRegistryRepository objRegistryRepository;
    private readonly IProviderKeyRepository objProviderKeyRepository;
    private readonly IProviderConnectionService? objConnections;

    /// <summary>
    /// Initialises the catalog service.
    /// </summary>
    /// <param name="aRegistryRepository">The model registry data access.</param>
    /// <param name="aProviderKeyRepository">The provider key metadata data access.</param>
    /// <param name="aConnections">The one definition of "connected" and "test row"; when absent only the old disabled-provider rule applies.</param>
    public ModelCatalogService(
        IRegistryRepository aRegistryRepository,
        IProviderKeyRepository aProviderKeyRepository,
        IProviderConnectionService? aConnections = null)
    {
        objConnections = aConnections;
        objRegistryRepository = aRegistryRepository;
        objProviderKeyRepository = aProviderKeyRepository;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RegistryModel>> ListVisibleAsync(CancellationToken aCancellationToken = default)
    {
        var vModels = await objRegistryRepository.ListAsync(true, aCancellationToken).ConfigureAwait(false);
        var vDisabledProviders = await GetDisabledProvidersAsync(aCancellationToken).ConfigureAwait(false);
        var vSnapshot = objConnections is null ? null : await objConnections.SnapshotAsync(aCancellationToken).ConfigureAwait(false);
        // REQ-FN-074: a text-chat LLM row is served synchronously by PromptChatService and is never a
        // generation model — keep it out of the generation studios' picker so no studio can pick it.
        return vModels
            .Where(aModel => aModel.Task != GenerationTaskType.TextChat)
            // BRD-211: only the models the user added; a catalogue row the app ships waits to be ticked.
            .Where(aModel => aModel.AddedByUser)
            .Where(aModel => !vDisabledProviders.Contains(aModel.ProviderKind.ToString()))
            // REQ-UI-115/116: no test rows, and a model whose provider is not connected is left out, so no studio can pick it.
            .Where(aModel => vSnapshot is null || (!vSnapshot.IsHidden(aModel) && vSnapshot.IsConnected(aModel)))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<RegistryModel?> GetVisibleAsync(string aModelId, CancellationToken aCancellationToken = default)
    {
        var vModel = await objRegistryRepository.GetAsync(aModelId, aCancellationToken).ConfigureAwait(false);
        if (vModel is null || !vModel.IsEnabled)
        {
            return null;
        }

        var vDisabledProviders = await GetDisabledProvidersAsync(aCancellationToken).ConfigureAwait(false);
        if (vDisabledProviders.Contains(vModel.ProviderKind.ToString()))
        {
            return null;
        }

        // A test row is hidden in the shipped app. A not-connected model is still returned here: the tier
        // routers say "not configured" in their own words; the job submit path refuses it (REQ-UI-116).
        if (objConnections is not null)
        {
            var vSnapshot = await objConnections.SnapshotAsync(aCancellationToken).ConfigureAwait(false);
            if (vSnapshot.IsHidden(vModel))
            {
                return null;
            }
        }

        return vModel;
    }

    /// <inheritdoc />
    public async Task<string?> GetNotConnectedReasonAsync(string aModelId, CancellationToken aCancellationToken = default)
    {
        if (objConnections is null)
        {
            return null;
        }

        var vModel = await objRegistryRepository.GetAsync(aModelId, aCancellationToken).ConfigureAwait(false);
        if (vModel is null)
        {
            return null;
        }

        var vSnapshot = await objConnections.SnapshotAsync(aCancellationToken).ConfigureAwait(false);
        return vSnapshot.IsHidden(vModel) ? null : vSnapshot.NotConnectedReason(vModel);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RegistryModel>> ListKnownAsync(CancellationToken aCancellationToken = default)
    {
        var vModels = await objRegistryRepository.ListAsync(true, aCancellationToken).ConfigureAwait(false);
        var vSnapshot = objConnections is null ? null : await objConnections.SnapshotAsync(aCancellationToken).ConfigureAwait(false);
        return vModels
            .Where(aModel => aModel.Task != GenerationTaskType.TextChat)
            .Where(aModel => vSnapshot is null || !vSnapshot.IsHidden(aModel))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RegistryModel>> ListForAdminAsync(CancellationToken aCancellationToken = default)
    {
        var vModels = await objRegistryRepository.ListAsync(false, aCancellationToken).ConfigureAwait(false);
        if (objConnections is null)
        {
            return vModels.Where(aModel => aModel.AddedByUser).ToList();
        }

        var vSnapshot = await objConnections.SnapshotAsync(aCancellationToken).ConfigureAwait(false);
        // BRD-211: the user's own list only; catalogue rows are offered on the provider's screen instead.
        var vShown = vModels.Where(aModel => aModel.AddedByUser && !vSnapshot.IsHidden(aModel)).ToList();
        foreach (var vModel in vShown)
        {
            vModel.NotConnectedReason = vSnapshot.NotConnectedReason(vModel);
            vModel.IsConnected = vModel.NotConnectedReason is null;
        }

        return vShown;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RegistryModel>> ListTextChatAsync(CancellationToken aCancellationToken = default)
    {
        var vModels = await objRegistryRepository.ListAsync(true, aCancellationToken).ConfigureAwait(false);
        var vSnapshot = objConnections is null ? null : await objConnections.SnapshotAsync(aCancellationToken).ConfigureAwait(false);
        var vChat = vModels.Where(aModel => aModel.Task == GenerationTaskType.TextChat && aModel.AddedByUser).ToList();
        if (vSnapshot is not null)
        {
            // Prompt Studio's picker lists every enabled text row, but says which cannot answer yet.
            foreach (var vModel in vChat)
            {
                vModel.NotConnectedReason = vSnapshot.NotConnectedReason(vModel);
                vModel.IsConnected = vModel.NotConnectedReason is null;
            }
        }

        return vChat;
    }

    private async Task<HashSet<string>> GetDisabledProvidersAsync(CancellationToken aCancellationToken)
    {
        var vKeys = await objProviderKeyRepository.ListAsync(aCancellationToken).ConfigureAwait(false);
        return vKeys.Where(aKey => !aKey.IsEnabled)
            .Select(aKey => aKey.ProviderName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
