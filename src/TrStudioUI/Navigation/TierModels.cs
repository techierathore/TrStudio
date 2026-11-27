using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudioUI.Navigation;

/// <summary>
/// REQ-UI-143: the one rule that ties a quality tier (Fast / High / Premium) to the models the Model
/// drop-down offers. Venice rows are all stored as Premium in the registry, but their price (cents
/// for a short clip) sits between the local Fast tier and HeyGen's studio price, so they are listed
/// under High, the same as Avatar studio. No I/O, so it is unit tested directly.
/// </summary>
public static class TierModels
{
    /// <summary>The tiers in the order the switch shows them.</summary>
    public static readonly GenerationTier[] Tiers = { GenerationTier.Fast, GenerationTier.High, GenerationTier.Premium };

    /// <summary>The tier a model is listed under (Venice rows under High).</summary>
    /// <param name="aModel">The catalog row.</param>
    public static GenerationTier TierOf(CatalogModelResponse aModel)
        => aModel.ProviderKind == ProviderKind.Venice ? GenerationTier.High : aModel.Tier;

    /// <summary>The models of one tier, in the order given.</summary>
    /// <param name="aModels">The connected models that fit the studio's mode.</param>
    /// <param name="aTier">The tier chosen on the switch.</param>
    public static IReadOnlyList<CatalogModelResponse> ForTier(IEnumerable<CatalogModelResponse> aModels, GenerationTier aTier)
        => aModels.Where(aModel => TierOf(aModel) == aTier).ToList();

    /// <summary>
    /// Keeps the chosen tier when it has a model; otherwise the first tier (Fast, High, Premium) that
    /// has one, so a creator with only Venice connected opens on High and sees a model. With no model
    /// at all the choice is kept.
    /// </summary>
    /// <param name="aChosen">The tier now chosen.</param>
    /// <param name="aModels">The connected models that fit the studio's mode.</param>
    public static GenerationTier DefaultTier(GenerationTier aChosen, IReadOnlyCollection<CatalogModelResponse> aModels)
    {
        if (aModels.Any(aModel => TierOf(aModel) == aChosen))
        {
            return aChosen;
        }

        return Tiers.Cast<GenerationTier?>().FirstOrDefault(aTier => aModels.Any(aModel => TierOf(aModel) == aTier)) ?? aChosen;
    }

    /// <summary>The one line shown for the chosen tier.</summary>
    /// <param name="aTier">The tier.</param>
    public static string Detail(GenerationTier aTier) => aTier switch
    {
        GenerationTier.Fast => "Runs on this Mac. Free, a little slower.",
        GenerationTier.High => "Cloud GPU or Venice. Pay per clip.",
        _ => "Paid online studio (HeyGen). Pay per clip.",
    };

    /// <summary>A short tooltip for a tier button.</summary>
    /// <param name="aTier">The tier.</param>
    public static string Tooltip(GenerationTier aTier) => aTier switch
    {
        GenerationTier.Fast => "Fast: on this Mac",
        GenerationTier.High => "High: cloud GPU or Venice",
        _ => "Premium: HeyGen",
    };
}
