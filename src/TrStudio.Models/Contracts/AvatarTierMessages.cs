using TrStudio.Models.Enums;

namespace TrStudio.Models.Contracts;

/// <summary>
/// REQ-FN-131, REQ-UI-159: the plain words a creator reads when a render has nothing connected (Local or Paid). No tier ever
/// hands back a stand-in clip; it says what to connect instead.
/// </summary>
public static class AvatarTierMessages
{
    /// <summary>Fast: the local lip-sync model does not run on a Mac.</summary>
    public const string Fast =
        "Local cannot render on this Mac, because the local lip-sync model does not run here yet. " +
        "Connect RunPod or HeyGen and choose Paid.";

    /// <summary>High: needs RunPod.</summary>
    public const string High =
        "This model needs RunPod, and RunPod is not connected. Open Registry and Providers, press Add provider and connect RunPod, " +
        "or choose another paid model.";

    /// <summary>Premium: needs HeyGen.</summary>
    public const string Premium =
        "This model needs HeyGen, and HeyGen is not connected. Open Registry and Providers, press Add provider and connect HeyGen " +
        "with your HeyGen key, then render again.";

    /// <summary>The message for a tier with nothing connected.</summary>
    /// <param name="aTier">The render tier.</param>
    /// <returns>The plain message naming what to connect.</returns>
    public static string NothingConnected(GenerationTier aTier) => aTier switch
    {
        GenerationTier.High => High,
        GenerationTier.Premium => Premium,
        _ => Fast
    };
}
