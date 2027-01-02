using Dapper;
using Microsoft.Extensions.FileProviders;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Components;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.InProcess;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.TestHost;
using TrStudio.Tests.Unit.Compare;
using TrStudio.Tests.Unit.StudioContracts;
using TrStudioUI.Auth;
using TrStudioUI.Navigation;

// TEST TOOL ONLY, never shipped (REQ-UI-217). Everything it needs comes from the command line: --urls, --Compare:Data (a folder that can be thrown
// away), --Compare:Media (a.png, b.png, a.mp4, b.mp4) and --Compare:Script (the tables). No model is loaded and nothing goes to a network.
var vBuilder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, EnvironmentName = "Development", ApplicationName = "TrStudio.TestHost" });
var vMedia = Path.GetFullPath(vBuilder.Configuration["Compare:Media"]!);
vBuilder.Services.AddRazorComponents().AddInteractiveServerComponents();
vBuilder.Services.AddTrBlazeUIPrimitives();
vBuilder.Services.AddScoped<ToastService>();
vBuilder.Services.AddSingleton<TrStudioUI.Services.IFileReveal, TrStudioUI.Services.NoFileReveal>();
vBuilder.Services.AddSingleton<TrStudioUI.Services.IClipExport, TrStudioUI.Services.NoClipExport>();
vBuilder.Services.AddTrStudioRoleBasedNavigation(TrStudioNavSets.CreateCreatorNavigation(), TrStudioNavSets.CreateManagementNavigation());
vBuilder.Services.AddTrStudioAuthSession();

var vNotReady = FixtureVersions.Picture("fixture-missing", "Not here yet", aReadiness: StudioModelReadiness.Available);
var vLibrary = new StandInModelLibrary(FixtureVersions.Picture("fixture-north", "North"), FixtureVersions.Picture("fixture-south", "South"), FixtureVersions.Picture("fixture-words", "Words only", aTakesPicture: false), vNotReady,
    FixtureVersions.Video("fixture-film-one", "Film one"), FixtureVersions.Video("fixture-film-two", "Film two", aMakesSound: false));
var vQueue = new StandInHeavyModelQueue();
var vFails = new HashSet<string>();
EngineHost? vHost = null;
FixtureGeneration? vGeneration = null;
vGeneration = new FixtureGeneration(vLibrary, vQueue)
{
    // South and Film two use half the steps, and say so; that is what the screen must show before the start.
    Uses = aRequest => !IsSecond(aRequest.ModelVersionId) || aRequest.Settings.Steps is null ? null
        : (aRequest.Settings with { Steps = 4 }, [new StudioSettingDifference("Steps", $"{aRequest.Settings.Steps}", "4", "This version always uses 4 steps.")]),
    // The first of the two is measured whole: cold once, then warm with a load of zero. The second has gaps, which are not zero.
    Measure = (aVersionId, _) => Measured(aVersionId),
    Make = async (aRequest, aUserId, _) =>
    {
        if (vFails.Remove(aRequest.ModelVersionId))
        {
            return null;
        }

        var vVideo = aRequest.Task is GenerationTaskType.TextToVideo or GenerationTaskType.ImageToVideo;
        var vName = (IsSecond(aRequest.ModelVersionId) ? "b" : "a") + (vVideo ? ".mp4" : ".png");
        return await KeepAsync(aUserId, vName, aRequest.Prompt, aRequest.Seed);
    },
};

vHost = EngineHost.Create(new EngineHostOptions
{
    DataFolder = Path.GetFullPath(vBuilder.Configuration["Compare:Data"]!),
    SignIn = new SignInSettings("http://127.0.0.1:9/", 1, "test-only-key"),
    KeyProtector = new TestKeyProtector(),
    StartWorkers = false,
    ExtraSettings = new Dictionary<string, string?> { ["AppManager:BaseUrl"] = "http://127.0.0.1:9/" },
    ConfigureServices = aServices =>
    {
        aServices.AddSingleton<IStudioModelLibrary>(vLibrary);
        aServices.AddSingleton<IHeavyModelQueue>(vQueue);
        aServices.AddSingleton<IStudioGenerationService>(vGeneration);
    },
});
await vHost.StartAsync();

// The proposed tables, as integration's migration will make them.
using (var vConnection = await vHost.Services.GetRequiredService<IDbConnectionFactory>().CreateOpenConnectionAsync())
{
    await vConnection.ExecuteAsync(await File.ReadAllTextAsync(vBuilder.Configuration["Compare:Script"]!));
}

