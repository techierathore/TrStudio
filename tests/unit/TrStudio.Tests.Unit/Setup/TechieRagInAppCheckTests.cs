using System.Diagnostics;
using System.Text.RegularExpressions;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Setup;

/// <summary>
/// Review of 31 Dec 2026, point 4: tests/verify/techierag-in-app.sh called the right engines wrong in a Release app, whose build changes their
/// bytes but not their identity (LC_UUID). A made-up app folder with the package's own files; nothing is built or started.
/// </summary>
public sealed class TechieRagInAppCheckTests : IDisposable
{
    private static readonly string Version = Regex.Match(File.ReadAllText(Path.Combine(RepoPaths.Root, "Directory.Build.props")), "<TechieRagPublishedVersion>([^<]+)</TechieRagPublishedVersion>").Groups[1].Value;
    private static readonly string Packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
    private static readonly string Native = Path.Combine(Packages, "techierag.media", Version, "runtimes", "osx-arm64", "native");
    private readonly string objApp = Path.Combine(TestTemp.Root, "techierag-check-" + Guid.NewGuid().ToString("N"), "Made.app");

    private string Bundle => Path.Combine(objApp, "Contents", "MonoBundle");

    /// <summary>Removes the made-up app.</summary>
    public void Dispose() => Directory.Delete(Path.GetDirectoryName(objApp)!, true);

    [MacFact(DisplayName = "REQ-NFR-038 the TechieRag check accepts an engine the Release build changed when its identity is the package's, and says so")]
    public async Task AnEngineWithThePackagesIdentityPasses()
    {
        Make();
        await StripAsync("libtechierag_sd.dylib");
        await StripAsync("libtechierag_h3.dylib");

        var (vExit, vText) = await CheckAsync();

        Assert.True(vExit == 0, vText);
        Assert.Matches("ok +libtechierag_h3\\.dylib = " + Regex.Escape(Version) + ".*UUID", vText);
        Assert.Contains("PASS", vText, StringComparison.Ordinal);
    }

    [MacFact(DisplayName = "REQ-NFR-038 the TechieRag check still fails for an engine of another identity, and for a missing one")]
    public async Task AnotherEngineOrAMissingOneFails()
    {
        Make();
        ChangeIdentity("libtechierag_h3.dylib");
        var (vOther, vOtherText) = await CheckAsync();
        File.Delete(Path.Combine(Bundle, "libtechierag_h3.dylib"));
        var (vMissing, vMissingText) = await CheckAsync();

        Assert.NotEqual(0, vOther);
        Assert.Contains("FAIL libtechierag_h3.dylib", vOtherText, StringComparison.Ordinal);
        Assert.NotEqual(0, vMissing);
        Assert.Contains("FAIL libtechierag_h3.dylib is missing", vMissingText, StringComparison.Ordinal);
    }

    private void Make()
    {
        Directory.CreateDirectory(Bundle);
        File.WriteAllText(Path.Combine(Bundle, "techierag-version.txt"), $"TechieRag {Version} (published)\n");
        foreach (var vName in new[] { "TechieRag", "TechieRag.Media" })
        {
            File.Copy(Path.Combine(Packages, vName.ToLowerInvariant(), Version, "lib", "net10.0", vName + ".dll"), Path.Combine(Bundle, vName + ".dll"));
        }

        foreach (var vName in new[] { "libtechierag_sd.dylib", "libtechierag_h3.dylib", "h3_shaders.metal" })
        {
            File.Copy(Path.Combine(Native, vName), Path.Combine(Bundle, vName));
        }
    }

    /// <summary>Takes the engine's local symbols out, as a Release build does: other bytes, the same identity.</summary>
    private async Task StripAsync(string aEngine)
    {
        var vPath = Path.Combine(Bundle, aEngine);
        var vBefore = await File.ReadAllBytesAsync(vPath);
        using var vRun = Process.Start(new ProcessStartInfo("/usr/bin/strip") { ArgumentList = { "-x", "-S", vPath }, RedirectStandardError = true, UseShellExecute = false })!;
        await vRun.StandardError.ReadToEndAsync();
        await vRun.WaitForExitAsync();
        var vAfter = await File.ReadAllBytesAsync(vPath);
        Assert.False(vBefore.SequenceEqual(vAfter), "stripping changed the engine's bytes");
    }

    /// <summary>Gives the engine the identity of another build: LC_UUID is command 0x1b, size 24, then its 16 bytes.</summary>
    private void ChangeIdentity(string aEngine)
    {
        var vPath = Path.Combine(Bundle, aEngine);
        var vBytes = File.ReadAllBytes(vPath);
        var vAt = vBytes.AsSpan().IndexOf(new byte[] { 0x1b, 0, 0, 0, 24, 0, 0, 0 });
        Assert.True(vAt > 0, "the engine has an identity");
        vBytes[vAt + 8] ^= 0xff;
        File.WriteAllBytes(vPath, vBytes);
    }

    private async Task<(int Exit, string Text)> CheckAsync()
    {
        using var vRun = Process.Start(new ProcessStartInfo("/bin/bash") { ArgumentList = { Path.Combine(RepoPaths.Root, "tests", "verify", "techierag-in-app.sh"), objApp }, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false })!;
        var vErrors = vRun.StandardError.ReadToEndAsync();
        var vText = await vRun.StandardOutput.ReadToEndAsync();
        await vRun.WaitForExitAsync();
        return (vRun.ExitCode, vText + await vErrors);
    }
}

/// <summary>Runs only on a Mac with Apple's developer tools (codesign, dwarfdump), where the app is built.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class MacFactAttribute : FactAttribute
{
    /// <summary>Skips the test elsewhere.</summary>
    public MacFactAttribute()
    {
        if (!OperatingSystem.IsMacOS() || !File.Exists("/usr/bin/dwarfdump"))
        {
            Skip = "Needs a Mac with Apple's developer tools.";
        }
    }
}
