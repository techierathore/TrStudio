using System.Security.Cryptography;
using System.Text.Json;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Characters;

/// <summary>Where a character stands for the realistic look.</summary>
/// <param name="CharacterId">The character.</param>
/// <param name="Name">Its name.</param>
/// <param name="FromPhoto">A real person's likeness; false for someone made up from words, who needs no consent.</param>
/// <param name="PhotoAssetId">The photo the consent is for; null when it has none.</param>
/// <param name="PhotoHash">The hash of that photo's bytes; empty when the photo cannot be read.</param>
/// <param name="Age">What the owner chose.</param>
/// <param name="AgreedUtc">When the consent in force was given; null when none is in force.</param>
/// <param name="Allowed">Whether the realistic look may be used.</param>
/// <param name="Line">What is missing, in plain words; empty when nothing is.</param>
public sealed record CharacterLikeness(Guid CharacterId, string Name, bool FromPhoto, Guid? PhotoAssetId, string PhotoHash, CharacterAge Age, DateTime? AgreedUtc, bool Allowed, string Line);

/// <summary>
/// The one rule for showing a real person realistically (BRD-379). It needs the owner's choice Adult and that person's own agreement to use their
/// likeness from this very photo. The agreement is bound to the character and to the photo's bytes, so another photo, the same photo on another
/// character, an age chosen again and a withdrawal each end it. Without it only the cartoon look is offered. Someone made up from words needs none.
/// It is read again every time it is asked; nothing here is remembered.
/// </summary>
public sealed class CharacterLikenessRule(IAssetRepository aAssets, IConsentRepository aConsents, ICharacterRepository aCharacters)
{
    /// <summary>The mark of a kept photo of a real person.</summary>
    public const string PhotoModelId = "character-photo";

    /// <summary>The mark of a finished picture that was brought in as it is.</summary>
    public const string PictureModelId = "character-picture";

    /// <summary>The part of a subject that marks the photo by its bytes.</summary>
    public const string PhotoMark = "#photo:";

    /// <summary>The subject an agreement is written under.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aPhotoHash">The SHA-256 of the photo's bytes in small hex letters.</param>
    /// <returns>The subject.</returns>
    public static string SubjectOf(Guid aCharacterId, string aPhotoHash) => $"character:{aCharacterId:D}{PhotoMark}{aPhotoHash}";

    /// <summary>Whether the character shows a real person.</summary>
    /// <param name="aCharacter">The character.</param>
    /// <returns>True for a real person.</returns>
    public static bool IsRealPerson(Character aCharacter) => aCharacter.IsRealPerson || aCharacter.PhotorealOfRealPerson || aCharacter.PhotoAssetId is not null;

    /// <summary>Where the character stands now.</summary>
    /// <param name="aCharacter">The character as it is now.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The standing.</returns>
    public async Task<CharacterLikeness> JudgeAsync(Character aCharacter, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vName = aCharacter.Name.Trim();
        if (!IsRealPerson(aCharacter) && !await ShowsKnownPhotoAsync(aCharacter, aUserId, aCancellationToken).ConfigureAwait(false))
        {
            return new(aCharacter.CharacterId, vName, false, null, string.Empty, aCharacter.AgeChoice, null, true, string.Empty);
        }

        var vPhoto = aCharacter.PhotoAssetId ?? FirstPicture(aCharacter);
        var vHash = await HashAsync(vPhoto, aUserId, aCancellationToken).ConfigureAwait(false);
        DateTime? vGiven = null;
        if (vHash.Length > 0 && aCharacter.AgeChoice == CharacterAge.Adult
            && await aConsents.LatestAsync(aUserId, SubjectOf(aCharacter.CharacterId, vHash), ConsentModality.Face, aCancellationToken).ConfigureAwait(false) is { Granted: true } vConsent
            && !(aCharacter.AgeChosenUtc >= vConsent.CreatedUtc)
            && !(await WithdrawnAsync(aCharacter, vHash, aUserId, aCancellationToken).ConfigureAwait(false) >= vConsent.CreatedUtc))
        {
            vGiven = vConsent.CreatedUtc;
        }

        var vLine = vGiven is not null ? string.Empty
            : vHash.Length == 0 ? $"{vName}'s photo cannot be read, so only the cartoon look can be used."
            : aCharacter.AgeChoice == CharacterAge.Under18 ? $"{vName} is under 18, so only the cartoon look can be used."
            : aCharacter.AgeChoice == CharacterAge.NotChosen ? $"{vName} is from a photo. Choose Adult and record that this person agreed to this photo on Characters; until then only the cartoon look can be used."
            : $"{vName} is from a photo. Record on Characters that this person agreed to this photo; until then only the cartoon look can be used.";
        return new(aCharacter.CharacterId, vName, true, vPhoto, vHash, aCharacter.AgeChoice, vGiven, vGiven is not null, vLine);
    }

