using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Infrastructure.Data;

namespace TrStudio.InProcess;

/// <summary>Where the whole copies of the library are kept, and for which version of the app the next one is made.</summary>
/// <param name="Folder">The folder of the copies. It is beside the library and never inside it.</param>
/// <param name="Build">This version of the app; a library that this version opened before is not copied again.</param>
/// <param name="AtEveryStart">True for a test workspace, so that a check sees a copy being made.</param>
public sealed record LibraryCopies(string Folder, string Build, bool AtEveryStart = false)
{
    /// <summary>The folder of the copies beside the app's own library.</summary>
    public const string FolderName = "TrStudio-copies";

    /// <summary>What a test workspace's copies add to its name. No workspace can have this name itself.</summary>
    public const string WorkspaceEnding = ".copies";

    /// <summary>The copies of a library of this app; null for a test library of a Debug build, of which none are made.</summary>
    /// <param name="aLibrary">The library the app opens.</param>
    /// <returns>Where its copies are.</returns>
    public static LibraryCopies? Of(DesktopLibrary aLibrary)
    {
        ArgumentNullException.ThrowIfNull(aLibrary);
        return aLibrary.Refusal is not null || (aLibrary.TestName is not null && !aLibrary.IsWorkspace) ? null
            : aLibrary.IsWorkspace ? new LibraryCopies(aLibrary.DataFolder + WorkspaceEnding, LibraryCopy.ThisBuild, AtEveryStart: true)
            : new LibraryCopies(Path.Combine(Path.GetDirectoryName(aLibrary.DataFolder)!, FolderName), LibraryCopy.ThisBuild);
    }
}

/// <summary>A kept copy.</summary>
/// <param name="Folder">Its folder.</param>
/// <param name="MadeUtc">When it was made.</param>
public sealed record KeptCopy(string Folder, DateTime MadeUtc);

/// <summary>
/// The way back (REQ-NFR-026). Before a new version of the app opens a library for the first time it makes a whole copy of it, looks the copy over
/// and says where it is. Without that copy it does not open the library. The databases are copied with SQLite's own backup, every other file as a
/// clone, which takes no room on this Mac's disk until one of the two changes. Links are copied as links and never followed. Nothing here ever
/// removes a finished copy. Only the app does this: no script may read the library.
/// </summary>
public static partial class LibraryCopy
{
    /// <summary>The argument that puts a copy back and ends: the copy's name, or <c>last</c>.</summary>
    public const string PutBackArgument = "--put-library-back";

    /// <summary>The file in the library that says which version opened it last.</summary>
    public const string OpenedByFile = "opened-by-version.txt";

    /// <summary>The steps, kept beside each copy.</summary>
    public const string StepsFile = "How to put this copy back.txt";

    /// <summary>The first words of the log line that says where a copy is, for the scripts.</summary>
    public const string MadeLine = "A whole copy of the library was made before this version opened it:";

    /// <summary>The first words when a copy was put back, for the scripts.</summary>
    public const string PutBackLine = "The library is back as it was:";

    private const string NoteFile = "copy.json";
    private const string LibraryPart = "library";
    private const string Unfinished = ".unfinished-";
    private const long SpareRoom = 1_000_000_000;
    private const int Ends = 64 * 1024;

    // What the app itself puts into an empty folder before the library is opened.
    private static readonly string[] OfTheStart = ["logs", TestWorkspace.TemporaryFolder, TestWorkspace.MarkerFile, DeviceIdentity.FileName, OpenedByFile];

    /// <summary>This version of the app: the builds of the parts that read and change a library.</summary>
    public static string ThisBuild { get; } = string.Join('-', new[] { typeof(TrStudioDb.SqliteDatabaseMigrator), typeof(DbConnectionFactory), typeof(LibraryCopy), typeof(TrStudio.Models.ApiRoutes) }
        .Select(static aPart => aPart.Assembly.ManifestModule.ModuleVersionId.ToString("N")));

    /// <summary>The copy the arguments ask to put back, or null. An argument without a name gives an empty one, which is refused.</summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <returns>The name.</returns>
    public static string? Asked(IReadOnlyList<string> aArguments)
    {
        ArgumentNullException.ThrowIfNull(aArguments);
        var vAt = aArguments.ToList().IndexOf(PutBackArgument);
        return vAt < 0 ? null : vAt + 1 < aArguments.Count ? aArguments[vAt + 1] : string.Empty;
    }

