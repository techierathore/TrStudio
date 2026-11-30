using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Video;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// The ffmpeg <see cref="IEpisodeComposer"/> for the test host and the unit tests (BRD-263): each clip is
/// cut to its seconds and scaled to fill the frame (cropped, never stretched) with its own sound (silence
/// when it has none); a card is black for its seconds. Words are drawn only when this ffmpeg has its text
/// filter (<c>drawtext</c>); the Mac app's AVFoundation composer always draws them.
/// </summary>
public sealed class FfmpegEpisodeComposer : IEpisodeComposer
{
    private readonly IFfmpegRunner objFfmpeg;
    private readonly ILogger<FfmpegEpisodeComposer> objLogger;
    private readonly Lazy<Task<bool>> objHasText;

    /// <summary>Initialises the composer.</summary>
    /// <param name="aFfmpeg">The ffmpeg runner.</param>
    /// <param name="aLogger">The logger.</param>
    public FfmpegEpisodeComposer(IFfmpegRunner aFfmpeg, ILogger<FfmpegEpisodeComposer> aLogger)
    {
        objFfmpeg = aFfmpeg;
        objLogger = aLogger;
        objHasText = new Lazy<Task<bool>>(async () =>
        {
            var vRun = await objFfmpeg.RunAsync("-hide_banner -filters").ConfigureAwait(false);
            return vRun.Available && vRun.StdErr.Contains("drawtext", StringComparison.Ordinal);
        });
    }

    /// <inheritdoc />
    public string Name => "ffmpeg";

    /// <inheritdoc />
    public bool IsAvailable => objFfmpeg.IsAvailable;

    /// <inheritdoc />
    public async Task<EpisodeComposeResult> ComposeAsync(EpisodeComposition aComposition, CancellationToken aCancellationToken = default)
    {
        if (!IsAvailable)
        {
            return new EpisodeComposeResult(false, 0, 0, 0, "ffmpeg is not installed on this computer, so the episode cannot be joined here.");
        }

        if (aComposition.Segments.Count == 0)
        {
            return new EpisodeComposeResult(false, 0, 0, 0, "There is nothing to join.");
        }

        var vText = await objHasText.Value.ConfigureAwait(false);
        var vWidth = aComposition.Width;
        var vHeight = aComposition.Height;
        var vArgs = new StringBuilder("-y ");
        var vFilter = new StringBuilder();
        var vInput = 0;
        for (var vIndex = 0; vIndex < aComposition.Segments.Count; vIndex++)
        {
            var vSegment = aComposition.Segments[vIndex];
            var vSeconds = vSegment.Seconds.ToString("0.###", CultureInfo.InvariantCulture);
            if (vSegment.ClipPath is { } vPath)
            {
                vArgs.Append(CultureInfo.InvariantCulture, $"-t {vSeconds} -i \"{vPath}\" ");
                var vClipInput = vInput++;
                vArgs.Append(CultureInfo.InvariantCulture, $"-f lavfi -t {vSeconds} -i anullsrc=r=44100:cl=stereo ");
                var vSilence = vInput++;
                vFilter.Append(CultureInfo.InvariantCulture,
                    $"[{vClipInput}:v]scale={vWidth}:{vHeight}:force_original_aspect_ratio=increase,crop={vWidth}:{vHeight},setsar=1,fps=30,format=yuv420p[v{vIndex}];");
                var vHasAudio = await HasAudioAsync(vPath, aCancellationToken).ConfigureAwait(false);
                var vAudioSource = vHasAudio ? $"[{vClipInput}:a]aresample=44100," : $"[{vSilence}:a]";
                vFilter.Append(vAudioSource).Append(CultureInfo.InvariantCulture, $"aformat=sample_fmts=fltp:channel_layouts=stereo[a{vIndex}];");
            }
            else
            {
                vArgs.Append(CultureInfo.InvariantCulture, $"-f lavfi -t {vSeconds} -i color=c=black:s={vWidth}x{vHeight}:r=30 ");
                var vCard = vInput++;
                vArgs.Append(CultureInfo.InvariantCulture, $"-f lavfi -t {vSeconds} -i anullsrc=r=44100:cl=stereo ");
                var vSilence = vInput++;
                var vDraw = vText && !string.IsNullOrWhiteSpace(vSegment.CardText)
                    ? $",drawtext=text='{Escape(vSegment.CardText!)}':fontcolor=white:fontsize={vHeight / 18}:x=(w-text_w)/2:y=(h-text_h)/2"
                    : string.Empty;
                vFilter.Append(CultureInfo.InvariantCulture, $"[{vCard}:v]setsar=1,format=yuv420p{vDraw}[v{vIndex}];");
                vFilter.Append(CultureInfo.InvariantCulture, $"[{vSilence}:a]aformat=sample_fmts=fltp:channel_layouts=stereo[a{vIndex}];");
            }
        }

        for (var vIndex = 0; vIndex < aComposition.Segments.Count; vIndex++)
        {
            vFilter.Append(CultureInfo.InvariantCulture, $"[v{vIndex}][a{vIndex}]");
        }

        vFilter.Append(CultureInfo.InvariantCulture, $"concat=n={aComposition.Segments.Count}:v=1:a=1[joined][outa]");
        var vLast = "joined";
        if (vText)
        {
            var vStep = 0;
            foreach (var vOverlay in aComposition.Overlays.Where(aOverlay => aOverlay.Kind != "card"))
            {
                var vY = vOverlay.Kind == "caption" ? "h-text_h-h/12" : "h/12";
                vFilter.Append(CultureInfo.InvariantCulture,
                    $";[{vLast}]drawtext=text='{Escape(vOverlay.Text)}':fontcolor=white:fontsize={vHeight / 20}:box=1:boxcolor=black@0.55:boxborderw=12:x=(w-text_w)/2:y={vY}:enable='between(t,{vOverlay.StartSeconds.ToString("0.###", CultureInfo.InvariantCulture)},{vOverlay.EndSeconds.ToString("0.###", CultureInfo.InvariantCulture)})'[t{vStep}]");
                vLast = $"t{vStep++}";
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(aComposition.OutputPath)!);
        vArgs.Append(CultureInfo.InvariantCulture, $"-filter_complex \"{vFilter}\" -map \"[{vLast}]\" -map \"[outa]\" -c:a aac -c:v libx264 -preset veryfast -pix_fmt yuv420p -movflags +faststart \"{aComposition.OutputPath}\"");
        var vRun = await objFfmpeg.RunAsync(vArgs.ToString(), aCancellationToken).ConfigureAwait(false);
        if (!vRun.Succeeded || !File.Exists(aComposition.OutputPath))
        {
            objLogger.LogWarning("ffmpeg episode join failed (exit {ExitCode})", vRun.ExitCode);
            return new EpisodeComposeResult(false, 0, 0, 0, "The shots could not be joined.");
        }

        var vTotal = aComposition.Segments.Sum(aSegment => aSegment.Seconds);
        return new EpisodeComposeResult(true, vTotal, vWidth, vHeight, null);
    }

    private async Task<bool> HasAudioAsync(string aPath, CancellationToken aCancellationToken)
    {
        var vRun = await objFfmpeg.RunAsync($"-hide_banner -i \"{aPath}\"", aCancellationToken).ConfigureAwait(false);
        return vRun.StdErr.Contains("Audio:", StringComparison.Ordinal);
    }

    private static string Escape(string aText)
        => aText.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("'", "’", StringComparison.Ordinal)
            .Replace(":", "\\:", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("\"", "”", StringComparison.Ordinal);
}
