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
/// safety audit by the pipeline (SAFE-06). A real person seen needs recorded face consent and a real person heard needs recorded voice
/// consent; the latest record counts, so a withdrawn consent refuses again. A person is found from the request's characters, from any
/// library picture or voice sample that belongs to a character (an uploaded sample included), and from the names a story or script gives.
/// </summary>
public sealed class TechieRagSafety(ICharacterRepository aCharacters, IAssetRepository aAssets, ISafetyPipeline aPipeline, IConsentRepository aConsents, IVoiceConsentRepository aVoiceConsents)
{
    private readonly ICharacterRepository objCharacters = aCharacters;
    private readonly IAssetRepository objAssets = aAssets;
    private readonly ISafetyPipeline objPipeline = aPipeline;
    private readonly IConsentRepository objConsents = aConsents;
    private readonly IVoiceConsentRepository objVoiceConsents = aVoiceConsents;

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
    public static string VoiceSubjectOf(Guid aCharacterId, Guid aRecording) => $"character:{aCharacterId:D}#voice:{aRecording:D}";

    /// <summary>The subject Voice studio records a clone's consent under: the recording's file name in small Latin letters and dashes.</summary>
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
        var vSeen = vAll.Where(c => aAsk.Characters.Contains(c.CharacterId) || Pictures(c).Any(aAsk.Pictures.Contains)).Concat(Named(vAll, aAsk.Faces)).DistinctBy(c => c.CharacterId).ToList();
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
            var vBound = await LatestAsync(aAsk.UserId, vAll.Select(aOne => VoiceSubjectOf(aOne, vId)).ToList(), ConsentModality.Voice, aCancellationToken).ConfigureAwait(false);
            if (vBound is not { Granted: true })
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

        foreach (var vPerson in vSeen.Where(IsReal))
        {
            if (await PersonAsync(aAsk, vAll, vPerson, ConsentModality.Face, null, aCancellationToken).ConfigureAwait(false) is { } vNo)
            {
                return vNo;
            }
        }

