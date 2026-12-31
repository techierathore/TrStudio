using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Contracts;
using TrStudioDb;

namespace TrStudio.Tests.Unit.ComfyServers;

/// <summary>REQ-UI-192, REQ-FN-165: the ComfyUI servers list keeps servers, one default, and the helper key sealed.</summary>
public class ComfyServerStoreTests
{
    private sealed class FixedKey : TrStudio.Engine.Infrastructure.Security.IKeyProtector
    {
        public string Description => "test";

        public byte[] GetOrCreateDataKey() => Enumerable.Range(1, 32).Select(aN => (byte)aN).ToArray();
    }

    private static (ComfyServerStore Store, string Path, AppSettingStore Settings) Build()
    {
        var vPath = Path.Combine(TestTemp.Root, "trstudio-unit-" + Guid.NewGuid().ToString("N"), "TrStudio.db");
        SqliteDatabaseMigrator.MigrateDatabase(vPath);
        var vConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [LocalStoreOptions.DatabasePathKey] = vPath }).Build();
        var vFactory = new DbConnectionFactory(vConfiguration);
        var vSettings = new AppSettingStore(vFactory);
        return (new ComfyServerStore(vFactory, new FixedKey(), vSettings), vPath, vSettings);
    }

    [Fact(DisplayName = "REQ-UI-192 FirstServerIsDefault_AndAnotherCanBeMadeDefault")]
    public async Task REQ_UI_192_FirstServerIsDefault_AndAnotherCanBeMadeDefault()
    {
        var (vStore, _, _) = Build();
        var vA = await vStore.SaveAsync(new ComfyServerSaveRequest { Name = "Mini", Address = "http://mini.test:8188/" });
        var vB = await vStore.SaveAsync(new ComfyServerSaveRequest { Name = "Book", Address = "http://book.test:8188" });
        Assert.True(vA.Saved && vB.Saved);
        var vList = await vStore.ListAsync();
        Assert.True(vList.Single(aS => aS.Name == "Mini").IsDefault);
        Assert.Equal("http://mini.test:8188", vList.Single(aS => aS.Name == "Mini").Address);
        Assert.True(await vStore.MakeDefaultAsync(vB.Server!.ServerId));
        Assert.Equal("Book", (await vStore.ResolveAsync(null))!.Name);
        Assert.Contains("default", await vStore.RemoveAsync(vB.Server.ServerId), StringComparison.OrdinalIgnoreCase);
    }

    [Fact(DisplayName = "REQ-UI-192 Save_RefusesDuplicateNameAndBadAddress")]
    public async Task REQ_UI_192_Save_RefusesDuplicateNameAndBadAddress()
    {
        var (vStore, _, _) = Build();
        await vStore.SaveAsync(new ComfyServerSaveRequest { Name = "Mini", Address = "http://mini.test:8188" });
        Assert.False((await vStore.SaveAsync(new ComfyServerSaveRequest { Name = "mini", Address = "http://other.test:8188" })).Saved);
        Assert.False((await vStore.SaveAsync(new ComfyServerSaveRequest { Name = "X", Address = "not an address" })).Saved);
    }

    [Fact(DisplayName = "REQ-UI-192 HelperKey_IsKeptSealed_AndHelperResolves")]
    public async Task REQ_UI_192_HelperKey_IsKeptSealed_AndHelperResolves()
    {
        var (vStore, vPath, _) = Build();
        var vSaved = await vStore.SaveAsync(new ComfyServerSaveRequest { Name = "Mini", Address = "http://mini.test:8188", HelperAddress = "http://mini.test:8765", HelperKey = "s3cret-key" });
        Assert.True(vSaved.Saved);
        Assert.True(vSaved.Server!.HasHelper);
        using var vConnection = new SqliteConnection($"Data Source={vPath}");
        var vStored = vConnection.ExecuteScalar<string>("SELECT \"HelperKeyEnc\" FROM \"ComfyServer\"");
        Assert.DoesNotContain("s3cret-key", vStored);
        var vContext = await vStore.ResolveAsync(vSaved.Server.ServerId);
        Assert.Equal("s3cret-key", vContext!.HelperKey);
        Assert.True(vContext.HasHelper);
    }

    [Fact(DisplayName = "REQ-UI-192 ListRead_GivesNoKeyBack")]
    public async Task REQ_UI_192_ListRead_GivesNoKeyBack()
    {
        var (vStore, _, _) = Build();
        await vStore.SaveAsync(new ComfyServerSaveRequest { Name = "Mini", Address = "http://mini.test:8188", HelperAddress = "http://mini.test:8765", HelperKey = "abc" });
        var vJson = System.Text.Json.JsonSerializer.Serialize(await vStore.ListAsync());
        Assert.DoesNotContain("abc", vJson);
    }

    [Fact(DisplayName = "REQ-FN-165 ParamsNameTheServer")]
    public async Task REQ_FN_165_ParamsNameTheServer()
    {
        var vContext = new ComfyServerContext(Guid.NewGuid(), "Mini", "http://mini.test:8188", string.Empty, string.Empty);
        var vParams = ComfyServerParams.With("{\"prompt\":\"a\"}", vContext);
        Assert.Equal("Mini", ComfyServerParams.ReadName(vParams));
        using (ComfyServerScope.Enter(vContext))
        {
            Assert.Equal("http://mini.test:8188", new ComfyUiOptions().BaseUrl);
        }

        Assert.Null(ComfyServerScope.Current);
    }
}
