using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>One word the speech check heard and when.</summary>
/// <param name="Word">The word.</param>
/// <param name="Start">Its start, in seconds.</param>
/// <param name="End">Its end, in seconds.</param>
public sealed record HeardWord(string Word, double Start, double End);

/// <summary>What was heard in a sound, two ways: the whole at once, and pause by pause (which does not drop a line said again).</summary>
/// <param name="Whole">The words of the whole sound.</param>
/// <param name="Pieces">The words heard pause by pause; empty when the check did not listen that way.</param>
public sealed record CartoonHeard(IReadOnlyList<HeardWord> Whole, IReadOnlyList<HeardWord> Pieces)
{
    /// <summary>The whole as text.</summary>
    public string Text => string.Join(" ", Whole.Select(aWord => aWord.Word));

    /// <summary>The pieces as text.</summary>
    public string PiecesText => string.Join(" ", Pieces.Select(aWord => aWord.Word));
}

/// <summary>What is wrong with a sound against the words it should say.</summary>
public enum CartoonVerdictKind
{
    /// <summary>Every word, once.</summary>
    Right,

    /// <summary>A repeat at the end; the sound is right when it stops at <see cref="CartoonVerdict.CutAt"/>.</summary>
    RightWhenCut,

    /// <summary>Words missing or wrong.</summary>
    WrongWords,

    /// <summary>Something said twice that cannot be cut off the end.</summary>
    SaidTwice,

    /// <summary>More was said than the story has.</summary>
    ExtraWords
}

/// <summary>The verdict on one sound.</summary>
/// <param name="Kind">What was found.</param>
/// <param name="Heard">The words heard.</param>
/// <param name="Why">A plain phrase that says what is wrong; empty when right.</param>
/// <param name="CutAt">Where to stop the clip, in seconds, when a repeat at the end is to be cut.</param>
/// <param name="Score">How good the sound is, 0 to 100, to keep the best of several tries.</param>
public sealed record CartoonVerdict(CartoonVerdictKind Kind, string Heard, string Why, double? CutAt, int Score)
{
    /// <summary>Whether the sound can be used (as it is, or cut).</summary>
    public bool Ok => Kind is CartoonVerdictKind.Right or CartoonVerdictKind.RightWhenCut;
}

/// <summary>
/// Compares what was heard with what the story says (BRD-339, BRD-341): wrong or missing words, a line said twice, also a short one, and
/// where a repeat at the end starts. A listener writes the same Hindi sound in more than one spelling, so words are compared by how
/// alike they are, and a spelling the check already used for the approved voice line is accepted in the clip. Pure; no model is used.
/// </summary>
public static partial class CartoonWords
{
    /// <summary>How alike two words must be to count as the same (0 to 1).</summary>
    private const double AlikeAt = 0.7;

    /// <summary>
    /// The words of a text without punctuation and case. A nukta or chandrabindu is dropped only in the known equal spellings
    /// (HindiSpellings: हूँ / हूं); any other word keeps every mark, since हँस and हंस are two words (Astra check of 31 Dec 2026).
    /// </summary>
    /// <param name="aText">The text.</param>
    /// <returns>The words.</returns>
    public static IReadOnlyList<string> Split(string? aText)
    {
        var vText = (aText ?? string.Empty).Normalize(NormalizationForm.FormC).ToLowerInvariant();
        return Separators().Split(vText).Where(aWord => aWord.Length > 0).Select(HindiSpellings.Canon).ToList();
    }

    /// <summary>Whether two words sound the same to the check.</summary>
    /// <param name="aOne">A word.</param>
    /// <param name="aOther">Another.</param>
    /// <returns>True when alike.</returns>
    public static bool Alike(string aOne, string aOther)
    {
        if (aOne == aOther)
        {
            return true;
        }

        // Two words a mark apart that are not a known equal spelling are different words, however alike (राज / राज़).
        if (HindiSpellings.OnlyAMarkApart(aOne, aOther))
        {
            return false;
        }

        // A word that changes the meaning (a no, a not, a number) is the same only as one of its own spellings (Codex check of 30 Dec 2026, B1).
        var (vOne, vOther) = (Meaning(aOne), Meaning(aOther));
        return vOne is not null || vOther is not null ? vOne == vOther : MarksAgree(aOne, aOther) && Ratio(aOne, aOther) >= AlikeAt;
    }

