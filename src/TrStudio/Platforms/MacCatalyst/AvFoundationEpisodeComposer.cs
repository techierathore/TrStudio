using AVFoundation;
using CoreAnimation;
using CoreGraphics;
using CoreMedia;
using Foundation;
using TrStudio.Engine.Domain.Episodes;
using UIKit;

namespace TrStudio.Platforms.MacCatalyst;

/// <summary>
/// The Mac app's <see cref="IEpisodeComposer"/> (BRD-263): joins an episode with Apple's AVFoundation, built
/// into macOS and allowed in the app sandbox. Each clip is cut to its shot's seconds and scaled to fill the
/// 1920 by 1080 (or 1080 by 1920) frame, centred and cropped, never stretched, with its own sound. The hook
/// and closing line are cards of white words on black. On-screen text and captions are Core Animation text
/// layers shown only for their stretch, drawn low on the picture in a dark band so a phone can read them.
/// </summary>
public sealed class AvFoundationEpisodeComposer : IEpisodeComposer
{
    /// <summary>Apple's AVCoreAnimationBeginTimeAtZero (an animation at time 0 of the video); not bound in .NET.</summary>
    private const double BeginTimeAtZero = 1e-100;

    /// <inheritdoc />
    public string Name => "AVFoundation";

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public Task<EpisodeComposeResult> ComposeAsync(EpisodeComposition aComposition, CancellationToken aCancellationToken = default)
        => Task.Run(() => Compose(aComposition, aCancellationToken), aCancellationToken);

