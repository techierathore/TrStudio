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
using Review = TrStudio.Models.Contracts.FilmSheetReview;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>Films while a film waits for the look at its sheets: what is shown, and what each button sends.</summary>
public sealed class FilmSheetReviewPageTests : BunitContext
{
    private static readonly Guid cReel = Guid.NewGuid();
    private static readonly Guid cMira = Guid.NewGuid();
    private static readonly Guid cStop = Guid.NewGuid();
    private readonly List<(string Path, string Body)> objSent = [];
    private readonly Dictionary<string, Func<object?>> objAnswers;
    private CartoonReelView objReel = new(cReel, "The Last Tram", CartoonStates.SheetsReady, "The sheets are ready.", "Title: The Last Tram", "", [new CartoonSceneView(1, "Mira: It is late.", CartoonStates.Waiting, "")], null, null, null, false);
    private Review objReview = new(cReel, Guid.NewGuid(),
    [
        new("character_mira", "Mira", "Test Pictures Test", "/made/up/folder/character_mira.png", [new(0, "Face", "/made/up/folder/character_mira-0.png"), new(1, "Front", "/made/up/folder/character_mira-1.png"), new(2, "Back", "/made/up/folder/character_mira-2.png")], cMira, false, true),
        new("location_tram_stop", "An empty tram stop at night", "Test Pictures Test", "/made/up/folder/location_tram_stop.png", [new(0, "Wide", "/made/up/folder/location_tram_stop-0.png"), new(1, "Reverse", "/made/up/folder/location_tram_stop-1.png")], cStop, true, false),
    ], false, "Not the one you approved any more: Mira. Look at it again.");

