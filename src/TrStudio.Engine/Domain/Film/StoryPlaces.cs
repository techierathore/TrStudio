using System.Text.RegularExpressions;
using TrStudio.Engine.Domain.Cartoons;

namespace TrStudio.Engine.Domain.Film;

/// <summary>Where one scene is, after the story's places were read in their order.</summary>
/// <param name="Name">The words that first told this place; its sheet is drawn from them. Empty while the story has named no place.</param>
/// <param name="Words">What a picture or a clip of this scene is told about the place: its first words, its light of now and what this scene adds.</param>
/// <param name="Light">The light of this scene in the story's words; empty when the story says nothing about it.</param>
/// <param name="HasOtherLight">Whether that is another light than the one the place's sheet is drawn in.</param>
internal sealed record ScenePlace(string Name, string Words, string Light, bool HasOtherLight);

/// <summary>
/// Reads the places of a story in their order, so "the same place" and "back in the living room" mean the right one and never simply the first. The one
/// reading serves the sheets, the first pictures and the clips; the scene's own words stay as they are in the story.
/// </summary>
internal static partial class StoryPlaces
{
    private sealed class Known(string aName)
    {
        public string Name { get; } = aName;

        public string FirstLight { get; } = StoryLight.Of(aName);

        /// <summary>The light it has now; it stays until the story changes it.</summary>
        public string Light { get; set; } = StoryLight.Of(aName);

        public HashSet<string> Words { get; } = Content(aName);

        public string Noun { get; } = NounOf(StoryLight.Without(aName));
    }