    private static EpisodeComposeResult Compose(EpisodeComposition aComposition, CancellationToken aCancellationToken)
    {
        var vRender = new CGSize(aComposition.Width, aComposition.Height);
        var vComposition = new AVMutableComposition();
        var vVideoTrack = vComposition.AddMutableTrack(AVMediaTypes.Video.GetConstant(), 0);
        var vAudioTrack = vComposition.AddMutableTrack(AVMediaTypes.Audio.GetConstant(), 0);
        var vHasClipSound = false;
        var vInstructions = new List<AVVideoCompositionInstruction>();
        var vCards = new List<(double Start, double End, string Text)>();
        var vCursor = CMTime.Zero;
        var vAssets = new List<AVAsset>();
        string? vBlack = null;
        var vStills = new List<string>();
        try
        {
            foreach (var vSegment in aComposition.Segments)
            {
                aCancellationToken.ThrowIfCancellationRequested();
                var vStartSeconds = vCursor.Seconds;
                CMTime vLength;
                var vLayer = AVMutableVideoCompositionLayerInstruction.FromAssetTrack(vVideoTrack);
                if (vSegment.ClipPath is { } vPath)
                {
                    var vAsset = AVAsset.FromUrl(NSUrl.FromFilename(vPath));
                    vAssets.Add(vAsset);
                    var vSource = vAsset.TracksWithMediaType(AVMediaTypes.Video.GetConstant()).FirstOrDefault();
                    if (vSource is null)
                    {
                        return new EpisodeComposeResult(false, 0, 0, 0, "A clip has no picture track.");
                    }

                    var vSeconds = Math.Min(vSegment.Seconds, vAsset.Duration.Seconds);
                    vLength = CMTime.FromSeconds(vSeconds, 600);
                    var vRange = new CMTimeRange { Start = CMTime.Zero, Duration = vLength };
                    if (!vVideoTrack.InsertTimeRange(vRange, vSource, vCursor, out var vError))
                    {
                        return new EpisodeComposeResult(false, 0, 0, 0, "A clip could not be added: " + vError?.LocalizedDescription);
                    }

                    var vAudio = vAsset.TracksWithMediaType(AVMediaTypes.Audio.GetConstant()).FirstOrDefault();
                    if (vSegment.Muted || vAudio is null || !vAudioTrack.InsertTimeRange(vRange, vAudio, vCursor, out _))
                    {
                        vAudioTrack.InsertEmptyTimeRange(new CMTimeRange { Start = vCursor, Duration = vLength });
                    }
                    else
                    {
                        vHasClipSound = true;
                    }

                    vLayer.SetTransform(FillTransform(vSource, vRender), vCursor);
                    vLayer.SetOpacity(1, vCursor);
                }
                else
                {
                    // A card is a real black clip, not an empty stretch: an empty stretch at the end of a video is
                    // dropped on export, so the closing card was lost (run of 29 Nov).
                    string vStill;
                    if (vSegment.PicturePath is { } vPicturePath)
                    {
                        // The closing picture of Cartoon reels (BRD-342) is a still clip made the same way, with the picture drawn in it.
                        vStill = BlackClip(aComposition, vRender, vSegment.Seconds, vPicturePath);
                        vStills.Add(vStill);
                    }
                    else
                    {
                        vStill = vBlack ??= BlackClip(aComposition, vRender, aComposition.Segments.Where(aItem => aItem.ClipPath is null).Max(aItem => aItem.Seconds));
                    }

                    var vBlackAsset = AVAsset.FromUrl(NSUrl.FromFilename(vStill));
                    vAssets.Add(vBlackAsset);
                    var vBlackTrack = vBlackAsset.TracksWithMediaType(AVMediaTypes.Video.GetConstant()).First();
                    vLength = CMTime.FromSeconds(Math.Min(vSegment.Seconds, vBlackAsset.Duration.Seconds), 600);
                    if (!vVideoTrack.InsertTimeRange(new CMTimeRange { Start = CMTime.Zero, Duration = vLength }, vBlackTrack, vCursor, out var vCardError))
                    {
                        return new EpisodeComposeResult(false, 0, 0, 0, "A card could not be added: " + vCardError?.LocalizedDescription);
                    }

                    vAudioTrack.InsertEmptyTimeRange(new CMTimeRange { Start = vCursor, Duration = vLength });
                    vLayer.SetTransform(FillTransform(vBlackTrack, vRender), vCursor);
                    vLayer.SetOpacity(1, vCursor);
                    vCards.Add((vStartSeconds, vStartSeconds + vLength.Seconds, vSegment.CardText ?? string.Empty));
                }

                vInstructions.Add(new AVMutableVideoCompositionInstruction
                {
                    TimeRange = new CMTimeRange { Start = vCursor, Duration = vLength },
                    LayerInstructions = new AVVideoCompositionLayerInstruction[] { vLayer },
                    BackgroundColor = UIColor.Black.CGColor
                });
                vCursor = CMTime.Add(vCursor, vLength);
            }

            // Apple's export refuses a file with a sound track that holds nothing ("The operation could not be completed"): when no clip
            // gave its own sound, as in Cartoon reels where the levelled sound is one voice track, the clips' track is taken out (17 Dec 2026).
            if (!vHasClipSound)
            {
                vComposition.RemoveTrack(vAudioTrack);
            }

            // Local (BRD-284): each shot's spoken line is a WAV placed on its own audio track at its shot's start. A line is never
            // longer than its shot (the shot is made as long as the speech), so nothing is cut; the export mixes every audio track.
            if (aComposition.Voices is { Count: > 0 } vVoices)
            {
                var vVoiceTrack = vComposition.AddMutableTrack(AVMediaTypes.Audio.GetConstant(), 0);
                foreach (var vVoice in vVoices.Where(aVoice => File.Exists(aVoice.AudioPath)))
                {
                    aCancellationToken.ThrowIfCancellationRequested();
                    var vVoiceAsset = AVAsset.FromUrl(NSUrl.FromFilename(vVoice.AudioPath));
                    vAssets.Add(vVoiceAsset);
                    var vVoiceSource = vVoiceAsset.TracksWithMediaType(AVMediaTypes.Audio.GetConstant()).FirstOrDefault();
                    if (vVoiceSource is null)
                    {
                        continue;
                    }

                    var vAvailable = Math.Max(0, vCursor.Seconds - vVoice.StartSeconds);
                    var vVoiceLength = CMTime.FromSeconds(Math.Min(vVoiceAsset.Duration.Seconds, vAvailable), 600);
                    var vVoiceRange = new CMTimeRange { Start = CMTime.Zero, Duration = vVoiceLength };
                    if (!vVoiceTrack.InsertTimeRange(vVoiceRange, vVoiceSource, CMTime.FromSeconds(vVoice.StartSeconds, 600), out var vVoiceError))
                    {
                        return new EpisodeComposeResult(false, 0, 0, 0, "A spoken line could not be added: " + vVoiceError?.LocalizedDescription);
                    }
                }
            }

            // REQ-UI-188: one tune on its own track under the whole file; its loudness is set in ramps (quiet, quieter while someone speaks, faded in and out).
            AVMutableAudioMix? vAudioMix = null;
            if (aComposition.Music is { } vMusic && File.Exists(vMusic.AudioPath))
            {
                var vMusicAsset = AVAsset.FromUrl(NSUrl.FromFilename(vMusic.AudioPath));
                vAssets.Add(vMusicAsset);
                if (vMusicAsset.TracksWithMediaType(AVMediaTypes.Audio.GetConstant()).FirstOrDefault() is { } vMusicSource)
                {
                    var vMusicTrack = vComposition.AddMutableTrack(AVMediaTypes.Audio.GetConstant(), 0);
                    var vMusicLength = CMTime.FromSeconds(Math.Min(vMusicAsset.Duration.Seconds, vCursor.Seconds), 600);
                    if (!vMusicTrack.InsertTimeRange(new CMTimeRange { Start = CMTime.Zero, Duration = vMusicLength }, vMusicSource, CMTime.Zero, out var vMusicError))
                    {
                        return new EpisodeComposeResult(false, 0, 0, 0, "The music could not be added: " + vMusicError?.LocalizedDescription);
                    }

                    var vMusicParameters = AVMutableAudioMixInputParameters.FromTrack(vMusicTrack);
                    foreach (var vRamp in vMusic.Ramps(vMusicLength.Seconds))
                    {
                        vMusicParameters.SetVolumeRamp((float)vRamp.From, (float)vRamp.To, new CMTimeRange { Start = CMTime.FromSeconds(vRamp.Start, 600), Duration = CMTime.FromSeconds(vRamp.End - vRamp.Start, 600) });
                    }

                    vAudioMix = new AVMutableAudioMix { InputParameters = new AVAudioMixInputParameters[] { vMusicParameters } };
                }
            }

            var vVideoComposition = new AVMutableVideoComposition
            {
                RenderSize = vRender,
                FrameDuration = CMTime.FromSeconds(1.0 / 30, 600),
                Instructions = vInstructions.ToArray()
            };

            // The words are drawn in a second pass (Core Image over each frame): Core Animation text layers in the
            // export drew nothing on this Mac (run of 29 Nov). Cards in the middle of the black, on-screen text
            // near the top, captions near the bottom.
            var vTexts = new List<(double Start, double End, CoreImage.CIImage Image)>();
            var vShort = (nfloat)Math.Min(vRender.Width, vRender.Height);
            // UIKit draws only on the main thread (a worker thread stopped the run with UIKit's consistency error).
            UIApplication.SharedApplication.InvokeOnMainThread(() =>
            {
            foreach (var vCard in vCards.Where(aCard => aCard.Text.Length > 0))
            {
                vTexts.Add((vCard.Start, vCard.End, TextImage(vCard.Text, vRender, vShort / 14, new CGRect(vRender.Width * 0.08, vRender.Height * 0.25, vRender.Width * 0.84, vRender.Height * 0.5), false)));
            }

            foreach (var vOverlay in aComposition.Overlays.Where(aOverlay => aOverlay.Kind != "card"))
            {
                // BRD-291: the hook and the closing line are drawn larger in the middle of the first and last shot (no black card).
                var vTitle = vOverlay.Kind == TrStudio.Engine.Domain.Episodes.EpisodePlanner.TitleKind;
                var vBox = vOverlay.Kind == "caption"
                    ? new CGRect(vRender.Width * 0.07, vRender.Height * 0.72, vRender.Width * 0.86, vRender.Height * 0.22)
                    : vTitle
                        ? new CGRect(vRender.Width * 0.08, vRender.Height * 0.36, vRender.Width * 0.84, vRender.Height * 0.28)
                        : new CGRect(vRender.Width * 0.07, vRender.Height * 0.05, vRender.Width * 0.86, vRender.Height * 0.18);
                vTexts.Add((vOverlay.StartSeconds, vOverlay.EndSeconds, TextImage(vOverlay.Text, vRender, vShort / (vTitle ? 14 : 22), vBox, true)));
            }

            });

            var vJoined = vTexts.Count == 0 ? aComposition.OutputPath : aComposition.OutputPath + ".joined.mp4";
            var vProblem = Export(vComposition, vVideoComposition, vJoined, aCancellationToken, vAudioMix);
            if (vProblem is not null)
            {
                return new EpisodeComposeResult(false, 0, 0, 0, "The shots could not be joined: " + vProblem);
            }

            if (vTexts.Count > 0)
            {
                try
                {
                    using var vJoinedAsset = AVAsset.FromUrl(NSUrl.FromFilename(vJoined));
                    var vWords = AVVideoComposition.CreateVideoComposition(vJoinedAsset, aRequest =>
                    {
                        var vAt = aRequest.CompositionTime.Seconds;
                        var vImage = aRequest.SourceImage;
                        foreach (var vText in vTexts)
                        {
                            if (vAt >= vText.Start && vAt < vText.End)
                            {
                                vImage = vText.Image.CreateByCompositingOverImage(vImage);
                            }
                        }

                        aRequest.Finish(vImage.ImageByCroppingToRect(new CGRect(CGPoint.Empty, vRender)), null);
                    });
                    vProblem = Export(vJoinedAsset, vWords, aComposition.OutputPath, aCancellationToken);
                    if (vProblem is not null)
                    {
                        return new EpisodeComposeResult(false, 0, 0, 0, "The words could not be drawn on the video: " + vProblem);
                    }
                }
                finally
                {
                    try
                    {
                        File.Delete(vJoined);
                    }
                    catch (IOException)
                    {
                        // A temporary file left behind is harmless.
                    }
                }
            }

            return new EpisodeComposeResult(true, vComposition.Duration.Seconds, aComposition.Width, aComposition.Height, null);
        }
        finally
        {
            foreach (var vAsset in vAssets)
            {
                vAsset.Dispose();
            }

            foreach (var vStill in vStills.Append(vBlack).OfType<string>())
            {
                try
                {
                    File.Delete(vStill);
                }
                catch (IOException)
                {
                    // A temporary card left behind is harmless.
                }
            }
        }
    }