    /// <summary>
    /// Whether two runs carry the same spelling marks (nukta, chandrabindu, anusvara) in the same order (check of 31 Dec 2026, point 4):
    /// known equal spellings come here already without them (HindiSpellings.Canon), so राज़ joined or alone never passes as राज.
    /// </summary>
    internal static bool MarksAgree(string aOne, string aOther)
    {
        static string Marks(string aText) => new(aText.Where(aLetter => aLetter is '\u093C' or '\u0901' or '\u0902').ToArray());
        return Marks(aOne) == Marks(aOther);
    }

    /// <summary>Whether every word that differs is a name of the story in the same place, with no word missing or added (B2).</summary>
    /// <param name="aSaid">The story's words.</param>
    /// <param name="aHeard">What was heard.</param>
    /// <param name="aNames">The story's names.</param>
    /// <returns>True when only names differ.</returns>
    public static bool OnlyNamesDiffer(string aSaid, string aHeard, IEnumerable<string> aNames)
    {
        var (vSaid, vHeard) = (Split(aSaid), Split(aHeard));
        var vNames = aNames.SelectMany(aName => Split(aName)).ToHashSet(StringComparer.Ordinal);
        if (vSaid.Count != vHeard.Count || vNames.Count == 0)
        {
            return false;
        }

        // Astra check of 31 Dec 2026, point 3: another cast member's name is refused first, even where ordinary likeness would take it;
        // then each word that differs must be a story name heard as something like that same name, not as anything at all.
        if (CastSwap(vSaid, vHeard, vNames) is not null)
        {
            return false;
        }

        var vDiffers = Enumerable.Range(0, vSaid.Count).Where(aIndex => !Alike(vSaid[aIndex], vHeard[aIndex])).ToList();
        return vDiffers.Count > 0 && vDiffers.All(aIndex => IsName(vSaid[aIndex], vNames) && Meaning(vHeard[aIndex]) is null && LikeName(vSaid[aIndex], vHeard[aIndex]));
    }

    /// <summary>Whether a heard word is like the one name that was said, in its own script or the other (टैरा for तारा, Gopee for Gopi).</summary>
    private static bool LikeName(string aName, string aHeard) => aName == aHeard || Ratio(Latin(aName), Latin(aHeard)) >= 0.75;

    /// <summary>
    /// The people named out of their place (check of 31 Dec 2026, point 3): the cast's names are found in the line read as one run of
    /// letters, so a word boundary moved or a word split or joined changes nothing, and those heard must come in the line's order. A name
    /// the listener spelt its own way is not found and is judged by likeness; another cast member's name, or a swap, is wrong. Names that
    /// read the same in Latin (तारा and Tara) are one person. Null when the order holds; else the name heard out of place.
    /// </summary>
    /// <param name="aSaid">The story's words.</param>
    /// <param name="aHeard">The words heard.</param>
    /// <param name="aNames">The story's names, as Split gives them.</param>
    /// <param name="aRepeats">How many times the line may follow itself (a repeat that will be cut).</param>
    /// <returns>The name heard out of place, or null.</returns>
    internal static string? CastSwap(IReadOnlyList<string> aSaid, IReadOnlyList<string> aHeard, IReadOnlyCollection<string> aNames, int aRepeats = 1)
    {
        var vPeople = aNames.Select(aName => Latin(aName)).Where(aName => aName.Length > 1).Distinct(StringComparer.Ordinal).ToList();
        if (vPeople.Count < 2)
        {
            return null;
        }

        var vSaid = Enumerable.Repeat(People(aSaid), Math.Max(1, aRepeats)).SelectMany(aList => aList).ToList();
        var vAt = 0;
        foreach (var vPerson in People(aHeard))
        {
            while (vAt < vSaid.Count && vSaid[vAt] != vPerson)
            {
                vAt++;
            }

            if (vAt == vSaid.Count)
            {
                return vPerson;
            }

            vAt++;
        }

        return null;

        // The people in order of where their names begin in the line read as one run, the longest name first where two begin together.
        List<string> People(IReadOnlyList<string> aWords)
        {
            var vRun = string.Concat(aWords.Select(Latin));
            var vFound = new List<(int At, string Person)>();
            foreach (var vPerson in vPeople)
            {
                for (var vIndex = vRun.IndexOf(vPerson, StringComparison.Ordinal); vIndex >= 0; vIndex = vRun.IndexOf(vPerson, vIndex + 1, StringComparison.Ordinal))
                {
                    vFound.Add((vIndex, vPerson));
                }
            }

            var vOut = new List<string>();
            var vEnd = -1;
            foreach (var (vIndex, vPerson) in vFound.OrderBy(aOne => aOne.At).ThenByDescending(aOne => aOne.Person.Length))
            {
                if (vIndex >= vEnd)
                {
                    vOut.Add(vPerson);
                    vEnd = vIndex + vPerson.Length;
                }
            }

            return vOut;
        }
    }

