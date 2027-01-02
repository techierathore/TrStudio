using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Characters;

/// <summary>Where a voice comes from, and the consent in force for it.</summary>
/// <param name="Origin">One of the four origins of <see cref="CharacterVoiceRule"/>.</param>
/// <param name="GivenUtc">When the consent in force was given; null when there is none, or when it was taken back.</param>
/// <param name="Age">The owner's choice for the character; while nothing is chosen no consent is in force.</param>
public sealed record CharacterVoiceStanding(string Origin, DateTime? GivenUtc, CharacterAge Age)
{
    /// <summary>A real person's recording, or one of unknown origin, needs consent; a voice TrStudio made, or no voice at all, does not.</summary>
    public bool NeedsConsent => Origin is CharacterVoiceRule.Recording or CharacterVoiceRule.Unknown;

    /// <summary>When a consent from before was given of which nothing says that it was for this recording; it has no effect, and the card asks once more.</summary>
    public DateTime? GivenBeforeUtc { get; init; }
}

/// <summary>
/// The one rule for a character's voice consent (owner findings of 31 Dec 2026, points 2 and 3). Character library's Voice sample card and the
/// safety check before a film is made (<see cref="TechieRagSafety"/>) both ask it, so they can never disagree about where a voice comes from
/// or about a consent that was taken back.
/// <para>Where it comes from: <see cref="CharacterVoiceOrigin"/> decides, whether or not the character is a real person.</para>
/// <para>The consent: given on the card for this character and this very recording. A name or a file name gives none: it cannot say whose voice a
/// recording is. What was recorded under a name stays as history (second review of 31 Dec 2026). A consent counts only from the table its own
/// screen writes: the card's from the general one, a clone's from Voice studio's. A withdrawal counts from both.</para>
/// <para>Taken back: any withdrawal for the character, on the card or in Voice studio, for whichever recording, or under its name from before,
/// ends every older voice consent of that character. A newer consent counts again, for its own recording only.</para>
/// <para>Which bytes: the ones the recording had when the consent was given; for a consent from before, the ones checked from outside the library
/// (<see cref="CharacterVoiceBinding"/>). Other bytes, a missing file and one that cannot be read have none in force.</para>
/// <para>Whose consent: the owner chooses Adult or Under 18. While nothing is chosen none is in force, and one from before the choice last changed
/// no longer counts.</para>
/// <para>A voice clone (<see cref="CloneRefusalAsync"/>) has its own consent, given in Voice studio for the person and the recording's bytes, under
/// the same choice and the same withdrawals.</para>
/// </summary>
public sealed class CharacterVoiceRule(IAssetRepository aAssets, IConsentRepository aConsents, IVoiceConsentRepository aVoiceConsents, KnownVoices aKnown)
{
    /// <summary>The character has no voice sample, so no recording is used.</summary>
    public const string None = "none";

    /// <summary>TrStudio made the voice.</summary>
    public const string Made = "made";

    /// <summary>A real person's recording.</summary>
    public const string Recording = "recording";

    /// <summary>An old sample that cannot be told apart from a recording.</summary>
    public const string Unknown = "unknown";

    /// <summary>Where a voice asset comes from.</summary>
    /// <param name="aVoice">The voice asset, or null when there is none.</param>
    /// <returns>The origin.</returns>
    public static string OriginOf(GeneratedAsset? aVoice) => aVoice is null ? None
        : !CharacterVoiceOrigin.IsRealVoice(aVoice) ? Made
        : CharacterVoiceOrigin.UnknownOrigin(aVoice) ? Unknown
        : Recording;

