namespace TrStudio.Tests.Unit.Setup;

/// <summary>Only ComfyUI makes video on this Mac: no entitlement and no source names the program that was removed or its folder.</summary>
public class NoOutsideVideoProgramTests
{
    private static string Repo()
    {
        var vDir = new DirectoryInfo(AppContext.BaseDirectory);
        while (vDir is not null && !File.Exists(Path.Combine(vDir.FullName, "TrStudio.slnx")))
        {
            vDir = vDir.Parent;
        }

        return vDir!.FullName;
    }

    [Fact(DisplayName = "REQ-NFR-028 NoEntitlementAndNoSourceNamesTheRemovedVideoProgram")]
    public void NoEntitlementAndNoSourceNamesTheRemovedVideoProgram()
    {
        var vRepo = Repo();
        var vFound = RepoScan.Files("REQ-NFR-028 removed video program", ["src", "tools"], [".cs", ".razor", ".plist", ".sh", ".py", ".md", ".json", ".sql", ".js", ".css"],
                ["src/TrStudio/Platforms/MacCatalyst/Entitlements.plist", "src/TrStudio.Engine/DependencyInjection/TechieRagModule.cs", "tools/mac-install.sh"],
                aPath => !aPath.Split('/').Contains("lib"))
            .Where(aPath =>
            {
                var vText = File.ReadAllText(aPath);
                return vText.Contains("h3.c", StringComparison.OrdinalIgnoreCase) || vText.Contains("AI-Tools", StringComparison.OrdinalIgnoreCase);
            })
            .Select(aPath => Path.GetRelativePath(vRepo, aPath))
            .ToList();

        Assert.Empty(vFound);
    }
}
