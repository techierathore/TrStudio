namespace TrStudio.Engine.Domain.Episodes;

/// <summary>One stretch of the finished video: a made clip cut to its seconds, or a card of text on black.</summary>
/// <param name="ClipPath">The clip's file, or null for a card.</param>
/// <param name="Seconds">How long the stretch runs (a clip is cut to this; a shorter clip runs its own length).</param>
/// <param name="CardText">The card's words, or null for a clip.</param>
public sealed record EpisodeSegment(string? ClipPath, double Seconds, string? CardText)
{
    /// <summary>A made clip.</summary>
    public static EpisodeSegment Clip(string aPath, double aSeconds) => new(aPath, aSeconds, null);

    /// <summary>A card of text on black.</summary>
    public static EpisodeSegment Card(string aText, double aSeconds) => new(null, aSeconds, aText);

    /// <summary>A still picture shown for its seconds, without sound (the closing picture of Cartoon reels, BRD-342).</summary>
    public static EpisodeSegment Still(string aPicturePath, double aSeconds) => new(null, aSeconds, null) { PicturePath = aPicturePath };

    /// <summary>The still picture's file, or null for a clip or a card.</summary>
    public string? PicturePath { get; init; }

    /// <summary>True when the clip's own sound is left out, because the whole film's sound comes as one voice track (BRD-342).</summary>
    public bool Muted { get; init; }
}

/// <summary>A spoken line placed in the finished video: its WAV file and where it starts (Local, BRD-284).</summary>
/// <param name="AudioPath">The WAV file.</param>
/// <param name="StartSeconds">Where it starts, from the start of the finished video (the start of its shot).</param>
public sealed record EpisodeVoice(string AudioPath, double StartSeconds);

/// <summary>
/// The tune under the whole episode (REQ-UI-188): quiet all through, quieter still while someone speaks, faded in at the start and out at the end.
/// </summary>
/// <param name="AudioPath">The tune's file.</param>
/// <param name="Speech">The stretches of the finished video where someone speaks, in seconds from its start.</param>
public sealed record EpisodeMusic(string AudioPath, IReadOnlyList<(double Start, double End)> Speech)
{
    /// <summary>How loud the tune is when nobody speaks (1 is its own level).</summary>
    public const double Level = 0.14;

    /// <summary>How loud it is while someone speaks.</summary>
    public const double Ducked = 0.04;

    /// <summary>Seconds the tune fades in at the start.</summary>
    public const double FadeInSeconds = 1.5;

    /// <summary>Seconds the tune fades out at the end.</summary>
    public const double FadeOutSeconds = 2.5;

    /// <summary>The tune's loudness at a second of the finished video (before the fades).</summary>
    /// <param name="aSeconds">The second.</param>
    /// <returns>The loudness.</returns>
    public double LevelAt(double aSeconds) => Speech.Any(aSpan => aSeconds >= aSpan.Start && aSeconds < aSpan.End) ? Ducked : Level;

    /// <summary>Seconds the tune takes to go down before a line and come back after it.</summary>
    public const double DuckSeconds = 0.3;

    /// <summary>The loudness as straight ramps over the whole file: fade in, level, down for each stretch of speech, level, fade out (for a player that sets volume in ramps).</summary>
    /// <param name="aTotalSeconds">The finished file's length.</param>
    /// <returns>Each ramp: start, end, loudness at its start and at its end.</returns>
    public IReadOnlyList<(double Start, double End, double From, double To)> Ramps(double aTotalSeconds)
    {
        var vRamps = new List<(double Start, double End, double From, double To)>();
        var vFadeIn = Math.Min(FadeInSeconds, aTotalSeconds / 2);
        var vFadeOutAt = Math.Max(vFadeIn, aTotalSeconds - FadeOutSeconds);
        var vAt = 0.0;
        var vLevel = 0.0;
        void RampTo(double aEnd, double aTo)
        {
            aEnd = Math.Clamp(aEnd, vAt, aTotalSeconds);
            if (aEnd > vAt)
            {
                vRamps.Add((vAt, aEnd, vLevel, aTo));
                vAt = aEnd;
            }

            vLevel = aTo;
        }

        void HoldUntil(double aEnd)
        {
            aEnd = Math.Clamp(aEnd, vAt, aTotalSeconds);
            if (aEnd > vAt)
            {
                vRamps.Add((vAt, aEnd, vLevel, vLevel));
                vAt = aEnd;
            }
        }

        RampTo(vFadeIn, Level);
        foreach (var vSpan in Speech.Where(aSpan => aSpan.End > vFadeIn && aSpan.Start < vFadeOutAt).OrderBy(aSpan => aSpan.Start))
        {
            HoldUntil(vSpan.Start - DuckSeconds);
            RampTo(vAt + DuckSeconds, Ducked);
            HoldUntil(Math.Min(vSpan.End, vFadeOutAt));
            RampTo(vAt + DuckSeconds, Level);
        }

        HoldUntil(vFadeOutAt);
        RampTo(aTotalSeconds, 0);
        return vRamps;
    }
}

/// <summary>What the finished video is made of (BRD-263).</summary>
/// <param name="Segments">The stretches, in order: the hook card, the clips, the closing card.</param>
/// <param name="Overlays">Text drawn over clips: on-screen text, and captions when asked. Cards draw their own words.</param>
/// <param name="Width">The finished width (1920 horizontal, 1080 vertical).</param>
/// <param name="Height">The finished height.</param>
/// <param name="OutputPath">Where the MP4 is written.</param>
/// <param name="Voices">Spoken lines mixed in at their start (Local); null or empty for none. A line never runs past its shot, so none is cut.</param>
/// <param name="Music">The tune under the whole file (Local, REQ-UI-188); null for none.</param>
public sealed record EpisodeComposition(IReadOnlyList<EpisodeSegment> Segments, IReadOnlyList<EpisodeOverlay> Overlays, int Width, int Height, string OutputPath, IReadOnlyList<EpisodeVoice>? Voices = null, EpisodeMusic? Music = null);

/// <summary>The finished file's facts.</summary>
/// <param name="Ok">Whether the MP4 was written.</param>
/// <param name="DurationSeconds">Its length.</param>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height.</param>
/// <param name="Problem">Why it failed, in plain words.</param>
public sealed record EpisodeComposeResult(bool Ok, double DurationSeconds, int Width, int Height, string? Problem);

/// <summary>
/// Joins an episode on this computer (BRD-263): every clip scaled to fill the frame (cropped, never
/// stretched), cut to its shot's seconds, with its own sound; the hook and closing line as cards on black;
/// on-screen text and captions drawn low on the picture, big enough to read on a phone. The Mac app uses
/// AVFoundation (allowed in the sandbox); the test host uses ffmpeg.
/// </summary>
public interface IEpisodeComposer
{
    /// <summary>What does the joining, for messages.</summary>
    string Name { get; }

    /// <summary>Whether it can run on this computer.</summary>
    bool IsAvailable { get; }

    /// <summary>Writes the finished MP4.</summary>
    /// <param name="aComposition">What it is made of.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The outcome.</returns>
    Task<EpisodeComposeResult> ComposeAsync(EpisodeComposition aComposition, CancellationToken aCancellationToken = default);
}
