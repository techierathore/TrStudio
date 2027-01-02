namespace TrStudio.Tests.Unit;

/// <summary>
/// Where tests put their throwaway files: tests/.artifacts/tmp inside the TrStudio folder, never the
/// system temp folder (owner rule, 21 Nov 2026: no file is created outside the TrStudio folder).
/// </summary>
public static class TestTemp
{
    private static readonly Lazy<string> objRoot = new(() =>
    {
        var vDirectory = new DirectoryInfo(AppContext.BaseDirectory);
        while (vDirectory != null && !File.Exists(Path.Combine(vDirectory.FullName, "TrStudio.slnx")))
        {
            vDirectory = vDirectory.Parent;
        }

        if (vDirectory == null)
        {
            throw new InvalidOperationException("TrStudio.slnx was not found above " + AppContext.BaseDirectory);
        }

        var vRoot = Path.Combine(vDirectory.FullName, "tests", ".artifacts", "tmp");
        Directory.CreateDirectory(vRoot);
        return vRoot;
    });

    /// <summary>The folder, created on first use.</summary>
    public static string Root => objRoot.Value;
}

/// <summary>Closes the connections kept open to one database file. SqliteConnection.ClearAllPools would also close those of the tests running beside this one.</summary>
public static class TestDatabase
{
    /// <summary>Closes the kept connections to this file, however it was opened.</summary>
    /// <param name="aPath">The database file.</param>
    public static void Close(string aPath)
    {
        foreach (var vText in new[] { $"Data Source={aPath}", TrStudioDb.SqliteDatabaseMigrator.BuildConnectionString(aPath), Factory(aPath) })
        {
            using var vConnection = new Microsoft.Data.Sqlite.SqliteConnection(vText);
            Microsoft.Data.Sqlite.SqliteConnection.ClearPool(vConnection);
        }
    }

    // As DbConnectionFactory opens it; the pool goes by the exact text.
    private static string Factory(string aPath) => new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = aPath, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadWriteCreate, ForeignKeys = true, DefaultTimeout = 30 }.ToString();
}
