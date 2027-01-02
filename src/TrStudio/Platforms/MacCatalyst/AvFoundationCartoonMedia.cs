using AudioToolbox;
using AVFoundation;
using CoreGraphics;
using CoreMedia;
using CoreVideo;
using Foundation;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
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

    /// <inheritdoc />
    public Task<CartoonFrames?> FramesAsync(string aPath, int aWidth, int aHeight, CancellationToken aCancellationToken = default)
        => Task.Run(() => Frames(aPath, aWidth, aHeight, aCancellationToken), aCancellationToken);

    private static CartoonFrames? Frames(string aPath, int aWidth, int aHeight, CancellationToken aCancellationToken)
    {
        using var vAsset = AVAsset.FromUrl(NSUrl.FromFilename(aPath));
        if (vAsset.TracksWithMediaType(AVMediaTypes.Video.GetConstant()!).FirstOrDefault() is not { } vTrack)
        {
            return null;
        }

        using var vReader = new AVAssetReader(vAsset, out var vError);
        if (vError is not null)
        {
            return null;
        }

        using var vOutput = new AVAssetReaderTrackOutput(vTrack, new CVPixelBufferAttributes { PixelFormatType = CVPixelFormatType.CV32BGRA }.Dictionary);
        vReader.AddOutput(vOutput);
        vReader.StartReading();
        var vSmall = new List<byte[]>();
        SixLabors.ImageSharp.Image<Bgra32>? vLast = null;
        try
        {
            while (vOutput.CopyNextSampleBuffer() is { } vBuffer)
            {
                using (vBuffer)
                {
                    aCancellationToken.ThrowIfCancellationRequested();
                    using var vPixels = vBuffer.GetImageBuffer() as CVPixelBuffer;
                    if (vPixels is null)
                    {
                        continue;
                    }

                    vLast?.Dispose();
                    vLast = Copy(vPixels);
                    using var vGrey = vLast.CloneAs<L8>();
                    vGrey.Mutate(aImage => aImage.Resize(aWidth, aHeight));
                    vSmall.Add(Png(vGrey));
                }
            }

            return vReader.Status == AVAssetReaderStatus.Failed || vLast is null ? null : new CartoonFrames(vSmall, Png(vLast));
        }
        finally
        {
            vLast?.Dispose();
        }
    }

    private static SixLabors.ImageSharp.Image<Bgra32> Copy(CVPixelBuffer aPixels)
    {
        aPixels.Lock(CVPixelBufferLock.ReadOnly);
        try
        {
            var (vWidth, vHeight, vStride) = ((int)aPixels.Width, (int)aPixels.Height, (int)aPixels.BytesPerRow);
            var vRows = new byte[vWidth * 4 * vHeight];
            for (var vRow = 0; vRow < vHeight; vRow++)
            {
                System.Runtime.InteropServices.Marshal.Copy(aPixels.BaseAddress + (vRow * vStride), vRows, vRow * vWidth * 4, vWidth * 4);
            }

            return SixLabors.ImageSharp.Image.LoadPixelData<Bgra32>(vRows, vWidth, vHeight);
        }
        finally
        {
            aPixels.Unlock(CVPixelBufferLock.ReadOnly);
        }
    }

    private static byte[] Png(SixLabors.ImageSharp.Image aImage)
    {
        using var vBytes = new MemoryStream();
        aImage.SaveAsPng(vBytes);
        return vBytes.ToArray();
    }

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