    /// <summary>Whether a word is one of the story's names, in its own script or the other (तारा is Tara).</summary>
    private static bool IsName(string aWord, HashSet<string> aNames) =>
        aNames.Contains(aWord) || aNames.Any(aName => Ratio(Latin(aName), Latin(aWord)) >= 0.75);

    /// <summary>A rough Latin reading of a Devanagari word, long vowels made short, for comparing names only.</summary>
    internal static string Latin(string aWord)
    {
        var vOut = new StringBuilder();
        for (var vIndex = 0; vIndex < aWord.Length; vIndex++)
        {
            var vLetter = aWord[vIndex];
            if (cConsonants.TryGetValue(vLetter, out var vSound))
            {
                vOut.Append(vSound);
                var vNext = vIndex + 1 < aWord.Length ? aWord[vIndex + 1] : '\0';
                if (vNext != '\0' && cConsonants.ContainsKey(vNext))
                {
                    vOut.Append('a');
                }
            }
            else if (cVowels.TryGetValue(vLetter, out var vVowel))
            {
                vOut.Append(vVowel);
            }
            else if (vLetter is not ('्' or 'ं' or 'ः' or 'ँ' or '़'))
            {
                vOut.Append(vLetter);
            }
        }

        return vOut.ToString().Replace("aa", "a", StringComparison.Ordinal).Replace("ee", "i", StringComparison.Ordinal).Replace("oo", "u", StringComparison.Ordinal);
    }

    private static readonly Dictionary<char, string> cConsonants = new()
    {
        ['क'] = "k", ['ख'] = "kh", ['ग'] = "g", ['घ'] = "gh", ['च'] = "ch", ['छ'] = "chh", ['ज'] = "j", ['झ'] = "jh", ['ट'] = "t", ['ठ'] = "th", ['ड'] = "d",
        ['ढ'] = "dh", ['ण'] = "n", ['त'] = "t", ['थ'] = "th", ['द'] = "d", ['ध'] = "dh", ['न'] = "n", ['प'] = "p", ['फ'] = "ph", ['ब'] = "b", ['भ'] = "bh",
        ['म'] = "m", ['य'] = "y", ['र'] = "r", ['ल'] = "l", ['व'] = "v", ['श'] = "sh", ['ष'] = "sh", ['स'] = "s", ['ह'] = "h",
    };

    private static readonly Dictionary<char, string> cVowels = new()
    {
        ['अ'] = "a", ['आ'] = "a", ['इ'] = "i", ['ई'] = "i", ['उ'] = "u", ['ऊ'] = "u", ['ए'] = "e", ['ऐ'] = "ai", ['ओ'] = "o", ['औ'] = "au",
        ['ा'] = "a", ['ि'] = "i", ['ी'] = "i", ['ु'] = "u", ['ू'] = "u", ['े'] = "e", ['ै'] = "ai", ['ो'] = "o", ['ौ'] = "au", ['ृ'] = "ri",
    };

