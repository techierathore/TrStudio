using System.Diagnostics;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// REQ-NFR-026: the app from before stays whole until somebody takes it back. On 1 January 2027 the clean-up of old run files took 199 files out of a
/// kept app, because a copy keeps its files' old dates, and nobody would have noticed before the day it was needed.
/// </summary>
public sealed class KeptAppTests : IDisposable
{
    private static readonly string[] Hooks = ["sweep-artifacts.sh", "tf_sweep.py"];

    private readonly string strFolder = Directory.CreateTempSubdirectory("trstudio-kept-app-").FullName;

    private string Tree => Path.Combine(strFolder, "tree");

    private string Place => Path.Combine(strFolder, "Applications", "TrStudio.app");

    private string Backups => Path.Combine(Tree, "tests", ".artifacts", "app-backups");

    public void Dispose() => Directory.Delete(strFolder, recursive: true);

    [Fact(DisplayName = "REQ-NFR-026 an installed app is kept where the clean-up leaves it alone, and it can be put back after eight days")]
    public void TheCleanUpLeavesAKeptAppAlone()
    {
        if (!Ready())
        {
            return;
        }

        var (vCode, vSaid) = Run("tools/mac-install.sh", "--built");
        Assert.True(vCode == 0, vSaid);
        var vKept = Assert.Single(Directory.GetDirectories(Backups));
        Assert.True(File.Exists(Path.Combine(vKept, ".tf-keep")), "The kept app has no mark.");
        var vLitter = Path.Combine(Tree, "tests", ".artifacts", "old-run", "log.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(vLitter)!);
        File.WriteAllText(vLitter, "old");
        var vFiles = Directory.GetFiles(vKept, "*", SearchOption.AllDirectories);
        foreach (var vFile in vFiles.Append(vLitter))
        {
            File.SetLastWriteTimeUtc(vFile, DateTime.UtcNow.AddDays(-8));
        }

        Run(".tfcore/hooks/sweep-artifacts.sh");

        Assert.False(File.Exists(vLitter), "The clean-up did not run, so this says nothing.");
        Assert.Equal(vFiles.Order(), Directory.GetFiles(vKept, "*", SearchOption.AllDirectories).Order());
        (vCode, vSaid) = Run("tools/mac-install.sh", "--restore", Path.Combine(vKept, "TrStudio.app"));
        Assert.True(vCode == 0, vSaid);
        Assert.Equal("before", File.ReadAllText(Path.Combine(Place, "Contents", "Resources", "which.txt")));
    }

    [Theory(DisplayName = "REQ-NFR-026 a kept app that is not whole is not put back, and nothing else is changed")]
    [InlineData(true)]
    [InlineData(false)]
    public void ADamagedAppIsNotPutBack(bool aWithLibrary)
    {
        if (!Ready())
        {
            return;
        }

        var vKept = Path.Combine(strFolder, "kept", "TrStudio.app");
        App(vKept, "before");
        File.Delete(Path.Combine(vKept, "Contents", "Resources", "which.txt"));
        string[] vLibrary = aWithLibrary ? ["--library-copy", "last"] : [];

        var (vCode, vSaid) = Run("tools/mac-install.sh", ["--restore", vKept, .. vLibrary]);

        Assert.True(vCode == 2, vSaid);
        Assert.Contains("is not whole", vSaid, StringComparison.Ordinal);
        Assert.Contains("Nothing was replaced", vSaid, StringComparison.Ordinal);
        Assert.DoesNotContain("library was not put back", vSaid, StringComparison.Ordinal);
        Assert.Equal("before", File.ReadAllText(Path.Combine(Place, "Contents", "Resources", "which.txt")));
    }

    private bool Ready()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return false;
        }

