using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// Owner run of 23 Nov 2026, end of the run on the real Mac app: after Venice was disconnected, the Venice key
/// was still stored in the library, under the text model's own row. Connect copies the provider's key to each of
/// its text models (a text model answers with its provider's key, REQ-RAG-005) and untick removed a model's copy,
/// but Disconnect deleted only the provider's own row. Disconnect must remove every copy (REQ-FN-116, BRD-208).
/// </summary>
public class ProviderDisconnectTests
{
    private const string VeniceAddress = "https://api.venice.ai/api/v1";

    private static RegistryModel TextRow(string aId, string aEndpoint) => new()
    {
        Id = aId,
        DisplayName = aId,
        Task = GenerationTaskType.TextChat,
        ProviderKind = ProviderKind.TextLlm,
        Tier = GenerationTier.Fast,
        License = "Commercial",
        SafetyClass = SafetyClass.SyntheticDefault,
        IsEnabled = true,
        IsReady = true,
        Endpoint = aEndpoint,
        ChatModel = "model"
    };

    [Fact(DisplayName = "REQ-FN-116 Disconnect removes the provider's key from its text models too, and nothing else")]
    public async Task DisconnectRemovesCopiedKeys()
    {
        await using var vEngine = await DesktopEngine.StartAsync(aStartWorkers: false);
        var vKeys = vEngine.Host.Services.GetRequiredService<IKeyStore>();
        var vRegistry = vEngine.Host.Services.GetRequiredService<IRegistryRepository>();
        var vSetup = vEngine.Host.Services.GetRequiredService<ProviderSetupService>();

        await vRegistry.UpsertAsync(TextRow("venice-chat-test-model", VeniceAddress));
        await vRegistry.UpsertAsync(TextRow("custom-other-chat", "https://llm.example.test/v1"));
        await vKeys.StoreAsync("Venice", "venice-placeholder-1111");
        await vKeys.StoreAsync("venice-chat-test-model", "venice-placeholder-1111");
        await vKeys.StoreAsync("custom-other-chat", "other-placeholder-2222");

        Assert.True(await vSetup.DisconnectAsync("venice"));

        Assert.Null(await vKeys.RetrieveAsync("Venice"));
        Assert.Null(await vKeys.RetrieveAsync("venice-chat-test-model"));
        Assert.Equal(0L, Convert.ToInt64(vEngine.Scalar("SELECT COUNT(*) FROM \"ProviderKey\" WHERE \"ProviderName\" IN ('Venice', 'venice-chat-test-model')")));
        Assert.Equal("other-placeholder-2222", await vKeys.RetrieveAsync("custom-other-chat"));
    }
}
