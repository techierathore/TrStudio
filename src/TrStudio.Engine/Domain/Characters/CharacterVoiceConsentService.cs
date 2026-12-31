using System.Text.Json.Nodes;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Characters;

/// <summary>
/// Voice consent given on Character library's Voice sample card (fifth check of 31 Dec 2026, point 3): for exactly this character and this
/// recording, checked to be still the character's and the user's on every action. It records a voice consent only: no clone, no job, no face
/// consent. For an old sample of unknown origin the owner may instead say that TrStudio made it; that is never decided by itself.
/// </summary>
public sealed class CharacterVoiceConsentService(ICharacterRepository aCharacters, IAssetRepository aAssets, IConsentService aConsent, IConsentRepository aConsents)
{
    /// <summary>The card's state for the character's recording now.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The state.</returns>
    /// <exception cref="KeyNotFoundException">The character is not this user's.</exception>
    public async Task<VoiceConsentState> GetAsync(Guid aCharacterId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vCharacter = await aCharacters.GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false) ?? throw new KeyNotFoundException("That character was not found.");
        var vState = new VoiceConsentState { CharacterId = aCharacterId, RecordingId = vCharacter.VoiceSampleAssetId, Child = !vCharacter.IsAdult, Name = vCharacter.Name.Trim() };
        if (vCharacter.VoiceSampleAssetId is not { } vRecording || await aAssets.GetAsync(vRecording, aUserId, aCancellationToken).ConfigureAwait(false) is not { } vAsset)
        {
            return vState;
        }

        vState.Origin = !CharacterVoiceOrigin.IsRealVoice(vAsset) ? "made" : CharacterVoiceOrigin.UnknownOrigin(vAsset) ? "unknown" : "recording";
        var vLatest = await aConsents.LatestAsync(aUserId, TechieRagSafety.VoiceSubjectOf(aCharacterId, vRecording), ConsentModality.Voice, aCancellationToken).ConfigureAwait(false);
        vState.GivenUtc = vLatest is { Granted: true } vGiven ? vGiven.CreatedUtc : null;
        return vState;
    }

    /// <summary>Records the owner's word that this person agreed (or, for a child, the parent or guardian): voice consent for this recording only.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aRecordingId">The recording the card showed.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The state after.</returns>
    public Task<VoiceConsentState> GiveAsync(Guid aCharacterId, Guid aRecordingId, string aUserId, CancellationToken aCancellationToken = default)
        => RecordAsync(aCharacterId, aRecordingId, aUserId, true, aCancellationToken);

    /// <summary>Withdraws the voice consent for this recording.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aRecordingId">The recording the card showed.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The state after.</returns>
    public Task<VoiceConsentState> WithdrawAsync(Guid aCharacterId, Guid aRecordingId, string aUserId, CancellationToken aCancellationToken = default)
        => RecordAsync(aCharacterId, aRecordingId, aUserId, false, aCancellationToken);

    /// <summary>Marks an old sample of unknown origin as made by TrStudio, on the owner's word.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aRecordingId">The recording the card showed.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The state after.</returns>
    /// <exception cref="ArgumentException">The sample is a known recording, so it cannot be marked as made here.</exception>
    public async Task<VoiceConsentState> MarkMadeHereAsync(Guid aCharacterId, Guid aRecordingId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vState = await StillTheirsAsync(aCharacterId, aRecordingId, aUserId, aCancellationToken).ConfigureAwait(false);
        if (vState.Origin != "unknown")
        {
            throw new ArgumentException("Only an old voice sample of unknown origin can be marked as made by TrStudio.");
        }

        var vAsset = (await aAssets.GetAsync(aRecordingId, aUserId, aCancellationToken).ConfigureAwait(false))!;
        var vProvenance = (string.IsNullOrWhiteSpace(vAsset.ProvenanceJson) ? null : JsonNode.Parse(vAsset.ProvenanceJson) as JsonObject) ?? new JsonObject();
        vProvenance[CharacterVoiceOrigin.MadeHereField] = true;
        vProvenance["OwnerSaidUtc"] = DateTime.UtcNow;
        await aAssets.UpdateProvenanceAsync(aRecordingId, aUserId, vProvenance.ToJsonString(), aCancellationToken).ConfigureAwait(false);
        return await GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false);
    }

    private async Task<VoiceConsentState> RecordAsync(Guid aCharacterId, Guid aRecordingId, string aUserId, bool aGranted, CancellationToken aCancellationToken)
    {
        var vState = await StillTheirsAsync(aCharacterId, aRecordingId, aUserId, aCancellationToken).ConfigureAwait(false);
        await aConsent.RecordAsync(new ConsentRecordRequest
        {
            SubjectReference = TechieRagSafety.VoiceSubjectOf(aCharacterId, aRecordingId),
            Modality = ConsentModality.Voice,
            EvidenceType = aGranted ? (vState.Child ? "parent or guardian agreed, ticked on Character library" : "person agreed, ticked on Character library") : "withdrawn on Character library",
            EvidenceDetail = $"Voice sample of {vState.Name}",
            ConsentGranted = aGranted,
        }, aUserId, aCancellationToken).ConfigureAwait(false);
        return await GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>The state, once the recording is still this character's and this user's.</summary>
    /// <exception cref="InvalidOperationException">The character's recording has changed since the card was shown.</exception>
    private async Task<VoiceConsentState> StillTheirsAsync(Guid aCharacterId, Guid aRecordingId, string aUserId, CancellationToken aCancellationToken)
    {
        var vState = await GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false);
        return vState.RecordingId == aRecordingId && vState.Origin is not "none"
            ? vState
            : throw new InvalidOperationException("This character's voice sample has changed since the card was opened. Open the character again.");
    }
}
