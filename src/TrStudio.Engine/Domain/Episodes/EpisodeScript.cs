using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>One character of a Lekhak series: the name the shots use and the look written out in full.</summary>
/// <param name="Name">The name.</param>
/// <param name="Look">The fixed look, in English.</param>
public sealed record EpisodeCharacterInfo(string Name, string Look);

/// <summary>One line of a shot: who says it ("voice-over" for the narrator) and the words (BRD-303).</summary>
/// <param name="By">The speaker's name, or "voice-over".</param>
/// <param name="Words">The words.</param>
public sealed record ShotLine(string By, string Words);

/// <summary>One shot of a Lekhak part (BRD-259).</summary>
public sealed partial class EpisodeShotInfo
{
    /// <summary>The shot's place in the part, from 1.</summary>
    public int ShotNumber { get; init; }

    /// <summary>People, place and action, in English, with each character's look in full.</summary>
    public string Seen { get; init; } = string.Empty;

    /// <summary>The names of the characters in the shot.</summary>
    public IReadOnlyList<string> Characters { get; init; } = Array.Empty<string>();

    /// <summary>The spoken line or voice-over; empty for a silent shot.</summary>
    public string Spoken { get; init; } = string.Empty;

    /// <summary>A character's name, or "voice-over"; null when nobody speaks. With several lines, the first line's speaker.</summary>
    public string? SpokenBy { get; init; }

    /// <summary>The shot's lines in order when it carries more than one (a talk between people, BRD-303); null when it carries the one in <see cref="Spoken"/>.</summary>
    public IReadOnlyList<ShotLine>? SpokenLines { get; init; }

    /// <summary>True when this shot opens a place: with film shots it is a slow wide shot of everyone there with no speech (BRD-293).</summary>
    public bool OpensPlace { get; init; }

    /// <summary>Every line of the shot in order, each with who says it (one line when the shot carries one).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<ShotLine> Lines => SpokenLines is { Count: > 0 } vLines
        ? vLines
        : Spoken.Trim().Length == 0 ? Array.Empty<ShotLine>() : new[] { new ShotLine(string.IsNullOrWhiteSpace(SpokenBy) ? "voice-over" : SpokenBy.Trim(), Spoken.Trim()) };

    /// <summary>Text drawn over the picture; null when there is none.</summary>
    public string? OnScreenText { get; init; }

    /// <summary>The shot's length in seconds.</summary>
    public int Seconds { get; init; }
}

/// <summary>One part of a Lekhak series: a hook, the shots and a closing line.</summary>
public sealed class EpisodePartInfo
{
    /// <summary>The part's number, from 1.</summary>
    public int PartNumber { get; init; }

    /// <summary>The line shown first.</summary>
    public string Hook { get; init; } = string.Empty;

    /// <summary>The shots, in order.</summary>
    public IReadOnlyList<EpisodeShotInfo> Shots { get; init; } = Array.Empty<EpisodeShotInfo>();

    /// <summary>The line shown last.</summary>
    public string ClosingLine { get; init; } = string.Empty;

    /// <summary>The sum of the shots' seconds.</summary>
    public int TotalSeconds => Shots.Sum(aShot => aShot.Seconds);
}

/// <summary>A Lekhak episode file as read: the series, its characters and the parts in it (BRD-259).</summary>
public sealed class EpisodeScriptFile
{
    /// <summary>Kept with the run; older episodes continue using their original pictures.</summary>
    public bool? Cartoon { get; init; }

    /// <summary>The series title (the file name when the file has none).</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Lekhak's series id, or 0 when the file does not say.</summary>
    public long SeriesId { get; init; }

    /// <summary>English, Hinglish or Hindi.</summary>
    public string Language { get; init; } = "English";

    /// <summary>The premise, when the file carries it.</summary>
    public string Premise { get; init; } = string.Empty;

    /// <summary>The characters with their looks (empty for a part-only text file).</summary>
    public IReadOnlyList<EpisodeCharacterInfo> Characters { get; init; } = Array.Empty<EpisodeCharacterInfo>();

    /// <summary>The parts, in order.</summary>
    public IReadOnlyList<EpisodePartInfo> Parts { get; init; } = Array.Empty<EpisodePartInfo>();