        // The real scripts with a place of their own, so that not even a fault of them could reach the installed app or see it running.
        Directory.CreateDirectory(Path.Combine(Tree, "tools"));
        Directory.CreateDirectory(Path.Combine(Tree, "tests", "verify"));
        Directory.CreateDirectory(Path.Combine(Tree, ".tfcore", "hooks"));
        File.WriteAllText(Path.Combine(Tree, "TrStudio.slnx"), "<Solution />");
        var vInstaller = File.ReadAllText(Path.Combine(RepoPaths.Root, "tools", "mac-install.sh"));
        const string cRunning = @"/TrStudio\.app/Contents/MacOS/TrStudio";
        Assert.Contains(cRunning, vInstaller, StringComparison.Ordinal);
        // The tests' folder is inside the project, and the installer keeps apps in the topmost project above it: here it may not look above its own.
        const string cAbove = """if [[ -f "$UP/TrStudio.slnx" ]]; then HOME_TREE="$UP"; fi""";
        Assert.Contains(cAbove, vInstaller, StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(Tree, "tools", "mac-install.sh"), vInstaller
            .Replace("/Applications/", Path.Combine(strFolder, "Applications") + "/", StringComparison.Ordinal).Replace(cRunning, "^" + Place + "/", StringComparison.Ordinal).Replace(cAbove, ":", StringComparison.Ordinal));
        Assert.EndsWith($"/{Path.GetFileName(strFolder)}/tree/tests/.artifacts/app-backups", Run("tools/mac-install.sh", "--where-kept").Text.Trim(), StringComparison.Ordinal);
        foreach (var vCheck in new[] { "mac-release-start.sh", "techierag-in-app.sh" })
        {
            File.WriteAllText(Path.Combine(Tree, "tests", "verify", vCheck), "exit 0\n");
        }

        foreach (var vHook in Hooks)
        {
            File.Copy(Path.Combine(RepoPaths.Root, ".tfcore", "hooks", vHook), Path.Combine(Tree, ".tfcore", "hooks", vHook));
        }

        App(Place, "before");
        App(Path.Combine(Tree, "tests", ".artifacts", "build", "bin", "TrStudio", "release_net10.0-maccatalyst", "TrStudio.app"), "after");
        return true;
    }

    private static void App(string aApp, string aWhich)
    {
        foreach (var vPart in new[] { "MacOS", "Resources", "MonoBundle" })
        {
            Directory.CreateDirectory(Path.Combine(aApp, "Contents", vPart));
        }

        File.Copy("/usr/bin/true", Path.Combine(aApp, "Contents", "MacOS", "TrStudio"));
        File.WriteAllText(Path.Combine(aApp, "Contents", "Resources", "which.txt"), aWhich);
        File.WriteAllText(Path.Combine(aApp, "Contents", "MonoBundle", "TrStudio.dll"), "nothing of a test");
        File.WriteAllText(Path.Combine(aApp, "Contents", "Info.plist"),
            """<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>CFBundleExecutable</key><string>TrStudio</string><key>CFBundleIdentifier</key><string>test.kept.app</string><key>TrStudioLibraryCopies</key><true/></dict></plist>""");
        using var vSign = Process.Start(new ProcessStartInfo("codesign", ["--force", "--sign", "-", aApp]) { RedirectStandardError = true })!;
        var vSaid = vSign.StandardError.ReadToEnd();
        vSign.WaitForExit();
        Assert.True(vSign.ExitCode == 0, vSaid);
    }

    private (int Code, string Text) Run(string aScript, params string[] aArguments)
    {
        var vStart = new ProcessStartInfo("bash", [aScript, .. aArguments]) { WorkingDirectory = Tree, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        vStart.Environment["CLAUDE_PROJECT_DIR"] = Tree;
        vStart.Environment["TF_SWEEP_FORCE"] = "1";
        foreach (var vName in new[] { "TMPDIR", "TMP", "TEMP", "TF_SWEEP_DRY_RUN", "TF_ARTIFACT_RETENTION_DAYS" })
        {
            vStart.Environment.Remove(vName);
        }

        using var vRun = Process.Start(vStart)!;
        vRun.StandardInput.Close();
        var vText = vRun.StandardOutput.ReadToEnd() + vRun.StandardError.ReadToEnd();
        vRun.WaitForExit();
        return (vRun.ExitCode, vText);
    }
}