vBuilder.Services.AddSingleton(vHost);
vBuilder.Services.AddHttpClient("TrStudioApi", aClient => aClient.BaseAddress = InProcessEngineHandler.BaseAddress)
    .ConfigurePrimaryHttpMessageHandler(aProvider => new InProcessEngineHandler(aProvider.GetRequiredService<EngineHost>()))
    .AddHttpMessageHandler<AuthTokenHandler>();

var vApp = vBuilder.Build();
vApp.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(Path.GetFullPath(Path.Combine(vBuilder.Environment.ContentRootPath, "..", "TrStudio.TestHost", "wwwroot"))) });
vApp.UseAntiforgery();
vApp.MapPost("/test/session", (string userId) =>
{
    var vToken = "test-" + Guid.NewGuid().ToString("N");
    vHost.Sessions.SignIn(vToken, userId, null, UserRole.Creator);
    return Results.Ok(new { token = vToken });
});

// A picture or clip in a user's library; and what the fixture does next: a version's runs wait (hold), go on (release) or fail once (fail).
vApp.MapPost("/test/asset", async (string userId, string file) => Results.Ok(new { assetId = (await KeepAsync(userId, file, "A saved " + file, null)).AssetId }));
vApp.MapPost("/test/compare", (string? hold, string? release, string? fail) =>
{
    if (hold is not null)
    {
        vGeneration.Holds[IdOf(hold)] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    if (release is not null && vGeneration.Holds.Remove(IdOf(release), out var vHeld))
    {
        vHeld.TrySetResult();
    }

    if (fail is not null)
    {
        vFails.Add(IdOf(fail));
    }

    return Results.Ok();
});
vApp.MapGet("/test/compare", () => Results.Ok(new { mostAtOnce = vGeneration.MostAtOnce, started = vGeneration.Started.Select(aRequest => new { aRequest.ModelVersionId, aRequest.Prompt, aRequest.Seed, aRequest.Settings, aRequest.References }) }));
vApp.MapStaticAssets();
vApp.MapRazorComponents<App>().AddInteractiveServerRenderMode().AddAdditionalAssemblies(typeof(TrStudioUI.Layout.MainLayout).Assembly);
await vApp.RunAsync();
await vHost.DisposeAsync();

// The run's number within its comparison, which the words tell apart.
StudioMeasurements Measured(string aVersionId)
{
    var vPrompt = vGeneration!.Started.Last(aRequest => aRequest.ModelVersionId == aVersionId).Prompt;
    var vRun = vGeneration.Started.Count(aRequest => aRequest.ModelVersionId == aVersionId && aRequest.Prompt == vPrompt);
    return IsSecond(aVersionId)
        ? new StudioMeasurements { WaitSeconds = 0, MakeSeconds = 6 + vRun, WasWarm = vRun > 1 ? true : null }
        : new StudioMeasurements { WaitSeconds = 0, LoadSeconds = vRun == 1 ? 2.5 : 0, MakeSeconds = vRun == 1 ? 9 : 2 + vRun, PeakMemoryBytes = 3_200_000_000, WasWarm = vRun > 1 };
}

static bool IsSecond(string aVersionId) => aVersionId.StartsWith("fixture-south", StringComparison.Ordinal) || aVersionId.StartsWith("fixture-film-two", StringComparison.Ordinal);

string IdOf(string aModelId) => vLibrary.GetCatalogueAsync().Result.Versions.Single(aVersion => aVersion.ModelId == aModelId).VersionId;

async Task<StudioResultAsset> KeepAsync(string aUserId, string aFile, string aPrompt, long? aSeed)
{
    var vId = Guid.NewGuid();
    var vVideo = aFile.EndsWith(".mp4", StringComparison.Ordinal);
    var vPath = await vHost!.Services.GetRequiredService<IAssetStorage>().SaveAsync(Path.Combine(aUserId, vId.ToString("N") + Path.GetExtension(aFile)), await File.ReadAllBytesAsync(Path.Combine(vMedia, Path.GetFileName(aFile))));
    await vHost.Services.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset
    {
        AssetId = vId, UserId = aUserId, JobId = Guid.NewGuid(), Kind = vVideo ? "video" : "image", StoragePath = vPath, ModelId = "fixture", Width = 320, Height = 240, SeedUsed = aSeed,
        ParamsJson = System.Text.Json.JsonSerializer.Serialize(new { prompt = aPrompt }), CreatedUtc = DateTime.UtcNow,
    });
    return new StudioResultAsset { AssetId = vId, Kind = vVideo ? "video" : "image", Width = 320, Height = 240, Seconds = vVideo ? (aFile[0] == 'a' ? 3 : 2) : null, FramesPerSecond = vVideo ? 12 : null, HasSound = vVideo };
}
