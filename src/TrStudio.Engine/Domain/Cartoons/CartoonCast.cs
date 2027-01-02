using System.Text.Json;
using System.Text.RegularExpressions;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Voice;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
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
    private readonly CharacterLikenessRule? objLikeness;
    private readonly VoiceSampleGate? objVoices;

    /// <summary>Initialises the cast.</summary>
    /// <param name="aCharacters">The Character library.</param>
    /// <param name="aAssets">The kept files.</param>
    /// <param name="aLikeness">Whether a real person may be shown realistically; without it none is.</param>
    /// <param name="aVoices">Opens a kept recording only while its consent is in force; without it no kept recording is used.</param>
    public CartoonCast(ICharacterRepository aCharacters, IAssetRepository aAssets, CharacterLikenessRule? aLikeness = null, VoiceSampleGate? aVoices = null)
    {
        objVoices = aVoices;
        objLikeness = aLikeness;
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
    /// <param name="aNeedsVoice">Whether a speaker needs a voice of their own; false where an engine gives the others a made-up one.</param>
    /// <returns>The people by the name the story uses, and what is missing in plain words (empty when nothing is).</returns>
    public async Task<(IReadOnlyDictionary<string, CartoonPerson> People, string Problem)> FindAsync(CartoonStory aStory, string aUserId, CancellationToken aCancellationToken, bool aNeedsVoice = true)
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
                (vVoice, var vSilent) = await VoiceAsync(vCharacter, aUserId, aCancellationToken).ConfigureAwait(false);
                if (vSilent is not null)
                {
                    vProblems.Add(vSilent);
                }
                else if (vVoice is null && aNeedsVoice)
                {
                    vProblems.Add($"{vName} speaks in the story but has no voice in Characters. Give {vName} a voice there first.");
                }
            }

            var vLook = aStory.Looks.TryGetValue(vName, out var vOwn) && vOwn.Trim().Length > 0 ? vOwn : vCharacter.Description ?? string.Empty;
            vPeople[vName] = new CartoonPerson(vName, vLook.Trim().TrimEnd('.'), vPicture, vVoice)
            {
                CharacterId = vCharacter.CharacterId, IsRealPerson = CharacterLikenessRule.IsRealPerson(vCharacter), PictureAssetId = vPicture is null ? null : FirstPicture(vCharacter),
            };
        }

        if (vUnknown.Count > 0)
        {
            vProblems.Insert(0, vUnknown.Count == 1
                ? $"{vUnknown[0]} is not in Characters. Add {vUnknown[0]} there first; nothing was made."
                : $"{string.Join(", ", vUnknown.Take(vUnknown.Count - 1))} and {vUnknown[^1]} are not in Characters. Add them there first; nothing was made.");
        }

        return (vPeople, string.Join(" ", vProblems));
    }

    /// <summary>
    /// The people of a realistic film on this Mac's own engines (BRD-375, BRD-384): a saved realistic character is taken by the name the story uses, or
    /// by the one picked for it; everyone else is made up from the story's words. A real person needs Adult and the consent for that very photo, or
    /// the film is refused: nobody is quietly replaced by an invented face.
    /// </summary>
    /// <param name="aStory">The story, with the picked cast.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The people by the name the story uses, and what is wrong in plain words (empty when nothing is).</returns>
    public async Task<(IReadOnlyDictionary<string, CartoonPerson> People, string Problem)> FindRealisticAsync(CartoonStory aStory, string aUserId, CancellationToken aCancellationToken)
    {
        var vLibrary = await objCharacters.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false);
        var vSaved = vLibrary.Where(aCharacter => aCharacter.Realism == CharacterRealism.Photoreal).ToList();
        var vPeople = new Dictionary<string, CartoonPerson>(StringComparer.OrdinalIgnoreCase);
        var vProblems = new List<string>();
        foreach (var vName in aStory.Scenes.SelectMany(aScene => aScene.Names).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var vOwn = FilmLook.Visual(aStory.Looks.GetValueOrDefault(vName, string.Empty), false).Trim().TrimEnd('.');
            var vPicked = aStory.Cast.TryGetValue(vName, out var vId);
            var vMatches = vPicked ? vLibrary.Where(aCharacter => aCharacter.CharacterId == vId).ToList() : Match(vSaved, vName);
            if (vPicked && vMatches.Count == 0)
            {
                vProblems.Add($"The person picked for {vName} is no longer in Characters. Pick another one.");
            }
            else if (vPicked && vMatches[0].Realism != CharacterRealism.Photoreal)
            {
                vProblems.Add($"{vMatches[0].Name.Trim()} is a cartoon character. Choose Cartoon as the look, or another person for {vName}.");
            }
            else if (vMatches.Count > 1)
            {
                vProblems.Add($"More than one realistic person is called {vName} in Characters. Give them different names.");
            }
            else if (vMatches.Count == 0)
            {
                vPeople[vName] = new CartoonPerson(vName, vOwn, null, null);
            }
            else
            {
                var vCharacter = vMatches[0];
                var (vFromPhoto, vPictureId, vHash, vRefusal) = await StandingAsync(vCharacter, aUserId, aCancellationToken).ConfigureAwait(false);
                if (vRefusal is not null)
                {
                    vProblems.Add(vRefusal);
                    continue;
                }

                var vPicture = await PathAsync(vPictureId, aUserId, aCancellationToken).ConfigureAwait(false);
                byte[]? vSample = null;
                if (aStory.Scenes.Any(aScene => aScene.Speakers.Contains(vName, StringComparer.OrdinalIgnoreCase)))
                {
                    (vSample, var vSilent) = await VoiceAsync(vCharacter, aUserId, aCancellationToken).ConfigureAwait(false);
                    if (vSilent is not null)
                    {
                        vProblems.Add(vSilent);
                        continue;
                    }
                }

                vPeople[vName] = new CartoonPerson(vName, (vOwn.Length > 0 ? vOwn : vCharacter.Description ?? string.Empty).Trim().TrimEnd('.'), vPicture, vSample)
                {
                    CharacterId = vCharacter.CharacterId, IsRealPerson = vFromPhoto, PhotoHash = vHash, PictureAssetId = vPicture is null ? null : vPictureId,
                };
            }
        }

        return (vPeople, string.Join(" ", vProblems));
    }

    /// <summary>Why the people already in a realistic film may no longer be shown, asked again before each part is made; null when they may.</summary>
    /// <param name="aPeople">The film's people.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The plain refusal, or null.</returns>
    public async Task<string?> StillAllowedAsync(IEnumerable<CartoonPerson> aPeople, string aUserId, CancellationToken aCancellationToken)
    {
        var vPeople = aPeople.ToList();
        foreach (var vPerson in vPeople.Where(aPerson => aPerson.CharacterId is not null))
        {
            if (await objCharacters.GetAsync(vPerson.CharacterId!.Value, aUserId, aCancellationToken).ConfigureAwait(false) is not { } vCharacter)
            {
                return $"{vPerson.Name} is no longer in Characters.";
            }

            var (_, vPicture, vHash, vRefusal) = await StandingAsync(vCharacter, aUserId, aCancellationToken).ConfigureAwait(false);
            if (vRefusal is not null)
            {
                return vRefusal;
            }

            if ((vPerson.PictureAssetId is not null && vPicture != vPerson.PictureAssetId) || (vPerson.PhotoHash.Length > 0 && vHash != vPerson.PhotoHash))
            {
                return $"{vPerson.Name}'s picture in Characters was changed while the film was being made.";
            }
        }

        return await VoicesStillAllowedAsync(vPeople, aUserId, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>Why a kept recording of the film's people may no longer be spoken with: its consent ended, or it is another recording now; null when all may.</summary>
    /// <param name="aPeople">The people who speak.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The plain refusal, or null.</returns>
    public async Task<string?> VoicesStillAllowedAsync(IEnumerable<CartoonPerson> aPeople, string aUserId, CancellationToken aCancellationToken)
    {
        foreach (var vPerson in aPeople.Where(aPerson => aPerson is { CharacterId: not null, Voice: not null }))
        {
            if ((objVoices is null ? NoGate(vPerson.Name)
                : await VoiceSampleGate.ChangedAsync(vPerson.Voice!, () => objVoices.OpenCharacterAsync(vPerson.CharacterId!.Value, aUserId, aCancellationToken)).ConfigureAwait(false)) is { } vNo)
            {
                return vNo;
            }
        }

        return null;
    }

    private static string NoGate(string aName) => $"Whether {aName.Trim()} agreed to the kept voice cannot be checked in this build, so it is not used.";

    // The bytes the gate checked are the ones the film speaks with; the file is not opened a second time.
    private async Task<(byte[]? Voice, string? Refusal)> VoiceAsync(Character aCharacter, string aUserId, CancellationToken aCancellationToken)
    {
        if (await PathAsync(aCharacter.VoiceSampleAssetId, aUserId, aCancellationToken).ConfigureAwait(false) is null)
        {
            return (null, null);
        }

        if (objVoices is null)
        {
            return (null, NoGate(aCharacter.Name));
        }

        try
        {
            return (await objVoices.OpenCharacterAsync(aCharacter.CharacterId, aUserId, aCancellationToken).ConfigureAwait(false), null);
        }
        catch (VoiceFaultException vException)
        {
            return (null, vException.Error.Message);
        }
    }

    // A real person is shown from the photo they agreed to and from no other picture; an invented one from the picture on the card.
    private async Task<(bool FromPhoto, Guid? Picture, string PhotoHash, string? Refusal)> StandingAsync(Character aCharacter, string aUserId, CancellationToken aCancellationToken)
    {
        if (objLikeness is null)
        {
            var vReal = CharacterLikenessRule.IsRealPerson(aCharacter);
            return (vReal, FirstPicture(aCharacter), string.Empty, vReal ? $"Whether {aCharacter.Name.Trim()} agreed cannot be checked in this build, so only the cartoon look can be used." : null);
        }

        var vStanding = await objLikeness.JudgeAsync(aCharacter, aUserId, aCancellationToken).ConfigureAwait(false);
        return (vStanding.FromPhoto, vStanding.PhotoAssetId ?? FirstPicture(aCharacter), vStanding.PhotoHash, vStanding.Allowed ? null : vStanding.Line);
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
