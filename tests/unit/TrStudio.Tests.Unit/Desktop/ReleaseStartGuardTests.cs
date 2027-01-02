using System.Diagnostics;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>REQ-NFR-026: the scripts that start the released Mac app never open the owner's library, and an app that would is not started.</summary>
public sealed class ReleaseStartGuardTests
{
    [Theory(DisplayName = "REQ-NFR-026 an app that does not know test workspaces is not started by the start check")]
    [InlineData("")]
    [InlineData("<key>TrStudioTestWorkspace</key><false/>")]
    public void AnOlderAppIsNotStarted(string aKey)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var vFolder = Path.Combine(TestTemp.Root, "older-app-" + Guid.NewGuid().ToString("N"));
        var (vApp, vStarted) = (Path.Combine(vFolder, "TrStudio.app"), Path.Combine(vFolder, "started.txt"));
        Directory.CreateDirectory(Path.Combine(vApp, "Contents", "MacOS"));
        File.WriteAllText(Path.Combine(vApp, "Contents", "Info.plist"), $"""<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict>{aKey}</dict></plist>""");
        var vProgram = Path.Combine(vApp, "Contents", "MacOS", "TrStudio");
        File.WriteAllText(vProgram, $"#!/bin/bash\ntouch '{vStarted}'\n");
        File.SetUnixFileMode(vProgram, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        using var vRun = Process.Start(new ProcessStartInfo("bash", ["tests/verify/mac-release-start.sh", "--app", vApp]) { WorkingDirectory = RepoPaths.Root, RedirectStandardOutput = true, RedirectStandardError = true })!;
        var vSaid = vRun.StandardOutput.ReadToEnd();
        vRun.WaitForExit();

        Assert.Equal(2, vRun.ExitCode);
        Assert.Contains("was not started", vSaid, StringComparison.Ordinal);
        Assert.False(File.Exists(vStarted));
        Directory.Delete(vFolder, recursive: true);
    }

    [Fact(DisplayName = "REQ-NFR-026 every start of the released app in the scripts names a test workspace, and the install keeps the app that was there")]
    public void EveryStartNamesAWorkspace()
    {
        var vStart = File.ReadAllLines(Path.Combine(RepoPaths.Root, "tests", "verify", "mac-release-start.sh")).Where(aLine => !aLine.TrimStart().StartsWith('#')).ToList();
        var vStarts = vStart.Where(aLine => aLine.TrimStart().StartsWith("open ", StringComparison.Ordinal) || aLine.Contains("$(\"$EXE\"", StringComparison.Ordinal) || aLine.TrimStart().StartsWith("refuses \"", StringComparison.Ordinal)).ToList();
        Assert.True(vStarts.Count >= 5, $"{vStarts.Count} starts were found");
        Assert.All(vStarts, aLine => Assert.Contains("--library", aLine, StringComparison.Ordinal));

        var vInstall = File.ReadAllText(Path.Combine(RepoPaths.Root, "tools", "mac-install.sh"));
        Assert.DoesNotContain("open -", vInstall, StringComparison.Ordinal);
        Assert.True(vInstall.IndexOf("copy \"$PLACE\" \"$KEPT\"", StringComparison.Ordinal) is > 0 and var vKept && vKept < vInstall.IndexOf("\nput \"$BUILT\"", StringComparison.Ordinal), "the old app is kept before the new one is put in its place");
        Assert.Contains("MacTestDriver", vInstall, StringComparison.Ordinal);
    }

