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
using TrStudioUI.Services;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>Save the film on the Films page: where the button stands, what it hands over, and what the page says afterwards (REQ-UI-222, film of 1 Jan 2027).</summary>
public sealed class SaveFilmPageTests : BunitContext
{
    private const string Kept = "/made/library/assets/last-tram.mp4";

    private readonly Guid objAsset = Guid.NewGuid();
    private readonly Dictionary<string, object> objAnswers;
    private readonly IFileSaver objSaver = Substitute.For<IFileSaver>();
    private readonly TaskCompletionSource<FileSaveResult> objDone = new();

    public SaveFilmPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        objAnswers = new Dictionary<string, object>
        {
            [$"/{ApiRoutes.FilmSteps.TrimStart('/')}/settings"] = new FilmSettings { Cartoon = false },
            [$"/{ApiRoutes.Assets.TrimStart('/')}/{objAsset}"] = new AssetResponse { AssetId = objAsset, StoragePath = Kept },
        };
        Film("/made/Movies/TrStudio/The Last Tram.mp4");
        objSaver.SaveAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(objDone.Task);
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(new Answers(objAnswers)) { BaseAddress = new Uri("http://localhost") });
        var vSession = Substitute.For<IAuthSession>();
        vSession.EnsureLoadedAsync().Returns(Task.FromResult(true));
        Services.AddSingleton(vFactory);
        Services.AddSingleton(vSession);
        Services.AddSingleton(Substitute.For<IFileReveal>());
        Services.AddSingleton(objSaver);
        Services.AddTrBlazeUIPrimitives();
        Services.AddScoped<ToastService>();
    }

    [Theory(DisplayName = "REQ-UI-222 a finished film has Save the film, beside Show in Finder when it has a file in Movies, and alone when it has none")]
    [InlineData(true)]
    [InlineData(false)]
    public void StandsBesideShowInFinder(bool aInMovies)
    {
        Film(aInMovies ? "/made/Movies/TrStudio/The Last Tram.mp4" : null);
        var vPage = Render<CartoonReels>();

        vPage.WaitForAssertion(() => Assert.Equal("Save the film", vPage.Find("[data-testid=cartoon-save]").TextContent.Trim()), TimeSpan.FromSeconds(5));
        Assert.Equal(aInMovies ? 1 : 0, vPage.FindAll("[data-testid=cartoon-finder]").Count);
        if (aInMovies)
        {
            Assert.Same(vPage.Find("[data-testid=cartoon-finder]").ParentElement, vPage.Find("[data-testid=cartoon-save]").ParentElement);
        }
    }

    [Theory(DisplayName = "REQ-UI-222 the film of the library is handed over with its title, one press at a time, and the page says what became of it")]
    [InlineData(FileSaveState.Saved, "Saved: /made/Desktop/The Last Tram.mp4", "status")]
    [InlineData(FileSaveState.Cancelled, "Not saved. The window was closed, and nothing was changed.", "status")]
    [InlineData(FileSaveState.Failed, "Not saved: there is not enough room on that disk. Nothing was put there.", "alert")]
    [InlineData(FileSaveState.NotHere, "Not saved. Save the film works in the Mac app; this page is open in a browser.", "status")]
    public void SaysWhatHappened(FileSaveState aState, string aMessage, string aRole)
    {
        var vPage = Render<CartoonReels>();
        vPage.WaitForAssertion(() => Assert.NotNull(vPage.Find("[data-testid=cartoon-save]")), TimeSpan.FromSeconds(5));
        Assert.Empty(vPage.FindAll("[data-testid=cartoon-save-message]"));

        vPage.Find("[data-testid=cartoon-save]").Click();
        vPage.WaitForAssertion(() => Assert.Equal("Saving…", vPage.Find("[data-testid=cartoon-save]").TextContent.Trim()));
        Assert.True(vPage.Find("[data-testid=cartoon-save]").HasAttribute("disabled"));
        vPage.WaitForAssertion(() => objSaver.Received(1).SaveAsync(Kept, "The Last Tram", Arg.Any<CancellationToken>()));
        objDone.SetResult(new FileSaveResult(aState, aMessage));

        vPage.WaitForAssertion(() => Assert.Equal(aMessage, vPage.Find("[data-testid=cartoon-save-message]").TextContent.Trim()));
        Assert.Equal(aRole, vPage.Find("[data-testid=cartoon-save-message]").GetAttribute("role"));
        Assert.Equal("Save the film", vPage.Find("[data-testid=cartoon-save]").TextContent.Trim());
        Assert.False(vPage.Find("[data-testid=cartoon-save]").HasAttribute("disabled"));
    }

    [Fact(DisplayName = "REQ-UI-222 when the library does not answer, the page says so and no window opens")]
    public void NoAnswer()
    {
        objAnswers.Remove($"/{ApiRoutes.Assets.TrimStart('/')}/{objAsset}");
        var vPage = Render<CartoonReels>();
        vPage.WaitForAssertion(() => Assert.NotNull(vPage.Find("[data-testid=cartoon-save]")), TimeSpan.FromSeconds(5));

        vPage.Find("[data-testid=cartoon-save]").Click();

        vPage.WaitForAssertion(() => Assert.Equal("Not saved: the film was not found in the library.", vPage.Find("[data-testid=cartoon-save-message]").TextContent.Trim()));
        objSaver.DidNotReceiveWithAnyArgs().SaveAsync(default!, default!);
    }

    private void Film(string? aOutput) => objAnswers[$"/{ApiRoutes.CartoonReels.TrimStart('/')}"] = new List<CartoonReelView>
    {
        new(Guid.NewGuid(), "The Last Tram", CartoonStates.Ready, string.Empty, "story", "tram.json", [], VideoAssetId: objAsset, OutputPath: aOutput, DurationSeconds: 6),
    };

    private sealed class Answers(Dictionary<string, object> aAnswers) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken) =>
            Task.FromResult(aAnswers.TryGetValue(aRequest.RequestUri!.AbsolutePath, out var vBody)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(vBody), Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