    public FilmSheetReviewPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        objAnswers = new()
        {
            [$"{ApiRoutes.FilmSteps}/settings"] = () => new FilmSettings(),
            [ApiRoutes.CartoonReels] = () => new List<CartoonReelView> { objReel },
            [$"{ApiRoutes.FilmSheets}/{cReel:D}"] = () => objReview,
            [$"POST {ApiRoutes.CartoonReels}"] = () => new CartoonAnswer(objReel, string.Empty),
        };
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(new Answers(this)) { BaseAddress = new Uri("http://localhost") });
        var vSession = Substitute.For<IAuthSession>();
        vSession.EnsureLoadedAsync().Returns(Task.FromResult(true));
        Services.AddSingleton(vFactory);
        Services.AddSingleton(vSession);
        Services.AddSingleton(Substitute.For<TrStudioUI.Services.IFileReveal>());
        Services.AddTrBlazeUIPrimitives();
        Services.AddScoped<ToastService>();
    }

    [Fact(DisplayName = "REQ-UI-223 a film that waits is open again with every view large, the exact model, the file's place as text and what changed")]
    public void TheSheetsAreShown()
    {
        var vPage = Open();

        var vMira = vPage.Find("[data-testid=film-sheet-character_mira]");
        Assert.Contains("Mira", vMira.TextContent, StringComparison.Ordinal);
        Assert.Contains("Test Pictures Test", vMira.TextContent, StringComparison.Ordinal);
        Assert.Contains("/made/up/folder/character_mira.png", vMira.TextContent, StringComparison.Ordinal);
        Assert.Contains("Changed", vMira.TextContent, StringComparison.Ordinal);
        Assert.Equal(["Mira, Face", "Mira, Front", "Mira, Back"], vMira.QuerySelectorAll("img").Select(aImage => aImage.GetAttribute("alt")));
        Assert.All(vMira.QuerySelectorAll("img"), aImage => Assert.StartsWith("data:image/png;base64,", aImage.GetAttribute("src"), StringComparison.Ordinal));
        Assert.Contains("Approved", vPage.Find("[data-testid=film-sheet-location_tram_stop]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Not the one you approved any more: Mira.", vPage.Find("[data-testid=film-sheets-note]").TextContent, StringComparison.Ordinal);
        Assert.Contains("wait for your look", vPage.Find("[data-testid=film-steps-line]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Sheets ready", vPage.Find("[data-testid=card-cartoon-making]").TextContent, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-223 Use these sheets sends exactly the versions on the screen, and a refusal shows its line and the sheets as they are now")]
    public void UseTheseSheetsSendsWhatIsSeen()
    {
        objAnswers[$"POST {ApiRoutes.FilmSheets}/{cReel:D}/approve"] = () =>
        {
            objReview = objReview with { Revision = Guid.NewGuid(), Message = "Another one is here." };
            return new CartoonAnswer(null, "Look at them again.");
        };
        var vSeen = objReview;
        var vPage = Open();

        vPage.Find("[data-testid=film-sheets-use]").Click();

        vPage.WaitForAssertion(() => Assert.Contains("Look at them again.", vPage.Find("[data-testid=film-sheets-message]").TextContent, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        var vSent = JsonSerializer.Deserialize<FilmSheetApproval>(Assert.Single(objSent).Body, JsonSerializerOptions.Web)!;
        Assert.Equal(vSeen.Revision, vSent.Revision);
        Assert.Equal(new Dictionary<string, Guid> { ["character_mira"] = cMira, ["location_tram_stop"] = cStop }, vSent.Versions);
        vPage.WaitForAssertion(() => Assert.Contains("Another one is here.", vPage.Find("[data-testid=film-sheets-note]").TextContent, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
    }

    [Fact(DisplayName = "REQ-UI-223 Make this sheet again asks for that sheet only, and the page shows the film being made")]
    public void MakeThisSheetAgain()
    {
        objAnswers[$"POST {ApiRoutes.FilmSheets}/{cReel:D}/again"] = () => new CartoonAnswer(objReel = objReel with { State = CartoonStates.Making, Message = "Drawing the sheet again" }, string.Empty);
        var vPage = Open();

        vPage.Find("[data-testid=film-sheet-again-character_mira]").Click();

        vPage.WaitForAssertion(() => Assert.Contains("Drawing the sheet again", vPage.Find("[data-testid=cartoon-progress]").TextContent, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        Assert.Empty(vPage.FindAll("[data-testid=film-sheets]"));
        var vSent = JsonSerializer.Deserialize<FilmSheetRetake>(Assert.Single(objSent).Body, JsonSerializerOptions.Web)!;
        Assert.Equal(new FilmSheetRetake(objReview.Revision, "character_mira", null), vSent);
    }

    [Fact(DisplayName = "REQ-UI-223 a picture that cannot be opened is said, and the sheets cannot be used unseen")]
    public void NothingIsApprovedUnseen()
    {
        objAnswers[$"{ApiRoutes.FilmSheets}/{cReel:D}/pictures/character_mira/{cMira:D}/0"] = () => null;
        var vPage = Open();

        Assert.Contains("could not be opened", vPage.Find("[data-testid=film-sheet-character_mira]").TextContent, StringComparison.Ordinal);
        Assert.True(vPage.Find("[data-testid=film-sheets-use]").HasAttribute("disabled"));
    }

    [Theory(DisplayName = "REQ-UI-223 Make the sheets first asks for the look and Make film stays one press")]
    [InlineData("film-sheets-first", true)]
    [InlineData("cartoon-make", false)]
    public void TheTwoButtons(string aButton, bool aReview)
    {
        var vPage = Open();

        vPage.Find($"[data-testid={aButton}]").Click();

        vPage.WaitForAssertion(() => Assert.Single(objSent), TimeSpan.FromSeconds(5));
        Assert.Equal(aReview, JsonDocument.Parse(objSent[0].Body).RootElement.GetProperty("reviewSheets").GetBoolean());
    }

    private IRenderedComponent<CartoonReels> Open()
    {
        var vPage = Render<CartoonReels>();
        // The pictures are there, or said to be missing.
        vPage.WaitForAssertion(() => Assert.Equal(5, vPage.FindAll("[data-testid=film-sheets] img, [data-testid=film-sheets] [data-testid=film-sheet-no-picture]").Count), TimeSpan.FromSeconds(5));
        return vPage;
    }

    private sealed class Answers(FilmSheetReviewPageTests aTest) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vPath = aRequest.RequestUri!.AbsolutePath;
            var vPosts = aRequest.Method == HttpMethod.Post;
            if (vPosts && !vPath.EndsWith("/plan", StringComparison.Ordinal))
            {
                aTest.objSent.Add((vPath, await aRequest.Content!.ReadAsStringAsync(aCancellationToken)));
            }

            if (aTest.objAnswers.TryGetValue(vPosts ? $"POST {vPath}" : vPath, out var vAnswer))
            {
                return vAnswer() is { } vBody ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(vBody, JsonSerializerOptions.Web), Encoding.UTF8, "application/json") }
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            return vPath.Contains("/pictures/", StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) } : new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
