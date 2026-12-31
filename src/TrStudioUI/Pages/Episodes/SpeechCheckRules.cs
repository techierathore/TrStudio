using System.Globalization;
using TrStudio.Models.Contracts;

namespace TrStudioUI.Pages.Episodes;

/// <summary>What the run card says of the speech check (BRD-297, REQ-UI-180): a word per shot, and the voice line that stayed wrong.</summary>
public static class SpeechCheckRules
{
    /// <summary>The look of a verdict: <c>ok</c>, <c>warn</c>, <c>danger</c> or <c>outline</c>.</summary>
    /// <param name="Text">What the badge says.</param>
    /// <param name="Look">The look.</param>
    public sealed record Verdict(string Text, string Look);

    /// <summary>A shot's speech check, from its clip calls' notes; the worst piece of a shot that has several decides.</summary>
    /// <param name="aCalls">The run's calls: step key and note.</param>
    /// <param name="aShotNumber">The shot.</param>
    /// <returns>The verdict, or null when the shot's sound was not checked or the run has not got that far.</returns>
    public static Verdict? ForShot(IEnumerable<(string? StepKey, string? Note)> aCalls, int aShotNumber)
    {
        var vPrefix = string.Create(CultureInfo.InvariantCulture, $"clip:{aShotNumber}:");
        var vNotes = aCalls.Where(aCall => aCall.StepKey?.StartsWith(vPrefix, StringComparison.Ordinal) == true)
            .Select(aCall => SpeechCheckNote.Parse(aCall.Note))
            .Where(aNote => aNote is not null)
            .Select(aNote => aNote!)
            .ToList();
        var vWorst = vNotes.FirstOrDefault(aNote => aNote.State == SpeechCheckNote.Differs)
            ?? vNotes.FirstOrDefault(aNote => aNote.State == SpeechCheckNote.NotChecked)
            ?? vNotes.FirstOrDefault();
        return vWorst?.State switch
        {
            SpeechCheckNote.Right => new Verdict("Words right", "ok"),
            SpeechCheckNote.Differs => new Verdict($"Words differ: heard \"{vWorst.Heard}\"", "warn"),
            SpeechCheckNote.NotChecked => new Verdict("Not checked", "outline"),
            _ => null
        };
    }

    /// <summary>The voice line that stayed wrong after every try and was not made right since.</summary>
    /// <param name="aCalls">The run's calls: step key, outcome and note.</param>
    /// <returns>The shot and what the badge says, or null when no voice line failed.</returns>
    public static (int Shot, string Text)? VoiceFailed(IReadOnlyList<(string? StepKey, string? Outcome, string? Note)> aCalls)
    {
        foreach (var vCall in aCalls.Reverse())
        {
            if (vCall.StepKey?.StartsWith("voice:", StringComparison.Ordinal) != true
                || SpeechCheckNote.Parse(vCall.Note) is not { State: SpeechCheckNote.Failed } vNote
                || aCalls.Any(aOther => aOther.StepKey == vCall.StepKey && aOther.Outcome == "succeeded"))
            {
                continue;
            }

            var vNumber = vCall.StepKey.Split(':')[1];
            if (int.TryParse(vNumber, NumberStyles.Integer, CultureInfo.InvariantCulture, out var vShot))
            {
                return (vShot, $"Failed after {vNote.Tries} tries: heard \"{vNote.Heard}\"");
            }
        }

        return null;
    }
}
