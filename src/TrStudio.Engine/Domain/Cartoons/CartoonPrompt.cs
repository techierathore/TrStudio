using System.Text;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Film.Clips;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>A person of the story as the library keeps them.</summary>
/// <param name="Name">The name the story uses.</param>
/// <param name="Look">The clothes and looks on the card (or the story's own clothes for this story).</param>
/// <param name="PicturePath">The kept picture's file, or null when the person is only heard.</param>
/// <param name="Voice">The kept voice sample's bytes, or null when the person never speaks.</param>
public sealed record CartoonPerson(string Name, string Look, string? PicturePath, byte[]? Voice);

/// <summary>
/// Writes one scene's request to the video program (BRD-340), in the way that was found to work on this Mac: the scene with every
/// person tied to a picture, the place and the hands; the action; a steady camera; and who says which words in the voice of which sound.
/// Every part the story has goes in, nothing is left out or made up.
/// </summary>
public static class CartoonPrompt
{
    /// <summary>Seconds of quiet kept around the voices of a scene.</summary>
    public const double RoomSeconds = 1.0;

    /// <summary>Seconds between two lines of one scene.</summary>
    public const double TurnSeconds = 0.9;

    /// <summary>The seconds of a scene nobody speaks in when the story does not say.</summary>
    public const double QuietSeconds = 4.0;

    /// <summary>The seconds a scene needs: its voices plus about one second (a longer clip makes the program say a line twice).</summary>
    /// <param name="aScene">The scene.</param>
    /// <param name="aVoiceSeconds">The length of each spoken line.</param>
    /// <returns>The seconds.</returns>
    public static double Needed(CartoonScene aScene, IReadOnlyList<double> aVoiceSeconds)
        => aVoiceSeconds.Count > 0
            ? aVoiceSeconds.Sum() + RoomSeconds + (TurnSeconds * (aVoiceSeconds.Count - 1))
            : aScene.Seconds > 0 ? aScene.Seconds : QuietSeconds;

    /// <summary>The frames for some seconds, in the steps the program takes.</summary>
    /// <param name="aSeconds">The seconds.</param>
    /// <returns>The frames.</returns>
    public static int Frames(double aSeconds)
        => Math.Clamp(ClipPlan.AlignFrames((int)Math.Ceiling(aSeconds * ClipPlan.FramesPerSecond)), ClipPlan.ShortestFrames, ClipPlan.MaxFrames);

    /// <summary>The people whose pictures go with the scene, in the story's order.</summary>
    /// <param name="aScene">The scene.</param>
    /// <param name="aCast">Everyone of the story by name.</param>
    /// <returns>The people seen.</returns>
    public static IReadOnlyList<CartoonPerson> Seen(CartoonScene aScene, IReadOnlyDictionary<string, CartoonPerson> aCast)
        => aScene.People.Select(aName => aCast[aName]).ToList();

    /// <summary>The speakers in the order of their sounds: those seen in the order of their pictures, then those only heard.</summary>
    /// <param name="aScene">The scene.</param>
    /// <returns>The names; a listener is not among them.</returns>
    public static IReadOnlyList<string> Speakers(CartoonScene aScene)
        => aScene.People.Where(aName => aScene.Speakers.Contains(aName, StringComparer.OrdinalIgnoreCase))
            .Concat(aScene.Speakers.Where(aName => !aScene.People.Contains(aName, StringComparer.OrdinalIgnoreCase))).ToList();

