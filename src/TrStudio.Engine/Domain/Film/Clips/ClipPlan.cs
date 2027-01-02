using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TrStudio.Engine.Domain.Film.Clips;

/// <summary>One size film shots are offered at on the Episodes screen.</summary>
/// <param name="Width">Width in pixels (a multiple of 32).</param>
/// <param name="Height">Height in pixels (a multiple of 32).</param>
/// <param name="Use">What the size is for, in plain words.</param>
public sealed record ClipSize(int Width, int Height, string Use)
{
    /// <summary>The size as a run keeps it, e.g. <c>480x864</c>.</summary>
    public string Key => string.Create(CultureInfo.InvariantCulture, $"{Width}x{Height}");

    /// <summary>The size as the screen shows it, e.g. <c>480 × 864</c>.</summary>
    public string Label => string.Create(CultureInfo.InvariantCulture, $"{Width} × {Height}");

    /// <summary>vertical, horizontal or square: the shape of the finished episode.</summary>
    public string Orientation => Width == Height ? "square" : Height > Width ? "vertical" : "horizontal";
}

/// <summary>
/// The rules of a talking or silent film shot made in ComfyUI (owner brief of 4 Dec 2026, BRD-287 to BRD-290). The limits are kept
/// here, before anything runs, so a shot never fails on one: 24 frames a second, frame counts of 5 + 17n between 107 (4.46 s) and
/// 345 (14.375 s), width and height multiples of 32 with at most 768 x 1344 pixels, and a voice clip of 2 to 15 seconds. It also splits
/// a line too long for one shot, writes the prompt, and estimates the time from the measured rate.
/// </summary>
public static class ClipPlan
{
    /// <summary>The provider's name, as the screens show it.</summary>
    public const string ProviderName = "ComfyUI film shots";

    /// <summary>The model id kept on a run and on each call's record.</summary>
    public const string ModelId = "comfyui-film-shots";

    /// <summary>The value an Episodes request sends for film talking shots (kept as "h3" so earlier runs still open).</summary>
    public const string TalkingChoice = "h3";

    /// <summary>The value an Episodes request sends when the talking shots are made by TechieRag on this Mac (BRD-369, owner 29 Dec 2026).</summary>
    public const string TechieRagChoice = "techierag";

    /// <summary>The choice for this Mac's own engines, which make every part of an episode with no other program (REQ-FN-195).</summary>
    public const string ThisMacChoice = "local";

    /// <summary>What an episode or film of this Mac's own engines is recorded as.</summary>
    public const string ThisMacModelId = "trstudio-local-film";

    /// <summary>Frames in one second of a clip.</summary>
    public const int FramesPerSecond = 24;

    /// <summary>The fewest frames a shot is made with: 5 + 17 x 6 = 107, 4.46 seconds (shots are meant for 4 to 15 seconds).</summary>
    public const int MinFrames = 107;

    /// <summary>The fewest frames a clip takes (about 3 seconds). Films uses it: a clip much longer than its line may say the line twice (BRD-340).</summary>
    public const int ShortestFrames = 73;

    /// <summary>The most frames a shot is made with: 5 + 17 x 20 = 345, 14.375 seconds (362 would pass 15 seconds).</summary>
    public const int MaxFrames = 345;

    /// <summary>The most pixels one frame may have: 768 x 1344.</summary>
    public const int MaxPixels = 768 * 1344;

    /// <summary>The shortest voice clip a shot takes.</summary>
    public const double MinVoiceSeconds = 2.0;

    /// <summary>The longest voice clip a shot takes.</summary>
    public const double MaxVoiceSeconds = 15.0;

    /// <summary>The room left after the spoken words, so a line never ends on the last frame.</summary>
    public const double SpeechRoomSeconds = 0.5;

    /// <summary>Denoising passes kept on a clip's record.</summary>
    public const int Steps = 20;

    /// <summary>The rate used until a size has been timed: about 36 seconds for each second of film on the Mac mini, timed on 23 Dec 2026.</summary>
    public const decimal MeasuredMinutesPerSecond = 0.6m;

