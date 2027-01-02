using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Venice;
using TrStudio.InProcess;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// Owner run of 22 Nov 2026, point 6 (BRD-212, REQ-FN-121): one user's models, provider keys and library
/// never show for another user of this Mac; and BRD-213 (REQ-NFR-026): a test library never opens the
/// owner's. The real in-process engine on SQLite files under tests/.artifacts, reached through
/// <see cref="InProcessEngineHandler"/> exactly as the screens reach it. No key is real.
/// </summary>
public class UserLibraryTests
{
    // One unlock key for the whole test, as the Mac's Keychain keeps one across restarts.
    private readonly CountingKeyProtector objProtector = new();

    private async Task<LibraryRouter> StartAsync(string aFolder)
    {
        var vRouter = LibraryRouter.Create(new EngineHostOptions
        {
            DataFolder = aFolder,
            KeyProtector = objProtector,
            StartWorkers = false
        });
        Assert.True(await vRouter.StartAsync());
        return vRouter;
    }

    private static HttpClient Client(LibraryRouter aRouter, string aToken)
    {
        var vClient = new HttpClient(new InProcessEngineHandler(aRouter), disposeHandler: true) { BaseAddress = InProcessEngineHandler.BaseAddress };
        vClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", aToken);
        return vClient;
    }

    private static string SignIn(LibraryRouter aRouter, string aUserId, UserRole aRole)
    {
        var vToken = "t-" + Guid.NewGuid().ToString("N");
        aRouter.Root.Sessions.SignIn(vToken, aUserId, null, aRole);
        return vToken;
    }

    private static async Task MakeOwnThingsAsync(HttpClient aClient, string aWho)
    {
        // A provider key, a model and a project: each of the three things the owner named.
        var vKey = await aClient.PutAsJsonAsync(ApiRoutes.Providers + "/keys", new ProviderKeyUpsertRequest { ProviderName = "HeyGen", ApiKey = $"test-key-of-{aWho}", IsEnabled = false });
        Assert.True(vKey.IsSuccessStatusCode, $"key save answered {(int)vKey.StatusCode}");
        var vModel = new RegistryModel
        {
            Id = $"model-of-{aWho}", DisplayName = $"Model of {aWho}", Task = GenerationTaskType.TextToImage, ProviderKind = ProviderKind.ComfyUi,
            Tier = GenerationTier.Fast, License = "Commercial", SafetyClass = SafetyClass.SyntheticDefault, IsEnabled = true, IsReady = true
        };
        var vRow = await aClient.PutAsJsonAsync($"{ApiRoutes.Registry}/{vModel.Id}", new RegistryModelUpsertRequest { Model = vModel });
        Assert.True(vRow.IsSuccessStatusCode, $"model save answered {(int)vRow.StatusCode}");
        var vProject = await aClient.PostAsJsonAsync(ApiRoutes.Projects, new ProjectCreateRequest { Name = $"Project of {aWho}" });
        Assert.True(vProject.IsSuccessStatusCode, $"project save answered {(int)vProject.StatusCode}");
    }

    private static async Task<string> SeenByAsync(HttpClient aClient)
        => await aClient.GetStringAsync(ApiRoutes.Providers + "/keys")
            + await aClient.GetStringAsync(ApiRoutes.Registry)
            + await aClient.GetStringAsync(ApiRoutes.Projects);

