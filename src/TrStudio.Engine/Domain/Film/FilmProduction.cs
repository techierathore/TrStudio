using System.Text.Json;
using System.Text.RegularExpressions;
using TrStudio.Engine.Domain.Cartoons;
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
        => Regex.Match(aLook, @"\b(\d{1,3})[- ]years?[- ]old") is { Success: true } vAge ? $"{aPerson} is {vAge.Groups[1].Value} years old. " : string.Empty;

    /// <summary>Takes out what turns the head or the eyes away and says that the face is to the camera.</summary>
    internal static string FacingCamera(string aOpening, bool aToSomeone = false)
        => Regex.Replace(aOpening, @",?\s*\b(with\s+)?(her|his|their|the)\s+(head|eyes|gaze|face)\b(?=[^,.]*\b(down|lowered|turned|tipped|bowed|away|towards?)\b)[^,.]*?(?=,|\.|\s+and\b)", "", RegexOptions.IgnoreCase).Trim()
            + (aToSomeone ? " The head is upright, the face is turned to the camera and the eyes look a little past it." : " The head is upright, the face is turned straight to the camera and the eyes look into the lens.");

    /// <summary>A thing named in the person's own look, such as glasses or a hat, is something they wear.</summary>
    internal static bool IsWorn(string aProp, string aLook)
        => aProp.Split('_').Skip(1).Where(aWord => aWord.Length > 2).LastOrDefault() is { } vThing
            && Regex.IsMatch(aLook, $@"\b{Regex.Escape(vThing)}\b", RegexOptions.IgnoreCase);

    internal async Task<List<FilmTake>> PrepareAsync(string aOwner, Guid aRun, CartoonStory aStory, bool aCartoon,
        IReadOnlyDictionary<string, CartoonPerson> aCast, CancellationToken aStop)
    {
        var vKey = Key(aOwner, aRun);
        var vNames = CharacterNames(aStory);
        var vSettings = (await SettingsAsync(aStop)) with { Cartoon = aCartoon };
        string Visual(string aText) => FilmLook.Visual(aText, aCartoon);
        var vInput = JsonSerializer.Serialize(new
        {
            title = aStory.Title, language = aStory.Language,
            characters = vNames.Select(aPerson => new { name = aPerson.Key, sheet = aPerson.Value, appearance = Visual(aCast[aPerson.Key].Look) }),
            scenes = aStory.Scenes.Select(aScene => new
            {
                people = aScene.People, place = Visual(aScene.Place), hands = Visual(aScene.Hands), props = Visual(aScene.Props),
                action = Visual(aScene.Action), seconds = aScene.Seconds, lines = aScene.Lines.Select(aLine => new { by = aLine.By, words = aLine.Words })
            })
        }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var vKept = aCartoon ? vNames.ToDictionary(aPair => aPair.Value, aPair => aCast[aPair.Key].PicturePath!) : null;
        var vResult = await RunAsync(vKey, new("make", vInput), aStop, vSettings, vKept, aStory);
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
            string Add(string aName, string aLabel, int? aPanel)
            {
                if (!vJob.Images.Any(aImage => aImage.Name == aName) || !vPlan.Versions.TryGetValue(aName, out var vVersion))
                    throw new InvalidDataException($"Missing {aName} for shot {vShot.Number}.");
                var vPath = Picture(vRoot, vVersion, aName, aPanel);
                if (!File.Exists(vPath) || new FileInfo(vPath).Length == 0)
                    throw new InvalidDataException($"Missing picture for {aName}.");
                vPictures.Add(vPath);
                vLabels.Add($"Picture {vPictures.Count} is {aLabel}");
                return vPath;
            }
            foreach (var vPerson in vScene.People)
            {
                var vName = vNames[vPerson];
                var vFile = Add(vName, vPerson, aCartoon ? null : 0);
                var vLook = vResult.Subjects.Single(aSubject => aSubject.Name == vName).Description;
                // Alone in the shot, the standing view goes along too: it fixes the clothes below the chin.
                if (!aCartoon && vScene.People.Count == 1)
                    Add(vName, $"the same {vPerson}, for the clothes only", 1);
                vCast[vPerson] = aCast[vPerson] with { PicturePath = vFile, Look = aCartoon ? aCast[vPerson].Look : vLook };
            }
            foreach (var vInputPicture in vJob.Images.Where(aImage => !aImage.Name.StartsWith("character_", StringComparison.Ordinal)))
            {
                var vSubject = vResult.Subjects.Single(aSubject => aSubject.Name == vInputPicture.Name);
                var vIsPlace = vSubject.Name.StartsWith("location_", StringComparison.Ordinal);
                // A person's sheet already shows what they wear. A second picture of it puts a second one in the shot.
                if (!vIsPlace && vScene.People.Any(aPerson => IsWorn(vSubject.Name, aCast[aPerson].Look)))
                    continue;

                var vFile = Add(vSubject.Name, vIsPlace ? "the setting only" : "the single prop: " + vSubject.Description, 0);
                vPlace ??= vIsPlace ? vFile : null;
            }
            var vLayout = string.IsNullOrWhiteSpace(vScene.Hands) ? vSequence.Layout : "";
            var vDirection = $"{FilmLook.Direction(aCartoon)} {string.Join(". ", vLabels)}. " +
                $"{vLayout} Camera: {vResult.Camera}, {vShot.Lens}, {vShot.Angle}, {vShot.Move}.";
            // Who speaks is seen speaking: the talking node needs the whole face, whatever the writer wrote about the head and the eyes.
            if (vScene.Lines.Any(aLine => vScene.People.Contains(aLine.By, StringComparer.OrdinalIgnoreCase)))
                vMoment = vMoment with { Opening = FacingCamera(vMoment.Opening, vScene.People.Count > 1) };
            // The framing comes first: what stands first decides how near the camera is.
            var vCut = vMoment.Opening.IndexOf(". ", StringComparison.Ordinal);
            var (vFraming, vScenery) = vCut is > 0 and < 60 ? (vMoment.Opening[..(vCut + 2)], vMoment.Opening[(vCut + 2)..]) : ("", vMoment.Opening);
            var vSame = vScene.People.Count == 0 ? "" : $"Draw exactly the same face, hair and clothes as in the pictures. {(aCartoon ? "" : string.Concat(vScene.People.Select(aPerson => Age(aPerson, vCast[aPerson].Look))))}" +
                $"Mouths are closed, lips together. {(vScene.People.Count == 1 ? "Only one person. " : "")}";
            var vOpening = $"{vFraming}{(aCartoon ? FilmLook.Direction(true) : "Natural colour film still, live action, unretouched, soft natural light. Real people with real skin.")} " +
                $"{string.Join(". ", vLabels).Replace("Picture ", "Image ", StringComparison.Ordinal)}. {vScenery} {vSame}One single picture. No text.";
            // In a talk each speaker is drawn alone, from other pictures than the shot's: these words carry no picture numbers.
            var vAlone = $"{vScenery} {(aCartoon ? FilmLook.Direction(true) : "Natural colour film still, live action, unretouched, soft natural light. Real people with real skin.")} " +
                "Draw exactly the same face, hair and clothes as in image 1. One single picture. No text.";
            string Change(string aWhat) => aWhat.Length == 0 ? "" : $"Edit image 1. {aWhat} Lips closed. Nothing new comes into the picture: no second person, no second body, no copy of anything{(vScene.People.Count > 0 ? "; what is worn stays where image 1 shows it unless the words above move it" : "")}. Keep everything else in image 1 exactly the same: the framing, " +
                $"{(vScene.People.Count > 0 ? "the same people with the face of image 2, clothes and what they wear, " : "")}furniture, objects, wall and light.";
            vTakes.Add(new(vDirection, vPictures, vCast) { Moment = new(vOpening, Change(vMoment.Closing), Change(vMoment.Settling.Length == 0 ? "" : "It is a very small change. " + vMoment.Settling), vMoment.Motion), Place = vPlace, Alone = vAlone });
        }
        return vTakes;
    }
}
