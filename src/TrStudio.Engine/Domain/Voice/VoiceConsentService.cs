using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Voice;

/// <summary>
/// Default <see cref="IVoiceConsentService"/> (FN-032 / SAFE-03 / REQ-FN-058). Persists recorded
/// consent evidence for a real subject and answers whether granted evidence exists — the signal the
/// clone consent gate depends on. All access is owner-scoped (BRD-81).
/// </summary>
public class VoiceConsentService : IVoiceConsentService
{
    private readonly IVoiceConsentRepository objRepository;
    private readonly CharacterVoiceRule objRule;
    private readonly ICharacterRepository objCharacters;
    private readonly ILogger<VoiceConsentService> objLogger;

    /// <summary>
    /// Initialises the service.
    /// </summary>
    /// <param name="aRepository">Consent-evidence persistence.</param>
    /// <param name="aRule">The one voice rule, shared with Character library's card and the check before a film.</param>
    /// <param name="aCharacters">The user's characters: whose voice a recording can be.</param>
    /// <param name="aLogger">Structured logger (records subject refs, never the evidence payload).</param>
    public VoiceConsentService(IVoiceConsentRepository aRepository, CharacterVoiceRule aRule, ICharacterRepository aCharacters, ILogger<VoiceConsentService> aLogger)
    {
        objRepository = aRepository;
        objRule = aRule;
        objCharacters = aCharacters;
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public async Task<VoiceConsentResponse> RecordConsentAsync(VoiceConsentRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        using var vTurn = await VoiceConsentTurn.EnterAsync(aUserId, aCancellationToken).ConfigureAwait(false);
        var (vSubject, vEvidenceType, vRefusal) = await BindAsync(aRequest, aUserId, aCancellationToken).ConfigureAwait(false);
        if (vRefusal is not null)
        {
            return new VoiceConsentResponse { Recorded = false, Message = vRefusal };
        }

        var vEvidence = new VoiceConsentEvidence
        {
            EvidenceId = Guid.NewGuid(),
            UserId = aUserId,
            SubjectReference = vSubject,
            EvidenceType = vEvidenceType,
            EvidenceDetail = aRequest.EvidenceDetail ?? string.Empty,
            ConsentGranted = aRequest.ConsentGranted,
            CreatedUtc = DateTime.UtcNow
        };

        await objRepository.InsertAsync(vEvidence, aCancellationToken).ConfigureAwait(false);

        objLogger.LogInformation(
            "Recorded voice-clone consent evidence {EvidenceId} (granted={Granted}) for subject {Subject}",
            vEvidence.EvidenceId, vEvidence.ConsentGranted, vEvidence.SubjectReference);

        return new VoiceConsentResponse
        {
            EvidenceId = vEvidence.EvidenceId,
            SubjectReference = vEvidence.SubjectReference,
            Recorded = true,
            Message = !vEvidence.ConsentGranted && Bound(aRequest) ? "Consent withdrawn. The voice no longer speaks. What was recorded before stays as history."
                : !vEvidence.ConsentGranted ? "Refusal recorded — real-person cloning for this subject remains blocked (SAFE-03)."
                : Bound(aRequest) ? "Consent recorded for this person and this recording."
                : "Kept as history. It opens no clone: a name cannot say whose voice a recording is."
        };
    }

    /// <inheritdoc />
    public async Task<string?> CloneRefusalAsync(VoiceCloneRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (CharacterVoiceRule.CloneSubject(aRequest.CharacterId, aRequest.NotACharacter, aRequest.RecordingHash) is not { } vSubject)
        {
            return WhoseVoice;
        }

        var vPerson = aRequest.CharacterId is { } vId ? await objCharacters.GetAsync(vId, aUserId, aCancellationToken).ConfigureAwait(false) : null;
        return aRequest.CharacterId is not null && vPerson is null
            ? NotYours
            : await objRule.CloneRefusalAsync(aUserId, vPerson, vSubject, aCancellationToken).ConfigureAwait(false);
    }

    private const string WhoseVoice = "Choose whose voice this recording is, then give the consent. A file name cannot say it.";

    private const string NotYours = "This character is no longer in your Character library. Choose whose voice it is again.";

    private static bool Bound(VoiceConsentRequest aRequest) => aRequest.CharacterId is not null || aRequest.NotACharacter;

    /// <summary>
    /// What the record is bound to, and the words that were agreed to. A consent for a character needs the owner's choice first and the words that
    /// belong to it; a plain name is kept as history only, and may not look like a bound one.
    /// </summary>
    private async Task<(string Subject, string EvidenceType, string? Refusal)> BindAsync(VoiceConsentRequest aRequest, string aUserId, CancellationToken aCancellationToken)
    {
        if (!Bound(aRequest))
        {
            var vName = aRequest.SubjectReference?.Trim() ?? string.Empty;
            return (vName, string.IsNullOrWhiteSpace(aRequest.EvidenceType) ? "unspecified" : aRequest.EvidenceType.Trim(),
                vName.Length == 0 || CharacterVoiceRule.IsReserved(vName) ? WhoseVoice : null);
        }

        if (CharacterVoiceRule.CloneSubject(aRequest.CharacterId, aRequest.NotACharacter, aRequest.RecordingHash) is not { } vSubject)
        {
            return (string.Empty, string.Empty, WhoseVoice);
        }

        var vPerson = aRequest.CharacterId is { } vId ? await objCharacters.GetAsync(vId, aUserId, aCancellationToken).ConfigureAwait(false) : null;
        var vChild = vPerson?.AgeChoice == CharacterAge.Under18;
        // A consent can be taken back after its character was deleted, as long as this user gave it.
        var vRefusal = aRequest.CharacterId is not null && vPerson is null
                && (aRequest.ConsentGranted || await objRepository.LatestAsync(aUserId, vSubject, aCancellationToken).ConfigureAwait(false) is null) ? NotYours
            : !aRequest.ConsentGranted ? null
            : vPerson?.AgeChoice == CharacterAge.NotChosen ? CharacterVoiceRule.ChooseFirst(vPerson)
            : aRequest.ParentAgreed != vChild ? "The choice Adult or Under 18 has changed, so the words of the consent have too. Choose whose voice it is again and read them."
            : null;
        return (vSubject, !aRequest.ConsentGranted ? "withdrawn in Voice studio" : (vChild ? "parent or guardian agreed" : "person agreed") + ", ticked in Voice studio", vRefusal);
    }
}
