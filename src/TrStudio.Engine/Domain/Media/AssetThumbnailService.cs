using Microsoft.Extensions.Logging;

namespace TrStudio.Engine.Domain.Media;

/// <summary>A preview picture ready to send: the file and its media type.</summary>
/// <param name="Path">The preview file on this computer.</param>
/// <param name="ContentType">Its media type.</param>
public sealed record AssetThumbnail(string Path, string ContentType);

/// <summary>Makes and caches the preview of a stored asset (REQ-UI-120).</summary>
public interface IAssetThumbnailService
{
    /// <summary>
    /// Returns the preview of a stored picture (a scaled copy) or clip (a poster frame), cached beside
    /// the asset as <c>&lt;file&gt;.thumb.jpg</c>; <c>null</c> for audio, a missing file, or a clip whose
    /// frame cannot be taken here. A picture whose copy cannot be made is returned as it is.
    /// </summary>
    /// <param name="aStoragePath">The stored file.</param>
    /// <param name="aKind">The asset kind: image, video or audio.</param>
    /// <param name="aCancellationToken">Token to cancel the work.</param>
    /// <returns>The preview, or null.</returns>
    Task<AssetThumbnail?> GetAsync(string aStoragePath, string aKind, CancellationToken aCancellationToken = default);
}

/// <inheritdoc />
public sealed class AssetThumbnailService : IAssetThumbnailService
{
    /// <summary>The longest edge of a preview, in pixels.</summary>
    public const int MaxEdge = 480;

    private readonly IMediaThumbnailer objThumbnailer;
    private readonly ILogger<AssetThumbnailService> objLogger;

    /// <summary>Initialises the service.</summary>
    /// <param name="aThumbnailer">The thumbnailer for this computer.</param>
    /// <param name="aLogger">The logger.</param>
    public AssetThumbnailService(IMediaThumbnailer aThumbnailer, ILogger<AssetThumbnailService> aLogger)
    {
        objThumbnailer = aThumbnailer;
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public async Task<AssetThumbnail?> GetAsync(string aStoragePath, string aKind, CancellationToken aCancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(aStoragePath) || !File.Exists(aStoragePath))
        {
            return null;
        }

        var vKind = aKind.ToLowerInvariant();
        if (vKind is not ("image" or "video"))
        {
            return null;
        }

        var vCache = aStoragePath + ".thumb.jpg";
        if (File.Exists(vCache) && new FileInfo(vCache).Length > 0 && File.GetLastWriteTimeUtc(vCache) >= File.GetLastWriteTimeUtc(aStoragePath))
        {
            return new AssetThumbnail(vCache, "image/jpeg");
        }

        try
        {
            if (await objThumbnailer.WriteThumbnailAsync(aStoragePath, vKind == "video", vCache, MaxEdge, aCancellationToken).ConfigureAwait(false))
            {
                return new AssetThumbnail(vCache, "image/jpeg");
            }
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            objLogger.LogWarning(vException, "Preview of {Kind} asset could not be made", vKind);
        }

        return vKind == "image" ? new AssetThumbnail(aStoragePath, Contents.TypeOf(aStoragePath)) : null;
    }

    private static class Contents
    {
        public static string TypeOf(string aPath) => Path.GetExtension(aPath).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => "image/png"
        };
    }
}
