using TrStudio.Models.Contracts;

namespace TrStudioUI.Pages.Avatar;

/// <summary>
/// Pure rules of the Avatar Studio Script tab (REQ-UI-152, REQ-UI-153): which of a finished job's files is
/// the clip to play, and what the plain message under Render says when there is none. Kept free of Razor
/// so it is unit-tested.
/// </summary>
public static class AvatarClipRules
{
    /// <summary>The message shown when a render finished but its job holds no video file.</summary>
    public const string NoClipMessage = "The render finished, but no video file was found for it. Open Gallery to see what was made.";

    /// <summary>Picks the video of a finished job (the newest when there are several).</summary>
    /// <param name="aAssets">The job's assets, as the job result route returns them; may be null.</param>
    /// <returns>The video asset, or null when the job made none.</returns>
    public static AssetResponse? PickVideo(IEnumerable<AssetResponse>? aAssets) =>
        aAssets?
            .Where(aAsset => string.Equals(aAsset.Kind, "video", StringComparison.OrdinalIgnoreCase) && aAsset.AssetId != Guid.Empty)
            .OrderByDescending(aAsset => aAsset.CreatedUtc)
            .FirstOrDefault();

    /// <summary>The success line shown only when a clip was really found.</summary>
    /// <param name="aModelName">The model that made the clip.</param>
    public static string RenderedMessage(string aModelName) => $"Talking-head clip rendered on {aModelName}.";
}
