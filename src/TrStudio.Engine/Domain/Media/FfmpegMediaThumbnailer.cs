using TrStudio.Engine.Domain.Video;

namespace TrStudio.Engine.Domain.Media;

/// <summary>The ffmpeg <see cref="IMediaThumbnailer"/> used by the test host and the unit tests (REQ-UI-120).</summary>
public sealed class FfmpegMediaThumbnailer : IMediaThumbnailer
{
    private readonly IFfmpegRunner objFfmpeg;

    /// <summary>Initialises the thumbnailer.</summary>
    /// <param name="aFfmpeg">The ffmpeg runner.</param>
    public FfmpegMediaThumbnailer(IFfmpegRunner aFfmpeg) => objFfmpeg = aFfmpeg;

    /// <inheritdoc />
    public string Name => "ffmpeg";

    /// <inheritdoc />
    public bool IsAvailable => objFfmpeg.IsAvailable;

    /// <inheritdoc />
    public async Task<bool> WriteThumbnailAsync(string aSourcePath, bool aIsVideo, string aOutputPath, int aMaxEdge, CancellationToken aCancellationToken = default)
    {
        if (!IsAvailable || !File.Exists(aSourcePath))
        {
            return false;
        }

        var vScale = $"scale='min({aMaxEdge},iw)':'min({aMaxEdge},ih)':force_original_aspect_ratio=decrease:force_divisible_by=2";
        // A frame half a second in (clips often open on black); a clip shorter than that gives its first frame.
        string[] vSeeks = aIsVideo ? new[] { "-ss 0.5 ", string.Empty } : new[] { string.Empty };
        foreach (var vSeek in vSeeks)
        {
            var vRun = await objFfmpeg.RunAsync($"-y {vSeek}-i \"{aSourcePath}\" -frames:v 1 -vf \"{vScale}\" -q:v 4 \"{aOutputPath}\"", aCancellationToken).ConfigureAwait(false);
            if (vRun.Succeeded && File.Exists(aOutputPath) && new FileInfo(aOutputPath).Length > 0)
            {
                return true;
            }
        }

        return false;
    }
}
