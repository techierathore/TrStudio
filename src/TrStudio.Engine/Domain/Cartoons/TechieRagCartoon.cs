using System.Globalization;
using System.Text;
using TrStudio.Engine.Domain.Media.TechieRag;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>
/// A talking scene of a cartoon made by TechieRag on this Mac (BRD-369, REQ-RAG-013, owner 29 Dec 2026): the scene's first picture
/// (drawn on ComfyUI as today, TR-RAG-008) and the kept pictures of the people seen; the scene's direction with every line in quotes, each
/// tied to its speaker's picture and voice; and one voice sample for each speaker, the speaker's kept sample, or the scene's own spoken
/// lines when none is kept, cut so that all of them together last at most 15 seconds. At most three speakers a call.
/// </summary>
public static class TechieRagCartoon
{
    /// <summary>
    /// How many times a talking scene is made through TechieRag when the settings file says nothing: the four tries of BRD-341, like every
    /// clip made on this Mac (Codex review of 30 Dec 2026, finding 7). A scene still heard wrong after them is not counted as made.
    /// </summary>
    public const int Tries = CartoonMaker.Tries;

    /// <summary>How often the cartoon's line is saved while only the step count of one stage moves.</summary>
    public static readonly TimeSpan LineEvery = TimeSpan.FromSeconds(5);

    /// <summary>Whether the cartoon's line is saved now: at once for a new stage or state, else when the line moved and the last save is <see cref="LineEvery"/> old.</summary>
    public static bool SaveLine(string? aShownKey, string? aShownLine, DateTime aShownAt, string aKey, string aLine, DateTime aNow)
        => aKey != aShownKey || (aLine != aShownLine && aNow - aShownAt >= LineEvery);

    /// <summary>TechieRag's shot size for a cartoon scene (multiples of 32, upright).</summary>
    public const int Width = 480;

    /// <summary>TechieRag's shot size for a cartoon scene (multiples of 32, upright).</summary>
    public const int Height = 864;

    /// <summary>Writes the shot TechieRag is asked for.</summary>
    /// <param name="aScene">The scene.</param>
    /// <param name="aCast">Everyone in the story by name.</param>
    /// <param name="aLanguage">The story's language.</param>
    /// <param name="aWrong">What the person said is wrong in this scene.</param>
    /// <param name="aCartoon">Whether the film is a cartoon.</param>
    /// <param name="aFirstPicture">The scene's first picture.</param>
    /// <param name="aLineSounds">The scene's spoken lines joined for each speaker, in <see cref="CartoonPrompt.Speakers"/> order.</param>
    /// <param name="aSeconds">How long the scene lasts.</param>
    /// <param name="aWork">The scene's work folder (voice copies go there).</param>
    /// <param name="aOutput">The clip's path.</param>
    /// <param name="aSeed">The seed.</param>
    /// <returns>The shot.</returns>
    public static TechieRagShot Shot(CartoonScene aScene, IReadOnlyDictionary<string, CartoonPerson> aCast, string aLanguage, IReadOnlyList<string> aWrong, bool aCartoon,
        string aFirstPicture, IReadOnlyList<string> aLineSounds, double aSeconds, string aWork, string aOutput, long aSeed)
    {
        var vPictures = new List<string> { aFirstPicture };
        var vPictureOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var vPerson in CartoonPrompt.Seen(aScene, aCast).Where(aPerson => aPerson.PicturePath is not null && File.Exists(aPerson.PicturePath)))
        {
            if (vPictures.Count < 9 && !vPictureOf.ContainsKey(vPerson.Name))
            {
                vPictures.Add(vPerson.PicturePath!);
                vPictureOf[vPerson.Name] = vPictures.Count;
            }
        }

        var vSpeakers = CartoonPrompt.Speakers(aScene);
        var vShare = TechieRagParts.ShareOf(vSpeakers.Count);
        var vVoices = new List<string>();
        for (var vIndex = 0; vIndex < vSpeakers.Count; vIndex++)
        {
            var vSource = vIndex < aLineSounds.Count ? aLineSounds[vIndex] : string.Empty;
            if (aCast.TryGetValue(vSpeakers[vIndex], out var vPerson) && vPerson.Voice is { Length: > 44 } vKept)
            {
                vSource = Path.Combine(aWork, $"kept-voice{vIndex + 1}.wav");
                File.WriteAllBytes(vSource, vKept);
            }

            vVoices.Add(TechieRagParts.Fit(vSource, vShare, aWork));
        }

        var vText = new StringBuilder();
        vText.Append("Picture 1 is how the scene looks at the start.");
        foreach (var (vName, vNumber) in vPictureOf)
        {
            vText.Append(CultureInfo.InvariantCulture, $" Picture {vNumber} is {vName}.");
        }

        vText.Append(' ').Append(CartoonPrompt.Shot(aScene, aWrong, aCartoon));
        foreach (var vLine in aScene.Lines)
        {
            var vSpeaker = vSpeakers.ToList().FindIndex(aName => aName.Equals(vLine.By, StringComparison.OrdinalIgnoreCase));
            var vSeen = vPictureOf.TryGetValue(vLine.By, out var vNumber) ? $" (Picture {vNumber})" : ", who is not in the picture,";
            vText.Append(CultureInfo.InvariantCulture, $" {vLine.By}{vSeen} says once, in {aLanguage}, in the voice of Audio {vSpeaker + 1}, exactly: \"{vLine.Words}\"");
        }

        vText.Append(" No music, no other voices, no subtitles.");
        return new TechieRagShot(vText.ToString().Trim(), vPictures, vVoices, aOutput, Math.Min(TechieRagParts.MostSeconds, Math.Max(1, aSeconds)), Width, Height, Seed: aSeed);
    }
}
