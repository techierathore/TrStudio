using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>
/// Reads a story for Films from anywhere (BRD-334, BRD-335): a story file with scenes (<c>{"scenes":[...]}</c>), a Lekhak file
/// with parts and shots (JSON or text), text with "Scene 1" headings, or plain text. Scenes and shots are used exactly as written: the
/// same order, people, place, hands, props, actions and spoken words. Nothing is joined, split, dropped or reworded here.
/// </summary>
public static partial class CartoonStoryReader
{
    /// <summary>The longest story taken, in letters.</summary>
    public const int MaxLetters = 400_000;

    /// <summary>The name a line gets when a Lekhak file gives it to the narrator.</summary>
    public const string Narrator = "Narrator";

    /// <summary>What stands after People when nobody is seen in a scene.</summary>
    internal const string Nobody = "nobody";

    // The words before a colon that say what a line is. Text models write many of them, and a story in Hindi has its own.
    private static readonly Dictionary<string, string> cLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["title"] = "title", ["शीर्षक"] = "title", ["language"] = "language", ["भाषा"] = "language",
        ["people"] = "people", ["characters"] = "people", ["पात्र"] = "people", ["लोग"] = "people", ["किरदार"] = "people",
        ["place"] = "place", ["setting"] = "place", ["location"] = "place", ["स्थान"] = "place", ["जगह"] = "place",
        ["hands"] = "hands", ["staging"] = "hands", ["हाथ"] = "hands", ["props"] = "props", ["things"] = "props", ["सामान"] = "props", ["चीज़ें"] = "props", ["चीजें"] = "props",
        ["action"] = "action", ["seen"] = "action", ["description"] = "action", ["visual"] = "action", ["visuals"] = "action", ["क्रिया"] = "action", ["एक्शन"] = "action", ["घटना"] = "action",
        ["seconds"] = "seconds", ["duration"] = "seconds", ["सेकंड"] = "seconds", ["अवधि"] = "seconds",
        ["on screen"] = "screen", ["text on screen"] = "screen", ["end"] = "end", ["closing line"] = "end", ["अंत"] = "end",
        ["dialogue"] = "spoken", ["dialog"] = "spoken", ["lines"] = "spoken", ["संवाद"] = "spoken",
        ["camera"] = "direction", ["sound"] = "direction", ["music"] = "direction", ["mood"] = "direction", ["lighting"] = "direction", ["time"] = "direction", ["कैमरा"] = "direction", ["ध्वनि"] = "direction", ["संगीत"] = "direction", ["समय"] = "direction",
    };

    /// <summary>Reads a story.</summary>
    /// <param name="aText">The text pasted, typed or read from the file.</param>
    /// <param name="aFileName">The file's name, or null for pasted text.</param>
    /// <returns>The story, or that it is plain text, or the problem.</returns>
    public static CartoonReadResult Read(string? aText, string? aFileName)
    {
        var vText = (aText ?? string.Empty).TrimStart('﻿').Trim();
        var vName = string.IsNullOrWhiteSpace(aFileName) ? "The story" : aFileName.Trim();
        if (vText.Length == 0)
        {
            return new CartoonReadResult(null, false, "Put in a story first: paste it, type it, or choose a file.");
        }

        if (vText.Length > MaxLetters)
        {
            return new CartoonReadResult(null, false, $"{vName} is too long for one cartoon.");
        }

        if (ChatStory.IsSeveral(vText))
        {
            // Several messages of a chat: one of them may hold scenes, but the story is all of them, so a text model writes its scenes.
            return new CartoonReadResult(null, true, null);
        }

        // Typed words may begin with a bracket too, as in [Night]. Only a chosen file that begins so has to be JSON.
        if (vText[0] is '{' or '[' && (!string.IsNullOrWhiteSpace(aFileName) || IsJson(vText)))
        {
            return ReadJson(vText, vName);
        }

        if (LekhakShot().IsMatch(vText))
        {
            return FromLekhak(EpisodeScriptReader.Read(vText, vName));
        }

        return SceneHeading().IsMatch(vText) ? ReadSceneText(vText, vName) : new CartoonReadResult(null, true, null);
    }

    /// <summary>Hindi when the words are in Devanagari letters, else English.</summary>
    /// <param name="aWords">The words.</param>
    /// <returns>The language.</returns>
    public static string GuessLanguage(string aWords) => aWords.Any(aChar => aChar is >= 'ऀ' and <= 'ॿ') ? "Hindi" : "English";

    private static readonly JsonDocumentOptions cReading = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    private static bool IsJson(string aText)
    {
        try
        {
            using var vDocument = JsonDocument.Parse(aText, cReading);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static CartoonReadResult ReadJson(string aText, string aName)
    {
        try
        {
            using var vDocument = JsonDocument.Parse(aText, cReading);
            var vRoot = vDocument.RootElement;
            if (vRoot.ValueKind == JsonValueKind.Array)
            {
                return FromScenes(vRoot, vRoot, aName);
            }

            return Get(vRoot, "scenes") is { ValueKind: JsonValueKind.Array } vScenes
                ? FromScenes(vRoot, vScenes, aName)
                : FromLekhak(EpisodeScriptReader.Read(aText, aName));
        }
        catch (JsonException vException)
        {
            return new CartoonReadResult(null, false, $"{aName} could not be read: {vException.Message}");
        }
    }

    private static CartoonReadResult FromScenes(JsonElement aRoot, JsonElement aScenes, string aName)
    {
        var vStory = new CartoonStory { Language = string.Empty };
        var vNumber = 0;
        foreach (var vItem in aScenes.EnumerateArray())
        {
            vNumber++;
            if (vItem.ValueKind != JsonValueKind.Object)
            {
                return new CartoonReadResult(null, false, $"{aName}: scene {vNumber} is not written as a scene.");
            }

            var vScene = new CartoonScene
            {
                Number = vNumber,
                Place = Text(vItem, "place", "setting", "location"),
                Hands = Text(vItem, "staging", "hands"),
                Props = Text(vItem, "props", "things"),
                OnScreenText = Text(vItem, "onScreenText", "on_screen")
            };
            if (Get(vItem, "staging") is not null && Text(vItem, "hands") is { Length: > 0 } vHands)
            {
                vScene.Hands = vScene.Hands.Length == 0 ? vHands : Sentence(vScene.Hands) + " " + vHands;
            }

            foreach (var vLine in Items(Get(vItem, "lines") ?? Get(vItem, "dialogue")))
            {
                var (vBy, vWords) = Line(vLine);
                if (vBy.Length == 0 || vWords.Length == 0)
                {
                    return new CartoonReadResult(null, false, $"{aName}: a spoken line of scene {vNumber} does not say who speaks it, or has no words.");
                }

                vScene.Lines.Add(new CartoonLine(vBy, vWords));
            }

            vScene.People = Items(Get(vItem, "people") ?? Get(vItem, "characters"))
                .Select(aPerson => aPerson.ValueKind == JsonValueKind.Object ? Text(aPerson, "name", "id") : Plain(aPerson))
                .Where(aPerson => aPerson.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            vScene.Action = Action(vItem);
            vScene.Seconds = Number(vItem, "seconds") is { } vSeconds ? vSeconds : Number(vItem, "frames") is { } vFrames ? vFrames / 24.0 : 0;
            vStory.Scenes.Add(vScene);
        }

        if (vStory.Scenes.Count == 0)
        {
            return new CartoonReadResult(null, false, $"{aName} has no scenes.");
        }

        if (aRoot.ValueKind == JsonValueKind.Object)
        {
            vStory.Title = Text(aRoot, "title", "name");
            vStory.Language = Text(aRoot, "language");
            vStory.EndText = Text(aRoot, "end_text", "endText", "closingLine", "closing_line");
            foreach (var vKey in new[] { "look", "looks" })
            {
                if (Get(aRoot, vKey) is { ValueKind: JsonValueKind.Object } vLooks)
                {
                    foreach (var vLook in vLooks.EnumerateObject().Where(aLook => aLook.Value.ValueKind == JsonValueKind.String))
                    {
                        vStory.Looks[vLook.Name] = vLook.Value.GetString()!.Trim();
                    }
                }
            }
        }

        return Finish(vStory, aName);
    }

    /// <summary>The scene's action. A story file may write "{0}" where its first line is spoken and "{lang}" for the language.</summary>
    private static string Action(JsonElement aScene)
    {
        var vParts = new List<string>();
        if (Text(aScene, "seen", "picture") is { Length: > 0 } vSeen)
        {
            vParts.Add(Sentence(vSeen));
        }

        if (Get(aScene, "action") is { } vAction && Plain(vAction) is { Length: > 0 } vOne)
        {
            vParts.Add(vOne);
        }

        foreach (var vItem in Items(Get(aScene, "actions")))
        {
            var vText = vItem.ValueKind == JsonValueKind.Object
                ? $"{Text(vItem, "who", "by", "name")} {Text(vItem, "does", "action", "what")}".Trim()
                : Plain(vItem);
            if (vText.Length > 0)
            {
                vParts.Add(Sentence(vText));
            }
        }

        return string.Join(" ", vParts);
    }

    private static (string By, string Words) Line(JsonElement aLine)
    {
        if (aLine.ValueKind == JsonValueKind.Array)
        {
            var vItems = aLine.EnumerateArray().Select(Plain).ToList();
            return vItems.Count >= 2 ? (vItems[0], vItems[1]) : (string.Empty, string.Empty);
        }

        if (aLine.ValueKind == JsonValueKind.Object)
        {
            return (Text(aLine, "by", "who", "speaker", "name"), Text(aLine, "words", "text", "line"));
        }

        var vMatch = NamedLine().Match(Plain(aLine));
        return vMatch.Success ? (vMatch.Groups[1].Value.Trim(), Unquote(vMatch.Groups[2].Value)) : (string.Empty, string.Empty);
    }

    private static CartoonReadResult FromLekhak(EpisodeReadResult aRead)
    {
        if (!aRead.Ok)
        {
            return new CartoonReadResult(null, false, string.Join(" ", aRead.Faults.Take(3)));
        }

        var vFile = aRead.File!;
        return Finish(FromScript(vFile), vFile.Title);
    }

    internal static CartoonStory FromScript(EpisodeScriptFile vFile)
    {
        var vStory = new CartoonStory { Title = vFile.Title, Language = vFile.Language, EndText = vFile.Parts.Count > 0 ? vFile.Parts[^1].ClosingLine : string.Empty };
        foreach (var vPerson in vFile.Characters)
            vStory.Looks[vPerson.Name] = vPerson.Look;
        foreach (var vShot in vFile.Parts.SelectMany(aPart => aPart.Shots))
        {
            // The shot's words carry the script's own look after a name; the library's look is the one used, so the two never disagree.
            var vSeen = vFile.Characters.Where(aCharacter => aCharacter.Look.Length > 0)
                .Aggregate(vShot.Seen, (aText, aCharacter) => aText.Replace(aCharacter.Look.Trim().TrimEnd('.'), aCharacter.Name, StringComparison.Ordinal));
            vStory.Scenes.Add(new CartoonScene
            {
                Number = vStory.Scenes.Count + 1,
                People = vShot.Characters.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                Place = vShot.Place,
                Hands = vShot.Staging,
                OriginalSeen = vShot.Seen,
                Action = string.Join(" ", new[] { vSeen }.Concat(vShot.Actions).Where(aText => aText.Trim().Length > 0).Select(Sentence)),
                Lines = vShot.Lines.Select(aLine => new CartoonLine(aLine.By.Equals("voice-over", StringComparison.OrdinalIgnoreCase) ? Narrator : aLine.By, aLine.Words)).ToList(),
                OnScreenText = vShot.OnScreenText ?? string.Empty,
                Seconds = vShot.Seconds
            });
        }

        return vStory;
    }

    /// <summary>
    /// Text with "Scene 1" headings: labelled lines (People, Place, Hands, Props, Action, Seconds), spoken lines as <c>Name: "words"</c>, the rest is what
    /// happens. Before the first scene a line <c>Name: how they look</c> says the look of a person of the story. A line of dashes ends a scene.
    /// </summary>
    private static CartoonReadResult ReadSceneText(string aText, string aName)
    {
        var vStory = new CartoonStory { Language = string.Empty };
        CartoonScene? vScene = null;
        var vBefore = new List<string>();
        var vEmpty = new HashSet<CartoonScene>();
        foreach (var vRaw in aText.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (Rule().IsMatch(vRaw))
            {
                // What a text model says after its last scene ("Shall I change anything?") is no part of that scene.
                vScene = null;
                continue;
            }

            // A text model writes headings and names in bold; the signs around them are no part of the words. Stars inside a word are.
            var vLine = Emphasis().Replace(vRaw, "$2").Trim();
            if (vLine.Length == 0)
            {
                continue;
            }

            if (SceneHeading().Match(vLine) is { Success: true } vHeading)
            {
                vScene = new CartoonScene { Number = vStory.Scenes.Count + 1, Action = vHeading.Groups[1].Value.Trim() };
                vStory.Scenes.Add(vScene);
                continue;
            }

            var vLabel = Label().Match(vLine);
            var vKey = vLabel.Success ? cLabels.GetValueOrDefault(vLabel.Groups[1].Value, string.Empty) : string.Empty;
            var vValue = vKey.Length > 0 ? vLabel.Groups[2].Value.Trim() : vLine;
            if (vScene is null)
            {
                switch (vKey)
                {
                    case "title": vStory.Title = vValue; break;
                    case "language": vStory.Language = vValue; break;
                    case "end": vStory.EndText = Unquote(vValue); break;
                    case "" when vStory.Scenes.Count == 0: vBefore.Add(vLine); break;
                }

                continue;
            }

            switch (vKey)
            {
                case "people" when vValue.TrimEnd('.').Equals(Nobody, StringComparison.OrdinalIgnoreCase): vEmpty.Add(vScene); break;
                case "people": vScene.People.AddRange(People(vValue, vStory.Looks)); break;
                case "place": vScene.Place = Add(vScene.Place, vValue); break;
                case "hands": vScene.Hands = Add(vScene.Hands, vValue); break;
                case "props": vScene.Props = Add(vScene.Props, vValue); break;
                case "action": vScene.Action = Add(vScene.Action, vValue); break;
                case "screen": vScene.OnScreenText = Add(vScene.OnScreenText, Unquote(vValue)); break;
                case "seconds": vScene.Seconds = Seconds(vValue); break;
                case "end": vStory.EndText = Unquote(vValue); break;
                case "direction": vScene.Action = Add(vScene.Action, vLine); break;
                case "spoken" when vValue.Length == 0: break;
                default:
                    var vSaid = vKey == "spoken" ? vValue : vLine;
                    if (NamedLine().Match(vSaid) is { Success: true } vSpoken)
                    {
                        Speak(vScene, vSpoken.Groups[1].Value.Trim(), vSpoken.Groups[2].Value);
                    }
                    else
                    {
                        vScene.Action = Add(vScene.Action, vSaid);
                    }

                    break;
            }
        }

        foreach (var vItem in vStory.Scenes.Where(aItem => aItem.People.Count == 0 && !vEmpty.Contains(aItem)))
        {
            // No People line: the scene shows those who speak in it and those of the story its words name.
            var vAll = vStory.Scenes.SelectMany(aOther => aOther.Names).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var vWords = $"{vItem.Action} {vItem.Hands}";
            vItem.People = vItem.Speakers.Concat(vAll.Where(aName => Regex.IsMatch(vWords, $@"(?<!\w){Regex.Escape(aName)}(?!\w)", RegexOptions.IgnoreCase)))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        var vNames = vStory.Scenes.SelectMany(aScene => aScene.Names).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var vLine in vBefore)
        {
            var vAt = vLine.IndexOf(':', StringComparison.Ordinal);
            var vWho = vAt > 0 ? vLine[..vAt].Trim(' ', '-', '*', '•') : string.Empty;
            if (vNames.Contains(vWho) && vLine[(vAt + 1)..].Trim() is { Length: > 0 } vLook)
            {
                vStory.Looks[vWho] = vLook;
            }
            else if (vStory.Title.Length == 0 && !vLine.EndsWith(':'))
            {
                vStory.Title = vLine.TrimStart('#', ' ');
            }
        }

        return Finish(vStory, aName);

        static double Seconds(string aValue) => double.TryParse(aValue.Split(' ')[0].TrimEnd('s'), NumberStyles.Float, CultureInfo.InvariantCulture, out var vSeconds) && vSeconds is > 0 and < 600 ? vSeconds : 0;

        static string Add(string aOld, string aNew) => aOld.Length == 0 ? aNew : aNew.Length == 0 ? aOld : Sentence(aOld) + " " + aNew;

        // Mira (smiling): "Hello" is spoken by Mira; how she says it is part of what happens.
        static void Speak(CartoonScene aScene, string aWho, string aWords)
        {
            var vHow = InBrackets().Match(aWho);
            var vName = vHow.Success ? vHow.Groups[1].Value.Trim() : aWho;
            aScene.Lines.Add(new CartoonLine(vName, Unquote(aWords)));
            aScene.Action = vHow.Success && vHow.Groups[2].Value.Trim() is { Length: > 0 } vManner ? Add(aScene.Action, $"{vName}: {vManner}") : aScene.Action;
        }
    }

    /// <summary>The names of a People line. What stands in brackets after a name is no part of it; a description there is the person's look.</summary>
    private static IEnumerable<string> People(string aLine, Dictionary<string, string> aLooks)
    {
        foreach (Match vOne in DescribedPerson().Matches(aLine))
        {
            if (vOne.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 2)
            {
                aLooks.TryAdd(vOne.Groups[1].Value.Trim(), vOne.Groups[2].Value.Trim());
            }
        }

        return Brackets().Replace(aLine, string.Empty).Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>Fills the title and language when the story does not say them, and puts a story file's own lines into its action text.</summary>
    private static CartoonReadResult Finish(CartoonStory aStory, string aName)
    {
        if (string.IsNullOrWhiteSpace(aStory.Title))
        {
            var vBase = Path.GetFileNameWithoutExtension(aName).Trim();
            aStory.HasNoTitle = vBase.Length == 0 || vBase == "The story";
            aStory.Title = aStory.HasNoTitle ? CartoonStory.NoTitle(true) : vBase;
        }

        if (string.IsNullOrWhiteSpace(aStory.Language))
        {
            // All that the story says counts: in a silent scene only what happens tells the language.
            aStory.Language = GuessLanguage(string.Join(" ", aStory.Scenes.SelectMany(aScene => new[] { aScene.Words, aScene.Action, aScene.OnScreenText }).Append(aStory.EndText).Append(aStory.Title)));
        }

        foreach (var vScene in aStory.Scenes)
        {
            vScene.Action = vScene.Action.Replace("{lang}", aStory.Language, StringComparison.Ordinal);
            for (var vIndex = 0; vIndex < vScene.Lines.Count; vIndex++)
            {
                vScene.Action = vScene.Action.Replace("{" + vIndex.ToString(CultureInfo.InvariantCulture) + "}", vScene.Lines[vIndex].Words, StringComparison.Ordinal);
            }

            if (vScene.People.Count == 0 && vScene.Lines.Count == 0 && vScene.Action.Length == 0 && vScene.Place.Length == 0)
            {
                return new CartoonReadResult(null, false, $"Scene {vScene.Number} of {aName} is empty: it says neither who is there nor what happens.");
            }
        }

        return new CartoonReadResult(aStory, false, null);
    }

    /// <summary>The text ending in a full stop, so the next sentence does not run into it.</summary>
    /// <param name="aText">The text.</param>
    /// <returns>The sentence.</returns>
    internal static string Sentence(string aText)
    {
        var vText = aText.Trim();
        return vText.Length == 0 || ".!?।…".Contains(vText[^1], StringComparison.Ordinal) ? vText : vText + ".";
    }

    private static string Unquote(string aText) => aText.Trim().Trim('"', '“', '”', '«', '»').Trim();

    private static JsonElement? Get(JsonElement aItem, string aName)
    {
        if (aItem.ValueKind == JsonValueKind.Object)
        {
            foreach (var vProperty in aItem.EnumerateObject())
            {
                if (string.Equals(vProperty.Name, aName, StringComparison.OrdinalIgnoreCase) && vProperty.Value.ValueKind != JsonValueKind.Null)
                {
                    return vProperty.Value;
                }
            }
        }

        return null;
    }

    private static string Text(JsonElement aItem, params string[] aNames)
    {
        foreach (var vName in aNames)
        {
            if (Get(aItem, vName) is { } vValue)
            {
                var vText = vValue.ValueKind == JsonValueKind.Array ? string.Join(", ", vValue.EnumerateArray().Select(Plain).Where(aText => aText.Length > 0)) : Plain(vValue);
                if (vText.Length > 0)
                {
                    return vText;
                }
            }
        }

        return string.Empty;
    }

    private static string Plain(JsonElement aValue) => aValue.ValueKind switch
    {
        JsonValueKind.String => aValue.GetString()!.Trim(),
        JsonValueKind.Number => aValue.GetRawText(),
        _ => string.Empty
    };

    private static double? Number(JsonElement aItem, string aName)
        => Get(aItem, aName) is { ValueKind: JsonValueKind.Number } vValue && vValue.TryGetDouble(out var vNumber) && vNumber > 0 ? vNumber : null;

    private static IEnumerable<JsonElement> Items(JsonElement? aValue) => aValue switch
    {
        { ValueKind: JsonValueKind.Array } vArray => vArray.EnumerateArray(),
        { ValueKind: JsonValueKind.String } vOne => new[] { vOne },
        _ => Array.Empty<JsonElement>()
    };

    [GeneratedRegex(@"^\s*SHOT\s+\d+\s*\(\d+\s*seconds?\)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex LekhakShot();

    [GeneratedRegex(@"^[\s#*]*(?:scene|दृश्य|सीन)\s*[-–—]?\s*[0-9०-९]+\s*[*]*\s*[:.\-–—)]*\s*[*]*[ \t]*(.*)$", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SceneHeading();

    [GeneratedRegex(@"^[-*•\s]*([^:""“”]{1,40}?)\s*:\s*(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Label();

    [GeneratedRegex(@"^\s*(?:-{3,}|\*{3,}|_{3,}|={3,})\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Rule();

    [GeneratedRegex(@"(?<![\w*_])(\*{1,3}|_{1,3})(?=[^\s*_])(.+?)(?<=[^\s*_])\1(?![\w*_])", RegexOptions.CultureInvariant)]
    private static partial Regex Emphasis();

    [GeneratedRegex(@"^([^()]+?)\s*\(([^()]*)\)$", RegexOptions.CultureInvariant)]
    private static partial Regex InBrackets();

    [GeneratedRegex(@"([^,;()]+?)\s*\(([^()]*)\)", RegexOptions.CultureInvariant)]
    private static partial Regex DescribedPerson();

    [GeneratedRegex(@"\s*\([^()]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex Brackets();

    [GeneratedRegex(@"^[-*•\s]*([^:""“”]{1,40}?)\s*:\s*(\S.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex NamedLine();
}
