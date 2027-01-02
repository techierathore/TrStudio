using System.Text.RegularExpressions;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>
/// BRD-369 (Codex review of 30 Dec 2026, finding 3): a scene whose spoken words take longer than one shot is made in parts, in order. It is
/// cut at line boundaries; a line that is too long by itself is first cut at its sentences, spoken by the same person. Every word, speaker and
/// the order are kept; each part keeps the scene's place, people, hands, props and action, so the parts join into the scene.
/// </summary>
public static partial class CartoonParts
{
    /// <summary>The sentences of a line, each with its own end mark, in order; a line of one sentence comes back whole.</summary>
    /// <param name="aWords">The line's words.</param>
    /// <returns>The sentences.</returns>
    public static IReadOnlyList<string> Sentences(string aWords) =>
        SentenceEnd().Split(aWords.Trim()).Select(aSentence => aSentence.Trim()).Where(aSentence => aSentence.Length > 0).ToList();

    /// <summary>The lines grouped into parts in order, each part's words fitting one shot; null when one line alone does not fit.</summary>
    /// <param name="aSeconds">Each line's spoken seconds, in order.</param>
    /// <param name="aLongest">The longest one shot can be.</param>
    /// <returns>The line numbers (from 0) of each part.</returns>
    public static IReadOnlyList<IReadOnlyList<int>>? Groups(IReadOnlyList<double> aSeconds, double aLongest)
    {
        var vGroups = new List<IReadOnlyList<int>>();
        var vCurrent = new List<int>();
        for (var vIndex = 0; vIndex < aSeconds.Count; vIndex++)
        {
            if (Needed([aSeconds[vIndex]]) > aLongest)
            {
                return null;
            }

            if (vCurrent.Count > 0 && Needed(vCurrent.Append(vIndex).Select(aItem => aSeconds[aItem]).ToList()) > aLongest)
            {
                vGroups.Add(vCurrent);
                vCurrent = [];
            }

            vCurrent.Add(vIndex);
        }

        if (vCurrent.Count > 0)
        {
            vGroups.Add(vCurrent);
        }

        return vGroups;
    }

    /// <summary>One part of a scene: the scene with some of its lines.</summary>
    /// <param name="aScene">The scene.</param>
    /// <param name="aLines">The part's lines.</param>
    /// <returns>The part.</returns>
    public static CartoonScene Part(CartoonScene aScene, IEnumerable<CartoonLine> aLines) => new()
    {
        Number = aScene.Number,
        People = [.. aScene.People],
        Place = aScene.Place,
        Setting = aScene.Setting,
        Hands = aScene.Hands,
        Props = aScene.Props,
        Action = aScene.Action,
        OriginalSeen = aScene.OriginalSeen,
        Lines = [.. aLines],
        OnScreenText = aScene.OnScreenText,
        Seconds = 0,
    };

    private static double Needed(IReadOnlyList<double> aSeconds) => aSeconds.Sum() + CartoonPrompt.RoomSeconds + (CartoonPrompt.TurnSeconds * (aSeconds.Count - 1));

    [GeneratedRegex(@"(?<=[.?!।])\s+")]
    private static partial Regex SentenceEnd();
}
