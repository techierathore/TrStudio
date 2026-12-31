using System.Text.RegularExpressions;

namespace TrStudio.Tests.Unit.ComfyServers;

/// <summary>REQ-NFR-032 (BRD-320): no IPv4 address is written in src/ or tools/; addresses are typed by the owner and saved.</summary>
public class NoLiteralAddressTests
{
    private static readonly Regex Ipv4 = new(@"(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?![\d.])", RegexOptions.Compiled);

    private static readonly HashSet<string> SkipFolders = new(StringComparer.Ordinal)
    {
        "bin", "obj", "node_modules", ".git", "__pycache__", ".venv", "wwwroot",
        // Vendored reference copies of other libraries' docs, not this app's code.
        ".techierag", ".trblazeui"
    };

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    { ".cs", ".razor", ".py", ".md", ".json", ".jsonc", ".sql", ".sh", ".yml", ".yaml", ".csproj", ".css", ".js", ".ts", ".txt", ".plist", ".xml" };

    private static string Root()
    {
        var vDir = new DirectoryInfo(AppContext.BaseDirectory);
        while (vDir is not null && !Directory.Exists(Path.Combine(vDir.FullName, "src")) )
        {
            vDir = vDir.Parent;
        }

        return vDir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static IEnumerable<string> Files(string aFolder)
    {
        foreach (var vFile in Directory.EnumerateFiles(aFolder))
        {
            if (Extensions.Contains(Path.GetExtension(vFile)))
            {
                yield return vFile;
            }
        }

        foreach (var vSub in Directory.EnumerateDirectories(aFolder))
        {
            if (!SkipFolders.Contains(Path.GetFileName(vSub)))
            {
                foreach (var vFile in Files(vSub))
                {
                    yield return vFile;
                }
            }
        }
    }

    [Fact(DisplayName = "REQ-NFR-032 NoIpv4LiteralInSrcOrTools")]
    public void REQ_NFR_032_NoIpv4LiteralInSrcOrTools()
    {
        var vRoot = Root();
        var vFound = new List<string>();
        foreach (var vFolder in new[] { "src", "tools" })
        {
            var vPath = Path.Combine(vRoot, vFolder);
            if (!Directory.Exists(vPath))
            {
                continue;
            }

            foreach (var vFile in Files(vPath))
            {
                var vLines = File.ReadAllLines(vFile);
                for (var vIndex = 0; vIndex < vLines.Length; vIndex++)
                {
                    // Version strings such as 1.2.3.4 in a package line are not addresses.
                    if (Ipv4.IsMatch(vLines[vIndex]) && !Regex.IsMatch(vLines[vIndex], @"[Vv]ersion|Include=|\.pth"))
                    {
                        vFound.Add($"{Path.GetRelativePath(vRoot, vFile)}:{vIndex + 1}");
                    }
                }
            }
        }

        Assert.True(vFound.Count == 0, "An IPv4 address is written in: " + string.Join(", ", vFound));
    }
}