    /// <summary>The languages the lines are written in, the script's own first (REQ-FN-163).</summary>
    public IReadOnlyList<string> Languages => new[] { Language }
        .Concat(Parts.SelectMany(aPart => aPart.Shots).SelectMany(aShot => aShot.Translations.Keys))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>A key that is the same for every file of the same series, so its characters are made once.</summary>
    public string SeriesKey => SeriesId > 0
        ? "lekhak-" + SeriesId.ToString(CultureInfo.InvariantCulture)
        : "title-" + Regex.Replace(Title.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
}

/// <summary>What reading a file gave: the file, or the faults in plain words.</summary>
/// <param name="File">The file read, or null when it could not be read.</param>
/// <param name="Faults">Every fault, in plain words; empty when the file is good.</param>
public sealed record EpisodeReadResult(EpisodeScriptFile? File, IReadOnlyList<string> Faults)
{
    /// <summary>True when the file was read with no fault.</summary>
    public bool Ok => File is not null && Faults.Count == 0;
}

/// <summary>
/// Reads a Lekhak episode file in either of its two forms (BRD-259, REQ-FN-141): the JSON file
/// (<c>shapeVersion</c> 1: title, characters, plan, parts with shots) and the plain text Lekhak writes
/// for reading (one part: <c>PART n</c>, <c>HOOK:</c>, <c>SHOT n (s seconds)</c>, <c>SEEN:</c>,
/// <c>SPOKEN (who):</c>, <c>ON SCREEN:</c>, <c>CLOSING LINE:</c>; a whole series adds the title line and
/// a <c>CHARACTERS</c> list). Lekhak's own limits on shots per part are not applied: a long story may
/// have 60 to 150 shots. Every member is pure.
/// </summary>
public static partial class EpisodeScriptReader
{
    private static readonly JsonSerializerOptions cReadOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Reads one file's text, JSON or plain, telling them apart by the first character.</summary>
    /// <param name="aText">The file's text.</param>
    /// <param name="aFileName">The file's name, used as the title when the file has none.</param>
    /// <returns>The file, or the faults.</returns>
    public static EpisodeReadResult Read(string aText, string aFileName)
    {
        var vText = (aText ?? string.Empty).TrimStart('﻿').Trim();
        if (vText.Length == 0)
        {
            return new EpisodeReadResult(null, new[] { $"{aFileName} is empty." });
        }

        var vResult = vText.StartsWith('{') ? ReadJson(vText, aFileName) : ReadText(vText, aFileName);
        if (vResult.File is null)
        {
            return vResult;
        }

        var vFaults = vResult.Faults.Concat(Check(vResult.File)).ToList();
        return new EpisodeReadResult(vResult.File, vFaults);
    }

    /// <summary>Joins several files of one series (a folder of parts) into one file, parts in order.</summary>
    /// <param name="aFiles">The files read.</param>
    /// <returns>One file holding every part; characters taken from whichever file lists them.</returns>
    public static EpisodeScriptFile Merge(IReadOnlyList<EpisodeScriptFile> aFiles)
    {
        if (aFiles.Count == 1)
        {
            return aFiles[0];
        }

        var vWithCharacters = aFiles.FirstOrDefault(aFile => aFile.Characters.Count > 0) ?? aFiles[0];
        var vParts = aFiles.SelectMany(aFile => aFile.Parts)
            .GroupBy(aPart => aPart.PartNumber)
            .Select(aGroup => aGroup.First())
            .OrderBy(aPart => aPart.PartNumber)
            .ToList();
        return new EpisodeScriptFile
        {
            Title = vWithCharacters.Title,
            SeriesId = vWithCharacters.SeriesId,
            Language = vWithCharacters.Language,
            Premise = vWithCharacters.Premise,
            Characters = vWithCharacters.Characters,
            Parts = vParts
        };
    }