    /// <summary>Makes the copy when this version has not opened this library before, and notes that it has now.</summary>
    /// <param name="aLibrary">The library's folder; nothing in it is open yet.</param>
    /// <param name="aCopies">Where copies are kept.</param>
    /// <param name="aLog">The log.</param>
    /// <returns>The new copy's folder; null when none was needed.</returns>
    /// <exception cref="IOException">The copy could not be made or is not like the library. The library was not changed.</exception>
    public static string? MakeBeforeOpening(string aLibrary, LibraryCopies aCopies, ILogger aLog)
    {
        ArgumentNullException.ThrowIfNull(aCopies);
        var vLibrary = Path.GetFullPath(aLibrary);
        var vFolder = Path.GetFullPath(aCopies.Folder);
        var vOpenedBy = Path.Combine(vLibrary, OpenedByFile);
        var vBefore = File.Exists(vOpenedBy) ? File.ReadAllText(vOpenedBy).Trim() : null;
        if (vBefore == aCopies.Build && !aCopies.AtEveryStart)
        {
            return null;
        }

        string? vKept = null;
        if (Directory.Exists(vLibrary) && Directory.EnumerateFileSystemEntries(vLibrary).Any(static aEntry => !OfTheStart.Contains(Path.GetFileName(aEntry))))
        {
            vKept = Make(vLibrary, vFolder, vBefore, aCopies.Build);
            aLog.LogInformation("{Made} {Folder}", MadeLine, vKept);
        }

        Directory.CreateDirectory(vLibrary);
        var vNew = vOpenedBy + ".new";
        File.WriteAllText(vNew, aCopies.Build);
        File.Move(vNew, vOpenedBy, overwrite: true);
        return vKept;
    }

    /// <summary>The newest finished copy, or null.</summary>
    /// <param name="aCopies">The folder of the copies.</param>
    /// <returns>The copy.</returns>
    public static KeptCopy? Last(string aCopies) => Directory.Exists(aCopies)
        ? new DirectoryInfo(aCopies).EnumerateDirectories().Where(static aOne => IsCopy(aOne.FullName)).OrderByDescending(static aOne => aOne.Name, StringComparer.Ordinal)
            .Select(static aOne => new KeptCopy(aOne.FullName, JsonSerializer.Deserialize<Note>(File.ReadAllText(Path.Combine(aOne.FullName, NoteFile)))!.MadeUtc)).FirstOrDefault()
        : null;

    /// <summary>Puts a copy in the library's place. The library that is there now is kept beside the copies, and the copy itself stays as well.</summary>
    /// <param name="aLibrary">The library's folder.</param>
    /// <param name="aCopies">Where copies are kept.</param>
    /// <param name="aName">The copy's name, or <c>last</c>.</param>
    /// <param name="aAnotherCopyRuns">Whether another copy of the app is open.</param>
    /// <returns>The line to say, and the exit code: 0 done, 3 refused and nothing changed.</returns>
    public static (string Line, int Code) PutBack(string aLibrary, LibraryCopies aCopies, string aName, Func<bool> aAnotherCopyRuns)
    {
        ArgumentNullException.ThrowIfNull(aCopies);
        ArgumentNullException.ThrowIfNull(aAnotherCopyRuns);
        static (string, int) No(string aWhy) => ($"{TestWorkspace.Refused} {aWhy} The library was not changed.", 3);
        try
        {
            if (aAnotherCopyRuns())
            {
                return No("TrStudio is open. Close it first.");
            }

            var (vLibrary, vFolder) = (Path.GetFullPath(aLibrary), Path.GetFullPath(aCopies.Folder));
            var vCopy = aName == "last" ? Last(vFolder)?.Folder : CopyName().IsMatch(aName) ? Path.Combine(vFolder, aName) : null;
            if (vCopy is null || !IsCopy(vCopy))
            {
                return No("There is no such copy of the library.");
            }

            if (IsLink(vLibrary) || IsLink(vFolder))
            {
                return No("The library's folder is a link, so it is not replaced.");
            }

            // Whole and in place beside it first; the library itself is then only renamed.
            var vNew = Path.Combine(vFolder, $"{Unfinished}back-{Guid.NewGuid():N}");
            var vAside = Path.Combine(vFolder, $"replaced-{DateTime.Now:yyyy-MM-dd-HHmmss}-{Guid.NewGuid().ToString("N")[..4]}");
            try
            {
                CopyFolder(Path.Combine(vCopy, LibraryPart), vNew, [], new Note());
                if (Difference(Path.Combine(vCopy, LibraryPart), vNew) is { } vOther)
                {
                    return No($"The copy could not be read whole ({vOther}).");
                }

                if (Directory.Exists(vLibrary))
                {
                    Directory.Move(vLibrary, vAside);
                }

                try
                {
                    Directory.Move(vNew, vLibrary);
                }
                catch (Exception) when (Directory.Exists(vAside) && !Directory.Exists(vLibrary))
                {
                    Directory.Move(vAside, vLibrary);
                    throw;
                }
            }
            finally
            {
                if (Directory.Exists(vNew))
                {
                    Directory.Delete(vNew, recursive: true);
                }
            }

            return ($"{PutBackLine} {Path.GetFileName(vCopy)}. What was there until now is kept in {vAside}", 0);
        }
        catch (Exception vException) when (vException is IOException or UnauthorizedAccessException or SqliteException or JsonException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return No($"The copy could not be put back ({vException.Message}).");
        }
    }

