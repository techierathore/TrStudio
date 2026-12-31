using System.Text.Json;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Providers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Compare;

/// <summary>Where the price of one model for the comparison's prompt comes from (a seam for tests).</summary>
public interface IComparisonPriceSource
{
    /// <summary>The price in US dollars of one picture or clip from the model.</summary>
    /// <param name="aModel">The registry row.</param>
    /// <param name="aTask">TextToImage or TextToVideo.</param>
    /// <param name="aPrompt">The prompt.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    Task<decimal> PriceAsync(RegistryModel aModel, GenerationTaskType aTask, string aPrompt, string aUserId, CancellationToken aCancellationToken = default);
}

/// <summary>
/// The price path the other screens use: a Venice model is priced by the Venice provider (its price call or list),
/// any other by the cost estimator over the registry's cost block.
/// </summary>
public sealed class ComparisonPriceSource : IComparisonPriceSource
{
    private readonly IEnumerable<IGenerationProvider> objProviders;
    private readonly ICostEstimator objEstimator;

    /// <summary>Creates the source.</summary>
    /// <param name="aProviders">The generation providers.</param>
    /// <param name="aEstimator">The cost estimator.</param>
    public ComparisonPriceSource(IEnumerable<IGenerationProvider> aProviders, ICostEstimator aEstimator)
    {
        objProviders = aProviders;
        objEstimator = aEstimator;
    }

    /// <inheritdoc />
    public async Task<decimal> PriceAsync(RegistryModel aModel, GenerationTaskType aTask, string aPrompt, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vJob = new GenerationJob
        {
            JobId = Guid.NewGuid(),
            UserId = aUserId,
            ModelId = aModel.Id,
            Task = aTask,
            Tier = aModel.Tier,
            ParamsJson = JsonSerializer.Serialize(new { prompt = aPrompt }),
            State = JobState.Pending,
            CreatedUtc = DateTime.UtcNow
        };
        if (aModel.ProviderKind == ProviderKind.Venice && objProviders.OfType<VeniceProvider>().FirstOrDefault() is { } vVenice)
        {
            return await vVenice.EstimateCostAsync(vJob, aCancellationToken).ConfigureAwait(false);
        }

        return await objEstimator.EstimateAsync(vJob, aCancellationToken).ConfigureAwait(false);
    }
}

/// <summary>The creator's confirmed total does not match the current total, so nothing was sent (REQ-FN-133).</summary>
public sealed class ComparisonPriceNotConfirmedException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="aTotalUsd">The current total.</param>
    public ComparisonPriceNotConfirmedException(decimal aTotalUsd)
        : base($"The total is ${aTotalUsd:0.00}. Confirm that price to start; nothing has been sent.") => TotalUsd = aTotalUsd;

    /// <summary>The current total.</summary>
    public decimal TotalUsd { get; }
}

/// <summary>
/// Compare pictures and Compare video (REQ-FN-132, REQ-FN-133): one prompt on two to four connected models, each
/// result through the normal job queue, shown as A to D without the model until every result is rated, then revealed
/// with name, price and time. Comparisons are kept per user (REQ-FN-121).
/// </summary>
public sealed class ModelComparisonService
{
    private static readonly string[] Letters = { "A", "B", "C", "D" };

    private readonly IModelCatalogService objCatalog;
    private readonly IComparisonPriceSource objPrices;
    private readonly IJobOrchestrator objOrchestrator;
    private readonly IGenerationLogRepository objLog;
    private readonly ComparisonStore objStore;

    /// <summary>Creates the service.</summary>
    /// <param name="aCatalog">The models a creator can pick (connected ones only).</param>
    /// <param name="aPrices">The price source.</param>
    /// <param name="aOrchestrator">The job pipeline.</param>
    /// <param name="aLog">The generation log (price and time of a finished job).</param>
    /// <param name="aStore">The kept comparisons.</param>
    public ModelComparisonService(
        IModelCatalogService aCatalog,
        IComparisonPriceSource aPrices,
        IJobOrchestrator aOrchestrator,
        IGenerationLogRepository aLog,
        ComparisonStore aStore)
    {
        objCatalog = aCatalog;
        objPrices = aPrices;
        objOrchestrator = aOrchestrator;
        objLog = aLog;
        objStore = aStore;
    }

