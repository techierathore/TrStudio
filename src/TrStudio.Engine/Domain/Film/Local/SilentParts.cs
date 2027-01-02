using System.Text.RegularExpressions;
using TrStudio.Engine.Domain.Cartoons;

namespace TrStudio.Engine.Domain.Film.Local;

/// <summary>
/// The words of each part of a silent shot that is longer than one clip. The parts follow each other in time, so each gets the next piece of the action:
/// with the same words in every part a person would sit down twice. The plan shows exactly these words.
/// </summary>
internal static partial class SilentParts
{
    /// <summary>
    /// The words of each part of a scene. A scene without a place of its own, as in most episode files, tells the place inside the action; there a
    /// sentence that names nobody in the shot is a description, no step, and stays with every part.
    /// </summary>
    /// <param name="aScene">The scene.</param>
    /// <param name="aParts">How many parts it is made in.</param>
    /// <returns>One text for each part.</returns>
    internal static IReadOnlyList<string> Actions(CartoonScene aScene, int aParts)
    {
        var vSteps = Steps(aScene.Action);
        bool Acts(string aStep) => Someone().IsMatch(aStep) || aScene.People.Any(aName => aStep.Contains(aName, StringComparison.OrdinalIgnoreCase));
        if (aParts <= 1 || aScene.Place.Trim().Length > 0 || vSteps.All(Acts) || !vSteps.Any(Acts))
        {
            return Actions(aScene.Action, aParts);
        }

        var vStays = string.Join(' ', vSteps.Where(aStep => !Acts(aStep)));
        return [.. Actions(string.Join(' ', vSteps.Where(Acts)), aParts).Select(aWords => $"{aWords} {vStays}")];
    }

    /// <summary>Shares an action out over the parts, in its own order.</summary>
    /// <param name="aAction">What happens in the shot.</param>
    /// <param name="aParts">How many parts it is made in.</param>
    /// <returns>One text for each part. An action with fewer steps than parts is begun in one part and ended in a later one.</returns>
    internal static IReadOnlyList<string> Actions(string aAction, int aParts)
    {
        if (aParts <= 1)
        {
            return [aAction];
        }

        var vSteps = Steps(aAction);
        if (vSteps.Count == 0)
        {
            return [.. Enumerable.Repeat(string.Empty, aParts)];
        }

        if (vSteps.Count >= aParts)
        {
            return [.. Enumerable.Range(0, aParts).Select(aPart => string.Join(' ', vSteps.Where((_, aIndex) => aIndex * aParts / vSteps.Count == aPart)))];
        }

        var vOf = Enumerable.Range(0, aParts).Select(aPart => aPart * vSteps.Count / aParts).ToList();
        return [.. vOf.Select((aStep, aPart) => (Begins: aPart == 0 || vOf[aPart - 1] != aStep, Ends: aPart == aParts - 1 || vOf[aPart + 1] != aStep) switch
        {
            (true, true) => vSteps[aStep],
            (true, false) => $"Only the beginning of this movement: {vSteps[aStep]}",
            (false, false) => $"This movement has begun already. From here it goes on, does not start again and does not end yet: {vSteps[aStep]}",
            _ => $"This movement has begun already. From here it goes on to its end and does not start again: {vSteps[aStep]}",
        })];
    }

    private static List<string> Steps(string aAction) => Between().Split(aAction.Trim()).Select(Whole).Where(aStep => aStep.Length > 0).ToList();

    private static string Whole(string aStep)
    {
        var vStep = aStep.Trim();
        return vStep.Length == 0 ? vStep : $"{char.ToUpperInvariant(vStep[0])}{vStep[1..]}{(vStep[^1] is '.' or '!' or '?' or '\u0964' or '\u2026' ? string.Empty : ".")}";
    }

    // The end of a sentence but not of a title such as "Mr.", a semicolon, and "then" after a comma or "and". A bare "and" may join two people or two things.
    [GeneratedRegex(@"(?<!\b(?:Mr|Mrs|Ms|Dr|St|Prof)\.)(?<=[.!?\u0964\u2026])\s+|;\s+|(?:,\s+(?:and\s+)?|\s+and\s+)(?=then\s)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Between();

    [GeneratedRegex(@"(?<![\p{L}\p{M}])(?:he|she|they|him|her|his|their|them|both|everyone|someone|\u0935\u0939|\u0935\u0947|\u0926\u094b\u0928\u094b\u0902)(?![\p{L}\p{M}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Someone();
}
