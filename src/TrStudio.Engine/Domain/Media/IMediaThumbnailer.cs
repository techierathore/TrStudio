namespace TrStudio.Engine.Domain.Media;

/// <summary>
/// Makes a small preview picture of a stored picture or a poster frame of a stored clip, on this
/// computer (REQ-UI-120). The Mac app uses Apple's AVFoundation / UIKit (built in, allowed inside the
/// app sandbox); the test host and the unit tests use ffmpeg. Every path is a local file.
/// </summary>
public interface IMediaThumbnailer
{
    /// <summary>What does the work, for messages (e.g. "AVFoundation", "ffmpeg").</summary>
    string Name { get; }

    /// <summary>Whether this thumbnailer can run on this computer.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Writes a JPEG no wider or taller than <paramref name="aMaxEdge"/> pixels: a scaled copy of a
    /// picture, or one frame taken from near the start of a clip.
    /// </summary>
    /// <param name="aSourcePath">The stored picture or clip.</param>
    /// <param name="aIsVideo">Whether the source is a clip (a frame is taken) or a picture (it is scaled).</param>
    /// <param name="aOutputPath">Where the JPEG is written.</param>
    /// <param name="aMaxEdge">The longest edge, in pixels.</param>
    /// <param name="aCancellationToken">Token to cancel the work.</param>
    /// <returns>Whether the JPEG was written.</returns>
    Task<bool> WriteThumbnailAsync(string aSourcePath, bool aIsVideo, string aOutputPath, int aMaxEdge, CancellationToken aCancellationToken = default);
}