    /// <summary>The meaning group of a word that changes what a line means (no, not, never, नहीं, न, मत, a number), or null.</summary>
    /// <param name="aWord">A word as Split gives it.</param>
    /// <returns>The group's name, or null.</returns>
    public static string? Meaning(string aWord)
    {
        if (aWord.Length > 0 && aWord.All(char.IsDigit))
        {
            // Any script's digits (१२ is 12): each digit's value, so Devanagari and Latin numbers are one number and nothing throws.
            var vDigits = new string(aWord.Select(aDigit => (char)('0' + (int)char.GetNumericValue(aDigit))).ToArray()).TrimStart('0');
            return "n" + (vDigits.Length == 0 ? "0" : vDigits);
        }

        return MeaningWords.TryGetValue(aWord, out var vGroup) ? vGroup : null;
    }

    private static readonly Dictionary<string, string> MeaningWords = Groups(
        [("no", "no"), ("not", "not n't nahin nahi nahiin नहीं नही"), ("never", "never kabhi-nahin"), ("na", "na न ना"), ("mat", "mat मत"),
        ("none", "none nothing nobody kuch-nahin"), ("half", "half aadha आधा"),
        ("first", "first pehla pahla पहला"), ("second", "second doosra dusra दूसरा"), ("third", "third teesra तीसरा"),
        ("n100", "hundred sau सौ"), ("n1000", "thousand hazar hazaar हज़ार हजार"), ("n100000", "lakh lac लाख"), ("n10000000", "crore karod करोड़ करोड")],
        Numbers());

    /// <summary>
    /// Every number from 0 to 99 in English, Hindi and Hinglish (check of 31 Dec 2026, point 5): thirteen and thirty, सत्रह and सत्तर, unnis
    /// and untis sound alike, so each is a protected word of its own number. English 21 to 99 are two words (twenty one), each protected.
    /// </summary>
    private static IEnumerable<(string Group, string Words)> Numbers()
    {
        string[] vEnglish = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen",
            "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
        string[] vTens = ["", "", "twenty", "thirty", "forty fourty", "fifty", "sixty", "seventy", "eighty", "ninety"];
        string[] vHindi = ("शून्य एक दो तीन चार पाँच/पांच छह/छः/छे सात आठ नौ दस ग्यारह बारह तेरह चौदह पंद्रह/पन्द्रह सोलह सत्रह अठारह उन्नीस बीस इक्कीस बाईस तेईस चौबीस "
            + "पच्चीस छब्बीस सत्ताईस अट्ठाईस उनतीस तीस इकतीस बत्तीस तैंतीस चौंतीस पैंतीस छत्तीस सैंतीस अड़तीस उनतालीस चालीस इकतालीस बयालीस तैंतालीस "
            + "चवालीस पैंतालीस छियालीस सैंतालीस अड़तालीस उनचास पचास इक्यावन बावन तिरपन चौवन पचपन छप्पन सत्तावन अट्ठावन उनसठ साठ इकसठ बासठ तिरसठ "
            + "चौंसठ पैंसठ छियासठ सड़सठ अड़सठ उनहत्तर सत्तर इकहत्तर बहत्तर तिहत्तर चौहत्तर पचहत्तर छिहत्तर सतहत्तर अठहत्तर उन्यासी/उनासी अस्सी इक्यासी "
            + "बयासी तिरासी चौरासी पचासी छियासी सत्तासी अट्ठासी नवासी नब्बे इक्यानवे बानवे तिरानवे चौरानवे पचानवे छियानवे सत्तानवे अट्ठानवे निन्यानवे").Split(' ');
        string[] vHinglish = ("shunya ek do teen char/chaar paanch/panch chhe/chhah saat aath nau das gyarah/gyaarah barah/baarah terah chaudah pandrah solah satrah "
            + "atharah unnis/unnees bees ikkis/ikkees baais teis chaubis/chaubees pachchis/pachchees chhabbis sattais atthais untis tees iktis battis taintis "
            + "chauntis paintis chhattis saintis adtis/artis untalis chalis/chaalis iktalis bayalis taintalis chavalis/chawalis paintalis chhiyalis saintalis "
            + "adtalis unchas pachas/pachaas ikyavan baavan/bavan tirpan chauvan pachpan chhappan sattavan atthavan unsath saath/sath iksath baasath tirsath "
            + "chaunsath painsath chhiyasath sadsath adsath unhattar sattar ikhattar bahattar tihattar chauhattar pachhattar chhihattar sathattar athhattar "
            + "unyasi/unaasi assi ikyasi bayasi tirasi chaurasi pachasi chhiyasi sattasi atthasi navasi nabbe ikyanve baanve tiranve chauranve pachanve "
            + "chhiyanve sattanve atthanve ninyanve").Split(' ');
        for (var vNumber = 0; vNumber < 100; vNumber++)
        {
            var vWords = new List<string> { vHindi[vNumber].Replace('/', ' '), vHinglish[vNumber].Replace('/', ' ') };
            if (vNumber < 20)
            {
                vWords.Add(vEnglish[vNumber]);
            }
            else if (vNumber % 10 == 0)
            {
                vWords.Add(vTens[vNumber / 10]);
            }

            yield return ("n" + vNumber.ToString(CultureInfo.InvariantCulture), string.Join(' ', vWords));
        }
    }

