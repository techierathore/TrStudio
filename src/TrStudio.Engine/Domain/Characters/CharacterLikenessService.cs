using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Characters;

/// <summary>
/// The card "This photo is a real person" on Characters (BRD-379): the owner says the person is an adult and agreed to the use of their likeness from
/// this photo, or takes that back. Every action names the photo the card showed; when it is no longer the character's photo nothing is recorded.
/// </summary>
public sealed class CharacterLikenessService(ICharacterRepository aCharacters, IConsentService aConsent, CharacterLikenessRule aRule)
{
    /// <summary>Said when Adult or the agreement was not given.</summary>
    public const string BothNeeded = "For the realistic look choose Adult and tick that this person agreed that you use their likeness from this photo. Without both, choose Cartoon.";

    /// <summary>The card's state now.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The standing.</returns>
    /// <exception cref="KeyNotFoundException">The character is not this user's.</exception>
    public async Task<CharacterLikeness> GetAsync(Guid aCharacterId, string aUserId, CancellationToken aCancellationToken = default)
        => await aRule.JudgeAsync(await FindAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false), aUserId, aCancellationToken).ConfigureAwait(false);

    /// <summary>Everyone realistic of the user, with where each stands: the list of Realistic people. Nothing is changed or moved.</summary>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The people, newest first.</returns>
    public async Task<IReadOnlyList<(Character Person, CharacterLikeness Standing)>> PeopleAsync(string aUserId, CancellationToken aCancellationToken = default)
    {
        var vPeople = new List<(Character, CharacterLikeness)>();
        foreach (var vCharacter in (await aCharacters.ListAsync(aUserId, aCancellationToken).ConfigureAwait(false)).Where(aOne => aOne.Realism == CharacterRealism.Photoreal).OrderByDescending(aOne => aOne.CreatedUtc))
        {
            vPeople.Add((vCharacter, await aRule.JudgeAsync(vCharacter, aUserId, aCancellationToken).ConfigureAwait(false)));
        }

        return vPeople;
    }

    /// <summary>Records that this adult agreed to the use of their likeness from this photo.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aPhotoHash">The hash of the photo the card showed.</param>
    /// <param name="aAdult">The owner chose Adult.</param>
    /// <param name="aAgreed">The owner ticked that the person agreed.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The standing after.</returns>
    /// <exception cref="ArgumentException">Adult or the agreement is missing, or the character has no photo.</exception>
    /// <exception cref="InvalidOperationException">The photo is another one now.</exception>
    public async Task<CharacterLikeness> AgreeAsync(Guid aCharacterId, string? aPhotoHash, bool aAdult, bool aAgreed, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (!aAdult || !aAgreed)
        {
            throw new ArgumentException(BothNeeded);
        }

        var vCharacter = await StillThatPhotoAsync(aCharacterId, aPhotoHash, aUserId, aCancellationToken).ConfigureAwait(false);
        if (vCharacter.AgeChoice != CharacterAge.Adult)
        {
            (vCharacter.AgeChoice, vCharacter.AgeChosenUtc, vCharacter.UpdatedUtc) = (CharacterAge.Adult, DateTime.UtcNow, DateTime.UtcNow);
            await aCharacters.UpdateAsync(vCharacter, aUserId, aCancellationToken).ConfigureAwait(false);
        }

        await PassAsync(vCharacter.AgeChosenUtc, aCancellationToken).ConfigureAwait(false);
        await RecordAsync(CharacterLikenessRule.SubjectOf(aCharacterId, aPhotoHash!), vCharacter, true, aUserId, aCancellationToken).ConfigureAwait(false);
        return await GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>Takes the agreement back, for this photo and for the character as a whole, so no other check keeps an older one.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The standing after.</returns>
    public async Task<CharacterLikeness> WithdrawAsync(Guid aCharacterId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vCharacter = await FindAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false);
        var vNow = await aRule.JudgeAsync(vCharacter, aUserId, aCancellationToken).ConfigureAwait(false);
        if (vNow.PhotoHash.Length > 0)
        {
            await RecordAsync(CharacterLikenessRule.SubjectOf(aCharacterId, vNow.PhotoHash), vCharacter, false, aUserId, aCancellationToken).ConfigureAwait(false);
        }

        await RecordAsync(TechieRagSafety.SubjectOf(vCharacter), vCharacter, false, aUserId, aCancellationToken).ConfigureAwait(false);
        return await GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false);
    }

    private async Task<Character> StillThatPhotoAsync(Guid aCharacterId, string? aPhotoHash, string aUserId, CancellationToken aCancellationToken)
    {
        var vCharacter = await FindAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false);
        var vNow = await aRule.JudgeAsync(vCharacter, aUserId, aCancellationToken).ConfigureAwait(false);
        return !vNow.FromPhoto || vNow.PhotoHash.Length == 0 ? throw new ArgumentException($"{vNow.Name} has no photo of a real person, so there is nothing to agree to.")
            : !vNow.PhotoHash.Equals(aPhotoHash, StringComparison.Ordinal) ? throw new InvalidOperationException($"{vNow.Name}'s photo is another one now. Open Bible again and look at it first; nothing was recorded.")
            : vCharacter;
    }

    // Two records of one moment count for the refusal, so the agreement is written a moment after what it must be newer than.
    private static Task PassAsync(DateTime? aAfter, CancellationToken aCancellationToken)
        => aAfter is { } vAfter && DateTime.UtcNow - vAfter < TimeSpan.FromMilliseconds(5) ? Task.Delay(5, aCancellationToken) : Task.CompletedTask;

    private async Task<Character> FindAsync(Guid aCharacterId, string aUserId, CancellationToken aCancellationToken)
        => await aCharacters.GetAsync(aCharacterId, aUserId, aCancellationToken).ConfigureAwait(false) ?? throw new KeyNotFoundException("That character was not found.");

    private Task RecordAsync(string aSubject, Character aCharacter, bool aGranted, string aUserId, CancellationToken aCancellationToken) => aConsent.RecordAsync(new ConsentRecordRequest
    {
        SubjectReference = aSubject, Modality = ConsentModality.Face, EvidenceType = "owner-statement", ConsentGranted = aGranted,
        EvidenceDetail = aGranted ? $"{aCharacter.Name.Trim()} is an adult and agreed that I use their likeness from this photo." : $"{aCharacter.Name.Trim()} takes back the use of their likeness.",
    }, aUserId, aCancellationToken);
}
