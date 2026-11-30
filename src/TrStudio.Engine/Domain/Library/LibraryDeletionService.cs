using System.Text.Json;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Compare;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Library;

/// <summary>
/// REQ-FN-136: deletes what a user made, rows and files together, and only the signed-in user's own items.
/// A character takes its Bible notes and reference files with it, but its picture stays in the Gallery. A Gallery
/// item takes its stored file and preview with it, and any character that showed it is left without a picture.
/// A saved comparison takes the results nothing else shows.
/// </summary>
public sealed class LibraryDeletionService
{
    private readonly IAssetRepository objAssets;
    private readonly ICharacterRepository objCharacters;
    private readonly ICharacterBibleService objBible;
    private readonly IPresetRepository objPresets;
    private readonly ComparisonStore objComparisons;
    private readonly IAssetStorage objStorage;
    private readonly ILogger<LibraryDeletionService> objLogger;

    /// <summary>Creates the service.</summary>
    /// <param name="aAssets">The Gallery items.</param>
    /// <param name="aCharacters">The characters.</param>
    /// <param name="aBible">The Bible notes (also clears their search index).</param>
    /// <param name="aPresets">The presets.</param>
    /// <param name="aComparisons">The saved comparisons.</param>
    /// <param name="aStorage">The stored files.</param>
    /// <param name="aLogger">The log.</param>
    public LibraryDeletionService(
        IAssetRepository aAssets,
        ICharacterRepository aCharacters,
        ICharacterBibleService aBible,
        IPresetRepository aPresets,
        ComparisonStore aComparisons,
        IAssetStorage aStorage,
        ILogger<LibraryDeletionService> aLogger)
    {
        objAssets = aAssets;
        objCharacters = aCharacters;
        objBible = aBible;
        objPresets = aPresets;
        objComparisons = aComparisons;
        objStorage = aStorage;
        objLogger = aLogger;
    }

    /// <summary>What still uses a Gallery item; null when it is not this user's.</summary>
    /// <param name="aAssetId">The Gallery item.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<AssetUseResponse?> AssetUseAsync(Guid aAssetId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (await objAssets.GetAsync(aAssetId, aUserId, aCancellationToken).ConfigureAwait(false) is null)
        {
            return null;
        }

