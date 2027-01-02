using System.Text.Json;
using System.Text.RegularExpressions;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Film.Local;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Film;

/// <summary>The single-shot projection of a sequence for a reference-to-video model.</summary>
internal sealed record FilmTake(string Direction, List<string> Pictures, IReadOnlyDictionary<string, CartoonPerson> Cast)
{
    /// <summary>What the first picture shows, what the action changes, the small reaction after it, and the movement.</summary>
    public FilmMoment Moment { get; init; } = new("", "", "", "");

    /// <summary>What the picture shows of one speaker drawn alone, without picture numbers.</summary>
    public string Alone { get; init; } = "";

    /// <summary>The picture of the place, or null.</summary>
    public string? Place { get; init; }

    /// <summary>Whose likeness each picture shows, by the name the story uses; null for a place or a thing.</summary>
    public IReadOnlyList<string?> Shown { get; init; } = [];
}

public sealed partial class FilmPlanner
{
    private const string SettingsKey = "Film:Settings";

    public async Task<FilmSettings> SettingsAsync(CancellationToken aStop)
    {
        var vJson = objStore is null ? null : await objStore.GetAsync(SettingsKey, aStop);
        return string.IsNullOrWhiteSpace(vJson) ? new() : JsonSerializer.Deserialize<FilmSettings>(vJson) ?? new();
    }

    public Task SaveSettingsAsync(FilmSettings aSettings, CancellationToken aStop)
    {
        aSettings.Validate();
        return objStore!.SetAsync(SettingsKey, JsonSerializer.Serialize(aSettings), aStop);
    }

    private static bool IsKept(FilmSubject aSubject) => aSubject.Cartoon && aSubject.Name.StartsWith("character_", StringComparison.Ordinal);
    public static string Key(string aOwner, Guid aRun) => $"{aOwner}:production:{aRun:N}";

    internal static Dictionary<string, string> CharacterNames(CartoonStory aStory)
    {
        var vNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var vPerson in aStory.Scenes.SelectMany(aScene => aScene.People).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var vSlug = Regex.Replace(vPerson.ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
            if (vSlug.Length is 0 or > 60 || vNames.ContainsValue("character_" + vSlug))
                vSlug = "person_" + (vNames.Count + 1);
            vNames.Add(vPerson, "character_" + vSlug);
        }
        return vNames;
    }

    /// <summary>Only the age goes along in words. The pictures carry the rest: words about clothes pull the camera back, and words about a people add marks and jewellery.</summary>
    internal static string Age(string aPerson, string aLook)
        => Regex.Match(aLook, @"\b(?<age>\d{1,3})[- ]years?[- ]old|\b(?:aged?|(?:wom[ae]n|m[ae]n|lady|gentleman|person|adult|girl|boy|child|mother|father|grandmother|grandfather)\s+of)\s+(?<age>\d{1,3})\b", RegexOptions.IgnoreCase) is { Success: true } vAge
            ? $"{aPerson} is {vAge.Groups["age"].Value} years old. " : string.Empty;

    /// <summary>Takes out what turns the head or the eyes away and says that the face is to the camera.</summary>
    internal static string FacingCamera(string aOpening, bool aToSomeone = false)
        => Regex.Replace(aOpening, @",?\s*\b(with\s+)?(her|his|their|the)\s+(head|eyes|gaze|face)\b(?=[^,.]*\b(down|lowered|turned|tipped|bowed|away|towards?)\b)[^,.]*?(?=,|\.|\s+and\b)", "", RegexOptions.IgnoreCase).Trim()
            + (aToSomeone ? " The head is upright, the face is turned to the camera and the eyes look a little past it." : " The head is upright, the face is turned straight to the camera and the eyes look into the lens.");

    /// <summary>A thing named in the person's own look, such as glasses or a hat, is something they wear.</summary>
    internal static bool IsWorn(string aProp, string aLook)
        => aProp.Split('_').Skip(1).Where(aWord => aWord.Length > 2).LastOrDefault() is { } vThing
            && Regex.IsMatch(aLook, $@"\b{Regex.Escape(vThing)}\b", RegexOptions.IgnoreCase);

