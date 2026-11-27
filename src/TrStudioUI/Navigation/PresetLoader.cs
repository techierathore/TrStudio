using System.Net.Http.Json;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudioUI.Navigation;

/// <summary>Fetches the preset a studio was opened with (<c>?preset=</c>) and counts the use.</summary>
public static class PresetLoader
{
    /// <summary>Loads the preset the current address names, or null when none is named or it can't be read.</summary>
    /// <param name="aClient">The API client.</param>
    /// <param name="aUri">The current absolute URI.</param>
    public static async Task<PresetResponse?> LoadAsync(HttpClient aClient, string aUri)
    {
        var vId = StudioPresets.ReadPresetId(aUri);
        if (vId is null)
        {
            return null;
        }

        try
        {
            var vPreset = await aClient.GetFromJsonAsync<PresetResponse>($"{ApiRoutes.Presets}/{vId}");
            if (vPreset is not null)
            {
                // Counting the use is best effort; the preset still applies if it fails.
                _ = await aClient.PostAsync($"{ApiRoutes.Presets}/{vId}/use", null);
            }

            return vPreset;
        }
        catch
        {
            return null;
        }
    }
}
