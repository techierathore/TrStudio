using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// The pure rules of Make episode on Local (owner brief of 2 Dec 2026, BRD-279 to BRD-284): the clip size, how many
/// frames one call may ask for, how a long shot is split into calls, which character's picture a shot starts from,
/// whose voice speaks a line, and the keys that name each step so a stopped run carries on without remaking anything.
/// </summary>
public static class LocalEpisodePlan
{
    /// <summary>Where the clips of a horizontal episode start (the finished file is still 1920 by 1080).</summary>
    public const int ClipWidth = 1280;

    /// <summary>The height of a horizontal clip.</summary>
    public const int ClipHeight = 704;

    /// <summary>Frames in one second of a clip.</summary>
    public const int FramesPerSecond = 24;

    /// <summary>The most frames one call asks for (about 5 seconds).</summary>
    public const int MaxFramesPerCall = 121;

    /// <summary>The longest stretch one call covers, in seconds.</summary>
    public const int MaxSecondsPerCall = (MaxFramesPerCall - 1) / FramesPerSecond;

    /// <summary>The keep-the-face sentence added to every shot picture's prompt.</summary>
    public const string KeepFaceSentence = "Keep this person's face, hair and clothes exactly.";

    /// <summary>The voice of a voice-over in a shot that shows nobody.</summary>
    public const string NarratorVoice = "narrator";

    /// <summary>What is said when the voice at the address on Hardware and Setup does not answer: TrStudio's own voice needs no start.</summary>
    public const string StartVoiceHint = "This way uses the voice at the address on Hardware and Setup. To use TrStudio's own voice, which starts by itself, choose \"This Mac: made by TrStudio itself\".";

    /// <summary>What to say when no line can be spoken: the app's own voice says it itself; the address is named only when a voice was asked there.</summary>
    /// <param name="aHealth">How the voice stands.</param>
    /// <returns>One or two sentences.</returns>
    public static string VoiceProblem(TrStudio.Engine.Providers.LocalVoice.LocalVoiceHealth aHealth) => aHealth.IsOwn ? aHealth.Message : $"{aHealth.Message} {StartVoiceHint}";

    /// <summary>The words shown on a take while ComfyUI is busy with another job.</summary>
    public const string WaitingNote = "Waiting for ComfyUI";

    /// <summary>The size clips are asked at: 1280 by 704, or 704 by 1280 for a vertical episode.</summary>
    /// <param name="aOrientation">horizontal or vertical.</param>
    /// <returns>The width and height in pixels.</returns>
    public static (int Width, int Height) ClipSize(string? aOrientation)
        => EpisodeOrientation.Normalise(aOrientation) == EpisodeOrientation.Vertical ? (ClipHeight, ClipWidth) : (ClipWidth, ClipHeight);

    /// <summary>The size as a run keeps it, e.g. <c>1280x704</c>.</summary>
    /// <param name="aOrientation">horizontal or vertical.</param>
    /// <returns>The text.</returns>
    public static string ClipSizeText(string? aOrientation)
    {
        var (vWidth, vHeight) = ClipSize(aOrientation);
        return string.Create(CultureInfo.InvariantCulture, $"{vWidth}x{vHeight}");
    }

    /// <summary>The frames a call asks for to cover some seconds: seconds times 24 plus 1, rounded up to a multiple of 4 plus 1, at most 121.</summary>
    /// <param name="aSeconds">The seconds to cover (at most 5 for one call).</param>
    /// <returns>The frame count.</returns>
    public static int Frames(int aSeconds)
    {
        var vWanted = (Math.Max(1, aSeconds) * FramesPerSecond) + 1;
        var vRounded = (int)Math.Ceiling((vWanted - 1) / 4d) * 4;
        return Math.Min(MaxFramesPerCall, vRounded + 1);
    }

    /// <summary>The calls of a shot: every call covers at most 5 seconds; a longer shot is several calls, joined in order.</summary>
    /// <param name="aSeconds">The shot's seconds.</param>
    /// <returns>Each call's seconds and frames, in order.</returns>
    public static IReadOnlyList<(int Seconds, int Frames)> Parts(int aSeconds)
    {
        var vParts = new List<(int Seconds, int Frames)>();
        var vLeft = Math.Max(1, aSeconds);
        while (vLeft > 0)
        {
            var vTake = Math.Min(MaxSecondsPerCall, vLeft);
            vParts.Add((vTake, Frames(vTake)));
            vLeft -= vTake;
        }

        return vParts;
    }

