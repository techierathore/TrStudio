using TrStudio.Models.Contracts;

namespace TrStudioUI.Navigation;

/// <summary>
/// REQ-UI-156: keeps the provider screen's model list steady while it is read twice — first from what is stored (at
/// once), then from the provider (in the background). Pure, so it can be unit-tested.
/// </summary>
public static class ProviderModelList
{
    /// <summary>
    /// Merges a freshly stored answer into the list already on screen: the stored rows win (they hold the ticks), and a
    /// model that only the provider's own list had stays listed, unticked, until the next refresh. A different provider
    /// is not merged.
    /// </summary>
    /// <param name="aShown">The list on screen now, or null.</param>
    /// <param name="aStored">The answer built from the stored rows.</param>
    /// <returns>The list to show.</returns>
    public static ProviderModelsResponse MergeStored(ProviderModelsResponse? aShown, ProviderModelsResponse aStored)
    {
        if (aShown is null || !string.Equals(aShown.Provider.Key, aStored.Provider.Key, StringComparison.OrdinalIgnoreCase))
        {
            return aStored;
        }

        var vKnown = aStored.Available.Select(aEntry => aEntry.ProviderModelId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var vList = aStored.Available.ToList();
        foreach (var vOld in aShown.Available.Where(aEntry => !vKnown.Contains(aEntry.ProviderModelId)))
        {
            vList.Add(new ProviderModelEntry
            {
                RegistryId = null,
                ProviderModelId = vOld.ProviderModelId,
                Name = vOld.Name,
                Task = vOld.Task,
                Makes = vOld.Makes,
                Added = false,
                ListedPriceUsd = vOld.ListedPriceUsd
            });
        }

        aStored.Available = vList
            .OrderByDescending(aEntry => aEntry.Added)
            .ThenBy(aEntry => aEntry.Makes, StringComparer.Ordinal)
            .ThenBy(aEntry => aEntry.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        aStored.ListProblem ??= aShown.ListProblem;
        return aStored;
    }

    /// <summary>The route of the stored-only answer for a provider (no call to the provider).</summary>
    /// <param name="aProviderRoute">The provider's route, such as <c>/api/v1/admin/provider-setup/venice</c>.</param>
    public static string StoredRoute(string aProviderRoute) => $"{aProviderRoute}?aLive=false";
}
