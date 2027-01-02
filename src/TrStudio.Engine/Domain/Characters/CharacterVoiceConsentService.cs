using System.Text.Json.Nodes;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.Voice;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Characters;

/// <summary>
/// Voice consent given on Character library's Voice sample card (fifth check of 31 Dec 2026, point 3): for exactly this character and this
/// recording, checked to be still the character's and the user's on every action. It records a voice consent only: no clone, no job, no face
/// consent. For an old sample of unknown origin the owner may instead say that TrStudio made it; that is never decided by itself. Where the voice comes
/// from and whether a consent is in force is <see cref="CharacterVoiceRule"/>'s answer, the one the check before a film gets too. The words are
/// the parent's for a character the owner chose as under 18 and the person's for an adult; while nothing is chosen, no consent is taken.
/// </summary>
public sealed class CharacterVoiceConsentService(ICharacterRepository aCharacters, IAssetRepository aAssets, IConsentService aConsent, CharacterVoiceRule aRule, IDbConnectionFactory aConnections)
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
        var vState = new VoiceConsentState { CharacterId = aCharacterId, RecordingId = vCharacter.VoiceSampleAssetId, Age = vCharacter.AgeChoice, Name = vCharacter.Name.Trim() };
        var vStanding = await aRule.JudgeAsync(aUserId, vCharacter, aCancellationToken).ConfigureAwait(false);
        (vState.Origin, vState.GivenUtc, vState.GivenBeforeUtc) = (vStanding.Origin, vStanding.GivenUtc, vStanding.GivenBeforeUtc);
        return vState;
    }

    /// <summary>Records the owner's word that this person agreed (or, for a child, the parent or guardian): voice consent for this recording only.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aRecordingId">The recording the card showed.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The state after.</returns>
    /// <exception cref="ArgumentException">The owner has not chosen Adult or Under 18 yet, or the recording's file is missing or cannot be read.</exception>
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
        // The same turn as Voice studio's consents and clones, so a withdrawal here cannot fall between a clone's last check and the clone.
        using var vTurn = await VoiceConsentTurn.EnterAsync(aUserId, aCancellationToken).ConfigureAwait(false);
        var vState = await StillTheirsAsync(aCharacterId, aRecordingId, aUserId, aCancellationToken).ConfigureAwait(false);
        if (aGranted && vState.Age is CharacterAge.NotChosen)
        {
            throw new ArgumentException("Choose Adult or Under 18 for this character first.");
        }

        var vSubject = TechieRagSafety.VoiceSubjectOf(aCharacterId, aRecordingId);
        if (!aGranted)
        {
            await aConsent.RecordAsync(new ConsentRecordRequest
            {
                SubjectReference = vSubject, Modality = ConsentModality.Voice, EvidenceType = "withdrawn on Character library", EvidenceDetail = $"Voice sample of {vState.Name}", ConsentGranted = false,
            }, aUserId, aCancellationToken).ConfigureAwait(false);
            return await GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false);
        }

        // What the consent is for: without the recording's bytes there is nothing anybody could have agreed to.
        var vHash = await aAssets.GetAsync(aRecordingId, aUserId, aCancellationToken).ConfigureAwait(false) is { } vVoice && await CharacterVoiceBinding.HashAsync(vVoice, aCancellationToken).ConfigureAwait(false) is { } vBytes ? vBytes
            : throw new ArgumentException("The file of this voice sample is missing or cannot be read, so no consent was recorded. Add the recording again under Voice sample, then give the consent.");

        // The consent and the bytes it is for, together or not at all: a consent alone would later pass for one from before and take any bytes.
        await CharacterVoiceBinding.GrantAsync(aConnections, new ConsentEvidence
        {
            EvidenceId = Guid.NewGuid(), UserId = aUserId, SubjectReference = vSubject, Modality = ConsentModality.Voice,
            EvidenceType = vState.Age == CharacterAge.Under18 ? "parent or guardian agreed, ticked on Character library" : "person agreed, ticked on Character library",
            EvidenceDetail = $"Voice sample of {vState.Name}", ConsentGranted = true, CreatedUtc = DateTime.UtcNow,
        }, aRecordingId, vHash, aCancellationToken).ConfigureAwait(false);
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
