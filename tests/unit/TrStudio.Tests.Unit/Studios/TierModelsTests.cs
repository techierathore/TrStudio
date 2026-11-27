using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Venice;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudioUI.Navigation;

namespace TrStudio.Tests.Unit.Studios;

/// <summary>
/// REQ-UI-143: the quality tier decides which connected models the Model list offers, and the
/// default tier is one that has a model. REQ-UI-149: Prompt Studio's label follows the model's picture flag.
/// </summary>
public class TierModelsTests
{
    private static CatalogModelResponse Row(string aId, ProviderKind aKind, GenerationTier aTier) => new()
    {
        Id = aId, DisplayName = aId, Task = GenerationTaskType.TextToVideo, ProviderKind = aKind, Tier = aTier, IsEnabled = true,
    };

    private static readonly CatalogModelResponse Local = Row("svd-local", ProviderKind.OnnxLocal, GenerationTier.Fast);
    private static readonly CatalogModelResponse Wan = Row("wan-runpod", ProviderKind.RunPod, GenerationTier.High);
    private static readonly CatalogModelResponse Venice = Row("venice-t2v", ProviderKind.Venice, GenerationTier.Premium);
    private static readonly CatalogModelResponse HeyGen = Row("heygen", ProviderKind.HeyGen, GenerationTier.Premium);

    /// <summary>REQ-UI-143: the Model list offers only the chosen tier's models; Venice rows sit under High.</summary>
    [Fact(DisplayName = "REQ-UI-143 ModelListOffersOnlyTheChosenTiersModels")]
    public void ModelListOffersOnlyTheChosenTiersModels()
    {
        var vAll = new[] { Local, Wan, Venice, HeyGen };

        Assert.Equal(new[] { "svd-local" }, TierModels.ForTier(vAll, GenerationTier.Fast).Select(aRow => aRow.Id));
        Assert.Equal(new[] { "wan-runpod", "venice-t2v" }, TierModels.ForTier(vAll, GenerationTier.High).Select(aRow => aRow.Id));
        Assert.Equal(new[] { "heygen" }, TierModels.ForTier(vAll, GenerationTier.Premium).Select(aRow => aRow.Id));
    }

    /// <summary>REQ-UI-143: with only Venice connected the studio opens on a tier that has a model.</summary>
    [Theory(DisplayName = "REQ-UI-143 DefaultTierHasAModelWhenOnlyVeniceIsConnected")]
    [InlineData(GenerationTier.Fast)]
    [InlineData(GenerationTier.High)]
    [InlineData(GenerationTier.Premium)]
    public void DefaultTierHasAModelWhenOnlyVeniceIsConnected(GenerationTier aChosen)
    {
        var vOnlyVenice = new[] { Venice };

        var vTier = TierModels.DefaultTier(aChosen, vOnlyVenice);

        Assert.Equal(GenerationTier.High, vTier);
        Assert.NotEmpty(TierModels.ForTier(vOnlyVenice, vTier));
    }

    /// <summary>REQ-UI-143: a tier that has a model is kept; with no model at all the choice stays.</summary>
    [Fact(DisplayName = "REQ-UI-143 ChosenTierIsKeptWhenItHasAModel")]
    public void ChosenTierIsKeptWhenItHasAModel()
    {
        Assert.Equal(GenerationTier.Fast, TierModels.DefaultTier(GenerationTier.Fast, new[] { Local, Venice }));
        Assert.Equal(GenerationTier.Premium, TierModels.DefaultTier(GenerationTier.Premium, Array.Empty<CatalogModelResponse>()));
    }

    /// <summary>REQ-UI-143: each tier has its own one-line detail and a short tooltip.</summary>
    [Fact(DisplayName = "REQ-UI-143 EachTierHasItsOwnDetail")]
    public void EachTierHasItsOwnDetail()
    {
        var vDetails = TierModels.Tiers.Select(TierModels.Detail).Distinct().ToList();

        Assert.Equal(3, vDetails.Count);
        Assert.All(TierModels.Tiers, aTier => Assert.False(string.IsNullOrWhiteSpace(TierModels.Tooltip(aTier))));
    }