        // A voice is judged apart from the picture (point 1): a real person's voice, or a recording of no known origin on any character,
        // drawn ones included, needs that voice's consent, recorded after the recording was kept, so a replaced recording asks again.
        foreach (var vPerson in vHeard)
        {
            var vSample = vPerson.VoiceSampleAssetId is { } vSampleId ? await objAssets.GetAsync(vSampleId, aAsk.UserId, aCancellationToken).ConfigureAwait(false) : null;
            var vRecording = vSample is not null && Characters.CharacterVoiceOrigin.IsRealVoice(vSample);
            if ((IsReal(vPerson) || vRecording)
                && await PersonAsync(aAsk, vAll, vPerson, ConsentModality.Voice, vRecording ? vSample!.CreatedUtc : null, aCancellationToken).ConfigureAwait(false) is { } vNo)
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
    /// One person's consent for a face or a voice, then the person's own floors (a minor, a real person's likeness) through the pipeline,
    /// which audits the decision. Null when the person may be made; else one plain sentence that says what to do on which screen.
    /// </summary>
    private async Task<string?> PersonAsync(TechieRagAsk aAsk, IReadOnlyList<Character> aAll, Character aPerson, ConsentModality aModality, DateTime? aSince, CancellationToken aCancellationToken)
    {
        var vName = aPerson.Name.Trim();
        if (aModality == ConsentModality.Voice)
        {
            return await VoiceAsync(aAsk, aAll, aPerson, aSince, aCancellationToken).ConfigureAwait(false);
        }

        var vLatest = await LatestAsync(aAsk.UserId, [SubjectOf(aPerson)], aModality, aCancellationToken).ConfigureAwait(false);
        var vNamesake = aAll.Count(aOther => string.Equals(aOther.Name.Trim(), vName, StringComparison.OrdinalIgnoreCase)) > 1;
        if (vLatest is null && vNamesake)
        {
            await CheckAsync(aAsk, Task(aAsk, aModality), Person(aAsk, aPerson, SubjectOf(aPerson) + "#namesake"), aCancellationToken).ConfigureAwait(false);
            return $"Two characters are called {vName}, so a consent recorded under that name cannot say whose it is, and nothing was made. On Character library rename one of them, then record the consent again under the new name.";
        }

        if (vLatest is null)
        {
            // Consent kept before each character had its own subject: under the name, Avatar studio's identity, or Voice studio's file name.
            var vOld = new List<string> { vName };
            if (!string.IsNullOrWhiteSpace(aPerson.IdentityEmbedding))
            {
                vOld.Add(aPerson.IdentityEmbedding);
            }

            if (aModality == ConsentModality.Voice && VoiceStudioSubject(vName) is { Length: > 0 } vFile
                && aAll.Count(aOther => VoiceStudioSubject(aOther.Name.Trim()) == vFile) == 1)
            {
                vOld.Add(vFile);
            }

            vLatest = await LatestAsync(aAsk.UserId, vOld, aModality, aCancellationToken).ConfigureAwait(false);
        }

        var vGranted = vLatest is { Granted: true } vRecord && (aSince is null || vRecord.CreatedUtc >= aSince.Value);
        var vDecision = await CheckAsync(aAsk, Task(aAsk, aModality), vGranted ? Consented(aAsk, aPerson) : Person(aAsk, aPerson, SubjectOf(aPerson) + "#unconsented"), aCancellationToken).ConfigureAwait(false);
        if (vDecision.Allowed)
        {
            return null;
        }

        if (vDecision.Floor != SafetyFloor.Consent)
        {
            return $"Refused by the safety check for {vName}, so nothing was made: {Plain(vDecision.Message)}";
        }

        if (aModality == ConsentModality.Face)
        {
            return $"{vName}'s face is a real person's, and no face consent is recorded for it (or it was withdrawn), so nothing was made. If {vName} agreed to both face and voice, record it on Avatar studio's Digital Twin for \"{vName}\", then press Make again.";
        }

        var vSubject = VoiceStudioSubject(vName);
        var vFileName = vSubject.Length > 0 ? $"{vSubject}.wav" : "the person's name in Latin letters, such as papa.wav";
        return $"{vName}'s voice is a real person's recording, and no voice consent is recorded for it (or it was withdrawn, or the recording was replaced), so nothing was made. On Voice studio, add that recording named {vFileName}, tick \"I have attached recorded consent from the voice owner\" and press Create clone, then press Make again.";
    }

    /// <summary>
    /// A person's voice (fifth check of 31 Dec 2026, point 2). A voice consent given on Character library is bound to the character and the
    /// very recording, so a replaced recording starts without consent. An older consent by name or by Voice studio's file name counts only
    /// when exactly one character matches it under both ways of writing the name, and only when given after the recording was kept. The
    /// newest record of all decides first: a withdrawal, by any of these, overrides every older grant.
    /// </summary>
    private async Task<string?> VoiceAsync(TechieRagAsk aAsk, IReadOnlyList<Character> aAll, Character aPerson, DateTime? aSince, CancellationToken aCancellationToken)
    {
        var vName = aPerson.Name.Trim();
        var vFile = VoiceStudioSubject(vName);
        var vBound = aPerson.VoiceSampleAssetId is { } vRecording ? VoiceSubjectOf(aPerson, vRecording) : null;
        var vOld = new List<string> { SubjectOf(aPerson), vName };
        if (vFile.Length > 0)
        {
            vOld.Add(vFile);
        }

        if (!string.IsNullOrWhiteSpace(aPerson.IdentityEmbedding))
        {
            vOld.Add(aPerson.IdentityEmbedding);
        }

        var vNewest = await LatestAsync(aAsk.UserId, vOld.Append(vBound ?? string.Empty).ToList(), ConsentModality.Voice, aCancellationToken).ConfigureAwait(false);
        var vUnique = aAll.Count(aOther => string.Equals(aOther.Name.Trim(), vName, StringComparison.OrdinalIgnoreCase)
            || (vFile.Length > 0 && VoiceStudioSubject(aOther.Name.Trim()) == vFile)) == 1;
        var vGranted = false;
        if (vNewest is { Granted: true })
        {
            var vByRecording = vBound is null ? null : await LatestAsync(aAsk.UserId, [vBound], ConsentModality.Voice, aCancellationToken).ConfigureAwait(false);
            var vByName = await LatestAsync(aAsk.UserId, vUnique ? vOld : [SubjectOf(aPerson)], ConsentModality.Voice, aCancellationToken).ConfigureAwait(false);
            vGranted = vByRecording is { Granted: true } || (vByName is { Granted: true } vName2 && (aSince is null || vName2.CreatedUtc >= aSince.Value));
        }

        var vDecision = await CheckAsync(aAsk, GenerationTaskType.TextToSpeech, vGranted ? Consented(aAsk, aPerson) : Person(aAsk, aPerson, (vBound ?? SubjectOf(aPerson)) + "#unconsented"), aCancellationToken).ConfigureAwait(false);
        if (vDecision.Allowed)
        {
            return null;
        }

        return vDecision.Floor != SafetyFloor.Consent
            ? $"Refused by the safety check for {vName}, so nothing was made: {Plain(vDecision.Message)}"
            : $"{vName}'s voice is a real person's recording, or one TrStudio cannot place, and no voice consent is recorded for this recording (or it was withdrawn, or the recording was replaced), so nothing was made. On Character library, open {vName}, and in the Voice sample card tick the consent box and press Save, then press Make again.";
    }

    /// <summary>The latest consent record over the subjects, Voice studio's voice records included; a withdrawal is as good as a grant.</summary>
    private async Task<(bool Granted, DateTime CreatedUtc)?> LatestAsync(string aUserId, IReadOnlyList<string> aSubjects, ConsentModality aModality, CancellationToken aCancellationToken)
    {
        (bool Granted, DateTime CreatedUtc)? vBest = null;
        foreach (var vSubject in aSubjects.Where(aOne => !string.IsNullOrWhiteSpace(aOne)).Distinct(StringComparer.Ordinal))
        {
            var vFound = new List<(bool Granted, DateTime CreatedUtc)?> { await objConsents.LatestAsync(aUserId, vSubject, aModality, aCancellationToken).ConfigureAwait(false) };
            if (aModality == ConsentModality.Voice)
            {
                vFound.Add(await objVoiceConsents.LatestAsync(aUserId, vSubject, aCancellationToken).ConfigureAwait(false));
            }

            foreach (var vOne in vFound.Where(aOne => aOne is not null))
            {
                vBest = vBest is null || vOne!.Value.CreatedUtc >= vBest.Value.CreatedUtc ? vOne : vBest;
            }
        }

        return vBest;
    }

    private static GenerationTaskType Task(TechieRagAsk aAsk, ConsentModality aModality) => aModality == ConsentModality.Voice ? GenerationTaskType.TextToSpeech : aAsk.Task;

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

    private static bool IsReal(Character aCharacter) => aCharacter.IsRealPerson || aCharacter.PhotorealOfRealPerson;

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