    [Theory(DisplayName = "REQ-NFR-026 the start check leaves none of its own copies running, however it ends, so the app from before can be put back")]
    [InlineData("does not refuse a second copy")]
    [InlineData("says nothing of its workspace")]
    public void TheStartCheckLeavesNothingRunning(string aFault)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        // The real script with a short wait, a made-up app that only waits, and an "open" that starts it without a window.
        var vFolder = Path.Combine(TestTemp.Root, "start-check-" + Guid.NewGuid().ToString("N"));
        var (vApp, vTools) = (Path.Combine(vFolder, "TrStudio.app"), Path.Combine(vFolder, "bin"));
        var vProgram = Path.Combine(vApp, "Contents", "MacOS", "TrStudio");
        Directory.CreateDirectory(Path.GetDirectoryName(vProgram)!);
        Directory.CreateDirectory(vTools);
        Directory.CreateDirectory(Path.Combine(vFolder, "tests", "verify"));
        File.WriteAllText(Path.Combine(vApp, "Contents", "Info.plist"), """<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>TrStudioTestWorkspace</key><true/></dict></plist>""");
        var vSecond = aFault.StartsWith("does not refuse", StringComparison.Ordinal) ? "while :; do sleep 0.2; done" : "echo 'REFUSED it is open'; exit 3";
        Script(vProgram, $"case \"$*\" in *-two*) {vSecond} ;; *--remove-library*) echo \"Test workspace removed: $2\" ;; *) echo 'REFUSED no'; exit 3 ;; esac");
        Script(Path.Combine(vTools, "open"), """
            while [[ "$1" != "--args" ]]; do [[ "$1" == *.app ]] && app="$1"; shift; done; shift
            ( exec -a "$app/Contents/MacOS/TrStudio" /bin/bash -c 'while :; do sleep 0.2; done' waiting "$@" ) >/dev/null 2>&1 &
            """);
        var vStart = File.ReadAllText(Path.Combine(RepoPaths.Root, "tests", "verify", "mac-release-start.sh"));
        Assert.Contains("WAIT_SECONDS=45", vStart, StringComparison.Ordinal);
        Script(Path.Combine(vFolder, "tests", "verify", "mac-release-start.sh"), vStart.Replace("WAIT_SECONDS=45", "WAIT_SECONDS=2", StringComparison.Ordinal)
            .Replace("pgrep -f '/TrStudio\\.app/Contents/MacOS/TrStudio'", $"pgrep -f '{vProgram}'", StringComparison.Ordinal));

        var vHow = new ProcessStartInfo("bash", ["tests/verify/mac-release-start.sh", "--app", vApp]) { WorkingDirectory = vFolder, RedirectStandardOutput = true, RedirectStandardError = true };
        vHow.Environment["PATH"] = vTools + ":" + vHow.Environment["PATH"];
        using var vRun = Process.Start(vHow)!;
        var vSaid = vRun.StandardOutput.ReadToEnd() + vRun.StandardError.ReadToEnd();
        vRun.WaitForExit();

        var vLeft = Running(vProgram);
        foreach (var vId in vLeft)
        {
            using var vEnd = Process.Start("kill", ["-9", vId])!;
            vEnd.WaitForExit();
        }