    /// <summary>The setting key that keeps the measured minutes per second of video for one size (e.g. <c>Film:MinutesPerSecond:768x1344</c>).</summary>
    /// <param name="aSize">The size key.</param>
    /// <returns>The key.</returns>
    public static string RateKey(string aSize) => "Film:MinutesPerSecond:" + aSize;

    /// <summary>The sizes offered, in the order the screen shows them.</summary>
    public static readonly IReadOnlyList<ClipSize> Sizes = new[]
    {
        new ClipSize(768, 1344, "vertical, the model's largest, for publishing"),
        new ClipSize(480, 864, "vertical, a quick draft"),
        new ClipSize(640, 640, "square")
    };

    /// <summary>The size used when none is asked: the quick vertical draft.</summary>
    public static ClipSize DefaultSize => Sizes[1];

    /// <summary>The largest size, used for the one shot picked to be made at it.</summary>
    public static ClipSize LargestSize => Sizes[0];

    /// <summary>The longest shot, in seconds (345 frames).</summary>
    public static double MaxShotSeconds => (double)MaxFrames / FramesPerSecond;

    /// <summary>The longest spoken line one shot holds: the longest shot less the room after the words.</summary>
    public static double MaxSpeechSeconds => Math.Min(MaxVoiceSeconds, MaxShotSeconds - SpeechRoomSeconds);

    /// <summary>The offered size for a key such as <c>480x864</c>; the default when the key is not one of them.</summary>
    /// <param name="aKey">The key sent.</param>
    /// <returns>The size.</returns>
    public static ClipSize Size(string? aKey)
        => Sizes.FirstOrDefault(aSize => string.Equals(aSize.Key, (aKey ?? string.Empty).Replace(" ", string.Empty).Replace('×', 'x'), StringComparison.OrdinalIgnoreCase)) ?? DefaultSize;

    /// <summary>Whether a shot takes this size: multiples of 32, at least 32, at most 768 x 1344 pixels.</summary>
    /// <param name="aWidth">Width.</param>
    /// <param name="aHeight">Height.</param>
    /// <returns>True when it does.</returns>
    public static bool IsValidSize(int aWidth, int aHeight)
        => aWidth >= 32 && aHeight >= 32 && aWidth % 32 == 0 && aHeight % 32 == 0 && (long)aWidth * aHeight <= MaxPixels;

    /// <summary>A frame count moved up to the next legal count, 5 + 17n.</summary>
    /// <param name="aRequested">The frames wanted.</param>
    /// <returns>The legal count.</returns>
    public static int AlignFrames(int aRequested)
    {
        var vValue = Math.Max(5, aRequested);
        var vRemainder = (vValue - 5) % 17;
        return vRemainder == 0 ? vValue : vValue + (17 - vRemainder);
    }

    /// <summary>The frames of a shot that must last some seconds: aligned to 5 + 17n, never under 107 nor over 345.</summary>
    /// <param name="aSeconds">The seconds wanted.</param>
    /// <returns>The frame count.</returns>
    public static int FramesFor(double aSeconds)
        => Math.Clamp(AlignFrames((int)Math.Ceiling(Math.Max(0, aSeconds) * FramesPerSecond)), MinFrames, MaxFrames);

    /// <summary>The seconds a frame count lasts.</summary>
    /// <param name="aFrames">The frames.</param>
    /// <returns>The seconds.</returns>
    public static double Seconds(int aFrames) => (double)aFrames / FramesPerSecond;

    /// <summary>A shot's frames: at least the script's seconds, the spoken line plus half a second, and 4 seconds; at most 14.375 seconds.</summary>
    /// <param name="aScriptSeconds">The script's seconds for the shot (for a line split into shots, its share).</param>
    /// <param name="aSpeechSeconds">The spoken line's seconds, or null when the shot has no voice.</param>
    /// <returns>The frame count.</returns>
    public static int ShotFrames(double aScriptSeconds, double? aSpeechSeconds)
    {
        var vWanted = Math.Max(aScriptSeconds, 4.0);
        if (aSpeechSeconds is { } vSpeech && vSpeech > 0)
        {
            vWanted = Math.Max(vWanted, vSpeech + SpeechRoomSeconds);
        }

        return FramesFor(vWanted);
    }

