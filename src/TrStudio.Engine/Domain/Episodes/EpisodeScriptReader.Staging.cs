using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// The staging and language parts of reading a Lekhak episode file (REQ-UI-187, REQ-FN-163). The file may say, per shot,
/// the place, where each thing and hand is, what each person does and whom they look at, and the same lines in another
/// language. A file without them reads as before.
/// <para>Plain text: <c>PLACE:</c>, <c>STAGING:</c>, <c>DOES (Papa):</c> (repeat per person) and <c>SPOKEN IN BHOJPURI (Papa):</c> (repeat per line).
/// JSON shot: <c>place</c>, <c>staging</c>, <c>actions</c> (sentences, or objects with who, does, looksAt) and <c>words</c>
/// (language name to the line, or to a list of <c>{by, words}</c>).</para>
/// </summary>
public static partial class EpisodeScriptReader
{
    private static List<string> ActionsOf(List<JsonElement>? aActions)
    {
        var vActions = new List<string>();
        foreach (var vAction in aActions ?? new List<JsonElement>())
        {
            if (vAction.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(vAction.GetString()))
            {
                vActions.Add(vAction.GetString()!.Trim());
            }
            else if (vAction.ValueKind == JsonValueKind.Object)
            {
                var vWho = Field(vAction, "who");
                var vDoes = Field(vAction, "does");
                var vLooks = Field(vAction, "looksAt");
                var vText = (vWho + (vDoes.Length > 0 ? " " + vDoes : string.Empty)).Trim();
                if (vLooks.Length > 0)
                {
                    vText += (vText.Length > 0 ? ", looking at " : "looking at ") + vLooks;
                }

                if (vText.Length > 0)
                {
                    vActions.Add(vText);
                }
            }
        }

        return vActions;
    }

    private static string Field(JsonElement aObject, string aName)
    {
        foreach (var vProperty in aObject.EnumerateObject())
        {
            if (string.Equals(vProperty.Name, aName, StringComparison.OrdinalIgnoreCase) && vProperty.Value.ValueKind == JsonValueKind.String)
            {
                return vProperty.Value.GetString()!.Trim();
            }
        }

        return string.Empty;
    }

    private static Dictionary<string, IReadOnlyList<ShotLine>> TranslationsOf(Dictionary<string, JsonElement>? aWords, string? aSpokenBy)
    {
        var vResult = new Dictionary<string, IReadOnlyList<ShotLine>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (vLanguage, vValue) in aWords ?? new Dictionary<string, JsonElement>())
        {
            if (string.IsNullOrWhiteSpace(vLanguage))
            {
                continue;
            }

            var vLines = new List<ShotLine>();
            if (vValue.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(vValue.GetString()))
            {
                vLines.Add(new ShotLine(string.IsNullOrWhiteSpace(aSpokenBy) ? "voice-over" : aSpokenBy.Trim(), vValue.GetString()!.Trim()));
            }
            else if (vValue.ValueKind == JsonValueKind.Array)
            {
                foreach (var vLine in vValue.EnumerateArray().Where(aLine => aLine.ValueKind == JsonValueKind.Object))
                {
                    var vBy = Field(vLine, "by");
                    var vWords = Field(vLine, "words");
                    if (vWords.Length > 0)
                    {
                        vLines.Add(new ShotLine(vBy.Length > 0 ? vBy : "voice-over", vWords));
                    }
                }
            }

            if (vLines.Count > 0)
            {
                vResult[vLanguage.Trim()] = vLines;
            }
        }

        return vResult;
    }

    /// <summary>Takes a PLACE, STAGING, DOES or SPOKEN IN line of a plain-text shot; false when the line is none of them.</summary>
    private static bool TryTextLine(ShotBuilder aShot, string aLine)
    {
        Match vMatch;
        if (aLine.StartsWith("PLACE:", StringComparison.Ordinal))
        {
            aShot.Place = aLine["PLACE:".Length..].Trim();
            return true;
        }

        if (aLine.StartsWith("STAGING:", StringComparison.Ordinal))
        {
            aShot.Staging = aLine["STAGING:".Length..].Trim();
            return true;
        }

        if ((vMatch = DoesLine().Match(aLine)).Success)
        {
            var vWho = vMatch.Groups[1].Value.Trim();
            aShot.Actions.Add((vWho.Length > 0 ? vWho + " " : string.Empty) + vMatch.Groups[2].Value.Trim());
            return true;
        }

        if ((vMatch = SpokenInLine().Match(aLine)).Success)
        {
            var vLanguage = vMatch.Groups[1].Value.Trim();
            if (!aShot.Translations.TryGetValue(vLanguage, out var vLines))
            {
                aShot.Translations[vLanguage] = vLines = new List<ShotLine>();
            }

            var vBy = vMatch.Groups[2].Value.Trim();
            vLines.Add(new ShotLine(vBy.Length > 0 ? vBy : "voice-over", vMatch.Groups[3].Value.Trim()));
            return true;
        }

        return false;
    }

    [GeneratedRegex(@"^DOES(?:\s*\(([^)]*)\))?:\s*(.+)$", RegexOptions.CultureInvariant)]
    private static partial Regex DoesLine();

    [GeneratedRegex(@"^SPOKEN\s+IN\s+([^\s(:]+)\s*(?:\(([^)]*)\))?:\s*(.*)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex SpokenInLine();
}
