namespace TrStudio.Tests.Integration;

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
