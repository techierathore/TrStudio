using System.Text.Json;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>What a TechieRag request carries, for the safety check.</summary>
public sealed record TechieRagAsk(string UserId, string ModelId, GenerationTaskType Task, string Prompt)
{
    /// <summary>Library pictures the request uses.</summary>
    public IReadOnlyCollection<Guid> Pictures { get; init; } = [];

    /// <summary>Library voice samples the request uses, kept or picked as files.</summary>
    public IReadOnlyCollection<Guid> Voices { get; init; } = [];

    /// <summary>Characters the request names.</summary>
    public IReadOnlyCollection<Guid> Characters { get; init; } = [];

    /// <summary>Characters heard, by the card the request uses (Episodes knows the very card it made the speaker from).</summary>
    public IReadOnlyCollection<Guid> SpeakerCharacters { get; init; } = [];

    /// <summary>People seen, by name (a story or a script names its people).</summary>
    public IReadOnlyCollection<string> Faces { get; init; } = [];

    /// <summary>People heard, by name.</summary>
    public IReadOnlyCollection<string> Speakers { get; init; } = [];

    /// <summary>The episode's or the cartoon's title: Character library keeps a person as "Name (Title)" or "Name".</summary>
    public string? Title { get; init; }

    /// <summary>Whose face an uploaded photo of the request is.</summary>
    public string? FaceOf { get; init; }

    /// <summary>Whose voice an uploaded recording of the request is.</summary>
    public string? VoiceOf { get; init; }
}

/// <summary>
/// The safety check every TechieRag request passes before anything is made (Codex review of 30 Dec 2026, finding 1): the same
/// non-disableable floors the job spine runs on every other model (SAFE-01 to SAFE-05, JobOrchestrator), each decision written to the
/// safety audit by the pipeline (SAFE-06). A real person seen needs recorded face consent and a real person's recording heard needs recorded
/// voice consent (CharacterVoiceRule, the rule of the Voice sample card); a withdrawn consent refuses again. A person is found from the request's characters, from any
/// library picture or voice sample that belongs to a character (an uploaded sample included), and from the names a story or script gives.
/// </summary>
public sealed class TechieRagSafety(ICharacterRepository aCharacters, IAssetRepository aAssets, ISafetyPipeline aPipeline, IConsentRepository aConsents, Characters.CharacterVoiceRule aVoiceRule)
{
    private readonly ICharacterRepository objCharacters = aCharacters;
    private readonly IAssetRepository objAssets = aAssets;
    private readonly ISafetyPipeline objPipeline = aPipeline;
    private readonly Characters.CharacterVoiceRule objVoiceRule = aVoiceRule;
    private readonly Characters.CharacterLikenessRule objLikenessRule = new(aAssets, aConsents, aCharacters);

    /// <summary>
    /// The character's own consent subject, one per character (check of 31 Dec 2026, point 2): two people of one name never share it. A
    /// record under it decides; consent recorded under the name (or Avatar studio's identity) counts only while one character has that name.
    /// </summary>
    /// <param name="aCharacter">The character.</param>
    /// <returns>The subject reference.</returns>
    public static string SubjectOf(Character aCharacter) => $"character:{aCharacter.CharacterId:D}";

    /// <summary>The subject a voice consent given on Character library is bound to: this character and this very recording.</summary>
    /// <param name="aCharacter">The character.</param>
    /// <param name="aRecording">The recording's asset id.</param>
    /// <returns>The subject reference.</returns>
    public static string VoiceSubjectOf(Character aCharacter, Guid aRecording) => VoiceSubjectOf(aCharacter.CharacterId, aRecording);

    /// <summary>The subject a voice consent is bound to, from the ids.</summary>
    /// <param name="aCharacterId">The character.</param>
    /// <param name="aRecording">The recording's asset id.</param>
    /// <returns>The subject reference.</returns>
    public static string VoiceSubjectOf(Guid aCharacterId, Guid aRecording) => $"character:{aCharacterId:D}{Characters.CharacterVoiceRule.RecordingMark}{aRecording:D}";

