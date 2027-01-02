using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudioUI.Auth;
using TrStudioUI.Pages.Admin;

namespace TrStudio.Tests.Unit.Studios;

/// <summary>
/// REQ-UI-160 (the provider tile) and REQ-UI-162 (what each management page is for and needs, and its
/// empty state with nothing connected), rendered with bUnit over a fake API.
/// </summary>
public class AdminPageTests : BunitContext
{
    private readonly FakeApi objApi = new();

    /// <summary>Sets up the services a page needs: the fake API, a signed-in session, toasts.</summary>
    public AdminPageTests()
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
    }

    private static ProviderSummary Venice() => new()
    {
        Key = "venice",
        Name = "Venice",
        Connected = true,
        MaskedKey = "••••1234",
        Models = new()
        {
            new() { RegistryId = "m1", ProviderModelId = "a", Name = "Flux Pro", Makes = "picture" },
            new() { RegistryId = "m2", ProviderModelId = "b", Name = "Llama 3.3 70B", Makes = "text" }
        }
    };

    /// <summary>REQ-UI-160: a connected tile shows Manage models, Disconnect, the label and the new sub-line.</summary>
    [Fact(DisplayName = "REQ-UI-160 ConnectedTileShowsManageDisconnectAndConnectedModels")]
    public void ConnectedTileShowsManageDisconnectAndConnectedModels()
    {
        objApi.Json(ApiRoutes.ProviderSetup, new List<ProviderSummary> { Venice() });
        objApi.Json(ApiRoutes.ScriptTextModel, new ScriptTextModelResponse());

        var vCut = Render<AdminRegistry>();

        vCut.WaitForAssertion(() => Assert.NotNull(vCut.Find("[data-testid='provider-card-venice']")));
        var vManage = vCut.Find("[data-testid='btn-manage-venice']");
        Assert.Equal("/admin/registry/provider/venice", vManage.GetAttribute("href"));
        Assert.Contains("Manage models", vManage.TextContent);
        Assert.Contains("Disconnect", vCut.Find("[data-testid='btn-disconnect-venice']").TextContent);
        Assert.Contains("Connected models", vCut.Find("[data-testid='connected-models-label-venice']").TextContent);
        Assert.Equal("2 models connected · key saved on this Mac", vCut.Find("[data-testid='provider-summary-venice']").TextContent.Trim());
        Assert.DoesNotContain("the app lists its models for you", vCut.Markup);
    }

    /// <summary>REQ-UI-160: Disconnect asks first, then posts the same disconnect call as the provider page.</summary>
    [Fact(DisplayName = "REQ-UI-160 TileDisconnectAsksThenCallsDisconnect")]
    public void TileDisconnectAsksThenCallsDisconnect()
    {
        objApi.Json(ApiRoutes.ProviderSetup, new List<ProviderSummary> { Venice() });
        objApi.Json(ApiRoutes.ScriptTextModel, new ScriptTextModelResponse());
        objApi.Json($"{ApiRoutes.ProviderSetup}/venice/disconnect", new { });
        var vCut = Render<AdminRegistry>();
        vCut.WaitForAssertion(() => Assert.NotNull(vCut.Find("[data-testid='btn-disconnect-venice']")));

        vCut.Find("[data-testid='btn-disconnect-venice']").Click();
        Assert.Empty(objApi.Posts);
        Assert.Contains("Its key is removed", vCut.Find("[data-testid='disconnect-confirm-venice']").TextContent);
        vCut.Find("[data-testid='btn-disconnect-confirm-venice']").Click();

        vCut.WaitForAssertion(() => Assert.Contains($"{ApiRoutes.ProviderSetup}/venice/disconnect", objApi.Posts));
    }

    /// <summary>REQ-UI-162: Model Sources says what it is for and needs, and shows its empty state.</summary>
    [Fact(DisplayName = "REQ-UI-162 ModelSourcesEmptyStateAndNeeds")]
    public void ModelSourcesEmptyStateAndNeeds()
    {
        objApi.Json(ApiRoutes.Sources, new List<object>());
        var vCut = Render<AdminSources>();
        vCut.WaitForAssertion(() => Assert.Contains("No model sources yet", vCut.Markup));
        Assert.NotEmpty(vCut.Find("[data-testid='page-purpose']").TextContent);
        Assert.Contains("Needs", vCut.Find("[data-testid='page-needs']").TextContent);
    }

    /// <summary>REQ-UI-162, REQ-UI-215: with nothing connected Model Library has its boxes, names where the built-in list downloads from, and shows no empty banner; the guide says the rest (owner, 1 January 2027).</summary>
    [Fact(DisplayName = "REQ-UI-162 ModelLibraryWithNothingConnectedHasItsBoxesAndNoEmptyBanner")]
    public void ModelLibraryWithNothingConnected()
    {
        objApi.Json(ApiRoutes.Sources, new List<object>());
        objApi.Json(ApiRoutes.Installs, new List<object>());
        var vCut = Render<AdminModels>();
        vCut.WaitForAssertion(() => Assert.Contains("downloaded from Hugging Face. You added no other source.", vCut.Find("[data-testid='text-sources-line']").TextContent));
        Assert.Equal(4, vCut.FindAll("[data-testid='model-boxes'] > *").Count);
        Assert.Empty(vCut.FindAll("[data-testid='no-sources-empty']"));
        Assert.Equal("0 active", vCut.Find("[data-testid='badge-2-active']").TextContent);
        Assert.True(vCut.Find("[data-testid='btn-downloads-show']").HasAttribute("disabled"));
        Assert.NotNull(vCut.Find("[data-testid='btn-guide']"));
    }

    /// <summary>REQ-UI-162: ComfyUI models says it needs a running ComfyUI and opens with nothing stored.</summary>
    [Fact(DisplayName = "REQ-UI-162 ComfyPageEmptyStateAndNeeds")]
    public void ComfyPageEmptyStateAndNeeds()
    {
        objApi.Json($"{ApiRoutes.Comfy}/workflows", new List<object>());
        var vCut = Render<AdminComfy>();
        vCut.WaitForAssertion(() => Assert.NotNull(vCut.Find("[data-testid='card-import-workflow']")));
        Assert.Contains("ComfyUI running on this Mac", vCut.Find("[data-testid='page-needs']").TextContent);
    }

    /// <summary>REQ-UI-162: RunPod & Ops says it needs a RunPod key and shows "RunPod is not connected" without one.</summary>
    [Fact(DisplayName = "REQ-UI-162 RunPodPageEmptyStateAndNeeds")]
    public void RunPodPageEmptyStateAndNeeds()
    {
        objApi.Json(ApiRoutes.ProviderSetup, new List<ProviderSummary>());
        objApi.Json("/api/v1/admin/runpod", new RunPodStatusResponse { Configured = false });
        var vCut = Render<AdminOps>();
        vCut.WaitForAssertion(() => Assert.NotNull(vCut.Find("[data-testid='runpod-unconfigured']")));
        Assert.Contains("RunPod key", vCut.Find("[data-testid='page-needs']").TextContent);
    }

    /// <summary>A tiny fake API: answers a path with a fixed JSON body, 404 for anything else, and remembers POSTs.</summary>
    private sealed class FakeApi : HttpMessageHandler
    {
        private readonly Dictionary<string, string> objBodies = new();

        /// <summary>The paths that were POSTed.</summary>
        public List<string> Posts { get; } = new();

        /// <summary>Answers a path with a JSON body.</summary>
        /// <param name="aPath">The path.</param>
        /// <param name="aBody">The body.</param>
        public void Json(string aPath, object aBody) => objBodies[aPath] = JsonSerializer.Serialize(aBody);

        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aToken)
        {
            var vPath = aRequest.RequestUri!.AbsolutePath;
            if (aRequest.Method == HttpMethod.Post)
            {
                Posts.Add(vPath);
            }

            if (objBodies.TryGetValue(vPath, out var vBody))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(vBody, Encoding.UTF8, "application/json") });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
