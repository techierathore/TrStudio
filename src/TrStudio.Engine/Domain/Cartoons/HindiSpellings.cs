using System.Globalization;
using System.Text;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>
/// The one list of Hindi words that are written two ways and said the same (Astra check of 31 Dec 2026, point 4): with or without
/// chandrabindu (हूँ / हूं) or a nukta (ज़रा / जरा). Only these may differ by such a mark; every other pair must match letter for letter,
/// because हँस / हंस (laugh, swan) and राज / राज़ (rule, secret) are different words. The speech check (SpeechCheckClient) and the cartoon
/// line check (CartoonWords) both use it. Add a word here when a story needs it.
/// </summary>
public static class HindiSpellings
{
    /// <summary>The words, in their marked spelling.</summary>
    private static readonly string[] Words =
    [
        "हूँ", "हाँ", "माँ", "यहाँ", "वहाँ", "कहाँ", "जहाँ", "पाँच", "आँख", "आँखें", "मुँह", "गाँव", "चाँद",
        // The project's own stories (reel-06, the episode scripts in the tests).
        "जाऊँगा", "जाऊँगी", "ढूँढो", "ढूँढ", "लूँ", "चीज़", "चीज़ें", "इंतज़ार", "ग़ायब", "पेड़", "ज़रा", "ख़ाली", "हज़ार",
    ];

    private static readonly HashSet<string> Keys = Words.Select(Plain).ToHashSet(StringComparer.Ordinal);

    /// <summary>A word without nukta and with chandrabindu read as anusvara, composed, lower case: the key two spellings share.</summary>
    /// <param name="aWord">A word.</param>
    /// <returns>The key.</returns>
    public static string Plain(string aWord)
    {
        var vOut = new StringBuilder(aWord.Length);
        foreach (var vLetter in aWord.Normalize(NormalizationForm.FormD))
        {
            if (vLetter != '\u093C')
            {
                vOut.Append(vLetter == '\u0901' ? '\u0902' : vLetter);
            }
        }

        return vOut.ToString().Normalize(NormalizationForm.FormC).ToLower(CultureInfo.InvariantCulture);
    }

    /// <summary>The word as the checks compare it: the shared key for a known word, else the word itself, composed and in lower case.</summary>
    /// <param name="aWord">A word.</param>
    /// <returns>The form to compare.</returns>
    public static string Canon(string aWord)
    {
        var vKey = Plain(aWord);
        return Keys.Contains(vKey) ? vKey : aWord.Normalize(NormalizationForm.FormC).ToLower(CultureInfo.InvariantCulture);
    }

    /// <summary>Whether two words differ only by a mark (chandrabindu or anusvara, a nukta) and are not a known equal spelling.</summary>
    /// <param name="aOne">A word.</param>
    /// <param name="aOther">Another.</param>
    /// <returns>True for two different words that look alike, such as हँस and हंस.</returns>
    public static bool OnlyAMarkApart(string aOne, string aOther) => Canon(aOne) != Canon(aOther) && Plain(aOne) == Plain(aOther);
}
