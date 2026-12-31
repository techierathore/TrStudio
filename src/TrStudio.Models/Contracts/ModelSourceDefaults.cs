using TrStudio.Models.Enums;

namespace TrStudio.Models.Contracts;

/// <summary>
/// The addresses Model Sources fills in when a type is picked (REQ-UI-198, BRD-332), answered by
/// <c>GET /api/v1/admin/sources/defaults</c> from the app's settings. A Custom URL has none.
/// </summary>
public class ModelSourceDefaults
{
    /// <summary>The address of Hugging Face.</summary>
    public string HuggingFace { get; set; } = string.Empty;

    /// <summary>The address of Civitai.</summary>
    public string Civitai { get; set; } = string.Empty;

    /// <summary>The address a type starts with; empty for a Custom URL.</summary>
    /// <param name="aKind">The source type.</param>
    /// <returns>The address.</returns>
    public string For(ModelSourceKind aKind) => aKind switch
    {
        ModelSourceKind.HuggingFace => HuggingFace,
        ModelSourceKind.Civitai => Civitai,
        _ => string.Empty
    };

    /// <summary>
    /// The address after another type is picked: an empty box, or one still holding a default, takes the new type's
    /// address; an address the user typed is kept.
    /// </summary>
    /// <param name="aCurrent">What the address box holds now.</param>
    /// <param name="aKind">The type just picked.</param>
    /// <returns>What the box should hold.</returns>
    public string AddressAfterPick(string? aCurrent, ModelSourceKind aKind)
    {
        var vCurrent = (aCurrent ?? string.Empty).Trim().TrimEnd('/');
        var vIsOurs = vCurrent.Length == 0
            || string.Equals(vCurrent, HuggingFace.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
            || string.Equals(vCurrent, Civitai.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
        return vIsOurs ? For(aKind) : aCurrent!;
    }
}
