using System.Text.RegularExpressions;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Film;

/// <summary>Only visual directions pass through here. Speech, names and titles are never rewritten.</summary>
internal static partial class FilmLook
{
    /// <summary>The look of a whole film. The light of a realistic one is the story's own and never daylight by itself.</summary>
    /// <param name="aCartoon">The look.</param>
    /// <param name="aLight">The light in the story's words; empty when it says nothing.</param>
    internal static string Direction(bool aCartoon, string aLight = "") => aCartoon
        ? "Animated cartoon. Match the saved character art exactly, including colours, proportions and materials. Use that same illustrated style for the entire set and every object."
        : $"Live-action colour photography, real physical materials. {StoryLight.Sentence(aLight)} People are real human actors with natural skin pores, individual hair strands and woven fabric clothing.";

    /// <summary>The look of one still picture of a realistic film.</summary>
    /// <param name="aLight">The light in the story's words; empty when it says nothing.</param>
    internal static string Still(string aLight) => $"Natural colour film still, live action, unretouched. {StoryLight.Sentence(aLight)} Real people with real skin.";

    // Keep genuine materials such as a clay pot; remove modelling directions about the people and style.
    [GeneratedRegex(@"\b(?:(?:sculpted|modelled|modeled|made) (?:in|of|from|out of) (?:warm )?(?:brown )?(?:clay|plasticine|plastic)|(?:handmade |playful |stylized |3[dD] |the same )*(?:clay(?:mation)?[ -])?(?:stop[ -]motion[ -]?)?(?:animated[ -]?)?(?:cartoons?|animation|figurines?|dolls?|toys?|puppets?)|(?:clay|plasticine|plastic|wax|doll|toy)[ -](?:skin|texture|face|figure|like|model)|stop[ -]motion|claymation|fingerprint(?:s| texture)?|3d render(?:ing)?|anime|cgi)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Modelled();

    [GeneratedRegex(@"\b(?:photo[ -]?realistic|live[ -]action|real human actors?|photographic|photography)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Photographic();

    // A wearable is a product in the prop views. A wearer or a timeline here can create
    // a second actor (and a second copy of the wearable) in every downstream shot.
    [GeneratedRegex(@"(?:,\s*|[.;]\s+|\s+)(?:worn|being worn|held|being held|resting on (?:his|her|their)|on (?:his|her|their)|placed on|perched on|sitting on|in (?:shots?|scenes?) \d+|which (?:he|she|they)|pulled down)\b.*$", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Handling();

    internal static FilmSubject Product(FilmSubject aSubject)
    {
        if (!aSubject.Name.StartsWith("prop_", StringComparison.Ordinal)) return aSubject;
        var vAppearance = Handling().Replace(aSubject.Description, "").Trim(' ', ',', '.');
        return vAppearance.Length > 0 ? aSubject with { Description = vAppearance } : aSubject;
    }

    internal static string Visual(string aText, bool aCartoon) =>
        (aCartoon ? Photographic() : Modelled()).Replace(aText, "").Replace(" ,", "").Replace(" .", ".").Replace(",.", ".").Trim(' ', ',');

    internal static FilmDraft Apply(FilmDraft aDraft, FilmSettings aSettings)
    {
        string Clean(string aText) => Visual(aText, aSettings.Cartoon);
        foreach (var vSubject in aDraft.Subjects)
        {
            vSubject.Cartoon = aSettings.Cartoon;
            vSubject.Description = Clean(vSubject.Description);
            vSubject.Details = Clean(vSubject.Details);
        }
        return aDraft with
        {
            Settings = aSettings,
            Sequences = aDraft.Sequences.Select(aSequence => aSequence with
            {
                Layout = Clean(aSequence.Layout), Continuity = Clean(aSequence.Continuity),
                Wardrobe = Clean(aSequence.Wardrobe), Rules = Clean(aSequence.Rules),
                Performance = Clean(aSequence.Performance),
                Shots = aSequence.Shots.Select(aShot => aShot with { Action = Clean(aShot.Action) }).ToArray()
            }).ToList()
        };
    }
}
