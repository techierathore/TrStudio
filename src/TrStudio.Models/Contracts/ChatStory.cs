using System.Globalization;
using System.Text.RegularExpressions;

namespace TrStudio.Models.Contracts;

/// <summary>The chat a film's story came from.</summary>
/// <param name="ChatId">The chat.</param>
/// <param name="Title">Its title when the story was taken.</param>
public sealed record FilmFromChat(Guid ChatId, string Title)
{
    /// <summary>Said where a rented computer cannot be chosen, and by the engine when one is asked for (REQ-UI-220).</summary>
    public const string OnlyHere = "This story came from a chat, so its film is made on this Mac. A rented computer cannot be used for it.";
}

/// <summary>
/// How the words of a chat become the story of a film (REQ-UI-220). One message is taken exactly as it is. Several are put one below the other,
/// each under a line that says who wrote it, so that nothing of them is changed or lost. The address of Films names the messages by their
/// place in the chat, so the words themselves never stand in an address.
/// </summary>
public static partial class ChatStory
{
    private const int MostNumbers = 5000;

    /// <summary>Puts the messages together.</summary>
    /// <param name="aMessages">Who wrote each message, and its words.</param>
    /// <returns>The story's text.</returns>
    public static string Build(IReadOnlyList<(string Who, string Text)> aMessages) => aMessages.Count == 1
        ? aMessages[0].Text
        : string.Join("\n\n", aMessages.Select(aOne => $"{Mark(aOne.Who)}\n{aOne.Text}"));

    /// <summary>The line above a message.</summary>
    /// <param name="aWho">Who wrote it.</param>
    /// <returns>The line.</returns>
    public static string Mark(string aWho)
    {
        var vWho = Breaks().Replace(aWho, " ").Trim();
        return $"[Chat · {(vWho.Length == 0 ? "Somebody" : vWho.Length > 60 ? vWho[..60] : vWho)}]";
    }

    /// <summary>Whether the text is made of several messages of a chat. Scenes inside one of them are then not the whole story.</summary>
    /// <param name="aText">The text.</param>
    public static bool IsSeveral(string aText) => Marks().IsMatch(aText);

    /// <summary>Writes places in a chat, such as 1-5,8.</summary>
    /// <param name="aNumbers">The places, from 1.</param>
    public static string WriteNumbers(IEnumerable<int> aNumbers)
    {
        var vParts = new List<(int From, int To)>();
        foreach (var vNumber in aNumbers.Where(aNumber => aNumber > 0).Distinct().Order())
        {
            if (vParts.Count > 0 && vParts[^1].To == vNumber - 1)
            {
                vParts[^1] = (vParts[^1].From, vNumber);
            }
            else
            {
                vParts.Add((vNumber, vNumber));
            }
        }

        return string.Join(",", vParts.Select(aPart => aPart.From == aPart.To
            ? aPart.From.ToString(CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{aPart.From}-{aPart.To}")));
    }

    /// <summary>Reads places in a chat. Anything that is not such a list gives none, so that no part of a chat is taken by mistake.</summary>
    /// <param name="aText">For example 1-5,8.</param>
    public static IReadOnlyList<int> ReadNumbers(string? aText)
    {
        var vAll = new SortedSet<int>();
        foreach (var vPart in (aText ?? string.Empty).Split(',', StringSplitOptions.TrimEntries))
        {
            var vEnds = vPart.Split('-');
            if (vEnds.Length > 2 || !Number(vEnds[0], out var vFrom) || !Number(vEnds[^1], out var vTo) || vTo < vFrom || vTo - vFrom >= MostNumbers - vAll.Count)
            {
                return [];
            }

            vAll.UnionWith(Enumerable.Range(vFrom, vTo - vFrom + 1));
        }

        return [.. vAll];

        static bool Number(string aOne, out int aNumber) => int.TryParse(aOne, NumberStyles.None, CultureInfo.InvariantCulture, out aNumber) && aNumber > 0;
    }

    /// <summary>
    /// What an answer shows, in a few words, for Video and Image Studio (REQ-UI-221): the prompt the answer gives in a block of its own, else the place
    /// and action of its first scene, else its first sentences. It is taken out of the answer; no model is asked.
    /// </summary>
    /// <param name="aAnswer">The answer.</param>
    public static string Visual(string aAnswer)
    {
        if (Block().Match(aAnswer) is { Success: true } vBlock && vBlock.Groups[1].Value.Trim() is { Length: > 0 } vPrompt && vPrompt[0] is not ('{' or '['))
        {
            return Short(Blanks().Replace(vPrompt, " "));
        }

        var vLines = aAnswer.Split('\n').Select(aLine => aLine.Replace("**", string.Empty, StringComparison.Ordinal).Trim().TrimStart('#', '>', '*', '-', '•', ' ')).Where(aLine => aLine.Length > 0).ToList();
        var vScene = new[] { Places(), Actions() }.Select(aLabel => vLines.Select(aLine => aLabel.Match(aLine)).FirstOrDefault(aMatch => aMatch.Success)?.Groups[1].Value.Trim() ?? string.Empty).ToArray();
        if (vScene.All(aPart => aPart.Length > 0))
        {
            return Short($"{vScene[0].TrimEnd('.', '।')}. {vScene[1]}");
        }

        // "Sure, here is the story:" is no part of what is seen.
        var vSeen = vLines.Where(aLine => !aLine.EndsWith(':')).ToList();
        return Short(Blanks().Replace(string.Join(" ", vSeen.Count > 0 ? vSeen : vLines), " "));
    }

    private static string Short(string aText)
    {
        const int cMost = 600;
        if (aText.Length <= cMost)
        {
            return aText;
        }

        var vEnd = aText.LastIndexOfAny(['.', '!', '?', '।', '…'], cMost - 1);
        vEnd = vEnd > cMost / 4 ? vEnd + 1 : aText.LastIndexOf(' ', cMost - 1) is > 0 and var vBlank ? vBlank : cMost;
        return aText[..vEnd].TrimEnd();
    }

    [GeneratedRegex(@"```[^\n`]*\n(.*?)```", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Block();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Blanks();

    [GeneratedRegex(@"^(?:place|setting|location|स्थान|जगह)\s*:\s*(\S.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Places();

    [GeneratedRegex(@"^(?:action|description|visuals?|क्रिया|एक्शन)\s*:\s*(\S.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Actions();

    [GeneratedRegex(@"^\[Chat · [^\]\r\n]{1,60}\][ \t]*\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Marks();

    [GeneratedRegex(@"[\]\r\n]+", RegexOptions.CultureInvariant)]
    private static partial Regex Breaks();
}
