namespace TrStudio.Models.Contracts;

/// <summary>
/// What still uses a Gallery item, so the one confirmation can say so before it is deleted
/// (<c>GET /api/v1/assets/{id}/use</c>, REQ-FN-136).
/// </summary>
public class AssetUseResponse
{
    /// <summary>The names of the characters that show this item as their picture.</summary>
    public List<string> CharacterNames { get; set; } = new();

    /// <summary>How many saved comparisons show this item as a result.</summary>
    public int ComparisonCount { get; set; }
}