    /// <summary>
    /// Splits a spoken line into pieces that each fit one shot. <paramref name="aPieces"/> pieces are made at the line's sentence breaks
    /// (। . ? ! and the like) with lengths as even as they can be; when there are fewer sentences than pieces, at commas, then at spaces.
    /// No word is lost and none is cut.
    /// </summary>
    /// <param name="aLine">The spoken line.</param>
    /// <param name="aPieces">How many pieces are needed (1 gives the line back).</param>
    /// <returns>The pieces, in order.</returns>
    public static IReadOnlyList<string> SplitLine(string aLine, int aPieces)
    {
        var vLine = (aLine ?? string.Empty).Trim();
        if (aPieces <= 1 || vLine.Length == 0)
        {
            return new[] { vLine };
        }

        foreach (var vPattern in new[] { @"(?<=[।॥.?!…])\s+", @"(?<=[,;:،])\s+", @"\s+" })
        {
            var vUnits = Regex.Split(vLine, vPattern).Where(aUnit => aUnit.Length > 0).ToList();
            if (vUnits.Count >= aPieces)
            {
                return Group(vUnits, aPieces);
            }
        }

        return new[] { vLine };
    }

    /// <summary>How many pieces a line of this many seconds of speech needs, so each fits one shot.</summary>
    /// <param name="aSpeechSeconds">The seconds of the whole line.</param>
    /// <returns>1 or more.</returns>
    public static int PiecesFor(double aSpeechSeconds) => Math.Max(1, (int)Math.Ceiling(aSpeechSeconds / MaxSpeechSeconds));

    /// <summary>Puts units (sentences, clauses or words) in a row into <paramref name="aPieces"/> groups of as even a length as they can be.</summary>
    private static IReadOnlyList<string> Group(IReadOnlyList<string> aUnits, int aPieces)
    {
        var vTotal = aUnits.Sum(aUnit => aUnit.Length + 1);
        var vGroups = new List<string>();
        var vCurrent = new StringBuilder();
        var vDone = 0;
        for (var vIndex = 0; vIndex < aUnits.Count; vIndex++)
        {
            if (vCurrent.Length > 0)
            {
                vCurrent.Append(' ');
            }

            vCurrent.Append(aUnits[vIndex]);
            vDone += aUnits[vIndex].Length + 1;
            var vLeftUnits = aUnits.Count - vIndex - 1;
            var vLeftGroups = aPieces - vGroups.Count - 1;
            var vTarget = (double)vTotal * (vGroups.Count + 1) / aPieces;
            if (vLeftGroups > 0 && (vDone >= vTarget || vLeftUnits == vLeftGroups))
            {
                vGroups.Add(vCurrent.ToString());
                vCurrent.Clear();
            }
        }

        if (vCurrent.Length > 0)
        {
            vGroups.Add(vCurrent.ToString());
        }

        return vGroups;
    }

    /// <summary>The minutes one second of video takes at a size: the measured rate when one is kept, else the starting rate.</summary>
    /// <param name="aSize">The size.</param>
    /// <param name="aMeasured">The measured minutes per second kept for that size, or null.</param>
    /// <returns>The minutes and whether they were measured at that size.</returns>
    public static (decimal Minutes, bool Measured) MinutesPerSecond(ClipSize aSize, decimal? aMeasured)
    {
        if (aMeasured is { } vKept && vKept > 0)
        {
            return (vKept, true);
        }

        // Every size is drawn alike and scaled at the end, so one time holds for all.
        return (MeasuredMinutesPerSecond, true);
    }