    private static Dictionary<string, string> Groups(IEnumerable<(string Group, string Words)> aGroups, IEnumerable<(string Group, string Words)> aNumbers)
    {
        var vAll = new Dictionary<string, string>(StringComparer.Ordinal);
        // The numbers first, so a word that is also a meaning word of its own ("do" is two and a verb, "na" is no) keeps its old group.
        foreach (var (vGroup, vWords) in aNumbers.Concat(aGroups))
        {
            foreach (var vWord in vWords.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                // The same normal form Split gives (HindiSpellings.Canon, lower case).
                vAll[HindiSpellings.Canon(vWord.Normalize(NormalizationForm.FormC).ToLowerInvariant())] = vGroup;
            }
        }

        return vAll;
    }

    /// <summary>Judges a sound.</summary>
    /// <param name="aText">The words the story has.</param>
    /// <param name="aHeard">What was heard.</param>
    /// <param name="aAlsoRight">What the check heard in the approved voice line of the same words (another spelling of them), or null.</param>
    /// <param name="aNames">The story's names: one of them heard in the place of another is wrong.</param>
    /// <returns>The verdict.</returns>
    public static CartoonVerdict Judge(string aText, CartoonHeard aHeard, string? aAlsoRight = null, IEnumerable<string>? aNames = null)
    {
        var vNames = (aNames ?? []).SelectMany(aName => Split(aName)).ToHashSet(StringComparer.Ordinal);
        var vVerdict = JudgeWords(aText, aHeard, aAlsoRight);
        var vRepeats = vVerdict.Kind == CartoonVerdictKind.RightWhenCut ? 1 + (Split(vVerdict.Heard).Count / Math.Max(1, Split(aText).Count)) : 1;
        if (vVerdict.Ok && CastSwap(Split(aText), Split(vVerdict.Heard), vNames, vRepeats) is { } vSwap)
        {
            // Another cast member's name in the place of the one written is wrong, however alike the two look.
            return vVerdict with { Kind = CartoonVerdictKind.WrongWords, Why = $"a person's name was heard out of place: {vSwap}", CutAt = null };
        }

        return vVerdict;
    }

