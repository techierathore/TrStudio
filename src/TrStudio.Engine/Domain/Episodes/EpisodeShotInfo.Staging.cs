namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// What the script file says of a shot beyond the picture and the words (REQ-UI-187, REQ-FN-163): the place, where each
/// thing and each hand is, what each person does and whom they look at, and the same lines in other languages.
/// </summary>
public sealed partial class EpisodeShotInfo
{
    /// <summary>The place the shot is in; empty when the script does not say.</summary>
    public string Place { get; init; } = string.Empty;

    /// <summary>Where each thing and each hand is, e.g. "Papa holds one open book in both hands; one tablet, on the sofa"; empty when the script does not say.</summary>
    public string Staging { get; init; } = string.Empty;

    /// <summary>What each person does before speaking and whom they look at, one entry each.</summary>
    public IReadOnlyList<string> Actions { get; init; } = Array.Empty<string>();

    /// <summary>The shot's lines in other languages, by language name, in the order of <see cref="Lines"/>; the script's own language is in the lines themselves.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<ShotLine>> Translations { get; init; } = new Dictionary<string, IReadOnlyList<ShotLine>>();
}
