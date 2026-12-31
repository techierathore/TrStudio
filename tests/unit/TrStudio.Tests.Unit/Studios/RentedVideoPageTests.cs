using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudioUI.Auth;
using TrStudioUI.Components;
using TrStudioUI.Pages.Video;

namespace TrStudio.Tests.Unit.Studios;

/// <summary>REQ-UI-193: exercise Video Studio against an in-memory rented computer, with no paid provider.</summary>
public class RentedVideoPageTests : BunitContext
{
    private readonly VideoApi objApi = new();

    public RentedVideoPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(objApi, false) { BaseAddress = new Uri("http://localhost") });
        var vSession = Substitute.For<IAuthSession>();
        vSession.EnsureLoadedAsync().Returns(Task.FromResult(true));
        Services.AddSingleton(vFactory);
        Services.AddSingleton(vSession);
        Services.AddTrBlazeUIPrimitives();
        Services.AddScoped<ToastService>();
    }

    private IRenderedComponent<VideoStudio> Open() =>
        Render<VideoStudio>(aParameters => aParameters.Add(aPage => aPage.PollMilliseconds, 50));

    private static StudioSelect Model(IRenderedComponent<VideoStudio> aPage) =>
        aPage.FindComponents<StudioSelect>().Single(aSelect => aSelect.Instance.TestId == "field-video-model").Instance;

    [Fact]
    public void H3_RequiresSpeech_RetriesStatusOnly_AndExportsThePreviewedAsset()
    {
        var vPage = Open();
        vPage.WaitForAssertion(() => Assert.Equal("h3", Model(vPage).Value));
        Assert.Equal(new[] { "MiniMax H3 · 10 s with voice", "Wan 2.2 14B · 4 steps · 720p · 5 s" },
            Model(vPage).Items.Select(aItem => aItem.Text));
        foreach (var vId in new[] { "card-conditioning-frames", "video-character-box", "tier-group", "card-controls", "card-post-processing", "btn-save-style" })
        {
            Assert.Empty(vPage.FindAll($"[data-testid='{vId}']"));
        }

        vPage.Find("[data-testid='rented-video-prompt'] textarea").Input("A baker waves.");
        Assert.True(vPage.Find("[data-testid='generate-btn']").HasAttribute("disabled"));
        vPage.Find("[data-testid='rented-spoken-line'] textarea").Input("Fresh bread!");
        vPage.Find("[data-testid='generate-btn']").Click();
        vPage.WaitForAssertion(() => Assert.Contains("Drawing frame", vPage.Find("[data-testid='render-progress']").TextContent));
        objApi.AllowPolling.SetResult();
        vPage.WaitForAssertion(() => Assert.Equal(objApi.AssetId, vPage.FindComponent<AssetMedia>().Instance.AssetId), TimeSpan.FromSeconds(3));
        Assert.Equal(new RentedVideoRequest(objApi.ServerId, "h3", "A baker waves.", "Fresh bread!"), Assert.Single(objApi.Requests));
        Assert.Equal(2, objApi.Polls);
        vPage.WaitForAssertion(() => Assert.Contains("10s", vPage.Find(".vid-clip.is-sel").TextContent));
        Assert.True(vPage.FindComponent<AssetMedia>().Instance.Playable);

        vPage.Find("[data-testid='btn-export-mp4']").Click();
        vPage.WaitForAssertion(() => Assert.Equal("data:video/mp4;base64,AQID", vPage.Find("[data-testid='download-mp4']").GetAttribute("href")));
    }

    [Fact]
    public async Task SwitchingToWan_DropsTheSpokenLine_AndFailedRunsNeverAddAClip()
    {
        objApi.Fail = true;
        var vPage = Open();
        vPage.WaitForAssertion(() => Assert.Equal("h3", Model(vPage).Value));
        vPage.Find("[data-testid='rented-spoken-line'] textarea").Input("Unsent line");
        var vSelect = Model(vPage);
        await vPage.InvokeAsync(() => vSelect.ValueChanged.InvokeAsync("wan"));
        Assert.Empty(vPage.FindAll("[data-testid='rented-spoken-line']"));
        vPage.Find("[data-testid='rented-video-prompt'] textarea").Input("Rain on the sea");
        vPage.Find("[data-testid='generate-btn']").Click();
        vPage.WaitForAssertion(() => Assert.Contains("Render failed", vPage.Find("[data-testid='render-progress']").TextContent));
        Assert.Equal(new RentedVideoRequest(objApi.ServerId, "wan", "Rain on the sea", ""), Assert.Single(objApi.Requests));
        Assert.Empty(vPage.FindAll("[data-testid='timeline-clip']"));
        Assert.True(vPage.Find("[data-testid='btn-export-mp4']").HasAttribute("disabled"));
    }

    [Fact]
    public void EmptyComputer_CannotGenerate_AndRecheckingShowsOnlyAvailableModels()
    {
        objApi.Models = [];
        var vPage = Open();
        vPage.WaitForAssertion(() => Assert.NotNull(vPage.Find("[data-testid='retry-video-models']")));
        vPage.Find("[data-testid='rented-video-prompt'] textarea").Input("A quiet lake");
        Assert.True(vPage.Find("[data-testid='generate-btn']").HasAttribute("disabled"));
        objApi.Models = ["wan"];
        vPage.Find("[data-testid='retry-video-models']").Click();
        vPage.WaitForAssertion(() => Assert.Equal("wan", Assert.Single(Model(vPage).Items).Value));
        Assert.False(vPage.Find("[data-testid='generate-btn']").HasAttribute("disabled"));
        vPage.Find("[data-testid='btn-text-video']").Click();
        Assert.Empty(vPage.FindAll("[data-testid='rented-video-prompt']"));
        Assert.NotNull(vPage.Find("[data-testid='tier-group']"));
    }

    private sealed class VideoApi : HttpMessageHandler
    {
        private readonly Guid objRunId = Guid.NewGuid();
        public Guid ServerId { get; } = Guid.NewGuid();
        public Guid AssetId { get; } = Guid.NewGuid();
        public string[] Models { get; set; } = ["h3", "wan"];
        public bool Fail { get; set; }
        public TaskCompletionSource AllowPolling { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Polls { get; private set; }
        public List<RentedVideoRequest> Requests { get; } = new();

        private static HttpResponseMessage Json<T>(T aBody) => new(HttpStatusCode.OK) { Content = JsonContent.Create(aBody) };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aToken)
        {
            var vPath = aRequest.RequestUri!.AbsolutePath;
            var vRoute = ApiRoutes.RunPodComputer + "/video";
            if (vPath == ApiRoutes.ComfyServers + "/pick")
            {
                return Json(new[] { new ComfyServerPick(ServerId, "Rented", true, false, IsRunPod: true) });
            }

            if (vPath == ApiRoutes.RunPodComputer + "/video-models/" + ServerId)
            {
                return Json(Models);
            }

            if (vPath == vRoute && aRequest.Method == HttpMethod.Post)
            {
                Requests.Add((await aRequest.Content!.ReadFromJsonAsync<RentedVideoRequest>(aToken))!);
                return Json(Fail
                    ? new ComfyTestRunState { RunId = objRunId, State = "failed", Error = "Render failed" }
                    : new ComfyTestRunState { RunId = objRunId, Note = "Drawing frame" });
            }

            if (vPath == vRoute + "/" + objRunId && aRequest.Method == HttpMethod.Get)
            {
                await AllowPolling.Task.WaitAsync(aToken);
                return ++Polls == 1
                    ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                    : Json(new ComfyTestRunState { RunId = objRunId, State = "succeeded", ResultAssetId = AssetId });
            }

            if (vPath == $"{ApiRoutes.Assets}/{AssetId}/content")
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
