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
using TrStudio.Models.Entities;
using TrStudioUI.Auth;
using TrStudioUI.Pages.Admin;

namespace TrStudio.Tests.Unit.ComfyLocal;

/// <summary>
/// The import screen's Run card over a fake engine: it knows ComfyUI is connected, Run does a real run (waiting, then the picture or the
/// error), a good run lets Save go ahead, the exact JSON is the real graph, and the "From ComfyUI" list can be searched.
/// </summary>
public class AdminComfyRunPageTests : BunitContext
{
    private readonly FakeApi objApi = new();

    public AdminComfyRunPageTests()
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
        objApi.Json("GET", $"{ApiRoutes.Comfy}/workflows", new List<object>());
        objApi.Json("GET", $"{ApiRoutes.Setup}/comfyui", new ComfyUiConnectResult { Connected = true, Address = "http://127.0.0.1:8188", Message = "Connected to ComfyUI 0.47 at http://127.0.0.1:8188." });
        objApi.Json("POST", $"{ApiRoutes.Comfy}/choices", new ComfyChoicesResult { Connected = true });
        objApi.Json("POST", $"{ApiRoutes.Comfy}/debug", Debug());
    }

    private static ComfyDebugData Debug() => new()
    {
        Degraded = false,
        Message = "Checked against this ComfyUI (700 node types). Press Run to send it for real.",
        SubmittedJson = "{\n  \"prompt\": {\n    \"3\": { \"class_type\": \"KSampler\", \"inputs\": { \"seed\": 424242, \"steps\": 30 } }\n  },\n  \"client_id\": \"trstudio-test\"\n}",
        NodeStatuses = new()
        {
            new() { NodeId = "3", ClassType = "KSampler", Status = "pending" },
            new() { NodeId = "10", ClassType = "FaceDetailer", Status = "error", Error = "missing node" }
        }
    };

    private IRenderedComponent<AdminComfy> Open(int aPollMilliseconds = 10)
        => Render<AdminComfy>(aParams => aParams.Add(aPage => aPage.PollMilliseconds, aPollMilliseconds));

    private void ParseSample(IRenderedComponent<AdminComfy> aCut)
    {
        aCut.Find("[data-testid='btn-parse-workflow']").Click();
        aCut.WaitForAssertion(() => Assert.NotNull(aCut.Find("[data-testid='alert-info']")));
    }

    private void NoFaceDetailerGraph(IRenderedComponent<AdminComfy> aCut)
    {
        // The sample carries a FaceDetailer; the run tests use a clean graph.
        const string vGraph = "{\"3\":{\"class_type\":\"KSampler\",\"inputs\":{\"seed\":-1,\"steps\":30}},\"9\":{\"class_type\":\"SaveImage\",\"inputs\":{\"images\":[\"3\",0]}}}";
        aCut.Find("[data-testid='field-1']").Input(vGraph);
        ParseSample(aCut);
        objApi.Json("POST", $"{ApiRoutes.Comfy}/debug", new ComfyDebugData { Degraded = false, Message = "ok", SubmittedJson = Debug().SubmittedJson, NodeStatuses = new() { new() { NodeId = "3", ClassType = "KSampler", Status = "pending" } } });
    }

    /// <summary>Bug 1: the card said "ComfyUI not configured" while Hardware and Setup said Connected.</summary>
    [Fact]
    public void WhenComfyUiIsConnected_TheRunCardDoesNotSayNotConfigured()
    {
        var vCut = Open();

        vCut.WaitForAssertion(() => Assert.DoesNotContain("ComfyUI not configured", vCut.Markup));
    }

    /// <summary>With no ComfyUI connected the card still says so in plain words.</summary>
    [Fact]
    public void WhenComfyUiIsNotConnected_TheRunCardSaysSo()
    {
        objApi.Json("GET", $"{ApiRoutes.Setup}/comfyui", new ComfyUiConnectResult { Connected = false, Message = "Nothing answered." });

        var vCut = Open();

        vCut.WaitForAssertion(() => Assert.Contains("ComfyUI not configured", vCut.Markup));
    }

    /// <summary>Bug 3: "Exact JSON sent" showed a map of {{placeholders}}; it shows the real graph the engine built.</summary>
    [Fact]
    public void TheExactJson_ShowsTheRealGraph_NotPlaceholders()
    {
        var vCut = Open();
        ParseSample(vCut);

        var vJson = vCut.Find("[data-testid='exact-json']").TextContent;
        Assert.Contains("\"seed\": 424242", vJson);
        Assert.Contains("\"client_id\": \"trstudio-test\"", vJson);
        Assert.DoesNotContain("{{", vJson);
    }

    /// <summary>Bug 2: a node ComfyUI does not list is marked missing; the others are not.</summary>
    [Fact]
    public void OnlyANodeTheEngineSaysIsMissingIsMarkedMissing()
    {
        var vCut = Open();
        ParseSample(vCut);

        var vText = vCut.Find("[data-testid='card-run-debug']").TextContent;
        Assert.Contains("missing node", vText);
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(vText, "missing node").Count);
    }

    /// <summary>Bug 4: Run does a real run; it shows waiting, then the picture and the time, and Save as model goes ahead.</summary>
    [Fact]
    public void ARealRun_ShowsWaiting_ThenTheResult_AndLetsSaveGoAhead()
    {
        var vCut = Open(150);
        NoFaceDetailerGraph(vCut);
        var vRunId = Guid.NewGuid();
        objApi.Json("POST", $"{ApiRoutes.Comfy}/test-run", new ComfyTestRunState { RunId = vRunId, State = "waiting", Note = "Waiting: ComfyUI is busy with another job", ElapsedSeconds = 3 });
        var vPolls = 0;
        objApi.Handle("GET", $"{ApiRoutes.Comfy}/test-run/{vRunId}", _ =>
            ++vPolls < 3
                ? Answer(new ComfyTestRunState { RunId = vRunId, State = "waiting", Note = "Waiting: ComfyUI is busy with another job", ElapsedSeconds = 75 })
                : Answer(new ComfyTestRunState { RunId = vRunId, State = "succeeded", ResultAssetId = Guid.NewGuid(), ResultKind = "image", ElapsedSeconds = 130, TakenSeconds = 118.4, PeakMemoryGb = 41.2m, PeakVramGb = 12.1m }));
        vCut.Find("[data-testid='field-model-name-e-g-sdxl-port']").Input("klein-test");
        Assert.True(vCut.Find("[data-testid='btn-save-as-model']").HasAttribute("disabled"));

        vCut.Find("[data-testid='btn-run']").Click();

        vCut.WaitForAssertion(() => Assert.Contains("Waiting: ComfyUI is busy with another job", vCut.Find("[data-testid='test-run-progress']").TextContent));
        vCut.WaitForAssertion(() => Assert.NotNull(vCut.Find("[data-testid='test-run-result']")), TimeSpan.FromSeconds(10));
        var vSummary = vCut.Find("[data-testid='test-run-summary']").TextContent;
        Assert.Contains("Took 1 min 58 s", vSummary);
        Assert.Contains("most memory used 41.2 GB", vSummary);
        Assert.NotNull(vCut.Find("[data-testid='badge-known-good']"));
        Assert.False(vCut.Find("[data-testid='btn-save-as-model']").HasAttribute("disabled"));
        Assert.Contains(objApi.Bodies, aBody => aBody.Path.EndsWith("/test-run") && aBody.Text.Contains("\"seed\""));
    }

    /// <summary>A failed run shows ComfyUI's words naming the node, marks that node, and keeps Save closed.</summary>
    [Fact]
    public void AFailedRun_ShowsComfyUisError_AndKeepsSaveClosed()
    {
        var vCut = Open();
        NoFaceDetailerGraph(vCut);
        var vRunId = Guid.NewGuid();
        objApi.Json("POST", $"{ApiRoutes.Comfy}/test-run", new ComfyTestRunState { RunId = vRunId, State = "running", ElapsedSeconds = 1 });
        objApi.Json("GET", $"{ApiRoutes.Comfy}/test-run/{vRunId}", new ComfyTestRunState { RunId = vRunId, State = "failed", Error = "ComfyUI stopped at KSampler (node 3): out of memory", ElapsedSeconds = 9 });
        vCut.Find("[data-testid='field-model-name-e-g-sdxl-port']").Input("klein-test");

        vCut.Find("[data-testid='btn-run']").Click();

        vCut.WaitForAssertion(() => Assert.Contains("KSampler (node 3): out of memory", vCut.Find("[data-testid='alert-test-run-failed']").TextContent));
        Assert.Contains("out of memory", vCut.Find("[data-testid='field-error']").ParentElement!.TextContent);
        Assert.Empty(vCut.FindAll("[data-testid='badge-known-good']"));
        Assert.True(vCut.Find("[data-testid='btn-save-as-model']").HasAttribute("disabled"));
    }

    /// <summary>A picture workflow asks for a test picture; the newest Gallery picture can be used, and its id goes with the run.</summary>
    [Fact]
    public void APictureWorkflow_AsksForAPicture_AndCanUseTheNewestGalleryOne()
    {
        var vAssetId = Guid.NewGuid();
        objApi.Json("POST", $"{ApiRoutes.Comfy}/choices", new ComfyChoicesResult
        {
            Connected = true,
            Suggested = new() { new() { ParamKey = "6.text", Key = ComfyPurpose_StartKey, Type = "image", Required = true } }
        });
        objApi.Json("GET", ApiRoutes.Assets, new PagedResult<AssetResponse> { Items = new List<AssetResponse> { new() { AssetId = vAssetId, Kind = "image" } }, TotalCount = 1, Page = 1, PageSize = 1 });
        var vRunId = Guid.NewGuid();
        objApi.Json("POST", $"{ApiRoutes.Comfy}/test-run", new ComfyTestRunState { RunId = vRunId, State = "succeeded", ResultAssetId = Guid.NewGuid(), ResultKind = "video", ElapsedSeconds = 4, TakenSeconds = 3 });
        var vCut = Open();
        ParseSample(vCut);
        Assert.NotNull(vCut.Find("[data-testid='test-picture']"));

        vCut.Find("[data-testid='btn-run']").Click();
        vCut.WaitForAssertion(() => Assert.Contains("Pick a picture for the test first.", vCut.Find("[data-testid='test-picture-error']").TextContent));
        Assert.DoesNotContain(objApi.Bodies, aBody => aBody.Path.EndsWith("/test-run"));

        vCut.Find("[data-testid='btn-test-picture-gallery']").Click();
        vCut.WaitForAssertion(() => Assert.Contains("the newest picture in the Gallery", vCut.Find("[data-testid='test-picture-name']").TextContent));
        vCut.Find("[data-testid='btn-run']").Click();

        vCut.WaitForAssertion(() => Assert.NotNull(vCut.Find("[data-testid='test-run-result']")), TimeSpan.FromSeconds(10));
        Assert.Contains(objApi.Bodies, aBody => aBody.Path.EndsWith("/test-run") && aBody.Text.Contains(vAssetId.ToString()));
    }

    private const string ComfyPurpose_StartKey = "sourceAssetId";

    /// <summary>Request D: 718 entries need a search box; "klein" leaves only the matching ones, and the saved workflows stay on top.</summary>
    [Fact]
    public void TheFromComfyUiList_CanBeSearched_AndKeepsSavedOnesOnTop()
    {
        objApi.Json("GET", $"{ApiRoutes.Comfy}/sources", new ComfyWorkflowSourceList
        {
            Connected = true,
            Message = "4 workflows in this ComfyUI.",
            Items = new()
            {
                new() { Source = "template", Name = "image_flux2_klein_text_to_image", Title = "Flux.2 Klein text to image", Group = "Image" },
                new() { Source = "template", Name = "video_wan2_2_5B_ti2v", Title = "Wan 2.2 5B", Group = "Video" },
                new() { Source = "saved", Name = "my-klein.json", Title = "my-klein", Group = "Saved in ComfyUI" },
                new() { Source = "template", Name = "image_sdxl", Title = "SDXL", Group = "Image" }
            }
        });
        var vCut = Open();
        vCut.Find("[data-testid='btn-load-sources']").Click();
        vCut.WaitForAssertion(() => Assert.Contains("4 of 4 match.", vCut.Find("[data-testid='sources-count']").TextContent));

        vCut.Find("[data-testid='field-search-sources']").Input("klein");

        vCut.WaitForAssertion(() => Assert.Contains("2 of 4 match.", vCut.Find("[data-testid='sources-count']").TextContent));
        var vFiltered = vCut.Instance;
        var vItems = (IEnumerable<ComfyWorkflowSource>)typeof(AdminComfy).GetProperty("FilteredSources", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(vFiltered)!;
        Assert.Equal(new[] { "my-klein.json", "image_flux2_klein_text_to_image" }, vItems.Select(aItem => aItem.Name));
    }

    private static (HttpStatusCode, string) Answer(object aBody) => (HttpStatusCode.OK, JsonSerializer.Serialize(aBody));

    private sealed class FakeApi : HttpMessageHandler
    {
        private readonly Dictionary<string, Func<HttpRequestMessage, (HttpStatusCode Status, string Body)>> objHandlers = new();

        public List<(string Path, string Text)> Bodies { get; } = new();

        public void Json(string aMethod, string aPath, object aBody) => objHandlers[aMethod + " " + aPath] = _ => (HttpStatusCode.OK, JsonSerializer.Serialize(aBody));

        public void Handle(string aMethod, string aPath, Func<HttpRequestMessage, (HttpStatusCode, string)> aHandler) => objHandlers[aMethod + " " + aPath] = aRequest => aHandler(aRequest);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aToken)
        {
            var vPath = aRequest.RequestUri!.AbsolutePath;
            if (aRequest.Content is not null)
            {
                Bodies.Add((vPath, await aRequest.Content.ReadAsStringAsync(aToken)));
            }

            return objHandlers.TryGetValue(aRequest.Method + " " + vPath, out var vHandler)
                ? Make(vHandler(aRequest))
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Make((HttpStatusCode Status, string Body) aAnswer)
            => new(aAnswer.Status) { Content = new StringContent(aAnswer.Body, Encoding.UTF8, "application/json") };
    }
}
