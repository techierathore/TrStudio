using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Venice;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Registry;

/// <summary>
/// Found by the paid check of 21 Nov 2026: a provider is switched on only after its connection test has
/// passed (REQ-FN-118), but Venice's test refused to run while Venice was switched off ("Venice is turned
/// off on Registry &amp; providers"), so Venice could never be switched on. The test must run while off;
/// jobs must still refuse while off.
/// </summary>
public class VeniceTestWhileOffTests
{
    [Fact(DisplayName = "REQ-FN-118 Venice's connection test runs while Venice is still switched off; jobs still refuse")]
    public async Task TestRunsWhileOff()
    {
        var vVenice = new FakeVeniceHandler();
        vVenice.Json("models", "{\"data\":[]}").Json("rate_limits", "{\"data\":{}}");
        await using var vEngine = await DesktopEngine.StartAsync(aConfigure: aServices =>
            aServices.AddHttpClient(VeniceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => vVenice));
        var vServices = vEngine.Host.Services;
        await vServices.GetRequiredService<IKeyStore>().StoreAsync("Venice", VeniceTestKit.StoredKey);
        var vRepository = vServices.GetRequiredService<IProviderKeyRepository>();
        await vRepository.SetBaseUrlAsync("Venice", VeniceTestKit.StoredBaseUrl);
        await vRepository.SetEnabledAsync("Venice", false);

        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Owner, "1"));
        var vResponse = await vClient.PostAsync("/api/v1/admin/providers/keys/Venice/test", null);
        var vBody = await vResponse.Content.ReadAsStringAsync();
        Assert.True(vResponse.IsSuccessStatusCode, vBody);
        Assert.True(JsonDocument.Parse(vBody).RootElement.GetProperty("connected").GetBoolean(), vBody);

        var vReader = vServices.GetRequiredService<IVeniceConnectionReader>();
        var vError = await Assert.ThrowsAsync<InvalidOperationException>(() => vReader.ReadAsync());
        Assert.Contains("turned off", vError.Message);
    }
}
