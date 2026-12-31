using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Video;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// The ffmpeg <see cref="IEpisodeComposer"/> for the test host and the unit tests (BRD-263): each clip is
/// cut to its seconds and scaled to fill the frame (cropped, never stretched) with its own sound (silence
/// when it has none); a card (no longer used by Make episode, BRD-291) is black for its seconds. Words are drawn with ffmpeg's text filter (<c>drawtext</c>) when it has one,
/// else into transparent pictures laid over their seconds with the overlay filter (BRD-291); the Mac app's AVFoundation composer always draws them.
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
                var vHasAudio = !vSegment.Muted && await HasAudioAsync(vPath, aCancellationToken).ConfigureAwait(false);
                var vAudioSource = vHasAudio ? $"[{vClipInput}:a]aresample=44100," : $"[{vSilence}:a]";
                vFilter.Append(vAudioSource).Append(CultureInfo.InvariantCulture, $"aformat=sample_fmts=fltp:channel_layouts=stereo[a{vIndex}];");
            }
            else
            {
                if (vSegment.PicturePath is { } vPicturePath)
                {
                    vArgs.Append(CultureInfo.InvariantCulture, $"-loop 1 -framerate 30 -t {vSeconds} -i \"{vPicturePath}\" ");
                }
                else
                {
                    vArgs.Append(CultureInfo.InvariantCulture, $"-f lavfi -t {vSeconds} -i color=c=black:s={vWidth}x{vHeight}:r=30 ");
                }

                var vCard = vInput++;
                vArgs.Append(CultureInfo.InvariantCulture, $"-f lavfi -t {vSeconds} -i anullsrc=r=44100:cl=stereo ");
                var vSilence = vInput++;
                var vDraw = vText && !string.IsNullOrWhiteSpace(vSegment.CardText)
                    ? $",drawtext=text='{Escape(vSegment.CardText!)}':fontcolor=white:fontsize={vHeight / 18}:x=(w-text_w)/2:y=(h-text_h)/2"
                    : string.Empty;
                vFilter.Append(CultureInfo.InvariantCulture, $"[{vCard}:v]scale={vWidth}:{vHeight},setsar=1,fps=30,format=yuv420p{vDraw}[v{vIndex}];");
                vFilter.Append(CultureInfo.InvariantCulture, $"[{vSilence}:a]aformat=sample_fmts=fltp:channel_layouts=stereo[a{vIndex}];");
            }
        }

        for (var vIndex = 0; vIndex < aComposition.Segments.Count; vIndex++)
        {
            vFilter.Append(CultureInfo.InvariantCulture, $"[v{vIndex}][a{vIndex}]");
        }

        var vAudioOut = "outa";
        vFilter.Append(CultureInfo.InvariantCulture, $"concat=n={aComposition.Segments.Count}:v=1:a=1[joined][outa]");
        var vVoices = aComposition.Voices?.Where(aVoice => File.Exists(aVoice.AudioPath)).ToList() ?? new List<EpisodeVoice>();
        if (vVoices.Count > 0)
        {
            // Each spoken line is delayed to its shot's start and mixed over the clips' own sound.
            var vMix = new StringBuilder("[outa]");
            for (var vVoice = 0; vVoice < vVoices.Count; vVoice++)
            {
                vArgs.Append(CultureInfo.InvariantCulture, $"-i \"{vVoices[vVoice].AudioPath}\" ");
                var vMs = (long)Math.Round(vVoices[vVoice].StartSeconds * 1000);
                vFilter.Append(CultureInfo.InvariantCulture, $";[{vInput}:a]aresample=44100,aformat=sample_fmts=fltp:channel_layouts=stereo,adelay={vMs}|{vMs}[vo{vVoice}]");
                vInput++;
                vMix.Append(CultureInfo.InvariantCulture, $"[vo{vVoice}]");
            }

            vMix.Append(CultureInfo.InvariantCulture, $"amix=inputs={vVoices.Count + 1}:duration=first:dropout_transition=0,volume={vVoices.Count + 1}[mixed]");
            vFilter.Append(';').Append(vMix);
            vAudioOut = "mixed";
        }
        if (aComposition.Music is { } vMusic && File.Exists(vMusic.AudioPath))
        {
            // REQ-UI-188: one tune under the whole file, quiet, quieter still while someone speaks, faded in and out.
            var vTuneTotal = aComposition.Segments.Sum(aSegment => aSegment.Seconds);
            var vTuneTotalText = vTuneTotal.ToString("0.###", CultureInfo.InvariantCulture);
            vArgs.Append(CultureInfo.InvariantCulture, $"-i \"{vMusic.AudioPath}\" ");
            var vLevel = EpisodeMusic.Level.ToString("0.###", CultureInfo.InvariantCulture);
            var vDucked = EpisodeMusic.Ducked.ToString("0.###", CultureInfo.InvariantCulture);
            var vSpeaking = string.Join("+", vMusic.Speech.Select(aSpan => string.Create(CultureInfo.InvariantCulture, $"between(t,{aSpan.Start:0.###},{aSpan.End:0.###})")));
            var vVolume = vMusic.Speech.Count > 0 ? $"volume='if(gt({vSpeaking},0),{vDucked},{vLevel})':eval=frame" : $"volume={vLevel}";
            var vFadeOutAt = Math.Max(0, vTuneTotal - EpisodeMusic.FadeOutSeconds).ToString("0.###", CultureInfo.InvariantCulture);
            vFilter.Append(CultureInfo.InvariantCulture,
                $";[{vInput}:a]aresample=44100,aformat=sample_fmts=fltp:channel_layouts=stereo,apad,atrim=0:{vTuneTotalText},{vVolume},afade=t=in:st=0:d={EpisodeMusic.FadeInSeconds.ToString("0.###", CultureInfo.InvariantCulture)},afade=t=out:st={vFadeOutAt}:d={EpisodeMusic.FadeOutSeconds.ToString("0.###", CultureInfo.InvariantCulture)}[tune]");
            vInput++;
            vFilter.Append(CultureInfo.InvariantCulture, $";[{vAudioOut}][tune]amix=inputs=2:duration=first:dropout_transition=0,volume=2[withmusic]");
            vAudioOut = "withmusic";
        }

        var vLast = "joined";
        if (vText)
        {
            var vStep = 0;
            foreach (var vOverlay in aComposition.Overlays.Where(aOverlay => aOverlay.Kind != "card"))
            {
                // BRD-291: the hook and the closing line are drawn in the middle of the first and last shot, larger.
                var vTitle = vOverlay.Kind == EpisodePlanner.TitleKind;
                var vY = vOverlay.Kind == "caption" ? "h-text_h-h/12" : vTitle ? "(h-text_h)/2" : "h/12";
                var vSize = vTitle ? Math.Min(vWidth, vHeight) / 14 : vHeight / 20;
                vFilter.Append(CultureInfo.InvariantCulture,
                    $";[{vLast}]drawtext=text='{Escape(vOverlay.Text)}':fontcolor=white:fontsize={vSize}:box=1:boxcolor=black@0.55:boxborderw=12:x=(w-text_w)/2:y={vY}:enable='{Shows(vOverlay)}'[t{vStep}]");
                vLast = $"t{vStep++}";
            }
        }

        var vWordsFolder = Path.Combine(Path.GetDirectoryName(aComposition.OutputPath)!, Path.GetFileNameWithoutExtension(aComposition.OutputPath) + ".words");
        if (!vText && EpisodeTextPicture.IsAvailable)
        {
            // BRD-291: this ffmpeg has no text filter, so each line is drawn into a transparent picture and laid over its seconds.
            var vStep = 0;
            foreach (var vOverlay in aComposition.Overlays.Where(aOverlay => aOverlay.Kind != "card"))
            {
                var vPicture = Path.Combine(vWordsFolder, $"words-{vStep}.png");
                if (!await EpisodeTextPicture.WriteAsync(vPicture, vOverlay.Text, vWidth, vHeight, vOverlay.Kind).ConfigureAwait(false))
                {
                    continue;
                }

                vArgs.Append(CultureInfo.InvariantCulture, $"-i \"{vPicture}\" ");
                var vWords = vInput++;
                vFilter.Append(CultureInfo.InvariantCulture,
                    $";[{vLast}][{vWords}:v]overlay=0:0:enable='{Shows(vOverlay)}'[w{vStep}]");
                vLast = $"w{vStep++}";
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(aComposition.OutputPath)!);
        vArgs.Append(CultureInfo.InvariantCulture, $"-filter_complex \"{vFilter}\" -map \"[{vLast}]\" -map \"[{vAudioOut}]\" -c:a aac -c:v libx264 -preset veryfast -pix_fmt yuv420p -movflags +faststart \"{aComposition.OutputPath}\"");
        var vRun = await objFfmpeg.RunAsync(vArgs.ToString(), aCancellationToken).ConfigureAwait(false);
        if (Directory.Exists(vWordsFolder))
        {
            Directory.Delete(vWordsFolder, true);
        }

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

    /// <summary>The seconds an overlay shows, for ffmpeg: <see cref="EpisodeOverlay.ShowsAt"/> in its words. "between" also counted the picture at the end, so two texts shared the picture of a change of scene.</summary>
    private static string Shows(EpisodeOverlay aOverlay)
        => string.Create(CultureInfo.InvariantCulture, $"gte(t,{aOverlay.StartSeconds:0.###})*lt(t,{aOverlay.EndSeconds:0.###})");

    private static string Escape(string aText)
        => aText.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("'", "’", StringComparison.Ordinal)
            .Replace(":", "\\:", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("\"", "”", StringComparison.Ordinal);
}
