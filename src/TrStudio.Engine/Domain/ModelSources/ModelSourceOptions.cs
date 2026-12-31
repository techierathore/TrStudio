using Microsoft.Extensions.Configuration;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>
/// The default addresses of the two known model sources (REQ-UI-198, BRD-332). The settings
/// <c>ModelSources:HuggingFaceBaseUrl</c> and <c>ModelSources:CivitaiBaseUrl</c> replace them.
/// </summary>
public class ModelSourceOptions
{
    /// <summary>Hugging Face's address when no setting names another.</summary>
    public const string DefaultHuggingFaceBaseUrl = "https://huggingface.co";

    /// <summary>Civitai's address when no setting names another.</summary>
    public const string DefaultCivitaiBaseUrl = "https://civitai.com";

    /// <summary>The address filled in for a Hugging Face source.</summary>
    public string HuggingFaceBaseUrl { get; set; } = DefaultHuggingFaceBaseUrl;

    /// <summary>The address filled in for a Civitai source.</summary>
    public string CivitaiBaseUrl { get; set; } = DefaultCivitaiBaseUrl;

    /// <summary>Builds the options from the <c>ModelSources</c> section; blank values keep the defaults.</summary>
    /// <param name="aConfiguration">The application configuration.</param>
    /// <returns>The options.</returns>
    public static ModelSourceOptions FromConfiguration(IConfiguration aConfiguration)
    {
        var vOptions = new ModelSourceOptions();
        if (aConfiguration["ModelSources:HuggingFaceBaseUrl"] is { } vHuggingFace && !string.IsNullOrWhiteSpace(vHuggingFace))
        {
            vOptions.HuggingFaceBaseUrl = vHuggingFace.Trim();
        }

        if (aConfiguration["ModelSources:CivitaiBaseUrl"] is { } vCivitai && !string.IsNullOrWhiteSpace(vCivitai))
        {
            vOptions.CivitaiBaseUrl = vCivitai.Trim();
        }

        return vOptions;
    }

    /// <summary>The addresses as the screen receives them.</summary>
    /// <returns>The defaults.</returns>
    public ModelSourceDefaults ToDefaults() => new() { HuggingFace = HuggingFaceBaseUrl, Civitai = CivitaiBaseUrl };
}
