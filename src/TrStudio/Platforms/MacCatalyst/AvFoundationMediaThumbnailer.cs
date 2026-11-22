using AVFoundation;
using CoreGraphics;
using CoreMedia;
using Foundation;
using TrStudio.Engine.Domain.Media;
using UIKit;

namespace TrStudio.Platforms.MacCatalyst;

/// <summary>
/// The Mac app's <see cref="IMediaThumbnailer"/> (REQ-UI-120): a poster frame comes from Apple's
/// AVAssetImageGenerator (the same AVFoundation the clip joiner and last-frame read use) and a picture
/// is scaled with UIKit, so nothing is downloaded or sent and no ffmpeg is needed.
/// </summary>
public sealed class AvFoundationMediaThumbnailer : IMediaThumbnailer
{
    /// <inheritdoc />
    public string Name => "AVFoundation";

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public Task<bool> WriteThumbnailAsync(string aSourcePath, bool aIsVideo, string aOutputPath, int aMaxEdge, CancellationToken aCancellationToken = default)
        => Task.Run(() => aIsVideo ? WriteFrame(aSourcePath, aOutputPath, aMaxEdge) : WriteScaled(aSourcePath, aOutputPath, aMaxEdge), aCancellationToken);

    private static bool WriteFrame(string aSourcePath, string aOutputPath, int aMaxEdge)
    {
        using var vAsset = AVAsset.FromUrl(NSUrl.FromFilename(aSourcePath));
        var vSeconds = vAsset.Duration.Seconds;
        var vAt = double.IsNaN(vSeconds) || vSeconds <= 0.5 ? 0 : 0.5;
        using var vGenerator = new AVAssetImageGenerator(vAsset)
        {
            AppliesPreferredTrackTransform = true,
            MaximumSize = new CGSize(aMaxEdge, aMaxEdge)
        };
        using var vImage = vGenerator.CopyCGImageAtTime(CMTime.FromSeconds(vAt, 600), out _, out _);
        if (vImage is null)
        {
            return false;
        }

        using var vUiImage = UIImage.FromImage(vImage);
        using var vJpeg = vUiImage.AsJPEG(0.8f);
        return vJpeg is not null && vJpeg.Save(aOutputPath, true);
    }

    private static bool WriteScaled(string aSourcePath, string aOutputPath, int aMaxEdge)
    {
        using var vSource = UIImage.FromFile(aSourcePath);
        if (vSource is null || vSource.Size.Width <= 0 || vSource.Size.Height <= 0)
        {
            return false;
        }

        var vScale = Math.Min(1.0, aMaxEdge / Math.Max(vSource.Size.Width, vSource.Size.Height));
        var vSize = new CGSize(Math.Max(1, Math.Round(vSource.Size.Width * vScale)), Math.Max(1, Math.Round(vSource.Size.Height * vScale)));
        var vFormat = new UIGraphicsImageRendererFormat { Scale = 1 };
        using var vRenderer = new UIGraphicsImageRenderer(vSize, vFormat);
        using var vScaled = vRenderer.CreateImage(aContext => vSource.Draw(new CGRect(CGPoint.Empty, vSize)));
        using var vJpeg = vScaled.AsJPEG(0.8f);
        return vJpeg is not null && vJpeg.Save(aOutputPath, true);
    }
}
