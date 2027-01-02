using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.InProcess;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// REQ-NFR-026: before a new version opens a library for the first time the app keeps a whole, checked copy of it; without one it opens nothing.
/// Every library here is a throw-away one under tests/.artifacts/tmp.
/// </summary>
public sealed class LibraryCopyTests : IDisposable
{
    private readonly string strRoot = Path.Combine(TestTemp.Root, "library-copy-" + Guid.NewGuid().ToString("N"));
    private readonly string strLibrary;
    private readonly string strOther;

    public LibraryCopyTests()
    {
        strLibrary = Path.Combine(strRoot, "TrStudio");
        strOther = Path.Combine(strRoot, "elsewhere.txt");
        Directory.CreateDirectory(Path.Combine(strLibrary, "assets", "2026"));
        Directory.CreateDirectory(Path.Combine(strLibrary, "users", "u-2"));
        File.WriteAllText(strOther, "not in the library");
        File.WriteAllBytes(Path.Combine(strLibrary, "assets", "2026", "film.mp4"), RandomNumberGenerator.GetBytes(300_000));
        File.WriteAllText(Path.Combine(strLibrary, "assets", "empty.txt"), string.Empty);
        File.CreateSymbolicLink(Path.Combine(strLibrary, "assets", "link.txt"), strOther);
        Before(Path.Combine(strLibrary, "TrStudio.db"), 3);
        Before(Path.Combine(strLibrary, "users", "u-2", "TrStudio.db"), 2);
    }

    private LibraryCopies Copies(string aBuild = "one") => new(Path.Combine(strRoot, LibraryCopies.FolderName), aBuild);

    [Fact(DisplayName = "REQ-NFR-026 a new version copies the whole library before it changes anything in it, once, and says on Account where the copy is")]
    public async Task ANewVersionCopiesFirst()
    {
        // The newest row is beside the database and not yet in it, as after a crash: it belongs to the copy.
        using (var vOpen = Database(Path.Combine(strLibrary, "TrStudio.db")))
        {
            Run(vOpen, "PRAGMA journal_mode = WAL; PRAGMA wal_autocheckpoint = 0; INSERT INTO \"Before\" VALUES ('the newest')");
            Assert.True(new FileInfo(Path.Combine(strLibrary, "TrStudio.db-wal")).Length > 0);
            await using var vHost = Host(Copies());
            Assert.True(await vHost.StartAsync(), vHost.StartupProblem);
            Assert.NotEmpty(vHost.AppliedScripts);
        }

        var vCopy = Assert.Single(Directory.GetDirectories(Copies().Folder));
        var vKept = Path.Combine(vCopy, "library");

        // Only what was there before: none of the tables the new version made.
        Assert.Equal("Before", Scalar(Path.Combine(vKept, "TrStudio.db"), "SELECT group_concat(name) FROM sqlite_master WHERE type = 'table'"));
        Assert.Equal(4L, Scalar(Path.Combine(vKept, "TrStudio.db"), "SELECT COUNT(*) FROM \"Before\""));
        Assert.Equal(2L, Scalar(Path.Combine(vKept, "users", "u-2", "TrStudio.db"), "SELECT COUNT(*) FROM \"Before\""));
        Assert.Equal(File.ReadAllBytes(Path.Combine(strLibrary, "assets", "2026", "film.mp4")), File.ReadAllBytes(Path.Combine(vKept, "assets", "2026", "film.mp4")));
        Assert.Equal(strOther, new FileInfo(Path.Combine(vKept, "assets", "link.txt")).LinkTarget);
        Assert.Empty(Directory.GetFiles(vKept, "*-wal", SearchOption.AllDirectories));
        Assert.Contains(strRoot, File.ReadAllText(Path.Combine(vCopy, LibraryCopy.StepsFile)), StringComparison.Ordinal);

        // The same version again: no second copy, and Account says where the first one is.
        await using (var vSame = Host(Copies()))
        {
            Assert.True(await vSame.StartAsync(), vSame.StartupProblem);
            Assert.Single(Directory.GetDirectories(Copies().Folder));
            vSame.Sessions.SignIn("t", "someone", null, TrStudio.Models.Enums.UserRole.Owner);
            using var vClient = new HttpClient(new InProcessEngineHandler(vSame)) { BaseAddress = InProcessEngineHandler.BaseAddress };
            vClient.DefaultRequestHeaders.Authorization = new("Bearer", "t");
            var vSaid = await System.Net.Http.Json.HttpClientJsonExtensions.GetFromJsonAsync<LibrarySizeResponse>(vClient, $"{ApiRoutes.Account}/library-size");
            Assert.Equal(vCopy, vSaid!.CopyFolder);
            Assert.NotNull(vSaid.CopyMadeUtc);
        }

        // Another version: one more, and the first one stays.
        await using var vNext = Host(Copies("two"));
        Assert.True(await vNext.StartAsync(), vNext.StartupProblem);
        Assert.Equal(2, Directory.GetDirectories(Copies().Folder).Length);
        Assert.True(Directory.Exists(vCopy));
    }

