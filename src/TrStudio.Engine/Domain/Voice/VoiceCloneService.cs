using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Voice;

/// <summary>
/// Default <see cref="IVoiceCloneService"/> (FN-032/BRD-23). Enforces the SAFE-03 consent gate:
/// cloning a REAL person is BLOCKED until a consent is in force for that person and that recording, while a
/// fully-synthetic clone proceeds ungated. A permitted clone is registered (Dapper); actual model
/// training is deferred until a voice model is installed.
/// </summary>
public class VoiceCloneService : IVoiceCloneService
{
    private readonly IVoiceConsentService objConsentService;
    private readonly IVoiceCloneRepository objRepository;
    private readonly ILogger<VoiceCloneService> objLogger;

    /// <summary>
    /// Initialises the service.
    /// </summary>
    /// <param name="aConsentService">The consent gate the real-person path depends on.</param>
    /// <param name="aRepository">Clone-registration persistence.</param>
    /// <param name="aLogger">Structured logger.</param>
    public VoiceCloneService(
        IVoiceConsentService aConsentService,
        IVoiceCloneRepository aRepository,
        ILogger<VoiceCloneService> aLogger)
    {
        objConsentService = aConsentService;
        objRepository = aRepository;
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

        // SAFE-03 consent gate — only the real-person path is gated.
        if (aRequest.IsRealPerson)
        {
            if (await objConsentService.CloneRefusalAsync(aRequest, aUserId, aCancellationToken).ConfigureAwait(false) is { } vRefusal)
            {
                objLogger.LogWarning("Real-person voice clone BLOCKED: no consent in force for the person and the recording (SAFE-03)");
                return new VoiceCloneResponse
                {
                    Blocked = true,
                    ConsentVerified = false,
                    IsSynthetic = false,
                    Status = "BlockedNoConsent",
                    Message = vRefusal
                };
            }
        }

        var vClone = new VoiceClone
        {
            CloneId = Guid.NewGuid(),
            UserId = aUserId,
            VoiceName = aRequest.VoiceName.Trim(),
            Language = string.IsNullOrWhiteSpace(aRequest.Language) ? "en" : aRequest.Language.Trim(),
            IsRealPerson = aRequest.IsRealPerson,
            SubjectReference = aRequest.IsRealPerson ? CharacterVoiceRule.CloneSubject(aRequest.CharacterId, aRequest.NotACharacter, aRequest.RecordingHash) : null,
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
                ? "Consent verified — clone registered. Voice-model training runs once a TTS model is installed."
                : "Synthetic clone registered (ungated). Voice-model training runs once a TTS model is installed."
        };
    }
}
