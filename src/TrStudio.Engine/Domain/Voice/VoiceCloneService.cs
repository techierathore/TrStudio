using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Voice;

/// <summary>
/// Default <see cref="IVoiceCloneService"/> (FN-032/BRD-23). Enforces the SAFE-03 consent gate:
/// cloning a REAL person is BLOCKED until a consent is in force for that person and that recording, while a
/// fully-synthetic clone proceeds ungated. The recording itself is read here, once, and the consent is checked against the SHA-256 of
/// those very bytes (BRD-382): a hash that was only claimed, a file name, or bytes that changed open nothing. The last check and the
/// clone are one step, so a withdrawal cannot fall between them. A permitted clone is registered (Dapper); it speaks from its kept
/// recording, and its consent is asked for again each time.
/// </summary>
public class VoiceCloneService : IVoiceCloneService
{
    private readonly IVoiceConsentService objConsentService;
    private readonly IVoiceCloneRepository objRepository;
    private readonly VoiceSampleStore objSamples;
    private readonly ILogger<VoiceCloneService> objLogger;

    /// <summary>The words when TrStudio has no such recording.</summary>
    public const string NoSampleMessage = "TrStudio does not have this recording, so no clone was made. Add the recording again; its file name alone is not enough.";

    /// <summary>The words when the recording is not the one the consent was given for.</summary>
    public const string ChangedMessage = "This recording is not the one the consent was given for: its contents are different. Add the recording again and give the consent for it.";

    /// <summary>
    /// Initialises the service.
    /// </summary>
    /// <param name="aConsentService">The consent gate the real-person path depends on.</param>
    /// <param name="aRepository">Clone-registration persistence.</param>
    /// <param name="aStorage">The app's own file folder, where the recordings are kept.</param>
    /// <param name="aLogger">Structured logger.</param>
    public VoiceCloneService(
        IVoiceConsentService aConsentService,
        IVoiceCloneRepository aRepository,
        IAssetStorage aStorage,
        ILogger<VoiceCloneService> aLogger)
    {
        objConsentService = aConsentService;
        objRepository = aRepository;
        objSamples = new VoiceSampleStore(aStorage);
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public async Task<VoiceCloneResponse> RequestCloneAsync(VoiceCloneRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(aRequest.VoiceName))
        {
            return new VoiceCloneResponse
            {
                Blocked = true,
                Status = "Rejected",
                Message = "VoiceName is required."
            };
        }

        using var vTurn = await VoiceConsentTurn.EnterAsync(aUserId, aCancellationToken).ConfigureAwait(false);
        string? vSubject = null;
        if (aRequest.IsRealPerson || aRequest.SampleReference?.StartsWith(VoiceSampleStore.Mark, StringComparison.Ordinal) == true)
        {
            // Who and which recording come first: without them there is nothing to read.
            if (aRequest.IsRealPerson && CharacterVoiceRule.CloneSubject(aRequest.CharacterId, aRequest.NotACharacter, aRequest.RecordingHash) is null)
            {
                return Refused("BlockedNoConsent", await objConsentService.CloneRefusalAsync(aRequest, aUserId, aCancellationToken).ConfigureAwait(false) ?? NoSampleMessage);
            }

            if (await objSamples.ReadAsync(aRequest.SampleReference, aUserId, aCancellationToken).ConfigureAwait(false) is not { } vSample)
            {
                return Refused("SampleMissing", NoSampleMessage);
            }

            // From here on only the bytes that were read count, not what the request says of them.
            if (vSample.Hash != aRequest.SampleReference![VoiceSampleStore.Mark.Length..]
                || (aRequest.IsRealPerson && !string.Equals(vSample.Hash, aRequest.RecordingHash!.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                return Refused("SampleChanged", ChangedMessage);
            }

            vSubject = aRequest.IsRealPerson
                ? CharacterVoiceRule.CloneSubject(aRequest.CharacterId, aRequest.NotACharacter, vSample.Hash)
                : VoiceSampleGate.SyntheticSubject + CharacterVoiceRule.SoundMark + vSample.Hash;
        }

        // SAFE-03 consent gate — only the real-person path is gated.
        if (aRequest.IsRealPerson && await objConsentService.CloneRefusalAsync(aRequest, aUserId, aCancellationToken).ConfigureAwait(false) is { } vRefusal)
        {
            return Refused("BlockedNoConsent", vRefusal);
        }

        var vClone = new VoiceClone
        {
            CloneId = Guid.NewGuid(),
            UserId = aUserId,
            VoiceName = aRequest.VoiceName.Trim(),
            Language = string.IsNullOrWhiteSpace(aRequest.Language) ? "en" : aRequest.Language.Trim(),
            IsRealPerson = aRequest.IsRealPerson,
            SubjectReference = vSubject,
            Status = "ConsentVerifiedModelPending",
            CreatedUtc = DateTime.UtcNow
        };

        await objRepository.InsertAsync(vClone, aCancellationToken).ConfigureAwait(false);

        objLogger.LogInformation(
            "Registered voice clone {CloneId} (realPerson={Real}, synthetic={Synthetic})",
            vClone.CloneId, aRequest.IsRealPerson, !aRequest.IsRealPerson);

        return new VoiceCloneResponse
        {
            CloneId = vClone.CloneId,
            Blocked = false,
            ConsentVerified = aRequest.IsRealPerson,
            IsSynthetic = !aRequest.IsRealPerson,
            Status = "ConsentVerifiedModelPending",
            Message = aRequest.IsRealPerson
                ? "Consent verified — clone registered. It speaks once a voice-copying model is on this Mac."
                : "Synthetic clone registered (ungated). It speaks once a voice-copying model is on this Mac."
        };
    }

    private VoiceCloneResponse Refused(string aStatus, string aMessage)
    {
        objLogger.LogWarning("Real-person voice clone BLOCKED ({Status}): no consent in force for the person and the recording (SAFE-03)", aStatus);
        return new VoiceCloneResponse { Blocked = true, ConsentVerified = false, IsSynthetic = false, Status = aStatus, Message = aMessage };
    }
}