    /// <summary>The first thing in which a copy is not like what it was made from, or null.</summary>
    /// <param name="aFrom">The library.</param>
    /// <param name="aTo">The copy.</param>
    /// <returns>A file's or folder's path inside the library, and what is different.</returns>
    internal static string? Difference(string aFrom, string aTo)
    {
        foreach (var (vEntry, vRelative) in Walk(aFrom, string.Empty))
        {
            var vCopied = Path.Combine(aTo, vRelative);
            if (vEntry.LinkTarget is { } vTarget)
            {
                if (new FileInfo(vCopied).LinkTarget != vTarget)
                {
                    return $"{vRelative}: the link is not the same";
                }
            }
            else if (vEntry is DirectoryInfo)
            {
                if (!Directory.Exists(vCopied))
                {
                    return $"{vRelative}: the folder is missing";
                }
            }
            else if (IsOfTheLog(vRelative) || IsBesideADatabase(vEntry.FullName))
            {
                // The log is being written while the copy is made; what is beside an open database is in its copy already.
            }
            else if (!File.Exists(vCopied))
            {
                if (!IsNoFile(vEntry.FullName))
                {
                    return $"{vRelative}: the file is missing";
                }
            }
            else if (IsDatabase(vEntry.FullName))
            {
                if (DatabaseDifference(vEntry.FullName, vCopied) is { } vOther)
                {
                    return $"{vRelative}: {vOther}";
                }
            }
            else if (!AreAlike(vEntry.FullName, vCopied))
            {
                return $"{vRelative}: the file is not the same";
            }
        }

        return null;
    }

    private static string Make(string aLibrary, string aFolder, string? aBefore, string aBuild)
    {
        if (IsLink(aFolder))
        {
            throw new IOException("the folder for the copies is a link.");
        }

        Directory.CreateDirectory(aFolder);
        foreach (var vOld in Directory.EnumerateDirectories(aFolder, Unfinished + "*").Where(static aOne => !IsLink(aOne)))
        {
            Directory.Delete(vOld, recursive: true);
        }

        var vNow = DateTime.Now;
        while (Path.Exists(Path.Combine(aFolder, NameOf(vNow))))
        {
            Thread.Sleep(200);
            vNow = DateTime.Now;
        }

        var vName = NameOf(vNow);
        var vWork = Path.Combine(aFolder, Unfinished + vName);
        var vNote = new Note { MadeUtc = vNow.ToUniversalTime(), Library = aLibrary, OpenedBefore = aBefore ?? "a version from before 1 January 2027", MadeBy = aBuild };
        try
        {
            var vCopy = Path.Combine(vWork, LibraryPart);
            CopyFolder(aLibrary, vCopy, [aFolder], vNote);
            if (Difference(aLibrary, vCopy) is { } vOther)
            {
                throw new IOException($"the copy is not the same as the library ({vOther}).");
            }

            File.WriteAllText(Path.Combine(vWork, NoteFile), JsonSerializer.Serialize(vNote, new JsonSerializerOptions { WriteIndented = true }));
            File.WriteAllText(Path.Combine(vWork, StepsFile), Steps(aLibrary, Path.Combine(aFolder, vName)));
            Directory.Move(vWork, Path.Combine(aFolder, vName));
            return Path.Combine(aFolder, vName);
        }
        catch
        {
            if (Directory.Exists(vWork))
            {
                Directory.Delete(vWork, recursive: true);
            }

            throw;
        }
    }

