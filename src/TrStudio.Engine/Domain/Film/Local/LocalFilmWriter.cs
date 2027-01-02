using System.Text.Json;
using System.Text.RegularExpressions;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Film.Local;

/// <summary>
/// Turns a story that already has scenes into sheets and shots without a text model (BRD-384): the same story gives the same plan every time.
/// Nothing is invented: people, places, things, actions and lengths are the story's own words, and only the camera is chosen here.
/// </summary>
internal sealed partial class LocalFilmWriter : IFilmWriter
{
    // Every person, place and thing gets one sheet, and the plan holds at most this many.
    private const int cMostSheets = 32;

    private sealed record Person(string Name, string Sheet, string Appearance);

    private sealed record Line(string By, string Words);

    private sealed record Scene(List<string> People, string Place, string Hands, string Props, string Action, double Seconds, List<Line> Lines);

    private sealed record Story(string Title, string Language, List<Person> Characters, List<Scene> Scenes);

    private static readonly JsonSerializerOptions cJson = new(JsonSerializerDefaults.Web);

    /// <summary>How many sheets the story needs, counted the way they are made.</summary>
    /// <param name="aStory">The story.</param>
    /// <returns>The number.</returns>
    internal static int Count(CartoonStory aStory)
        => new LocalFilmWriter().WriteAsync(FilmPlanner.Input(aStory, false, FilmPlanner.CharacterNames(aStory), aName => aStory.Looks.GetValueOrDefault(aName, string.Empty)), null, string.Empty, null, CancellationToken.None)
            .GetAwaiter().GetResult().Subjects.Count;

