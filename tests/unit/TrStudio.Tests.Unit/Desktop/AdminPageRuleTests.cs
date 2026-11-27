using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// Owner run of 24 Nov 2026 (checked 27 Nov): rules read from the page source, as the other page-rule tests do.
/// REQ-UI-104, REQ-UI-147, REQ-UI-148, REQ-UI-150, REQ-UI-151.
/// </summary>
public class AdminPageRuleTests
{
    private static string Page(params string[] aParts)
        => File.ReadAllText(Path.Combine(new[] { RepoPaths.Root, "src", "TrStudioUI" }.Concat(aParts).ToArray()));

    [Fact(DisplayName = "REQ-UI-104 Registry and Providers carries no sentence about keys or the Keychain")]
    public void RegistryHasNoKeyNote()
    {
        var vPage = Page("Pages", "Admin", "AdminRegistry.razor");
        Assert.DoesNotContain("key-protection-note", vPage);
        Assert.DoesNotContain("Keychain", vPage);
        Assert.DoesNotContain("Keys stay on this computer", vPage);
        var vGuide = File.ReadAllText(Path.Combine(RepoPaths.Root, "docs", "TrStudio-UsageGuide.md"));
        Assert.Contains("macOS Keychain", vGuide);
    }

    [Fact(DisplayName = "REQ-UI-147 Venice models are chosen in a searchable tick-box drop-down and only chosen ones are listed with Remove")]
    public void VeniceModelsUseASearchableDropDown()
    {
        var vPage = Page("Pages", "Admin", "AdminProvider.razor");
        Assert.Contains("<MultiSelect TItem=\"ProviderModelEntry\"", vPage);
        Assert.Contains("data-testid=\"provider-models-chosen\"", vPage);
        Assert.Contains("remove-", vPage);
        // a second click on a model that is already chosen does nothing and says nothing
        Assert.Contains("if (aOn == aEntry.Added)", vPage);
    }

    [Fact(DisplayName = "REQ-UI-148 the text model card says what it is for and which provider to connect")]
    public void TextModelCardSaysUseAndSource()
    {
        var vPage = Page("Pages", "Admin", "AdminRegistry.razor");
        Assert.Contains("Script-assist and captions use this model", vPage);
        Assert.Contains("text models you added from a connected provider", vPage);
        Assert.Contains("Connect Venice and tick a text model, such as Llama 3.3 70B.", vPage);
        Assert.Contains("href=\"/admin/registry/provider/venice\"", vPage);
    }

    [Fact(DisplayName = "REQ-UI-150 the Admin pages, Voice studio and Compare use the library's own Select, not the browser's")]
    public void NoNativeSelectInTheseScreens()
    {
        foreach (var vFile in Directory.GetFiles(Path.Combine(RepoPaths.Root, "src", "TrStudioUI", "Pages", "Admin"), "*.razor")
            .Concat(new[]
            {
                Path.Combine(RepoPaths.Root, "src", "TrStudioUI", "Pages", "Voice", "VoiceStudio.razor"),
                Path.Combine(RepoPaths.Root, "src", "TrStudioUI", "Pages", "Compare", "Compare.razor")
            }))
        {
            Assert.DoesNotContain("<NativeSelect", File.ReadAllText(vFile));
        }
    }

    [Fact(DisplayName = "REQ-UI-151 Switch and Sign out live in the user menu, not the side menu")]
    public void SwitchAndSignOutAreInTheUserMenu()
    {
        var vSide = Page("Layout", "AppSidebar.razor");
        Assert.DoesNotContain("nav-sign-out", vSide);
        Assert.DoesNotContain("Shell.SwitchLabel", vSide);
        var vMain = Page("Layout", "MainLayout.razor");
        var vSwitch = vMain.IndexOf("Shell.SwitchLabel", StringComparison.Ordinal);
        Assert.True(vSwitch > 0);
        Assert.True(vSwitch < vMain.IndexOf("data-testid=\"menu-account\"", StringComparison.Ordinal), "Switch comes before Account");
        Assert.True(vMain.IndexOf("data-testid=\"menu-account\"", StringComparison.Ordinal) < vMain.IndexOf("data-testid=\"menu-sign-out\"", StringComparison.Ordinal));
    }
}