    /// <summary>Why the character may not be shown realistically; null when it may.</summary>
    /// <param name="aCharacter">The character as it is now.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The plain refusal, or null.</returns>
    public async Task<string?> RefusalAsync(Character aCharacter, string aUserId, CancellationToken aCancellationToken = default)
        => await JudgeAsync(aCharacter, aUserId, aCancellationToken).ConfigureAwait(false) is { Allowed: false } vStanding ? vStanding.Line : null;

    /// <summary>The hash of a photo's bytes; empty when it cannot be read.</summary>
    internal static string HashOf(byte[] aBytes) => Convert.ToHexString(SHA256.HashData(aBytes)).ToLowerInvariant();

    // The photo of a real person stays one when it is put on a character that nobody marked.
    private async Task<bool> ShowsKnownPhotoAsync(Character aCharacter, string aUserId, CancellationToken aCancellationToken)
    {
        if (FirstPicture(aCharacter) is not { } vPicture || await aAssets.GetAsync(vPicture, aUserId, aCancellationToken).ConfigureAwait(false) is not { } vAsset)
        {
            return false;
        }

        if (vAsset.ModelId == PhotoModelId)
        {
            return true;
        }

        var vPhotos = (await aCharacters.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false)).Select(aOther => aOther.PhotoAssetId).OfType<Guid>().Distinct().ToList();
        if (vAsset.ModelId != PictureModelId || vPhotos.Count == 0 || vPhotos.Contains(vPicture))
        {
            return vPhotos.Contains(vPicture);
        }

        var vHash = await HashAsync(vPicture, aUserId, aCancellationToken).ConfigureAwait(false);
        foreach (var vPhoto in vPhotos)
        {
            if (vHash.Length > 0 && await HashAsync(vPhoto, aUserId, aCancellationToken).ConfigureAwait(false) == vHash)
            {
                return true;
            }
        }

        return false;
    }

    // A withdrawal for the photo, for the character as a whole or under the name from before each ends an older agreement.
    private async Task<DateTime?> WithdrawnAsync(Character aCharacter, string aHash, string aUserId, CancellationToken aCancellationToken)
    {
        DateTime? vLatest = null;
        foreach (var vSubject in new[] { SubjectOf(aCharacter.CharacterId, aHash), TechieRagSafety.SubjectOf(aCharacter), aCharacter.Name.Trim(), aCharacter.IdentityEmbedding ?? string.Empty }.Where(aSubject => aSubject.Length > 0))
        {
            var vAt = await aConsents.LatestWithdrawalAsync(aUserId, vSubject, ConsentModality.Face, aCancellationToken).ConfigureAwait(false);
            vLatest = vLatest is null || vAt > vLatest ? vAt : vLatest;
        }

        return vLatest;
    }

    /// <summary>The SHA-256 of a kept picture's bytes as they are now, in small hex letters; empty when it cannot be read.</summary>
    internal async Task<string> HashAsync(Guid? aPhoto, string aUserId, CancellationToken aCancellationToken)
    {
        if (aPhoto is not { } vId || await aAssets.GetAsync(vId, aUserId, aCancellationToken).ConfigureAwait(false) is not { } vAsset || !File.Exists(vAsset.StoragePath))
        {
            return string.Empty;
        }

        return HashOf(await File.ReadAllBytesAsync(vAsset.StoragePath, aCancellationToken).ConfigureAwait(false));
    }

    private static Guid? FirstPicture(Character aCharacter)
    {
        try
        {
            return JsonSerializer.Deserialize<List<string>>(string.IsNullOrWhiteSpace(aCharacter.ReferenceAssetsJson) ? "[]" : aCharacter.ReferenceAssetsJson)?
                .Select(aText => Guid.TryParse(aText, out var vId) ? vId : (Guid?)null).FirstOrDefault(aId => aId is not null);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