    /// <summary>The character's kept voice sample: its origin and the consent in force.</summary>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aPerson">The character.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>Where it stands.</returns>
    public async Task<CharacterVoiceStanding> JudgeAsync(string aUserId, Character aPerson, CancellationToken aCancellationToken = default)
    {
        var vVoice = aPerson.VoiceSampleAssetId is { } vId ? await aAssets.GetAsync(vId, aUserId, aCancellationToken).ConfigureAwait(false) : null;
        return await JudgeAsync(aUserId, aPerson, vVoice, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>One recording judged for one character, kept now or before.</summary>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aPerson">The character.</param>
    /// <param name="aVoice">The recording, or null.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>Where it stands.</returns>
    public async Task<CharacterVoiceStanding> JudgeAsync(string aUserId, Character aPerson, GeneratedAsset? aVoice, CancellationToken aCancellationToken)
    {
        var vOrigin = OriginOf(aVoice);
        if (vOrigin is not (Recording or Unknown))
        {
            return new CharacterVoiceStanding(vOrigin, null, aPerson.AgeChoice);
        }

        // A consent is for the bytes it was given for (BRD-382). One from before they were noted is tied to its recording here, once, and only while it is in force.
        if (aPerson.AgeChoice == CharacterAge.NotChosen
            || await aConsents.LatestAsync(aUserId, TechieRagSafety.VoiceSubjectOf(aPerson, aVoice!.AssetId), ConsentModality.Voice, aCancellationToken).ConfigureAwait(false) is not { Granted: true } vForIt
            || !await StillCountsAsync(aUserId, aPerson, vForIt.CreatedUtc, aCancellationToken).ConfigureAwait(false))
        {
            return new CharacterVoiceStanding(vOrigin, null, aPerson.AgeChoice);
        }

        var vIsFor = await CharacterVoiceBinding.IsForAsync(aAssets, aVoice, aUserId, aKnown, aCancellationToken).ConfigureAwait(false);
        return new CharacterVoiceStanding(vOrigin, vIsFor == true ? vForIt.CreatedUtc : null, aPerson.AgeChoice) { GivenBeforeUtc = vIsFor is null ? vForIt.CreatedUtc : null };
    }

    /// <summary>
    /// The subject a clone's consent is bound to: the person (one character, or someone who is not one) and the recording's own bytes.
    /// </summary>
    /// <param name="aCharacterId">The character whose voice it is, or null.</param>
    /// <param name="aNotACharacter">It is someone who is not a character.</param>
    /// <param name="aRecordingHash">The SHA-256 of the recording's bytes in hex.</param>
    /// <returns>The subject; null when the person or the recording is not named, or both kinds of person are.</returns>
    public static string? CloneSubject(Guid? aCharacterId, bool aNotACharacter, string? aRecordingHash)
    {
        var vHash = aRecordingHash?.Trim().ToLowerInvariant() ?? string.Empty;
        return (aCharacterId is null) == aNotACharacter && vHash.Length == 64 && vHash.All(char.IsAsciiHexDigitLower)
            ? (aCharacterId is { } vId ? $"character:{vId:D}" : "someone") + SoundMark + vHash
            : null;
    }

    /// <summary>
    /// Whether a real person's voice may be cloned in Voice studio: the consent given there for this person and this very recording, in the words
    /// the owner's choice asks for, with nothing newer that ended it. A card's own consent opens no clone, and neither does a name.
    /// </summary>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aPerson">The user's character whose voice it is; null for someone who is not a character.</param>
    /// <param name="aSubject">The subject from <see cref="CloneSubject"/>.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The plain refusal, or null when the clone may be made.</returns>
    public async Task<string?> CloneRefusalAsync(string aUserId, Character? aPerson, string aSubject, CancellationToken aCancellationToken = default)
    {
        if (aPerson?.AgeChoice == CharacterAge.NotChosen)
        {
            return ChooseFirst(aPerson);
        }

        // Only Voice studio's own records: they are written by its consent service, which holds the words to the choice.
        return await aVoiceConsents.LatestAsync(aUserId, aSubject, aCancellationToken).ConfigureAwait(false) is { Granted: true } vGiven
            && !(await LatestWithdrawalAsync(aUserId, [aSubject], aCancellationToken).ConfigureAwait(false) >= vGiven.CreatedUtc)
            && (aPerson is null || await StillCountsAsync(aUserId, aPerson, vGiven.CreatedUtc, aCancellationToken).ConfigureAwait(false))
            ? null
            : "There is no consent in force for this person and this recording, so no clone was made. Tick the consent, then press Create clone again.";
    }

    /// <summary>What to do while nobody has said whether the character is an adult or under 18.</summary>
    /// <param name="aPerson">The character.</param>
    /// <returns>The plain line.</returns>
    public static string ChooseFirst(Character aPerson)
        => $"You have not chosen yet whether {aPerson.Name.Trim()} is an adult or under 18. On Characters, press Bible on {aPerson.Name.Trim()}, choose Adult or Under 18 under Voice sample, then come back.";

    /// <summary>The part of a subject that marks a clone's recording by its bytes.</summary>
    public const string SoundMark = "#sound:";

    /// <summary>The part of a subject that marks the photo a likeness consent is for, by its bytes.</summary>
    public const string PhotoMark = "#photo:";

    /// <summary>The part of a subject that marks the recording on a character's card.</summary>
    public const string RecordingMark = "#voice:";

    /// <summary>
    /// Whether a reference looks like one that only the card, the photo panel or Voice studio's own form may write. A route that takes a reference as
    /// text refuses it, or a consent could be written past the age choice and the words that belong to it (third review of 31 Dec 2026). A photo's
    /// mark is reserved like the recordings' (REQ-FN-192): a likeness consent is for one person's photo, whose bytes the photo check itself hashes.
    /// </summary>
    /// <param name="aReference">The reference as it was sent.</param>
    /// <returns>True when it is reserved.</returns>
    public static bool IsReserved(string? aReference) => aReference is not null
        && (aReference.Contains(SoundMark, StringComparison.OrdinalIgnoreCase) || aReference.Contains(RecordingMark, StringComparison.OrdinalIgnoreCase)
            || aReference.Contains(PhotoMark, StringComparison.OrdinalIgnoreCase));

    /// <summary>A voice consent of a character still counts: the choice has not changed since, and nothing as new or newer took one back.</summary>
    private async Task<bool> StillCountsAsync(string aUserId, Character aPerson, DateTime aGivenUtc, CancellationToken aCancellationToken)
    {
        var vOwn = TechieRagSafety.SubjectOf(aPerson);
        var vName = aPerson.Name.Trim();
        var vTakenBack = new[]
        {
            await LatestWithdrawalAsync(aUserId, [vOwn, vName, TechieRagSafety.VoiceStudioSubject(vName), aPerson.IdentityEmbedding ?? string.Empty], aCancellationToken).ConfigureAwait(false),
            await aConsents.LatestWithdrawalForAnyRecordingAsync(aUserId, vOwn, aCancellationToken).ConfigureAwait(false),
            await aVoiceConsents.LatestWithdrawalForAnyRecordingAsync(aUserId, vOwn, aCancellationToken).ConfigureAwait(false),
        }.Max();
        return !(aPerson.AgeChosenUtc >= aGivenUtc) && !(vTakenBack >= aGivenUtc);
    }

    /// <summary>The latest record over the subjects in the general consent table; of two at one moment the withdrawal counts.</summary>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aSubjects">The subjects.</param>
    /// <param name="aModality">Face or voice.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>Whether it grants, and when; null when there is none.</returns>
    public async Task<(bool Granted, DateTime CreatedUtc)?> LatestAsync(string aUserId, IReadOnlyList<string> aSubjects, ConsentModality aModality, CancellationToken aCancellationToken = default)
    {
        (bool Granted, DateTime CreatedUtc)? vBest = null;
        foreach (var vSubject in aSubjects.Where(aOne => !string.IsNullOrWhiteSpace(aOne)).Distinct(StringComparer.Ordinal))
        {
            if (await aConsents.LatestAsync(aUserId, vSubject, aModality, aCancellationToken).ConfigureAwait(false) is { } vOne
                && (vBest is not { } vNow || vOne.CreatedUtc > vNow.CreatedUtc || (vOne.CreatedUtc == vNow.CreatedUtc && !vOne.Granted)))
            {
                vBest = vOne;
            }
        }

        return vBest;
    }

    /// <summary>When a voice consent was last taken back under any of the subjects, whatever was recorded after it.</summary>
    private async Task<DateTime?> LatestWithdrawalAsync(string aUserId, IReadOnlyList<string> aSubjects, CancellationToken aCancellationToken)
    {
        DateTime? vLast = null;
        foreach (var vSubject in aSubjects.Where(aOne => !string.IsNullOrWhiteSpace(aOne)).Distinct(StringComparer.Ordinal))
        {
            var vOne = await aConsents.LatestWithdrawalAsync(aUserId, vSubject, ConsentModality.Voice, aCancellationToken).ConfigureAwait(false);
            var vTwo = await aVoiceConsents.LatestWithdrawalAsync(aUserId, vSubject, aCancellationToken).ConfigureAwait(false);
            vLast = new[] { vLast, vOne, vTwo }.Max();
        }

        return vLast;
    }
}
