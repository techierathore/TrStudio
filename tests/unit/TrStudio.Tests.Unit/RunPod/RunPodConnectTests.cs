using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.RunPod;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.RunPod;

/// <summary>
/// REQ-UI-195 (BRD-329, owner fault of 11 Dec 2026): on a fresh library the RunPod key alone connects RunPod, and the whole screen
/// says so. RunPod is a stand-in; nothing reaches the network.
/// </summary>
public class RunPodConnectTests
{
    private const string DummyKey = "dummy-runpod-key-9z8y";

    /// <summary>RunPod as the owner's key sees it: the balance is readable, the card list and the spend rate are not.</summary>
    private sealed class OwnerKeyRunPod : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Calls { get; } = new();

        public bool Refuse { get; set; }

        public HttpClient CreateClient(string name) => new(this, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            Calls.Add(aRequest.RequestUri!.ToString());
            if (!Refuse && aRequest.RequestUri.AbsolutePath.EndsWith("/billing/balance", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"balanceAmount":14.79,"billingMode":"PREPAID"}""", Encoding.UTF8, "application/json") });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
        }
    }

    private static Task<DesktopEngine> StartAsync(OwnerKeyRunPod aRunPod)
        => DesktopEngine.StartAsync(aStartWorkers: false, aConfigure: aServices =>
        {
            aServices.AddSingleton(RunPodShippedSettings.Options());
            aServices.AddSingleton<IHttpClientFactory>(aRunPod);
        });

    [Fact(DisplayName = "REQ-UI-195 KeyAlone_Connects_AndStatusCardAndProviderAllAgree")]
    public async Task KeyAloneConnectsAndEverythingAgreesAsync()
    {
        var vRunPod = new OwnerKeyRunPod();
        await using var vEngine = await StartAsync(vRunPod);
        using var vOwner = vEngine.Client(vEngine.SignIn(UserRole.Owner, "owner-1"));
        Assert.False((await vOwner.GetFromJsonAsync<RunPodStatusResponse>(ApiRoutes.RunPod))!.Configured);

        var vResponse = await vOwner.PostAsJsonAsync(ApiRoutes.RunPodComputer + "/connect", new ProviderConnectRequest { ApiKey = DummyKey });
        var vBody = await vResponse.Content.ReadAsStringAsync();
        var vResult = (await vResponse.Content.ReadFromJsonAsync<ProviderConnectResponse>())!;

        Assert.True(vResult.Connected, vResult.Message);
        Assert.DoesNotContain(DummyKey, vBody, StringComparison.Ordinal);
        Assert.Equal("https://api.runpod.io/v2/billing/balance", vRunPod.Calls[0]);

        var vStatus = (await vOwner.GetFromJsonAsync<RunPodStatusResponse>(ApiRoutes.RunPod))!;
        Assert.True(vStatus.Configured);
        Assert.False(vStatus.HasEndpoint);
        Assert.Equal("no-endpoint", vStatus.WorkerState);

        var vOverview = (await vOwner.GetFromJsonAsync<RunPodComputerOverview>(ApiRoutes.RunPodComputer))!;
        Assert.True(vOverview.Configured);
        Assert.Equal(14.79m, vOverview.Balance);
        Assert.Equal(6, vOverview.Cards.Count);
        Assert.Equal(15, vOverview.IdleMinutes);
        Assert.Equal("https://{pod}-{port}.proxy.runpod.net", vOverview.PortAddress);

        var vProviders = (await vOwner.GetFromJsonAsync<List<ProviderSummary>>(ApiRoutes.ProviderSetup))!;
        var vProvider = vProviders.Single(aProvider => aProvider.Key == "runpod");
        Assert.True(vProvider.Connected);
        Assert.Equal("****9z8y", vProvider.MaskedKey);
    }

    [Fact(DisplayName = "REQ-UI-195 RefusedKey_IsNotConnected")]
    public async Task RefusedKeyIsNotConnectedAsync()
    {
        var vRunPod = new OwnerKeyRunPod { Refuse = true };
        await using var vEngine = await StartAsync(vRunPod);
        using var vOwner = vEngine.Client(vEngine.SignIn(UserRole.Owner, "owner-1"));

        var vResponse = await vOwner.PostAsJsonAsync(ApiRoutes.RunPodComputer + "/connect", new ProviderConnectRequest { ApiKey = DummyKey });
        var vResult = (await vResponse.Content.ReadFromJsonAsync<ProviderConnectResponse>())!;

        Assert.False(vResult.Connected);
        Assert.False((await vOwner.GetFromJsonAsync<RunPodStatusResponse>(ApiRoutes.RunPod))!.Configured);
        Assert.False((await vOwner.GetFromJsonAsync<RunPodComputerOverview>(ApiRoutes.RunPodComputer))!.Configured);
    }

    [Fact(DisplayName = "REQ-UI-195 KeyWithoutEndpoint_IsConnected_AndNoEndpointIsCalled")]
    public async Task KeyWithoutEndpointIsConnectedAsync()
    {
        var vClient = Substitute.For<IRunPodClient>();
        var vOps = new RunPodOps(new RunPodOptions { ApiKey = DummyKey }, vClient, NullLogger<RunPodOps>.Instance);

        foreach (var vStatus in new[] { await vOps.GetStatusAsync(), await vOps.StartAsync(), await vOps.StopAsync(), await vOps.SetAutoIdleStopAsync(false) })
        {
            Assert.True(vStatus.Configured);
            Assert.False(vStatus.HasEndpoint);
            Assert.False(vStatus.ColdStart);
            Assert.DoesNotContain("endpoint", vStatus.Message, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Empty(vClient.ReceivedCalls());
    }

    [Fact(DisplayName = "REQ-UI-195 EngineWiresTheServerTestToARunningComputer")]
    public async Task EngineWiresTheServerTestAsync()
    {
        await using var vEngine = await StartAsync(new OwnerKeyRunPod());

        Assert.NotNull(vEngine.Host.Services.GetRequiredService<RunPodComputerService>().ServerJoined);
    }

    [Fact(DisplayName = "REQ-UI-195 InstalledAppHandsTheSettingsFileValuesToTheEngine")]
    public void InstalledAppHandsTheSettingsToTheEngine()
    {
        var vDesktop = Path.Combine(RepoPaths.Root, "src", "TrStudio");
        var vProgram = File.ReadAllText(Path.Combine(vDesktop, "MauiProgram.cs"));
        Assert.Contains("DesktopSettings.Load().ToEngineSettings()", vProgram, StringComparison.Ordinal);
        Assert.Contains("ExtraSettings = vEngineSettings", vProgram, StringComparison.Ordinal);
        var vReader = File.ReadAllText(Path.Combine(vDesktop, "DesktopSettings.cs"));
        foreach (var vKey in new[] { "ApiAddress", "PortAddress", "FallbackCards", "FallbackImage" })
        {
            Assert.Contains("\"" + vKey + "\"", vReader, StringComparison.Ordinal);
        }

        var vOptions = RunPodShippedSettings.Options();
        Assert.Equal("https://api.runpod.io/v2", vOptions.ApiAddress);
        Assert.Equal("https://{pod}-{port}.proxy.runpod.net", vOptions.DefaultPortAddress);
        Assert.Equal("runpod/comfyui:4.0.0-comfyuiv0.45.0-cuda12.8", vOptions.DefaultImage);
    }
}