    /// <summary>Exports an asset with a video composition to an MP4; returns the problem in plain words, or null.</summary>
    private static string? Export(AVAsset aAsset, AVVideoComposition aVideoComposition, string aPath, CancellationToken aCancellationToken, AVAudioMix? aAudioMix = null)
    {
        if (File.Exists(aPath))
        {
            File.Delete(aPath);
        }

        using var vSession = new AVAssetExportSession(aAsset, AVAssetExportSessionPreset.HighestQuality)
        {
            OutputUrl = NSUrl.FromFilename(aPath),
            OutputFileType = AVFileTypes.Mpeg4.GetConstant(),
            VideoComposition = aVideoComposition,
            AudioMix = aAudioMix,
            ShouldOptimizeForNetworkUse = true
        };
        using var vDone = new ManualResetEventSlim(false);
        vSession.ExportAsynchronously(() => vDone.Set());
        using (aCancellationToken.Register(() => vSession.CancelExport()))
        {
            vDone.Wait();
        }

        return vSession.Status == AVAssetExportSessionStatus.Completed && File.Exists(aPath)
            ? null
            : vSession.Error?.LocalizedDescription ?? vSession.Status.ToString();
    }

    /// <summary>A transparent picture of the frame's size with white words centred in a box (a dark band behind them when asked).</summary>
    private static CoreImage.CIImage TextImage(string aText, CGSize aRender, nfloat aFontSize, CGRect aBox, bool aBand)
    {
        var vFormat = new UIGraphicsImageRendererFormat { Scale = 1, Opaque = false };
        var vRenderer = new UIGraphicsImageRenderer(aRender, vFormat);
        var vPicture = vRenderer.CreateImage(aContext =>
        {
            var vAttributes = new UIStringAttributes
            {
                Font = UIFont.BoldSystemFontOfSize(aFontSize),
                ForegroundColor = UIColor.White,
                ParagraphStyle = new NSMutableParagraphStyle { Alignment = UITextAlignment.Center, LineBreakMode = UILineBreakMode.WordWrap }
            };
            var vWords = new NSString(aText);
            var vPad = aFontSize * 0.6f;
            var vSize = vWords.GetBoundingRect(new CGSize(aBox.Width - (2 * vPad), aBox.Height), NSStringDrawingOptions.UsesLineFragmentOrigin, vAttributes, null).Size;
            var vTextRect = new CGRect(aBox.X + ((aBox.Width - vSize.Width) / 2), aBox.Y + ((aBox.Height - vSize.Height) / 2), vSize.Width, vSize.Height);
            if (aBand)
            {
                UIColor.FromWhiteAlpha(0, 0.6f).SetFill();
                UIBezierPath.FromRoundedRect(vTextRect.Inset(-vPad, -vPad / 2), aFontSize / 3).Fill();
            }

            vWords.DrawString(vTextRect, vAttributes);
        });
        return new CoreImage.CIImage(vPicture.CGImage!);
    }

