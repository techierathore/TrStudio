using Microsoft.Extensions.Configuration;

namespace TrStudio.Engine.Domain.Avatar;

/// <summary>
/// Configuration for the avatar pipeline (section <c>Avatar</c>, FN-037..040). No local lip-sync
/// model and no HeyGen key are configured by default, so every tier degrades gracefully with an
/// actionable message (REQ-FN-005 style). <see cref="SyntheticFallback"/> (dev-only, default false)
/// additionally emits a deterministic placeholder video asset so the chain can be exercised end to
/// end without a real model.
/// </summary>
public class AvatarOptions
{
    /// <summary>The HeyGen API key backing the Premium tier; EMPTY by default → "HeyGen not configured".</summary>
    public string HeyGenApiKey { get; set; } = string.Empty;

    /// <summary>Whether a local lip-sync model (MuseTalk/LatentSync/SadTalker/LivePortrait) is installed.</summary>
    public bool LocalLipSyncInstalled { get; set; }

    /// <summary>
    /// Kept so old settings still load. REQ-FN-131: it no longer does anything, because no tier may hand back a
    /// stand-in clip.
    /// </summary>
    public bool SyntheticFallback { get; set; }

    /// <summary>The HeyGen avatar to use; empty means the first one HeyGen lists (GET /v2/avatars).</summary>
    public string HeyGenAvatarId { get; set; } = string.Empty;

    /// <summary>The HeyGen voice to use; empty means the first one HeyGen lists (GET /v2/voices).</summary>
    public string HeyGenVoiceId { get; set; } = string.Empty;

    /// <summary>How long to wait between looks at a HeyGen video (tests make it short).</summary>
    public TimeSpan HeyGenPollInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>The longest a HeyGen video is followed before the render is called failed.</summary>
    public TimeSpan HeyGenMaxWait { get; set; } = TimeSpan.FromMinutes(20);

    /// <summary>Whether the Premium HeyGen tier has a usable API key.</summary>
    public bool HeyGenConfigured => !string.IsNullOrWhiteSpace(HeyGenApiKey);

    /// <summary>The actionable message surfaced when no local lip-sync model is installed.</summary>
    public const string LocalNotInstalledMessage = TrStudio.Models.Contracts.AvatarTierMessages.Fast;

    /// <summary>The actionable message surfaced when the HeyGen Premium tier has no API key.</summary>
    public const string HeyGenNotConfiguredMessage = TrStudio.Models.Contracts.AvatarTierMessages.Premium;

    /// <summary>
    /// Builds options from configuration, reading the <c>Avatar</c> section and the conventional
    /// the non-secret avatar settings key-by-key so the engine needs no configuration-binder package.
    /// </summary>
    /// <param name="aConfiguration">The application configuration.</param>
    /// <returns>The populated options instance.</returns>
    public static AvatarOptions FromConfiguration(IConfiguration aConfiguration)
    {
        var vOptions = new AvatarOptions
        {
            // Phase 3 (ADR-020): the HeyGen key comes from the local database (Registry & providers), never configuration.
            HeyGenApiKey = string.Empty
        };
        if (bool.TryParse(aConfiguration["Avatar:LocalLipSyncInstalled"], out var vLocal)) { vOptions.LocalLipSyncInstalled = vLocal; }
        if (bool.TryParse(aConfiguration["Avatar:SyntheticFallback"], out var vSynthetic)) { vOptions.SyntheticFallback = vSynthetic; }
        vOptions.HeyGenAvatarId = aConfiguration["Avatar:HeyGenAvatarId"] ?? string.Empty;
        vOptions.HeyGenVoiceId = aConfiguration["Avatar:HeyGenVoiceId"] ?? string.Empty;
        return vOptions;
    }
}
