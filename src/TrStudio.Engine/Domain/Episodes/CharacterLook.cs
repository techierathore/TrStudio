using System.Globalization;
using System.Text.RegularExpressions;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// Writes a character's full look from the story, without asking anyone (owner brief of 4 Dec 2026, BRD-292, ADR-043): where the
/// story is set (the city or state named in its premise or shots gives the region), the character's age and work and the script's
/// short look (hair, beard, glasses, clothes, jewellery). The result names, in this order, the age and region, complexion, face, eyes
/// and nose, hair, build and clothes, and a warm expression. It is kept as the character's description on Character library, where it
/// can be changed, and every picture and shot prompt carries all of it.
/// </summary>
public static class CharacterLook
{
    /// <summary>A region of India: its people's name and the complexion written for a woman and a man.</summary>
    private sealed record Region(string People, string WomanComplexion, string ManComplexion);

    private static readonly Region cMaharashtra = new("Maharashtrian", "fair wheatish complexion", "wheatish complexion");
    private static readonly Region cPunjab = new("Punjabi", "fair complexion", "fair wheatish complexion");
    private static readonly Region cBengal = new("Bengali", "wheatish complexion", "wheatish complexion");
    private static readonly Region cTamil = new("Tamil", "warm brown complexion", "warm brown complexion");
    private static readonly Region cKerala = new("Malayali", "warm wheatish complexion", "warm brown complexion");
    private static readonly Region cGujarat = new("Gujarati", "fair wheatish complexion", "wheatish complexion");
    private static readonly Region cKarnataka = new("Kannadiga", "wheatish complexion", "warm brown complexion");
    private static readonly Region cTelugu = new("Telugu", "wheatish complexion", "warm brown complexion");
    private static readonly Region cRajasthan = new("Rajasthani", "fair wheatish complexion", "wheatish complexion");
    private static readonly Region cNorth = new("North Indian", "fair wheatish complexion", "wheatish complexion");
    private static readonly Region cIndian = new("Indian", "wheatish complexion", "wheatish complexion");

    /// <summary>Places a story may name, and their region (the first one named wins).</summary>
    private static readonly (string Place, Region Region)[] cPlaces =
    {
        ("Pune", cMaharashtra), ("Mumbai", cMaharashtra), ("Bombay", cMaharashtra), ("Nagpur", cMaharashtra), ("Nashik", cMaharashtra),
        ("Kolhapur", cMaharashtra), ("Maharashtra", cMaharashtra), ("Amritsar", cPunjab), ("Ludhiana", cPunjab), ("Chandigarh", cPunjab),
        ("Punjab", cPunjab), ("Kolkata", cBengal), ("Calcutta", cBengal), ("Bengal", cBengal), ("Chennai", cTamil), ("Madurai", cTamil),
        ("Coimbatore", cTamil), ("Tamil Nadu", cTamil), ("Kochi", cKerala), ("Kerala", cKerala), ("Thiruvananthapuram", cKerala),
        ("Ahmedabad", cGujarat), ("Surat", cGujarat), ("Gujarat", cGujarat), ("Bengaluru", cKarnataka), ("Bangalore", cKarnataka),
        ("Mysuru", cKarnataka), ("Karnataka", cKarnataka), ("Hyderabad", cTelugu), ("Vijayawada", cTelugu), ("Andhra", cTelugu),
        ("Telangana", cTelugu), ("Jaipur", cRajasthan), ("Udaipur", cRajasthan), ("Rajasthan", cRajasthan), ("Delhi", cNorth),
        ("Lucknow", cNorth), ("Varanasi", cNorth), ("Kanpur", cNorth), ("Patna", cNorth), ("Bhopal", cNorth),
        ("पुणे", cMaharashtra), ("मुंबई", cMaharashtra), ("दिल्ली", cNorth), ("कोलकाता", cBengal), ("चेन्नई", cTamil)
    };

    /// <summary>Words of the short look that describe clothes, jewellery, glasses or other things worn.</summary>
    private static readonly string[] cWorn =
    {
        "kurta", "saree", "sari", "shawl", "shirt", "vest", "jeans", "trousers", "dhoti", "lungi", "salwar", "dupatta", "jacket", "sweater",
        "t-shirt", "towel", "earring", "earrings", "bindi", "bangle", "bangles", "necklace", "glasses", "spectacles", "watch", "cap", "turban",
        "chain", "nose ring", "mangalsutra", "blouse", "coat", "uniform", "apron", "scarf"
    };

    /// <summary>The region the story is set in, from its premise and shots; "Indian" when no known place is named.</summary>
    /// <param name="aStoryText">The premise and the shots' words.</param>
    /// <returns>The people's name, e.g. Maharashtrian.</returns>
    public static string RegionOf(string? aStoryText) => FindRegion(aStoryText).People;

    /// <summary>The place named in the story, or null.</summary>
    /// <param name="aStoryText">The premise and the shots' words.</param>
    /// <returns>The place.</returns>
    public static string? PlaceOf(string? aStoryText)
        => cPlaces.Where(aPlace => Mentions(aStoryText, aPlace.Place)).Select(aPlace => aPlace.Place).FirstOrDefault();