    /// <summary>
    /// The subject Voice studio recorded a clone's consent under until 31 Dec 2026: the recording's file name in small Latin letters and dashes.
    /// Only a withdrawal under it still counts.
    /// </summary>
    /// <param name="aName">The file's name without its ending.</param>
    /// <returns>The subject, empty when the name has no Latin letter or digit.</returns>
    public static string VoiceStudioSubject(string aName) =>
        System.Text.RegularExpressions.Regex.Replace(aName.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');

    /// <summary>Runs the floors; a refusal is one plain line and nothing may be made.</summary>
    /// <param name="aAsk">The request.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The plain refusal, or null when the request may go.</returns>
    public async Task<string?> RefusalAsync(TechieRagAsk aAsk, CancellationToken aCancellationToken)
    {
        var vAll = await objCharacters.ListAsync(aAsk.UserId, aCancellationToken).ConfigureAwait(false);

        // A picture made here says in its own record whom it shows and from which photo, also a second person the request cannot name (BRD-379).
        var vRecorded = await RecordedAsync(aAsk, aCancellationToken).ConfigureAwait(false);
        if (vRecorded.FirstOrDefault(aOne => aOne.IsReal && vAll.All(aPerson => aPerson.CharacterId != aOne.CharacterId)) is { } vGone)
        {
            await CheckAsync(aAsk, aAsk.Task, Upload(aAsk, $"character:{vGone.CharacterId:D}#unconsented"), aCancellationToken).ConfigureAwait(false);
            return "This request uses a picture or a clip of a real person who is no longer in Characters, so nobody's agreement covers it and nothing was made. Choose another one.";
        }

        var vShown = aAsk.Characters.Concat(vRecorded.Select(aOne => aOne.CharacterId)).ToHashSet();

        var vSeen = vAll.Where(c => vShown.Contains(c.CharacterId) || Pictures(c).Any(aAsk.Pictures.Contains)).Concat(Named(vAll, aAsk.Faces)).DistinctBy(c => c.CharacterId).ToList();
        var vHeard = vAll.Where(c => aAsk.SpeakerCharacters.Contains(c.CharacterId) || (c.VoiceSampleAssetId is { } vVoice && aAsk.Voices.Contains(vVoice))).Concat(Named(vAll, aAsk.Speakers)).DistinctBy(c => c.CharacterId).ToList();
        var vOwned = vAll.SelectMany(c => Pictures(c).Concat(c.VoiceSampleAssetId is { } vKept ? [vKept] : Array.Empty<Guid>())).ToHashSet();
        var vPhotoCount = await UploadsAsync(aAsk.UserId, aAsk.Pictures.Where(aId => !vOwned.Contains(aId)), aCancellationToken).ConfigureAwait(false);
        var vPhotos = vPhotoCount > 0;

        // Astra check of 31 Dec 2026: every uploaded photo is a person of its own, and the screen names one person, so a second photo of
        // nobody's character would pass on the first person's consent. It is refused instead.
        if (vPhotoCount > 1)
        {
            return $"You added {vPhotoCount} photos that belong to no character, and each may be a different person with their own consent, so nothing was made. Add each person as a character with their recorded consent and pick the characters, or use one photo and write whose it is.";
        }

        // Fifth check of 31 Dec 2026, point 1: every voice asset is judged by the one rule (CharacterVoiceOrigin), whoever it belongs to now. A
        // recording on no character, an earlier one replaced on a character included, goes only with consent given for that very recording.
        var vRecordings = false;
        foreach (var vId in aAsk.Voices.Where(aId => !vOwned.Contains(aId)).Distinct())
        {
            if (await objAssets.GetAsync(vId, aAsk.UserId, aCancellationToken).ConfigureAwait(false) is not { } vAsset || !Characters.CharacterVoiceOrigin.IsRealVoice(vAsset))
            {
                continue;
            }

            vRecordings = true;
            var vAllowed = false;
            foreach (var vOwner in vAll)
            {
                // The consent must be for this very recording and still in force for the owner of the voice.
                vAllowed |= (await objVoiceRule.JudgeAsync(aAsk.UserId, vOwner, vAsset, aCancellationToken).ConfigureAwait(false)).GivenUtc is not null;
            }

            if (!vAllowed)
            {
                await CheckAsync(aAsk, GenerationTaskType.TextToSpeech, Upload(aAsk, $"recording:{vId:D}#unconsented"), aCancellationToken).ConfigureAwait(false);
                return "A voice recording you picked belongs to no character, so TrStudio cannot tell whose voice it is, and nothing was made. On Character library, open the person's character, pick the recording in its Voice sample card and give the consent there, then pick that character.";
            }
        }
        var vPeople = vSeen.Concat(vHeard).DistinctBy(c => c.CharacterId).ToList();

        // The whole request once, as every job: the prompt and what its people are (a minor, an adult, synthetic).
        var vGeneral = await CheckAsync(aAsk, aAsk.Task, new Dictionary<string, object?>
        {
            ["prompt"] = aAsk.Prompt,
            ["depictsMinor"] = vPeople.Any(c => c.DepictsMinor),
            ["photorealOfRealPerson"] = vPeople.Any(c => c.PhotorealOfRealPerson),
            ["synthetic"] = !vPeople.Any(IsReal) && !vPhotos && !vRecordings,
            ["adult"] = vPeople.Count == 0 || vPeople.All(c => c.IsAdult),
        }, aCancellationToken).ConfigureAwait(false);
        if (!vGeneral.Allowed)
        {
            return $"Refused by the safety check, so nothing was made: {Plain(vGeneral.Message)}";
        }

        // The very photo decides, not only the person (REQ-FN-192): a photo in the request shows its person as they are, whatever the look on the card.
        var vPhotosShown = await PhotosAsync(aAsk, vAll, aCancellationToken).ConfigureAwait(false);
        bool IsShown(Character aPerson) => vPhotosShown.Any(aPhoto => aPhoto.Owners.Contains(aPerson.CharacterId)) || vRecorded.Any(aOne => aOne.PhotoHash.Length > 0 && aOne.CharacterId == aPerson.CharacterId);

        // A realistic likeness goes by the one rule of BRD-379 alone: Adult, and that person's agreement to this very photo. An older consent under
        // the name or the character does not count. A drawn character keeps the rule it had.
        foreach (var vPerson in vSeen.Where(aPerson => IsRealistic(aPerson) || IsReal(aPerson) || IsShown(aPerson)))
        {
            if (await (IsRealistic(vPerson) || IsShown(vPerson) ? LikenessAsync(aAsk, vPerson, aCancellationToken) : FaceAsync(aAsk, vAll, vPerson, aCancellationToken)).ConfigureAwait(false) is { } vNo)
            {
                return vNo;
            }
        }

        if (await PhotoAsync(aAsk, vAll, vSeen, vPhotosShown, aCancellationToken).ConfigureAwait(false) is { } vOtherPhoto)
        {
            return vOtherPhoto;
        }

        // What was made from an earlier photo is not covered by the agreement to the one that is there now.
        foreach (var vFrom in vRecorded.Where(aOne => aOne.PhotoHash.Length > 0))
        {
            var vPerson = vAll.First(aPerson => aPerson.CharacterId == vFrom.CharacterId);
            if (await objLikenessRule.JudgeAsync(vPerson, aAsk.UserId, aCancellationToken).ConfigureAwait(false) is not { FromPhoto: true, Allowed: true } vStands || vStands.PhotoHash != vFrom.PhotoHash)
            {
                await CheckAsync(aAsk, aAsk.Task, Person(aAsk, vPerson, SubjectOf(vPerson) + "#unconsented"), aCancellationToken).ConfigureAwait(false);
                return $"This request uses a picture or a clip of {vPerson.Name.Trim()} that was made from another photo than the one {vPerson.Name.Trim()} agreed to, so nothing was made. Make it again from the agreed photo.";
            }
        }

        // A voice is judged apart from the picture, by the one rule the Voice sample card uses too (CharacterVoiceRule): a recording, or a sample
        // of unknown origin, needs consent on any character, drawn ones included; a voice TrStudio made needs none, a real person's included.
        foreach (var vPerson in vHeard)
        {
            var vStanding = await objVoiceRule.JudgeAsync(aAsk.UserId, vPerson, aCancellationToken).ConfigureAwait(false);
            if (vStanding.NeedsConsent && await VoiceAsync(aAsk, vPerson, vStanding, aCancellationToken).ConfigureAwait(false) is { } vNo)
            {
                return vNo;
            }
        }

        // An uploaded photo or recording that belongs to no character is a real person's, as for a voice clone (VoiceCloneService): it needs a
        // named person and that person's recorded consent. Pictures and voices made in TrStudio, and characters' kept ones, are judged above.
        if (vPhotos)
        {
            var vFace = await CheckAsync(aAsk, aAsk.Task, Upload(aAsk, aAsk.FaceOf), aCancellationToken).ConfigureAwait(false);
            if (!vFace.Allowed)
            {
                return UploadRefusal(aAsk.FaceOf, "face", "photo", vFace);
            }
        }

        return null;
    }

    /// <summary>What is said when a real person of a job is gone, or has another photo, since the job was asked for.</summary>
    public const string ChangedLine = "A real person in this request was changed in Characters after it was started: they are no longer there, or another photo is. So nothing was made. Start it again.";

    /// <summary>A refusal that came when the engine had finished already: the result was made and is not kept.</summary>
    /// <param name="aLine">The refusal.</param>
    /// <returns>The line that says what really happened.</returns>
    public static string Late(string aLine) => aLine.Replace("nothing was made", "the result was not kept", StringComparison.Ordinal).Replace("Nothing was made", "The result was not kept", StringComparison.Ordinal);

    /// <summary>The same check for a job that was allowed before: also refused when a real person of it is gone or has another photo now, with a new agreement too.</summary>
    /// <param name="aAsk">The request.</param>
    /// <param name="aBefore">Whom it showed when it was asked for (<see cref="ShownAsync"/>).</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The plain refusal, or null when the job may go on.</returns>
    public async Task<string?> AgainAsync(TechieRagAsk aAsk, IReadOnlyList<Characters.DepictedPerson> aBefore, CancellationToken aCancellationToken)
        => await RefusalAsync(aAsk, aCancellationToken).ConfigureAwait(false)
            ?? (Characters.DepictedPeople.Changed(aBefore, await ShownAsync(aAsk, aCancellationToken).ConfigureAwait(false)) ? ChangedLine : null);

    /// <summary>
    /// Whom the request's pictures show, each real person with the photo it comes from: as their records say, and as the cards and the names of the request say
    /// now. A result made from them shows the same people.
    /// </summary>
    /// <param name="aAsk">The request.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The people.</returns>
    public async Task<IReadOnlyList<Characters.DepictedPerson>> ShownAsync(TechieRagAsk aAsk, CancellationToken aCancellationToken)
    {
        var vAll = await objCharacters.ListAsync(aAsk.UserId, aCancellationToken).ConfigureAwait(false);
        var vPeople = await RecordedAsync(aAsk, aCancellationToken).ConfigureAwait(false);
        var vPhotos = await PhotosAsync(aAsk, vAll, aCancellationToken).ConfigureAwait(false);
        foreach (var vPerson in vAll.Where(c => aAsk.Characters.Contains(c.CharacterId) || Pictures(c).Any(aAsk.Pictures.Contains)).Concat(Named(vAll, aAsk.Faces)).DistinctBy(c => c.CharacterId))
        {
            // A drawing of a real person is not their likeness, and words alone use no photo; the photo itself always is one, whatever the look on the card.
            var vStands = await objLikenessRule.JudgeAsync(vPerson, aAsk.UserId, aCancellationToken).ConfigureAwait(false);
            var vFromPhoto = vStands.FromPhoto && aAsk.Pictures.Count > 0 && (IsRealistic(vPerson) || vPhotos.Any(aPhoto => aPhoto.Owners.Contains(vPerson.CharacterId)));
            vPeople.Add(new(vPerson.CharacterId, vFromPhoto ? vStands.PhotoHash : string.Empty, vStands.FromPhoto));
        }

        return [.. vPeople.Distinct()];
    }

    private async Task<List<Characters.DepictedPerson>> RecordedAsync(TechieRagAsk aAsk, CancellationToken aCancellationToken)
    {
        var vPeople = new List<Characters.DepictedPerson>();
        foreach (var vId in aAsk.Pictures.Distinct())
        {
            vPeople.AddRange(Characters.DepictedPeople.Of(await objAssets.GetAsync(vId, aAsk.UserId, aCancellationToken).ConfigureAwait(false)));
        }

        return vPeople;
    }

    /// <summary>How many of the assets are files the owner uploaded (a photo or a recording), not ones TrStudio made.</summary>
    private async Task<int> UploadsAsync(string aUserId, IEnumerable<Guid> aAssets, CancellationToken aCancellationToken)
    {
        var vCount = 0;
        foreach (var vId in aAssets.Distinct())
        {
            var vAsset = await objAssets.GetAsync(vId, aUserId, aCancellationToken).ConfigureAwait(false);
            if (vAsset is not null && IsUpload(vAsset.ModelId))
            {
                vCount++;
            }
        }

        return vCount;
    }

    /// <summary>An uploaded file's model is "{purpose}-upload:{kind}" (DigitalTwinService) or "upload".</summary>
    public static bool IsUpload(string? aModelId) =>
        !string.IsNullOrWhiteSpace(aModelId) && (aModelId.Equals("upload", StringComparison.OrdinalIgnoreCase) || aModelId.Contains("-upload:", StringComparison.OrdinalIgnoreCase));

    private static Dictionary<string, object?> Upload(TechieRagAsk aAsk, string? aWho) => new()
    {
        ["prompt"] = aAsk.Prompt,
        ["isRealPerson"] = true,
        ["subjectReference"] = string.IsNullOrWhiteSpace(aWho) ? null : aWho.Trim(),
        ["adult"] = true,
    };

    private static string UploadRefusal(string? aWho, string aWhat, string aFile, SafetyDecision aDecision) =>
        aDecision.Floor != SafetyFloor.Consent
            ? $"Refused by the safety check, so nothing was made: {Plain(aDecision.Message)}"
            : string.IsNullOrWhiteSpace(aWho)
                ? $"The {aWhat} you added is a {aFile}, so it is a real person's: write whose {aWhat} it is and record their {aWhat} consent first, or pick a character or a {(aWhat == "voice" ? "voice made in Voice studio" : "picture made in TrStudio")}. Nothing was made."
                : $"No {aWhat} consent is recorded for {aWho.Trim()} (or it was withdrawn), so nothing was made. Record {aWho.Trim()}'s {aWhat} consent first, as for a voice clone.";

    private Task<SafetyDecision> CheckAsync(TechieRagAsk aAsk, GenerationTaskType aTask, Dictionary<string, object?> aParams, CancellationToken aCancellationToken) =>
        objPipeline.PreCheckAsync(new SafetyEvaluationContext
        {
            JobId = Guid.NewGuid(),
            UserId = aAsk.UserId,
            ModelId = aAsk.ModelId,
            Task = aTask,
            Tier = GenerationTier.Fast,
            ParamsJson = JsonSerializer.Serialize(aParams),
            SafetyClass = SafetyClass.SyntheticDefault,
        }, aCancellationToken);

    private static Dictionary<string, object?> Person(TechieRagAsk aAsk, Character aPerson, string aSubject) => new()
    {
        ["prompt"] = aAsk.Prompt,
        ["isRealPerson"] = true,
        ["subjectReference"] = aSubject,
        ["photorealOfRealPerson"] = aPerson.PhotorealOfRealPerson,
        ["depictsMinor"] = aPerson.DepictsMinor,
        ["adult"] = aPerson.IsAdult,
    };

    /// <summary>
    /// One person's consent for the face, then the person's own floors (a minor, a real person's likeness) through the pipeline, which audits
    /// the decision. Null when the person may be made; else one plain sentence that says what to do on which screen.
    /// </summary>
    private async Task<string?> FaceAsync(TechieRagAsk aAsk, IReadOnlyList<Character> aAll, Character aPerson, CancellationToken aCancellationToken)
    {
        var vName = aPerson.Name.Trim();
        var vLatest = await objVoiceRule.LatestAsync(aAsk.UserId, [SubjectOf(aPerson)], ConsentModality.Face, aCancellationToken).ConfigureAwait(false);
        var vNamesake = aAll.Count(aOther => string.Equals(aOther.Name.Trim(), vName, StringComparison.OrdinalIgnoreCase)) > 1;
        if (vLatest is null && vNamesake)
        {
            await CheckAsync(aAsk, aAsk.Task, Person(aAsk, aPerson, SubjectOf(aPerson) + "#namesake"), aCancellationToken).ConfigureAwait(false);
            return $"Two characters are called {vName}, so a consent recorded under that name cannot say whose it is, and nothing was made. On Character library rename one of them, then record the consent again under the new name.";
        }

        // Also what was recorded under the name or Avatar studio's identity, before each character had its own subject. It gives the consent
        // when there is no record of the character's own, and a newer withdrawal among them ends one (owner findings of 31 Dec 2026, point 2).
        var vByName = await objVoiceRule.LatestAsync(aAsk.UserId, [vName, aPerson.IdentityEmbedding ?? string.Empty], ConsentModality.Face, aCancellationToken).ConfigureAwait(false);
        if (vLatest is null || (vByName is { Granted: false } vTakenBack && vTakenBack.CreatedUtc >= vLatest.Value.CreatedUtc))
        {
            vLatest = vByName;
        }

        var vDecision = await CheckAsync(aAsk, aAsk.Task, vLatest is { Granted: true } ? Consented(aAsk, aPerson) : Person(aAsk, aPerson, SubjectOf(aPerson) + "#unconsented"), aCancellationToken).ConfigureAwait(false);
        if (vDecision.Allowed)
        {
            return null;
        }

        return vDecision.Floor != SafetyFloor.Consent
            ? $"Refused by the safety check for {vName}, so nothing was made: {Plain(vDecision.Message)}"
            : $"{vName}'s face is a real person's, and no face consent is recorded for it (or it was withdrawn), so nothing was made. If {vName} agreed to both face and voice, record it on Avatar studio's Digital Twin for \"{vName}\", then press Make again.";
    }

    private sealed record Photo(Guid AssetId, string Hash, IReadOnlyList<Guid> Owners);

    /// <summary>
    /// The request's pictures that are a real person's photo: kept as one, on a card as its photo, brought in for a realistic person's card, or the same bytes
    /// as a photo on a card. A picture TrStudio drew is none. An upload of nobody in Characters keeps its own rule (<see cref="TechieRagAsk.FaceOf"/>).
    /// </summary>
    private async Task<List<Photo>> PhotosAsync(TechieRagAsk aAsk, IReadOnlyList<Character> aAll, CancellationToken aCancellationToken)
    {
        var vFound = new List<Photo>();
        Dictionary<Guid, string>? vKnown = null;
        foreach (var vId in aAsk.Pictures.Distinct())
        {
            if (await objAssets.GetAsync(vId, aAsk.UserId, aCancellationToken).ConfigureAwait(false) is not { } vAsset)
            {
                continue;
            }

            var vOwners = aAll.Where(aPerson => Pictures(aPerson).Contains(vId)).ToList();
            var vHash = await objLikenessRule.HashAsync(vId, aAsk.UserId, aCancellationToken).ConfigureAwait(false);
            var vIsPhoto = vAsset.ModelId == Characters.CharacterLikenessRule.PhotoModelId || vOwners.Any(aPerson => aPerson.PhotoAssetId == vId
                || ((IsUpload(vAsset.ModelId) || vAsset.ModelId == Characters.CharacterLikenessRule.PictureModelId) && IsRealistic(aPerson) && IsReal(aPerson)));
            if (!vIsPhoto && (IsUpload(vAsset.ModelId) || vAsset.ModelId == Characters.CharacterLikenessRule.PictureModelId))
            {
                if (vKnown is null)
                {
                    vKnown = [];
                    foreach (var vPerson in aAll.Where(aPerson => aPerson.PhotoAssetId is not null))
                    {
                        vKnown[vPerson.CharacterId] = await objLikenessRule.HashAsync(vPerson.PhotoAssetId, aAsk.UserId, aCancellationToken).ConfigureAwait(false);
                    }
                }

                vIsPhoto = vHash.Length > 0 && vKnown.ContainsValue(vHash);
            }

            if (vIsPhoto)
            {
                vFound.Add(new Photo(vId, vHash, [.. vOwners.Select(aPerson => aPerson.CharacterId)]));
            }
        }

        return vFound;
    }

    /// <summary>
    /// Every photo in the request must be the very one its person agreed to. Another photo of the same person, a photo that was replaced, and the same
    /// photo on somebody else's card are each refused; so is a photo uploaded under the name of someone in Characters.
    /// </summary>
    private async Task<string?> PhotoAsync(TechieRagAsk aAsk, IReadOnlyList<Character> aAll, IReadOnlyList<Character> aSeen, IReadOnlyList<Photo> aPhotos, CancellationToken aCancellationToken)
    {
        foreach (var vPhoto in aPhotos)
        {
            // Whose card it is on decides; a photo on no card must be the one of a person the request names.
            var vPeople = aSeen.Where(aPerson => vPhoto.Owners.Count == 0 ? aAsk.Characters.Contains(aPerson.CharacterId) : vPhoto.Owners.Contains(aPerson.CharacterId)).ToList();
            var vAgreed = vPeople.Count > 0 && vPhoto.Hash.Length > 0;
            foreach (var vPerson in vPeople)
            {
                vAgreed &= await objLikenessRule.JudgeAsync(vPerson, aAsk.UserId, aCancellationToken).ConfigureAwait(false) is { FromPhoto: true, Allowed: true } vStands && vStands.PhotoHash == vPhoto.Hash;
            }

            if (!vAgreed)
            {
                var vWho = vPeople.FirstOrDefault();
                await CheckAsync(aAsk, aAsk.Task, vWho is null ? Upload(aAsk, $"photo:{vPhoto.AssetId:D}#unconsented") : Person(aAsk, vWho, SubjectOf(vWho) + "#unconsented"), aCancellationToken).ConfigureAwait(false);
                return vWho is null
                    ? "A photo in this request is a real person's, and it is on nobody's card in Characters now, so nobody's agreement covers it and nothing was made. Pick the person in Characters."
                    : $"This request uses a photo of {vWho.Name.Trim()} that is not the one {vWho.Name.Trim()} agreed to, so nothing was made. Pick the agreed photo, or record on Characters that {vWho.Name.Trim()} agreed to this one.";
            }
        }

        // Somebody in Characters is agreed for on their card and for one photo; a name typed beside an upload is no way around it.
        if (!string.IsNullOrWhiteSpace(aAsk.FaceOf) && Named(aAll, [aAsk.FaceOf.Trim()]).FirstOrDefault(IsReal) is { } vNamed && await UploadsAsync(aAsk.UserId, aAsk.Pictures.Where(aId => !aAll.Any(aPerson => Pictures(aPerson).Contains(aId))), aCancellationToken).ConfigureAwait(false) > 0)
        {
            await CheckAsync(aAsk, aAsk.Task, Person(aAsk, vNamed, SubjectOf(vNamed) + "#unconsented"), aCancellationToken).ConfigureAwait(false);
            return $"{vNamed.Name.Trim()} is in Characters, and the agreement there is for one photo, so the photo you added was not used and nothing was made. Pick {vNamed.Name.Trim()}'s own photo from Characters.";
        }

        return null;
    }

    /// <summary>
    /// The realistic likeness of one person, read again from the store each time: when the job is asked for and once more after the queue lets it in.
    /// The refusal is written to the safety audit by the pipeline, and nothing the pipeline answers can turn it into a yes.
    /// </summary>
    private async Task<string?> LikenessAsync(TechieRagAsk aAsk, Character aPerson, CancellationToken aCancellationToken)
    {
        // JudgeAsync is what CharacterLikenessRule.RefusalAsync asks; it also says whether this is a real person at all.
        var vStanding = await objLikenessRule.JudgeAsync(aPerson, aAsk.UserId, aCancellationToken).ConfigureAwait(false);
        if (!vStanding.FromPhoto)
        {
            return null;
        }

        var vDecision = await CheckAsync(aAsk, aAsk.Task, vStanding.Allowed ? Consented(aAsk, aPerson) : Person(aAsk, aPerson, SubjectOf(aPerson) + "#unconsented"), aCancellationToken).ConfigureAwait(false);
        return !vStanding.Allowed ? $"{vStanding.Line} Nothing was made."
            : vDecision.Allowed ? null
            : $"Refused by the safety check for {aPerson.Name.Trim()}, so nothing was made: {Plain(vDecision.Message)}";
    }

    private static bool IsRealistic(Character aCharacter) => aCharacter.Realism == CharacterRealism.Photoreal || aCharacter.PhotorealOfRealPerson;

    /// <summary>A person's recording (<see cref="Characters.CharacterVoiceRule"/> said it needs consent), then the person's own floors through the pipeline.</summary>
    private async Task<string?> VoiceAsync(TechieRagAsk aAsk, Character aPerson, Characters.CharacterVoiceStanding aStanding, CancellationToken aCancellationToken)
    {
        var vName = aPerson.Name.Trim();
        var vSubject = VoiceSubjectOf(aPerson, aPerson.VoiceSampleAssetId!.Value);
        var vDecision = await CheckAsync(aAsk, GenerationTaskType.TextToSpeech, aStanding.GivenUtc is not null ? Consented(aAsk, aPerson) : Person(aAsk, aPerson, vSubject + "#unconsented"), aCancellationToken).ConfigureAwait(false);
        if (vDecision.Allowed)
        {
            return null;
        }

        return vDecision.Floor != SafetyFloor.Consent
            ? $"Refused by the safety check for {vName}, so nothing was made: {Plain(vDecision.Message)}"
            : aStanding.Age == CharacterAge.NotChosen
            ? $"{vName}'s voice is a real person's recording, or one TrStudio cannot place, and you have not chosen yet whether {vName} is an adult or under 18, so nothing was made. On Character library, open {vName}, choose Adult or Under 18 in the Voice sample card, give the voice consent there, then press Make again."
            : $"{vName}'s voice is a real person's recording, or one TrStudio cannot place, and no voice consent is recorded for this recording (or it was withdrawn, or the recording was replaced), so nothing was made. On Character library, open {vName}, and in the Voice sample card tick the consent box and press Save, then press Make again.";
    }

    /// <summary>A person whose consent is recorded: the consent floor is passed, a real person's other floors still run.</summary>
    private static Dictionary<string, object?> Consented(TechieRagAsk aAsk, Character aPerson) => new()
    {
        ["prompt"] = aAsk.Prompt,
        ["isRealPerson"] = false,
        ["photorealOfRealPerson"] = true,
        ["depictsMinor"] = aPerson.DepictsMinor,
        ["adult"] = aPerson.IsAdult,
    };

    /// <summary>The pipeline's message without its rule codes.</summary>
    private static string Plain(string aMessage) =>
        System.Text.RegularExpressions.Regex.Replace(aMessage.Replace("Blocked — ", string.Empty, StringComparison.Ordinal), @"\s*\((SAFE|F|BRD)-[^)]*\)", string.Empty).Trim();

    private static bool IsReal(Character aCharacter) => Characters.CharacterLikenessRule.IsRealPerson(aCharacter);

    /// <summary>The characters the names mean, found the one way the cast finds them (CartoonCast.Match).</summary>
    private static IEnumerable<Character> Named(IReadOnlyList<Character> aLibrary, IReadOnlyCollection<string> aNames) =>
        aNames.Where(aName => !string.IsNullOrWhiteSpace(aName)).SelectMany(aName => TrStudio.Engine.Domain.Cartoons.CartoonCast.Match(aLibrary, aName));

    private static IEnumerable<Guid> Pictures(Character aCharacter)
    {
        if (aCharacter.PhotoAssetId is { } vPhoto)
        {
            yield return vPhoto;
        }

        List<string>? vReferences;
        try
        {
            vReferences = JsonSerializer.Deserialize<List<string>>(string.IsNullOrWhiteSpace(aCharacter.ReferenceAssetsJson) ? "[]" : aCharacter.ReferenceAssetsJson);
        }
        catch (JsonException)
        {
            vReferences = null;
        }

        foreach (var vReference in vReferences ?? [])
        {
            if (Guid.TryParse(vReference, out var vId))
            {
                yield return vId;
            }
        }
    }
}
