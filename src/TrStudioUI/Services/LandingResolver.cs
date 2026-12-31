using System.Net.Http.Json;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;

namespace TrStudioUI.Services;

/// <summary>
/// Decides where a signed-in person lands (owner run 22 Nov 2026). Once at least one provider is
/// connected (a key is saved and switched on) an Owner opens the Creator studio and an Operator opens
/// Registry and providers; until then both open Hardware and setup. A Creator keeps the landing the
/// sign-in gave. The decision is made here in the screens, from the same key list the Registry
/// screen reads.
/// </summary>
public static class LandingResolver
{
    /// <summary>Where an Owner lands once a provider is connected.</summary>
    public const string CreatorStudioPath = "/avatar";

    /// <summary>Where an Operator lands once a provider is connected.</summary>
    public const string RegistryPath = "/admin/registry";

    /// <summary>Where an Owner or Operator lands while nothing is connected.</summary>
    public const string HardwarePath = "/admin/setup/hardware";

    /// <summary>
    /// Asks whether at least one provider is connected: a saved key that is switched on.
    /// A failed look counts as "not connected", so the person is never stranded.
    /// </summary>
    /// <param name="aClient">The API client the screens use.</param>
    /// <param name="aToken">The token of the sign-in that just happened, so the look does not depend on the saved session being ready yet; may be empty.</param>
    /// <returns>True when a provider is connected.</returns>
    public static async Task<bool> AnyProviderConnectedAsync(HttpClient aClient, string? aToken = null)
    {
        try
        {
            // The providers as Registry & Providers shows them (a text model's own key is not a provider).
            using var vRequest = new HttpRequestMessage(HttpMethod.Get, ApiRoutes.ProviderSetup);
            if (!string.IsNullOrWhiteSpace(aToken))
            {
                vRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", aToken);
            }

            using var vResponse = await aClient.SendAsync(vRequest);
            if (!vResponse.IsSuccessStatusCode)
            {
                return false;
            }

            var vProviders = await vResponse.Content.ReadFromJsonAsync<List<ProviderSummary>>();
            return vProviders?.Any(aProvider => aProvider.Connected) == true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Whether a TechieRag model is ready on this Mac, so pictures or talking shots are made here without ComfyUI or a key (Codex review of
    /// 30 Dec 2026, finding 8). A failed look counts as "not ready".
    /// </summary>
    /// <param name="aClient">The API client the screens use.</param>
    /// <returns>True when a TechieRag model is ready on disk.</returns>
    public static async Task<bool> TechieRagReadyAsync(HttpClient aClient)
    {
        try
        {
            var vModels = await aClient.GetFromJsonAsync<List<TechieRagModelView>>($"{ApiRoutes.TechieRag}/models");
            return vModels?.Any(aModel => aModel.Ready) == true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Whether nothing works on this Mac yet: no online key, no ComfyUI that answered and no TechieRag model ready.</summary>
    /// <param name="aProvider">An online provider is connected.</param>
    /// <param name="aComfy">A ComfyUI server answered.</param>
    /// <param name="aTechieRag">A TechieRag model is ready on disk.</param>
    /// <returns>True when the "Nothing is connected yet" line is to be shown.</returns>
    public static bool NothingWorks(bool aProvider, bool aComfy, bool aTechieRag) => !aProvider && !aComfy && !aTechieRag;

    /// <summary>
    /// Picks the landing path for a role.
    /// </summary>
    /// <param name="aClient">The API client the screens use (already signed in).</param>
    /// <param name="aRole">The signed-in role.</param>
    /// <param name="aSessionLanding">The landing the sign-in gave; kept for a Creator.</param>
    /// <param name="aToken">The token of the sign-in that just happened; may be empty.</param>
    /// <returns>The path to open.</returns>
    public static async Task<string> ResolveAsync(HttpClient aClient, UserRole aRole, string aSessionLanding, string? aToken = null)
    {
        if (aRole == UserRole.Creator)
        {
            return aSessionLanding;
        }

        if (await AnyProviderConnectedAsync(aClient, aToken))
        {
            return aRole == UserRole.Operator ? RegistryPath : CreatorStudioPath;
        }

        return HardwarePath;
    }
}
