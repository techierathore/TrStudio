using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.Registry;

/// <summary>
/// Registry and providers (owner points 3.1 and 3.2, 22 Nov 2026): a provider is off until its key is saved
/// (REQ-FN-118), the one-time migration switches off keyless rows and nothing else (REQ-FN-119), test rows
/// never show (REQ-UI-115) and a model whose provider is not connected is not listed or run (REQ-UI-116).
/// </summary>
public class ProviderConnectionTests
{
    private static RegistryModel Model(string aId, ProviderKind aKind, bool aReady = true) => new()
    {
        Id = aId,
        DisplayName = aId,
        Task = GenerationTaskType.TextToImage,
        ProviderKind = aKind,
        IsEnabled = true,
        IsReady = aReady
    };

    [Fact(DisplayName = "REQ-FN-118 EnablingWithoutAKeyIsRefused")]
    public async Task EnablingWithoutAKeyIsRefused()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false);
        var vKeys = vEngine.Host.Services.GetRequiredService<IProviderKeyRepository>();
        await vKeys.UpsertAsync("HeyGen", string.Empty, false); // a row an older build left with no key
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Owner));

        Assert.False(await vKeys.SetEnabledAsync("HeyGen", true));
        var vEnable = await vClient.PostAsync("/api/v1/admin/providers/keys/HeyGen/enable", null);
        Assert.Equal(HttpStatusCode.Conflict, vEnable.StatusCode);
        var vSave = await vClient.PutAsJsonAsync("/api/v1/admin/providers/keys",
            new ProviderKeyUpsertRequest { ProviderName = "HeyGen", IsEnabled = true });
        Assert.Equal(HttpStatusCode.Conflict, vSave.StatusCode);
        Assert.False((await vKeys.GetInfoAsync("HeyGen"))!.IsEnabled);

        // Switching off is always allowed, and with a key saved switching on works.
        Assert.True(await vKeys.SetEnabledAsync("HeyGen", false));
        var vKeyed = await vClient.PutAsJsonAsync("/api/v1/admin/providers/keys",
            new ProviderKeyUpsertRequest { ProviderName = "HeyGen", ApiKey = "test-only-not-a-key", IsEnabled = false });
        Assert.True(vKeyed.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.OK, (await vClient.PostAsync("/api/v1/admin/providers/keys/HeyGen/enable", null)).StatusCode);
        Assert.True((await vKeys.GetInfoAsync("HeyGen"))!.IsEnabled);
    }

    [Fact(DisplayName = "REQ-FN-119 MigrationSwitchesOffKeylessRowsAndNothingElse")]
    public void MigrationSwitchesOffKeylessRowsAndNothingElse()
    {
        var vPath = Path.Combine(DesktopEngine.NewFolder(), "TrStudio.db");
        TrStudioDb.SqliteDatabaseMigrator.MigrateDatabase(vPath);
        using var vConnection = new SqliteConnection($"Data Source={vPath}");
        vConnection.Open();
        Exec(vConnection, "DELETE FROM \"ProviderKey\"");
        Exec(vConnection, "INSERT INTO \"ProviderKey\" (\"ProviderName\", \"EncryptedKey\", \"IsEnabled\", \"BaseUrl\", \"Account\") VALUES ('HeyGen', '', 1, 'https://a.test', 'acc')");
        Exec(vConnection, "INSERT INTO \"ProviderKey\" (\"ProviderName\", \"EncryptedKey\", \"IsEnabled\") VALUES ('RunPod', '', 1)");
        Exec(vConnection, "INSERT INTO \"ProviderKey\" (\"ProviderName\", \"EncryptedKey\", \"IsEnabled\") VALUES ('Venice', 'AAAA', 1)");
        Exec(vConnection, "INSERT INTO \"ProviderKey\" (\"ProviderName\", \"EncryptedKey\", \"IsEnabled\") VALUES ('ClosedApi', 'BBBB', 0)");
        var vModelsBefore = Dump(vConnection, "SELECT * FROM \"RegistryModel\" ORDER BY 1");
        var vSettingsBefore = Dump(vConnection, "SELECT * FROM \"AppSetting\" ORDER BY 1");
        var vKeyedBefore = Dump(vConnection, "SELECT * FROM \"ProviderKey\" WHERE \"EncryptedKey\" <> '' ORDER BY 1");

        var vScript = ReadScript();
        Exec(vConnection, vScript);
        Exec(vConnection, vScript); // running it again changes nothing more

        Assert.Equal(0L, Scalar(vConnection, "SELECT \"IsEnabled\" FROM \"ProviderKey\" WHERE \"ProviderName\" = 'HeyGen'"));
        Assert.Equal(0L, Scalar(vConnection, "SELECT \"IsEnabled\" FROM \"ProviderKey\" WHERE \"ProviderName\" = 'RunPod'"));
        Assert.Equal(1L, Scalar(vConnection, "SELECT \"IsEnabled\" FROM \"ProviderKey\" WHERE \"ProviderName\" = 'Venice'"));
        Assert.Equal(0L, Scalar(vConnection, "SELECT \"IsEnabled\" FROM \"ProviderKey\" WHERE \"ProviderName\" = 'ClosedApi'"));
        Assert.Equal(4L, Scalar(vConnection, "SELECT COUNT(*) FROM \"ProviderKey\""));
        // Keyed rows are untouched in every column; the keyless row keeps its address and account.
        Assert.Equal(vKeyedBefore, Dump(vConnection, "SELECT * FROM \"ProviderKey\" WHERE \"EncryptedKey\" <> '' ORDER BY 1"));
        Assert.Equal("https://a.test|acc", Scalar(vConnection, "SELECT \"BaseUrl\" || '|' || \"Account\" FROM \"ProviderKey\" WHERE \"ProviderName\" = 'HeyGen'"));
        Assert.Equal(vModelsBefore, Dump(vConnection, "SELECT * FROM \"RegistryModel\" ORDER BY 1"));
        Assert.Equal(vSettingsBefore, Dump(vConnection, "SELECT * FROM \"AppSetting\" ORDER BY 1"));
    }

    [Fact(DisplayName = "REQ-UI-115 TestRowsAreNotListedInTheShippedApp")]
    public async Task TestRowsAreNotListedInTheShippedApp()
    {
        var vRegistry = Substitute.For<IRegistryRepository>();
        var vKeys = Substitute.For<IProviderKeyRepository>();
        vKeys.ListAsync(Arg.Any<CancellationToken>()).Returns(new List<ProviderKeyInfo>());
        var vModels = new List<RegistryModel>
        {
            Model("stub-echo", ProviderKind.StubEcho),
            Model("stub-voice", ProviderKind.Voice),
            Model("flux", ProviderKind.OnnxLocal)
        };
        vRegistry.ListAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(vModels);
        vRegistry.GetAsync("stub-echo", Arg.Any<CancellationToken>()).Returns(vModels[0]);

        var vShipped = new ModelCatalogService(vRegistry, vKeys, new FixedConnections(false, vKeys));
        Assert.Equal(new[] { "flux" }, (await vShipped.ListVisibleAsync()).Select(aModel => aModel.Id));
        Assert.Equal(new[] { "flux" }, (await vShipped.ListForAdminAsync()).Select(aModel => aModel.Id));
        Assert.Null(await vShipped.GetVisibleAsync("stub-echo"));

        var vTest = new ModelCatalogService(vRegistry, vKeys, new FixedConnections(true, vKeys));
        Assert.Equal(3, (await vTest.ListForAdminAsync()).Count);
    }

    [Fact(DisplayName = "REQ-UI-116 NotConnectedModelIsMarkedAndNotListed")]
    public async Task NotConnectedModelIsMarkedAndNotListed()
    {
        var vRegistry = Substitute.For<IRegistryRepository>();
        var vKeys = Substitute.For<IProviderKeyRepository>();
        vKeys.ListAsync(Arg.Any<CancellationToken>()).Returns(new List<ProviderKeyInfo>
        {
            new() { ProviderName = "Venice", HasKey = true, IsEnabled = true },
            new() { ProviderName = "HeyGen", HasKey = true, IsEnabled = false },
            new() { ProviderName = "RunPod", HasKey = false, IsEnabled = true }
        });
        var vModels = new List<RegistryModel>
        {
            Model("venice-img", ProviderKind.Venice),
            Model("heygen-av", ProviderKind.HeyGen),
            Model("runpod-vid", ProviderKind.RunPod),
            Model("fal-vid", ProviderKind.ClosedApi),
            Model("local-ready", ProviderKind.OnnxLocal, true),
            Model("local-missing", ProviderKind.OnnxLocal, false)
        };
        vRegistry.ListAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(vModels);
        vRegistry.GetAsync("heygen-av", Arg.Any<CancellationToken>()).Returns(vModels[1]);

        var vService = new ModelCatalogService(vRegistry, vKeys, new FixedConnections(false, vKeys));

        var vAdmin = await vService.ListForAdminAsync();
        Assert.Equal(6, vAdmin.Count);
        Assert.All(vAdmin.Where(aModel => aModel.Id is "venice-img" or "local-ready"), aModel => Assert.True(aModel.IsConnected));
        var vOff = vAdmin.Single(aModel => aModel.Id == "heygen-av");
        Assert.False(vOff.IsConnected);
        Assert.Contains("provider not connected", vOff.NotConnectedReason, StringComparison.Ordinal);
        Assert.Contains("no RunPod key", vAdmin.Single(aModel => aModel.Id == "runpod-vid").NotConnectedReason, StringComparison.Ordinal);
        Assert.Contains("no fal.ai key", vAdmin.Single(aModel => aModel.Id == "fal-vid").NotConnectedReason, StringComparison.Ordinal);

        Assert.Equal(new[] { "venice-img", "local-ready" }, (await vService.ListVisibleAsync()).Select(aModel => aModel.Id));
        Assert.Null(await vService.GetVisibleAsync("heygen-av"));
    }

    [Fact(DisplayName = "REQ-UI-116 SubmitRefusesAModelWhoseProviderIsNotConnected")]
    public async Task SubmitRefusesAModelWhoseProviderIsNotConnected()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false, aRealConnectionCheck: true);
        var vServices = vEngine.Host.Services;
        await vServices.GetRequiredService<IRegistryRepository>().UpsertAsync(Model("venice-no-key", ProviderKind.Venice));

        var vError = await Assert.ThrowsAsync<KeyNotFoundException>(() => vServices.GetRequiredService<IJobOrchestrator>()
            .SubmitAsync(new JobSubmitRequest { ModelId = "venice-no-key", Task = GenerationTaskType.TextToImage, ParamsJson = "{}" }, "user-a"));
        Assert.Contains("provider not connected", vError.Message, StringComparison.Ordinal);
    }

    private sealed class FixedConnections : IProviderConnectionService
    {
        private readonly bool objShow;
        private readonly IProviderKeyRepository objKeys;

        public FixedConnections(bool aShow, IProviderKeyRepository aKeys)
        {
            objShow = aShow;
            objKeys = aKeys;
        }

        public async Task<ProviderConnectionSnapshot> SnapshotAsync(CancellationToken aCancellationToken = default)
            => new(await objKeys.ListAsync(aCancellationToken), objShow);
    }

    private static void Exec(SqliteConnection aConnection, string aSql)
    {
        using var vCommand = aConnection.CreateCommand();
        vCommand.CommandText = aSql;
        vCommand.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection aConnection, string aSql)
    {
        using var vCommand = aConnection.CreateCommand();
        vCommand.CommandText = aSql;
        return vCommand.ExecuteScalar();
    }

    private static string Dump(SqliteConnection aConnection, string aSql)
    {
        using var vCommand = aConnection.CreateCommand();
        vCommand.CommandText = aSql;
        using var vReader = vCommand.ExecuteReader();
        var vRows = new List<string>();
        while (vReader.Read())
        {
            vRows.Add(string.Join("|", Enumerable.Range(0, vReader.FieldCount).Select(aIndex => Convert.ToString(vReader.GetValue(aIndex)))));
        }

        return string.Join("\n", vRows);
    }

    private static string ReadScript()
    {
        var vAssembly = typeof(TrStudioDb.SqliteDatabaseMigrator).Assembly;
        var vName = vAssembly.GetManifestResourceNames().Single(aName => aName.EndsWith("1740_ProviderOffWithoutKey.sql", StringComparison.Ordinal));
        using var vReader = new StreamReader(vAssembly.GetManifestResourceStream(vName)!);
        return vReader.ReadToEnd();
    }
}
