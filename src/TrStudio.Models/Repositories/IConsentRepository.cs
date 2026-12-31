using TrStudio.Models.Entities;
using TrStudio.Models.Enums;

namespace TrStudio.Models.Repositories;

/// <summary>
/// Data access for the shared face/voice consent evidence (SAFE-03 / BRD-62). Every read/write is
/// owner-scoped by the AppManager user id (BRD-81); rows form part of the SAFE-06 audit trail.
/// </summary>
public interface IConsentRepository
{
    /// <summary>
    /// Appends a consent-evidence row.
    /// </summary>
    /// <param name="aEvidence">The evidence to persist.</param>
    /// <param name="aCancellationToken">Token to cancel the operation.</param>
    /// <returns>A task completing when the row is written.</returns>
    Task InsertAsync(ConsentEvidence aEvidence, CancellationToken aCancellationToken = default);

    /// <summary>
    /// Determines whether GRANTED consent evidence exists for a subject + modality owned by the user.
    /// </summary>
    /// <param name="aUserId">The owning AppManager user id (owner filter, BRD-81).</param>
    /// <param name="aSubjectReference">The subject reference to check.</param>
    /// <param name="aModality">The modality (face or voice) the consent must cover.</param>
    /// <param name="aCancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when at least one granted-consent row exists; otherwise <c>false</c>.</returns>
    Task<bool> HasGrantedConsentAsync(string aUserId, string aSubjectReference, ConsentModality aModality, CancellationToken aCancellationToken = default);

    /// <summary>The latest record (granted or withdrawn) for a subject and modality, or null when there is none.</summary>
    /// <param name="aUserId">Owning user.</param>
    /// <param name="aSubjectReference">The subject.</param>
    /// <param name="aModality">Face or voice.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>Whether it grants, and when it was recorded; or null.</returns>
    Task<(bool Granted, DateTime CreatedUtc)?> LatestAsync(string aUserId, string aSubjectReference, ConsentModality aModality, CancellationToken aCancellationToken = default);

    /// <summary>When a consent for a subject and modality was last taken back, whatever was recorded after it; null when it never was.</summary>
    /// <param name="aUserId">Owning user.</param>
    /// <param name="aSubjectReference">The subject.</param>
    /// <param name="aModality">Face or voice.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The moment, or null.</returns>
    Task<DateTime?> LatestWithdrawalAsync(string aUserId, string aSubjectReference, ConsentModality aModality, CancellationToken aCancellationToken = default);

    /// <summary>When a voice consent of a character was last taken back in this table, for whichever recording, now or before.</summary>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCharacterSubject">The character's own subject ("character:{id}").</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The moment, or null when none was.</returns>
    Task<DateTime?> LatestWithdrawalForAnyRecordingAsync(string aUserId, string aCharacterSubject, CancellationToken aCancellationToken = default);
}