    /// <summary>BRD-212: two owners and a creator on one Mac each see only their own keys, models and projects.</summary>
    [Fact(DisplayName = "REQ-FN-121 OneUsersModelsKeysAndLibraryNeverShowForAnother")]
    public async Task OneUsersModelsKeysAndLibraryNeverShowForAnother()
    {
        var vFolder = DesktopEngine.NewFolder();
        try
        {
            await using (var vRouter = await StartAsync(vFolder))
            {
                using var vFirst = Client(vRouter, SignIn(vRouter, "1001", UserRole.Owner));
                using var vSecond = Client(vRouter, SignIn(vRouter, "1002", UserRole.Owner));
                using var vCreator = Client(vRouter, SignIn(vRouter, "1003", UserRole.Creator));

                await MakeOwnThingsAsync(vFirst, "first");
                await MakeOwnThingsAsync(vSecond, "second");

                var vFirstSees = await SeenByAsync(vFirst);
                var vSecondSees = await SeenByAsync(vSecond);
                Assert.Contains("model-of-first", vFirstSees);
                Assert.Contains("Project of first", vFirstSees);
                Assert.DoesNotContain("model-of-second", vFirstSees);
                Assert.DoesNotContain("Project of second", vFirstSees);
                Assert.Contains("model-of-second", vSecondSees);
                Assert.DoesNotContain("model-of-first", vSecondSees);
                Assert.DoesNotContain("Project of first", vSecondSees);

                // The creator's studios: none of the owners' models, none of their projects.
                var vCreatorSees = await vCreator.GetStringAsync(ApiRoutes.Models) + await vCreator.GetStringAsync(ApiRoutes.Projects);
                Assert.DoesNotContain("model-of-", vCreatorSees);
                Assert.DoesNotContain("Project of", vCreatorSees);

                // Each key sits in its own user's database only.
                Assert.Equal(1L, Count(vRouter.Root.DatabasePath, "SELECT COUNT(*) FROM \"ProviderKey\" WHERE \"ProviderName\" = 'HeyGen'"));
                var vSecondDb = Path.Combine(vFolder, LibraryRouter.UsersFolderName, "1002", "TrStudio.db");
                Assert.True(File.Exists(vSecondDb));
                Assert.Equal(0L, Count(vSecondDb, "SELECT COUNT(*) FROM \"RegistryModel\" WHERE \"RegistryModelId\" = 'model-of-first'"));
                Assert.Equal(0L, Count(Path.Combine(vFolder, LibraryRouter.UsersFolderName, "1003", "TrStudio.db"), "SELECT COUNT(*) FROM \"Project\""));

                // The data folder's own library is the first owner's.
                Assert.Equal("1001", vRouter.OwnerUserId());
            }

            // After a restart the same users find their own things, and nobody else's.
            await using (var vAgain = await StartAsync(vFolder))
            {
                using var vFirst = Client(vAgain, SignIn(vAgain, "1001", UserRole.Owner));
                using var vSecond = Client(vAgain, SignIn(vAgain, "1002", UserRole.Owner));
                Assert.Contains("model-of-first", await SeenByAsync(vFirst));
                Assert.DoesNotContain("model-of-first", await SeenByAsync(vSecond));
                Assert.Contains("model-of-second", await SeenByAsync(vSecond));
            }
        }
        finally
        {
            CloseAll(vFolder);
            TryDelete(vFolder);
        }
    }

    /// <summary>BRD-212: a creator who signs in first never takes the data folder's own library.</summary>
    [Fact(DisplayName = "REQ-FN-121 ACreatorSigningInFirstDoesNotTakeTheExistingLibrary")]
    public async Task ACreatorSigningInFirstDoesNotTakeTheExistingLibrary()
    {
        var vFolder = DesktopEngine.NewFolder();
        try
        {
            await using var vRouter = await StartAsync(vFolder);
            using var vCreator = Client(vRouter, SignIn(vRouter, "2001", UserRole.Creator));
            Assert.True((await vCreator.GetAsync(ApiRoutes.Projects)).IsSuccessStatusCode);
            Assert.Null(vRouter.OwnerUserId());
            Assert.True(Directory.Exists(Path.Combine(vFolder, LibraryRouter.UsersFolderName, "2001")));

            using var vOwner = Client(vRouter, SignIn(vRouter, "2002", UserRole.Owner));
            Assert.True((await vOwner.GetAsync(ApiRoutes.Projects)).IsSuccessStatusCode);
            Assert.Equal("2002", vRouter.OwnerUserId());
        }
        finally
        {
            CloseAll(vFolder);
            TryDelete(vFolder);
        }
    }

