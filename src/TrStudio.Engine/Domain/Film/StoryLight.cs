using System.Text.RegularExpressions;

namespace TrStudio.Engine.Domain.Film;

/// <summary>
/// The light a story asks for, in its own words: the hour ("at night") and what gives the light ("one yellow lamp"). Nothing is made up here; a place
/// that says nothing about its light has none, and then the film asks for plain light and never for daylight.
/// </summary>
internal static partial class StoryLight
{
    /// <summary>What is asked when the story says nothing about the light.</summary>
    internal const string Plain = "Plain, even light that suits the place.";

    /// <summary>The light a place's words name, in their order; empty when they name none.</summary>
    internal static string Of(string aPlace) => string.Join(", ", Clauses(aPlace).SelectMany((aClause, aIndex) => IsAll(aClause, aIndex) ? [aClause] : Phrase().Matches(aClause).Select(aMatch => aMatch.Value.Trim())).Where(aPart => aPart.Length > 0));

    /// <summary>The hour an action names ("At dawn she opens the door"); empty when it names none. A lamp somebody switches is an action and no light of the whole shot.</summary>
    internal static string InAction(string aAction) => Hour().Match(aAction) is { Success: true } vHour ? vHour.Value.Trim() : string.Empty;

    /// <summary>A place's words without the light they name; the place itself stays as written.</summary>
    internal static string Without(string aPlace)
    {
        var vLeft = Clauses(aPlace).Where((aClause, aIndex) => !IsAll(aClause, aIndex)).Select(aClause => Spaces().Replace(Phrase().Replace(aClause, " "), " ").Trim()).Where(aClause => aClause.Length > 0);
        return string.Join(", ", vLeft);
    }

    /// <summary>The sentence about the light for a picture or a sheet.</summary>
    internal static string Sentence(string aLight) => aLight.Length == 0 ? Plain : $"The light is as the story has it: {aLight}.";

    private static IEnumerable<string> Clauses(string aText) => aText.Split([',', ';', '.'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // The first clause names the place, so only the light in it is taken out; a later one that begins with a lamp is all light.
    private static bool IsAll(string aClause, int aIndex) => aIndex > 0 && Whole().IsMatch(aClause);

    private const string cHour = @"(?:mornings?|noon|midday|afternoon|evening|dusk|dawn|twilight|sunset|sunrise|nightfall|night|midnight|daytime)";
    private const string cKind = @"(?:(?:the|a|an|this|that|one|same|early|late|next|following|deep|winter|summer|autumn|spring|monsoon|rainy|sunny|warm|cold|dark|bright|quiet|gr[ae]y|clear|foggy|cloudy|misty)\s+){0,4}";

    // "light" alone may be a colour ("light blue") or a weight, so it counts only at the end of its words or before where it comes from.
    private const string cSource = @"(?:(?<!traffic )lights|light(?=\s*(?:$|[,;.])|\s+(?:from|through|on|in|over|of|at|and|only|falls?|comes?|shin)\b)|(?:street)?lamps?|lanterns?|bulbs?|candles?|chandeliers?|torch(?:es)?|spotlights?|floodlights?|headlights?|campfire|bonfire|firelight|neon|moon(?:light)?|sun(?:light|shine)?|daylight|lamplight|candlelight|diyas?)(?![\p{L}])";
    private const string cPhrase = @"(?<![\p{L}\p{M}])(?:"
        + @"(?:(?:still|just|only|now|early|late|deep)\s+)?(?:at|by|before|after|around|in|on|during|towards?)\s+" + cKind + cHour + @"(?![\p{L}])(?:\s+(?:light|sun|sky))?"
        + @"|" + cKind + cHour + @"(?=\s*(?:$|[,;.]))"
        + @"|by day(?![\p{L}])|in (?:the )?(?:dark|darkness|shade|half-dark)(?![\p{L}])"
        + @"|(?:(?:dimly|brightly|softly|warmly|barely|only|well|poorly)[ -])?lit\s+(?:only\s+|just\s+)?(?:by|with|from)\s+[^,;.]*"
        + @"|(?:with|under|by|in|from)\s+(?:(?!(?:with|and|a view)\b)[\p{L}-]+\s+){0,4}?" + cSource + @"(?:\s+(?:of|from|through|in|on|over|above)\s+(?:the\s+|a\s+|an\s+)?[\p{L}-]+)?"
        + @"|(?:(?:dimly|brightly|softly|warmly|well|poorly|half)[ -])?(?:lit|unlit|sunny|sunlit|moonlit|candlelit|lamplit|floodlit|gloomy|shadowy|dim|dark|bright)(?![\p{L}])(?!\s+(?:red|blue|green|yellow|orange|pink|purple|brown|white|gr[ae]y|wood|wooden|colou?red?|colou?rs)\b)"
        + @"|(?:देर |आधी )?(?:रात|शाम|सुबह|दोपहर)(?![\p{L}\p{M}])(?:\s(?:को|में|का समय|के समय)(?![\p{L}\p{M}]))?"
        + @")";

    [GeneratedRegex(cPhrase, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Phrase();

    [GeneratedRegex(@"^(?:(?:now|still|only|just|and|but|then|with|by|under)\s+)*(?:" + cPhrase + @"$|(?:(?!(?:with|and|in|on|beside|under|near)\b)[\p{L}-]+\s+){0,4}?" + cSource + @")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Whole();

    [GeneratedRegex(@"(?<![\p{L}\p{M}])(?:(?:at|by|in|on|before|after|towards?)\s+" + cKind + cHour + @"|by (?:day|candlelight|moonlight|lamplight|firelight)|in the dark)(?![\p{L}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Hour();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();
}