        var vUse = new AssetUseResponse();
        foreach (var vCharacter in await objCharacters.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false))
        {
            if (ReferencesOf(vCharacter).Any(aRef => IsAsset(aRef, aAssetId)))
            {
                vUse.CharacterNames.Add(vCharacter.Name);
            }
        }

        vUse.ComparisonCount = await objComparisons.CountSlotsUsingAssetAsync(aAssetId, aUserId, null, aCancellationToken).ConfigureAwait(false);
        return vUse;
    }

    /// <summary>Deletes a Gallery item: its files, its row, and every place that showed it.</summary>
    /// <param name="aAssetId">The Gallery item.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>False when the item is not this user's.</returns>
    public async Task<bool> DeleteAssetAsync(Guid aAssetId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vAsset = await objAssets.GetAsync(aAssetId, aUserId, aCancellationToken).ConfigureAwait(false);
        if (vAsset is null)
        {
            return false;
        }

        // A character that showed it is left without a picture.
        foreach (var vCharacter in await objCharacters.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false))
        {
            var vRefs = ReferencesOf(vCharacter);
            if (vRefs.RemoveAll(aRef => IsAsset(aRef, aAssetId)) > 0)
            {
                await objCharacters.SetReferenceAssetsAsync(vCharacter.CharacterId, JsonSerializer.Serialize(vRefs), aUserId, aCancellationToken).ConfigureAwait(false);
            }
        }

        await objComparisons.ForgetAssetAsync(aAssetId, aUserId, aCancellationToken).ConfigureAwait(false);
        await RemoveAssetAsync(vAsset, aUserId, aCancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>Deletes a character, its Bible notes and its reference files. Its picture stays in the Gallery.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>False when the character is not this user's.</returns>
    public async Task<bool> DeleteCharacterAsync(Guid aCharacterId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vCharacter = await objCharacters.GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false);
        if (vCharacter is null)
        {
            return false;
        }

        var vNotes = await objBible.ListEntriesAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false);
        foreach (var vNote in vNotes ?? Array.Empty<CharacterBibleEntryResponse>())
        {
            await objBible.DeleteEntryAsync(vNote.EntryId, aUserId, aCancellationToken).ConfigureAwait(false);
        }

        // A reference that is a stored file (not a Gallery item, not a web address) goes with the character.
        foreach (var vRef in ReferencesOf(vCharacter))
        {
            if (!Guid.TryParse(vRef, out _) && !vRef.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !vRef.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                objStorage.TryDelete(vRef);
            }
        }

        await objCharacters.DeleteAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>Deletes a preset.</summary>
    /// <param name="aPresetId">The preset.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>False when the preset is not this user's.</returns>
    public async Task<bool> DeletePresetAsync(Guid aPresetId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (await objPresets.GetAsync(aPresetId, aUserId, aCancellationToken).ConfigureAwait(false) is null)
        {
            return false;
        }

        await objPresets.DeleteAsync(aPresetId, aUserId, aCancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Deletes a saved comparison. Its results are deleted too, unless a character or another comparison still shows them.
    /// </summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>False when the comparison is not this user's.</returns>
    public async Task<bool> DeleteComparisonAsync(Guid aComparisonId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (await objComparisons.GetAsync(aComparisonId, aUserId, aCancellationToken).ConfigureAwait(false) is null)
        {
            return false;
        }

        var vSlots = await objComparisons.SlotsAsync(aComparisonId, aCancellationToken).ConfigureAwait(false);
        var vCharacters = await objCharacters.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false);
        await objComparisons.DeleteAsync(aComparisonId, aUserId, aCancellationToken).ConfigureAwait(false);

        foreach (var vAssetId in vSlots.Where(aSlot => aSlot.AssetId is not null).Select(aSlot => aSlot.AssetId!.Value).Distinct())
        {
            var vShownByCharacter = vCharacters.Any(aCharacter => ReferencesOf(aCharacter).Any(aRef => IsAsset(aRef, vAssetId)));
            var vShownElsewhere = await objComparisons.CountSlotsUsingAssetAsync(vAssetId, aUserId, aComparisonId, aCancellationToken).ConfigureAwait(false) > 0;
            if (vShownByCharacter || vShownElsewhere)
            {
                continue;
            }

            var vAsset = await objAssets.GetAsync(vAssetId, aUserId, aCancellationToken).ConfigureAwait(false);
            if (vAsset is not null)
            {
                await RemoveAssetAsync(vAsset, aUserId, aCancellationToken).ConfigureAwait(false);
            }
        }

        return true;
    }

    private async Task RemoveAssetAsync(GeneratedAsset aAsset, string aUserId, CancellationToken aCancellationToken)
    {
        foreach (var vPath in new[] { aAsset.StoragePath, aAsset.ThumbnailPath, aAsset.StoragePath + ".thumb.jpg" })
        {
            if (!string.IsNullOrWhiteSpace(vPath) && !objStorage.TryDelete(vPath))
            {
                objLogger.LogWarning("A file of asset {AssetId} was outside the library folder or could not be removed", aAsset.AssetId);
            }
        }

        await objAssets.DeleteAsync(aAsset.AssetId, aUserId, aCancellationToken).ConfigureAwait(false);
    }

    private static List<string> ReferencesOf(Character aCharacter)
    {
        try
        {
            return JsonSerializer.Deserialize<List<string>>(string.IsNullOrWhiteSpace(aCharacter.ReferenceAssetsJson) ? "[]" : aCharacter.ReferenceAssetsJson) ?? new List<string>();
        }
        catch (JsonException)
        {
            return new List<string>();
        }
    }

    private static bool IsAsset(string aReference, Guid aAssetId) => Guid.TryParse(aReference, out var vId) && vId == aAssetId;
}