    private static EpisodeReadResult ReadJson(string aText, string aFileName)
    {
        try
        {
            var vFile = JsonSerializer.Deserialize<JsonFile>(aText, cReadOptions);
            if (vFile is null)
            {
                return new EpisodeReadResult(null, new[] { $"{aFileName} is not a Lekhak episode file." });
            }

            // A file of one part without the series around it is accepted too.
            var vParts = vFile.Parts ?? new List<JsonPart>();
            if (vParts.Count == 0 && vFile.Shots is { Count: > 0 })
            {
                vParts.Add(new JsonPart { PartNumber = vFile.PartNumber ?? 1, Hook = vFile.Hook, ClosingLine = vFile.ClosingLine, Shots = vFile.Shots });
            }

            return new EpisodeReadResult(new EpisodeScriptFile
            {
                Title = string.IsNullOrWhiteSpace(vFile.Title) ? Path.GetFileNameWithoutExtension(aFileName) : vFile.Title.Trim(),
                SeriesId = vFile.SeriesId ?? 0,
                Language = string.IsNullOrWhiteSpace(vFile.Language) ? "English" : vFile.Language.Trim(),
                Premise = vFile.Premise?.Trim() ?? string.Empty,
                Characters = (vFile.Characters ?? new List<JsonCharacter>())
                    .Where(aCharacter => !string.IsNullOrWhiteSpace(aCharacter.Name))
                    .Select(aCharacter => new EpisodeCharacterInfo(aCharacter.Name!.Trim(), aCharacter.Look?.Trim() ?? string.Empty))
                    .ToList(),
                Parts = vParts.OrderBy(aPart => aPart.PartNumber ?? 0).Select(ToPart).ToList()
            }, Array.Empty<string>());
        }
        catch (JsonException vError)
        {
            return new EpisodeReadResult(null, new[] { $"{aFileName} is not valid JSON: {vError.Message}" });
        }
    }

    private static EpisodePartInfo ToPart(JsonPart aPart) => new()
    {
        PartNumber = aPart.PartNumber ?? 1,
        Hook = aPart.Hook?.Trim() ?? string.Empty,
        ClosingLine = aPart.ClosingLine?.Trim() ?? string.Empty,
        Shots = (aPart.Shots ?? new List<JsonShot>()).Select((aShot, aIndex) => new EpisodeShotInfo
        {
            ShotNumber = aShot.ShotNumber ?? aIndex + 1,
            Seen = aShot.Seen?.Trim() ?? string.Empty,
            Characters = (aShot.Characters ?? new List<string>()).Where(aName => !string.IsNullOrWhiteSpace(aName)).Select(aName => aName.Trim()).ToList(),
            Spoken = aShot.Lines is { Count: > 1 } vMany ? string.Join(" ", vMany.Select(aLine => aLine.Words?.Trim() ?? string.Empty)) : aShot.Spoken?.Trim() ?? string.Empty,
            SpokenBy = aShot.Lines is { Count: > 1 } vFirst ? vFirst[0].By?.Trim() : string.IsNullOrWhiteSpace(aShot.SpokenBy) ? null : aShot.SpokenBy.Trim(),
            SpokenLines = aShot.Lines is { Count: > 1 } vAll ? vAll.Select(aLine => new ShotLine(string.IsNullOrWhiteSpace(aLine.By) ? "voice-over" : aLine.By.Trim(), aLine.Words?.Trim() ?? string.Empty)).ToList() : null,
            OnScreenText = string.IsNullOrWhiteSpace(aShot.OnScreenText) ? null : aShot.OnScreenText.Trim(),
            Seconds = aShot.Seconds ?? 0,
            Place = aShot.Place?.Trim() ?? string.Empty,
            Staging = aShot.Staging?.Trim() ?? string.Empty,
            Actions = ActionsOf(aShot.Actions),
            Translations = TranslationsOf(aShot.Words, aShot.SpokenBy)
        }).ToList()
    };