    /// <summary>The estimate shown before Make episode starts (BRD-290).</summary>
    /// <param name="aShots">Each shot's seconds and size.</param>
    /// <param name="aMeasured">The measured minutes per second kept per size key.</param>
    /// <returns>The total minutes and the plain sentence.</returns>
    public static (decimal Minutes, string Text) Estimate(IReadOnlyList<(int Shot, double Seconds, ClipSize Size)> aShots, IReadOnlyDictionary<string, decimal> aMeasured)
    {
        if (aShots.Count == 0)
        {
            return (0m, "Nothing to make.");
        }

        decimal vTotal = 0;
        var vParts = new List<string>();
        foreach (var vGroup in aShots.GroupBy(aShot => aShot.Size.Key))
        {
            var vSize = vGroup.First().Size;
            var (vRate, vIsMeasured) = MinutesPerSecond(vSize, aMeasured.TryGetValue(vSize.Key, out var vKept) ? vKept : null);
            var vSeconds = vGroup.Sum(aShot => aShot.Seconds);
            vTotal += vRate * (decimal)vSeconds;
            var vShots = vGroup.Count() == 1 && aShots.Count > 1 ? $"shot {vGroup.First().Shot}" : $"{vGroup.Count()} shot(s)";
            vParts.Add(string.Create(CultureInfo.InvariantCulture,
                $"{vShots}, {vSeconds:0} s of video at {vSize.Label}, {Rate(vRate)} a second ({(vIsMeasured ? "measured" : "estimated, not measured yet")})"));
        }

        return (vTotal, $"About {Duration(vTotal)}: {string.Join("; ", vParts)}.");
    }

    /// <summary>A number of minutes as hours and minutes, e.g. <c>2 h 37 min</c>.</summary>
    /// <param name="aMinutes">The minutes.</param>
    /// <returns>The words.</returns>
    public static string Duration(decimal aMinutes)
    {
        var vMinutes = (int)Math.Ceiling(aMinutes);
        return vMinutes >= 60 ? $"{vMinutes / 60} h {vMinutes % 60} min" : $"{vMinutes} min";
    }

    private static string Rate(decimal aMinutes)
        => aMinutes.ToString(aMinutes < 1m ? "0.##" : "0.#", CultureInfo.InvariantCulture) + " min";

    /// <summary>
    /// The prompt of a talking shot (scene, action, camera, look, audio). Every character
    /// the shot names goes in as its own picture, in order, and the prompt says which picture is which person (BRD-295); every
    /// character's full look goes in (BRD-292). The speaker is Picture 1 and the voice line is Audio 1.
    /// </summary>
    /// <param name="aSeen">What the shot shows (the planner's description).</param>
    /// <param name="aLooks">The full look of each character in the shot, by name.</param>
    /// <param name="aPictured">The characters whose pictures are sent, in the order they are sent (Picture 1, Picture 2, ...); empty when nobody is shown.</param>
    /// <param name="aSpokenBy">Who speaks the line, "voice-over", or null when no one speaks.</param>
    /// <param name="aWords">The words spoken in this shot (one piece of a split line), or empty.</param>
    /// <param name="aLanguage">The script's language.</param>
    /// <param name="aStyle">The look chosen for the episode, or null.</param>
    /// <param name="aCamera">The planner's camera words (close-up or medium close-up of the speaker, face large), or null for a medium close-up.</param>
    /// <returns>The prompt.</returns>
    public static string Prompt(string aSeen, IReadOnlyList<(string Name, string Look)> aLooks, IReadOnlyList<string> aPictured, string? aSpokenBy, string aWords, string? aLanguage, string? aStyle, string? aCamera = null)
    {
        var vBuilder = new StringBuilder();
        vBuilder.Append("Scene: ").Append(aSeen.Trim().TrimEnd('.')).Append('.');
        if (aPictured.Count > 0)
        {
            vBuilder.Append(' ').Append(string.Join(", ", aPictured.Select((aName, aIndex) => string.Create(CultureInfo.InvariantCulture, $"Picture {aIndex + 1} is {aName}")))).Append('.');
        }

        foreach (var (vName, vLook) in aLooks)
        {
            vBuilder.Append(' ').Append(vName).Append(" is ").Append(vLook.Trim().TrimEnd('.')).Append('.');
        }

        vBuilder.Append('\n');
        var vLanguage = string.IsNullOrWhiteSpace(aLanguage) ? "Hindi" : aLanguage.Trim();
        var vVoiceOver = aSpokenBy is not null && aSpokenBy.Trim().Equals("voice-over", StringComparison.OrdinalIgnoreCase);
        var vSpeaker = aSpokenBy is null || vVoiceOver ? null : aPictured.FirstOrDefault(aName => aName.Equals(aSpokenBy.Trim(), StringComparison.OrdinalIgnoreCase));
        vBuilder.Append("Action: ");
        if (aPictured.Count > 0)
        {
            vBuilder.Append("keep each person's face, hair and clothes exactly as in their picture. ");
        }

        if (aWords.Length == 0)
        {
            vBuilder.Append("No one speaks; small natural movements.\n");
        }
        else if (vSpeaker is null)
        {
            vBuilder.Append("The voice is heard off screen; the person shown is turned away from the camera, does not speak and keeps the mouth closed.\n");
        }
        else
        {
            vBuilder.Append(vSpeaker).Append(" speaks, lips matching the voice in Audio 1, natural expressions and small hand movements.");
            foreach (var vOther in aPictured.Where(aName => !aName.Equals(vSpeaker, StringComparison.OrdinalIgnoreCase)))
            {
                vBuilder.Append(' ').Append(vOther).Append(" listens with the mouth closed.");
            }

            vBuilder.Append('\n');
        }

        vBuilder.Append("Camera: ").Append(string.IsNullOrWhiteSpace(aCamera) ? "medium close-up, face large in the frame" : aCamera.Trim().TrimEnd('.'))
            .Append(", eye level, stable framing, shallow depth of field, never a wide shot.\n");
        vBuilder.Append("Look: realistic, well-lit, good-looking Indian web series, natural skin tones, soft key light.");
        if (!string.IsNullOrWhiteSpace(aStyle))
        {
            vBuilder.Append(' ').Append(aStyle.Trim().TrimEnd('.')).Append('.');
        }

        vBuilder.Append('\n');
        vBuilder.Append(aWords.Length == 0
            ? "Audio: quiet room tone, no speech, no music."
            : $"Audio: the {vLanguage} words of Audio 1 exactly, \"{aWords}\", clear voice, quiet room tone, no music.");
        return vBuilder.ToString();
    }

