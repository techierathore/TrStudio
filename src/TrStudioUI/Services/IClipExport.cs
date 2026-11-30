namespace TrStudioUI.Services;

/// <summary>What saving a rendered clip to a folder came to (REQ-UI-153).</summary>
/// <param name="Ok">True when the file was written.</param>
/// <param name="Path">The full path of the saved file; null when nothing was written.</param>
/// <param name="Message">A plain sentence for the creator: where the file is, or why nothing was saved.</param>
public sealed record ClipExportResult(bool Ok, string? Path, string Message);

/// <summary>
/// Saves a rendered clip as an MP4 file the creator can find in Finder (REQ-UI-153). The Mac app writes
/// to the Movies folder; the browser test host has no folder to write to, so its stand-in says so.
/// </summary>
public interface IClipExport
{
    /// <summary>Writes the clip to the export folder.</summary>
    /// <param name="aBytes">The MP4 bytes.</param>
    /// <param name="aCharacterName">The character the clip shows; it starts the file name.</param>
    /// <param name="aLocalNow">The local time the file name carries.</param>
    /// <param name="aCancellationToken">Cancelled when the page closes.</param>
    Task<ClipExportResult> SaveAsync(byte[] aBytes, string aCharacterName, DateTime aLocalNow, CancellationToken aCancellationToken = default);
}

/// <summary>The browser-safe stand-in: there is no folder to write to, so nothing is saved.</summary>
public sealed class NoClipExport : IClipExport
{
    /// <inheritdoc />
    public Task<ClipExportResult> SaveAsync(byte[] aBytes, string aCharacterName, DateTime aLocalNow, CancellationToken aCancellationToken = default) =>
        Task.FromResult(new ClipExportResult(false, null, "Saving the clip to a folder works in the Mac app only."));
}

/// <summary>The file name rule of an exported clip (REQ-UI-153): "character-yyyyMMdd-HHmm.mp4".</summary>
public static class ClipExportName
{
    /// <summary>Builds the file name from the character and the local time.</summary>
    /// <param name="aCharacterName">The character's name; letters and digits stay, anything else becomes a dash.</param>
    /// <param name="aLocalNow">The local time.</param>
    public static string Build(string aCharacterName, DateTime aLocalNow)
    {
        var vChars = (aCharacterName ?? string.Empty).Trim().Select(aChar => char.IsLetterOrDigit(aChar) ? aChar : '-').ToArray();
        var vName = System.Text.RegularExpressions.Regex.Replace(new string(vChars), "-{2,}", "-").Trim('-');
        if (vName.Length == 0)
        {
            vName = "clip";
        }

        return $"{vName}-{aLocalNow:yyyyMMdd-HHmm}.mp4";
    }
}

/// <summary>Writes the clip into one folder (the Mac app's Movies/TrStudio folder).</summary>
public sealed class FolderClipExport : IClipExport
{
    private readonly string objFolder;

    /// <summary>Creates the export for a folder; it is made on the first save.</summary>
    /// <param name="aFolder">The folder the MP4 files go into.</param>
    public FolderClipExport(string aFolder) => objFolder = aFolder;

    /// <inheritdoc />
    public async Task<ClipExportResult> SaveAsync(byte[] aBytes, string aCharacterName, DateTime aLocalNow, CancellationToken aCancellationToken = default)
    {
        try
        {
            Directory.CreateDirectory(objFolder);
            var vName = ClipExportName.Build(aCharacterName, aLocalNow);
            var vPath = Path.Combine(objFolder, vName);

            // Two clips in the same minute never overwrite each other.
            for (var vTry = 2; File.Exists(vPath); vTry++)
            {
                vPath = Path.Combine(objFolder, Path.GetFileNameWithoutExtension(vName) + $"-{vTry}.mp4");
            }

            await File.WriteAllBytesAsync(vPath, aBytes, aCancellationToken).ConfigureAwait(false);

            return new ClipExportResult(true, vPath, $"Saved {Path.GetFileName(vPath)} in the folder {Path.GetFileName(objFolder)}.");
        }
        catch (Exception vException) when (vException is IOException or UnauthorizedAccessException)
        {
            return new ClipExportResult(false, null, "The clip could not be saved: " + vException.Message);
        }
    }
}