    private static EpisodeReadResult ReadText(string aText, string aFileName)
    {
        var vLines = aText.Replace("\r\n", "\n").Split('\n');
        var vCharacters = new List<EpisodeCharacterInfo>();
        var vParts = new List<EpisodePartInfo>();
        var vFaults = new List<string>();
        string vTitle = string.Empty;
        var vLanguage = "English";
        var vPremise = string.Empty;

        PartBuilder? vPart = null;
        ShotBuilder? vShot = null;
        var vInCharacters = false;
        var vInPlan = false;
        var vLineNumber = 0;

        void EndShot()
        {
            if (vShot is not null && vPart is not null)
            {
                vPart.Shots.Add(vShot.Build());
            }

            vShot = null;
        }

        void EndPart()
        {
            EndShot();
            if (vPart is not null)
            {
                vParts.Add(vPart.Build());
            }

            vPart = null;
        }

        foreach (var vRaw in vLines)
        {
            vLineNumber++;
            var vLine = vRaw.Trim();
            if (vLine.Length == 0 || vLine.StartsWith("-----", StringComparison.Ordinal))
            {
                continue;
            }

            Match vMatch;
            if ((vMatch = PartLine().Match(vLine)).Success)
            {
                EndPart();
                vInCharacters = false;
                vInPlan = false;
                vPart = new PartBuilder { Number = int.Parse(vMatch.Groups[1].Value, CultureInfo.InvariantCulture) };
                continue;
            }

            if ((vMatch = ShotLine().Match(vLine)).Success)
            {
                if (vPart is null)
                {
                    vPart = new PartBuilder { Number = 1 };
                }

                EndShot();
                vShot = new ShotBuilder
                {
                    Number = int.Parse(vMatch.Groups[1].Value, CultureInfo.InvariantCulture),
                    Seconds = int.Parse(vMatch.Groups[2].Value, CultureInfo.InvariantCulture)
                };
                continue;
            }

            if (vLine.Equals("CHARACTERS", StringComparison.Ordinal))
            {
                vInCharacters = true;
                vInPlan = false;
                continue;
            }

            if (vLine.Equals("PLAN", StringComparison.Ordinal))
            {
                vInCharacters = false;
                vInPlan = true;
                continue;
            }

            if (vInPlan && vPart is null)
            {
                // The plan's one line per part is not needed to make a part.
                continue;
            }

            if (vInCharacters && vLine.StartsWith("- ", StringComparison.Ordinal))
            {
                var vColon = vLine.IndexOf(':', StringComparison.Ordinal);
                if (vColon > 2)
                {
                    vCharacters.Add(new EpisodeCharacterInfo(vLine[2..vColon].Trim(), vLine[(vColon + 1)..].Trim()));
                }

                continue;
            }

            if (Labelled(vLine, "PREMISE:", out var vValue))
            {
                vPremise = vValue;
                continue;
            }

            if (vPart is not null && Labelled(vLine, "HOOK:", out vValue))
            {
                vPart.Hook = vValue;
                continue;
            }

            if (vPart is not null && Labelled(vLine, "CLOSING LINE:", out vValue))
            {
                EndShot();
                vPart.ClosingLine = vValue;
                continue;
            }

            if (vShot is not null && Labelled(vLine, "SEEN:", out vValue))
            {
                vShot.Seen = vValue;
                continue;
            }

            if (vShot is not null && TryTextLine(vShot, vLine))
            {
                continue;
            }

            if (vShot is not null && (vMatch = SpokenLine().Match(vLine)).Success)
            {
                // A shot may carry several lines (a talk between people): each SPOKEN line adds to it, in order (BRD-303).
                vShot.AddLine(vMatch.Groups[1].Success ? vMatch.Groups[1].Value.Trim() : null, vMatch.Groups[2].Value.Trim());
                continue;
            }

            if (vShot is not null && Labelled(vLine, "ON SCREEN:", out vValue))
            {
                vShot.OnScreenText = vValue;
                continue;
            }

            if (vPart is null && vParts.Count == 0 && vTitle.Length == 0)
            {
                // The first line of a whole series is its title; the second names the language.
                vTitle = vLine;
                continue;
            }

            if (vPart is null && vParts.Count == 0 && vTitle.Length > 0 && vLine.Contains('·', StringComparison.Ordinal))
            {
                vLanguage = vLine.Split('·')[0].Trim();
                continue;
            }

            if (vShot is not null && vShot.Seen.Length > 0 && vShot.Spoken.Length == 0)
            {
                // A long Seen line wrapped by an editor.
                vShot.Seen += " " + vLine;
                continue;
            }

            vFaults.Add($"{aFileName}, line {vLineNumber}: \"{Shorten(vLine)}\" is not part of Lekhak's episode text.");
        }

        EndPart();
        if (vParts.Count == 0)
        {
            return new EpisodeReadResult(null, new[] { $"{aFileName} has no PART or SHOT lines, so it is not a Lekhak episode file." });
        }

        // A shot's characters: the names of the series whose look is in its Seen text, or whose name is.
        var vNamed = vParts.Select(aPart => new EpisodePartInfo
        {
            PartNumber = aPart.PartNumber,
            Hook = aPart.Hook,
            ClosingLine = aPart.ClosingLine,
            Shots = aPart.Shots.Select(aShot => new EpisodeShotInfo
            {
                ShotNumber = aShot.ShotNumber,
                Seen = aShot.Seen,
                Spoken = aShot.Spoken,
                SpokenBy = aShot.SpokenBy,
                OnScreenText = aShot.OnScreenText,
                Seconds = aShot.Seconds,
                SpokenLines = aShot.SpokenLines,
                OpensPlace = aShot.OpensPlace,
                Place = aShot.Place,
                Staging = aShot.Staging,
                Actions = aShot.Actions,
                Translations = aShot.Translations,
                Characters = vCharacters
                    .Where(aCharacter => (aCharacter.Look.Length > 0 && aShot.Seen.Contains(aCharacter.Look.TrimEnd('.'), StringComparison.Ordinal))
                        || Regex.IsMatch(aShot.Seen, $@"\b{Regex.Escape(aCharacter.Name)}\b"))
                    .Select(aCharacter => aCharacter.Name)
                    .ToList()
            }).ToList()
        }).ToList();

        return new EpisodeReadResult(new EpisodeScriptFile
        {
            Title = vTitle.Length > 0 ? vTitle : Path.GetFileNameWithoutExtension(aFileName),
            Language = vLanguage,
            Premise = vPremise,
            Characters = vCharacters,
            Parts = vNamed
        }, vFaults);
    }

