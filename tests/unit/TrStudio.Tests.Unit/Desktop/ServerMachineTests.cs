using System.Diagnostics;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>9 Dec 2026: TrStudio on one Mac, ComfyUI and the talking-video program on another (BRD-317, BRD-319, BRD-325).</summary>
public class ServerMachineTests
{
    /// <summary>REQ-NFR-030: the helper runs for real and refuses a call without the key and a machine from another network.</summary>
    [Fact(DisplayName = "REQ-NFR-030 HelperRefusesNoKeyAndOtherNetworksAndDownloadsIntoTheModelsFolder")]
    public void HelperRefusesNoKeyAndOtherNetworksAndDownloadsIntoTheModelsFolder()
    {
        Directory.CreateDirectory(Path.Combine(RepoPaths.Root, "tests", ".artifacts", "tmp"));
        var vInfo = new ProcessStartInfo("python3") { RedirectStandardError = true, RedirectStandardOutput = true, WorkingDirectory = RepoPaths.Root };
        foreach (var vArgument in new[] { "-I", Path.Combine("tests", "verify", "test_trstudio_worker.py") })
        {
            vInfo.ArgumentList.Add(vArgument);
        }

        using var vRun = Process.Start(vInfo)!;
        var vErr = vRun.StandardError.ReadToEndAsync();
        var vOut = vRun.StandardOutput.ReadToEndAsync();
        Assert.True(vRun.WaitForExit(120_000), "the helper's tests did not end within two minutes");
        Assert.True(vRun.ExitCode == 0, vErr.Result + vOut.Result);
        Assert.Contains("OK", vErr.Result, StringComparison.Ordinal);
        var vSettings = File.ReadAllText(Path.Combine(RepoPaths.Root, "tools", "trstudio-worker", "worker.py"));
        Assert.DoesNotContain("os.environ.get", vSettings, StringComparison.Ordinal); // no setting comes from the environment
        Assert.DoesNotContain("os.getenv", vSettings, StringComparison.Ordinal);
    }

    /// <summary>REQ-NFR-031: the Mac app says why it reaches the local network, so macOS asks once and then allows it.</summary>
    [Fact(DisplayName = "REQ-NFR-031 MacAppCarriesTheLocalNetworkLine")]
    public void MacAppCarriesTheLocalNetworkLine()
    {
        var vPlist = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "TrStudio", "Platforms", "MacCatalyst", "Info.plist"));
        Assert.Contains("<key>NSLocalNetworkUsageDescription</key>", vPlist, StringComparison.Ordinal);
        var vEntitlements = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "TrStudio", "Platforms", "MacCatalyst", "Entitlements.plist"));
        Assert.Contains("com.apple.security.network.client", vEntitlements, StringComparison.Ordinal);
    }

    /// <summary>REQ-NFR-033: the usage guide has the MacBook-and-mini test with its values, and names no fixed loopback address.</summary>
    [Fact(DisplayName = "REQ-NFR-033 GuideHasTheMacBookAndMiniTestWithEveryValue")]
    public void GuideHasTheMacBookAndMiniTestWithEveryValue()
    {
        var vGuide = File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "TrStudio-UsageGuide.md"));
        Assert.Contains("## Owner's test (MacBook and mini)", vGuide, StringComparison.Ordinal);
        foreach (var vValue in new[] { "http://10.10.10.2:8188", "http://10.10.10.2:8192", "~/.trstudio-worker/settings.json", "4x-UltraSharp.pth", "upscale_models", "Ghar-Lautal-Hindi-Bhojpuri-2shots.json" })
        {
            Assert.Contains(vValue, vGuide, StringComparison.Ordinal);
        }

        // 11 Dec 2026 (BRD-329): the RunPod part is clicks only; no value a person cannot know is asked for.
        foreach (var vValue in new[] { "### Step 6. RunPod", "**Connect RunPod**", "RaviRunPod/settings.json", "v1-5-pruned-emaonly-fp16.safetensors", "no computer running" })
        {
            Assert.Contains(vValue, vGuide, StringComparison.Ordinal);
        }

        foreach (var vValue in new[] { "proxy.runpod.net", "runpod/comfyui:", "Cards to try", "Port address" })
        {
            Assert.DoesNotContain(vValue, vGuide, StringComparison.Ordinal);
        }

        // Owner, 10 Dec 2026: the owner's test is the short one: a table of what works, numbered clicks, after each
        // step "You should see" and "If not", no Terminal command for the owner, and the older write-ups in an archive.
        var vStart = vGuide.IndexOf("## Owner's test (MacBook and mini)", StringComparison.Ordinal);
        var vOwnerTest = vGuide[vStart..vGuide.IndexOf("### Done for you before you start", vStart, StringComparison.Ordinal)];
        Assert.Contains("### What works and what is stuck today", vOwnerTest, StringComparison.Ordinal);
        var vSteps = CountOf(vOwnerTest, "### Step ");
        Assert.Equal(10, vSteps); // steps 0 to 6, and 6b to 6d: two video clips on the rented card (23 Dec 2026)
        Assert.Equal(vSteps, CountOf(vOwnerTest, "**You should see:**"));
        Assert.Equal(vSteps, CountOf(vOwnerTest, "**If not:**"));
        Assert.DoesNotContain("Terminal", vOwnerTest, StringComparison.Ordinal);
        Assert.DoesNotContain("REQ-", vOwnerTest, StringComparison.Ordinal);
        Assert.DoesNotContain("BRD-", vOwnerTest, StringComparison.Ordinal);
        Assert.Contains("(TrStudio-Owner-Tests-Archive.md)", vGuide, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(RepoPaths.Root, "docs", "TrStudio-Owner-Tests-Archive.md")));
        Assert.DoesNotContain("Remember me on this computer for 30 days", vGuide, StringComparison.Ordinal);

        Assert.DoesNotContain("Nothing to do yet: RunPod waits", vGuide, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", vGuide, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(RepoPaths.Root, "docs", "reference", "Ghar-Lautal-Hindi-Bhojpuri-2shots.json")));
    }

    /// <summary>REQ-FN-099 (owner fault, 10 Dec 2026): the box reads just "Remember me"; the 30 days stay the app's own limit.</summary>
    [Fact(DisplayName = "REQ-FN-099 TheRememberMeLabelIsJustRememberMe")]
    public void TheRememberMeLabelIsJustRememberMe()
    {
        var vPage = File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "TrStudioUI", "Pages", "Auth", "Login.razor"));
        var vMockup = File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "mockups", "login.html"));
        Assert.Contains("<Label For=\"remember-me\">Remember me</Label>", vPage, StringComparison.Ordinal);
        Assert.Contains("<label for=\"remember-me\">Remember me</label>", vMockup, StringComparison.Ordinal);
        Assert.DoesNotContain("Remember me on this computer", vPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Remember me on this computer", vMockup, StringComparison.Ordinal);
    }

    private static int CountOf(string aText, string aPart)
    {
        var vCount = 0;
        for (var vAt = aText.IndexOf(aPart, StringComparison.Ordinal); vAt >= 0; vAt = aText.IndexOf(aPart, vAt + aPart.Length, StringComparison.Ordinal))
        {
            vCount++;
        }

        return vCount;
    }
}
