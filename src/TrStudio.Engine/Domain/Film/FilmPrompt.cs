using System.Text;
using System.Text.RegularExpressions;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Film;

internal sealed record FilmDraft(string Camera, List<FilmSubject> Subjects, List<FilmSequence> Sequences)
{
    public FilmSettings Settings { get; init; } = new();
}
internal sealed record FilmSequence(string[] Names, string Layout, string Continuity, string Performance,
    string Wardrobe, string Rules, FilmShot[] Shots, string Sound, string Risk, string Fix);
internal sealed record FilmShot(decimal Seconds, string Lens, string Move, string Angle, string Action, string Speech)
{
    /// <summary>What the first picture shows, what the action changes, the small reaction after it, and the movement.</summary>
    public FilmMoment? Moment { get; init; }

    /// <summary>The light of this shot in the story's words, empty when it says nothing; null in a plan from before this was kept.</summary>
    public string? Light { get; init; }
}
internal sealed record FilmMoment(string Opening, string Closing, string Settling, string Motion);

/// <summary>Camera decisions come from the writer; wording, timing and binding are deterministic.</summary>
internal static partial class FilmPrompt
{
    internal const string NamePattern = "^(character|location|prop)_[a-z0-9]+(_[a-z0-9]+)*$";

    [GeneratedRegex(NamePattern)]
    private static partial Regex ValidName();

    [GeneratedRegex(@"(?<!\w)(?:character|location|prop)_\w*", RegexOptions.IgnoreCase)]
    private static partial Regex Mention();

    internal static void CheckSubjects(List<FilmSubject> aSubjects)
    {
        if (aSubjects.Count is < 1 or > 32)
            throw new InvalidDataException("List between 1 and 32 sheets.");
        var vSeen = new HashSet<string>();
        foreach (var vSubject in aSubjects)
        {
            if (vSubject is null || string.IsNullOrWhiteSpace(vSubject.Name) || vSubject.Name.Length > 80 ||
                !ValidName().IsMatch(vSubject.Name) || vSubject.Name != vSubject.Name.Trim())
                throw new InvalidDataException("Use character_, location_ or prop_ followed by lowercase letters, digits and underscores.");
            if (!vSeen.Add(vSubject.Name))
                throw new InvalidDataException($"Give each sheet a different name: {vSubject.Name} appears twice.");
            if (string.IsNullOrWhiteSpace(vSubject.Description))
                throw new InvalidDataException($"Describe {vSubject.Name} first.");
            if (vSubject.Details is null)
                throw new InvalidDataException($"Missing close-up list for {vSubject.Name}.");
            FilmPictures.Views(vSubject);
        }
    }

    internal static List<string> Names(string aText)
    {
        var vNames = Mention().Matches(aText).Select(aMatch => aMatch.Value).Distinct().ToList();
        if (vNames.Count == 0)
            throw new InvalidDataException("The prompt has no sheet names.");
        return vNames;
    }

    internal static FilmJob Bind(string aText, IReadOnlyList<FilmSheet> aSheets, FilmSequence aSequence)
    {
        var vInputs = new List<FilmAttachment>();
        foreach (var vName in Names(aText))
        {
            var vMatches = aSheets.Where(aSheet => aSheet.Name == vName).ToArray();
            if (vMatches.Length != 1 || vMatches[0].Png.Length == 0)
                throw new InvalidDataException($"Expected one saved picture for {vName}. Check the sheet name.");
            vInputs.Add(new(vName, vMatches[0].Png));
        }
        return new(aText, vInputs, aSequence.Risk, aSequence.Fix);
    }