    /// <summary>Writes the request.</summary>
    /// <param name="aScene">The scene.</param>
    /// <param name="aCast">Everyone of the story by name.</param>
    /// <param name="aLanguage">The language spoken.</param>
    /// <param name="aWrong">What the person said was wrong in this scene, oldest first.</param>
    /// <returns>The words of the request.</returns>
    /// <param name="aDirection">Film look, references and camera for this shot.</param>
    /// <param name="aCartoon">Keep the illustrated cast.</param>
    public static string Write(CartoonScene aScene, IReadOnlyDictionary<string, CartoonPerson> aCast, string aLanguage, IReadOnlyList<string> aWrong, string? aDirection = null, bool aCartoon = true)
    {
        var vSeen = Seen(aScene, aCast);
        var vSpeakers = Speakers(aScene);
        var vText = new StringBuilder("Scene: " + (aDirection ?? "a 3D animated cartoon film, in the same style as the pictures."));
        Add(vText, aScene.Place);
        for (var vIndex = 0; vIndex < vSeen.Count; vIndex++)
        {
            var vPerson = vSeen[vIndex];
            if (aDirection is null)
                Add(vText, $"Picture {vIndex + 1} is {vPerson.Name}{(vPerson.Look.Length > 0 ? ", " + vPerson.Look : string.Empty)}");
            else if (vPerson.Look.Length > 0)
                Add(vText, $"{vPerson.Name}: {vPerson.Look}");
        }

        if (vSeen.Count > 0)
        {
            Add(vText, vSeen.Count == 1 ? $"Only {vSeen[0].Name} is in the scene, nobody else" : $"Only these {vSeen.Count} are in the scene, each once, nobody else");
        }

        Add(vText, aScene.Hands);
        Add(vText, aScene.Props.Length > 0 ? "Things in the scene: " + aScene.Props : string.Empty);
        vText.Append("\nAction:");
        Add(vText, vSeen.Count > 0 ? "keep every face, hair, skin tone and clothes exactly as in the pictures" : string.Empty);
        Add(vText, aScene.Action);
        foreach (var vWrong in aWrong)
        {
            Add(vText, "Most important, get this right: " + vWrong);
        }

        foreach (var vListener in vSeen.Where(aPerson => aScene.Lines.Count > 0 && !vSpeakers.Contains(aPerson.Name, StringComparer.OrdinalIgnoreCase)))
        {
            Add(vText, $"{vListener.Name} only listens and keeps the mouth closed the whole time");
        }

        if (aDirection is null)
            vText.Append("\nCamera: steady, the same framing throughout, every face clearly visible the whole time.");
        else
            vText = new StringBuilder(FilmLook.Visual(vText.ToString(), aCartoon));
        vText.Append("\nAudio:");
        if (aScene.Lines.Count == 0)
        {
            Add(vText, "no speech and no voice at all, only the soft sound of the place");
            return vText.ToString();
        }

        for (var vIndex = 0; vIndex < aScene.Lines.Count; vIndex++)
        {
            var vLine = aScene.Lines[vIndex];
            var vSound = vSpeakers.ToList().FindIndex(aName => aName.Equals(vLine.By, StringComparison.OrdinalIgnoreCase)) + 1;
            var vUnseen = !aScene.People.Contains(vLine.By, StringComparer.OrdinalIgnoreCase);
            vText.Append(vIndex == 0 ? " the voice of " : " Then the voice of ").Append(vLine.By)
                .Append(vUnseen ? ", who is not in the picture" : string.Empty)
                .Append($", the same voice and the same words as Audio {vSound}, saying once in {aLanguage}: \"{vLine.Words}\"");
            vText.Append(vIndex == aScene.Lines.Count - 1 ? "." : string.Empty);
        }

        vText.Append(" No music, no other voice, silence after the last word.");
        return vText.ToString();
    }

    /// <summary>The direction of a shot made on the rented computer (BRD-356): it starts on the drawn picture, so only the place, hands and action.</summary>
    public static string Shot(CartoonScene aScene, IReadOnlyList<string> aWrong, bool aCartoon)
    {
        var vText = new StringBuilder();
        Add(vText, aScene.Place);
        Add(vText, aScene.Hands);
        Add(vText, aScene.Props.Length > 0 ? "Things in the scene: " + aScene.Props : string.Empty);
        Add(vText, aScene.Action);
        foreach (var vListener in aScene.People.Where(aName => aScene.Lines.Count > 0 && !aScene.Speakers.Contains(aName, StringComparer.OrdinalIgnoreCase)))
        {
            Add(vText, $"{vListener} only listens and keeps the mouth closed the whole time");
        }

        foreach (var vWrong in aWrong)
        {
            Add(vText, "Most important, get this right: " + vWrong);
        }

        return FilmLook.Visual(vText.ToString().Trim(), aCartoon);
    }

    /// <summary>
    /// Who says what, in order, for a video program that takes no voice sample: each speaker is described by their name and the first part of
    /// their look, where age and sex are written. Empty when nobody speaks.
    /// </summary>
    public static string Spoken(CartoonScene aScene, IReadOnlyDictionary<string, CartoonPerson> aCast, string aLanguage)
    {
        var vLines = aScene.Lines.Select(aLine =>
        {
            var vLook = aCast[aLine.By].Look.Split(',')[0].Trim().TrimEnd('.');
            var vUnseen = aScene.People.Contains(aLine.By, StringComparer.OrdinalIgnoreCase) ? string.Empty : ", who is not in the picture,";
            return $"{aLine.By}{(vLook.Length > 0 ? $" ({vLook})" : string.Empty)}{vUnseen} says once, in {aLanguage}, exactly: “{aLine.Words}”";
        }).ToList();
        return vLines.Count == 0 ? string.Empty : string.Join(" Then ", vLines) + " No music, no other voices, no subtitles.";
    }

    private static void Add(StringBuilder aText, string aPart)
    {
        if (!string.IsNullOrWhiteSpace(aPart))
        {
            aText.Append(' ').Append(CartoonStoryReader.Sentence(aPart));
        }
    }
}
