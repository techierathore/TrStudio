using System.Text.Json;
using System.Text.RegularExpressions;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Domain.Film;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>
/// Takes the people of a story from the Character library (BRD-337, BRD-338): the kept picture as it is (no new one is ever made), the
/// clothes and looks on the card, and the kept voice sample. Everything missing is told before anything is made.
/// </summary>
public sealed partial class CartoonCast
{
    private readonly ICharacterRepository objCharacters;
    private readonly IAssetRepository objAssets;

    /// <summary>Initialises the cast.</summary>
    /// <param name="aCharacters">The Character library.</param>
    /// <param name="aAssets">The kept files.</param>
    public CartoonCast(ICharacterRepository aCharacters, IAssetRepository aAssets)
    {
        objCharacters = aCharacters;
        objAssets = aAssets;
    }

    /// <summary>The names in the user's library.</summary>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The names.</returns>
    public async Task<IReadOnlyList<string>> NamesAsync(string aUserId, CancellationToken aCancellationToken)
        => (await objCharacters.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false)).Select(aCharacter => aCharacter.Name.Trim()).ToList();

    internal async Task<IReadOnlyDictionary<string, CartoonPerson>> ResolveAsync(CartoonStory aStory, string aOwner,
        bool aCartoon, CancellationToken aStop)
    {
        if (!aCartoon)
            return aStory.Scenes.SelectMany(aScene => aScene.Names).Distinct(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(aName => aName, aName => new CartoonPerson(aName,
                    FilmLook.Visual(aStory.Looks.GetValueOrDefault(aName, ""), false), null, null), StringComparer.OrdinalIgnoreCase);
        var (vPeople, vProblem) = await FindAsync(aStory, aOwner, aStop);
        if (vProblem.Length > 0) throw new InvalidDataException(vProblem);
        return vPeople;
    }

    /// <summary>Finds everyone the story names.</summary>
    /// <param name="aStory">The story.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The people by the name the story uses, and what is missing in plain words (empty when nothing is).</returns>
    public async Task<(IReadOnlyDictionary<string, CartoonPerson> People, string Problem)> FindAsync(CartoonStory aStory, string aUserId, CancellationToken aCancellationToken)
    {
        var vLibrary = await objCharacters.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false);
        var vPeople = new Dictionary<string, CartoonPerson>(StringComparer.OrdinalIgnoreCase);
        var vUnknown = new List<string>();
        var vProblems = new List<string>();
        foreach (var vName in aStory.Scenes.SelectMany(aScene => aScene.Names).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var vMatches = Match(vLibrary, vName);
            if (vMatches.Count == 0)
            {
                vUnknown.Add(vName);
                continue;
            }

            if (vMatches.Count > 1)
            {
                vProblems.Add($"More than one character is called {vName} in Characters. Give them different names.");
                continue;
            }

            var vCharacter = vMatches[0];
            string? vPicture = null;
            if (aStory.Scenes.Any(aScene => aScene.People.Contains(vName, StringComparer.OrdinalIgnoreCase)))
            {
                vPicture = await PathAsync(FirstPicture(vCharacter), aUserId, aCancellationToken).ConfigureAwait(false);
                if (vPicture is null)
                {
                    vProblems.Add($"{vName} has no picture in Characters. Add one there first.");
                }
            }

            byte[]? vVoice = null;
            if (aStory.Scenes.Any(aScene => aScene.Speakers.Contains(vName, StringComparer.OrdinalIgnoreCase)))
            {
                if (await PathAsync(vCharacter.VoiceSampleAssetId, aUserId, aCancellationToken).ConfigureAwait(false) is { } vSample)
                {
                    vVoice = await File.ReadAllBytesAsync(vSample, aCancellationToken).ConfigureAwait(false);
                }
                else
                {
                    vProblems.Add($"{vName} speaks in the story but has no voice in Characters. Give {vName} a voice there first.");
                }
            }

            var vLook = aStory.Looks.TryGetValue(vName, out var vOwn) && vOwn.Trim().Length > 0 ? vOwn : vCharacter.Description ?? string.Empty;
            vPeople[vName] = new CartoonPerson(vName, vLook.Trim().TrimEnd('.'), vPicture, vVoice);
        }

        if (vUnknown.Count > 0)
        {
            vProblems.Insert(0, vUnknown.Count == 1
                ? $"{vUnknown[0]} is not in Characters. Add {vUnknown[0]} there first; nothing was made."
                : $"{string.Join(", ", vUnknown.Take(vUnknown.Count - 1))} and {vUnknown[^1]} are not in Characters. Add them there first; nothing was made.");
        }

        return (vPeople, string.Join(" ", vProblems));
    }

    /// <summary>The characters a story's name means: the same name, else the same name without a title in brackets ("Gopi (The Lost Kite)").</summary>
    public static List<Character> Match(IReadOnlyList<Character> aLibrary, string aName)
    {
        var vExact = aLibrary.Where(aCharacter => Same(aCharacter.Name, aName)).ToList();
        return vExact.Count > 0 ? vExact : aLibrary.Where(aCharacter => Same(Bracket().Replace(aCharacter.Name, string.Empty), aName)).ToList();

        static bool Same(string aOne, string aOther) => string.Equals(aOne.Trim(), aOther.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static Guid? FirstPicture(Character aCharacter)
    {
        try
        {
            var vKept = JsonSerializer.Deserialize<List<string>>(string.IsNullOrWhiteSpace(aCharacter.ReferenceAssetsJson) ? "[]" : aCharacter.ReferenceAssetsJson);
            return vKept?.Select(aText => Guid.TryParse(aText, out var vId) ? vId : (Guid?)null).FirstOrDefault(aId => aId is not null);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<string?> PathAsync(Guid? aAssetId, string aUserId, CancellationToken aCancellationToken)
    {
        if (aAssetId is not { } vId)
        {
            return null;
        }

        var vAsset = await objAssets.GetAsync(vId, aUserId, aCancellationToken).ConfigureAwait(false);
        return vAsset is not null && File.Exists(vAsset.StoragePath) ? vAsset.StoragePath : null;
    }

    [GeneratedRegex(@"\s*\([^)]*\)\s*$")]
    private static partial Regex Bracket();
}