    private static CartoonVerdict JudgeWords(string aText, CartoonHeard aHeard, string? aAlsoRight)
    {
        // An approved other spelling counts only when it holds the line's own protected words.
        var vSaid = new[] { aText, aAlsoRight ?? string.Empty }.Where(aItem => Split(aItem).Count > 0 && SameProtected(Split(aText), Split(aItem))).ToList();
        if (vSaid.Count == 0)
        {
            return new CartoonVerdict(CartoonVerdictKind.Right, aHeard.Text, string.Empty, null, 100);
        }

        // A repeat first: the piece-by-piece hearing keeps what the whole hearing may drop.
        foreach (var vWords in new[] { aHeard.Pieces, aHeard.Whole }.Where(aList => aList.Count > 0))
        {
            var vFlat = Flat(vWords);
            var vHeardWords = vFlat.Select(aWord => aWord.Word).ToList();
            if (vSaid.Any(aItem => SaidTwice(Split(aItem), vHeardWords) is null))
            {
                continue;
            }

            var vWhy = SaidTwice(Split(aText), vHeardWords) ?? string.Empty;
            var vHeardText = string.Join(" ", vWords.Select(aWord => aWord.Word));
            foreach (var vItem in vSaid)
            {
                if (FirstSaying(Split(vItem), vHeardWords) is { } vEnd && Right(Split(vItem), vHeardWords.Take(vEnd).ToList()))
                {
                    var vStop = vFlat[vEnd - 1].End;
                    var vGap = Math.Max(0, vFlat[vEnd].Start - vStop);
                    return new CartoonVerdict(CartoonVerdictKind.RightWhenCut, vHeardText, vWhy, Math.Round(vStop + Math.Min(0.30, Math.Max(0.05, vGap / 2)), 2), 95);
                }
            }

            return new CartoonVerdict(CartoonVerdictKind.SaidTwice, vHeardText, vWhy, null, Score(Split(aText), vHeardWords) / 2);
        }

        var vBest = new[] { aHeard.Whole, aHeard.Pieces }
            .Select(aList => Flat(aList).Select(aWord => aWord.Word).ToList())
            .SelectMany(aList => vSaid.Select(aItem => (Heard: aList, Said: Split(aItem))))
            .OrderByDescending(aPair => Right(aPair.Said, aPair.Heard)).ThenByDescending(aPair => Score(aPair.Said, aPair.Heard))
            .First();
        var vText = string.Join(" ", vBest.Heard);
        if (Right(vBest.Said, vBest.Heard))
        {
            return new CartoonVerdict(CartoonVerdictKind.Right, vText, string.Empty, null, Score(vBest.Said, vBest.Heard));
        }

        var (vMatched, _) = Align(vBest.Said, vBest.Heard);
        var vMissing = vBest.Said.Where((_, aIndex) => !vMatched.Contains(aIndex)).ToList();
        return vMissing.Count > 0
            ? new CartoonVerdict(CartoonVerdictKind.WrongWords, vText, "missing or wrong: " + string.Join(" ", vMissing.Take(8)), null, Score(vBest.Said, vBest.Heard))
            : new CartoonVerdict(CartoonVerdictKind.ExtraWords, vText, "more was said than the story has", null, Score(vBest.Said, vBest.Heard));
    }

    /// <summary>What was said twice, in plain words, or null (a run of words said again at once, one short word doubled, or many more words than written).</summary>
    /// <param name="aSaid">The story's words.</param>
    /// <param name="aHeard">The words heard.</param>
    /// <returns>The phrase, or null.</returns>
    public static string? SaidTwice(IReadOnlyList<string> aSaid, IReadOnlyList<string> aHeard)
    {
        if (aSaid.Count == 0 || aHeard.Count == 0)
        {
            return null;
        }

        for (var vLength = Math.Min(12, aHeard.Count / 2); vLength >= 1; vLength--)
        {
            var vHeardRuns = Runs(aHeard, vLength);
            if (vHeardRuns.Count > Runs(aSaid, vLength).Count)
            {
                // The doubled words the story itself does not double ("gol-gol" stays allowed once).
                var vAt = vHeardRuns.FirstOrDefault(aStart => !Runs(aSaid, vLength).Any(aOwn => Alike(aSaid[aOwn], aHeard[aStart])), vHeardRuns[^1]);
                return "said twice: " + string.Join(" ", aHeard.Skip(vAt).Take(vLength));
            }
        }

        foreach (var vWord in aHeard.Distinct())
        {
            if (aHeard.Count(aOther => Alike(vWord, aOther)) - aSaid.Count(aOther => Alike(vWord, aOther)) >= 2)
            {
                return "said twice: " + vWord;
            }
        }

        return null;
    }

