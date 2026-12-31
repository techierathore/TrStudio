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
        => aChoice == TechieRagChoice
            ? aModels.Where(aModel => aModel.Id == TechieRagModels.ShotId).ToList()
            : TierModels.ForChoice(aModels.Where(aModel => aModel.IsEnabled && IsAvatarModel(aModel)), aChoice)
            .OrderBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>BRD-368 (owner, 29 Dec 2026): the added choice on Avatar studio; Local and Paid stay as they are.</summary>
    public const string TechieRagChoice = "This Mac (TechieRag)";

    /// <summary>The choices Avatar studio offers, in order: Local, Paid, then This Mac (TechieRag).</summary>
    public static readonly string[] Choices = [.. TierModels.Choices, TechieRagChoice];

    /// <summary>The line under the choices for This Mac (TechieRag).</summary>
    public const string TechieRagDetail =
        "Made on this Mac by TechieRag from the character's kept picture and kept voice. A script longer than 15 seconds is made in parts of whole sentences and joined in order. About 15 minutes for each part.";

    /// <summary>The preview shape class for an aspect choice.</summary>
    /// <param name="aAspect">9:16, 16:9 or 1:1.</param>
    public static string PreviewClass(string aAspect) => aAspect switch
    {
        "16:9" => "is-landscape",
        "1:1" => "is-square",
        _ => "is-portrait",
    };
}
