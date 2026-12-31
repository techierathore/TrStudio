using TrStudio.Models.Contracts;

namespace TrStudio.Models.Services;

/// <summary>
/// Records and checks recorded-consent evidence for real-person voice cloning (FN-032 / SAFE-03 /
/// REQ-FN-058).
/// </summary>
public interface IVoiceConsentService
{
    /// <summary>
    /// Records consent evidence for a subject, owner-scoped.
    /// </summary>
    /// <param name="aRequest">The consent evidence to record.</param>
    /// <param name="aUserId">The owning AppManager user id (owner filter, BRD-81).</param>
    /// <param name="aCancellationToken">Token to cancel the operation.</param>
    /// <returns>The recorded-evidence result.</returns>
    Task<VoiceConsentResponse> RecordConsentAsync(VoiceConsentRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>
    /// Why a real person's clone may not be made: nobody or no recording named, a character nobody chose Adult or Under 18 for, or no consent in
    /// force for this person and this very recording.
    /// </summary>
    /// <param name="aRequest">The clone asked for.</param>
    /// <param name="aUserId">The owning AppManager user id.</param>
    /// <param name="aCancellationToken">Token to cancel the operation.</param>
    /// <returns>The plain refusal, or null when the consent is in force.</returns>
    Task<string?> CloneRefusalAsync(VoiceCloneRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);
}