    /// <summary>The faults that stop a file from being made: no shots, a shot with no picture or no length.</summary>
    private static IEnumerable<string> Check(EpisodeScriptFile aFile)
    {
        if (aFile.Parts.Count == 0)
        {
            yield return "The file has no parts.";
        }

        foreach (var vPart in aFile.Parts)
        {
            if (vPart.Shots.Count == 0)
            {
                yield return $"Part {vPart.PartNumber} has no shots.";
            }

            foreach (var vShot in vPart.Shots)
            {
                if (string.IsNullOrWhiteSpace(vShot.Seen))
                {
                    yield return $"Part {vPart.PartNumber}, shot {vShot.ShotNumber}: Seen is empty, so there is nothing to show.";
                }

                if (vShot.Seconds <= 0)
                {
                    yield return $"Part {vPart.PartNumber}, shot {vShot.ShotNumber}: Seconds must be above 0.";
                }
            }
        }
    }

    private static bool Labelled(string aLine, string aLabel, out string aValue)
    {
        if (aLine.StartsWith(aLabel, StringComparison.Ordinal))
        {
            aValue = aLine[aLabel.Length..].Trim();
            return true;
        }

        aValue = string.Empty;
        return false;
    }

    private static string Shorten(string aLine) => aLine.Length <= 40 ? aLine : aLine[..40] + "…";

    [GeneratedRegex(@"^PART\s+(\d+)\b", RegexOptions.CultureInvariant)]
    private static partial Regex PartLine();

    [GeneratedRegex(@"^SHOT\s+(\d+)\s*\((\d+)\s*seconds?\)", RegexOptions.CultureInvariant)]
    private static partial Regex ShotLine();