    /// <summary>
    /// The full look of a character. Nothing is asked: what the script says is kept, and what it does not say is worked out from the
    /// region, the age and whether the character is a woman or a man.
    /// </summary>
    /// <param name="aName">The character's name.</param>
    /// <param name="aShortLook">The script's look, e.g. "a 28-year-old Indian woman with shoulder-length black hair, a mustard cotton kurta".</param>
    /// <param name="aStoryText">The premise and the shots' words (where and when the story is set, the character's work).</param>
    /// <returns>The full look.</returns>
    public static string Compose(string aName, string? aShortLook, string? aStoryText)
    {
        var vShort = Strip(aName, aShortLook);
        var vRegion = FindRegion(aStoryText);
        var vAge = Age(vShort);
        var vWoman = IsWoman(vShort);
        var vParts = new List<string>();
        var vAgeText = vAge is { } vYears ? $"{vYears}-year-old " : string.Empty;
        vParts.Add($"a {vAgeText}{vRegion.People} {(vWoman ? "woman" : "man")}");
        vParts.Add(vWoman ? vRegion.WomanComplexion : vRegion.ManComplexion);

        var vOld = vAge is >= 50;
        var vHair = Phrases(vShort).FirstOrDefault(aPhrase => aPhrase.Contains("hair", StringComparison.OrdinalIgnoreCase));
        var vBeard = Phrases(vShort).FirstOrDefault(aPhrase => Regex.IsMatch(aPhrase, @"\b(beard|moustache|mustache|stubble)\b", RegexOptions.IgnoreCase));
        if (vWoman)
        {
            vParts.Add(vOld ? "a soft round face with gentle lines" : "oval face");
            vParts.Add(vOld ? "kind dark eyes" : "large dark eyes");
            vParts.Add("straight nose");
        }
        else
        {
            vParts.Add(vOld ? "lean kind face" : "strong lean face");
            if (!vOld)
            {
                vParts.Add("dark eyes");
            }
        }

        if (vBeard is not null)
        {
            vParts.Add(vBeard);
        }

        vParts.Add(vHair ?? (vOld ? "short grey hair" : vWoman ? "long black hair tied back" : "short black hair"));
        var vBuild = Phrases(vShort).FirstOrDefault(aPhrase => Regex.IsMatch(aPhrase, @"\b(slim|thin|plump|stout|tall|short|heavy|lean|broad|athletic)\b", RegexOptions.IgnoreCase)
            && !aPhrase.Contains("hair", StringComparison.OrdinalIgnoreCase));
        if (vBuild is null && vWoman && !vOld)
        {
            vParts.Add("slim");
        }

        foreach (var vWorn in Phrases(vShort).Where(aPhrase => aPhrase != vHair && aPhrase != vBeard && cWorn.Any(aWord => Regex.IsMatch(aPhrase, $@"\b{Regex.Escape(aWord)}\b", RegexOptions.IgnoreCase))))
        {
            vParts.Add(vWorn);
        }

        vParts.Add(vWoman ? "a warm natural smile" : "a calm warm expression");
        return string.Join(", ", vParts.Distinct(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>The story text TrStudio reads the place and time from: the premise and every shot's words.</summary>
    /// <param name="aScript">The script.</param>
    /// <returns>The text.</returns>
    public static string StoryText(EpisodeScriptFile aScript)
        => string.Join(" ", new[] { aScript.Premise ?? string.Empty }.Concat(aScript.Parts.SelectMany(aPart => aPart.Shots).Select(aShot => aShot.Seen)));

    private static Region FindRegion(string? aStoryText)
        => cPlaces.Where(aPlace => Mentions(aStoryText, aPlace.Place)).Select(aPlace => aPlace.Region).FirstOrDefault() ?? cIndian;

    private static bool Mentions(string? aText, string aPlace)
        => !string.IsNullOrEmpty(aText) && Regex.IsMatch(aText, $@"(?<![\p{{L}}]){Regex.Escape(aPlace)}(?![\p{{L}}])", RegexOptions.IgnoreCase);

    /// <summary>The short look without the leading name ("Meera, a 28-year-old …" becomes "a 28-year-old …").</summary>
    private static string Strip(string aName, string? aShortLook)
    {
        var vLook = (aShortLook ?? string.Empty).Trim().TrimEnd('.');
        if (aName.Length > 0 && vLook.StartsWith(aName, StringComparison.OrdinalIgnoreCase))
        {
            vLook = vLook[aName.Length..].TrimStart(',', ' ');
        }

        return vLook;
    }

    private static int? Age(string aLook)
    {
        var vMatch = Regex.Match(aLook, @"(\d{1,3})\s*-?\s*(?:year|yr)s?\s*-?\s*old", RegexOptions.IgnoreCase);
        return vMatch.Success && int.TryParse(vMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var vAge) ? vAge : null;
    }

    private static bool IsWoman(string aLook)
        => Regex.IsMatch(aLook, @"\b(woman|girl|lady|female|mother|daughter|wife|aunt|grandmother|she)\b", RegexOptions.IgnoreCase);

    /// <summary>The look's parts: "with A, B and C" and the comma-separated rest, each without a leading article.</summary>
    private static IEnumerable<string> Phrases(string aLook)
    {
        var vWith = aLook.IndexOf(" with ", StringComparison.OrdinalIgnoreCase);
        var vRest = vWith >= 0 ? aLook[(vWith + 6)..] : aLook;
        foreach (var vPiece in Regex.Split(vRest, @",\s*|\s+and\s+"))
        {
            var vPhrase = Regex.Replace(vPiece.Trim(), @"^(a|an|the)\s+", string.Empty, RegexOptions.IgnoreCase).Trim();
            if (vPhrase.Length > 0 && !Regex.IsMatch(vPhrase, @"\d+\s*-?\s*year", RegexOptions.IgnoreCase))
            {
                yield return vPhrase;
            }
        }
    }
}
