using System.Globalization;
using System.Text.RegularExpressions;

namespace TrStudio.Models.Contracts;

/// <summary>How the speech check's verdict is written on a call record's note, and read back by the run card (BRD-297).</summary>
/// <param name="State"><see cref="Right"/>, <see cref="Differs"/>, <see cref="Failed"/> or <see cref="NotChecked"/>.</param>
/// <param name="Percent">How much of the line's words were heard, in per cent (0 when not checked).</param>
/// <param name="Heard">The words heard (empty when not checked).</param>
/// <param name="Tries">The tries it took (only for <see cref="Failed"/>).</param>
public sealed record SpeechCheckNote(string State, int Percent, string Heard, int Tries = 1)
{
    /// <summary>The words are the same as the line's.</summary>
    public const string Right = "right";

    /// <summary>The words differ from the line's.</summary>
    public const string Differs = "differs";

    /// <summary>A voice line stayed wrong after every try.</summary>
    public const string Failed = "failed";

    /// <summary>The speech check did not answer, so the sound was not checked.</summary>
    public const string NotChecked = "notchecked";

    private const string Prefix = "Speech check: ";

    private static readonly Regex Shape = new(
        "^Speech check: (?<what>words right|words differ|failed after (?<tries>\\d+) tries|not checked)(?: \\((?<percent>\\d+)%\\))?(?:, heard \"(?<heard>.*)\")?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>The note's text, the first line of a call's note.</summary>
    /// <returns>The text.</returns>
    public string ToText() => State switch
    {
        Right => string.Create(CultureInfo.InvariantCulture, $"{Prefix}words right ({Percent}%)"),
        Differs => string.Create(CultureInfo.InvariantCulture, $"{Prefix}words differ ({Percent}%), heard \"{Heard}\""),
        Failed => string.Create(CultureInfo.InvariantCulture, $"{Prefix}failed after {Tries} tries ({Percent}%), heard \"{Heard}\""),
        _ => $"{Prefix}not checked"
    };

    /// <summary>Reads the first line of a call's note.</summary>
    /// <param name="aNote">The call's note, or null.</param>
    /// <returns>The verdict, or null when the note is not a speech check's.</returns>
    public static SpeechCheckNote? Parse(string? aNote)
    {
        if (string.IsNullOrEmpty(aNote) || !aNote.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var vMatch = Shape.Match(aNote.Split('\n')[0].TrimEnd('\r'));
        if (!vMatch.Success)
        {
            return null;
        }

        var vWhat = vMatch.Groups["what"].Value;
        var vPercent = vMatch.Groups["percent"].Success ? int.Parse(vMatch.Groups["percent"].Value, CultureInfo.InvariantCulture) : 0;
        var vHeard = vMatch.Groups["heard"].Value;
        return vWhat switch
        {
            "words right" => new SpeechCheckNote(Right, vPercent, vHeard),
            "words differ" => new SpeechCheckNote(Differs, vPercent, vHeard),
            "not checked" => new SpeechCheckNote(NotChecked, 0, string.Empty),
            _ => new SpeechCheckNote(Failed, vPercent, vHeard, int.Parse(vMatch.Groups["tries"].Value, CultureInfo.InvariantCulture))
        };
    }
}
