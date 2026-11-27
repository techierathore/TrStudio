using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Sequences;
using TrStudioUI.Navigation;
using TrStudioUI.Pages.Avatar;

namespace TrStudio.Tests.Unit.Avatar;

/// <summary>Avatar studio's tier switch and model list (REQ-UI-143) and the preview shape (REQ-UI-144).</summary>
public class AvatarTierModelTests
{
    private static CatalogModelResponse Row(string aId, GenerationTaskType aTask, ProviderKind aKind, GenerationTier aTier, bool aEnabled = true)
        => new() { Id = aId, DisplayName = aId, Task = aTask, ProviderKind = aKind, Tier = aTier, IsEnabled = aEnabled };

    private static readonly CatalogModelResponse[] Connected =
    {
        Row("musetalk-fast", GenerationTaskType.LipSync, ProviderKind.ComfyUi, GenerationTier.Fast),
        Row("avatar-runpod-high", GenerationTaskType.LipSync, ProviderKind.RunPod, GenerationTier.High),
        Row("heygen-premium", GenerationTaskType.LipSync, ProviderKind.HeyGen, GenerationTier.Premium),
        Row("venice-wan3-i2v", GenerationTaskType.ImageToVideo, ProviderKind.Venice, GenerationTier.Premium),
        Row("venice-wan3-r2v", GenerationTaskType.TextToVideo, ProviderKind.Venice, GenerationTier.Premium),
        Row("venice-picture", GenerationTaskType.TextToImage, ProviderKind.Venice, GenerationTier.Premium),
        Row("off-model", GenerationTaskType.LipSync, ProviderKind.ComfyUi, GenerationTier.Fast, aEnabled: false),
    };

    /// <summary>REQ-UI-143: a tier change changes the list; each list holds that tier's models only.</summary>
    [Fact(DisplayName = "REQ-UI-143 TierChangeChangesTheModelList")]
    public void TierChangeChangesTheModelList()
    {
        Assert.Equal(new[] { "musetalk-fast" }, AvatarModelFilter.ModelsFor(Connected, GenerationTier.Fast).Select(aModel => aModel.Id));
        Assert.Equal(new[] { "avatar-runpod-high", "venice-wan3-i2v", "venice-wan3-r2v" }, AvatarModelFilter.ModelsFor(Connected, GenerationTier.High).Select(aModel => aModel.Id));
        Assert.Equal(new[] { "heygen-premium" }, AvatarModelFilter.ModelsFor(Connected, GenerationTier.Premium).Select(aModel => aModel.Id));
    }

    /// <summary>REQ-UI-143: the owner's connected Venice video models are listed; a picture model and a switched-off row are not.</summary>
    [Fact(DisplayName = "REQ-UI-143 VeniceVideoModelsAreListedAndOnlyConnectedOnes")]
    public void VeniceVideoModelsAreListedAndOnlyConnectedOnes()
    {
        var vAll = TierModels.Tiers.SelectMany(aTier => AvatarModelFilter.ModelsFor(Connected, aTier)).Select(aModel => aModel.Id).ToList();

        Assert.Contains("venice-wan3-i2v", vAll);
        Assert.Contains("venice-wan3-r2v", vAll);
        Assert.DoesNotContain("venice-picture", vAll);
        Assert.DoesNotContain("off-model", vAll);
        // Nothing connected for a tier: the list is empty, never made up.
        Assert.Empty(AvatarModelFilter.ModelsFor(Connected.Where(aModel => aModel.ProviderKind == ProviderKind.Venice), GenerationTier.Fast));
        Assert.Empty(AvatarModelFilter.ModelsFor(Array.Empty<CatalogModelResponse>(), GenerationTier.Premium));
    }

    /// <summary>REQ-UI-143: each tier has its own one-line detail.</summary>
    [Fact(DisplayName = "REQ-UI-143 EachTierHasItsOwnOneLineDetail")]
    public void EachTierHasItsOwnOneLineDetail()
    {
        var vDetails = TierModels.Tiers.Select(TierModels.Detail).ToList();

        Assert.Equal(3, vDetails.Distinct().Count());
        Assert.All(vDetails, aDetail => Assert.DoesNotContain('\n', aDetail));
    }

    /// <summary>REQ-UI-144: the preview is landscape for 16:9 and portrait for 9:16.</summary>
    [Fact(DisplayName = "REQ-UI-144 PreviewFollowsTheAspectChoice")]
    public void PreviewFollowsTheAspectChoice()
    {
        Assert.Equal("is-landscape", AvatarModelFilter.PreviewClass("16:9"));
        Assert.Equal("is-portrait", AvatarModelFilter.PreviewClass("9:16"));
        Assert.Equal("is-square", AvatarModelFilter.PreviewClass("1:1"));
    }

    /// <summary>REQ-UI-143: listing the models asks Venice for nothing; the price is asked only when the quote route is called, and it is Venice's own.</summary>
    [Fact(DisplayName = "REQ-UI-143 PriceIsAskedOnlyWhenTheButtonCallsTheQuote")]
    public async Task PriceIsAskedOnlyWhenTheButtonCallsTheQuote()
    {
        var vVenice = SequenceKit.HappyVenice(0.27m);
        await using var vKit = await SequenceKit.StartAsync(vVenice);
        await vKit.Engine.Host.Services.GetRequiredService<IRegistryRepository>().UpsertAsync(new RegistryModel
        {
            Id = "venice-test-i2v",
            DisplayName = "Venice test video",
            Task = GenerationTaskType.ImageToVideo,
            ProviderKind = ProviderKind.Venice,
            Tier = GenerationTier.Premium,
            ProviderModelId = "test-i2v",
            IsEnabled = true,
            IsReady = true,
            AddedByUser = true,
            License = "Commercial API",
            SafetyClass = SafetyClass.SyntheticDefault,
            Params = new List<ModelParamSpec> { new() { Key = "prompt", Type = "text", Required = true } }
        });

        var vModels = await vKit.Client.GetFromJsonAsync<List<CatalogModelResponse>>("/api/v1/models");
        var vListed = AvatarModelFilter.ModelsFor(vModels!, GenerationTier.High);
        Assert.Contains(vListed, aModel => aModel.Id == "venice-test-i2v");
        Assert.Empty(vVenice.Requests);

        var vQuote = await vKit.PostAsync("/api/v1/avatar/quote", new { modelId = "venice-test-i2v", duration = "2s", resolution = "480p" });

        Assert.Equal(0.27m, vQuote.GetProperty("priceUsd").GetDecimal());
        Assert.Single(vVenice.To("video/quote"));
        Assert.Empty(vVenice.To("video/queue"));
        Assert.Equal(0L, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"GenerationJob\""));
    }
}
