using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TrStudio.Engine.Domain.Compare;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.InProcess;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.StudioContracts;
using Screen = TrStudioUI.Pages.Compare;

namespace TrStudio.Tests.Unit.Compare;

/// <summary>REQ-UI-217 over the real routes, as the screen reaches them: the contract's statuses, each user's own, and one shape on both ends.</summary>
public class LocalComparisonRouteTests
{
    private const string Route = ApiRoutes.Comparisons + "/local";

    private static readonly StudioModelVersion objFirst = FixtureVersions.Picture("fixture-north", "North");
    private static readonly StudioModelVersion objSecond = FixtureVersions.Picture("fixture-south", "South");

    private static async Task<EngineHost> StartAsync(bool aWithStudio = true, bool aWithTables = true)
    {
        var vHost = EngineHost.Create(new EngineHostOptions
        {
            DataFolder = DesktopEngine.NewFolder(), KeyProtector = new CountingKeyProtector(), StartWorkers = false,
            ConfigureServices = aServices =>
            {
                if (aWithStudio)
                {
                    var vLibrary = new StandInModelLibrary(objFirst, objSecond);
                    var vQueue = new StandInHeavyModelQueue();
                    aServices.AddSingleton<IStudioModelLibrary>(vLibrary).AddSingleton<IHeavyModelQueue>(vQueue).AddSingleton<IStudioGenerationService>(new FixtureGeneration(vLibrary, vQueue));
                }
                else
                {
                    aServices.RemoveAll<IStudioModelLibrary>().RemoveAll<IHeavyModelQueue>().RemoveAll<IStudioGenerationService>();
                }
            },
        });
        await vHost.StartAsync();
        Assert.Null(vHost.StartupProblem);
        if (!aWithTables)
        {
            using var vConnection = await vHost.Services.GetRequiredService<IDbConnectionFactory>().CreateOpenConnectionAsync();
            await vConnection.ExecuteAsync(LocalComparisonTests.WithoutTables);
        }

        return vHost;
    }

    private static HttpClient SignIn(EngineHost aHost, string? aUserId)
    {
        var vClient = new HttpClient(new InProcessEngineHandler(aHost)) { BaseAddress = InProcessEngineHandler.BaseAddress };
        if (aUserId is not null)
        {
            var vToken = "t-" + Guid.NewGuid().ToString("N");
            aHost.Sessions.SignIn(vToken, aUserId, null, UserRole.Creator);
            vClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", vToken);
        }

        return vClient;
    }

    private static Screen.LocalComparisonRequest Ask() => new()
    {
        Task = GenerationTaskType.TextToImage, VersionA = objFirst.VersionId, VersionB = objSecond.VersionId, Prompt = "A kite", Settings = new() { Width = 64, Height = 48 },
    };

    private static async Task SaysAsync(HttpResponseMessage aAnswer, HttpStatusCode aStatus, StudioErrorCode aCode)
    {
        Assert.Equal(aStatus, aAnswer.StatusCode);
        Assert.Equal(aCode, (await aAnswer.Content.ReadFromJsonAsync<StudioError>())!.Code);
    }

    [Fact(DisplayName = "REQ-UI-217 the screen's own types go through every route and back, for the owner alone")]
    public async Task EveryRouteAnswersItsOwner()
    {
        await using var vHost = await StartAsync();
        using var vOwner = SignIn(vHost, "owner");
        using var vOther = SignIn(vHost, "other");
        using var vNobody = SignIn(vHost, null);

        Assert.Equal(2, (await vOwner.GetFromJsonAsync<List<StudioModelVersion>>(Route + "/versions?kind=pictures"))!.Count);
        var vPlan = (await (await vOwner.PostAsJsonAsync(Route + "/check", Ask())).Content.ReadFromJsonAsync<Screen.LocalComparisonPlan>())!;
        Assert.True(vPlan.CanRun);
        await SaysAsync(await vOwner.PostAsJsonAsync(Route, vPlan.Frozen with { Prompt = "Another" }), HttpStatusCode.Conflict, StudioErrorCode.PreviewExpired);
        var vView = (await (await vOwner.PostAsJsonAsync(Route, vPlan.Frozen)).Content.ReadFromJsonAsync<Screen.LocalComparisonView>())!;
        for (var vTry = 0; vView.Running && vTry < 200; vTry++)
        {
            await Task.Delay(20);
            vView = (await vOwner.GetFromJsonAsync<Screen.LocalComparisonView>($"{Route}/{vView.ComparisonId}"))!;
        }

        Assert.All(vView.Sides, aSide => Assert.Equal("Succeeded", Assert.Single(aSide.Runs).State));
        Assert.Equal((objFirst.VersionId, objSecond.VersionId), (vView.Sides[0].Version.VersionId, vView.Sides[1].Version.VersionId));
        var vAddress = $"{Route}/{vView.ComparisonId}";
        await SaysAsync(await vOwner.PostAsync(vAddress + "/sides/A/retry", null), HttpStatusCode.BadRequest, StudioErrorCode.InvalidRequest);
        Assert.Equal(("A", "Soft"), await OpinionAsync(await vOwner.PutAsJsonAsync(vAddress + "/opinion", new Screen.LocalOpinion { Choice = "A", NoteB = "Soft" })));
        Assert.Equal("A", Assert.Single((await vOwner.GetFromJsonAsync<List<Screen.LocalComparisonItem>>(Route + "?kind=pictures"))!).Choice);

        await SaysAsync(await vOther.GetAsync(vAddress), HttpStatusCode.NotFound, StudioErrorCode.NotFound);
        await SaysAsync(await vOther.PostAsync(vAddress + "/stop", null), HttpStatusCode.NotFound, StudioErrorCode.NotFound);
        await SaysAsync(await vOther.PostAsync(vAddress + "/sides/B/retry", null), HttpStatusCode.NotFound, StudioErrorCode.NotFound);
        await SaysAsync(await vOther.PutAsJsonAsync(vAddress + "/opinion", new Screen.LocalOpinion { Choice = "B" }), HttpStatusCode.NotFound, StudioErrorCode.NotFound);
        Assert.Empty((await vOther.GetFromJsonAsync<List<Screen.LocalComparisonItem>>(Route + "?kind=pictures"))!);
        Assert.Equal(("A", "Soft"), await OpinionAsync(await vOwner.GetAsync(vAddress)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await vNobody.GetAsync(vAddress)).StatusCode);
    }