    private static GenerationTaskType TaskOf(string aKind) => aKind == ComparisonKinds.Video ? GenerationTaskType.TextToVideo : GenerationTaskType.TextToImage;

    private static string What(string aKind) => aKind == ComparisonKinds.Video ? "video" : "picture";

    /// <summary>The connected models of the kind, which a creator may tick (REQ-UI-116: not-connected rows are left out).</summary>
    /// <param name="aKind">pictures or video.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<List<ComparisonModelOption>> ModelsAsync(string aKind, CancellationToken aCancellationToken = default)
    {
        var vTask = TaskOf(aKind);
        return (await objCatalog.ListVisibleAsync(aCancellationToken).ConfigureAwait(false))
            // TechieRag's models run inside the screens that offer them (BRD-363), not through a comparison's jobs.
            .Where(aModel => aModel.Task == vTask && aModel.ProviderKind != TrStudio.Models.Enums.ProviderKind.TechieRag)
            .Select(aModel => new ComparisonModelOption { ModelId = aModel.Id, Name = aModel.DisplayName })
            .ToList();
    }

    /// <summary>The total price of a comparison, asked before anything is sent.</summary>
    /// <param name="aRequest">The kind, the prompt and the models.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<ComparisonQuote> QuoteAsync(ComparisonRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        var (vModels, vProblem) = await ChooseAsync(aRequest, aCancellationToken).ConfigureAwait(false);
        if (vProblem is not null)
        {
            return new ComparisonQuote { Available = false, Message = vProblem };
        }

        var vQuote = new ComparisonQuote { Available = true };
        foreach (var vModel in vModels)
        {
            var vPrice = await objPrices.PriceAsync(vModel, TaskOf(aRequest.Kind), aRequest.Prompt.Trim(), aUserId, aCancellationToken).ConfigureAwait(false);
            vQuote.Lines.Add(new ComparisonQuoteLine { ModelId = vModel.Id, Name = vModel.DisplayName, PriceUsd = vPrice });
        }