    /// <summary>BRD-213: a test library is named test-…; any other name opens nothing; a released copy ignores the argument.</summary>
    [Fact(DisplayName = "REQ-NFR-026 ATestLibraryNeverOpensTheOwnersLibrary")]
    public void ATestLibraryNeverOpensTheOwnersLibrary()
    {
        var vArea = Path.Combine(TestTemp.Root, "app-area");
        var vOwn = Path.Combine(vArea, "TrStudio");

        var vNormal = DesktopLibrary.Choose(vArea, new[] { "/Applications/TrStudio.app/Contents/MacOS/TrStudio" }, true);
        Assert.Equal(vOwn, vNormal.DataFolder);
        Assert.Null(vNormal.Refusal);

        var vTest = DesktopLibrary.Choose(vArea, new[] { "TrStudio", "--library", "test-owner-run" }, true);
        Assert.Equal(Path.Combine(vArea, DesktopLibrary.TestLibrariesFolder, "test-owner-run"), vTest.DataFolder);
        Assert.NotEqual(vOwn, vTest.DataFolder);
        Assert.Null(vTest.Refusal);

        foreach (var vName in new[] { "TrStudio", "", "../TrStudio", "test-", "Test-Run", "test-a/../../TrStudio", "owner" })
        {
            var vRefused = DesktopLibrary.Choose(vArea, new[] { "TrStudio", "--library", vName }, true);
            Assert.NotNull(vRefused.Refusal);
            Assert.NotEqual(vOwn, vRefused.DataFolder);
            Assert.False(vRefused.DataFolder.StartsWith(vOwn + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        }

        var vReleased = DesktopLibrary.Choose(vArea, new[] { "TrStudio" }, false);
        Assert.Equal(vOwn, vReleased.DataFolder);
        Assert.False(vReleased.IsWorkspace);
    }

    /// <summary>A test library may be kept inside the project (tests/.artifacts) in a Debug build, and nowhere else.</summary>
    [Fact(DisplayName = "REQ-NFR-027 ATestLibraryRootStaysInsideTheProjectArtifacts")]
    public void ATestLibraryRootStaysInsideTheProjectArtifacts()
    {
        var vArea = Path.Combine(TestTemp.Root, "app-area");
        var vRepo = Path.Combine(TestTemp.Root, "repo");
        var vLibraries = Path.Combine(vRepo, "tests", ".artifacts", "test-libraries");

        var vRelative = DesktopLibrary.Choose(vArea, new[] { "TrStudio", "--library", "test-owner-run", "--library-root", "tests/.artifacts/test-libraries" }, true, vRepo);
        Assert.Null(vRelative.Refusal);
        Assert.Equal(Path.Combine(vLibraries, "test-owner-run"), vRelative.DataFolder);

        var vAbsolute = DesktopLibrary.Choose(vArea, new[] { "TrStudio", "--library=test-a", "--library-root=" + vLibraries }, true, vRepo);
        Assert.Null(vAbsolute.Refusal);
        Assert.Equal(Path.Combine(vLibraries, "test-a"), vAbsolute.DataFolder);

        foreach (var vRoot in new[] { "", "tests", "tests/.artifacts", "tests/.artifacts/../..", "../elsewhere", "/tmp/x", "tests/.artifactsX/y" })
        {
            var vRefused = DesktopLibrary.Choose(vArea, new[] { "TrStudio", "--library", "test-a", "--library-root", vRoot }, true, vRepo);
            Assert.NotNull(vRefused.Refusal);
            Assert.False(vRefused.DataFolder.StartsWith(vRepo, StringComparison.Ordinal));
            Assert.False(vRefused.DataFolder.StartsWith(Path.Combine(vArea, "TrStudio") + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        }

        // No repository root baked in (a build that is not Debug-from-the-project): the folder is refused.
        Assert.NotNull(DesktopLibrary.Choose(vArea, new[] { "TrStudio", "--library", "test-a", "--library-root", "tests/.artifacts/x" }, true, null).Refusal);

        // A released copy takes no other folder, and does not fall back to its own library either.
        var vReleased = DesktopLibrary.Choose(vArea, new[] { "TrStudio", "--library", "test-a", "--library-root", "tests/.artifacts/x" }, false, vRepo);
        Assert.NotNull(vReleased.Refusal);
        Assert.NotEqual(Path.Combine(vArea, "TrStudio"), vReleased.DataFolder);
    }

    /// <summary>
    /// BRD-213: no check names the owner's library folder, and every script that drives the real Mac app goes
    /// through the test-library guard first, which refuses the owner's library.
    /// </summary>
    [Fact(DisplayName = "REQ-NFR-026 RealAppScriptsUseOnlyATestLibrary")]
    public void RealAppScriptsUseOnlyATestLibrary()
    {
        var vVerify = Path.Combine(RepoPaths.Root, "tests", "verify");
        foreach (var vScript in Directory.EnumerateFiles(vVerify, "mac-*.mjs"))
        {
            var vText = File.ReadAllText(vScript);
            if (vText.Contains("openSession(", StringComparison.Ordinal))
            {
                Assert.True(vText.Contains("ensureTestLibrary(", StringComparison.Ordinal), $"{Path.GetFileName(vScript)} drives the real app without the test-library guard");
                Assert.Contains("'appium:arguments': launchArguments()", vText);
            }
        }

        Assert.Matches("^test-[a-z0-9-]+$", (string?)System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(vVerify, "testsettings.json")))!["Verify"]!["Mac"]!["TestLibrary"]);
        var vGuard = File.ReadAllText(Path.Combine(vVerify, "mac-test-library.mjs"));
        Assert.Contains("REFUSED: TrStudio is running on its own library", vGuard);

        // No script, seed or test setting names the owner's library folder.
        var vNeedles = new[] { "Containers/com.techierathore.trstudio", "Data/Library/TrStudio" };
        foreach (var vRoot in new[] { Path.Combine(RepoPaths.Root, "tests", "verify"), Path.Combine(RepoPaths.Root, "tools") })
        {
            foreach (var vFile in Directory.EnumerateFiles(vRoot, "*", SearchOption.AllDirectories)
                .Where(aPath => !aPath.Contains(Path.DirectorySeparatorChar + ".artifacts", StringComparison.Ordinal)
                    && new[] { ".mjs", ".js", ".ts", ".sh", ".json", ".py", ".swift" }.Contains(Path.GetExtension(aPath))))
            {
                var vText = File.ReadAllText(vFile);
                Assert.False(vNeedles.Any(aNeedle => vText.Contains(aNeedle, StringComparison.Ordinal)), $"{vFile} names the owner's library folder");
            }
        }
    }

    /// <summary>BRD-213: a refused name opens no library at all: nothing is created and every screen says why.</summary>
    [Fact(DisplayName = "REQ-NFR-026 ARefusedLibraryNameOpensNothing")]
    public async Task ARefusedLibraryNameOpensNothing()
    {
        var vArea = Path.Combine(DesktopEngine.NewFolder(), "area");
        var vChoice = DesktopLibrary.Choose(vArea, new[] { "TrStudio", "--library", "TrStudio" }, true);
        await using var vRouter = LibraryRouter.Create(new EngineHostOptions
        {
            DataFolder = vChoice.DataFolder,
            StartupRefusal = vChoice.Refusal,
            KeyProtector = new CountingKeyProtector(),
            StartWorkers = false
        });
        Assert.False(await vRouter.StartAsync());
        Assert.False(Directory.Exists(vChoice.DataFolder));
        using var vClient = new HttpClient(new InProcessEngineHandler(vRouter)) { BaseAddress = InProcessEngineHandler.BaseAddress };
        var vAnswer = await vClient.GetAsync(ApiRoutes.Projects);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, vAnswer.StatusCode);
        Assert.Contains("No library was opened", await vAnswer.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// BRD-211 (REQ-FN-123): the rows the app ships never appear as the user's own: saving and connecting a
    /// Venice key adds nothing; a row is in the list only once ticked, and unticking puts it back.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-123 AppRowsEnterTheListOnlyWhenTheUserAddsThem")]
    public async Task AppRowsEnterTheListOnlyWhenTheUserAddsThem()
    {
        var vVenice = new FakeVeniceHandler().Json("rate_limits", "{\"data\":{}}").Json("models", "{\"data\":[]}");
        await using var vEngine = await DesktopEngine.StartAsync(aRealConnectionCheck: true, aConfigure: aServices =>
            aServices.AddHttpClient(VeniceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => vVenice));
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Owner));

        var vConnect = await (await vClient.PostAsJsonAsync($"{ApiRoutes.ProviderSetup}/venice/connect", new ProviderConnectRequest { ApiKey = "test-only-venice-key" }))
            .Content.ReadFromJsonAsync<ProviderConnectResponse>();
        Assert.True(vConnect!.Connected, vConnect.Message);

        string Listed(string aJson) => aJson;
        var vRegistry = Listed(await vClient.GetStringAsync(ApiRoutes.Registry));
        var vStudios = await vClient.GetStringAsync(ApiRoutes.Models);
        Assert.DoesNotContain("venice-wan3-i2v", vRegistry);
        Assert.DoesNotContain("venice-wan3-r2v", vRegistry);
        Assert.DoesNotContain("venice-wan3", vStudios);

        var vAdd = await vClient.PostAsJsonAsync($"{ApiRoutes.ProviderSetup}/venice/models", new ProviderModelAddRequest { RegistryId = "venice-wan3-i2v" });
        Assert.True(vAdd.IsSuccessStatusCode);
        Assert.Contains("venice-wan3-i2v", await vClient.GetStringAsync(ApiRoutes.Registry));
        Assert.DoesNotContain("venice-wan3-r2v", await vClient.GetStringAsync(ApiRoutes.Registry));

        var vRemove = await vClient.DeleteAsync($"{ApiRoutes.ProviderSetup}/venice/models/venice-wan3-i2v");
        Assert.Equal(HttpStatusCode.NoContent, vRemove.StatusCode);
        Assert.DoesNotContain("venice-wan3-i2v", await vClient.GetStringAsync(ApiRoutes.Registry));
        // The row stays for the features that use it by id (the digital twin, multi-shot, clip extension).
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM \"RegistryModel\" WHERE \"RegistryModelId\" = 'venice-wan3-i2v' AND \"AddedByUser\" = 0"));
    }

    /// <summary>BRD-206 (REQ-FN-122): Connect saves, tests and switches on only when the test passes; a refusal says why plainly.</summary>
    [Fact(DisplayName = "REQ-FN-122 ConnectSwitchesOnOnlyWhenTheTestPasses")]
    public async Task ConnectSwitchesOnOnlyWhenTheTestPasses()
    {
        var vVenice = new FakeVeniceHandler()
            .Json("rate_limits", "{\"error\":\"Authentication failed\"}", HttpStatusCode.Unauthorized)
            .Json("rate_limits", "{\"data\":{}}");
        await using var vEngine = await DesktopEngine.StartAsync(aRealConnectionCheck: true, aConfigure: aServices =>
            aServices.AddHttpClient(VeniceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => vVenice));
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Owner));

        var vWrong = await (await vClient.PostAsJsonAsync($"{ApiRoutes.ProviderSetup}/venice/connect", new ProviderConnectRequest { ApiKey = "test-only-wrong-key" }))
            .Content.ReadFromJsonAsync<ProviderConnectResponse>();
        Assert.False(vWrong!.Connected);
        Assert.Contains("Venice refused this key", vWrong.Message);
        Assert.Equal(0L, vEngine.Scalar("SELECT \"IsEnabled\" FROM \"ProviderKey\" WHERE \"ProviderName\" = 'Venice'"));

        var vRight = await (await vClient.PostAsJsonAsync($"{ApiRoutes.ProviderSetup}/venice/connect", new ProviderConnectRequest { ApiKey = "test-only-right-key" }))
            .Content.ReadFromJsonAsync<ProviderConnectResponse>();
        Assert.True(vRight!.Connected, vRight.Message);
        Assert.Equal(1L, vEngine.Scalar("SELECT \"IsEnabled\" FROM \"ProviderKey\" WHERE \"ProviderName\" = 'Venice'"));
        // The key is checked where Venice checks keys, never on its public model list (a made-up key once showed "Connected").
        Assert.NotEmpty(vVenice.To("api_keys/rate_limits"));
        // The app's own address; the user never typed it.
        Assert.Equal("https://api.venice.ai/api/v1", vEngine.Scalar("SELECT \"BaseUrl\" FROM \"ProviderKey\" WHERE \"ProviderName\" = 'Venice'"));
        // No answer ever carries the key.
        Assert.DoesNotContain("test-only-right-key", await vClient.GetStringAsync(ApiRoutes.ProviderSetup));
    }

    private static long Count(string aDatabase, string aSql)
    {
        using var vConnection = new SqliteConnection($"Data Source={aDatabase}");
        vConnection.Open();
        using var vCommand = vConnection.CreateCommand();
        vCommand.CommandText = aSql;
        return (long)vCommand.ExecuteScalar()!;
    }

    private static void CloseAll(string aFolder)
    {
        foreach (var vDatabase in Directory.EnumerateFiles(aFolder, "*.db", SearchOption.AllDirectories))
        {
            TestDatabase.Close(vDatabase);
        }
    }

    private static void TryDelete(string aFolder)
    {
        try
        {
            Directory.Delete(aFolder, recursive: true);
        }
        catch (Exception)
        {
            // A test folder left behind under tests/.artifacts is harmless.
        }
    }
}
