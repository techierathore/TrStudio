using System.Security.Cryptography;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Voice;

/// <summary>
/// Opens the recording a voice is spoken from, only while its consent is in force (BRD-382). It is asked when the work is asked for, again when its
/// turn has come, and again before each piece of sound, and every time it judges the bytes it hands out.
/// </summary>
/// <param name="aClones">The user's clones.</param>
/// <param name="aConsent">Voice studio's consent service.</param>
/// <param name="aSamples">The kept recordings of clones.</param>
/// <param name="aCharacters">The user's characters.</param>
/// <param name="aAssets">Where a character's own recording is.</param>
/// <param name="aRule">The one voice rule.</param>
public sealed class VoiceSampleGate(IVoiceCloneRepository aClones, IVoiceConsentService aConsent, VoiceSampleStore aSamples, ICharacterRepository aCharacters, IAssetRepository aAssets, CharacterVoiceRule aRule)
{
    /// <summary>What marks the recording of a voice that is no real person's.</summary>
    public const string SyntheticSubject = "synthetic";

    /// <summary>The recording of one of the user's clones.</summary>
    /// <param name="aCloneId">The clone.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The bytes that were checked.</returns>
    /// <exception cref="VoiceFaultException">It is not this user's, has no recording, was changed, or has no consent in force.</exception>
    public async Task<byte[]> OpenCloneAsync(Guid aCloneId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vClone = (await aClones.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false)).FirstOrDefault(aOne => aOne.CloneId == aCloneId)
            ?? throw VoiceFaultException.Of(StudioErrorCode.NotFound, "That voice was not found.");
        var (vPerson, vHash) = Parts(vClone.SubjectReference);
        var vSample = await aSamples.ReadAsync(VoiceSampleStore.Mark + vHash, aUserId, aCancellationToken).ConfigureAwait(false)
            ?? throw VoiceFaultException.Of(StudioErrorCode.InputNotSupported, $"The recording of {vClone.VoiceName} is not kept in TrStudio. Add it again in Voice studio and create the clone again.");
        if (vSample.Hash != vHash)
        {
            throw VoiceFaultException.Of(StudioErrorCode.BytesChanged, VoiceCloneService.ChangedMessage);
        }

        if (vClone.IsRealPerson && await aConsent.CloneRefusalAsync(new VoiceCloneRequest
            {
                VoiceName = vClone.VoiceName, IsRealPerson = true, NotACharacter = vPerson == "someone", RecordingHash = vSample.Hash,
                CharacterId = vPerson.StartsWith("character:", StringComparison.Ordinal) && Guid.TryParse(vPerson["character:".Length..], out var vId) ? vId : null,
            }, aUserId, aCancellationToken).ConfigureAwait(false) is not null)
        {
            throw VoiceFaultException.Of(StudioErrorCode.ConsentMissing, $"There is no consent in force for the voice {vClone.VoiceName}, so it does not speak.");
        }

        return vSample.Content;
    }

    /// <summary>The recording on a character's card.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The bytes that were checked; null when the character has no recording.</returns>
    /// <exception cref="VoiceFaultException">It is not this user's, was changed, or has no consent in force.</exception>
    public async Task<byte[]?> OpenCharacterAsync(Guid aCharacterId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vPerson = await aCharacters.GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false)
            ?? throw VoiceFaultException.Of(StudioErrorCode.NotFound, "That character was not found.");
        if (vPerson.VoiceSampleAssetId is not { } vAssetId || await aAssets.GetAsync(vAssetId, aUserId, aCancellationToken).ConfigureAwait(false) is not { } vAsset)
        {
            return null;
        }

        byte[] vContent;
        try
        {
            vContent = await File.ReadAllBytesAsync(vAsset.StoragePath, aCancellationToken).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw VoiceFaultException.Of(StudioErrorCode.InputNotSupported, $"The voice sample of {vPerson.Name.Trim()} could not be read. Add it again on Characters.", aInner: vException);
        }

        var vHash = Convert.ToHexStringLower(SHA256.HashData(vContent));
        if (CharacterVoiceOrigin.ConsentHash(vAsset.ProvenanceJson) is { } vAgreed && vAgreed != vHash)
        {
            throw VoiceFaultException.Of(StudioErrorCode.BytesChanged, VoiceCloneService.ChangedMessage);
        }

        var vStands = await aRule.JudgeAsync(aUserId, vPerson, vAsset, aCancellationToken).ConfigureAwait(false);
        if (vStands is { NeedsConsent: true, GivenUtc: null })
        {
            throw VoiceFaultException.Of(StudioErrorCode.ConsentMissing, $"There is no consent in force for the voice of {vPerson.Name.Trim()}, so it does not speak.");
        }

        // The bytes in hand must be the ones noted, not only the file's: it could change between the two, also while a consent from before is tied.
        return !vStands.NeedsConsent || CharacterVoiceOrigin.ConsentHash((await aAssets.GetAsync(vAssetId, aUserId, aCancellationToken).ConfigureAwait(false))?.ProvenanceJson) == vHash
            ? vContent
            : throw VoiceFaultException.Of(StudioErrorCode.BytesChanged, VoiceCloneService.ChangedMessage);
    }

    /// <summary>
    /// A kept voice file a shot names, as the bytes in hand. Whether its owner agreed is the safety check's question, asked before this; here the bytes
    /// must be the ones that agreement was noted for.
    /// </summary>
    /// <param name="aAssetId">The voice asset.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The bytes; null when there is no such file.</returns>
    /// <exception cref="VoiceFaultException">It was changed since the consent.</exception>
    public async Task<byte[]?> OpenAssetAsync(Guid aAssetId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (await aAssets.GetAsync(aAssetId, aUserId, aCancellationToken).ConfigureAwait(false) is not { } vAsset || !File.Exists(vAsset.StoragePath))
        {
            return null;
        }

        var vContent = await File.ReadAllBytesAsync(vAsset.StoragePath, aCancellationToken).ConfigureAwait(false);
        return CharacterVoiceOrigin.ConsentHash(vAsset.ProvenanceJson) is { } vAgreed && vAgreed != Convert.ToHexStringLower(SHA256.HashData(vContent))
            ? throw VoiceFaultException.Of(StudioErrorCode.BytesChanged, VoiceCloneService.ChangedMessage) : vContent;
    }

    /// <summary>Why a recording that was taken for some work may not be used any more; null when it may: it still opens, and with the same bytes.</summary>
    /// <param name="aTaken">The bytes the work has.</param>
    /// <param name="aOpen">Opens it again.</param>
    /// <returns>The plain refusal, or null.</returns>
    public static async Task<string?> ChangedAsync(byte[] aTaken, Func<Task<byte[]?>> aOpen)
    {
        try
        {
            return await aOpen().ConfigureAwait(false) is { } vNow && vNow.AsSpan().SequenceEqual(aTaken) ? null
                : "The voice sample was changed or taken away while this waited, so nothing was made. Start it again.";
        }
        catch (VoiceFaultException vException)
        {
            return vException.Error.Message;
        }
    }

    /// <summary>The person and the recording a clone's subject names.</summary>
    internal static (string Person, string Hash) Parts(string? aSubject)
        => aSubject?.IndexOf(CharacterVoiceRule.SoundMark, StringComparison.Ordinal) is int vAt and >= 0
            ? (aSubject[..vAt], aSubject[(vAt + CharacterVoiceRule.SoundMark.Length)..]) : (string.Empty, string.Empty);
}