    /// <summary>Writes a still H.264 clip of the frame's size and the given length: black (the cards are drawn over it), or a picture.</summary>
    private static string BlackClip(EpisodeComposition aComposition, CGSize aRender, double aSeconds, string? aPicturePath = null)
    {
        var vPath = Path.Combine(Path.GetDirectoryName(aComposition.OutputPath)!, $"card-{Guid.NewGuid():N}.mov");
        var vWidth = (int)aRender.Width;
        var vHeight = (int)aRender.Height;
        var vWriter = new AVAssetWriter(NSUrl.FromFilename(vPath), AVFileTypes.QuickTimeMovie.GetConstant(), out var vError)
            ?? throw new InvalidOperationException("The card could not be started: " + vError?.LocalizedDescription);
        var vInput = new AVAssetWriterInput(AVMediaTypes.Video.GetConstant(), new AVVideoSettingsCompressed { Codec = AVVideoCodec.H264, Width = vWidth, Height = vHeight });
        var vAdaptor = new AVAssetWriterInputPixelBufferAdaptor(vInput, new CoreVideo.CVPixelBufferAttributes { PixelFormatType = CoreVideo.CVPixelFormatType.CV32BGRA, Width = vWidth, Height = vHeight });
        vWriter.AddInput(vInput);
        vWriter.StartWriting();
        vWriter.StartSessionAtSourceTime(CMTime.Zero);
        using var vBuffer = new CoreVideo.CVPixelBuffer(vWidth, vHeight, CoreVideo.CVPixelFormatType.CV32BGRA);
        vBuffer.Lock(CoreVideo.CVPixelBufferLock.None);
        var vBytes = new byte[vBuffer.BytesPerRow * vHeight];
        for (var vAt = 3; vAt < vBytes.Length; vAt += 4)
        {
            vBytes[vAt] = 255;
        }

        System.Runtime.InteropServices.Marshal.Copy(vBytes, 0, vBuffer.BaseAddress, vBytes.Length);
        if (aPicturePath is not null)
        {
            using var vProvider = new CGDataProvider(aPicturePath);
            using var vPicture = CGImage.FromPNG(vProvider, null, false, CGColorRenderingIntent.Default)
                ?? throw new InvalidOperationException("The closing picture could not be read.");
            using var vSpace = CGColorSpace.CreateDeviceRGB();
            using var vDraw = new CGBitmapContext(vBuffer.BaseAddress, vWidth, vHeight, 8, vBuffer.BytesPerRow, vSpace, CGBitmapFlags.PremultipliedFirst | CGBitmapFlags.ByteOrder32Little);
            vDraw.DrawImage(new CGRect(0, 0, vWidth, vHeight), vPicture);
        }

        vBuffer.Unlock(CoreVideo.CVPixelBufferLock.None);
        var vEnd = CMTime.FromSeconds(Math.Max(1, aSeconds), 600);
        foreach (var vTime in new[] { CMTime.Zero, CMTime.FromSeconds(Math.Max(0.5, aSeconds - 0.04), 600) })
        {
            while (!vInput.ReadyForMoreMediaData)
            {
                Thread.Sleep(10);
            }

            vAdaptor.AppendPixelBufferWithPresentationTime(vBuffer, vTime);
        }

        vInput.MarkAsFinished();
        vWriter.EndSessionAtSourceTime(vEnd);
        using var vDone = new ManualResetEventSlim(false);
        vWriter.FinishWriting(() => vDone.Set());
        vDone.Wait(TimeSpan.FromSeconds(30));
        if (vWriter.Status != AVAssetWriterStatus.Completed)
        {
            throw new InvalidOperationException("The card could not be written: " + vWriter.Error?.LocalizedDescription);
        }

        return vPath;
    }

