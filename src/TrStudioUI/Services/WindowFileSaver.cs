namespace TrStudioUI.Services;

/// <summary>The window that asks where a file goes. Only the Mac app has one.</summary>
public interface ISaveWindow
{
    /// <summary>Opens the window and waits for the answer. The window itself asks before it lets a file be replaced.</summary>
    /// <param name="aName">The suggested name.</param>
    /// <returns>The chosen place; null when the person closed the window.</returns>
    Task<ISavePlace?> AskAsync(string aName);
}

/// <summary>A place the person chose, and the right to write there until it is disposed.</summary>
public interface ISavePlace : IDisposable
{
    /// <summary>The full path of the file to be.</summary>
    string Path { get; }

    /// <summary>Whether a file was there when the person chose, and the window asked about replacing it.</summary>
    bool Replaces { get; }

    /// <summary>Where the copy is written first: a new name on the same disk, so that the swap is one step.</summary>
    string Temporary { get; }

    /// <summary>Puts the whole copy in its place in one step. When it throws, the file that was there is as it was.</summary>
    void Swap();
}

/// <summary>
/// Saves a copy with a window. The copy is written under another name first and read again from the disk; only when it has the size and the SHA-256 of the
/// film does it take the chosen name, in one step. Whatever goes wrong before that leaves the chosen place as it was.
/// </summary>
/// <param name="aWindow">The window that asks where.</param>
/// <param name="aKept">The folders nothing is ever saved into: TrStudio's own library and the folders with models.</param>
public class WindowFileSaver(ISaveWindow aWindow, Func<IEnumerable<string>> aKept) : IFileSaver
{
    /// <inheritdoc />
    public async Task<FileSaveResult> SaveAsync(string aPath, string aTitle, CancellationToken aCancellationToken = default)
    {
        if (!File.Exists(aPath))
        {
            return Failed("the film's file is no longer in the library.");
        }

        ISavePlace? vChosen;
        try
        {
            vChosen = await aWindow.AskAsync(FileSaveName.Build(aTitle)).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return Failed("the save window could not open. Press Save the film again.");
        }

        if (vChosen is null)
        {
            return new(FileSaveState.Cancelled, "Not saved. The window was closed, and nothing was changed.");
        }

        using (vChosen)
        {
            // A film can be large: the page stays alive while it is copied.
            return await Task.Run(() => CopyAsync(aPath, vChosen, aCancellationToken), CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Writes the copy. A test makes it go wrong here.</summary>
    /// <param name="aFrom">The film.</param>
    /// <param name="aTo">The new file.</param>
    /// <param name="aStop">Ends the copy.</param>
    /// <returns>A task.</returns>
    protected virtual Task WriteAsync(Stream aFrom, Stream aTo, CancellationToken aStop) => aFrom.CopyToAsync(aTo, 1 << 20, aStop);

    private async Task<FileSaveResult> CopyAsync(string aPath, ISavePlace aPlace, CancellationToken aStop)
    {
        var vAsBefore = aPlace.Replaces ? "The file that was there is as it was." : "Nothing was put there.";
        string? vTemporary = null;
        try
        {
            var vReal = Real(aPlace.Path);
            if (aKept().Any(aFolder => IsIn(vReal, Real(aFolder))))
            {
                return Failed("that folder holds TrStudio's own library or models, and nothing is changed there. Choose another folder.");
            }

            if (IsSame(vReal, Real(aPath)))
            {
                return Failed("that is the film itself. Choose another folder or another name.");
            }

            vTemporary = aPlace.Temporary;
            await using (var vFrom = new FileStream(aPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            await using (var vTo = new FileStream(vTemporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await WriteAsync(vFrom, vTo, aStop).ConfigureAwait(false);
                vTo.Flush(true);
            }

            if (!await IsWholeAsync(aPath, vTemporary, aStop).ConfigureAwait(false))
            {
                return Failed("the copy was not whole. " + vAsBefore + " Press Save the film again.");
            }

            aPlace.Swap();
            return new(FileSaveState.Saved, $"Saved: {aPlace.Path}{(aPlace.Replaces ? " (the file that was there was replaced)" : string.Empty)}", aPlace.Path);
        }
        catch (Exception) when (!aPlace.Replaces && File.Exists(aPlace.Path))
        {
            return Failed("another file came to that name in the meantime, and it was not written over. Press Save the film again.");
        }
        catch (Exception vException)
        {
            return Failed($"{Why(vException)}. {vAsBefore}");
        }
        finally
        {
            Remove(vTemporary);
        }
    }

    private static FileSaveResult Failed(string aWhy) => new(FileSaveState.Failed, "Not saved: " + aWhy);

    private static string Why(Exception aException) => aException switch
    {
        OperationCanceledException => "the copy was stopped",
        UnauthorizedAccessException => "the Mac does not let TrStudio write there",
        // The two numbers macOS gives for a full disk and for one that can only be read.
        IOException { HResult: 28 } => "there is not enough room on that disk",
        IOException { HResult: 30 } => "that disk can only be read",
        DirectoryNotFoundException or FileNotFoundException => "the folder is no longer there",
        _ => "the copy could not be written (" + aException.Message.Trim().TrimEnd('.') + ")",
    };

    private static async Task<bool> IsWholeAsync(string aFilm, string aCopy, CancellationToken aStop)
    {
        static async Task<(long, string)> Of(string aFile, CancellationToken aEnd)
        {
            await using var vFile = new FileStream(aFile, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, true);
            return (vFile.Length, Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(vFile, aEnd).ConfigureAwait(false)));
        }

        return await Of(aFilm, aStop).ConfigureAwait(false) == await Of(aCopy, aStop).ConfigureAwait(false);
    }

    private static void Remove(string? aTemporary)
    {
        try
        {
            if (aTemporary is not null)
            {
                File.Delete(aTemporary);
            }
        }
        catch (Exception vException) when (vException is IOException or UnauthorizedAccessException)
        {
            // The rest of a copy may stay behind under its own name; the chosen file is not touched by it.
        }
    }

    // The Mac's disks do not tell capital letters apart.
    private static bool IsSame(string aOne, string aOther) => aOne.Equals(aOther, StringComparison.OrdinalIgnoreCase);

    private static bool IsIn(string aFile, string aFolder) => IsSame(aFile, aFolder) || aFile.StartsWith(aFolder + "/", StringComparison.OrdinalIgnoreCase);

    /// <summary>The path with every link on the way followed, so a second way to a kept folder is seen.</summary>
    private static string Real(string aPath)
    {
        var vReal = string.Empty;
        foreach (var vPart in System.IO.Path.GetFullPath(aPath).Normalize().Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            vReal += "/" + vPart;
            try
            {
                vReal = new FileInfo(vReal) is { LinkTarget: not null } vLink && vLink.ResolveLinkTarget(true) is { } vEnd ? vEnd.FullName.TrimEnd('/').Normalize() : vReal;
            }
            catch (Exception vException) when (vException is IOException or UnauthorizedAccessException)
            {
                // A part the Mac does not let the app look at keeps its name.
            }
        }

        return vReal;
    }
}

/// <summary>A chosen place in an ordinary folder.</summary>
/// <param name="aPath">The full path of the file to be.</param>
public sealed class FolderSavePlace(string aPath) : ISavePlace
{
    /// <inheritdoc />
    public string Path => aPath;

    /// <inheritdoc />
    public bool Replaces { get; } = File.Exists(aPath);

    /// <inheritdoc />
    public string Temporary { get; } = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(aPath)!, $".trstudio-{Guid.NewGuid():N}.part");

    /// <inheritdoc />
    public void Swap() => File.Move(Temporary, Path, Replaces);

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