    /// <summary>A shot's length once its spoken line is known: the script's seconds, or the speech rounded up when that is longer.</summary>
    /// <param name="aScriptSeconds">The seconds the script gives.</param>
    /// <param name="aSpeechSeconds">The length of the spoken line, or null when the shot has no voice.</param>
    /// <returns>The shot's seconds.</returns>
    public static int ShotSeconds(int aScriptSeconds, decimal? aSpeechSeconds)
        => aSpeechSeconds is { } vSpeech && vSpeech > 0 ? Math.Max(aScriptSeconds, (int)Math.Ceiling(vSpeech)) : aScriptSeconds;

    /// <summary>The character whose picture a shot starts from: who speaks when on screen, else the first character; null when nobody is shown.</summary>
    /// <param name="aShot">The shot.</param>
    /// <returns>The name, or null.</returns>
    public static string? ReferenceCharacter(EpisodeShotInfo aShot)
    {
        if (aShot.Characters.Count == 0)
        {
            return null;
        }

        var vSpeaker = aShot.SpokenBy?.Trim();
        return !string.IsNullOrEmpty(vSpeaker) && aShot.Characters.FirstOrDefault(aName => string.Equals(aName, vSpeaker, StringComparison.OrdinalIgnoreCase)) is { } vOnScreen
            ? vOnScreen
            : aShot.Characters[0];
    }

    /// <summary>The voice key of a shot's line: the speaker's name in lower case; a voice-over uses the first character shown, else the narrator.</summary>
    /// <param name="aShot">The shot.</param>
    /// <returns>The voice key.</returns>
    public static string VoiceKey(EpisodeShotInfo aShot)
    {
        var vBy = aShot.SpokenBy?.Trim();
        if (!string.IsNullOrEmpty(vBy) && !vBy.Equals("voice-over", StringComparison.OrdinalIgnoreCase))
        {
            return vBy.ToLowerInvariant();
        }

        return aShot.Characters.Count > 0 ? aShot.Characters[0].Trim().ToLowerInvariant() : NarratorVoice;
    }

    /// <summary>The language code the voice server is told for the script's language ("Hindi" is "hi").</summary>
    /// <param name="aLanguage">The script's language.</param>
    /// <returns>A two-letter code; "en" when unknown.</returns>
    public static string LanguageCode(string? aLanguage) => (aLanguage ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        // Bhojpuri and its kin are heard as Hindi, the nearest language the voice and the speech check know (REQ-UI-189).
        "hindi" or "hinglish" or "bhojpuri" or "maithili" or "awadhi" or "magahi" or "braj" or "chhattisgarhi" or "rajasthani" or "haryanvi" => "hi",
        "english" => "en",
        "marathi" => "mr",
        "bengali" or "bangla" => "bn",
        "tamil" => "ta",
        "telugu" => "te",
        "gujarati" => "gu",
        "kannada" => "kn",
        "malayalam" => "ml",
        "punjabi" => "pa",
        "urdu" => "ur",
        _ => "en"
    };

    /// <summary>A fixed seed made from a name, the same every time (so a character's voice and picture hold).</summary>
    /// <param name="aText">The name or key.</param>
    /// <returns>A positive seed.</returns>
    public static long StableSeed(string aText)
    {
        var vHash = SHA256.HashData(Encoding.UTF8.GetBytes((aText ?? string.Empty).ToLowerInvariant()));
        return BitConverter.ToUInt32(vHash, 0) & 0x7FFFFFFF;
    }

    /// <summary>The key of a character's picture step.</summary>
    /// <param name="aName">The character.</param>
    /// <returns>The key.</returns>
    public static string CharacterKey(string aName) => "char:" + aName.ToLowerInvariant();

    /// <summary>The key of a shot's spoken line.</summary>
    /// <param name="aShot">The shot number.</param>
    /// <returns>The key.</returns>
    public static string VoiceStep(int aShot) => string.Create(CultureInfo.InvariantCulture, $"voice:{aShot}");

    /// <summary>The key of a shot's picture.</summary>
    /// <param name="aShot">The shot number.</param>
    /// <returns>The key.</returns>
    public static string ShotPictureStep(int aShot) => string.Create(CultureInfo.InvariantCulture, $"shotpic:{aShot}");