    private static string NameOf(DateTime aTime) => aTime.ToString("yyyy-MM-dd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);

    private static string Steps(string aLibrary, string aCopy) => $"""
        This is your whole TrStudio library as it was before a new version of TrStudio opened it for the first time.
        TrStudio never changes or removes this copy.

        How to put it back, in Finder:

        1. Close TrStudio.
        2. In Finder choose Go, then Go to Folder, and give this folder:
           {Path.GetDirectoryName(aLibrary)}
        3. Rename the folder "{Path.GetFileName(aLibrary)}" to "{Path.GetFileName(aLibrary)} newer". Do not delete it.
        4. In Finder choose Go, then Go to Folder, and give this folder:
           {aCopy}
        5. Click the folder "{LibraryPart}" once and choose Edit, Copy.
        6. Go back to the folder of step 2 and choose Edit, Paste.
        7. Rename the pasted folder "{LibraryPart}" to "{Path.GetFileName(aLibrary)}".
        8. Open TrStudio.

        If you also want the older TrStudio app, put the app back before step 8.
        """;

    private static void CopyFolder(string aFrom, string aTo, string[] aNot, Note aNote)
    {
        Directory.CreateDirectory(aTo);
        foreach (var vEntry in Entries(aFrom))
        {
            var vTo = Path.Combine(aTo, vEntry.Name);
            if (aNot.Contains(vEntry.FullName))
            {
                continue;
            }

            if (vEntry.LinkTarget is { } vTarget)
            {
                File.CreateSymbolicLink(vTo, vTarget);
                aNote.Links++;
            }
            else if (vEntry is DirectoryInfo)
            {
                CopyFolder(vEntry.FullName, vTo, aNot, aNote);
            }
            else if (IsNoFile(vEntry.FullName))
            {
                aNote.NotCopied.Add(vEntry.FullName);
            }
            else if (IsDatabase(vEntry.FullName))
            {
                BackUp(vEntry.FullName, vTo);
                aNote.Databases++;
            }
            else if (!IsBesideADatabase(vEntry.FullName))
            {
                CopyFile(vEntry.FullName, vTo);
                aNote.Files++;
                aNote.Bytes += new FileInfo(vTo).Length;
            }
        }
    }

    private static IEnumerable<(FileSystemInfo Entry, string Relative)> Walk(string aFolder, string aRelative)
    {
        foreach (var vEntry in Entries(aFolder))
        {
            var vRelative = Path.Combine(aRelative, vEntry.Name);
            yield return (vEntry, vRelative);
            if (vEntry is DirectoryInfo && vEntry.LinkTarget is null)
            {
                foreach (var vBelow in Walk(vEntry.FullName, vRelative))
                {
                    yield return vBelow;
                }
            }
        }
    }

    // Everything, the hidden ones too; what may not be read is an error and not left out.
    private static IEnumerable<FileSystemInfo> Entries(string aFolder) =>
        new DirectoryInfo(aFolder).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false });

    private static void CopyFile(string aFrom, string aTo)
    {
        if ((OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst()) && Clone(aFrom, aTo, 1) == 0)
        {
            return;
        }

        // Another kind of disk: a full copy, when there is room for it.
        Room(aFrom, aTo);
        File.Copy(aFrom, aTo);
    }

    private static void Room(string aFrom, string aTo)
    {
        if (new DriveInfo(Path.GetDirectoryName(aTo)!).AvailableFreeSpace < new FileInfo(aFrom).Length + SpareRoom)
        {
            throw new IOException("there is not enough free room on the disk for a copy.");
        }
    }

    private static void BackUp(string aFrom, string aTo)
    {
        Room(aFrom, aTo);

        // Read only first, so that even SQLite changes nothing in the library; a database that a crash left open must be put in order to be read.
        try
        {
            BackUp(aFrom, aTo, SqliteOpenMode.ReadOnly);
        }
        catch (SqliteException vException) when (vException.SqliteErrorCode is 8 or 14)
        {
            File.Delete(aTo);
            BackUp(aFrom, aTo, SqliteOpenMode.ReadWrite);
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(aTo, File.GetUnixFileMode(aFrom));
        }
    }

    private static void BackUp(string aFrom, string aTo, SqliteOpenMode aMode)
    {
        using var vFrom = Open(aFrom, aMode);
        using var vTo = Open(aTo, SqliteOpenMode.ReadWriteCreate);
        vFrom.BackupDatabase(vTo);
    }

    private static string? DatabaseDifference(string aFrom, string aTo)
    {
        using var vFrom = Open(aFrom, SqliteOpenMode.ReadOnly);
        using var vTo = Open(aTo, SqliteOpenMode.ReadWrite);
        var vWhole = Read(vTo, "PRAGMA integrity_check");

        // A fault the library had before is in a true copy of it as well.
        return !vWhole.SequenceEqual(["ok"]) && !vWhole.SequenceEqual(Read(vFrom, "PRAGMA integrity_check")) ? "the copied database is not whole"
            : !Rows(vTo).SequenceEqual(Rows(vFrom)) ? "the copied database does not hold the same rows" : null;
    }

    private static List<string> Rows(SqliteConnection aDatabase) =>
        [.. Read(aDatabase, "SELECT name FROM sqlite_master WHERE type = 'table' AND sql NOT LIKE '%VIRTUAL TABLE%' ORDER BY name")
            .Select(aTable => $"{aTable}={Read(aDatabase, $"SELECT COUNT(*) FROM \"{aTable.Replace("\"", "\"\"", StringComparison.Ordinal)}\"")[0]}")];

    private static List<string> Read(SqliteConnection aDatabase, string aSql)
    {
        using var vCommand = aDatabase.CreateCommand();
        vCommand.CommandText = aSql;
        using var vReader = vCommand.ExecuteReader();
        var vAll = new List<string>();
        while (vReader.Read())
        {
            vAll.Add(vReader.GetValue(0).ToString() ?? string.Empty);
        }

        return vAll;
    }

    private static SqliteConnection Open(string aPath, SqliteOpenMode aMode)
    {
        var vDatabase = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = aPath, Mode = aMode, Pooling = false }.ToString());
        vDatabase.Open();
        return vDatabase;
    }

    private static bool AreAlike(string aOne, string aOther)
    {
        using var vOne = Look(aOne);
        using var vOther = Look(aOther);
        if (vOne.Length != vOther.Length)
        {
            return false;
        }

        foreach (var vFrom in new[] { 0, Math.Max(0, vOne.Length - Ends) })
        {
            (vOne.Position, vOther.Position) = (vFrom, vFrom);
            var (vFirst, vSecond) = (new byte[Ends], new byte[Ends]);
            if (vOne.ReadAtLeast(vFirst, Ends, false) != vOther.ReadAtLeast(vSecond, Ends, false) || !vFirst.AsSpan().SequenceEqual(vSecond))
            {
                return false;
            }
        }

        return true;
    }

    private static FileStream Look(string aPath) => new(aPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static bool IsDatabase(string aPath)
    {
        using var vFile = Look(aPath);
        var vStart = new byte[16];
        return vFile.ReadAtLeast(vStart, 16, false) == 16 && vStart.AsSpan().SequenceEqual("SQLite format 3\0"u8);
    }

    private static bool IsBesideADatabase(string aPath) => new[] { "-wal", "-shm", "-journal" }
        .Any(aEnding => aPath.EndsWith(aEnding, StringComparison.Ordinal) && aPath[..^aEnding.Length] is var vDatabase && File.Exists(vDatabase) && IsDatabase(vDatabase));

    // A socket or a pipe that a closed app left behind: there is nothing in it to copy.
    private static bool IsNoFile(string aPath)
    {
        try
        {
            using var vFile = Look(aPath);
            return !vFile.CanSeek;
        }
        catch (IOException) when (File.Exists(aPath) && new FileInfo(aPath).Length == 0)
        {
            return true;
        }
    }

    private static bool IsOfTheLog(string aRelative) => aRelative.StartsWith("logs" + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    private static bool IsLink(string aPath) => new FileInfo(aPath).LinkTarget is not null;

    private static bool IsCopy(string aFolder) => !IsLink(aFolder) && CopyName().IsMatch(Path.GetFileName(aFolder)) && File.Exists(Path.Combine(aFolder, NoteFile)) && Directory.Exists(Path.Combine(aFolder, LibraryPart));

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}-\d{6}$")]
    private static partial Regex CopyName();

    [DllImport("libc", EntryPoint = "clonefile", SetLastError = true)]
    private static extern int Clone([MarshalAs(UnmanagedType.LPUTF8Str)] string aFrom, [MarshalAs(UnmanagedType.LPUTF8Str)] string aTo, uint aNoFollow);

    private sealed class Note
    {
        public DateTime MadeUtc { get; set; }

        public string Library { get; set; } = string.Empty;

        public string OpenedBefore { get; set; } = string.Empty;

        public string MadeBy { get; set; } = string.Empty;

        public int Files { get; set; }

        public long Bytes { get; set; }

        public int Databases { get; set; }

        public int Links { get; set; }

        public List<string> NotCopied { get; set; } = [];
    }
}
