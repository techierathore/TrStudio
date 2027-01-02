using NSubstitute;
using TrStudio.Models.Enums;
using TrStudioUI.Auth;
using TrStudioUI.Navigation;

namespace TrStudio.Tests.Unit.Navigation;

/// <summary>REQ-UI-213: Models stands in the studio menu too, for who may open it, and leads back to the studio page that was open.</summary>
public sealed class StudioMenuTests
{
    [Theory(DisplayName = "REQ-UI-213 the studio menu has Models only for a role that may open it, and Model Library stays in the management menu")]
    [InlineData(UserRole.Owner, true)]
    [InlineData(UserRole.Creator, false)]
    public async Task OnlyWhoMay(UserRole aRole, bool aHasModels)
    {
        var vShell = await ShellAsync(aRole);
        Assert.Equal(AppSurface.Creator, vShell.Surface);
        Assert.Equal(aHasModels, Hrefs(vShell.Current).Contains("/admin/models"));
        Assert.Equal(aHasModels, vShell.IsRouteAllowed("admin/models"));
        Assert.Contains("/chat", Hrefs(vShell.Current));
        Assert.Contains("/admin/models", Hrefs(TrStudioNavSets.CreateManagementNavigation()));

        // Nobody knows the role yet: nothing is offered that could be refused.
        Assert.DoesNotContain("/admin/models", Hrefs(new AppShellNavigation(TrStudioNavSets.CreateCreatorNavigation(), TrStudioNavSets.CreateManagementNavigation(), Substitute.For<IAuthSession>()).Current));
    }

    [Fact(DisplayName = "REQ-UI-213 the way back leads to the studio page that was open last, never to a management or sign-in page, and shows the studio menu")]
    public async Task TheWayBack()
    {
        var vShell = await ShellAsync(UserRole.Owner);
        Assert.Equal(TrStudioNavSets.CreatorLandingPath, vShell.StudioPath);
        vShell.Remember("chat?id=7");
        vShell.Remember("admin/models");
        vShell.Remember("login");
        vShell.Remember("");
        Assert.Equal("/chat?id=7", vShell.StudioPath);

        vShell.SwitchSurface();
        Assert.Equal(AppSurface.Management, vShell.Surface);
        vShell.ShowStudio();
        vShell.ShowStudio();
        Assert.Equal(AppSurface.Creator, vShell.Surface);
    }

    private static string[] Hrefs(AppNavigationConfig aMenu) => [.. aMenu.Groups.SelectMany(aGroup => aGroup.Items).Select(aItem => aItem.Href)];

    private static async Task<AppShellNavigation> ShellAsync(UserRole aRole)
    {
        var vSession = Substitute.For<IAuthSession>();
        vSession.GetAsync().Returns(new AuthSessionState("t", "r", "user-a", aRole, "/"));
        var vShell = new AppShellNavigation(TrStudioNavSets.CreateCreatorNavigation(), TrStudioNavSets.CreateManagementNavigation(), vSession);
        await vShell.InitializeAsync("chat");
        return vShell;
    }
}
