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
using TrStudioUI.Pages.Cartoons;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>
/// Codex check of 30 Dec 2026, point B3: when the first making of a cartoon fails there is no video yet, and the screen still shows the
/// failed scene, its reason and Make this scene again.
/// </summary>
public sealed class CartoonFailedScenePageTests : BunitContext
{
    private const string Reason = "its words were heard wrong on all 4 tries (the best one said \"धन्यवाद तारा भैया\"); that try is kept to look at in scene002-best-try.mp4. Press Make this scene again on scene 2";

    public CartoonFailedScenePageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var vReel = new CartoonReelView(Guid.NewGuid(), "The Lost Kite", CartoonStates.Failed, "Scene 2 could not be made right: " + Reason + ". The other scenes are kept. Press Make cartoon to try again.",
            "story", "kite.json", [new CartoonSceneView(1, "Gopi looks for his kite", CartoonStates.Done, "made"), new CartoonSceneView(2, "Tara gives the kite", CartoonStates.Failed, Reason)],
            VideoAssetId: null, OutputPath: null, DurationSeconds: null);
        var vApi = new Answers(new Dictionary<string, object>
        {
            [$"/{ApiRoutes.FilmSteps.TrimStart('/')}/settings"] = new FilmSettings { Cartoon = true },
            [$"/{ApiRoutes.CartoonReels.TrimStart('/')}"] = new List<CartoonReelView> { vReel },
        });
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(vApi) { BaseAddress = new Uri("http://localhost") });
        var vSession = Substitute.For<IAuthSession>();
        vSession.EnsureLoadedAsync().Returns(Task.FromResult(true));
        Services.AddSingleton(vFactory);
        Services.AddSingleton(vSession);
        Services.AddSingleton(Substitute.For<TrStudioUI.Services.IFileReveal>());
        Services.AddTrBlazeUIPrimitives();
        Services.AddScoped<ToastService>();
    }

    [Fact(DisplayName = "REQ-RAG-013 a first making that failed shows the failed scene, its reason and Make this scene again, with no video")]
    public void AFailedFirstMakingOffersTheSceneAgain()
    {
        var vPage = Render<CartoonReels>();

        vPage.WaitForAssertion(() => Assert.NotEmpty(vPage.FindAll("[data-testid=cartoon-redo]")), TimeSpan.FromSeconds(5));
        var vFailed = vPage.Find("[data-testid=cartoon-failed-scene-2]");
        Assert.Contains("Scene 2", vFailed.TextContent, StringComparison.Ordinal);
        Assert.Contains("heard wrong", vFailed.TextContent, StringComparison.Ordinal);
        Assert.Equal("2", vPage.Find("[data-testid=cartoon-wrong-scene]").GetAttribute("value"));
        Assert.Empty(vPage.FindAll("[data-testid=cartoon-player]"));
    }

    private sealed class Answers(Dictionary<string, object> aAnswers) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vPath = aRequest.RequestUri!.AbsolutePath;
            return Task.FromResult(aAnswers.TryGetValue(vPath, out var vBody)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(vBody), Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
