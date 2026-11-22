using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.InProcess.Hosting;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// Owner run of 21 Nov 2026, point 2.2: the top bar shows the signed-in person's first name. In the
/// installed app it showed the email's first part, because the app's own session carried no first name
/// and /auth/me only asks AppManager when the session has no role. The first name AppManager gives at
/// sign-in is now kept in the session and returned by /auth/me.
/// </summary>
public class FirstNameTests
{
    [Fact(DisplayName = "REQ-UI-113 /auth/me returns the first name kept from sign-in")]
    public async Task MeReturnsFirstName()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        const string vToken = "first-name-test-token";
        vEngine.Host.Services.GetRequiredService<LocalSessionStore>().SignIn(vToken, "77", "asha@trstudio.test", UserRole.Owner, "Asha");
        using var vClient = vEngine.Client(vToken);

        var vMe = await vClient.GetFromJsonAsync<UserProfileResponse>("/api/v1/auth/me");

        Assert.Equal("Asha", vMe!.FirstName);
    }
}
