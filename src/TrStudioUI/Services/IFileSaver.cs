using System.Globalization;
using System.Text;

namespace TrStudioUI.Services;

/// <summary>What became of saving a file somewhere else.</summary>
public enum FileSaveState
{
    /// <summary>The whole file is at the chosen place.</summary>
    Saved,

    /// <summary>The person closed the window; nothing was changed.</summary>
    Cancelled,

    /// <summary>It was not saved; what was at the chosen place is as it was.</summary>
    Failed,

    /// <summary>This host has no save window.</summary>
    NotHere,
}

/// <summary>What became of saving a file, in words for the page.</summary>
/// <param name="State">Saved, cancelled, failed, or not possible here.</param>
/// <param name="Message">Plain sentences for the person: where the file is, or why it was not saved.</param>
/// <param name="Path">The full path of the saved file; null when nothing was saved.</param>
public sealed record FileSaveResult(FileSaveState State, string Message, string? Path = null);

/// <summary>
/// Saves a copy of a file of the library where the person wants it, with the Mac's own save window (Save the film). The file in the library is only read.
/// The browser test host has no such window, so its stand-in says so.
/// </summary>
public interface IFileSaver
{
    /// <summary>Asks for the place and copies the file there. It answers when the copy is done, or was not made.</summary>
    /// <param name="aPath">The full path of the file in the library.</param>
    /// <param name="aTitle">The title, for the suggested name.</param>
    /// <param name="aCancellationToken">Ends the copy; what was at the chosen place stays.</param>
    /// <returns>What became of it. It does not throw.</returns>
    Task<FileSaveResult> SaveAsync(string aPath, string aTitle, CancellationToken aCancellationToken = default);
}

/// <summary>The browser-safe stand-in: there is no save window, so nothing is saved.</summary>
public sealed class NoFileSaver : IFileSaver
{
    /// <inheritdoc />
    public Task<FileSaveResult> SaveAsync(string aPath, string aTitle, CancellationToken aCancellationToken = default) =>
        Task.FromResult(new FileSaveResult(FileSaveState.NotHere, "Not saved. Save the film works in the Mac app; this page is open in a browser."));
}

/// <summary>The name the save window suggests: the title without what a file name cannot hold.</summary>
public static class FileSaveName
{
    // A file name on the Mac may have 255 bytes; a Hindi letter takes three.
    private const int MostBytes = 200;

    /// <summary>Builds the name.</summary>
    /// <param name="aTitle">The title.</param>
    /// <param name="aEnding">The ending, with its dot.</param>
    /// <returns>The name with its ending, never empty.</returns>
    public static string Build(string? aTitle, string aEnding = ".mp4")
    {
        var vPlain = string.Concat((aTitle ?? string.Empty).Select(aChar => aChar is '/' or ':' or '\\' ? '-' : char.IsControl(aChar) ? ' ' : aChar));
        vPlain = string.Join(' ', vPlain.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (vPlain.EndsWith(aEnding, StringComparison.OrdinalIgnoreCase))
        {
            vPlain = vPlain[..^aEnding.Length];
        }

        // Whole letters only: a letter of several signs is never cut in two.
        var vName = new StringBuilder();
        var vBytes = 0;
        for (var vLetters = StringInfo.GetTextElementEnumerator(vPlain.Trim(' ', '.')); vLetters.MoveNext();)
        {
            vBytes += Encoding.UTF8.GetByteCount(vLetters.GetTextElement());
            if (vBytes > MostBytes)
            {
                break;
            }

            vName.Append(vLetters.GetTextElement());
        }

        var vKept = vName.ToString().Trim(' ', '.');
        return (vKept.Length == 0 ? "Film" : vKept) + aEnding;
    }
}
