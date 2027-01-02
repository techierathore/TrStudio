namespace TrStudio.InProcess;

/// <summary>
/// Which copies of the app are open (REQ-NFR-026). Each one holds a locked file of its own in the app's data area for as long as it runs, and the others
/// look at the locks. The list of the computer's processes cannot say it: inside the Mac app's sandbox it did not show a second copy that was open
/// (1 January 2027). The system takes the lock away when a process ends, however it ends, so a file that is left says nothing and is cleared.
/// </summary>
public sealed class OpenCopies : IDisposable
{
    /// <summary>The folder of the locked files, beside the library and never inside it.</summary>
    public const string FolderName = "TrStudio-open";

    private const string cEnding = ".open";
    private readonly string strFolder;
    private readonly string strMine;
    private readonly FileStream objLock;

    private OpenCopies(string aFolder, string aMine, FileStream aLock)
    {
        strFolder = aFolder;
        strMine = aMine;
        objLock = aLock;
    }

    /// <summary>This process's own mark; null until <see cref="Enter"/>, and when it could not be made.</summary>
    public static OpenCopies? Mine { get; private set; }

    /// <summary>Whether this process was to have a mark and could not make one. Then nobody can say who else is open.</summary>
    public static bool CannotTell { get; private set; }

    /// <summary>Marks this process as open until it ends. It never stops a start: a mark that cannot be made only closes what stands on it.</summary>
    /// <param name="aArea">The app's data area.</param>
    public static void Enter(string aArea)
    {
        if (Mine is null)
        {
            Mine = Mark(aArea);
            CannotTell = Mine is null;
        }
    }

    /// <summary>Makes one mark.</summary>
    /// <param name="aArea">The app's data area.</param>
    /// <returns>The mark, or null when it cannot be made.</returns>
    public static OpenCopies? Mark(string aArea)
    {
        var vFolder = Path.Combine(aArea, FolderName);
        for (var vTry = 0; vTry < 5; vTry++)
        {
            try
            {
                Directory.CreateDirectory(vFolder);
                var vMine = Path.Combine(vFolder, $"{Environment.ProcessId}-{Guid.NewGuid():N}{cEnding}");
                var vLock = new FileStream(vMine, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                // Another copy may have taken the new file for a left one in the moment before it was locked.
                if (File.Exists(vMine))
                {
                    return new OpenCopies(vFolder, vMine, vLock);
                }

                vLock.Dispose();
            }
            catch (IOException)
            {
                // Once more, with another name.
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>Whether another copy is open now.</summary>
    /// <returns>True when one holds its lock, and when a file cannot be looked at.</returns>
    public bool AnotherIsOpen()
    {
        var vFound = false;
        foreach (var vFile in Directory.EnumerateFiles(strFolder, "*" + cEnding).Where(aFile => aFile != strMine).ToArray())
        {
            try
            {
                using var vLeft = new FileStream(vFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                // Nobody holds it: the process that made it is gone. Cleared while it is held here, so that nobody takes it meanwhile.
                File.Delete(vFile);
            }
            catch (FileNotFoundException)
            {
                // It ended just now.
            }
            catch (Exception vException) when (vException is IOException or UnauthorizedAccessException)
            {
                vFound = true;
            }
        }

        return vFound;
    }

    /// <summary>Takes the mark away.</summary>
    public void Dispose()
    {
        try
        {
            File.Delete(strMine);
        }
        catch (Exception vException) when (vException is IOException or UnauthorizedAccessException)
        {
            // It is cleared by the next one that looks.
        }

        objLock.Dispose();
    }
}
