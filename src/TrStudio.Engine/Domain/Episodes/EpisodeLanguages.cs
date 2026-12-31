using System.Text;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>What the script gives for a second language: the script with that language's lines, and the shots that lack them.</summary>
/// <param name="File">The script with every spoken line in the language; the original when the language is the script's own.</param>
/// <param name="Missing">Plain names of the shots whose line is missing in that language ("Part 1, shot 3").</param>
public sealed record EpisodeLanguageScript(EpisodeScriptFile File, IReadOnlyList<string> Missing);

/// <summary>
/// A second language of the same episode (REQ-FN-163, BRD-308): the same characters, pictures and staging; only the spoken
/// lines change. Also names the language the speech check hears a language as (REQ-UI-189) and the staging a request carries (REQ-UI-187).
/// </summary>
public static class EpisodeLanguages
{
    /// <summary>The language the speech check is asked for, when it does not know the language itself (Bhojpuri is checked as Hindi).</summary>
    /// <param name="aLanguage">The language's name.</param>
    /// <returns>The nearest language the check knows, or null when it knows the language itself.</returns>
    public static string? NearestChecked(string? aLanguage) => (aLanguage ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "bhojpuri" or "maithili" or "awadhi" or "magahi" or "braj" or "chhattisgarhi" or "rajasthani" or "haryanvi" => "Hindi",
        _ => null
    };

    /// <summary>The plain sentence the run card shows for a language's speech check.</summary>
    /// <param name="aLanguage">The language of the run.</param>
    /// <returns>E.g. "Bhojpuri lines are checked as Hindi, the nearest language the speech check knows."; null when it knows the language itself.</returns>
    public static string? CheckedAsNote(string? aLanguage)
        => NearestChecked(aLanguage) is { } vNearest
            ? $"{aLanguage!.Trim()} lines are checked as {vNearest}, the nearest language the speech check knows."
            : null;

    /// <summary>Gives the script with every spoken line in the chosen language.</summary>
    /// <param name="aFile">The script.</param>
    /// <param name="aLanguage">The language wanted; null, empty or the script's own gives the script as it is.</param>
    /// <returns>The script and the shots that lack the language's lines.</returns>
    public static EpisodeLanguageScript Localize(EpisodeScriptFile aFile, string? aLanguage)
    {
        var vLanguage = (aLanguage ?? string.Empty).Trim();
        if (vLanguage.Length == 0 || string.Equals(vLanguage, aFile.Language, StringComparison.OrdinalIgnoreCase))
        {
            return new EpisodeLanguageScript(aFile, Array.Empty<string>());
        }

        var vMissing = new List<string>();
        var vParts = new List<EpisodePartInfo>();
        foreach (var vPart in aFile.Parts)
        {
            var vShots = new List<EpisodeShotInfo>();
            foreach (var vShot in vPart.Shots)
            {
                if (vShot.Lines.Count == 0)
                {
                    vShots.Add(vShot);
                    continue;
                }

                if (!vShot.Translations.TryGetValue(vLanguage, out var vLines) || vLines.Count != vShot.Lines.Count)
                {
                    vMissing.Add($"Part {vPart.PartNumber}, shot {vShot.ShotNumber}");
                    vShots.Add(vShot);
                    continue;
                }

                vShots.Add(new EpisodeShotInfo
                {
                    ShotNumber = vShot.ShotNumber,
                    Seen = vShot.Seen,
                    Characters = vShot.Characters,
                    Spoken = string.Join(" ", vLines.Select(aLine => aLine.Words)),
                    SpokenBy = vLines[0].By.Equals("voice-over", StringComparison.OrdinalIgnoreCase) ? null : vLines[0].By,
                    SpokenLines = vLines.Count > 1 ? vLines : null,
                    OpensPlace = vShot.OpensPlace,
                    OnScreenText = vShot.OnScreenText,
                    Seconds = vShot.Seconds,
                    Place = vShot.Place,
                    Staging = vShot.Staging,
                    Actions = vShot.Actions,
                    Translations = vShot.Translations
                });
            }

            vParts.Add(new EpisodePartInfo { PartNumber = vPart.PartNumber, Hook = vPart.Hook, ClosingLine = vPart.ClosingLine, Shots = vShots });
        }

        return new EpisodeLanguageScript(new EpisodeScriptFile
        {
            Title = aFile.Title,
            SeriesId = aFile.SeriesId,
            Language = vLanguage,
            Premise = aFile.Premise,
            Characters = aFile.Characters,
            Parts = vParts
        }, vMissing);
    }

    /// <summary>The refusal for a language whose lines are missing, naming the shots.</summary>
    /// <param name="aLanguage">The language.</param>
    /// <param name="aMissing">The shots that lack it.</param>
    /// <returns>A plain sentence.</returns>
    public static string MissingMessage(string aLanguage, IReadOnlyList<string> aMissing)
        => $"The script has no {aLanguage} lines for: {string.Join("; ", aMissing.Take(12))}{(aMissing.Count > 12 ? $"; and {aMissing.Count - 12} more" : string.Empty)}. Add them to the script file, or pick another language.";

    /// <summary>The staging, place and actions of a shot as words for the request to the video program.</summary>
    /// <param name="aShot">The shot.</param>
    /// <returns>The words; empty when the script says none of it.</returns>
    public static string StagingText(EpisodeShotInfo aShot)
    {
        var vText = new StringBuilder();
        if (aShot.Place.Length > 0)
        {
            vText.Append("Place: ").Append(Sentence(aShot.Place)).Append(' ');
        }

        if (aShot.Staging.Length > 0)
        {
            vText.Append("Where things and hands are: ").Append(Sentence(aShot.Staging)).Append(' ');
        }

        if (aShot.Actions.Count > 0)
        {
            vText.Append("Before speaking: ").Append(string.Join("; ", aShot.Actions.Select(aAction => aAction.Trim().TrimEnd('.')))).Append('.');
        }

        return vText.ToString().Trim();
    }

    /// <summary>The shots that do not say where the things and hands are, as plain names ("Part 1, shot 4").</summary>
    /// <param name="aFile">The script.</param>
    /// <returns>The shots, in order.</returns>
    public static IReadOnlyList<string> ShotsWithoutStaging(EpisodeScriptFile aFile)
        => aFile.Parts.SelectMany(aPart => aPart.Shots.Where(aShot => aShot.Staging.Length == 0).Select(aShot => $"Part {aPart.PartNumber}, shot {aShot.ShotNumber}")).ToList();

    private static string Sentence(string aText) => aText.Trim().EndsWith('.') ? aText.Trim() : aText.Trim() + ".";
}