    /// <summary>The key of one call of a shot's clip.</summary>
    /// <param name="aShot">The shot number.</param>
    /// <param name="aPart">The call's place in the shot, from 1.</param>
    /// <returns>The key.</returns>
    public static string ClipStep(int aShot, int aPart) => string.Create(CultureInfo.InvariantCulture, $"clip:{aShot}:{aPart}");

    /// <summary>The length in seconds of a WAV file, read from its header; 0 when it is not a plain PCM WAV.</summary>
    /// <param name="aWav">The bytes.</param>
    /// <returns>The seconds.</returns>
    public static double WavSeconds(byte[] aWav)
    {
        if (aWav.Length < 44 || aWav[0] != (byte)'R' || aWav[1] != (byte)'I' || aWav[2] != (byte)'F' || aWav[3] != (byte)'F')
        {
            return 0;
        }

        var vByteRate = BitConverter.ToInt32(aWav, 28);
        return vByteRate <= 0 ? 0 : (aWav.Length - 44d) / vByteRate;
    }

    /// <summary>
    /// Every step still to make on Local, in the order they are made: each character's picture, each spoken line, then for each
    /// shot its picture and the calls of its clip. A step already made (its key is in <paramref name="aDone"/>) is not listed.
    /// </summary>
    /// <param name="aScript">The script with the one part.</param>
    /// <param name="aPart">The part.</param>
    /// <param name="aVoice">Whether spoken lines are made into speech.</param>
    /// <param name="aPicturesKept">The characters that already have a picture.</param>
    /// <param name="aDone">The keys of the steps already made.</param>
    /// <returns>The keys and what each makes, in words.</returns>
    /// <param name="aFilm">Whether the talking shots are film shots (one clip per shot from the character's picture, no shot picture).</param>
    public static IReadOnlyList<(string Key, string Label)> Steps(EpisodeScriptFile aScript, EpisodePartInfo aPart, bool aVoice, IReadOnlySet<string> aPicturesKept, IReadOnlySet<string> aDone, bool aFilm = false)
    {
        var vSteps = new List<(string Key, string Label)>();
        var vShots = aPart.Shots.Where(aShot => aShot.Seconds > 0).ToList();
        foreach (var vName in vShots.SelectMany(aShot => aShot.Characters).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var vInfo = aScript.Characters.FirstOrDefault(aCharacter => string.Equals(aCharacter.Name, vName, StringComparison.OrdinalIgnoreCase));
            if (vInfo is { Look.Length: > 0 } && !aPicturesKept.Contains(vInfo.Name))
            {
                vSteps.Add((CharacterKey(vInfo.Name), $"{vInfo.Name}'s picture"));
            }
        }

        if (aVoice && aFilm)
        {
            // REQ-FN-155: a voice clip for each speaker of a shot (the first speaker's is the shot's own voice step); none for a listener.
            foreach (var vShot in vShots.Where(aShot => aShot.Spoken.Length > 0))
            {
                var vSpeakers = ShotDirection.Speakers(vShot);
                for (var vIndex = 1; vIndex <= Math.Max(1, vSpeakers.Count); vIndex++)
                {
                    var vKey = LocalEpisodeMaker.SpeakerVoiceStep(vShot.ShotNumber, vIndex);
                    if (!aDone.Contains(vKey))
                    {
                        vSteps.Add((vKey, vSpeakers.Count > 1 ? $"Shot {vShot.ShotNumber} voice ({vSpeakers[vIndex - 1].Name})" : $"Shot {vShot.ShotNumber} voice"));
                    }
                }
            }
        }

        foreach (var vShot in vShots)
        {
            if (aFilm)
            {
                if (!aDone.Contains(ClipStep(vShot.ShotNumber, 1)))
                {
                    vSteps.Add((ClipStep(vShot.ShotNumber, 1), $"Shot {vShot.ShotNumber} clip (ComfyUI)"));
                }

                continue;
            }

            if (!aDone.Contains(ShotPictureStep(vShot.ShotNumber)))
            {
                vSteps.Add((ShotPictureStep(vShot.ShotNumber), $"Shot {vShot.ShotNumber} picture"));
            }

            var vParts = Parts(vShot.Seconds);
            for (var vIndex = 1; vIndex <= vParts.Count; vIndex++)
            {
                if (!aDone.Contains(ClipStep(vShot.ShotNumber, vIndex)))
                {
                    vSteps.Add((ClipStep(vShot.ShotNumber, vIndex), $"Shot {vShot.ShotNumber} clip"));
                }
            }
        }

        return vSteps;
    }
}
