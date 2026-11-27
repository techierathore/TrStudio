using System.Text.Json;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Providers;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Avatar;

/// <summary>
/// The price of one Avatar studio render for the chosen model, asked only when the creator presses
/// "Show price" (REQ-UI-143). A Venice model is priced by Venice's own quote or list price; any other
/// model by the registry's cost block. Nothing is queued or sent to make a picture or clip.
/// </summary>
public sealed class AvatarPriceService
{
    private readonly IModelCatalogService objCatalog;
    private readonly IEnumerable<IGenerationProvider> objProviders;
    private readonly ICostEstimator objEstimator;

    /// <summary>Initialises the service.</summary>
    /// <param name="aCatalog">The models a creator can pick.</param>
    /// <param name="aProviders">The generation providers (the Venice one states the price).</param>
    /// <param name="aEstimator">The registry cost estimator for non-Venice rows.</param>
    public AvatarPriceService(IModelCatalogService aCatalog, IEnumerable<IGenerationProvider> aProviders, ICostEstimator aEstimator)
    {
        objCatalog = aCatalog;
        objProviders = aProviders;
        objEstimator = aEstimator;
    }

    /// <summary>Prices one render.</summary>
    /// <param name="aModelId">The chosen model.</param>
    /// <param name="aDuration">Clip length for a Venice video model (for example "5s"), or null for the model's own default.</param>
    /// <param name="aResolution">Resolution for a Venice video model, or null.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The price in US dollars.</returns>
    /// <exception cref="KeyNotFoundException">The model is not connected.</exception>
    public async Task<decimal> QuoteAsync(string aModelId, string? aDuration, string? aResolution, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vModel = await objCatalog.GetVisibleAsync(aModelId, aCancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("That model is not connected.");
        var vParams = new Dictionary<string, object?> { ["prompt"] = "price check" };
        if (!string.IsNullOrWhiteSpace(aDuration))
        {
            vParams["duration"] = aDuration;
        }

        if (!string.IsNullOrWhiteSpace(aResolution))
        {
            vParams["resolution"] = aResolution;
        }

        var vJob = new GenerationJob
        {
            JobId = Guid.NewGuid(),
            UserId = aUserId,
            ModelId = vModel.Id,
            Task = vModel.Task,
            Tier = vModel.Tier,
            ParamsJson = JsonSerializer.Serialize(vParams),
            State = JobState.Pending,
            CreatedUtc = DateTime.UtcNow
        };

        if (vModel.ProviderKind == ProviderKind.Venice)
        {
            var vProvider = objProviders.OfType<VeniceProvider>().FirstOrDefault()
                ?? throw new InvalidOperationException("Venice is not available in this build.");
            return await vProvider.EstimateCostAsync(vJob, aCancellationToken).ConfigureAwait(false);
        }

        return await objEstimator.EstimateAsync(vJob, aCancellationToken).ConfigureAwait(false);
    }
}
