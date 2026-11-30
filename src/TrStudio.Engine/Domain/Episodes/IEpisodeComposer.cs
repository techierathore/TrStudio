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
}

/// <summary>What the finished video is made of (BRD-263).</summary>
/// <param name="Segments">The stretches, in order: the hook card, the clips, the closing card.</param>
/// <param name="Overlays">Text drawn over clips: on-screen text, and captions when asked. Cards draw their own words.</param>
/// <param name="Width">The finished width (1920 horizontal, 1080 vertical).</param>
/// <param name="Height">The finished height.</param>
/// <param name="OutputPath">Where the MP4 is written.</param>
public sealed record EpisodeComposition(IReadOnlyList<EpisodeSegment> Segments, IReadOnlyList<EpisodeOverlay> Overlays, int Width, int Height, string OutputPath);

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