    /// <summary>How many of the heard words make the first full saying when all that follows only repeats it; null when the repeat is in the middle.</summary>
    /// <param name="aSaid">The story's words.</param>
    /// <param name="aHeard">The words heard.</param>
    /// <returns>The count, or null.</returns>
    public static int? FirstSaying(IReadOnlyList<string> aSaid, IReadOnlyList<string> aHeard)
    {
        var vAt = 0;
        for (var vIndex = 0; vIndex < aHeard.Count; vIndex++)
        {
            if (vAt < aSaid.Count && Alike(aHeard[vIndex], aSaid[vAt]))
            {
                vAt++;
            }
            else if (vAt + 1 < aSaid.Count && Alike(aHeard[vIndex], aSaid[vAt + 1]))
            {
                vAt += 2;
            }

            if (vAt >= aSaid.Count)
            {
                var vEnd = vIndex + 1;
                var vFirst = aHeard.Take(vEnd).ToList();
                return vEnd < aHeard.Count && aHeard.Skip(vEnd).All(aWord => vFirst.Any(aOther => Alike(aWord, aOther))) ? vEnd : null;
            }
        }

        return null;
    }

    /// <summary>Whether the heard words are the story's: none missing or wrong, however long the line; one word more is forgiven in a line of eight words or more.</summary>
    private static bool Right(IReadOnlyList<string> aSaid, IReadOnlyList<string> aHeard)
    {
        if (string.Concat(aSaid) == string.Concat(aHeard) && SameProtected(aSaid, aHeard))
        {
            return true;
        }

        var (vMatched, vExtra) = Align(aSaid, aHeard);
        return vMatched.Count == aSaid.Count && vExtra <= aSaid.Count / 8 && (vExtra == 0 || !MoreMeaning(aSaid, aHeard));
    }

    /// <summary>Whether the heard words hold a meaning word more often than the story does: such an extra word is never forgiven.</summary>
    private static bool MoreMeaning(IReadOnlyList<string> aSaid, IReadOnlyList<string> aHeard) =>
        aHeard.Select(Meaning).Where(aGroup => aGroup is not null).GroupBy(aGroup => aGroup)
            .Any(aGroup => aGroup.Count() > aSaid.Count(aWord => Meaning(aWord) == aGroup.Key));

    /// <summary>
    /// Whether two runs of words hold the same protected words (a no, a not, a never, a number), as many times each (Astra check of
    /// 31 Dec 2026): a run that holds one matches only a run that holds the same one, before any joining, likeness or other spelling.
    /// </summary>
    internal static bool SameProtected(IReadOnlyList<string> aOne, IReadOnlyList<string> aOther)
    {
        static string Key(IReadOnlyList<string> aWords) => string.Join(" ", aWords.Select(Meaning).Where(aGroup => aGroup is not null).Order(StringComparer.Ordinal));
        return Key(aOne) == Key(aOther);
    }

    private static int Score(IReadOnlyList<string> aSaid, IReadOnlyList<string> aHeard)
    {
        if (aSaid.Count == 0)
        {
            return 100;
        }

        var (vMatched, vExtra) = Align(aSaid, aHeard);
        return (int)Math.Round(100.0 * vMatched.Count / Math.Max(1, aSaid.Count + vExtra));
    }

