using System.Text.Json;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// The proof for the real-screen rows (owner run of 21 Nov 2026, point 1.3) is the run of
/// tests/verify/mac-text-zoom.mjs on the built Mac app: it writes tests/.artifacts/verify/mac-text-zoom.json.
/// This test grades that file. With no run on this machine in the last 24 hours it skips (not measured),
/// never passes.
/// </summary>
public sealed class MacTextZoomRunFactAttribute : FactAttribute
{
    public MacTextZoomRunFactAttribute()
    {
        if (!File.Exists(MacTextZoomRunTests.RunFile))
        {
            Skip = "the real-app check (tests/verify/mac-text-zoom.mjs) has not run on this machine";
        }
        else if (DateTime.UtcNow - File.GetLastWriteTimeUtc(MacTextZoomRunTests.RunFile) > TimeSpan.FromHours(24))
        {
            Skip = "the real-app check last ran more than 24 hours ago";
        }
    }
}

public class MacTextZoomRunTests
{
    internal static string RunFile => Path.Combine(RepoPaths.Root, "tests", ".artifacts", "verify", "mac-text-zoom.json");

    [MacTextZoomRunFact(DisplayName = "REQ-NFR-025 REQ-UI-109 REQ-UI-111 on the built Mac app every reached screen's text grows with the zoom and stays at 13 px or more")]
    public void RealAppRunPassed()
    {
        using var vDoc = JsonDocument.Parse(File.ReadAllText(RunFile));
        var vRoot = vDoc.RootElement;
        Assert.EndsWith("/Applications/TrStudio.app", vRoot.GetProperty("app").GetString());

        var vResults = vRoot.GetProperty("results").EnumerateArray().ToList();
        Assert.True(vResults.Count >= 20, $"the run reached {vResults.Count} screens; every screen the app has is expected");
        var vFailed = vResults.Where(aResult => !aResult.GetProperty("pass").GetBoolean())
            .Select(aResult => aResult.GetProperty("screen").GetString() + ": " + string.Join("; ", aResult.GetProperty("problems").EnumerateArray().Select(aProblem => aProblem.GetString())))
            .ToList();
        Assert.True(vFailed.Count == 0, "screens that failed on the real app: " + string.Join(" | ", vFailed));
        // macOS reports whole points: 13 px at level 1.5 is 19.5 pt, reported 19 (12.7 px). One point is allowed.
        var vLevel = vResults[0].GetProperty("level").GetDouble();
        Assert.True(vRoot.GetProperty("smallestPx").GetDouble() >= 13 - (1 / vLevel), "smallest text on any screen is under 13 px");
    }
}
