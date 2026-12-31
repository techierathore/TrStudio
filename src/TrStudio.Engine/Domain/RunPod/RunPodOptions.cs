using Microsoft.Extensions.Configuration;

namespace TrStudio.Engine.Domain.RunPod;

/// <summary>
/// Configuration for the RunPod serverless provider (section <c>RunPod</c>, REQ-FN-028/BRD-12).
/// The API key and endpoint id are EMPTY by default — with no key the provider and its ops
/// endpoints degrade gracefully to a "not configured" state rather than crashing.
/// <see cref="AutoIdleStop"/> is mutable at runtime via the admin toggle, so this options object
/// is registered as a shared singleton.
/// </summary>
public class RunPodOptions
{
    /// <summary>The RunPod API key (secret). Empty disables live RunPod execution.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>The RunPod serverless endpoint id jobs are submitted to.</summary>
    public string EndpointId { get; set; } = string.Empty;

    /// <summary>Base URL of the RunPod serverless REST API.</summary>
    public string BaseUrl { get; set; } = "https://api.runpod.ai/v2";

    /// <summary>
    /// RunPod's API address for computers (pods, the card list, the balance): the one saved with the key, else
    /// <see cref="DefaultApiAddress"/> (BRD-321, BRD-329).
    /// </summary>
    public string ApiAddress { get; set; } = string.Empty;

    /// <summary>RunPod's API address from the app's settings file (<c>RunPod:ApiAddress</c>), so nobody types it (BRD-329).</summary>
    public string DefaultApiAddress { get; set; } = string.Empty;

    /// <summary>The address of a port on a RunPod computer from the app's settings file (<c>RunPod:PortAddress</c>), with {pod} and {port} in it.</summary>
    public string DefaultPortAddress { get; set; } = string.Empty;

    /// <summary>The cards to try from the app's settings file (<c>RunPod:FallbackCards</c>, comma between), for a key that may not read RunPod's card list.</summary>
    public string DefaultCards { get; set; } = string.Empty;

    /// <summary>The ComfyUI image from the app's settings file (<c>RunPod:FallbackImage</c>), for a key that may not read RunPod's template list.</summary>
    public string DefaultImage { get; set; } = string.Empty;

    /// <summary>
    /// The one definition of "RunPod is connected" (BRD-329): a key is saved and RunPod accepted it. <see cref="ApiKey"/> is loaded only
    /// from a provider row that is switched on, and Connect switches it on only when RunPod accepts the key. No serverless endpoint id is
    /// needed.
    /// </summary>
    public bool IsConnected => !string.IsNullOrWhiteSpace(ApiKey);

    /// <summary>True when RunPod is connected and its API address is known, so a computer can be started (BRD-321).</summary>
    public bool ComputersConfigured => IsConnected && Uri.TryCreate(ApiAddress, UriKind.Absolute, out _);

    /// <summary>Whether the endpoint auto-scales to zero (idle-stop) after an idle job completes.</summary>
    public bool AutoIdleStop { get; set; } = true;

    /// <summary>Idle timeout in seconds before the endpoint scales to zero.</summary>
    public int IdleTimeoutSeconds { get; set; } = 5;

    /// <summary>
    /// Whether the serverless endpoint can be used: a key AND an endpoint id. Only serverless jobs and endpoint controls ask this;
    /// "is RunPod connected" is <see cref="IsConnected"/>.
    /// </summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(EndpointId);

    /// <summary>The actionable message surfaced whenever RunPod is used while not configured.</summary>
    public const string NotConfiguredMessage =
        "RunPod not configured — enter the RunPod API key and endpoint id on Registry & providers to enable serverless GPU (High tier).";

    /// <summary>
    /// Builds options from configuration, reading the <c>RunPod</c> section key-by-key so the
    /// engine needs no configuration-binder package; missing keys keep their defaults.
    /// </summary>
    /// <param name="aConfiguration">The application configuration.</param>
    /// <returns>The populated options instance.</returns>
    public static RunPodOptions FromConfiguration(IConfiguration aConfiguration)
    {
        var vOptions = new RunPodOptions();
        // Phase 3 (ADR-020): the key and endpoint id come from the local database (Registry & providers), never configuration.
        vOptions.BaseUrl = aConfiguration["RunPod:BaseUrl"] ?? vOptions.BaseUrl;
        // BRD-329: what no person can know comes from the app's settings file.
        vOptions.DefaultApiAddress = (aConfiguration["RunPod:ApiAddress"] ?? string.Empty).Trim().TrimEnd('/');
        vOptions.DefaultPortAddress = (aConfiguration["RunPod:PortAddress"] ?? string.Empty).Trim();
        vOptions.DefaultCards = (aConfiguration["RunPod:FallbackCards"] ?? string.Empty).Trim();
        vOptions.DefaultImage = (aConfiguration["RunPod:FallbackImage"] ?? string.Empty).Trim();
        vOptions.ApiAddress = vOptions.DefaultApiAddress;
        if (bool.TryParse(aConfiguration["RunPod:AutoIdleStop"], out var vAutoIdle)) { vOptions.AutoIdleStop = vAutoIdle; }
        if (int.TryParse(aConfiguration["RunPod:IdleTimeoutSeconds"], out var vIdle)) { vOptions.IdleTimeoutSeconds = vIdle; }
        return vOptions;
    }
}