    /// <summary>
    /// The longest run in order of words that are alike: which of the story's words were heard, and how many heard words are left over.
    /// The check may split a word in two or join two ("ho gaya", "hogaya"), so one word may also match two that follow each other.
    /// </summary>
    private static (HashSet<int> Matched, int Extra) Align(IReadOnlyList<string> aSaid, IReadOnlyList<string> aHeard)
    {
        var vBest = new int[aSaid.Count + 2, aHeard.Count + 2];
        var vStep = new (int Said, int Heard)[aSaid.Count + 1, aHeard.Count + 1];
        for (var vI = aSaid.Count - 1; vI >= 0; vI--)
        {
            for (var vJ = aHeard.Count - 1; vJ >= 0; vJ--)
            {
                (vBest[vI, vJ], vStep[vI, vJ]) = vBest[vI + 1, vJ] >= vBest[vI, vJ + 1] ? (vBest[vI + 1, vJ], (1, 0)) : (vBest[vI, vJ + 1], (0, 1));
                foreach (var (vSaid, vHeard) in new[] { (1, 1), (2, 1), (1, 2) })
                {
                    if (vI + vSaid <= aSaid.Count && vJ + vHeard <= aHeard.Count && vBest[vI + vSaid, vJ + vHeard] + vSaid > vBest[vI, vJ]
                        && (vSaid + vHeard == 2 ? Alike(aSaid[vI], aHeard[vJ])
                            : SameProtected(aSaid.Skip(vI).Take(vSaid).ToList(), aHeard.Skip(vJ).Take(vHeard).ToList()) && MarksAgree(Run(aSaid, vI, vSaid), Run(aHeard, vJ, vHeard))
                              && Ratio(Run(aSaid, vI, vSaid), Run(aHeard, vJ, vHeard)) >= 0.85))
                    {
                        (vBest[vI, vJ], vStep[vI, vJ]) = (vBest[vI + vSaid, vJ + vHeard] + vSaid, (vSaid, vHeard));
                    }
                }
            }
        }

        var vMatched = new HashSet<int>();
        var vExtra = 0;
        var vAt = (Said: 0, Heard: 0);
        while (vAt.Said < aSaid.Count && vAt.Heard < aHeard.Count)
        {
            var (vSaid, vHeard) = vStep[vAt.Said, vAt.Heard];
            if (vSaid > 0 && vHeard > 0)
            {
                vMatched.UnionWith(Enumerable.Range(vAt.Said, vSaid));
            }
            else
            {
                vExtra += vHeard;
            }

            vAt = (vAt.Said + vSaid, vAt.Heard + vHeard);
        }

        return (vMatched, vExtra + aHeard.Count - vAt.Heard);

        static string Run(IReadOnlyList<string> aWords, int aStart, int aCount) => string.Concat(aWords.Skip(aStart).Take(aCount));
    }

    private static List<int> Runs(IReadOnlyList<string> aWords, int aLength)
        => Enumerable.Range(0, Math.Max(0, aWords.Count - (2 * aLength) + 1))
            .Where(aStart => Enumerable.Range(0, aLength).All(aStep => Alike(aWords[aStart + aStep], aWords[aStart + aLength + aStep])))
            .ToList();

    private static List<HeardWord> Flat(IReadOnlyList<HeardWord> aWords)
        => aWords.SelectMany(aWord => Split(aWord.Word).Select(aPart => new HeardWord(aPart, aWord.Start, aWord.End))).ToList();

    /// <summary>How alike two strings are: twice the letters in common, in order, over all letters.</summary>
    internal static double Ratio(string aOne, string aOther)
    {
        if (aOne.Length + aOther.Length == 0)
        {
            return 1;
        }

        var vRow = new int[aOther.Length + 1];
        foreach (var vLetter in aOne)
        {
            var vDiagonal = 0;
            for (var vJ = 1; vJ <= aOther.Length; vJ++)
            {
                var vAbove = vRow[vJ];
                vRow[vJ] = vLetter == aOther[vJ - 1] ? vDiagonal + 1 : Math.Max(vAbove, vRow[vJ - 1]);
                vDiagonal = vAbove;
            }
        }

        return 2.0 * vRow[aOther.Length] / (aOne.Length + aOther.Length);
    }

    [GeneratedRegex(@"[\s""“”'‘’।॥!?,.…\-–—:;()\[\]]+")]
    private static partial Regex Separators();
}