    [Theory(DisplayName = "REQ-NFR-026 without a copy the library is not opened, nothing in it changes, and the reason is said")]
    [InlineData("a file is in the way")]
    [InlineData("the folder is a link")]
    [InlineData("a file cannot be read")]
    public async Task WithoutACopyNothingOpens(string aWhy)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var vBad = Path.Combine(strLibrary, "assets", "2026", "film.mp4");
        switch (aWhy)
        {
            case "a file is in the way": File.WriteAllText(Copies().Folder, "x"); break;
            case "the folder is a link": Directory.CreateSymbolicLink(Copies().Folder, Directory.CreateDirectory(Path.Combine(strRoot, "real")).FullName); break;
            default: File.SetUnixFileMode(vBad, UnixFileMode.None); break;
        }

        var vDatabase = Path.Combine(strLibrary, "TrStudio.db");
        var vWas = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(vDatabase)));
        await using var vHost = Host(Copies());

        Assert.False(await vHost.StartAsync());
        Assert.Contains("did not open your library", vHost.StartupProblem, StringComparison.Ordinal);
        Assert.Contains("Nothing in it was changed", vHost.StartupProblem, StringComparison.Ordinal);
        Assert.Equal(vWas, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(vDatabase))));
        Assert.False(File.Exists(Path.Combine(strLibrary, LibraryCopy.OpenedByFile)));
        Assert.Empty(Directory.Exists(Path.Combine(strRoot, "real")) ? Directory.GetFileSystemEntries(Path.Combine(strRoot, "real")) : []);
        Assert.Empty(Directory.Exists(Copies().Folder) ? Directory.GetDirectories(Copies().Folder) : []);
        File.SetUnixFileMode(vBad, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Theory(DisplayName = "REQ-NFR-026 a copy that is not like the library is not taken for one")]
    [InlineData("film")]
    [InlineData("row")]
    [InlineData("missing")]
    [InlineData("link")]
    public void ADifferenceIsSeen(string aWhat)
    {
        var vKept = Path.Combine(LibraryCopy.MakeBeforeOpening(strLibrary, Copies(), NullLogger.Instance)!, "library");
        File.Delete(Path.Combine(strLibrary, LibraryCopy.OpenedByFile));
        Assert.Null(LibraryCopy.Difference(strLibrary, vKept));
        switch (aWhat)
        {
            case "film": File.WriteAllBytes(Path.Combine(vKept, "assets", "2026", "film.mp4"), new byte[300_000]); break;
            case "row": RunIn(Path.Combine(vKept, "users", "u-2", "TrStudio.db"), "DELETE FROM \"Before\" WHERE rowid = 1"); break;
            case "missing": Directory.Delete(Path.Combine(vKept, "users"), true); break;
            default: File.Delete(Path.Combine(vKept, "assets", "link.txt")); File.WriteAllText(Path.Combine(vKept, "assets", "link.txt"), "not in the library"); break;
        }

        Assert.NotNull(LibraryCopy.Difference(strLibrary, vKept));
    }

    [Fact(DisplayName = "REQ-NFR-026 the copy can be put back: the library is as it was, what it replaces is kept, and nothing happens while the app is open or for a wrong name")]
    public void ACopyIsPutBack()
    {
        var vCopy = LibraryCopy.MakeBeforeOpening(strLibrary, Copies(), NullLogger.Instance)!;
        var vDatabase = Path.Combine(strLibrary, "TrStudio.db");
        RunIn(vDatabase, "DELETE FROM \"Before\"; CREATE TABLE \"After\" (\"Id\" TEXT)");
        File.Delete(Path.Combine(strLibrary, "assets", "2026", "film.mp4"));
        foreach (var (vName, vIsOpen) in new[] { ("last", true), (string.Empty, false), ("../elsewhere.txt", false), (Path.GetFileName(vCopy) + "/library", false), ("2026-01-01-000000", false) })
        {
            var (vLine, vCode) = LibraryCopy.PutBack(strLibrary, Copies(), vName, () => vIsOpen);
            Assert.Equal(3, vCode);
            Assert.StartsWith(TestWorkspace.Refused, vLine, StringComparison.Ordinal);
            Assert.Equal(0L, Scalar(vDatabase, "SELECT COUNT(*) FROM \"Before\""));
        }

        var vDone = LibraryCopy.PutBack(strLibrary, Copies(), "last", static () => false);

        Assert.True(vDone.Code == 0, vDone.Line);
        Assert.Equal("Before", Scalar(vDatabase, "SELECT group_concat(name) FROM sqlite_master WHERE type = 'table'"));
        Assert.Equal(3L, Scalar(vDatabase, "SELECT COUNT(*) FROM \"Before\""));
        Assert.Equal(300_000, new FileInfo(Path.Combine(strLibrary, "assets", "2026", "film.mp4")).Length);
        Assert.False(File.Exists(Path.Combine(strLibrary, LibraryCopy.OpenedByFile)));
        var vAside = Assert.Single(Directory.GetDirectories(Copies().Folder, "replaced-*"));
        Assert.Equal("Before,After", Scalar(Path.Combine(vAside, "TrStudio.db"), "SELECT group_concat(name) FROM sqlite_master WHERE type = 'table'"));
        Assert.Null(LibraryCopy.Difference(strLibrary, Path.Combine(vCopy, "library")));
        Assert.Equal(vCopy, LibraryCopy.Last(Copies().Folder)!.Folder);
    }

    [Fact(DisplayName = "REQ-NFR-026 a library that is new has nothing to copy; the app's own library and a test workspace keep their copies apart")]
    public async Task WhoseCopies()
    {
        Directory.Delete(strLibrary, recursive: true);
        await using (var vHost = Host(Copies()))
        {
            Assert.True(await vHost.StartAsync(), vHost.StartupProblem);
        }

        Assert.False(Directory.Exists(Copies().Folder));
        var vOwn = LibraryCopies.Of(DesktopLibrary.Choose(strRoot, [], false))!;
        var vTest = LibraryCopies.Of(DesktopLibrary.Choose(strRoot, ["--library", "test-a"], false))!;
        Assert.Equal((Path.Combine(strRoot, "TrStudio-copies"), false), (vOwn.Folder, vOwn.AtEveryStart));
        Assert.Equal((Path.Combine(strRoot, "TrStudio-test-libraries", "test-a.copies"), true), (vTest.Folder, vTest.AtEveryStart));
        Assert.Equal(vOwn.Build, vTest.Build);
        Assert.Null(LibraryCopies.Of(DesktopLibrary.Choose(strRoot, ["--library", "test-a"], true)));
        Assert.Null(LibraryCopies.Of(DesktopLibrary.Choose(strRoot, ["--library", "nothing"], false)));
        Assert.Equal("last", LibraryCopy.Asked(["app", LibraryCopy.PutBackArgument, "last"]));
        Assert.Equal(string.Empty, LibraryCopy.Asked([LibraryCopy.PutBackArgument]));
        Assert.Null(LibraryCopy.Asked(["app"]));
    }

    [Fact(DisplayName = "REQ-NFR-026 a test workspace goes with its copies, and nothing opens when those are a link")]
    public void AWorkspaceGoesWithItsCopies()
    {
        var vWorkspace = DesktopLibrary.Choose(strRoot, ["--library", "test-a"], false);
        var vCopies = LibraryCopies.Of(vWorkspace)!;
        Assert.Null(TestWorkspace.Prepare(vWorkspace, strRoot, static () => false));
        Before(Path.Combine(vWorkspace.DataFolder, "TrStudio.db"), 1);
        Assert.NotNull(LibraryCopy.MakeBeforeOpening(vWorkspace.DataFolder, vCopies, NullLogger.Instance));
        Assert.Equal(0, LibraryCopy.PutBack(vWorkspace.DataFolder, vCopies, "last", static () => false).Code);
        Assert.Null(TestWorkspace.Prepare(vWorkspace, strRoot, static () => false));
        TestWorkspace.Remove(vWorkspace);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(strRoot, DesktopLibrary.TestLibrariesFolder)));

        Assert.Null(TestWorkspace.Prepare(vWorkspace, strRoot, static () => false));
        Directory.CreateSymbolicLink(vCopies.Folder, strLibrary);
        Assert.Contains("link", TestWorkspace.Prepare(vWorkspace, strRoot, static () => false), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(strLibrary, "TrStudio.db")));
    }

    public void Dispose() => Directory.Delete(strRoot, recursive: true);

    private EngineHost Host(LibraryCopies aCopies) => EngineHost.Create(new EngineHostOptions { DataFolder = strLibrary, KeyProtector = new CountingKeyProtector(), StartWorkers = false, Copies = aCopies });

    private static void Before(string aPath, int aRows)
    {
        RunIn(aPath, "CREATE TABLE \"Before\" (\"Name\" TEXT)");
        for (var vRow = 0; vRow < aRows; vRow++)
        {
            RunIn(aPath, $"INSERT INTO \"Before\" VALUES ('row {vRow}')");
        }
    }

    private static SqliteConnection Database(string aPath)
    {
        var vDatabase = new SqliteConnection($"Data Source={aPath};Pooling=False");
        vDatabase.Open();
        return vDatabase;
    }

    private static void RunIn(string aPath, string aSql)
    {
        using var vDatabase = Database(aPath);
        Run(vDatabase, aSql);
    }

    private static void Run(SqliteConnection aDatabase, string aSql)
    {
        using var vCommand = aDatabase.CreateCommand();
        vCommand.CommandText = aSql;
        vCommand.ExecuteNonQuery();
    }

    private static object Scalar(string aPath, string aSql)
    {
        using var vDatabase = Database(aPath);
        using var vCommand = vDatabase.CreateCommand();
        vCommand.CommandText = aSql;
        return vCommand.ExecuteScalar()!;
    }
}