    /// <summary>A text layer that shows only between two times of the video.</summary>
    private static CATextLayer TextLayer(string aText, CGSize aRender, nfloat aFontSize, CGRect aFrame, bool aBand, double aStart, double aEnd)
    {
        var vLayer = new CATextLayer
        {
            String = aText,
            FontSize = aFontSize,
            ForegroundColor = UIColor.White.CGColor,
            BackgroundColor = aBand ? UIColor.FromWhiteAlpha(0, 0.55f).CGColor : UIColor.Clear.CGColor,
            TextAlignmentMode = CATextLayerAlignmentMode.Center,
            Wrapped = true,
            Frame = aFrame,
            ContentsScale = 2,
            CornerRadius = aBand ? aFontSize / 3 : 0,
            Opacity = 0
        };
        vLayer.SetFont("Helvetica-Bold");
        vLayer.DisplayIfNeeded();

        var vShow = CABasicAnimation.FromKeyPath("opacity");
        vShow.From = NSNumber.FromFloat(1);
        vShow.To = NSNumber.FromFloat(1);
        vShow.BeginTime = aStart <= 0 ? BeginTimeAtZero : aStart;
        vShow.Duration = Math.Max(0.1, aEnd - aStart);
        vShow.RemovedOnCompletion = true;
        vLayer.AddAnimation(vShow, "show");
        return vLayer;
    }

    /// <summary>The turn and scale that fill the frame with a clip, centred, cropping what spills over.</summary>
    private static CGAffineTransform FillTransform(AVAssetTrack aTrack, CGSize aRender)
    {
        var vPreferred = aTrack.PreferredTransform;
        var vRect = vPreferred.TransformRect(new CGRect(CGPoint.Empty, aTrack.NaturalSize));
        var vScale = (nfloat)Math.Max(aRender.Width / vRect.Width, aRender.Height / vRect.Height);
        var vShownWidth = vRect.Width * vScale;
        var vShownHeight = vRect.Height * vScale;
        var vTransform = CGAffineTransform.Multiply(vPreferred, CGAffineTransform.MakeTranslation(-vRect.X, -vRect.Y));
        vTransform = CGAffineTransform.Multiply(vTransform, CGAffineTransform.MakeScale(vScale, vScale));
        return CGAffineTransform.Multiply(vTransform, CGAffineTransform.MakeTranslation((aRender.Width - vShownWidth) / 2, (aRender.Height - vShownHeight) / 2));
    }
}
