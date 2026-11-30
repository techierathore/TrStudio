using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudioUI.Navigation;

namespace TrStudioUI.Pages.Avatar;

/// <summary>
/// Pure rules behind Avatar studio's render-tier switch and model list (REQ-UI-143, REQ-UI-159). The model list
/// shows only models that are connected (the catalog the studio reads already leaves out the rest)
/// and that belong to the chosen choice, Local or Paid (REQ-UI-159). The rule itself is the shared <see cref="TierModels"/>. No I/O, so it is unit tested directly.
/// </summary>
public static class AvatarModelFilter
{
    /// <summary>
    /// Whether a model can make an Avatar studio clip: a lip-sync (talking head) model, or a Venice
    /// video model that animates the character's picture (image to video, or reference to video).
    /// </summary>
    /// <param name="aModel">The catalog row.</param>
    public static bool IsAvatarModel(CatalogModelResponse aModel)
        => aModel.Task == GenerationTaskType.LipSync
           || (aModel.ProviderKind == ProviderKind.Venice && aModel.Task is GenerationTaskType.ImageToVideo or GenerationTaskType.TextToVideo);

    /// <summary>The connected Avatar models of one choice (Local or Paid), by name.</summary>
    /// <param name="aModels">The catalog the studio read (connected models only).</param>
    /// <param name="aChoice">"Local" or "Paid", as chosen on the switch.</param>
    public static IReadOnlyList<CatalogModelResponse> ModelsFor(IEnumerable<CatalogModelResponse> aModels, string aChoice)
        => TierModels.ForChoice(aModels.Where(aModel => aModel.IsEnabled && IsAvatarModel(aModel)), aChoice)
            .OrderBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>The preview shape class for an aspect choice.</summary>
    /// <param name="aAspect">9:16, 16:9 or 1:1.</param>
    public static string PreviewClass(string aAspect) => aAspect switch
    {
        "16:9" => "is-landscape",
        "1:1" => "is-square",
        _ => "is-portrait",
    };
}
