using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.InProcess;
using TrStudio.InProcess.Routes;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>The routes of Models and of making things, in the app's own host with this part's registration hooks (REQ-FN-191, REQ-FN-196, REQ-UI-215).</summary>
public sealed class StudioRouteTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions cJson = new(JsonSerializerDefaults.Web);
    private readonly string strFolder = DesktopEngine.NewFolder();
    private readonly TinyEngine objEngine = new();
    private EngineHost objHost = null!;
    private int intRequests;

    public async Task InitializeAsync()
    {
        objEngine.Tasks["tiny"] = [new StudioModelTask { Task = GenerationTaskType.TextToImage, TakesPrompt = true, TakesSeed = true, Settings = [new ModelParamSpec { Key = "Width", Type = "int", DefaultValue = "64", Min = 32, Max = 128 }] }];
        var vRoot = Path.Combine(strFolder, "models");
        Directory.CreateDirectory(Path.Combine(vRoot, "tiny"));
        await File.WriteAllBytesAsync(Path.Combine(vRoot, "tiny", "w.gguf"), new byte[400]);
        objHost = EngineHost.Create(new EngineHostOptions
        {
            DataFolder = strFolder, KeyProtector = new CountingKeyProtector(), WorkerCount = 1, StartWorkers = false,
            ConfigureServices = aServices =>
            {
                aServices.AddSingleton(new LocalModelOptions { ModelRoot = vRoot, StateFolder = Path.Combine(strFolder, "notes"), UsableBytes = () => 50_000_000_000 });
                aServices.AddSingleton(new HeavyModelQueue(new ComfyRunGate()));
                aServices.AddSingleton<ILocalStudioEngine>(objEngine);
                aServices.AddSingleton<ILocalModelContributor>(new Tiny());
                aServices.AddStudioModelsModule();
                aServices.AddHttpClient(StudioModelsModule.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new Counting(() => intRequests++));
            },
            MapExtraRoutes = aRoutes => aRoutes.MapStudioModelEndpoints().MapStudioGenerationEndpoints(),
        });
        await objHost.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await objHost.DisposeAsync();
        Directory.Delete(strFolder, true);
    }

    [Fact(DisplayName = "REQ-UI-215 EverySignedInUserMayLookAndOnlyAnOwnerOrOperatorMayChange")]
    public async Task Permissions()
    {
        using var vNobody = Client(null);
        using var vMember = Client(UserRole.Creator);
        using var vOwner = Client(UserRole.Owner);
        foreach (var vPath in new[] { "", "/transfers", "/queue" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await vNobody.GetAsync(ApiRoutes.StudioModels + vPath)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await vMember.GetAsync(ApiRoutes.StudioModels + vPath)).StatusCode);
        }

        var vId = Guid.NewGuid();
        foreach (var vPath in new[] { "inspect", "versions/x/get", "versions/x/check", "versions/x/use-own", $"transfers/{vId}/resume", $"transfers/{vId}/cancel", "versions/x/removal-preview", $"removal-previews/{vId}/confirm", $"removals/{vId}/undo" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await vNobody.PostAsJsonAsync($"{ApiRoutes.StudioModels}/{vPath}", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await vMember.PostAsJsonAsync($"{ApiRoutes.StudioModels}/{vPath}", new { })).StatusCode);
            var vAnswer = await vOwner.PostAsJsonAsync($"{ApiRoutes.StudioModels}/{vPath}", new { });
            var vIsAsk = vPath is "inspect";
            Assert.Equal(vIsAsk ? HttpStatusCode.BadRequest : HttpStatusCode.NotFound, vAnswer.StatusCode);
            Assert.Equal(vIsAsk ? StudioErrorCode.InvalidRequest : StudioErrorCode.NotFound, (await vAnswer.Content.ReadFromJsonAsync<StudioError>(cJson))!.Code);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await vMember.GetAsync($"{ApiRoutes.StudioModels}/removals")).StatusCode);
        Assert.Empty((await vOwner.GetFromJsonAsync<StudioModelRemoval[]>($"{ApiRoutes.StudioModels}/removals", cJson))!);

        // All models lie in one folder, so no address links another one.
        Assert.Equal(HttpStatusCode.NotFound, (await vOwner.PostAsJsonAsync($"{ApiRoutes.StudioModels}/links", new { folder = strFolder, source = "folder" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await vOwner.DeleteAsync($"{ApiRoutes.StudioModels}/links/{vId}")).StatusCode);
        Assert.Equal(0, intRequests);
    }

    [Fact(DisplayName = "REQ-UI-215 TheCatalogueKeepsItsKindsAndNothingAnotherAppFetchedIsRemovedByRoute")]
    public async Task Catalogue()
    {
        using var vOwner = Client(UserRole.Owner);
        var vAll = (await vOwner.GetFromJsonAsync<StudioModelCatalogue>(ApiRoutes.StudioModels, cJson))!;
        Assert.Contains(vAll.Versions, aVersion => aVersion is { ModelId: "sd-turbo", Readiness: StudioModelReadiness.Available } && aVersion.Engine == MediaStoreBuild.PictureEngine);
        Assert.Equal(MediaStoreBuild.H3Versions, vAll.Versions.Count(aVersion => aVersion.ModelId.StartsWith("minimax-h3", StringComparison.Ordinal)));

        // A version that is only listed has no work, so no screen can offer it.
        var vListed = vAll.Versions.Where(aVersion => aVersion.ModelId.StartsWith("minimax-h3", StringComparison.Ordinal) && aVersion.Format.StartsWith("gguf", StringComparison.Ordinal)).ToArray();
        Assert.Equal(MediaStoreBuild.HasStore ? 4 : 0, vListed.Length);
        Assert.All(vListed, aVersion => Assert.Empty(aVersion.Tasks));

        // The module itself registers what the app's own voice needs, so its three engines have their versions and their work.
        Assert.All(new[] { "parler", "chatterbox", "faster-whisper" }, aEngine => Assert.Single(Assert.Single(vAll.Versions, aVersion => aVersion.Engine == aEngine).Tasks));
        var vVideo = (await vOwner.GetFromJsonAsync<StudioModelCatalogue>(ApiRoutes.StudioModels + "?kind=Video", cJson))!;
        Assert.All(vVideo.Versions, aVersion => Assert.Equal(StudioModelKind.Video, aVersion.Kind));
        Assert.Equal(HttpStatusCode.BadRequest, (await vOwner.GetAsync(ApiRoutes.StudioModels + "?kind=Cheese")).StatusCode);
        var vTiny = vAll.Versions.Single(aVersion => aVersion.ModelId == "tiny");
        Assert.Equal(vTiny.VersionId, (await vOwner.GetFromJsonAsync<StudioModelVersion>($"{ApiRoutes.StudioModels}/versions/{vTiny.VersionId}", cJson))!.VersionId);

        // The files were not fetched by TrStudio, so the preview says no and nothing can be confirmed.
        var vPreview = (await (await vOwner.PostAsync($"{ApiRoutes.StudioModels}/versions/{vTiny.VersionId}/removal-preview", null)).Content.ReadFromJsonAsync<StudioModelRemovalPreview>(cJson))!;
        Assert.Equal(StudioErrorCode.PermissionDenied, vPreview.Refusal!.Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await vOwner.PostAsync($"{ApiRoutes.StudioModels}/removal-previews/{vPreview.PreviewId}/confirm", null)).StatusCode);

        Assert.Equal(0, intRequests);
    }

    [Fact(DisplayName = "REQ-FN-191 AJobIsCheckedStartedFollowedAndStoppedByRouteAndBelongsToItsUser")]
    public async Task Job()
    {
        using var vMine = Client(UserRole.Creator);
        using var vOther = Client(UserRole.Creator, "user-b");
        var vVersion = (await vMine.GetFromJsonAsync<StudioModelCatalogue>(ApiRoutes.StudioModels, cJson))!.Versions.Single(aVersion => aVersion.ModelId == "tiny").VersionId;
        var vRequest = new StudioGenerationRequest { Task = GenerationTaskType.TextToImage, ModelVersionId = vVersion, Prompt = "a kite", Seed = 5, Label = "Kite" };
        Assert.True((await PostAsync<StudioGenerationCheck>(vMine, "check", vRequest)).CanRun);
        var vNo = await vMine.PostAsJsonAsync(ApiRoutes.StudioGenerations, vRequest with { Task = GenerationTaskType.TextToMusic });
        Assert.Equal((HttpStatusCode.Conflict, StudioErrorCode.InputNotSupported), (vNo.StatusCode, (await vNo.Content.ReadFromJsonAsync<StudioError>(cJson))!.Code));

        objEngine.Hold = new TaskCompletionSource();
        var vJob = await PostAsync<StudioGenerationJob>(vMine, "", vRequest);
        var vSecond = await PostAsync<StudioGenerationJob>(vMine, "", vRequest with { RequestId = Guid.NewGuid() });
        await UntilAsync(async () => (await vMine.GetFromJsonAsync<StudioGenerationJob>($"{ApiRoutes.StudioGenerations}/{vJob.JobId}", cJson))!.State == JobState.Running && objEngine.Works.Count == 1);
        Assert.Equal(2, (await vMine.GetFromJsonAsync<HeavyModelQueueEntry[]>(ApiRoutes.StudioModels + "/queue", cJson))!.Length);
        Assert.All((await vOther.GetFromJsonAsync<HeavyModelQueueEntry[]>(ApiRoutes.StudioModels + "/queue", cJson))!, aEntry => Assert.Null(aEntry.Label));
        foreach (var vPath in new[] { "", "/events" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await vOther.GetAsync($"{ApiRoutes.StudioGenerations}/{vJob.JobId}{vPath}")).StatusCode);
        }

        var vPage = await PageAsync(vMine, vJob.JobId, 0);
        Assert.False(vPage.Ended);
        Assert.Equal(1, vPage.Events[0].Sequence);
        var vEmpty = await PageAsync(vMine, vJob.JobId, vPage.Next);
        Assert.Equal((0, vPage.Next, false), (vEmpty.Events.Count, vEmpty.Next, vEmpty.Ended));
        Assert.Equal(JobState.Cancelled, (await PostAsync<StudioGenerationJob>(vMine, $"{vSecond.JobId}/cancel", new { })).State);
        objEngine.Hold.SetResult();
        await UntilAsync(async () => (await PageAsync(vMine, vJob.JobId, vPage.Next)).Ended);
        var vDone = (await PageAsync(vMine, vJob.JobId, vPage.Next)).Events[^1];
        Assert.Equal((JobState.Succeeded, true, 5L), (vDone.Job.State, vDone.IsLast, vDone.Job.SeedUsed));

        // The result is a library picture like any other: the Gallery's route plays it.
        var vPicture = await vMine.GetAsync($"/api/v1/assets/{vDone.Job.Results[0].AssetId}/content");
        Assert.Equal((HttpStatusCode.OK, "image/png"), (vPicture.StatusCode, vPicture.Content.Headers.ContentType?.MediaType));
        Assert.Single(objEngine.Works);
        Assert.Equal(0, intRequests);
    }

    [Fact(DisplayName = "REQ-NFR-017 EveryAddressTheScreensUseForLocalModelsIsMappedByThisPartsHooks")]
    public void EveryScreenAddressIsMapped()
    {
        var vText = string.Concat(Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "src", "TrStudioUI"), "*.*", SearchOption.AllDirectories)
            .Where(aPath => aPath.EndsWith(".razor", StringComparison.Ordinal) || (aPath.EndsWith(".cs", StringComparison.Ordinal) && !aPath.Contains("/obj/", StringComparison.Ordinal))).Select(File.ReadAllText));
        var vAsked = Regex.Matches(vText, @"\{ApiRoutes\.(StudioModels|StudioGenerations)\}([^""?]*)")
            .Select(aMatch => (aMatch.Groups[1].Value == "StudioModels" ? ApiRoutes.StudioModels : ApiRoutes.StudioGenerations) + Regex.Replace(aMatch.Groups[2].Value, @"\{[^}]+\}", "{}")).ToHashSet();
        var vMapped = objHost.Routes.Routes.Select(aRoute => "/" + Regex.Replace(aRoute.Template.Trim('/'), @"\{[^}]+\}", "{}")).ToHashSet();
        Assert.True(vAsked.Count >= 12, string.Join(", ", vAsked));
        Assert.Empty(vAsked.Where(aPath => !vMapped.Contains(aPath)));
    }

    [Fact(DisplayName = "REQ-UI-215 TheModelsLieInTheOneFolderOfThisMacUserUnlessATestNamesAnotherAndOldFolderSettingsDoNothing")]
    public void OneFolder()
    {
        var vMedia = new TechieRagMedia(Microsoft.Extensions.Logging.Abstractions.NullLogger<TechieRagMedia>.Instance);
        LocalModelOptions Read(params (string Key, string Value)[] aSettings) => new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(aSettings.ToDictionary(aRow => aRow.Key, aRow => (string?)aRow.Value)).Build())
            .AddSingleton<ITechieRagMedia>(vMedia).AddStudioModelsModule().BuildServiceProvider().GetRequiredService<LocalModelOptions>();

        Assert.EndsWith("/Library/Application Support/TechieRag/models", vMedia.ModelRoot, StringComparison.Ordinal);
        Assert.Equal(vMedia.ModelRoot, Read(("StudioModels:TrialFolders:0", "trials/one"), ("StudioModels:Home", strFolder)).ModelRoot);
        Assert.Equal(Path.Combine(strFolder, "models"), Read((StudioModelsModule.ModelRootKey, Path.Combine(strFolder, "models"))).ModelRoot);
    }

    private static async Task<T> PostAsync<T>(HttpClient aClient, string aPath, object aBody)
    {
        var vAnswer = await aClient.PostAsJsonAsync($"{ApiRoutes.StudioGenerations}{(aPath.Length > 0 ? "/" + aPath : "")}", aBody);
        Assert.True(vAnswer.IsSuccessStatusCode, await vAnswer.Content.ReadAsStringAsync());
        return (await vAnswer.Content.ReadFromJsonAsync<T>(cJson))!;
    }

    private static async Task<StudioEventPage<StudioGenerationEvent>> PageAsync(HttpClient aClient, Guid aJobId, long aAfter) =>
        (await aClient.GetFromJsonAsync<StudioEventPage<StudioGenerationEvent>>($"{ApiRoutes.StudioGenerations}/{aJobId}/events?after={aAfter}", cJson))!;

    private static async Task UntilAsync(Func<Task<bool>> aDone)
    {
        var vEnd = DateTime.UtcNow.AddSeconds(15);
        while (!await aDone())
        {
            Assert.True(DateTime.UtcNow < vEnd, "It did not happen in time.");
            await Task.Delay(20);
        }
    }

    private HttpClient Client(UserRole? aRole, string aUserId = "user-a")
    {
        var vClient = new HttpClient(new InProcessEngineHandler(objHost), true) { BaseAddress = InProcessEngineHandler.BaseAddress };
        if (aRole is { } vRole)
        {
            var vToken = "t-" + Guid.NewGuid().ToString("N");
            objHost.Sessions.SignIn(vToken, aUserId, null, vRole);
            vClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", vToken);
        }

        return vClient;
    }

    private sealed class Tiny : ILocalModelContributor
    {
        public IReadOnlyList<LocalModelDefinition> GetDefinitions() =>
        [
            new LocalModelDefinition { ModelId = "tiny", ModelName = "Tiny", VersionName = "One", Kind = StudioModelKind.Picture, Engine = "tiny-engine", Format = "gguf", Folder = "tiny", Files = [new LocalModelFile { FileName = "w.gguf", SizeBytes = 400 }] },
        ];
    }

    private sealed class Counting(Action aCount) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            aCount();
            throw new HttpRequestException("The network was used.");
        }
    }
}