    /// <summary>REQ-UI-149: the label says whether the chosen model takes a picture.</summary>
    [Fact(DisplayName = "REQ-UI-149 LabelFollowsTheModelsPictureFlag")]
    public void LabelFollowsTheModelsPictureFlag()
    {
        Assert.Equal("Takes a picture", StudioPresets.VisionLabel(true));
        Assert.Equal("Text only", StudioPresets.VisionLabel(false));
    }

    /// <summary>REQ-UI-149: Venice's own list says which text models take a picture (supportsVision).</summary>
    [Fact(DisplayName = "REQ-UI-149 VeniceListReadsSupportsVision")]
    public void VeniceListReadsSupportsVision()
    {
        const string Json = """
            {"data":[
              {"id":"mistral-31-24b","type":"text","model_spec":{"name":"Venice Medium","capabilities":{"supportsVision":true}}},
              {"id":"llama-3.3-70b","type":"text","model_spec":{"name":"Llama 3.3 70B","capabilities":{"supportsVision":false}}},
              {"id":"plain","type":"text","model_spec":{"name":"No capabilities"}}
            ]}
            """;

        var vList = VeniceModelInfo.ParseList(Json);

        Assert.True(vList.Single(aRow => aRow.Id == "mistral-31-24b").SupportsVision);
        Assert.False(vList.Single(aRow => aRow.Id == "llama-3.3-70b").SupportsVision);
        Assert.False(vList.Single(aRow => aRow.Id == "plain").SupportsVision);
    }

    /// <summary>REQ-UI-149: an existing Venice text row gets its picture flag from the free /models list; nothing else on it changes.</summary>
    [Fact(DisplayName = "REQ-UI-149 ExistingVeniceTextRowGetsPictureFlagAfterFetch")]
    public async Task ExistingVeniceTextRowGetsPictureFlagAfterFetch()
    {
        var vVenice = new FakeVeniceHandler();
        vVenice.Json("models", """
            {"data":[
              {"id":"mistral-31-24b","type":"text","model_spec":{"name":"Venice Medium","capabilities":{"supportsVision":true}}},
              {"id":"llama-3.3-70b","type":"text","model_spec":{"name":"Llama","capabilities":{"supportsVision":false}}}
            ]}
            """).Json("rate_limits", "{\"data\":{}}");
        await using var vEngine = await DesktopEngine.StartAsync(aConfigure: aServices =>
            aServices.AddHttpClient(VeniceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => vVenice));
        var vServices = vEngine.Host.Services;
        await vServices.GetRequiredService<IKeyStore>().StoreAsync("Venice", VeniceTestKit.StoredKey);
        var vKeys = vServices.GetRequiredService<IProviderKeyRepository>();
        await vKeys.SetBaseUrlAsync("Venice", VeniceTestKit.StoredBaseUrl);
        await vKeys.SetEnabledAsync("Venice", true);
        var vRegistry = vServices.GetRequiredService<IRegistryRepository>();
        await vRegistry.UpsertAsync(new TrStudio.Models.Entities.RegistryModel
        {
            Id = "venice-chat-mistral-31-24b", DisplayName = "My Medium", Task = GenerationTaskType.TextChat, ProviderKind = ProviderKind.TextLlm,
            Tier = GenerationTier.Fast, License = "Commercial", SafetyClass = SafetyClass.SyntheticDefault, IsEnabled = true, IsReady = true,
            AddedByUser = true, Endpoint = "https://api.venice.ai/api/v1", ChatModel = "mistral-31-24b", VisionCapable = false,
        });

        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Owner, "1"));
        var vResponse = await vClient.GetAsync(TrStudio.Models.ApiRoutes.ProviderSetup + "/venice");
        Assert.True(vResponse.IsSuccessStatusCode, await vResponse.Content.ReadAsStringAsync());

        var vRow = await vRegistry.GetAsync("venice-chat-mistral-31-24b");
        Assert.True(vRow!.VisionCapable);
        Assert.Equal("My Medium", vRow.DisplayName);
        Assert.True(vRow.AddedByUser);
        Assert.True(vRow.IsEnabled);
        Assert.Equal("mistral-31-24b", vRow.ChatModel);
    }
}
