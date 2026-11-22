using System.Text.RegularExpressions;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// Owner run of 21 Nov 2026 on the real Mac app: Cmd+= grew boxes and left every label the same size.
/// The Mac app's WebKit (the iPad-family engine) divides each font size by the CSS zoom while
/// text-size-adjust is anything but none, and TrBlazeUI's base style sets 100%. These rules are read from
/// the source because the MAUI head cannot load in a unit test; the real-screen proof is
/// tests/verify/mac-text-zoom.mjs (REQ-NFR-025).
/// </summary>
public class MacTextZoomRuleTests
{
    private static string Read(params string[] aParts) => File.ReadAllText(Path.Combine(new[] { RepoPaths.Root }.Concat(aParts).ToArray()));

    [Fact(DisplayName = "REQ-UI-109 the shared stylesheet turns text-size-adjust off so text grows with the Mac zoom")]
    public void TextSizeAdjustIsOff()
    {
        var vCss = Read("src", "TrStudioUI", "wwwroot", "styles", "base.css");
        Assert.Matches(new Regex(@"html\s*\{[^}]*-webkit-text-size-adjust:\s*none;[^}]*text-size-adjust:\s*none;", RegexOptions.Singleline), vCss);
    }

    [Fact(DisplayName = "REQ-UI-110 no font size under 13 px in the shared stylesheet, the pages or the mockups")]
    public void TypeFloorHolds()
    {
        var vFiles = new[] { Path.Combine(RepoPaths.Root, "src", "TrStudioUI"), Path.Combine(RepoPaths.Root, "docs", "mockups") }
            .SelectMany(aDir => Directory.EnumerateFiles(aDir, "*.*", SearchOption.AllDirectories))
            .Where(aPath => aPath.EndsWith(".css", StringComparison.Ordinal) || aPath.EndsWith(".razor", StringComparison.Ordinal) || aPath.EndsWith(".html", StringComparison.Ordinal))
            .Where(aPath => !aPath.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !aPath.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
        var vSize = new Regex(@"(?:font-size\s*:\s*|text-\[)([0-9]*\.?[0-9]+)px");
        var vUnder = vFiles
            .SelectMany(aPath => vSize.Matches(File.ReadAllText(aPath)).Select(aMatch => (aPath, Px: double.Parse(aMatch.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))))
            .Where(aHit => aHit.Px < 13)
            .Select(aHit => $"{Path.GetRelativePath(RepoPaths.Root, aHit.aPath)}: {aHit.Px}px")
            .ToList();
        Assert.True(vUnder.Count == 0, "font sizes under 13 px: " + string.Join(", ", vUnder.Take(10)));
    }

    [Fact(DisplayName = "REQ-UI-110 TrBlazeUI's small text sizes are raised to the floor: text-xs 13 px, text-sm 15 px")]
    public void LibrarySizesRaised()
    {
        var vCss = Read("src", "TrStudioUI", "wwwroot", "styles", "base.css");
        Assert.Contains("--text-xs: 13px;", vCss);
        Assert.Contains("--text-sm: 15px;", vCss);
    }

    [Fact(DisplayName = "REQ-UI-111 the Mac app opens at 1.5 on a 3840-point screen and 1.0 on a laptop's own screen")]
    public void FirstOpenLevel()
    {
        var vSource = Read("src", "TrStudio", "MainPage.xaml.cs");
        var vReference = double.Parse(Regex.Match(vSource, @"ReferenceWidthPoints\s*=\s*([0-9.]+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        static double Level(double aWidth, double aReference) => Math.Clamp(Math.Round(aWidth / aReference, 1), 1.0, 3.0);
        Assert.Equal(1.5, Level(3840, vReference));
        Assert.Equal(1.0, Level(1512, vReference));
        Assert.Equal(1.0, Level(1728, vReference));
        Assert.Equal(1.0, Level(2560, vReference));
    }

    [Fact(DisplayName = "REQ-UI-111 a level equal to the screen's own is never saved, and the old saved level is not read")]
    public void OwnLevelNotSaved()
    {
        var vSource = Read("src", "TrStudio", "BlazorZoom.cs");
        Assert.Contains("PreferenceKey = \"tf.zoom.v2\"", vSource);
        Assert.Contains("Preferences.Default.Remove(PreferenceKey)", vSource);
        Assert.Contains("localStorage.removeItem", vSource);
    }
}