    private static async Task<(string?, string?)> OpinionAsync(HttpResponseMessage aAnswer)
    {
        var vView = (await aAnswer.Content.ReadFromJsonAsync<Screen.LocalComparisonView>())!;
        return (vView.Choice, vView.Sides[1].Note);
    }

    [Theory(DisplayName = "REQ-UI-217 without the studio's parts or the tables the app still opens, and the comparison says that it is not ready")]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task NotReadyIsSaid(bool aWithStudio, bool aWithTables)
    {
        await using var vHost = await StartAsync(aWithStudio, aWithTables);
        using var vOwner = SignIn(vHost, "owner");

        await SaysAsync(await vOwner.PostAsJsonAsync(Route, Ask()), HttpStatusCode.Conflict, StudioErrorCode.NotAvailable);
        Assert.Equal(HttpStatusCode.OK, (await vOwner.GetAsync(ApiRoutes.Comparisons + "?kind=pictures")).StatusCode);
    }

    [Theory(DisplayName = "REQ-UI-217 the screen's types have the names and kinds of the engine's")]
    [InlineData(typeof(LocalComparisonRequest), typeof(Screen.LocalComparisonRequest))]
    [InlineData(typeof(LocalSavedRequest), typeof(Screen.LocalSavedRequest))]
    [InlineData(typeof(LocalVersionStamp), typeof(Screen.LocalVersionStamp))]
    [InlineData(typeof(ComparedSetting), typeof(Screen.ComparedSetting))]
    [InlineData(typeof(LocalSidePlan), typeof(Screen.LocalSidePlan))]
    [InlineData(typeof(LocalComparisonPlan), typeof(Screen.LocalComparisonPlan))]
    [InlineData(typeof(LocalRunView), typeof(Screen.LocalRunView))]
    [InlineData(typeof(LocalTimes), typeof(Screen.LocalTimes))]
    [InlineData(typeof(LocalSideView), typeof(Screen.LocalSideView))]
    [InlineData(typeof(LocalComparisonView), typeof(Screen.LocalComparisonView))]
    [InlineData(typeof(LocalOpinion), typeof(Screen.LocalOpinion))]
    [InlineData(typeof(LocalComparisonItem), typeof(Screen.LocalComparisonItem))]
    public void WireShapesAreAlike(Type aEngine, Type aScreen)
    {
        static string[] Shape(Type aType) => aType.GetProperties()
            .Select(aProperty => $"{aProperty.Name}: {aProperty.PropertyType.ToString().Replace("TrStudio.Engine.Domain.Compare", "*").Replace("TrStudioUI.Pages.Compare", "*")}").Order().ToArray();

        Assert.Equal(Shape(aEngine), Shape(aScreen));
    }

    [Fact(DisplayName = "REQ-UI-217 the addresses other screens use fill in the form, and lead back only to screens of the app")]
    public void LinksReadBack()
    {
        var vValues = Screen.CompareLinks.Read("http://app" + Screen.CompareLinks.New(ComparisonKinds.Video, "a--1", "b--2", "Rain & sun, 50%", Screen.CompareLinks.FromChat));

        Assert.Equal(("video", "a--1", "b--2", "Rain & sun, 50%", "chat"), (vValues["kind"], vValues["a"], vValues["b"], vValues["prompt"], vValues["from"]));
        Assert.Equal("/chat", Screen.CompareLinks.Back("chat", "video")!.Value.Href);
        Assert.Equal("/video", Screen.CompareLinks.Back("try", "video")!.Value.Href);
        Assert.Null(Screen.CompareLinks.Back("https://elsewhere.example", "video"));
    }

    [Fact(DisplayName = "REQ-UI-217 a zero is written as a zero and a missing value in words")]
    public void MissingIsNotZero()
    {
        Assert.Equal(("0.0 s", "Not measured", "2 min 5 s"), (Screen.CompareFormat.Seconds(0), Screen.CompareFormat.Seconds(null), Screen.CompareFormat.Seconds(125.4)));
        Assert.Equal(("0.0 MB", "Not measured", "3.2 GB"), (Screen.CompareFormat.Bytes(0), Screen.CompareFormat.Bytes(null), Screen.CompareFormat.Bytes(3_200_000_000)));
    }
}
