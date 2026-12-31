namespace TrStudioApi.Endpoints;

/// <summary>
/// Maps a stored asset's file extension to the media type it is served with.
/// </summary>
public static class AssetContentTypes
{
    /// <summary>
    /// Returns the media type for a stored asset path; unknown extensions are served as binary.
    /// </summary>
    /// <param name="aPath">The asset's storage path.</param>
    /// <returns>The media type, e.g. <c>image/png</c>.</returns>
    public static string FromPath(string aPath)
    {
        var vExtension = Path.GetExtension(aPath).ToLowerInvariant();
        return vExtension switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".mp4" => "video/mp4",
            ".webm" => "video/webm",
            ".mov" => "video/quicktime",
            ".mkv" => "video/x-matroska",
            ".flac" => "audio/flac",
            ".ogg" => "audio/ogg",
            ".m4a" => "audio/mp4",
            ".wav" => "audio/wav",
            ".mp3" => "audio/mpeg",
            _ => "application/octet-stream"
        };
    }
}
