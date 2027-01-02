using System.Collections.Concurrent;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit;

/// <summary>
/// The files a source rule reads, with proof that it read some (integration of 1 January 2027). A rule that skips folders by name once skipped
/// everything, because the whole project lay under a folder called bin, and passed without opening a file. Here a folder is skipped only by its
/// place inside the project, a scan that finds no file fails, and so does one that misses a file it must know. Every count goes to
/// <c>tests/.artifacts/verify/rule-scans.txt</c>.
/// </summary>
internal static class RepoScan
{
    private static readonly string[] AlwaysSkipped = ["bin", "obj", "out", "node_modules", ".artifacts", "TestResults"];
    private static readonly ConcurrentDictionary<string, int> Counts = new(StringComparer.Ordinal);
    private static readonly Lock Gate = new();

    /// <summary>The files of a rule, after every filter.</summary>
    /// <param name="aRule">The rule's name, for the report.</param>
    /// <param name="aRoots">Folders, from the project folder.</param>
    /// <param name="aExtensions">The kinds of file.</param>
    /// <param name="aMustHold">Files the rule must have among them, from the project folder; at least one, so a wrong root cannot pass.</param>
    /// <param name="aWhere">A further filter on the path from the project folder.</param>
    /// <returns>Full paths; never empty.</returns>
    public static IReadOnlyList<string> Files(string aRule, IEnumerable<string> aRoots, IEnumerable<string> aExtensions, IEnumerable<string> aMustHold, Func<string, bool>? aWhere = null)
        => FilesUnder(RepoPaths.Root, aRule, aRoots, aExtensions, aMustHold, aWhere);

    /// <summary>The same over a project folder that is given, so the helper itself can be tested.</summary>
    internal static IReadOnlyList<string> FilesUnder(string aProject, string aRule, IEnumerable<string> aRoots, IEnumerable<string> aExtensions, IEnumerable<string> aMustHold, Func<string, bool>? aWhere = null)
    {
        var vKinds = aExtensions.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var vFiles = new List<string>();
        foreach (var vRoot in aRoots)
        {
            var vHere = Directory.EnumerateFiles(Path.Combine(aProject, vRoot), "*", SearchOption.AllDirectories)
                .Where(aPath => vKinds.Contains(Path.GetExtension(aPath)) && !IsSkipped(aProject, aPath) && (aWhere is null || aWhere(Relative(aProject, aPath))))
                .ToList();
            Assert.True(vHere.Count > 0, $"{aRule}: no file was read under {vRoot}, so the rule proves nothing.");
            vFiles.AddRange(vHere);
        }

        var vKnown = aMustHold.ToList();
        Assert.True(vKnown.Count > 0, $"{aRule}: name a file the scan must read.");
        var vRead = vFiles.Select(aPath => Relative(aProject, aPath)).ToHashSet(StringComparer.Ordinal);
        var vMissed = vKnown.Where(aFile => !vRead.Contains(aFile)).ToList();
        Assert.True(vMissed.Count == 0, $"{aRule}: {vFiles.Count} files were read, but not {string.Join(", ", vMissed)}.");
        Report(aProject, aRule, vFiles.Count);
        return vFiles;
    }

    /// <summary>Whether a file lies in a folder no rule reads, judged from the project folder down.</summary>
    private static bool IsSkipped(string aProject, string aPath)
        => Relative(aProject, aPath).Split('/').SkipLast(1).Any(aPart => AlwaysSkipped.Contains(aPart, StringComparer.OrdinalIgnoreCase));

    private static string Relative(string aProject, string aPath) => Path.GetRelativePath(aProject, aPath).Replace(Path.DirectorySeparatorChar, '/');

    private static void Report(string aProject, string aRule, int aCount)
    {
        if (!string.Equals(aProject, RepoPaths.Root, StringComparison.Ordinal))
        {
            return;
        }

        lock (Gate)
        {
            Counts[aRule] = aCount;
            var vFolder = Path.Combine(RepoPaths.Root, "tests", ".artifacts", "verify");
            Directory.CreateDirectory(vFolder);
            File.WriteAllLines(Path.Combine(vFolder, $"rule-scans-{Environment.ProcessId}.txt"),
                Counts.OrderBy(aOne => aOne.Key, StringComparer.Ordinal).Select(aOne => $"{aOne.Value,6}  {aOne.Key}").Prepend("project " + RepoPaths.Root));
        }
    }
}

/// <summary>The scan helper itself: it may not pass on nothing.</summary>
public class RepoScanTests
{
    [Fact(DisplayName = "REQ-NFR-014 a source rule under a folder named bin or .artifacts still reads its files")]
    public void AFolderAboveTheProjectSkipsNothing()
    {
        foreach (var vAbove in new[] { "bin", ".artifacts", "out" })
        {
            var vProject = Project(vAbove);
            var vFiles = RepoScan.FilesUnder(vProject, "helper", ["src"], [".cs"], ["src/A.cs"]);
            Assert.Equal([Path.Combine(vProject, "src", "A.cs")], vFiles);
        }
    }

    [Fact(DisplayName = "REQ-NFR-014 a source rule that reads no file, or misses a file it must know, fails")]
    public void NothingReadIsAFailure()
    {
        var vProject = Project("bin");
        Assert.Contains("proves nothing", Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => RepoScan.FilesUnder(vProject, "helper", ["src"], [".razor"], ["src/A.cs"])).Message, StringComparison.Ordinal);
        Assert.Contains("but not src/B.cs", Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => RepoScan.FilesUnder(vProject, "helper", ["src"], [".cs"], ["src/B.cs"])).Message, StringComparison.Ordinal);
    }

    private static string Project(string aAbove)
    {
        var vProject = Path.Combine(TestTemp.Root, "scan-" + Guid.NewGuid().ToString("N"), aAbove, "project");
        Directory.CreateDirectory(Path.Combine(vProject, "src", "obj"));
        File.WriteAllText(Path.Combine(vProject, "src", "A.cs"), "class A;");
        File.WriteAllText(Path.Combine(vProject, "src", "obj", "Made.cs"), "class Made;");
        return vProject;
    }
}
