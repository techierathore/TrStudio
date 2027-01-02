using System.Globalization;
using System.Text.RegularExpressions;
using TrStudio.Engine.Domain.Video;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>What a video file holds when it is opened.</summary>
/// <param name="Ok">Whether it could be opened.</param>
/// <param name="Seconds">Its length.</param>
/// <param name="Width">The picture's width, 0 without a picture.</param>
/// <param name="Height">The picture's height.</param>
/// <param name="HasSound">Whether it has a sound track.</param>
public sealed record CartoonFileFacts(bool Ok, double Seconds, int Width, int Height, bool HasSound);

/// <summary>Opens and measures video files and reads their sound: AVFoundation in the Mac app, ffmpeg in the test host.</summary>
public interface ICartoonMedia
{
    /// <summary>Opens a video and measures it.</summary>
    /// <param name="aPath">The file.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>Its facts.</returns>
    Task<CartoonFileFacts> MeasureAsync(string aPath, CancellationToken aCancellationToken = default);

    /// <summary>Reads the sound of a video or sound file.</summary>
    /// <param name="aPath">The file.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The sound, or null when the file has none.</returns>
    Task<CartoonTrack?> ReadSoundAsync(string aPath, CancellationToken aCancellationToken = default);

    /// <summary>Reads every picture of a clip: small grey copies to judge its movement by, and its very last picture in full.</summary>
    /// <param name="aPath">The clip.</param>
    /// <param name="aWidth">The width of the small copies; the clip's own shape is not kept.</param>
    /// <param name="aHeight">Their height.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The pictures; null when the clip cannot be opened.</returns>
    Task<CartoonFrames?> FramesAsync(string aPath, int aWidth, int aHeight, CancellationToken aCancellationToken = default);
}

/// <summary>The pictures of a clip.</summary>
/// <param name="Small">A small grey copy of every picture in order, as PNG bytes.</param>
/// <param name="Last">The last picture in its own size, as PNG bytes.</param>
public sealed record CartoonFrames(IReadOnlyList<byte[]> Small, byte[] Last);

/// <summary>The ffmpeg <see cref="ICartoonMedia"/> for the test host and the unit tests.</summary>
public sealed partial class FfmpegCartoonMedia : ICartoonMedia
{
    private readonly IFfmpegRunner objFfmpeg;

    /// <summary>Initialises the reader.</summary>
    /// <param name="aFfmpeg">The ffmpeg runner.</param>
    public FfmpegCartoonMedia(IFfmpegRunner aFfmpeg) => objFfmpeg = aFfmpeg;

    /// <inheritdoc />
    public async Task<CartoonFileFacts> MeasureAsync(string aPath, CancellationToken aCancellationToken = default)
    {
        var vSaid = (await objFfmpeg.RunAsync($"-hide_banner -i \"{aPath}\" -map 0 -c copy -f null -", aCancellationToken).ConfigureAwait(false)).StdErr;
        var vLength = Length().Match(vSaid);
        var vSize = Size().Match(vSaid);
        if (!vLength.Success)
        {
            return new CartoonFileFacts(false, 0, 0, 0, false);
        }

        var vSeconds = (int.Parse(vLength.Groups[1].Value, CultureInfo.InvariantCulture) * 3600) + (int.Parse(vLength.Groups[2].Value, CultureInfo.InvariantCulture) * 60)
            + double.Parse(vLength.Groups[3].Value, CultureInfo.InvariantCulture);
        return new CartoonFileFacts(true, vSeconds,
            vSize.Success ? int.Parse(vSize.Groups[1].Value, CultureInfo.InvariantCulture) : 0,
            vSize.Success ? int.Parse(vSize.Groups[2].Value, CultureInfo.InvariantCulture) : 0,
            vSaid.Contains("Audio:", StringComparison.Ordinal));
    }

    /// <inheritdoc />
    public async Task<CartoonFrames?> FramesAsync(string aPath, int aWidth, int aHeight, CancellationToken aCancellationToken = default)
    {
        var vFolder = Directory.CreateTempSubdirectory("trstudio-frames-").FullName;
        try
        {
            var vLast = Path.Combine(vFolder, "last.png");
            await objFfmpeg.RunAsync(string.Create(CultureInfo.InvariantCulture, $"-y -v error -i \"{aPath}\" -map 0:v:0 -fps_mode passthrough -vf scale={aWidth}:{aHeight},format=gray \"{Path.Combine(vFolder, "f%06d.png")}\""), aCancellationToken).ConfigureAwait(false);
            // Each picture of the last half second is written over the one before, so the very last one stays.
            await objFfmpeg.RunAsync($"-y -v error -sseof -0.5 -i \"{aPath}\" -map 0:v:0 -fps_mode passthrough -update 1 \"{vLast}\"", aCancellationToken).ConfigureAwait(false);
            var vSmall = new List<byte[]>();
            foreach (var vFile in Directory.GetFiles(vFolder, "f*.png").Order(StringComparer.Ordinal))
            {
                vSmall.Add(await File.ReadAllBytesAsync(vFile, aCancellationToken).ConfigureAwait(false));
            }

            return vSmall.Count == 0 || !File.Exists(vLast) ? null : new CartoonFrames(vSmall, await File.ReadAllBytesAsync(vLast, aCancellationToken).ConfigureAwait(false));
        }
        finally
        {
            Directory.Delete(vFolder, true);
        }
    }

    /// <inheritdoc />
    public async Task<CartoonTrack?> ReadSoundAsync(string aPath, CancellationToken aCancellationToken = default)
    {
        var vRaw = Path.Combine(Path.GetTempPath(), $"trstudio-sound-{Guid.NewGuid():N}.raw");
        try
        {
            var vRun = await objFfmpeg.RunAsync($"-y -v error -i \"{aPath}\" -vn -ac 2 -ar {CartoonTrack.Rate} -f f32le \"{vRaw}\"", aCancellationToken).ConfigureAwait(false);
            if (!vRun.Succeeded || !File.Exists(vRaw))
            {
                return null;
            }

            var vBytes = await File.ReadAllBytesAsync(vRaw, aCancellationToken).ConfigureAwait(false);
            var vSamples = new float[vBytes.Length / 8 * 2];
            Buffer.BlockCopy(vBytes, 0, vSamples, 0, vSamples.Length * 4);
            return new CartoonTrack(vSamples);
        }
        finally
        {
            File.Delete(vRaw);
        }
    }

    [GeneratedRegex(@"Duration: (\d+):(\d+):(\d+(?:\.\d+)?)")]
    private static partial Regex Length();

    [GeneratedRegex(@"Video:.*?\b(\d{2,5})x(\d{2,5})\b")]
    private static partial Regex Size();
}
