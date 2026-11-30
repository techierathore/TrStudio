using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudioUI.Navigation;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// Owner run of 28 Nov 2026, point 2.4 (REQ-UI-156): the Venice provider page took 4-5 s to open because the answer waited
/// for five calls to Venice's model list. The page now asks first for the stored answer (the saved model rows, no call to
/// Venice) and reads Venice's own list afterwards, in the background.
/// </summary>
public class ProviderPageStoredFirstTests
{
    private const string VeniceModels = "{\"data\":[{\"id\":\"only-on-venice\",\"type\":\"image\",\"model_spec\":{\"name\":\"Only On Venice\",\"constraints\":{}}}]}";

    /// <summary>Answers Venice's /models only when the gate opens, and counts the calls.</summary>
    private sealed class SlowVenice : HttpMessageHandler
    {
        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Calls;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            Interlocked.Increment(ref Calls);
            await Gate.Task.WaitAsync(aCancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(VeniceModels, Encoding.UTF8, "application/json") };
        }
    }

    /// <summary>The first answer comes from the saved rows before the slow Venice answers; the live answer then adds Venice's own list.</summary>
    [Fact(DisplayName = "REQ-UI-156 ProviderPageShowsStoredModelsBeforeSlowFetch")]
    public async Task ProviderPageShowsStoredModelsBeforeSlowFetch()
    {
        var vSlow = new SlowVenice();
        await using var vEngine = await DesktopEngine.StartAsync(
            aStartWorkers: false,
            aConfigure: aServices => aServices.AddHttpClient("Venice").ConfigurePrimaryHttpMessageHandler(() => vSlow));
        await vEngine.Host.Services.GetRequiredService<IKeyStore>().StoreAsync("Venice", "venice-placeholder-1111");
        await vEngine.Host.Services.GetRequiredService<IRegistryRepository>().UpsertAsync(new RegistryModel
        {
            Id = "venice-stored-pic",
            DisplayName = "Stored Venice picture model",
            Task = GenerationTaskType.TextToImage,
            ProviderKind = ProviderKind.Venice,
            Tier = GenerationTier.Premium,
            License = "Commercial",
            SafetyClass = SafetyClass.SyntheticDefault,
            ProviderModelId = "stored-pic",
            IsEnabled = true,
            IsReady = true,
            AddedByUser = true
        });
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Owner, "owner-1"));
        var vRoute = "/api/v1/admin/provider-setup/venice";

        // Venice is stuck (the gate is shut): the stored answer must still come back.
        var vStoredCall = vClient.GetFromJsonAsync<ProviderModelsResponse>(ProviderModelList.StoredRoute(vRoute));
        var vFinished = await Task.WhenAny(vStoredCall, Task.Delay(TimeSpan.FromSeconds(20)));
        Assert.Same(vStoredCall, vFinished);
        var vStored = (await vStoredCall)!;
        Assert.True(vStored.Provider.Connected);
        Assert.Contains(vStored.Available, aEntry => aEntry.ProviderModelId == "stored-pic" && aEntry.Added);
        Assert.DoesNotContain(vStored.Available, aEntry => aEntry.ProviderModelId == "only-on-venice");
        Assert.Equal(0, Volatile.Read(ref vSlow.Calls));

        // The live read waits for Venice; once Venice answers, its own list is added.
        var vLiveCall = vClient.GetFromJsonAsync<ProviderModelsResponse>(vRoute);
        await Task.Delay(300);
        Assert.False(vLiveCall.IsCompleted);
        vSlow.Gate.SetResult();
        var vLive = (await vLiveCall)!;
        Assert.Contains(vLive.Available, aEntry => aEntry.ProviderModelId == "only-on-venice");
        Assert.Contains(vLive.Available, aEntry => aEntry.ProviderModelId == "stored-pic");
    }

    /// <summary>A stored reload keeps a model that only Venice's own list had, unticked, so the list does not jump.</summary>
    [Fact(DisplayName = "REQ-UI-156 StoredReloadKeepsLiveOnlyModels")]
    public void StoredReloadKeepsLiveOnlyModels()
    {
        var vShown = new ProviderModelsResponse
        {
            Provider = new ProviderSummary { Key = "venice" },
            Available = { new ProviderModelEntry { ProviderModelId = "live-only", Name = "Live only", Makes = "Pictures", Added = true, RegistryId = "r1" } }
        };
        var vStored = new ProviderModelsResponse
        {
            Provider = new ProviderSummary { Key = "venice" },
            Available = { new ProviderModelEntry { ProviderModelId = "stored", Name = "Stored", Makes = "Pictures", Added = true, RegistryId = "r2" } }
        };

        var vMerged = ProviderModelList.MergeStored(vShown, vStored);

        Assert.Equal(2, vMerged.Available.Count);
        Assert.True(vMerged.Available.Single(aEntry => aEntry.ProviderModelId == "stored").Added);
        var vKept = vMerged.Available.Single(aEntry => aEntry.ProviderModelId == "live-only");
        Assert.False(vKept.Added);
        Assert.Null(vKept.RegistryId);
        Assert.Same(vStored, ProviderModelList.MergeStored(new ProviderModelsResponse { Provider = new ProviderSummary { Key = "fal" } }, vStored));
    }
}
