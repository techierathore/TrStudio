using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// Owner run of 10 Dec 2026: a "{" showed as text on Episodes and on Hardware &amp; Setup. An <c>@if</c> was taken off a
/// block in the markup and its braces were left behind; Razor writes a lone "{" in markup as text. This reads every page's
/// markup (before <c>@code</c>) and fails on a line that is only "{" when the line above it opens no block.
/// </summary>
public class StrayBraceRuleTests
{
    private static readonly string[] BlockOpeners = ["@if", "if ", "if(", "else", "@foreach", "foreach", "@for", "for ", "for(",
        "@while", "while", "@switch", "switch", "case ", "default:", "@using", "using", "@lock", "@try", "try", "catch", "finally", "@do", "do",
        "@{", "@code", "@functions"];

    [Fact(DisplayName = "No page shows a stray brace: every lone { in markup opens a block")]
    public void NoLoneBraceInMarkup()
    {
        var vFound = new List<string>();
        foreach (var vFile in Directory.GetFiles(Path.Combine(RepoPaths.Root, "src"), "*.razor", SearchOption.AllDirectories))
        {
            var vLines = File.ReadAllLines(vFile);
            for (var vIndex = 0; vIndex < vLines.Length; vIndex++)
            {
                var vLine = vLines[vIndex].Trim();
                if (vLine.StartsWith("@code", StringComparison.Ordinal) || vLine.StartsWith("@functions", StringComparison.Ordinal))
                {
                    break;
                }

                if (vLine != "{")
                {
                    continue;
                }

                var vAbove = vIndex - 1;
                while (vAbove >= 0 && (vLines[vAbove].Trim().Length == 0 || vLines[vAbove].Trim().StartsWith("@*", StringComparison.Ordinal)
                    || vLines[vAbove].Trim().StartsWith("//", StringComparison.Ordinal)))
                {
                    vAbove--;
                }

                var vPrevious = vAbove >= 0 ? vLines[vAbove].Trim() : string.Empty;
                var vOpens = BlockOpeners.Any(aOpener => vPrevious.StartsWith(aOpener, StringComparison.Ordinal))
                    || vPrevious.EndsWith(')') || vPrevious.EndsWith("=>", StringComparison.Ordinal);
                if (!vOpens)
                {
                    vFound.Add($"{Path.GetRelativePath(RepoPaths.Root, vFile)}:{vIndex + 1}");
                }
            }
        }

        Assert.True(vFound.Count == 0, "A lone { in markup shows as text on the page: " + string.Join(", ", vFound));
    }
}
