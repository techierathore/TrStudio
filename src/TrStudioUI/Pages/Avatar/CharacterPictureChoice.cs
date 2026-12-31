using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudioUI.Pages.Avatar;

/// <summary>
/// Pure rules behind the picture model a creator picks for a character (REQ-UI-161, REQ-FN-137): which
/// connected models can make the picture, which one is chosen first, and the plain words around the
/// price. No I/O, so it is unit tested directly.
/// </summary>
public static class CharacterPictureChoice
{
    /// <summary>
    /// The connected models that can make a character's picture: enabled text-to-image rows on Venice
    /// (the service the picture routes price and send through), by name.
    /// </summary>
    /// <param name="aModels">The catalog (<c>GET /api/v1/models</c>).</param>
    public static IReadOnlyList<CatalogModelResponse> Listed(IEnumerable<CatalogModelResponse> aModels)
        => aModels
            .Where(aModel => aModel.IsEnabled && aModel.Task == GenerationTaskType.TextToImage
                && (aModel.ProviderKind == ProviderKind.Venice || aModel.Id == TechieRagModels.PictureId))
            .OrderBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// The model the choice starts on: the one used last while it is still listed, otherwise the first
    /// by name; null when nothing is listed.
    /// </summary>
    /// <param name="aListed">The models from <see cref="Listed"/>.</param>
    /// <param name="aLastUsedId">The model used last, or null.</param>
    public static string? StartOn(IReadOnlyList<CatalogModelResponse> aListed, string? aLastUsedId)
        => aListed.FirstOrDefault(aModel => string.Equals(aModel.Id, aLastUsedId, StringComparison.OrdinalIgnoreCase))?.Id
           // BRD-365 (owner, 29 Dec 2026): SD-Turbo is one more model; today's default stays the first.
           ?? aListed.FirstOrDefault(aModel => aModel.Id != TechieRagModels.PictureId)?.Id
           ?? aListed.FirstOrDefault()?.Id;

    /// <summary>The line in place of the price for SD-Turbo through TechieRag (BRD-365): made on this Mac, nothing paid.</summary>
    public const string TechieRagLine = "The picture is made by SD-Turbo on this Mac (TechieRag), and nothing is paid. Before it draws, TechieRag asks huggingface.co for the list of the model's files; the prompt and the picture stay on this Mac.";

    /// <summary>The line that tells the price of one picture before anything is sent.</summary>
    /// <param name="aModelName">The model's name.</param>
    /// <param name="aPriceUsd">The price of one picture in US dollars.</param>
    public static string PriceLine(string aModelName, decimal aPriceUsd)
        => $"The picture is made on {aModelName}. Price: about {aPriceUsd.ToString("C2", System.Globalization.CultureInfo.GetCultureInfo("en-US"))} for one picture.";

    /// <summary>The short line under the Bible's "Add a note" heading (REQ-FN-138).</summary>
    public const string NoteHelp =
        "Each note is one fact about this character (age, voice, habits). Script-assist sends the notes with your script. " +
        "Add a note for a new fact; edit a note to change one.";
}
