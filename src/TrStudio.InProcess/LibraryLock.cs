using System.Diagnostics;

namespace TrStudio.InProcess;

/// <summary>
/// One lock for one library (REQ-NFR-026). Every copy of the app that uses a library holds it together with the others for as long as it runs; who
/// puts a copy in the library's place, or removes a test workspace, holds it alone. So neither can begin while the other goes on, also when both start
/// in the same moment. The system gives the lock back when a process ends, however it ends.
/// </summary>
public sealed class LibraryLock : IDisposable
{
    /// <summary>What is said when a copy of the library is being put back just now.</summary>
    public const string BeingReplaced = "The library is being put back just now. Open TrStudio again in a minute.";

    private const string cEnding = ".lock";
    private readonly FileStream? objLock;

    private LibraryLock(FileStream? aLock) => objLock = aLock;

    /// <summary>The lock this process holds until it ends; null before it took one.</summary>
    public static LibraryLock? Mine { get; private set; }

    /// <summary>The lock's file: beside the marks of the open copies, never inside the library, which is moved as a whole.</summary>
    /// <param name="aArea">The app's data area.</param>
    /// <param name="aLibrary">The library's folder.</param>
    /// <returns>Its path.</returns>
    public static string FileOf(string aArea, string aLibrary) =>
        Path.Combine(aArea, OpenCopies.FolderName, Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(aLibrary))) + cEnding);

    /// <summary>Takes the lock together with others, for normal use.</summary>
    /// <param name="aArea">The app's data area.</param>
    /// <param name="aLibrary">The library's folder.</param>
    /// <param name="aWait">How long to wait for somebody who holds it alone: putting a copy back is a matter of seconds.</param>
    /// <returns>
    /// The lock, or null only while somebody else holds it alone. Where no lock can be made at all nobody can hold one alone either, so the answer is one
    /// without a file and the app starts as usual.
    /// </returns>
    public static LibraryLock? Together(string aArea, string aLibrary, TimeSpan aWait = default)
    {
        for (var vStart = Stopwatch.GetTimestamp(); ;)
        {
            var (vLock, vIsHeld) = Take(aArea, aLibrary, FileShare.ReadWrite, Open);
            if (!vIsHeld)
            {
                return new LibraryLock(vLock);
            }

            if (Stopwatch.GetElapsedTime(vStart) >= aWait)
            {
                return null;
            }

            Thread.Sleep(100);
        }
    }

    /// <summary>Takes the lock alone, to replace or remove the library.</summary>
    /// <param name="aArea">The app's data area.</param>
    /// <param name="aLibrary">The library's folder.</param>
    /// <returns>The lock, or null when anybody uses the library, when it cannot be taken, or when this disk knows no locks.</returns>
    public static LibraryLock? Alone(string aArea, string aLibrary) => Alone(aArea, aLibrary, Open);

    /// <summary>The same, with the disk given by a test.</summary>
    internal static LibraryLock? Alone(string aArea, string aLibrary, Func<string, FileShare, FileStream> aOpen)
    {
        if (Take(aArea, aLibrary, FileShare.None, aOpen).Lock is not { } vLock)
        {
            return null;
        }

        // A file that opened proves no lock: on a disk without locks the system opens it all the same and says nothing. So a second try has to fail now.
        var (vSecond, vIsHeld) = Take(aArea, aLibrary, FileShare.None, aOpen);
        vSecond?.Dispose();
        if (vIsHeld)
        {
            return new LibraryLock(vLock);
        }

        vLock.Dispose();
        return null;
    }

    /// <summary>Keeps a lock until this process ends.</summary>
    /// <param name="aLock">The lock, or null.</param>
    /// <returns>Whether there is one.</returns>
    public static bool Keep(LibraryLock? aLock)
    {
        Mine = aLock ?? Mine;
        return aLock is not null;
    }

    /// <summary>Gives the lock back. Its file stays: taking it away would let two hold "the same" lock on two files.</summary>
    public void Dispose() => objLock?.Dispose();

    private static FileStream Open(string aFile, FileShare aShare) => new(aFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, aShare);

    /// <summary>Tries once. Somebody else's lock is kept apart from a file that cannot be made or opened: only the first is worth waiting for.</summary>
    private static (FileStream? Lock, bool IsHeld) Take(string aArea, string aLibrary, FileShare aShare, Func<string, FileShare, FileStream> aOpen)
    {
        var vFile = FileOf(aArea, aLibrary);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(vFile)!);
            return (aOpen(vFile, aShare), false);
        }
        catch (Exception vException) when (vException is IOException or UnauthorizedAccessException)
        {
            return (null, vException is IOException && IsSomebodyElses(vException.HResult));
        }
    }

    /// <summary>The system's words for "another one holds it": EWOULDBLOCK on a Mac and on Linux, a sharing violation on Windows.</summary>
    private static bool IsSomebodyElses(int aCode) =>
        aCode == (OperatingSystem.IsWindows() ? unchecked((int)0x80070020) : OperatingSystem.IsLinux() ? 11 : 35);
}