    internal static void Validate(FilmDraft aDraft, CartoonStory? aStory)
    {
        CheckSubjects(aDraft.Subjects);
        var vSettings = aDraft.Settings;
        if (!vSettings.Cameras.ContainsKey(aDraft.Camera) || aDraft.Sequences.Count == 0)
            throw new InvalidDataException("The writer omitted the camera or sequences.");
        var vIndex = 0;
        var vUsed = new HashSet<string>();
        var vNames = aDraft.Subjects.Select(aSubject => aSubject.Name).ToArray();
        if (aStory?.Scenes.Any(aScene => !string.IsNullOrWhiteSpace(aScene.Place)) == true
            && !vNames.Any(aName => aName.StartsWith("location_", StringComparison.Ordinal)))
            throw new InvalidDataException("The story names a place. Include its location sheet.");
        if (aStory?.Scenes.Any(aScene => aScene.People.Count > 0) == true
            && !vNames.Any(aName => aName.StartsWith("character_", StringComparison.Ordinal)))
            throw new InvalidDataException("The story names people. Include their character sheets.");
        if (aStory?.Scenes.Any(aScene => !string.IsNullOrWhiteSpace(aScene.Props)) == true
            && !vNames.Any(aName => aName.StartsWith("prop_", StringComparison.Ordinal)))
            throw new InvalidDataException("The story lists objects. Include their prop sheets.");
        foreach (var vName in aDraft.Sequences.SelectMany(aSequence => aSequence.Names))
            if (!vNames.Contains(vName))
                throw new InvalidDataException($"No sheet named {vName}. Use names from the inventory.");
        if (aDraft.Sequences.Count == 1)
            aDraft.Sequences[0] = aDraft.Sequences[0] with { Names = vNames };
        foreach (var vSequence in aDraft.Sequences)
        {
            if (vSequence.Shots.Length == 0 || new[] { vSequence.Layout, vSequence.Continuity, vSequence.Performance,
                vSequence.Wardrobe, vSequence.Rules, vSequence.Sound, vSequence.Risk, vSequence.Fix }.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("The writer left a sequence unfinished.");
            for (var vPosition = 0; vPosition < vSequence.Shots.Length; vPosition++)
            {
                var vShot = vSequence.Shots[vPosition];
                if (!vSettings.Lenses.ContainsKey(vShot.Lens) || !vSettings.Moves.ContainsKey(vShot.Move)
                    || !vSettings.Angles.ContainsKey(vShot.Angle) || vShot.Seconds is <= 0 or > 60 || string.IsNullOrWhiteSpace(vShot.Action))
                    throw new InvalidDataException("A shot needs a duration, action, lens, move and angle from the lists.");
                if (aStory is not null)
                {
                    if (vIndex >= aStory.Scenes.Count)
                        throw new InvalidDataException("The writer added a shot.");
                    var vScene = aStory.Scenes[vIndex++];
                    // Supplied timing, dialogue and action outrank a model paraphrase.
                    vSequence.Shots[vPosition] = vShot with
                    {
                        Seconds = vScene.Seconds > 0 ? (decimal)vScene.Seconds : vShot.Seconds,
                        Action = FilmLook.Visual(string.IsNullOrWhiteSpace(vScene.OriginalSeen) ? vScene.Action : vScene.OriginalSeen, vSettings.Cartoon),
                        Speech = string.Join(" ", vScene.Lines.Select(aLine => $"{aLine.By}: “{aLine.Words}”"))
                    };
                }
            }
            vUsed.UnionWith(vSequence.Names);
        }
        if (aStory is not null && vIndex != aStory.Scenes.Count)
            throw new InvalidDataException("The writer left out a shot.");
        if (vUsed.Count != aDraft.Subjects.Count)
            throw new InvalidDataException("The writer did not assign every sheet to a sequence.");
    }

    internal static string Compile(FilmDraft aDraft, FilmSequence aSequence)
    {
        string Describe(string aKind)
        {
            var vDescriptions = aDraft.Subjects.Where(aSubject => aSequence.Names.Contains(aSubject.Name)
                && aSubject.Name.StartsWith(aKind + "_", StringComparison.Ordinal))
                .Select(aSubject => $"{aSubject.Name} ({aSubject.Description.Trim().TrimEnd('.')})");
            return string.Join("; ", vDescriptions.DefaultIfEmpty("None"));
        }

        var vText = new StringBuilder();
        var vPlaced = string.Join(", ", aDraft.Subjects.Where(aSubject => aSequence.Names.Contains(aSubject.Name) && aSubject.Name.StartsWith("location_", StringComparison.Ordinal)).Select(aSubject => StoryLight.Of(aSubject.Description)).Where(aLight => aLight.Length > 0));
        var vLight = aSequence.Shots.Select(aShot => aShot.Light).FirstOrDefault() ?? vPlaced;
        vText.AppendLine(FilmLook.Direction(aDraft.Settings.Cartoon, vLight));
        vText.AppendLine($"LOCATION: {Describe("location")}");
        vText.AppendLine($"LAYOUT (all shots): {aSequence.Layout}");
        vText.AppendLine($"CONTINUITY (all shots): {aSequence.Continuity}");
        vText.AppendLine($"CHARACTERS: {Describe("character")}. {aSequence.Performance}");
        vText.AppendLine($"WARDROBE: Match the sheets exactly. {aSequence.Wardrobe}");
        vText.AppendLine($"PROPS: {Describe("prop")}. Use the character and prop sheets for appearance only. Ignore their poses, backdrops and scale guides.");
        vText.AppendLine("PACING: Hold each shot to its end. Keep movement deliberate and motivated.");
        vText.AppendLine("MOTION RULE: One physical action per shot.");
        vText.AppendLine($"RULES: {aSequence.Rules}");
        decimal vStart = 0;
        var vNumber = 0;
        foreach (var vShot in aSequence.Shots)
        {
            var vEnd = vStart + vShot.Seconds;
            var vSupport = vShot.Move == "Hand-held" ? "Hand-held, slight operator drift" : $"Supported, {vShot.Move}";
            vText.Append(FormattableString.Invariant($"SHOT {++vNumber} ({vStart:0.###}–{vEnd:0.###} s): "));
            vText.Append($"{vSupport}, {vShot.Lens}, {vShot.Angle}. {(vShot.Light is { } vOwn && vOwn != vLight ? StoryLight.Sentence(vOwn) + " " : "")}{vShot.Action}");
            if (!string.IsNullOrWhiteSpace(vShot.Speech))
                vText.Append($" Say once — {vShot.Speech}");
            vText.AppendLine();
            vStart = vEnd;
        }
        vText.AppendLine($"SOUND: {aSequence.Sound}");
        vText.Append($"CAMERA & LOOK: {aDraft.Camera} — {aDraft.Settings.Cameras[aDraft.Camera]}. 24 fps, 180° shutter (1/48 s).");
        var vResult = vText.ToString();
        foreach (var vName in Names(vResult))
            if (!aDraft.Subjects.Any(aSubject => aSubject.Name == vName))
                throw new InvalidDataException($"No sheet named {vName}.");
        return vResult;
    }
}
