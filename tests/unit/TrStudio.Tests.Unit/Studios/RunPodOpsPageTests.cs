using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudioUI.Auth;
using TrStudioUI.Pages.Admin;

namespace TrStudio.Tests.Unit.Studios;

/// <summary>REQ-UI-195 (BRD-329): RunPod &amp; Ops takes the key itself, asks for nothing else, and every card says the same.</summary>
public class RunPodOpsPageTests : BunitContext
{
    private readonly FakeApi objApi = new();

    /// <summary>Sets up the services the page needs.</summary>
    public RunPodOpsPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(objApi) { BaseAddress = new Uri("http://localhost") });
        var vSession = Substitute.For<IAuthSession>();
        vSession.EnsureLoadedAsync().Returns(Task.FromResult(true));
        Services.AddSingleton(vFactory);
        Services.AddSingleton(vSession);
        Services.AddTrBlazeUIPrimitives();
        Services.AddScoped<ToastService>();
        objApi.Json(ApiRoutes.AdminOps, new OpsDashboardResponse());
    }

    private void Connected(RunPodComputerView? aComputer = null)
    {
        objApi.Json(ApiRoutes.ProviderSetup, new List<ProviderSummary> { new() { Key = "runpod", Name = "RunPod", Connected = true, Saved = true, MaskedKey = "****3f9a" } });
        objApi.Json(ApiRoutes.RunPod, new RunPodStatusResponse { Configured = true, HasEndpoint = false, WorkerState = "no-endpoint" });
        objApi.Json(ApiRoutes.RunPodComputer, new RunPodComputerOverview
        {
            Configured = true,
            Balance = 14.79m,
            IdleMinutes = 15,
            CardsFromSettings = true,
            Cards = new() { new() { Id = "Card A", Name = "Card A", Label = "Card A" } },
            Computer = aComputer
        });
    }

    /// <summary>Not connected: a password box and Connect on this screen; no button leaves it.</summary>
    [Fact(DisplayName = "REQ-UI-195 NotConnected_KeyIsEnteredHere_NothingNavigates")]
    public void NotConnectedTakesTheKeyHere()
    {
        objApi.Json(ApiRoutes.ProviderSetup, new List<ProviderSummary>());
        objApi.Json(ApiRoutes.RunPod, new RunPodStatusResponse { Configured = false });
        objApi.Json(ApiRoutes.RunPodComputer + "/connect", new ProviderConnectResponse { Key = "runpod", Message = "RunPod refused this key." });
        var vNavigation = Services.GetRequiredService<NavigationManager>();
        var vStart = vNavigation.Uri;

        var vCut = Render<AdminOps>();
        vCut.WaitForAssertion(() => Assert.NotNull(vCut.Find("[data-testid='input-runpod-key']")));

        Assert.Equal("password", vCut.Find("[data-testid='input-runpod-key']").GetAttribute("type"));
        Assert.Empty(vCut.FindAll("[data-testid='card-runpod-computer']"));
        vCut.Find("[data-testid='btn-connect-runpod-spend']").Click();
        vCut.Find("[data-testid='btn-connect-runpod-worker']").Click();
        vCut.Find("[data-testid='btn-connect-runpod']").Click();

        vCut.WaitForAssertion(() => Assert.Contains("refused", vCut.Find("[data-testid='text-runpod-connect-problem']").TextContent));
        Assert.Contains(ApiRoutes.RunPodComputer + "/connect", objApi.Posts);
        Assert.Equal(vStart, vNavigation.Uri);
    }

    /// <summary>Connected with no endpoint: no key fragment, Start is enabled, no unknowable box, no serverless words.</summary>
    [Fact(DisplayName = "REQ-UI-195 Connected_HidesKey_StartEnabled_NoUnknowableBoxes_NoServerlessWords")]
    public void ConnectedAsksForNothing()
    {
        Connected();

        var vCut = Render<AdminOps>();
        vCut.WaitForAssertion(() => Assert.False(vCut.Find("[data-testid='btn-runpod-start']").HasAttribute("disabled")));

        Assert.Contains("Key saved", vCut.Find("[data-testid='input-runpod-key-saved']").GetAttribute("placeholder"));
        Assert.DoesNotContain("3f9a", vCut.Markup);
        Assert.Contains("$14.7900", vCut.Find("[data-testid='text-runpod-balance']").TextContent);
        Assert.Equal("15", vCut.Find("[data-testid='input-runpod-idle-minutes']").GetAttribute("value"));
        foreach (var vGone in new[] { "input-runpod-port-address", "input-runpod-cards", "input-runpod-image", "btn-runpod-save", "runpod-unconfigured", "btn-start-endpoint" })
        {
            Assert.Empty(vCut.FindAll($"[data-testid='{vGone}']"));
        }

        vCut.WaitForAssertion(() => Assert.Contains("no computer running", vCut.Find("[data-testid='badge-status']").TextContent));
        Assert.Contains("no computer running", vCut.Find("[data-testid='badge-status-2']").TextContent);
        Assert.Contains("this cycle", vCut.Find("[data-testid='badge-this-cycle']").TextContent);
        Assert.Contains("price shows once the computer starts", vCut.Find("[data-testid='text-runpod-price']").TextContent);
        foreach (var vWord in new[] { "serverless", "catalog:read", "Endpoint state", "scaled to zero" })
        {
            Assert.DoesNotContain(vWord, vCut.Markup, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(DisplayName = "REQ-FN-168 Connected account check shows retained resources and distinguishes unreadable from zero")]
    public void CheckAccountReadsAndRefreshes()
    {
        Connected();
        objApi.Json(ApiRoutes.RunPodComputer + "/account", new RunPodAccountCheck
        {
            Read = true, Balance = 12.3456m, Pods = ["p1 EXITED"], Volumes = 2, CheckedUtc = DateTime.UtcNow
        });
        var vCut = Render<AdminOps>();
        vCut.WaitForAssertion(() => Assert.NotNull(vCut.Find("[data-testid='btn-runpod-check-account']")));
        vCut.Find("[data-testid='btn-runpod-check-account']").Click();
        vCut.WaitForAssertion(() => Assert.Contains("$12.3456", vCut.Find("[data-testid='text-runpod-account']").TextContent));
        var vResult = vCut.Find("[data-testid='text-runpod-account']").TextContent;
        Assert.Contains("Pods: 1", vResult);
        Assert.Contains("Volumes: 2", vResult);
        Assert.Contains("Spend rate unreadable", vResult);
        Assert.DoesNotContain("nothing is billing", vCut.Markup);
        Assert.DoesNotContain("3f9a", vCut.Markup);

        objApi.Json(ApiRoutes.RunPodComputer + "/account", new RunPodAccountCheck
        {
            Read = true, Balance = 12m, SpendRatePerHour = 0m, CheckedUtc = DateTime.UtcNow
        });
        vCut.Find("[data-testid='btn-runpod-check-account']").Click();
        vCut.WaitForAssertion(() => Assert.Contains("Pods: 0", vCut.Find("[data-testid='text-runpod-account']").TextContent));
        vResult = vCut.Find("[data-testid='text-runpod-account']").TextContent;
        Assert.Contains("Volumes: unreadable", vResult);
        Assert.Contains("Spend rate: $0.0000", vResult);
        Assert.Empty(objApi.Posts);
    }

    [Fact(DisplayName = "REQ-FN-168 Unconfirmed stop keeps Stop available and clears the prior account snapshot")]
    public void FailedStopCanBeRetried()
    {
        Connected(new RunPodComputerView { PodId = "p", CardName = "Card A", State = "Running", ComfyAnswers = true });
        objApi.Json(ApiRoutes.RunPodComputer + "/account", new RunPodAccountCheck { Read = true, Pods = ["p RUNNING"] });
        objApi.Json(ApiRoutes.RunPodComputer + "/stop", new RunPodComputerActionResult { Message = "Removal not confirmed." });
        var vCut = Render<AdminOps>();
        vCut.WaitForAssertion(() => Assert.NotNull(vCut.Find("[data-testid='btn-runpod-stop']")));
        vCut.Find("[data-testid='btn-runpod-check-account']").Click();
        vCut.WaitForAssertion(() => Assert.Contains("Pods: 1", vCut.Find("[data-testid='text-runpod-account']").TextContent));
        vCut.Find("[data-testid='btn-runpod-stop']").Click();
        vCut.WaitForAssertion(() => Assert.Contains("not confirmed", vCut.Find("[data-testid='text-runpod-stop-problem']").TextContent));
        Assert.Empty(vCut.FindAll("[data-testid='text-runpod-account']"));
        Assert.False(vCut.Find("[data-testid='btn-runpod-stop']").HasAttribute("disabled"));
    }

    /// <summary>A running computer: RunPod control, Worker health and the computer card say the same.</summary>
    [Fact(DisplayName = "REQ-UI-195 RunningComputer_ControlAndHealthAgreeWithTheCard")]
    public void RunningComputerIsShownEverywhere()
    {
        Connected(new RunPodComputerView { PodId = "p", CardName = "Card A", State = "Running", ComfyAnswers = true, CostSoFar = 0.19m });

        var vCut = Render<AdminOps>();
        vCut.WaitForAssertion(() => Assert.Contains("running", vCut.Find("[data-testid='badge-status']").TextContent));

        Assert.Contains("running", vCut.Find("[data-testid='badge-status-2']").TextContent);
        Assert.Contains("Running", vCut.Find("[data-testid='text-runpod-state']").TextContent);
        Assert.Contains("Card A", vCut.Find("[data-testid='alert-info']").TextContent);
        Assert.NotNull(vCut.Find("[data-testid='btn-stop']"));
    }

    /// <summary>Answers a path with a fixed JSON body, 404 for anything else, and remembers POSTs.</summary>
    private sealed class FakeApi : HttpMessageHandler
    {
        private readonly Dictionary<string, string> objBodies = new();

        public List<string> Posts { get; } = new();

        public void Json(string aPath, object aBody) => objBodies[aPath] = JsonSerializer.Serialize(aBody);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aToken)
        {
            var vPath = aRequest.RequestUri!.AbsolutePath;
            if (aRequest.Method == HttpMethod.Post)
            {
                Posts.Add(vPath);
            }

            return Task.FromResult(objBodies.TryGetValue(vPath, out var vBody)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(vBody, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