    [GeneratedRegex(@"^SPOKEN(?:\s*\(([^)]*)\))?:\s*(.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex SpokenLine();

    private sealed class PartBuilder
    {
        public int Number { get; init; }
        public string Hook { get; set; } = string.Empty;
        public string ClosingLine { get; set; } = string.Empty;
        public List<EpisodeShotInfo> Shots { get; } = new();

        public EpisodePartInfo Build() => new() { PartNumber = Number, Hook = Hook, ClosingLine = ClosingLine, Shots = Shots.ToList() };
    }

    private sealed class ShotBuilder
    {
        public int Number { get; init; }
        public int Seconds { get; init; }
        public string Seen { get; set; } = string.Empty;
        public string Spoken { get; set; } = string.Empty;
        public string? SpokenBy { get; set; }
        public string? OnScreenText { get; set; }
        public string Place { get; set; } = string.Empty;
        public string Staging { get; set; } = string.Empty;
        public List<string> Actions { get; } = new();
        public Dictionary<string, List<ShotLine>> Translations { get; } = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<ShotLine> objLines = new();

        public void AddLine(string? aBy, string aWords)
        {
            objLines.Add(new ShotLine(string.IsNullOrWhiteSpace(aBy) ? "voice-over" : aBy, aWords));
            if (objLines.Count == 1)
            {
                SpokenBy = string.IsNullOrWhiteSpace(aBy) ? null : aBy;
            }

            Spoken = string.Join(" ", objLines.Select(aLine => aLine.Words).Where(aText => aText.Length > 0));
        }

        public EpisodeShotInfo Build() => new()
        {
            ShotNumber = Number,
            Seconds = Seconds,
            Seen = Seen,
            Spoken = Spoken,
            SpokenBy = SpokenBy,
            SpokenLines = objLines.Count > 1 ? objLines.ToList() : null,
            OnScreenText = OnScreenText,
            Place = Place,
            Staging = Staging,
            Actions = Actions.ToList(),
            Translations = Translations.ToDictionary(aPair => aPair.Key, aPair => (IReadOnlyList<ShotLine>)aPair.Value.ToList(), StringComparer.OrdinalIgnoreCase)
        };
    }

    private sealed class JsonFile
    {
        public int? ShapeVersion { get; set; }
        public long? SeriesId { get; set; }
        public string? Title { get; set; }
        public string? Language { get; set; }
        public string? Premise { get; set; }
        public List<JsonCharacter>? Characters { get; set; }
        public List<JsonPart>? Parts { get; set; }
        public int? PartNumber { get; set; }
        public string? Hook { get; set; }
        public string? ClosingLine { get; set; }
        public List<JsonShot>? Shots { get; set; }
    }

    private sealed class JsonCharacter
    {
        public string? Name { get; set; }
        public string? Look { get; set; }
    }

    private sealed class JsonPart
    {
        public int? PartNumber { get; set; }
        public string? Hook { get; set; }
        public string? ClosingLine { get; set; }
        public List<JsonShot>? Shots { get; set; }
    }

    private sealed class JsonShot
    {
        public int? ShotNumber { get; set; }
        public string? Seen { get; set; }
        public List<string>? Characters { get; set; }
        public string? Spoken { get; set; }
        public string? SpokenBy { get; set; }
        public List<JsonLine>? Lines { get; set; }
        public string? OnScreenText { get; set; }
        public int? Seconds { get; set; }
        public string? Place { get; set; }
        public string? Staging { get; set; }
        public List<JsonElement>? Actions { get; set; }
        public Dictionary<string, JsonElement>? Words { get; set; }
    }

    private sealed class JsonLine
    {
        public string? By { get; set; }
        public string? Words { get; set; }
    }
}

/// <summary>Builds a short plain description text for a finished episode (title and description file).</summary>
public static class EpisodeDescription
{
    /// <summary>The text written beside the MP4: a title line, a blank line, then a short description.</summary>
    /// <param name="aFile">The series.</param>
    /// <param name="aPart">The part.</param>
    /// <returns>The text.</returns>
    /// <param name="aLanguage">The language of the run when it is a second language, else null.</param>
    public static string For(EpisodeScriptFile aFile, EpisodePartInfo aPart, string? aLanguage = null)
    {
        var vText = new StringBuilder();
        vText.AppendLine($"{aFile.Title} — Part {aPart.PartNumber}{(string.IsNullOrWhiteSpace(aLanguage) ? string.Empty : $" ({aLanguage.Trim()})")}");
        vText.AppendLine();
        if (aPart.Hook.Length > 0)
        {
            vText.AppendLine(aPart.Hook);
            vText.AppendLine();
        }

        if (aFile.Premise.Length > 0)
        {
            vText.AppendLine(aFile.Premise);
            vText.AppendLine();
        }

        if (aPart.ClosingLine.Length > 0)
        {
            vText.AppendLine(aPart.ClosingLine);
        }

        return vText.ToString().TrimEnd() + "\n";
    }
}