        Assert.Equal(1, vRun.ExitCode);
        Assert.Contains("FAIL", vSaid, StringComparison.Ordinal);
        Assert.True(vLeft.Length == 0, $"{vLeft.Length} copies were left running after: {vSaid}");
        Directory.Delete(vFolder, recursive: true);
    }

    [Fact(DisplayName = "REQ-NFR-026 the app from before is kept outside the folder the app was built in, which may be thrown away")]
    public void TheKeptAppIsOutsideTheBuild()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        // A project, and a copy of it made for one build, as tools/mac-install.sh finds them.
        var vProject = Path.Combine(TestTemp.Root, "kept-app-" + Guid.NewGuid().ToString("N"));
        var vCopy = Path.Combine(vProject, "out", "merge-check", "TrStudio");
        foreach (var vTree in new[] { vProject, vCopy })
        {
            Directory.CreateDirectory(Path.Combine(vTree, "tools"));
            File.WriteAllText(Path.Combine(vTree, "TrStudio.slnx"), "<Solution />");
            File.Copy(Path.Combine(RepoPaths.Root, "tools", "mac-install.sh"), Path.Combine(vTree, "tools", "mac-install.sh"));
        }

        var (vCode, vKept) = Said(vCopy, "--where-kept");
        Assert.Equal(0, vCode);
        Assert.EndsWith("/tests/.artifacts/app-backups", vKept.Trim(), StringComparison.Ordinal);
        Assert.DoesNotContain("merge-check", vKept, StringComparison.Ordinal);
        foreach (var vInside in new[] { "tests/.artifacts/kept-here", vCopy, Path.Combine(vCopy, "a", "b"), "../TrStudio/kept" })
        {
            var (vRefused, vWhy) = Said(vCopy, "--built", "--backup-to", vInside);
            Assert.Equal(2, vRefused);
            Assert.Contains("outside", vWhy, StringComparison.Ordinal);
            Assert.Contains("Nothing was replaced", vWhy, StringComparison.Ordinal);
        }

        Assert.Equal(2, Said(vCopy, "--library-copy", "last").Code);
        Directory.Delete(vProject, recursive: true);

        static (int Code, string Text) Said(string aTree, params string[] aArguments)
        {
            using var vRun = Process.Start(new ProcessStartInfo("bash", ["tools/mac-install.sh", .. aArguments]) { WorkingDirectory = aTree, RedirectStandardOutput = true, RedirectStandardError = true })!;
            var vText = vRun.StandardOutput.ReadToEnd() + vRun.StandardError.ReadToEnd();
            vRun.WaitForExit();
            return (vRun.ExitCode, vText);
        }
    }

    [Theory(DisplayName = "REQ-NFR-026 a test build is never installed: the installer finds the app's own library where a released app keeps it, and a build without one is refused")]
    [InlineData("MonoBundle/.xamarin/maccatalyst-arm64", "MacTestDriver", 1)]
    [InlineData("MonoBundle", "MacTestDriver", 1)]
    [InlineData("MonoBundle/.xamarin/maccatalyst-arm64", "nothing of it", 0)]
    [InlineData("Resources", "nothing of it", 1)]
    public void ATestBuildIsRefused(string aWhere, string aHolds, int aCode)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var vApp = Path.Combine(TestTemp.Root, "test-build-" + Guid.NewGuid().ToString("N"), "TrStudio.app");
        var vFolder = Path.Combine(vApp, "Contents", aWhere);
        Directory.CreateDirectory(vFolder);
        File.WriteAllText(Path.Combine(vFolder, "TrStudio.dll"), "before\0" + aHolds + "\0after");

        using var vRun = Process.Start(new ProcessStartInfo("bash", ["tools/mac-install.sh", "--no-test-build", vApp]) { WorkingDirectory = RepoPaths.Root, RedirectStandardOutput = true, RedirectStandardError = true })!;
        var vSaid = vRun.StandardOutput.ReadToEnd() + vRun.StandardError.ReadToEnd();
        vRun.WaitForExit();

        Assert.True(vRun.ExitCode == aCode, vSaid);
        Assert.Contains(aCode == 0 ? "No test driver" : "Nothing was replaced", vSaid, StringComparison.Ordinal);
        Directory.Delete(Path.GetDirectoryName(vApp)!, recursive: true);
    }

    [Theory(DisplayName = "REQ-NFR-026 the start check reads the two lines it needs as the released app writes them, and as plain words")]
    [InlineData("\"Test workspace ready:\" \"test-start-1\"; the owner's library is not open", "\"A whole copy of the library was made before this version opened it:\" \"/a b/test-start-1.copies/copy 1\"")]
    [InlineData("Test workspace ready: test-start-1; the owner's library is not open", "A whole copy of the library was made before this version opened it: /a b/test-start-1.copies/copy 1")]
    public void TheLogIsRead(string aReady, string aCopied)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var vScript = File.ReadAllLines(Path.Combine(RepoPaths.Root, "tests", "verify", "mac-release-start.sh"));
        var vReady = Assert.Single(vScript, static aLine => aLine.Contains("Test workspace ready:", StringComparison.Ordinal)).Split("||")[0];
        var vCopy = Assert.Single(vScript, static aLine => aLine.StartsWith("COPY=", StringComparison.Ordinal));
        var vLog = Path.Combine(TestTemp.Root, "start-log-" + Guid.NewGuid().ToString("N") + ".log");
        File.WriteAllText(vLog, $"2027-01-01 06:43:10.923 [Information] {aReady}\n2027-01-01 06:43:10.990 [Information] {aCopied}\n");

        using var vRun = Process.Start(new ProcessStartInfo("bash", ["-c", $"LOG='{vLog}'; WORKSPACE=test-start-1; {vReady} && echo ready; {vCopy}; echo \"[$COPY]\""]) { RedirectStandardOutput = true })!;
        var vSaid = vRun.StandardOutput.ReadToEnd();
        vRun.WaitForExit();

        Assert.Equal("ready\n[/a b/test-start-1.copies/copy 1]\n", vSaid);
        File.Delete(vLog);
    }

    [Theory(DisplayName = "REQ-NFR-026 while any TrStudio is open, also an older one that leaves no mark, the installer puts back no app and no library")]
    [InlineData("--restore", "kept.app", "--library-copy", "last")]
    [InlineData("--restore", "kept.app")]
    [InlineData("--built")]
    public void AnOpenAppStopsTheInstaller(params string[] aArguments)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        // The real script with a place of its own, so that not even a fault of it could reach the installed app. The open app is one that only waits.
        var vFolder = Path.Combine(TestTemp.Root, "open-app-" + Guid.NewGuid().ToString("N"));
        var (vPlace, vOpen, vStarted) = (Path.Combine(vFolder, "Applications", "TrStudio.app"), Path.Combine(vFolder, "open", "TrStudio.app", "Contents", "MacOS", "TrStudio"), Path.Combine(vFolder, "started.txt"));
        var vProgram = Path.Combine(vPlace, "Contents", "MacOS", "TrStudio");
        Directory.CreateDirectory(Path.GetDirectoryName(vProgram)!);
        Directory.CreateDirectory(Path.GetDirectoryName(vOpen)!);
        Directory.CreateDirectory(Path.Combine(vFolder, "tree", "tools"));
        Script(vProgram, $"touch '{vStarted}'; echo 'The library is back as it was: x.'");
        File.WriteAllText(Path.Combine(vPlace, "Contents", "Info.plist"), """<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>TrStudioLibraryCopies</key><true/></dict></plist>""");
        File.WriteAllText(Path.Combine(vFolder, "tree", "TrStudio.slnx"), "<Solution />");
        var vInstaller = File.ReadAllText(Path.Combine(RepoPaths.Root, "tools", "mac-install.sh"));
        Assert.Contains("/Applications/", vInstaller, StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(vFolder, "tree", "tools", "mac-install.sh"), vInstaller.Replace("/Applications/", Path.Combine(vFolder, "Applications") + "/", StringComparison.Ordinal));
        Script(vOpen, "sleep 60");

        using var vApp = Process.Start(vOpen);
        try
        {
            using var vRun = Process.Start(new ProcessStartInfo("bash", ["tools/mac-install.sh", .. aArguments]) { WorkingDirectory = Path.Combine(vFolder, "tree"), RedirectStandardOutput = true, RedirectStandardError = true })!;
            var vSaid = vRun.StandardOutput.ReadToEnd() + vRun.StandardError.ReadToEnd();
            vRun.WaitForExit();

            Assert.True(vRun.ExitCode == 2, vSaid);
            Assert.Contains("TrStudio is already running. Nothing was replaced.", vSaid, StringComparison.Ordinal);
            Assert.False(File.Exists(vStarted));
        }
        finally
        {
            vApp.Kill(entireProcessTree: true);
            vApp.WaitForExit();
        }

        Directory.Delete(vFolder, recursive: true);
    }

    private static string[] Running(string aProgram)
    {
        using var vLook = Process.Start(new ProcessStartInfo("pgrep", ["-f", "^" + aProgram]) { RedirectStandardOutput = true })!;
        var vIds = vLook.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        vLook.WaitForExit();
        return vIds;
    }

    private static void Script(string aPath, string aText)
    {
        File.WriteAllText(aPath, aText.StartsWith("#!", StringComparison.Ordinal) ? aText : "#!/bin/bash\n" + aText + "\n");
        File.SetUnixFileMode(aPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
