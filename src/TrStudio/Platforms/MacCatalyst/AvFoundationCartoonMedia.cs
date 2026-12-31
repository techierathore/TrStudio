using AudioToolbox;
using AVFoundation;
using CoreGraphics;
using Foundation;
using TrStudio.Engine.Domain.Cartoons;

namespace TrStudio.Platforms.MacCatalyst;

/// <summary>The Mac app's <see cref="ICartoonMedia"/> (BRD-342): opens, measures and hears files with Apple's AVFoundation, allowed in the sandbox.</summary>
public sealed class AvFoundationCartoonMedia : ICartoonMedia
{
    /// <inheritdoc />
    public Task<CartoonFileFacts> MeasureAsync(string aPath, CancellationToken aCancellationToken = default)
        => Task.Run(() => Measure(aPath), aCancellationToken);

    /// <inheritdoc />
    public Task<CartoonTrack?> ReadSoundAsync(string aPath, CancellationToken aCancellationToken = default)
        => Task.Run(() => ReadSound(aPath, aCancellationToken), aCancellationToken);

    private static CartoonFileFacts Measure(string aPath)
    {
        using var vAsset = AVAsset.FromUrl(NSUrl.FromFilename(aPath));
        var vPicture = vAsset.TracksWithMediaType(AVMediaTypes.Video.GetConstant()!).FirstOrDefault();
        var vSound = vAsset.TracksWithMediaType(AVMediaTypes.Audio.GetConstant()!).FirstOrDefault();
        var vSeconds = vAsset.Duration.Seconds;
        if ((vPicture is null && vSound is null) || double.IsNaN(vSeconds))
        {
            return new CartoonFileFacts(false, 0, 0, 0, false);
        }

        var vSize = vPicture?.PreferredTransform.TransformRect(new CGRect(CGPoint.Empty, vPicture.NaturalSize)).Size ?? CGSize.Empty;
        return new CartoonFileFacts(true, vSeconds, (int)Math.Round(Math.Abs(vSize.Width)), (int)Math.Round(Math.Abs(vSize.Height)), vSound is not null);
    }

    private static CartoonTrack? ReadSound(string aPath, CancellationToken aCancellationToken)
    {
        using var vAsset = AVAsset.FromUrl(NSUrl.FromFilename(aPath));
        if (vAsset.TracksWithMediaType(AVMediaTypes.Audio.GetConstant()!).FirstOrDefault() is not { } vTrack)
        {
            return null;
        }

        using var vReader = new AVAssetReader(vAsset, out var vError);
        if (vError is not null)
        {
            throw new InvalidOperationException("The sound could not be read: " + vError.LocalizedDescription);
        }

        using var vOutput = new AVAssetReaderTrackOutput(vTrack, new AudioSettings
        {
            Format = AudioFormatType.LinearPCM,
            SampleRate = CartoonTrack.Rate,
            NumberChannels = 2,
            LinearPcmBitDepth = 32,
            LinearPcmFloat = true,
            LinearPcmBigEndian = false,
            LinearPcmNonInterleaved = false
        });
        vReader.AddOutput(vOutput);
        vReader.StartReading();
        using var vBytes = new MemoryStream();
        while (vOutput.CopyNextSampleBuffer() is { } vBuffer)
        {
            using (vBuffer)
            {
                aCancellationToken.ThrowIfCancellationRequested();
                using var vBlock = vBuffer.GetDataBuffer();
                if (vBlock is null)
                {
                    continue;
                }

                vBlock.CopyDataBytes(0, vBlock.DataLength, out var vData);
                vBytes.Write(vData);
            }
        }

        if (vReader.Status == AVAssetReaderStatus.Failed)
        {
            throw new InvalidOperationException("The sound could not be read: " + vReader.Error?.LocalizedDescription);
        }

        var vSamples = new float[vBytes.Length / 8 * 2];
        Buffer.BlockCopy(vBytes.GetBuffer(), 0, vSamples, 0, vSamples.Length * 4);
        return new CartoonTrack(vSamples);
    }
}