    private static readonly HashSet<string> cNothing = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "same", "this", "that", "his", "her", "their", "our", "my", "one", "back", "again", "once", "more", "before", "as", "in", "at", "on", "to", "into", "inside", "from", "of",
        "and", "now", "still", "is", "are", "we", "it", "scene", "shot",
    };

    private static readonly HashSet<string> cAnyPlace = new(StringComparer.Ordinal) { "place", "location", "spot", "setting", "set", "area", "here", "there", "position" };

    /// <summary>Reads where every scene of a story is and writes it into the scenes, for the words of their pictures and clips.</summary>
    /// <param name="aStory">The story.</param>
    /// <returns>One place for each scene.</returns>
    internal static IReadOnlyList<ScenePlace> Settle(CartoonStory aStory)
    {
        var vPlaces = Read(aStory.Scenes.Select(aScene => (aScene.Place, aScene.Action)));
        for (var vIndex = 0; vIndex < vPlaces.Count; vIndex++)
        {
            aStory.Scenes[vIndex].Setting = vPlaces[vIndex].Words;
        }

        return vPlaces;
    }

    /// <summary>Reads the places in the story's order.</summary>
    /// <param name="aScenes">Each scene's place and action as written.</param>
    /// <returns>One place for each scene.</returns>
    internal static IReadOnlyList<ScenePlace> Read(IEnumerable<(string Place, string Action)> aScenes)
    {
        var vVisits = new List<Known?>();
        var vPlaces = new List<ScenePlace>();
        foreach (var (vPlace, vAction) in aScenes)
        {
            var vHere = vVisits.LastOrDefault();
            var vText = vPlace.Trim().TrimEnd('.').Trim();
            var vKnown = vText.Length == 0 ? vHere : Meant(vText, vVisits);
            var vIsNew = vKnown is null && vText.Length > 0;
            vKnown ??= vIsNew ? new Known(vText) : null;
            vVisits.Add(vKnown);
            if (vKnown is null)
            {
                vPlaces.Add(new(string.Empty, string.Empty, StoryLight.InAction(vAction), false));
                continue;
            }

            var vSays = StoryLight.Of(vText) is { Length: > 0 } vInPlace ? vInPlace : StoryLight.InAction(vAction);
            vKnown.Light = vSays.Length > 0 ? vSays : vKnown.Light;
            var vOther = !vKnown.Light.Equals(vKnown.FirstLight, StringComparison.OrdinalIgnoreCase);
            // The first words as they are while the light is the one they tell; else the place without it and the light of now.
            var vBare = vOther ? StoryLight.Without(vKnown.Name) : vKnown.Name;
            var vParts = new List<string> { vBare.Length > 0 ? vBare : vKnown.Name };
            var vAdds = !vIsNew && !Content(StoryLight.Without(vText)).All(aWord => vKnown.Words.Contains(aWord) || cAnyPlace.Contains(aWord) || aWord is "room");
            if (vAdds)
            {
                vParts.Add(vText);
            }

            if (vOther && !(vAdds && vSays.Length > 0))
            {
                vParts.Add(char.ToUpperInvariant(vKnown.Light[0]) + vKnown.Light[1..]);
            }

            vPlaces.Add(new(vKnown.Name, string.Join(" ", vParts.Select(CartoonStoryReader.Sentence)), vKnown.Light, vOther));
        }

        return vPlaces;
    }

    /// <summary>The place of before that these words mean, or null when they name a new one.</summary>
    private static Known? Meant(string aText, IReadOnlyList<Known?> aVisits)
    {
        var vHere = aVisits.LastOrDefault();
        if (Scene().Match(aText) is { Success: true } vNumber && int.Parse(vNumber.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) is var vOf && vOf >= 1 && vOf <= aVisits.Count && aVisits[vOf - 1] is { } vNamed)
        {
            return vNamed;
        }

        var vLatest = aVisits.OfType<Known>().Reverse().Distinct().ToList();
        if (vLatest.FirstOrDefault(aKnown => Plain(aKnown.Name) == Plain(aText)) is { } vSameWords)
        {
            return vSameWords;
        }

        if (Other().IsMatch(aText))
        {
            return null;
        }

        var vPoints = Back().IsMatch(aText);
        var vHead = StoryLight.Without(aText).Split(',')[0];
        vHead = With().Replace(vHead, string.Empty);
        var vWords = Content(vHead);
        if (vWords.All(cAnyPlace.Contains) && (vPoints || vWords.Count > 0 || StoryLight.Of(aText).Length > 0))
        {
            return vHere;
        }

        if (vPoints && vWords.SetEquals(["room"]))
        {
            return vHere is not null && Room().IsMatch(vHere.Name) ? vHere : vLatest.FirstOrDefault(aKnown => aKnown.Words.Contains("room")) ?? vHere;
        }

        var vNoun = NounOf(vHead);
        if ((vPoints || !New().IsMatch(aText)) && vLatest.FirstOrDefault(aKnown => aKnown.Noun == vNoun && vWords.IsSubsetOf(aKnown.Words)) is { } vSure)
        {
            return vSure;
        }

        // Words that point back always mean a place of before: the one that shares the most of them, the latest first, else where the story is.
        return !vPoints ? null
            : vLatest.Select(aKnown => (Known: aKnown, Shared: vWords.Count(aKnown.Words.Contains) * 2 + (aKnown.Words.Contains(vNoun) ? 1 : 0))).Where(aOne => aOne.Shared > 0).OrderByDescending(aOne => aOne.Shared).Select(aOne => aOne.Known).FirstOrDefault() ?? vHere;
    }

    private static string Plain(string aText) => string.Join(' ', Word().Matches(Article().Replace(aText.ToLowerInvariant(), string.Empty)).Select(aMatch => aMatch.Value));

    // A number or a letter tells two places apart ("Room 1" and "Room 2"); the "s" of "Dev's" does not.
    private static HashSet<string> Content(string aText) => Word().Matches(Owner().Replace(aText.ToLowerInvariant(), string.Empty)).Select(aMatch => Single(aMatch.Value)).Where(aWord => !cNothing.Contains(aWord)).ToHashSet(StringComparer.Ordinal);

    private static string Single(string aWord) => aWord.Length > 3 && aWord.EndsWith('s') && !aWord.EndsWith("ss", StringComparison.Ordinal) ? aWord[..^1] : aWord;

    // "Dev's living room in the old house" is a room: the last word before the first "of", "in", "at" and so on.
    private static string NounOf(string aText) => Content(Where().Split(Lead().Replace(aText.Split(',')[0], string.Empty))[0]).LastOrDefault() ?? string.Empty;

    [GeneratedRegex(@"\b(?:same|as|back|from|like)\b.*\b(?:scene|shot)\s+(\d{1,3})\b", RegexOptions.IgnoreCase)]
    private static partial Regex Scene();

    [GeneratedRegex(@"^(?:(?:in|at|on|inside|to)\s+)?(?:another|(?:a|the)\s+(?:different|new|second|third|other|next)|some other)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Other();

    [GeneratedRegex(@"\b(?:same|again|as before|once more)\b|^(?:we are |now )?back\b|^(?:in |at |on |inside )?this\b", RegexOptions.IgnoreCase)]
    private static partial Regex Back();

    [GeneratedRegex(@"^(?:(?:in|at|on|inside)\s+)?an?\s", RegexOptions.IgnoreCase)]
    private static partial Regex New();

    [GeneratedRegex(@"^(?:(?:the|a|an|in|at|on|inside)\s+)+", RegexOptions.IgnoreCase)]
    private static partial Regex Article();

    [GeneratedRegex(@"^(?:(?:now|back|again|in|at|on|to|into|inside|the|a|an|same|this)\s+)+", RegexOptions.IgnoreCase)]
    private static partial Regex Lead();

    [GeneratedRegex(@"\s(?:of|in|at|on|near|by|beside|behind|under|over|with|from|for|opposite|between|along|next|where|that|which|full)\s", RegexOptions.IgnoreCase)]
    private static partial Regex Where();

    [GeneratedRegex(@"\s(?:with|where|that|which|while|full of|but|and now)\s.*$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex With();

    [GeneratedRegex(@"\b\w*(?:room|kitchen|hall|hallway|office|study|library|cabin|flat|house|shop|cafe|café|attic|cellar|classroom|corridor|studio)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Room();

    [GeneratedRegex(@"['\u2019]s\b")]
    private static partial Regex Owner();

    [GeneratedRegex(@"[\p{L}\p{M}\p{Nd}]+")]
    private static partial Regex Word();
}