    /// <summary>The story as the writer reads it.</summary>
    internal static string Input(CartoonStory aStory, bool aCartoon, IReadOnlyDictionary<string, string> aNames, Func<string, string> aLook)
    {
        string Visual(string aText) => FilmLook.Visual(aText, aCartoon);
        return JsonSerializer.Serialize(new
        {
            title = aStory.Title, language = aStory.Language,
            characters = aNames.Select(aPerson => new { name = aPerson.Key, sheet = aPerson.Value, appearance = Visual(aLook(aPerson.Key)) }),
            scenes = aStory.Scenes.Select(aScene => new
            {
                people = aScene.People, place = Visual(aScene.Place), hands = Visual(aScene.Hands), props = Visual(aScene.Props),
                action = Visual(aScene.Action), seconds = aScene.Seconds, lines = aScene.Lines.Select(aLine => new { by = aLine.By, words = aLine.Words })
            })
        }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>
    /// Why a film or an episode cannot go on with these people: its sheets and its finished scenes show a real person from the photo it was begun with, and an
    /// agreement to another photo does not cover them (REQ-FN-192). Null when it was not begun yet or the people are the same.
    /// </summary>
    internal async Task<string?> BegunWithOthersAsync(string aOwner, Guid aRun, IReadOnlyDictionary<string, CartoonPerson> aCast, CancellationToken aStop)
    {
        var vChanged = (await BegunWithAsync(aOwner, aRun, aStop)).Select(aOne => (Name: aOne.Key.Split('\n')[0], Photo: aOne.Value))
            .Where(aOne => aOne.Photo.IsReal && aCast.GetValueOrDefault(aOne.Name)?.AllShown.Contains(aOne.Photo) != true).Select(aOne => aOne.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return vChanged.Count == 0 ? null
            : $"This was begun with another photo of {string.Join(" and ", vChanged)} than the one in Characters now, and its finished pictures show that photo. So it cannot go on; start a new one.";
    }

    private async Task<Dictionary<string, Characters.DepictedPerson>> BegunWithAsync(string aOwner, Guid aRun, CancellationToken aStop)
    {
        var vPath = Path.Combine(Folder(Key(aOwner, aRun)), "people.json");
        return File.Exists(vPath) ? new(JsonSerializer.Deserialize<Dictionary<string, Characters.DepictedPerson>>(await File.ReadAllBytesAsync(vPath, aStop)) ?? [], StringComparer.OrdinalIgnoreCase) : new(StringComparer.OrdinalIgnoreCase);
    }

    private async Task BeginWithAsync(string aOwner, Guid aRun, IReadOnlyDictionary<string, CartoonPerson> aCast, CancellationToken aStop)
    {
        if (await BegunWithOthersAsync(aOwner, aRun, aCast, aStop) is { } vOthers)
            throw new InvalidDataException(vOthers);
        var vPeople = await BegunWithAsync(aOwner, aRun, aStop);
        var vCount = vPeople.Count;
        foreach (var vPerson in aCast.Where(aPerson => aPerson.Value.Shows is not null))
            vPeople.TryAdd(vPerson.Key, vPerson.Value.Shows!);
        // A person's other photos are kept beside the first one, each under its own mark.
        foreach (var (vName, vPhoto) in aCast.SelectMany(aPerson => aPerson.Value.AllShown.Where(aPhoto => aPhoto != aPerson.Value.Shows).Select(aPhoto => (aPerson.Key, aPhoto))))
            vPeople.TryAdd($"{vName}\n{vPhoto.PhotoHash}", vPhoto);
        if (vPeople.Count == vCount)
            return;
        var vPath = Path.Combine(Directory.CreateDirectory(Folder(Key(aOwner, aRun))).FullName, "people.json");
        await File.WriteAllBytesAsync(vPath + ".new", JsonSerializer.SerializeToUtf8Bytes(vPeople), aStop);
        File.Move(vPath + ".new", vPath, true);
    }

    internal async Task<List<FilmTake>> PrepareAsync(string aOwner, Guid aRun, CartoonStory aStory, bool aCartoon,
        IReadOnlyDictionary<string, CartoonPerson> aCast, CancellationToken aStop, LocalFilmRun? aLocal = null, FilmSheetRetake? aRetake = null)
    {
        var vKey = Key(aOwner, aRun);
        if (aLocal is not null && !aCartoon)
        {
            if (aCast.Values.SelectMany(aPerson => aPerson.MorePictures.Where(aPicture => !File.Exists(aPicture.Path)).Select(aPicture => $"The {aPicture.Kind} picture of {aPerson.Name}")).FirstOrDefault() is { } vGone)
                throw new InvalidDataException($"{vGone} is not there any more. Add it again in Characters. Nothing new was made.");
            await BeginWithAsync(aOwner, aRun, aCast, aStop);
        }
        var vNames = CharacterNames(aStory);
        // Read once in the story's order: the first pictures and the clips of every way are told the same place in the same light.
        var vPlaces = StoryPlaces.Settle(aStory);
        var vSettings = (await SettingsAsync(aStop)) with { Cartoon = aCartoon };
        var vInput = Input(aStory, aCartoon, vNames, aName => aCast[aName].Look);
        var vKept = aCartoon ? vNames.ToDictionary(aPair => aPair.Value, aPair => aCast[aPair.Key].PicturePath!) : null;
        aLocal?.Sheets(vNames);
        // On this Mac's own engines the shots are the story's scenes as they are, so no text model is asked, and a realistic film follows the saved pictures of its cast.
        var vTools = aLocal is null ? null : new FilmTools(new LocalFilmWriter(), aLocal, vNames.Where(aPair => !aCartoon && aCast[aPair.Key].PicturePath is not null)
            .ToDictionary(aPair => aPair.Value, aPair => aCast[aPair.Key].PicturePath!))
            { More = vNames.Where(aPair => !aCartoon && aCast[aPair.Key].MorePictures.Count > 0).ToDictionary(aPair => aPair.Value, aPair => aCast[aPair.Key].MorePictures) };
        // The one sheet the person asked for again comes first; then everything that is missing.
        if (aRetake is not null && await ReadAsync(Folder(vKey), aStop) is { } vBefore)
            await RunAsync(vKey, new("sheet", vBefore.Story, Sheet: aRetake.Sheet, View: aRetake.View, Revision: vBefore.Revision), aStop, vSettings, vKept, aStory, vTools);
        var vResult = await RunAsync(vKey, new("make", vInput), aStop, vSettings, vKept, aStory, vTools);
        var vRoot = Folder(vKey);
        var vPlan = await ReadAsync(vRoot, aStop) ?? throw new InvalidDataException("The film steps were not saved.");
        if (vResult.Jobs.Count == 0 || vResult.Shots?.Count != aStory.Scenes.Count)
            throw new InvalidDataException($"Incomplete film steps. {vResult.Message}");

        var vMoments = vPlan.Draft.Sequences.SelectMany(aSequence => aSequence.Shots).Select(aShot => aShot.Moment!).ToList();

        // Bind complete sheets to each sequence. One shot is made per call: use matching panels
        // from each sheet so the model sees one face and one room, not a split screen or a triplet.
        var vTakes = new List<FilmTake>();
        foreach (var vShot in vResult.Shots)
        {
            var vScene = aStory.Scenes[vShot.Number - 1];
            var vSequence = vPlan.Draft.Sequences[vShot.Sequence - 1];
            var vJob = vResult.Jobs[vShot.Sequence - 1];
            var vPictures = new List<string>();
            var vCast = new Dictionary<string, CartoonPerson>(aCast, StringComparer.OrdinalIgnoreCase);
            var vLabels = new List<string>();
            string? vPlace = null;
            var vMoment = vMoments[vShot.Number - 1];
            var vWhere = vPlaces[vShot.Number - 1];
            var vShown = new List<string?>();
            string Add(string aName, string aLabel, int? aPanel, string? aPerson = null)
            {
                if (!vJob.Images.Any(aImage => aImage.Name == aName) || !vPlan.Versions.TryGetValue(aName, out var vVersion))
                    throw new InvalidDataException($"Missing {aName} for shot {vShot.Number}.");
                var vPath = Picture(vRoot, vVersion, aName, aPanel);
                if (!File.Exists(vPath) || new FileInfo(vPath).Length == 0)
                    throw new InvalidDataException($"Missing picture for {aName}.");
                vPictures.Add(vPath);
                vShown.Add(aPerson);
                vLabels.Add($"Picture {vPictures.Count} is {aLabel}");
                return vPath;
            }
            foreach (var vPerson in vScene.People)
            {
                var vName = vNames[vPerson];
                var vFile = Add(vName, vPerson, aCartoon ? null : 0, vPerson);
                var vLook = vResult.Subjects.Single(aSubject => aSubject.Name == vName).Description;
                // Alone in the shot, the standing view goes along too: it fixes the clothes below the chin.
                if (!aCartoon && vScene.People.Count == 1)
                    Add(vName, $"the same {vPerson}, for the clothes only", 1, vPerson);
                vCast[vPerson] = aCast[vPerson] with { PicturePath = vFile, Look = aCartoon ? aCast[vPerson].Look : vLook };
            }
            foreach (var vInputPicture in vJob.Images.Where(aImage => !aImage.Name.StartsWith("character_", StringComparison.Ordinal)))
            {
                var vSubject = vResult.Subjects.Single(aSubject => aSubject.Name == vInputPicture.Name);
                var vIsPlace = vSubject.Name.StartsWith("location_", StringComparison.Ordinal);
                // A person's sheet already shows what they wear. A second picture of it puts a second one in the shot.
                if (!vIsPlace && vScene.People.Any(aPerson => IsWorn(vSubject.Name, aCast[aPerson].Look)))
                    continue;

                var vFile = Add(vSubject.Name, vIsPlace ? "the setting only" + (vWhere.HasOtherLight ? $", seen there in another light than now; now it is {vWhere.Light}" : "") : "the single prop: " + vSubject.Description, 0);
                vPlace ??= vIsPlace ? vFile : null;
            }
            var vLayout = string.IsNullOrWhiteSpace(vScene.Hands) ? vSequence.Layout : "";
            var vDirection = $"{FilmLook.Direction(aCartoon, vWhere.Light)} {string.Join(". ", vLabels)}. " +
                $"{vLayout} Camera: {vResult.Camera}, {vShot.Lens}, {vShot.Angle}, {vShot.Move}.";
            // Who speaks is seen speaking: the talking node needs the whole face, whatever the writer wrote about the head and the eyes.
            var vSpeaking = CartoonPrompt.SeenSpeakers(vScene);
            if (vSpeaking.Count > 0)
                vMoment = vMoment with { Opening = FacingCamera(vMoment.Opening, vScene.People.Count > 1) };
            // The framing comes first: what stands first decides how near the camera is.
            var vCut = vMoment.Opening.IndexOf(". ", StringComparison.Ordinal);
            var (vFraming, vScenery) = vCut is > 0 and < 60 ? (vMoment.Opening[..(vCut + 2)], vMoment.Opening[(vCut + 2)..]) : ("", vMoment.Opening);
            var vThere = vSpeaking.Count == 0 ? "" : $"{string.Join(" and ", vSpeaking)} {(vSpeaking.Count == 1 ? "is" : "are")} in the picture, near the camera. ";
            var vSame = vScene.People.Count == 0 ? "" : $"Draw exactly the same face, hair and clothes as in the pictures. {(aCartoon ? "" : string.Concat(vScene.People.Select(aPerson => Age(aPerson, vCast[aPerson].Look))))}" +
                $"Mouths are closed, lips together. {(vScene.People.Count == 1 ? "Only one person. " : "")}";
            var vOpening = $"{vFraming}{(aCartoon ? FilmLook.Direction(true) : FilmLook.Still(vWhere.Light))} " +
                $"{string.Join(". ", vLabels).Replace("Picture ", "Image ", StringComparison.Ordinal)}. {vThere}{vScenery} {vSame}One single picture. No text.";
            // In a talk each speaker is drawn alone, from other pictures than the shot's: these words carry no picture numbers.
            var vAlone = $"{vScenery} {(aCartoon ? FilmLook.Direction(true) : FilmLook.Still(vWhere.Light))} " +
                "Draw exactly the same face, hair and clothes as in image 1. One single picture. No text.";
            string Change(string aWhat) => aWhat.Length == 0 ? "" : $"Edit image 1. {aWhat} Lips closed. Nothing new comes into the picture: no second person, no second body, no copy of anything{(vScene.People.Count > 0 ? "; what is worn stays where image 1 shows it unless the words above move it" : "")}. Keep everything else in image 1 exactly the same: the framing, " +
                $"{(vScene.People.Count > 0 ? "the same people with the face of image 2, clothes and what they wear, " : "")}furniture, objects, wall and light.";
            vTakes.Add(new(vDirection, vPictures, vCast) { Moment = new(vOpening, Change(vMoment.Closing), Change(vMoment.Settling.Length == 0 ? "" : "It is a very small change. " + vMoment.Settling), vMoment.Motion), Place = vPlace, Alone = vAlone, Shown = vShown });
        }
        return vTakes;
    }
}