        vQuote.TotalUsd = vQuote.Lines.Sum(aLine => aLine.PriceUsd);
        return vQuote;
    }

    /// <summary>
    /// Sends the comparison: one job per model through the job queue. Nothing is sent unless the confirmed total equals
    /// the current total (REQ-FN-133).
    /// </summary>
    /// <param name="aRequest">The kind, the prompt, the models and the confirmed total.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <exception cref="ArgumentException">The prompt or the models are not valid.</exception>
    /// <exception cref="ComparisonPriceNotConfirmedException">The total was not confirmed.</exception>
    public async Task<ComparisonView> StartAsync(ComparisonRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vQuote = await QuoteAsync(aRequest, aUserId, aCancellationToken).ConfigureAwait(false);
        if (!vQuote.Available)
        {
            throw new ArgumentException(vQuote.Message);
        }

        if (aRequest.ConfirmedTotalUsd is not { } vConfirmed || Math.Abs(vConfirmed - vQuote.TotalUsd) > 0.005m)
        {
            throw new ComparisonPriceNotConfirmedException(vQuote.TotalUsd);
        }

        var vModels = (await ChooseAsync(aRequest, aCancellationToken).ConfigureAwait(false)).Models;
        var vOrder = vModels.OrderBy(_ => Random.Shared.Next()).ToList();
        var vId = Guid.NewGuid();
        var vNow = DateTime.UtcNow;
        var vSlots = new List<ComparisonSlotRow>();
        for (var vIndex = 0; vIndex < vOrder.Count; vIndex++)
        {
            var vModel = vOrder[vIndex];
            var vPrice = vQuote.Lines.First(aLine => aLine.ModelId == vModel.Id).PriceUsd;
            var vSlot = new ComparisonSlotRow
            {
                ComparisonId = vId, Slot = Letters[vIndex], ModelId = vModel.Id, ModelName = vModel.DisplayName,
                PriceUsd = vPrice, StartedUtc = DateTime.UtcNow, State = "Running"
            };
            try
            {
                var vResponse = await objOrchestrator.SubmitAsync(new JobSubmitRequest
                {
                    ModelId = vModel.Id,
                    Task = TaskOf(aRequest.Kind),
                    Tier = vModel.Tier,
                    ParamsJson = JsonSerializer.Serialize(new { prompt = aRequest.Prompt.Trim() })
                }, aUserId, aCancellationToken).ConfigureAwait(false);
                vSlot.JobId = vResponse.JobId;
            }
            catch (Exception vException) when (vException is not OperationCanceledException)
            {
                vSlot.State = "Failed";
                vSlot.FailureMessage = vException.Message;
                vSlot.FinishedUtc = DateTime.UtcNow;
            }

            vSlots.Add(vSlot);
        }

        await objStore.InsertAsync(new ComparisonRow
        {
            ComparisonId = vId, UserId = aUserId, Kind = aRequest.Kind, Prompt = aRequest.Prompt.Trim(),
            TotalUsd = vQuote.TotalUsd, CreatedUtc = vNow
        }, vSlots, aCancellationToken).ConfigureAwait(false);
        return (await GetAsync(vId, aUserId, aCancellationToken).ConfigureAwait(false))!;
    }

    /// <summary>One of this user's comparisons, brought up to date from its jobs; null when it is not theirs.</summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<ComparisonView?> GetAsync(Guid aComparisonId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vRow = await objStore.GetAsync(aComparisonId, aUserId, aCancellationToken).ConfigureAwait(false);
        if (vRow is null)
        {
            return null;
        }

        var vSlots = await objStore.SlotsAsync(aComparisonId, aCancellationToken).ConfigureAwait(false);
        await RefreshAsync(vSlots, aUserId, aCancellationToken).ConfigureAwait(false);
        return ViewOf(vRow, vSlots);
    }

    /// <summary>Rates one result. When every result is rated the comparison is revealed and kept so.</summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aSlot">A to D.</param>
    /// <param name="aRating">1 to 5.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <exception cref="KeyNotFoundException">The comparison or the slot is not this user's.</exception>
    /// <exception cref="ArgumentException">The rating is not 1 to 5, or the result is still being made.</exception>
    public async Task<ComparisonView> RateAsync(Guid aComparisonId, string aSlot, int aRating, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (aRating is < 1 or > 5)
        {
            throw new ArgumentException("Rate from 1 to 5.");
        }

        var vRow = await objStore.GetAsync(aComparisonId, aUserId, aCancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("That comparison was not found.");
        var vSlots = await objStore.SlotsAsync(aComparisonId, aCancellationToken).ConfigureAwait(false);
        await RefreshAsync(vSlots, aUserId, aCancellationToken).ConfigureAwait(false);
        var vSlot = vSlots.FirstOrDefault(aItem => string.Equals(aItem.Slot, aSlot, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException("That result was not found.");
        if (vSlot.State == "Running")
        {
            throw new ArgumentException("That result is still being made. Rate it when it is ready.");
        }

        vSlot.Rating = aRating;
        await objStore.UpdateSlotAsync(vSlot, aCancellationToken).ConfigureAwait(false);
        if (!vRow.Revealed && vSlots.All(aItem => aItem.Rating is not null))
        {
            await objStore.SetRevealedAsync(aComparisonId, aUserId, aCancellationToken).ConfigureAwait(false);
            vRow.Revealed = true;
        }

        return ViewOf(vRow, vSlots);
    }

    /// <summary>This user's saved comparisons of a kind, newest first.</summary>
    /// <param name="aKind">pictures or video.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    public async Task<List<ComparisonListItem>> ListAsync(string aKind, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vItems = new List<ComparisonListItem>();
        foreach (var vRow in await objStore.ListAsync(aKind, aUserId, aCancellationToken).ConfigureAwait(false))
        {
            var vSlots = await objStore.SlotsAsync(vRow.ComparisonId, aCancellationToken).ConfigureAwait(false);
            var vBest = vRow.Revealed ? vSlots.Where(aSlot => aSlot.Rating is not null).OrderByDescending(aSlot => aSlot.Rating).FirstOrDefault() : null;
            vItems.Add(new ComparisonListItem
            {
                ComparisonId = vRow.ComparisonId, CreatedUtc = vRow.CreatedUtc, Prompt = vRow.Prompt, ModelCount = vSlots.Count,
                Best = vBest is null ? null : $"{vBest.ModelName} ({vBest.Rating})"
            });
        }

        return vItems;
    }

    private async Task<(List<RegistryModel> Models, string? Problem)> ChooseAsync(ComparisonRequest aRequest, CancellationToken aCancellationToken)
    {
        var vNone = new List<RegistryModel>();
        if (!ComparisonKinds.IsKnown(aRequest.Kind))
        {
            return (vNone, "Choose pictures or video to compare.");
        }

        if (string.IsNullOrWhiteSpace(aRequest.Prompt))
        {
            return (vNone, "Write a prompt first.");
        }

        var vIds = aRequest.ModelIds.Distinct(StringComparer.Ordinal).ToList();
        if (vIds.Count is < 2 or > 4)
        {
            return (vNone, "Choose two to four models.");
        }

        var vTask = TaskOf(aRequest.Kind);
        var vVisible = (await objCatalog.ListVisibleAsync(aCancellationToken).ConfigureAwait(false)).Where(aModel => aModel.Task == vTask && aModel.ProviderKind != TrStudio.Models.Enums.ProviderKind.TechieRag).ToList();
        var vChosen = new List<RegistryModel>();
        foreach (var vId in vIds)
        {
            var vModel = vVisible.FirstOrDefault(aModel => aModel.Id == vId);
            if (vModel is null)
            {
                return (vNone, $"One of the models is not a connected {What(aRequest.Kind)} model. Open Registry and Providers to connect it.");
            }

            vChosen.Add(vModel);
        }

        return (vChosen, null);
    }

    private async Task RefreshAsync(List<ComparisonSlotRow> aSlots, string aUserId, CancellationToken aCancellationToken)
    {
        var vOpen = aSlots.Where(aSlot => aSlot.State == "Running" && aSlot.JobId is not null).ToList();
        if (vOpen.Count == 0)
        {
            return;
        }

        foreach (var vSlot in vOpen)
        {
            var vStatus = await objOrchestrator.GetStatusAsync(vSlot.JobId!.Value, aUserId, aCancellationToken).ConfigureAwait(false);
            if (vStatus is null)
            {
                continue;
            }

            if (vStatus.State == JobState.Succeeded)
            {
                var vAssets = await objOrchestrator.GetResultAsync(vSlot.JobId.Value, aUserId, aCancellationToken).ConfigureAwait(false);
                var vAsset = vAssets?.FirstOrDefault();
                if (vAsset is null)
                {
                    continue;
                }

                vSlot.AssetId = vAsset.AssetId;
                vSlot.State = "Done";
            }
            else if (vStatus.State is JobState.Failed or JobState.Blocked or JobState.Cancelled)
            {
                vSlot.State = "Failed";
                vSlot.FailureMessage = string.IsNullOrWhiteSpace(vStatus.FailureMessage) ? "The provider did not make it." : vStatus.FailureMessage;
            }
            else
            {
                continue;
            }

            vSlot.FinishedUtc = DateTime.UtcNow;
            var vLog = (await objLog.ListByJobsAsync(new[] { vSlot.JobId.Value }, aUserId, aCancellationToken).ConfigureAwait(false)).FirstOrDefault();
            vSlot.DurationMs = vLog?.DurationMs ?? (long)(vSlot.FinishedUtc.Value - vSlot.StartedUtc).TotalMilliseconds;
            if (vLog?.ActualCost is { } vActual)
            {
                vSlot.PriceUsd = vActual;
            }

            await objStore.UpdateSlotAsync(vSlot, aCancellationToken).ConfigureAwait(false);
        }
    }

    private static ComparisonView ViewOf(ComparisonRow aRow, List<ComparisonSlotRow> aSlots) => new()
    {
        ComparisonId = aRow.ComparisonId,
        Kind = aRow.Kind,
        Prompt = aRow.Prompt,
        CreatedUtc = aRow.CreatedUtc,
        TotalUsd = aRow.TotalUsd,
        Revealed = aRow.Revealed,
        Making = aSlots.Any(aSlot => aSlot.State == "Running"),
        Slots = aSlots.Select(aSlot => new ComparisonSlotView
        {
            Slot = aSlot.Slot,
            State = aSlot.State == "Running" ? "Making" : aSlot.State,
            AssetId = aSlot.AssetId,
            JobId = aSlot.JobId,
            FailureMessage = aSlot.FailureMessage,
            Rating = aSlot.Rating,
            // The model, price and time stay hidden until every result is rated.
            ModelId = aRow.Revealed ? aSlot.ModelId : null,
            ModelName = aRow.Revealed ? aSlot.ModelName : null,
            PriceUsd = aRow.Revealed ? aSlot.PriceUsd : null,
            DurationMs = aRow.Revealed ? aSlot.DurationMs : null
        }).ToList()
    };
}