    /// <inheritdoc />
    public Task<FilmDraft> WriteAsync(string aStory, List<FilmSubject>? aSubjects, string aCamera, FilmSequence? aRedo, CancellationToken aStop, FilmSettings? aSettings = null)
    {
        aStop.ThrowIfCancellationRequested();
        Story vStory;
        try
        {
            vStory = JsonSerializer.Deserialize<Story>(aStory, cJson) ?? throw new JsonException();
        }
        catch (JsonException)
        {
            throw new InvalidDataException("The story has no scenes. Write it as scenes, or choose a computer with a text model under Made on.");
        }

        var vSettings = aSettings ?? new FilmSettings();
        var vPeople = vStory.Characters.ToDictionary(aPerson => aPerson.Name, StringComparer.OrdinalIgnoreCase);
        var vSubjects = vStory.Characters.Select(aPerson => new FilmSubject
        {
            Name = aPerson.Sheet,
            Description = aPerson.Appearance.Trim().Length > 0 ? aPerson.Appearance.Trim() : $"an adult called {aPerson.Name}, in plain everyday clothes",
        }).ToList();
        var vPlaces = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var vThings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var vSequences = new List<(string? Place, List<Scene> Scenes, HashSet<string> Names, List<string> Unlisted)>();
        var vLights = new Dictionary<Scene, string>(ReferenceEqualityComparer.Instance);
        string? vHere = null;
        // "The same tea stall", "back in the kitchen" and an empty place all mean a place of before, which has its sheet already.
        var vRead = StoryPlaces.Read(vStory.Scenes.Select(aScene => (aScene.Place, aScene.Action)));
        foreach (var (vScene, vWhere) in vStory.Scenes.Zip(vRead))
        {
            var vPlace = vWhere.Name.Length == 0 ? null : Sheet("location", vWhere.Name, vPlaces, vSubjects);
            if (vSequences.Count == 0 || vPlace != vHere)
            {
                vSequences.Add((vPlace, [], [], []));
            }

            vHere = vPlace;
            var vSequence = vSequences[^1];
            vSequence.Scenes.Add(vScene);
            vLights[vScene] = vWhere.Light;
            vSequence.Names.UnionWith(vScene.People.Where(vPeople.ContainsKey).Select(aName => vPeople[aName].Sheet));
            foreach (var vThing in vScene.Props.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(aThing => aThing.TrimEnd('.')).Where(aThing => aThing.Length > 0))
            {
                if (Sheet("prop", vThing, vThings, vSubjects) is { } vName)
                {
                    vSequence.Names.Add(vName);
                }
                else
                {
                    vSequence.Unlisted.Add(vThing);
                }
            }

            if (vPlace is not null)
            {
                vSequence.Names.Add(vPlace);
            }
        }

        // A film with no person, place or thing written down still needs one sheet to hold its look.
        if (vSubjects.Count == 0)
        {
            vSubjects.Add(new FilmSubject { Name = "location_the_place", Description = Words(vStory.Scenes[0].Action, 30) });
            vSequences.ForEach(aSequence => aSequence.Names.Add("location_the_place"));
        }

        var vDraft = new FilmDraft(Pick(vSettings.Cameras, aCamera, "ARRI Alexa"), aSubjects ?? vSubjects, vSequences.Select(aSequence => new FilmSequence(
            [.. aSequence.Names], Layout(aSequence.Scenes, aSequence.Unlisted), "The same people, clothes, things and light from shot to shot.",
            "Small natural movements. Who does not speak keeps the mouth closed.", "The clothes of each sheet, unchanged.", "Only the people named are there, each once. No text in the picture.",
            aSequence.Scenes.Select(aScene => Shot(aScene, vSettings) with { Light = vLights[aScene] }).ToArray(), aSequence.Scenes.Any(aScene => aScene.Lines.Count > 0) ? "The written words only, and the soft sound of the place." : "The soft sound of the place. No speech.",
            "A face, a hand or a thing may change between shots.", "Say what is wrong in that scene and make only that scene again.")).ToList());
        vDraft = FilmLook.Apply(vDraft, vSettings);
        var vFilm = new CartoonStory
        {
            Title = vStory.Title, Language = vStory.Language,
            Scenes = vStory.Scenes.Select((aScene, aIndex) => new CartoonScene
            {
                Number = aIndex + 1, People = aScene.People, Place = aScene.Place, Hands = aScene.Hands, Props = aScene.Props, Action = What(aScene),
                Seconds = aScene.Seconds, Lines = aScene.Lines.Select(aLine => new CartoonLine(aLine.By, aLine.Words)).ToList(),
            }).ToList(),
        };
        // The same check the text model's plan must pass, so a plan written here can never be a weaker one.
        FilmPrompt.Validate(vDraft, vFilm);
        if (aRedo is not null)
        {
            var vAt = vDraft.Sequences.FindIndex(aSequence => aSequence.Shots.Select(aShot => aShot.Action).SequenceEqual(aRedo.Shots.Select(aShot => aShot.Action)));
            return Task.FromResult(vDraft with { Sequences = [vDraft.Sequences[Math.Max(0, vAt)]] });
        }

        return Task.FromResult(vDraft);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<FilmMoment>> MomentsAsync(CartoonStory aStory, FilmDraft aDraft, CancellationToken aStop)
    {
        var vPlaces = StoryPlaces.Settle(aStory);
        return Task.FromResult<IReadOnlyList<FilmMoment>>(aStory.Scenes.Select((aScene, aIndex) =>
        {
            var vFraming = aScene.People.Count switch { 0 => "Wide shot at eye level. ", 1 => "Medium close shot at eye level. ", 2 => "Medium shot of two people at eye level. ", _ => "Medium wide shot at eye level. " };
            var vText = string.Join(" ", new[]
            {
                vPlaces[aIndex].Words, aScene.Hands, aScene.Props.Length > 0 ? "In the picture: " + aScene.Props : string.Empty,
                aScene.Action.Length > 0 ? "The moment just before this happens: " + aScene.Action : string.Empty,
            }.Where(aPart => aPart.Trim().Length > 0).Select(CartoonStoryReader.Sentence));
            return new FilmMoment(vFraming + vText, string.Empty, string.Empty, aScene.Action);
        }).ToList());
    }

    private static FilmShot Shot(Scene aScene, FilmSettings aSettings) => new(
        aScene.Seconds > 0 ? (decimal)Math.Min(60, aScene.Seconds) : (decimal)CartoonPrompt.QuietSeconds,
        Pick(aSettings.Lenses, string.Empty, aScene.People.Count switch { 0 => "24 mm", 1 or 2 => "50 mm", _ => "35 mm" }),
        // A speaking face needs a still frame; a silent action may be followed.
        Pick(aSettings.Moves, string.Empty, aScene.Lines.Count > 0 ? "Locked off" : "Tracking"),
        Pick(aSettings.Angles, string.Empty, "Eye level"), What(aScene), string.Empty);

    private static string What(Scene aScene) => aScene.Action.Trim().Length > 0 ? aScene.Action.Trim()
        : aScene.Lines.Count > 0 ? $"{string.Join(" and ", aScene.Lines.Select(aLine => aLine.By).Distinct(StringComparer.OrdinalIgnoreCase))} talk."
        : aScene.People.Count > 0 ? $"{string.Join(" and ", aScene.People)} are there, quiet." : "The place is quiet.";

    private static string Layout(IEnumerable<Scene> aScenes, List<string> aUnlisted)
    {
        var vHands = aScenes.Select(aScene => aScene.Hands.Trim()).Where(aText => aText.Length > 0).Distinct().Select(CartoonStoryReader.Sentence);
        var vText = string.Join(" ", vHands.Concat(aUnlisted.Count > 0 ? [$"Also there: {string.Join(", ", aUnlisted)}."] : Array.Empty<string>()));
        return vText.Length > 0 ? vText : "Everyone stays where the first picture shows them.";
    }

    private static string Pick(IReadOnlyDictionary<string, string> aList, string aAsked, string aUsual)
        => aList.ContainsKey(aAsked) ? aAsked : aList.ContainsKey(aUsual) ? aUsual : aList.Keys.First();

    /// <summary>The sheet of a place or a thing: the same words give the same sheet; null when the plan is full.</summary>
    private static string? Sheet(string aKind, string aWords, Dictionary<string, string> aKnown, List<FilmSubject> aSubjects)
    {
        var vKey = Plain(aWords);
        if (aKnown.TryGetValue(vKey, out var vName))
        {
            return vName;
        }

        if (aSubjects.Count >= cMostSheets)
        {
            return aKind == "location" ? aKnown.Values.LastOrDefault() : null;
        }

        var vSlug = NotLatin().Replace(Words(vKey, 5).ToLowerInvariant(), "_").Trim('_');
        vName = $"{aKind}_{(vSlug.Length is 0 or > 60 ? (aKnown.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : vSlug)}";
        if (aSubjects.Any(aSubject => aSubject.Name == vName))
        {
            vName += $"_{aKnown.Count + 1}";
        }

        aKnown[vKey] = vName;
        aSubjects.Add(new FilmSubject { Name = vName, Description = aWords });
        return vName;
    }

    private static string Plain(string aWords) => Article().Replace(aWords.Trim().TrimEnd('.').ToLowerInvariant(), string.Empty).Trim();

    private static string Words(string aText, int aMost) => string.Join(' ', aText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(aMost));

    [GeneratedRegex(@"^(?:(?:the|a|an|same|his|her|their|one)\s+)+", RegexOptions.IgnoreCase)]
    private static partial Regex Article();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotLatin();
}