    /// <summary>One voice clip of a shot: whose line it is and the words it says.</summary>
    /// <param name="Name">The speaker.</param>
    /// <param name="Words">The words of the clip.</param>
    /// <param name="OnScreen">True when the speaker is shown (they have a picture).</param>
    /// <param name="HasClip">True when a voice clip of the line is sent (Audio n); false when the video model is left to speak the written line.</param>
    public sealed record ShotVoice(string Name, string Words, bool OnScreen, bool HasClip);

    /// <summary>
    /// The prompt of a talking shot with one voice clip for each speaker (BRD-303): it names the pictures and only the speakers' clips
    /// ("Picture 1 is Avik, Picture 2 is Papa. Audio 1 is Avik's line, Audio 2 is Papa's line."), says who speaks and who only listens,
    /// and lists every line with who says it, in order. A listener has a picture and no clip.
    /// </summary>
    /// <param name="aSeen">What the shot shows (the planner's description).</param>
    /// <param name="aLooks">The full look of each character in the shot.</param>
    /// <param name="aPictured">The characters whose pictures are sent, in order.</param>
    /// <param name="aVoices">The speakers in the order their clips are sent.</param>
    /// <param name="aLines">Every line with who says it, in order (the words as the script gives them).</param>
    /// <param name="aLanguage">The script's language.</param>
    /// <param name="aStyle">The look chosen for the episode, or null.</param>
    /// <param name="aCamera">The planner's camera words, or null for a medium close-up.</param>
    /// <param name="aWide">True for the slow wide shot that opens a place.</param>
    /// <returns>The prompt.</returns>
    public static string ShotPrompt(string aSeen, IReadOnlyList<(string Name, string Look)> aLooks, IReadOnlyList<string> aPictured, IReadOnlyList<ShotVoice> aVoices, IReadOnlyList<(string By, string Words)> aLines, string? aLanguage, string? aStyle, string? aCamera = null, bool aWide = false, string? aFilmDirection = null)
    {
        var vBuilder = new StringBuilder();
        vBuilder.Append("Scene: ").Append(aSeen.Trim().TrimEnd('.')).Append('.');
        if (aPictured.Count > 0)
        {
            vBuilder.Append(' ').Append(string.Join(", ", aPictured.Select((aName, aIndex) => string.Create(CultureInfo.InvariantCulture, $"Picture {aIndex + 1} is {aName}")))).Append('.');
        }

        var vClips = aVoices.Where(aVoice => aVoice.HasClip).ToList();
        if (vClips.Count > 0)
        {
            vBuilder.Append(' ').Append(string.Join(", ", vClips.Select((aVoice, aIndex) => string.Create(CultureInfo.InvariantCulture, $"Audio {aIndex + 1} is {(aVoice.OnScreen ? aVoice.Name : "the narrator")}'s line")))).Append('.');
        }

        foreach (var (vName, vLook) in aLooks)
        {
            vBuilder.Append(' ').Append(vName).Append(" is ").Append(vLook.Trim().TrimEnd('.')).Append('.');
        }

        vBuilder.Append('\n');
        var vLanguage = string.IsNullOrWhiteSpace(aLanguage) ? "Hindi" : aLanguage.Trim();
        vBuilder.Append("Action: ");
        if (aPictured.Count > 0)
        {
            vBuilder.Append("keep each person's face, hair and clothes exactly as in their picture. ");
        }

        var vSpeakers = aVoices.Where(aVoice => aVoice.OnScreen).ToList();
        if (aVoices.Count == 0)
        {
            vBuilder.Append(aWide ? "No one speaks; everyone moves slowly and naturally.\n" : "No one speaks; small natural movements.\n");
        }
        else
        {
            foreach (var vSpeaker in vSpeakers)
            {
                var vClip = vClips.FindIndex(aVoice => aVoice.Name.Equals(vSpeaker.Name, StringComparison.OrdinalIgnoreCase));
                vBuilder.Append(vSpeaker.Name).Append(vClip >= 0
                    ? string.Create(CultureInfo.InvariantCulture, $" speaks, lips matching the voice in Audio {vClip + 1}, natural expressions and small hand movements. ")
                    : " speaks the written line, lips matching it. ");
            }

            foreach (var vOther in aPictured.Where(aName => !vSpeakers.Any(aVoice => aVoice.Name.Equals(aName, StringComparison.OrdinalIgnoreCase))))
            {
                vBuilder.Append(vOther).Append(" listens with the mouth closed. ");
            }

            if (vClips.Count > 1)
            {
                // The clips are conditions on one timeline, so say plainly that they come one after the other and never together.
                vBuilder.Append("They speak one after the other, never together: ").Append(string.Join(", then ", vClips.Select((aVoice, aIndex) => string.Create(CultureInfo.InvariantCulture, $"{(aVoice.OnScreen ? aVoice.Name : "the narrator")} says Audio {aIndex + 1}")))).Append(", and each stays silent, mouth closed, until the one before has finished. ");
            }

            if (aVoices.Any(aVoice => !aVoice.OnScreen))
            {
                vBuilder.Append("A narrator's voice is heard off screen; no one shown moves their lips to it. ");
            }

            vBuilder.Append('\n');
        }

        if (aFilmDirection is not null)
            vBuilder.Append(aFilmDirection);
        else
        {
            vBuilder.Append("Camera: ").Append(string.IsNullOrWhiteSpace(aCamera) ? "medium close-up, face large in the frame" : aCamera.Trim().TrimEnd('.'))
                .Append(aWide ? ", eye level, slow steady movement.\n" : ", eye level, stable framing, shallow depth of field, never a wide shot.\n");
            vBuilder.Append("Look: realistic, well-lit, good-looking Indian web series, natural skin tones, soft key light.");
        }
        if (!string.IsNullOrWhiteSpace(aStyle))
        {
            vBuilder.Append(' ').Append(aStyle.Trim().TrimEnd('.')).Append('.');
        }

        vBuilder.Append('\n');
        if (aVoices.Count == 0)
        {
            vBuilder.Append("Audio: quiet room tone, no speech, no music.");
        }
        else
        {
            vBuilder.Append("Lines in order: ").Append(string.Join(" ", aLines.Select(aLine => $"{aLine.By} says \"{aLine.Words.Replace('"', '\'')}\".")));
            vBuilder.Append($"\nAudio: the {vLanguage} words of each audio exactly as its line, each person speaks only their own line, clear voices, quiet room tone, no music.");
        }

        return vBuilder.ToString();
    }
}
