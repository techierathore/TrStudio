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
/// REQ-UI-159: the Local / Paid choice decides which connected models the Model list offers, and the
/// default choice is one that has a model. REQ-UI-149: Prompt Studio's label follows the model's picture flag.
/// </summary>
public class TierModelsTests
{
    private static CatalogModelResponse Row(string aId, ProviderKind aKind, GenerationTier aTier) => new()
    {
        Id = aId, DisplayName = aId, Task = GenerationTaskType.TextToVideo, ProviderKind = aKind, Tier = aTier, IsEnabled = true,
    };

    private static readonly CatalogModelResponse Local = Row("svd-local", ProviderKind.OnnxLocal, GenerationTier.Fast);
    private static readonly CatalogModelResponse Comfy = Row("comfy-wan", ProviderKind.ComfyUi, GenerationTier.Fast);
    private static readonly CatalogModelResponse Wan = Row("wan-runpod", ProviderKind.RunPod, GenerationTier.High);
    private static readonly CatalogModelResponse Venice = Row("venice-t2v", ProviderKind.Venice, GenerationTier.Premium);
    private static readonly CatalogModelResponse HeyGen = Row("heygen", ProviderKind.HeyGen, GenerationTier.Premium);

    /// <summary>REQ-UI-159: the names are exactly "Local" and "Paid", in that order, and nothing else.</summary>
    [Fact(DisplayName = "REQ-UI-159 TierNamesAreExactlyLocalAndPaid")]
    public void TierNamesAreExactlyLocalAndPaid()
    {
        Assert.Equal(new[] { "Local", "Paid" }, TierModels.Choices);
        Assert.DoesNotContain("Premium", TierModels.Choices);
        Assert.All(TierModels.Choices, aChoice => Assert.False(string.IsNullOrWhiteSpace(TierModels.Tooltip(aChoice))));
    }

    /// <summary>REQ-UI-159: Local lists only models on this Mac; Paid lists Venice, RunPod and HeyGen models together.</summary>
    [Fact(DisplayName = "REQ-UI-159 LocalListsOnlyLocalModelsAndPaidListsEveryConnectedService")]
    public void LocalListsOnlyLocalModelsAndPaidListsEveryConnectedService()
    {
        var vAll = new[] { Local, Comfy, Wan, Venice, HeyGen };

        Assert.Equal(new[] { "svd-local", "comfy-wan" }, TierModels.ForChoice(vAll, TierModels.Local).Select(aRow => aRow.Id));
        Assert.Equal(new[] { "wan-runpod", "venice-t2v", "heygen" }, TierModels.ForChoice(vAll, TierModels.Paid).Select(aRow => aRow.Id));
    }

    /// <summary>REQ-UI-159: a paid model is labelled with its service; the service name is not repeated.</summary>
    [Fact(DisplayName = "REQ-UI-159 PaidModelsAreLabelledWithTheirService")]
    public void PaidModelsAreLabelledWithTheirService()
    {
        Assert.Equal("venice-t2v (Venice)", TierModels.Label(Venice));
        Assert.Equal("heygen (HeyGen)", TierModels.Label(HeyGen));
        Assert.Equal("Wan 2.x (RunPod)", TierModels.Label(new CatalogModelResponse { Id = "w", DisplayName = "Wan 2.x (RunPod)", ProviderKind = ProviderKind.RunPod }));
    }

    /// <summary>REQ-UI-159: with only Venice connected the studio opens on Paid; a choice that has a model is kept.</summary>
    [Theory(DisplayName = "REQ-UI-159 DefaultChoiceHasAModelWhenOnlyVeniceIsConnected")]
    [InlineData("Local")]
    [InlineData("Paid")]
    public void DefaultChoiceHasAModelWhenOnlyVeniceIsConnected(string aChosen)
    {
        var vOnlyVenice = new[] { Venice };

        var vChoice = TierModels.DefaultChoice(aChosen, vOnlyVenice);

        Assert.Equal("Paid", vChoice);
        Assert.NotEmpty(TierModels.ForChoice(vOnlyVenice, vChoice));
        Assert.Equal("Local", TierModels.DefaultChoice("Local", new[] { Local, Venice }));
        Assert.Equal("Local", TierModels.DefaultChoice("Local", Array.Empty<CatalogModelResponse>()));
    }

    /// <summary>REQ-UI-159: Local with nothing running says so in the owner's plain words; each choice has its own detail.</summary>
    [Fact(DisplayName = "REQ-UI-159 LocalWithNoComfyUiSaysPlainlyWhatToDo")]
    public void LocalWithNoComfyUiSaysPlainlyWhatToDo()
    {
        Assert.Equal(
            "No ComfyUI answers on this Mac. Start ComfyUI and connect it on Hardware and Setup, or choose Paid.",
            TierModels.NothingConnected("Local"));
        Assert.Contains("Local", TierModels.NothingConnected("Paid"));
        Assert.Equal(2, TierModels.Choices.Select(TierModels.Detail).Distinct().Count());
    }

    /// <summary>REQ-UI-159: a job's stored tier reads as Local for Fast and Paid for the cloud tiers.</summary>
    [Fact(DisplayName = "REQ-UI-159 StoredTierReadsAsLocalOrPaid")]
    public void StoredTierReadsAsLocalOrPaid()
    {
        Assert.Equal("Local", TierModels.ChoiceOf(GenerationTier.Fast));
        Assert.Equal("Paid", TierModels.ChoiceOf(GenerationTier.High));
        Assert.Equal("Paid", TierModels.ChoiceOf(GenerationTier.Premium));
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

    /// <summary>REQ-UI-149 (UAT 2026-11-30): a Gemma 4 row saved text-only gets the picture flag when ticked again; no page visit needed.</summary>
    [Fact(DisplayName = "REQ-UI-149 GemmaRowSavedTextOnlyTakesPictureAfterTickAgain")]
    public async Task GemmaRowSavedTextOnlyTakesPictureAfterTickAgain()
    {
        var vVenice = new FakeVeniceHandler();
        vVenice.Json("models", """
            {"data":[
              {"id":"google-gemma-4-26b-a4b-it","type":"text","model_spec":{"name":"Google Gemma 4 26B A4B Instruct","capabilities":{"supportsVision":true}}}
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
            Id = "venice-chat-google-gemma-4-26b-a4b-it", DisplayName = "Google Gemma 4 26B A4B Instruct", Task = GenerationTaskType.TextChat,
            ProviderKind = ProviderKind.TextLlm, Tier = GenerationTier.Fast, License = "Commercial", SafetyClass = SafetyClass.SyntheticDefault,
            IsEnabled = true, IsReady = true, AddedByUser = true, Endpoint = "https://api.venice.ai/api/v1",
            ChatModel = "google-gemma-4-26b-a4b-it", VisionCapable = false,
        });

        var vSetup = vServices.GetRequiredService<TrStudio.Engine.Domain.Registry.ProviderSetupService>();
        var (vRow, vProblem) = await vSetup.AddModelAsync("venice", new TrStudio.Models.Contracts.ProviderModelAddRequest { ProviderModelId = "google-gemma-4-26b-a4b-it" });

        Assert.True(vRow is not null, vProblem);
        Assert.True(vRow!.VisionCapable);
        Assert.True((await vRegistry.GetAsync(vRow.Id))!.VisionCapable);
    }
}
