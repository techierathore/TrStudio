using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Cost;
using TrStudio.Engine.Domain.Progress;
using TrStudio.Engine.Domain.Providers;
using TrStudio.Engine.Domain.Venice;
using TrStudio.Engine.Infrastructure.Jobs;
using TrStudio.Engine.Infrastructure.Observability;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Jobs;

/// <summary>
/// The worker executing one generation job, run by the in-app runner (phase 3, ADR-018): resolves the
/// provider, drives submit → poll → result, streams progress through
/// <see cref="IProgressNotifier"/>, honours user cancellation, and writes a complete
/// <c>"GenerationLog"</c> row for EVERY outcome — success and failure (REQ-FN-018). A failed
/// execution rethrows so the in-app runner retries it twice.
/// </summary>
public class GenerationJobWorker
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    private readonly IJobRepository objJobRepository;
    private readonly IRegistryRepository objRegistryRepository;
    private readonly IGenerationLogRepository objLogRepository;
    private readonly IAssetRepository objAssetRepository;
    private readonly IProviderResolver objProviderResolver;
    private readonly IProgressNotifier objProgressNotifier;
    private readonly ISpendLedger objSpendLedger;
    private readonly ISafetyPipeline objSafetyPipeline;
    private readonly IProvenanceStamper objProvenanceStamper;
    private readonly ILogger<GenerationJobWorker> objLogger;
    private readonly JobQueueStore? objQueueStore;
    private readonly TrStudio.Engine.Domain.Chat.IChatReachRule? objChatReach;
    private readonly IProviderBalanceReader? objBalanceReader;
    private readonly ProviderCallMetricsStore? objMetricsStore;
    private readonly IAssetStorage? objStorage;
    private readonly IComfyServerResolver? objServers;
    private readonly OpenCopies? objCopies;

    /// <summary>
    /// Initialises the worker.
    /// </summary>
    /// <param name="aJobRepository">Job persistence.</param>
    /// <param name="aRegistryRepository">Registry data access (the model row may have been disabled since submit).</param>
    /// <param name="aLogRepository">Generation-log persistence.</param>
    /// <param name="aAssetRepository">Asset metadata persistence (post-check quarantine + provenance stamp).</param>
    /// <param name="aProviderResolver">Model → provider resolution.</param>
    /// <param name="aProgressNotifier">Progress publication seam feeding the SignalR hub.</param>
    /// <param name="aSpendLedger">Spend ledger; a billed job's actual cost is recorded on completion (REQ-FN-029).</param>
    /// <param name="aSafetyPipeline">Non-disableable safety post-check run on the OUTPUT (SAFE-01..06 / FN-056..063).</param>
    /// <param name="aProvenanceStamper">C2PA-style provenance stamper applied to every released output (SAFE-04 / FN-059).</param>
    /// <param name="aLogger">Structured logger.</param>
    /// <param name="aQueueStore">The provider-queue tickets (resume after a restart).</param>
    /// <param name="aBalanceReader">The provider's balance, read before and after every call (BRD-272).</param>
    /// <param name="aMetricsStore">What a provider measured about a call (local ComfyUI: send and answer moments, peak memory).</param>
    /// <param name="aStorage">Where a call's files are stored; they are looked for there before anything is sent once more.</param>
    /// <param name="aServers">Tells a rented ComfyUI computer from one's own.</param>
    /// <param name="aCopies">The open copies of TrStudio on this library.</param>
    /// <param name="aChatReach">Keeps what was brought from a chat where that chat allows it (REQ-UI-221).</param>
    public GenerationJobWorker(
        IJobRepository aJobRepository,
        IRegistryRepository aRegistryRepository,
        IGenerationLogRepository aLogRepository,
        IAssetRepository aAssetRepository,
        IProviderResolver aProviderResolver,
        IProgressNotifier aProgressNotifier,
        ISpendLedger aSpendLedger,
        ISafetyPipeline aSafetyPipeline,
        IProvenanceStamper aProvenanceStamper,
        ILogger<GenerationJobWorker> aLogger,
        JobQueueStore? aQueueStore = null,
        IProviderBalanceReader? aBalanceReader = null,
        ProviderCallMetricsStore? aMetricsStore = null,
        IAssetStorage? aStorage = null,
        IComfyServerResolver? aServers = null,
        OpenCopies? aCopies = null,
        TrStudio.Engine.Domain.Chat.IChatReachRule? aChatReach = null)
    {
        objChatReach = aChatReach;
        objJobRepository = aJobRepository;
        objRegistryRepository = aRegistryRepository;
        objLogRepository = aLogRepository;
        objAssetRepository = aAssetRepository;
        objProviderResolver = aProviderResolver;
        objProgressNotifier = aProgressNotifier;
        objSpendLedger = aSpendLedger;
        objSafetyPipeline = aSafetyPipeline;
        objProvenanceStamper = aProvenanceStamper;
        objLogger = aLogger;
        objQueueStore = aQueueStore;
        objBalanceReader = aBalanceReader;
        objMetricsStore = aMetricsStore;
        objStorage = aStorage;
        objServers = aServers;
        objCopies = aCopies;
    }

    /// <summary>
    /// Executes a persisted generation job end-to-end on its resolved provider.
    /// </summary>
    /// <param name="aJobId">The job identifier.</param>
    /// <param name="aUserId">The owning AppManager user id (owner filter, BRD-81).</param>
    /// <param name="aCancellationToken">Signalled when the app closes.</param>
    /// <returns>A task completing when the job reaches a terminal state.</returns>
    /// <exception cref="InvalidOperationException">The provider reported failure; rethrown so the in-app runner retries.</exception>
    public Task ExecuteAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken)
        => ExecuteAsync(aJobId, aUserId, new JobTurn(), aCancellationToken);

    /// <summary>
    /// Executes one job; with <see cref="JobTurn.Resume"/> a job queued at its provider before the app
    /// closed re-attaches and resumes polling instead of submitting again (phase 3, REQ-FN-094). A failed
    /// attempt throws so the in-app runner retries it twice, as the Hangfire policy did. An order that costs money
    /// is never sent a second time here: the next turn asks for the same order, or the job ends (REQ-NFR-007).
    /// </summary>
    /// <param name="aJobId">The job id.</param>
    /// <param name="aUserId">The owning user.</param>
    /// <param name="aTurn">Which look at the job it is.</param>
    /// <param name="aCancellationToken">Signalled when the app closes.</param>
    /// <returns>A task.</returns>
    public async Task ExecuteAsync(Guid aJobId, string aUserId, JobTurn aTurn, CancellationToken aCancellationToken)
    {
        // NFR-008: open a job-scoped trace span and structured-logging scope so every log line and
        // provider hop for this execution carries the same job-id correlation (submit → provider →
        // asset). No secrets are placed on the span or scope.
        using var vActivity = TrStudioTelemetry.ActivitySource.StartActivity("generation.job.execute");
        vActivity?.SetTag("trstudio.job_id", aJobId);
        using var vLogScope = objLogger.BeginScope(new Dictionary<string, object> { ["JobId"] = aJobId });

        var vJob = await objJobRepository.GetAsync(aJobId, aUserId, aCancellationToken).ConfigureAwait(false);
        if (vJob is null)
        {
            objLogger.LogWarning("Job {JobId} not found for user; skipping execution", aJobId);
            return;
        }

        if (vJob.State == JobState.Cancelled)
        {
            await CancelledAsync(vJob, null, await objRegistryRepository.GetAsync(vJob.ModelId, aCancellationToken).ConfigureAwait(false), aCancellationToken).ConfigureAwait(false);
            return;
        }

        // Succeeded/Blocked are terminal here; a Failed row is NOT skipped — that is the
        // in-app runner retry path re-executing the job.
        if (vJob.State is JobState.Succeeded or JobState.Blocked)
        {
            return;
        }

        var vModel = await objRegistryRepository.GetAsync(vJob.ModelId, aCancellationToken).ConfigureAwait(false);
        if (vModel is null)
        {
            await FailAsync(vJob, $"Model '{vJob.ModelId}' was removed from the registry before the job ran.", aCancellationToken).ConfigureAwait(false);
            return;
        }

        // REQ-FN-074 (defence in depth): the orchestrator already rejects text-chat rows at submit, so
        // one should never reach the worker; guard anyway rather than fall into "no provider resolves".
        if (vModel.Task == GenerationTaskType.TextChat || vModel.ProviderKind == ProviderKind.TextLlm)
        {
            await FailAsync(vJob, $"Model '{vModel.Id}' is a text-chat model and cannot run generation jobs.", aCancellationToken).ConfigureAwait(false);
            return;
        }

        var vProvider = objProviderResolver.Resolve(vModel);
        var vPayee = await PaidOrder.PayeeAsync(vModel, vJob.ParamsJson, objServers, aCancellationToken).ConfigureAwait(false);

        // A running job belongs to the open copy of TrStudio that sent it. One whose copy is closed is taken over, by one only.
        if (vJob.State == JobState.Running && objQueueStore is not null && vJob.RunnerId != objCopies?.Id)
        {
            if (objCopies?.IsOpen(vJob.RunnerId) == true || !await objQueueStore.TakeOverAsync(vJob, objCopies?.Id, aCancellationToken).ConfigureAwait(false))
            {
                aTurn.IsElsewhere = true;
                objLogger.LogInformation("Job {JobId} is left to the copy of TrStudio that works on it", aJobId);
                return;
            }

            vJob.RunnerId = objCopies?.Id;
        }

        // What the call has made is there already: only what the library still misses is written, and the provider is not asked again.
        if (JobOutput.Find(objStorage, vJob) is { Count: > 0 } vMade)
        {
            await FinishMadeAsync(vJob, vMade, vModel, aCancellationToken).ConfigureAwait(false);
            return;
        }

        // The version before left jobs without a call number. What it stored is looked for under its names before anything is sent or given up. ComfyUI may have
        // made more files than it had stored when it was closed, so the run itself is asked first, when its number is there.
        var vRef = objQueueStore is null ? null : await objQueueStore.GetProviderRefAsync(aJobId, aCancellationToken).ConfigureAwait(false);
        var vOld = await JobOutput.FindOldAsync(objStorage, objAssetRepository, vJob, aCancellationToken).ConfigureAwait(false);
        if (vOld.Count > 0 && (vRef is null || vModel.ProviderKind != ProviderKind.ComfyUi))
        {
            await FinishMadeAsync(vJob, vOld, vModel, aCancellationToken).ConfigureAwait(false);
            return;
        }

        // It ended while it stood in this copy's line; a paid one that ended waits for the user's own click.
        if (vJob.State == JobState.Failed && (aTurn.IsFirst || vPayee is not null))
        {
            return;
        }

        // A job that still counts as running has a call the provider works on: after a restart, when something other than the provider failed, and when
        // its result is still to be fetched or saved. So has one the version before left waiting with an order's number: a new order never waits beside one.
        var vIsOut = vRef is not null && (vJob.CallId is null || vJob.State is JobState.Queued or JobState.Pending);
        if (aTurn.Resume || vJob.State == JobState.Running || vIsOut)
        {
            if (vProvider is IResultKeeper vKeeper && vKeeper.HasUnsaved(aJobId))
            {
                await PollAsync(vJob, aTurn, vPayee, vProvider, vModel, aCancellationToken).ConfigureAwait(false);
                return;
            }

            vRef ??= objQueueStore is null ? null : (vProvider as IResumableGenerationProvider)?.GetProviderRef(aJobId);
            if (vRef is not null && vProvider is IResumableGenerationProvider vResumable)
            {
                if (vJob.CallId is null || vIsOut)
                {
                    // Sent by an earlier version: it keeps the number its amount was written under there. That number and Running are one write, so a job that is
                    // closed right now never stands there as one that waits to be ordered.
                    var vOldCall = CallIdOf(vJob);
                    if (!await objQueueStore!.GoOnWithOldOrderAsync(vJob, vOldCall, vRef, objCopies?.Id, aCancellationToken).ConfigureAwait(false))
                    {
                        await NotTakenAsync(vJob, aTurn, vModel, aCancellationToken).ConfigureAwait(false);
                        return;
                    }

                    (vJob.CallId, vJob.State, vJob.RunnerId) = (vOldCall, JobState.Running, objCopies?.Id);
                }

                if (await vResumable.ResumeAsync(vJob, vRef, aCancellationToken).ConfigureAwait(false))
                {
                    objLogger.LogInformation("Job {JobId} resumed polling at its provider", aJobId);
                    await PollAsync(vJob, aTurn, vPayee, vProvider, vModel, aCancellationToken).ConfigureAwait(false);
                    return;
                }
            }
        }

        // ComfyUI does not know the run any more: the files that are there are its result.
        if (vOld.Count > 0)
        {
            if (!aTurn.IsLast)
            {
                throw new NotHomeYetException("ComfyUI could not be asked for the run.");
            }

            await FinishMadeAsync(vJob, vOld, vModel, aCancellationToken).ConfigureAwait(false);
            return;
        }

        // From here on something new is ordered. Somebody who costs money gets only the order the user's click is waiting with, and never one in place of another.
        if (vPayee is not null && (vIsOut || vJob.State is not (JobState.Queued or JobState.Pending)))
        {
            await OrderIsOutAsync(vJob, vRef, aTurn, vPayee, vModel, aCancellationToken).ConfigureAwait(false);
            return;
        }

        // REQ-UI-221: the chat, or the computer the work goes to, may have been changed while the job waited. So it is asked again, right before anything goes out.
        if (objChatReach is not null && await objChatReach.RefusalAsync(vModel, vJob.ParamsJson, aUserId, aCancellationToken).ConfigureAwait(false) is { } vNotThere)
        {
            vJob.NothingOrdered = true;
            await FailAsync(vJob, vNotThere, aCancellationToken, vModel, vPayee ?? vModel.DisplayName).ConfigureAwait(false);
            return;
        }

        // BRD-272: the provider's balance just before the request; BRD-269: the moment it is sent.
        var (vCall, vBalance, vNow) = (Guid.NewGuid(), await ReadBalanceAsync(vModel, aCancellationToken).ConfigureAwait(false), DateTime.UtcNow);

        // One step of the database takes the job for this one call; whoever changes no row sends nothing.
        if (objQueueStore is not null && !await objQueueStore.ClaimAsync(vJob, vCall, objCopies?.Id, vBalance, vNow, aCancellationToken).ConfigureAwait(false))
        {
            await NotTakenAsync(vJob, aTurn, vModel, aCancellationToken).ConfigureAwait(false);
            return;
        }

        (vJob.CallId, vJob.BalanceBeforeUsd, vJob.StartedUtc, vJob.RunnerId) = (vCall, vBalance, vNow, objCopies?.Id);
        vJob.AnswerReceivedUtc = null;
        vJob.State = JobState.Running;
        vJob.CompletedUtc = null;
        vJob.FailureMessage = null;
        vJob.RemediationHint = null;
        vJob.ActualCost = null;
        vJob.NothingOrdered = false;
        if (objQueueStore is null)
        {
            await objJobRepository.UpdateAsync(vJob, aUserId, aCancellationToken).ConfigureAwait(false);
        }

        await NotifyAsync(vJob, aCancellationToken).ConfigureAwait(false);

        // NFR-008: the job id links submit, provider and asset; the provider hop is named on the span and in the log.
        vActivity?.SetTag("trstudio.provider", vModel.ProviderKind.ToString());
        vActivity?.SetTag("trstudio.model_id", vModel.Id);
        objLogger.LogInformation("Job {JobId} sent to provider {Provider} (model {ModelId})", aJobId, vModel.ProviderKind, vModel.Id);
        await vProvider.SubmitAsync(vJob, aCancellationToken).ConfigureAwait(false);

        await PollAsync(vJob, aTurn, vPayee, vProvider, vModel, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>The job is not as it was read any more: the user cancelled it, or another open copy of TrStudio has it. Nothing is sent from here.</summary>
    private async Task NotTakenAsync(GenerationJob aJob, JobTurn aTurn, RegistryModel aModel, CancellationToken aCancellationToken)
    {
        var vSeen = await objJobRepository.GetAsync(aJob.JobId, aJob.UserId, aCancellationToken).ConfigureAwait(false);
        if (vSeen?.State == JobState.Cancelled)
        {
            await CancelledAsync(vSeen, null, aModel, aCancellationToken).ConfigureAwait(false);
            return;
        }

        aTurn.IsElsewhere = true;
        objLogger.LogInformation("Job {JobId} was taken by another copy of TrStudio; nothing is sent from here", aJob.JobId);
    }

    /// <summary>An order is out and could not be asked for just now: it is asked for again in the next turn, or the job ends and keeps the order's number.</summary>
    private Task OrderIsOutAsync(GenerationJob aJob, string? aRef, JobTurn aTurn, string aPayee, RegistryModel aModel, CancellationToken aCancellationToken)
    {
        if (aRef is not null && !aTurn.IsLast)
        {
            throw new NotHomeYetException($"{aPayee} could not be asked for the order.");
        }

        return FailAsync(aJob, aRef is null ? $"The answer of {aPayee} did not arrive." : $"{aPayee} could not be asked for the order that was placed.", aCancellationToken, aModel, aPayee);
    }

    /// <summary>The end of a job the user cancelled. What had arrived before is paid and counts; of a result that is not saved nothing is kept.</summary>
    private async Task CancelledAsync(GenerationJob aJob, TrStudio.Models.Providers.IGenerationProvider? aProvider, RegistryModel? aModel, CancellationToken aCancellationToken)
    {
        if (aModel is not null && aJob.CallId is not null && ((aProvider ?? Resolved(aModel)) is IResultKeeper vKeeper && vKeeper.HasArrived(aJob.JobId) || JobOutput.Find(objStorage, aJob).Count > 0))
        {
            await CountAsync(aJob, aModel).ConfigureAwait(false);
            await objJobRepository.UpdateAsync(aJob, aJob.UserId, CancellationToken.None).ConfigureAwait(false);
            LetGo(aJob, aModel);
        }

        await WriteLogAsync(aJob, "cancelled", null, aCancellationToken, aModel is null ? null : VenicePriceSources.For(aModel.ProviderKind, aJob.Task)).ConfigureAwait(false);
    }

    private void LetGo(GenerationJob aJob, RegistryModel aModel) => (Resolved(aModel) as IResultKeeper)?.LetGo(aJob.JobId);

    private TrStudio.Models.Providers.IGenerationProvider? Resolved(RegistryModel aModel)
    {
        try
        {
            return objProviderResolver.Resolve(aModel);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes down what the call cost, once for each call however often it is written (REQ-FN-029, NFR-007). These short writes are made also when the app
    /// is closing. Local and free jobs are ignored inside the ledger.
    /// </summary>
    private Task CountAsync(GenerationJob aJob, RegistryModel aModel)
    {
        // BRD-269: the price paid; a Local or unpriced call is recorded as 0, never left blank.
        aJob.ActualCost = aJob.CostEstimate ?? 0m;
        return objSpendLedger.RecordCallAsync(CallIdOf(aJob), aJob.UserId, aJob.JobId, aJob.ModelId, SpendChannels.FromProviderKind(aModel.ProviderKind), aJob.ActualCost.Value, CancellationToken.None);
    }

    /// <summary>The reason a runner gives up with, and for a paid order that it may have been charged.</summary>
    /// <param name="aJob">The job.</param>
    /// <param name="aReason">What went wrong.</param>
    /// <returns>The sentence for the user.</returns>
    public async Task<string> ReasonAsync(GenerationJob aJob, string aReason) =>
        await PayeeAsync(aJob).ConfigureAwait(false) is { } vPayee && aJob.State == JobState.Running ? PaidOrder.With(aReason, vPayee) : aReason;

    /// <summary>Who is paid for a job; null when it costs nothing or its model is gone.</summary>
    /// <param name="aJob">The job.</param>
    public async Task<string?> PayeeAsync(GenerationJob aJob) =>
        await objRegistryRepository.GetAsync(aJob.ModelId).ConfigureAwait(false) is { } vModel ? await PaidOrder.PayeeAsync(vModel, aJob.ParamsJson, objServers).ConfigureAwait(false) : null;

    /// <summary>
    /// A look or a note while the provider works. When the library cannot take it, it is left out and comes with the next one: the job is not sent again for it.
    /// </summary>
    private async Task MeanwhileAsync(Guid aJobId, Func<Task> aNote)
    {
        try
        {
            await aNote().ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            objLogger.LogWarning("Job {JobId} goes on; the library could not be read or written just now: {Reason}", aJobId, vException.Message);
        }
    }

    private async Task PollAsync(GenerationJob vJob, JobTurn aTurn, string? aPayee, TrStudio.Models.Providers.IGenerationProvider vProvider, RegistryModel vModel, CancellationToken aCancellationToken)
    {
        var (aJobId, aUserId) = (vJob.JobId, vJob.UserId);
        var vRefIsKept = false;
        while (true)
        {
            // Phase 3 (ADR-018): keep the provider's own reference (Venice's queue id) on the row so the
            // job can resume after the app closes.
            if (!vRefIsKept)
            {
                // The provider keeps it itself as soon as it has it; here it is kept when that did not work. Without a number there is nothing to keep yet.
                await MeanwhileAsync(aJobId, async () =>
                {
                    if (objQueueStore is not null && (vProvider as IResumableGenerationProvider)?.GetProviderRef(aJobId) is { } vProviderRef)
                    {
                        vRefIsKept = await objQueueStore.KeepProviderRefAsync(vJob, vProviderRef).ConfigureAwait(false);
                    }
                }).ConfigureAwait(false);
            }

            await Task.Delay(PollInterval, aCancellationToken).ConfigureAwait(false);

            GenerationJob? vCurrent = null;
            await MeanwhileAsync(aJobId, async () => vCurrent = await objJobRepository.GetAsync(aJobId, aUserId, aCancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            if (vCurrent is not null && vCurrent.State == JobState.Cancelled)
            {
                vJob.State = JobState.Cancelled;
                vJob.CompletedUtc = DateTime.UtcNow;
                vJob.FailureMessage = vCurrent.FailureMessage;
                await CancelledAsync(vJob, vProvider, vModel, aCancellationToken).ConfigureAwait(false);
                objLogger.LogInformation("Job {JobId} cancelled by the user during execution", aJobId);
                return;
            }

            var vStatus = await vProvider.GetStatusAsync(aJobId, aCancellationToken).ConfigureAwait(false);
            vJob.Progress = vStatus.Progress;
            vJob.Eta = vStatus.Eta;
            vJob.State = vStatus.State == JobState.Pending ? JobState.Running : vStatus.State;

            if (vStatus.State == JobState.Succeeded)
            {
                var vResult = await vProvider.GetResultAsync(aJobId, aCancellationToken).ConfigureAwait(false);
                vJob.AnswerReceivedUtc = DateTime.UtcNow;
                var vAssets = await objAssetRepository.ListByJobAsync(aJobId, aUserId, aCancellationToken).ConfigureAwait(false);
                await CompleteAsync(vJob, vAssets.FirstOrDefault(aAsset => aAsset.AssetId == vResult.AssetId) ?? vAssets.LastOrDefault(), vModel, aCancellationToken).ConfigureAwait(false);
                return;
            }

            if (vStatus.State is JobState.Failed or JobState.Blocked)
            {
                // The provider did its part and its file is stored; only the library could not be written. That is not a failed call.
                if (JobOutput.Find(objStorage, vJob) is { Count: > 0 } vMade)
                {
                    await FinishMadeAsync(vJob, vMade, vModel, aCancellationToken).ConfigureAwait(false);
                    return;
                }

                var vReason = vStatus.FailureMessage ?? "The provider reported an unspecified failure.";
                var vIsHere = vProvider is IResultKeeper vKeeper && vKeeper.HasUnsaved(aJobId);
                var vIsOrdered = objQueueStore is not null && vProvider is IResumableGenerationProvider vAsked && vAsked.GetProviderRef(aJobId) is not null && (aPayee is not null || vStatus.IsMade);
                if (vIsHere || vStatus.IsMade)
                {
                    // What the provider has made is paid, also when it never gets into the library.
                    await MeanwhileAsync(aJobId, () => CountAsync(vJob, vModel)).ConfigureAwait(false);
                }

                if (vIsHere || (vIsOrdered && !aTurn.IsLast))
                {
                    // The job stays under way: the same result is saved again, or the same order fetched again. The user sees why it takes longer.
                    await MeanwhileAsync(aJobId, () => objJobRepository.UpdateStateAsync(aJobId, aUserId, JobState.Running, Math.Clamp(vJob.Progress, 1, 99), vReason, aCancellationToken)).ConfigureAwait(false);
                    throw new NotHomeYetException(vReason);
                }

                vJob.AnswerReceivedUtc = DateTime.UtcNow;
                vJob.NothingOrdered = vStatus.NothingOrdered;
                await FailAsync(vJob, vReason, aCancellationToken, vModel, aPayee).ConfigureAwait(false);
                return;
            }

            await MeanwhileAsync(aJobId, async () =>
            {
                await objJobRepository.UpdateStateAsync(aJobId, aUserId, vJob.State, vJob.Progress, null, aCancellationToken).ConfigureAwait(false);
                await NotifyAsync(vJob, aCancellationToken).ConfigureAwait(false);
            }).ConfigureAwait(false);
        }
    }

    /// <summary>Finishes a job from the files its call left, without the provider: the rows that are missing, the checks of every output, the amount and the end.</summary>
    private async Task FinishMadeAsync(GenerationJob aJob, IReadOnlyList<string> aMade, RegistryModel aModel, CancellationToken aCancellationToken)
    {
        var vAssets = await JobOutput.KeepAsync(objAssetRepository, aJob, aMade, aCancellationToken).ConfigureAwait(false);

        // The answer came when the file was stored, which may be long ago when the app was closed in between.
        aJob.AnswerReceivedUtc = File.GetLastWriteTimeUtc(aMade[^1]);
        objLogger.LogInformation("Job {JobId} is finished from {Count} stored file(s); its provider is not asked again", aJob.JobId, aMade.Count);
        await CompleteAsync(aJob, JobOutput.MainOf(aJob.Task, vAssets, aAsset => aAsset.Kind), aModel, aCancellationToken).ConfigureAwait(false);
        LetGo(aJob, aModel);
    }

    private async Task CompleteAsync(GenerationJob aJob, GeneratedAsset? aAsset, RegistryModel aModel, CancellationToken aCancellationToken)
    {
        // FN-056..063 / SAFE-01..06: the non-disableable safety POST-CHECK runs on the OUTPUT of EVERY
        // provider before the asset is released. A blocked output is quarantined (deleted) and the job
        // is marked Blocked + audited; it is never surfaced. Then SAFE-04 provenance is stamped on the
        // released asset. Uncertain checks fail closed.
        var vBytes = aAsset is not null && File.Exists(aAsset.StoragePath)
            ? await File.ReadAllBytesAsync(aAsset.StoragePath, aCancellationToken).ConfigureAwait(false)
            : null;

        var vSafetyContext = new SafetyEvaluationContext
        {
            JobId = aJob.JobId,
            UserId = aJob.UserId,
            ModelId = aJob.ModelId,
            Task = aJob.Task,
            Tier = aJob.Tier,
            ParamsJson = aJob.ParamsJson,
            SafetyClass = aModel.SafetyClass
        };

        var vPostCheck = await objSafetyPipeline.PostCheckAsync(
            vSafetyContext,
            new SafetyContentSample { Content = vBytes, MediaKind = aAsset?.Kind ?? "image" },
            aCancellationToken).ConfigureAwait(false);

        if (!vPostCheck.Allowed)
        {
            if (aAsset is not null)
            {
                await objAssetRepository.DeleteAsync(aAsset.AssetId, aJob.UserId, aCancellationToken).ConfigureAwait(false);
            }

            // The provider has done its part and is paid, although nobody sees what it made.
            await CountAsync(aJob, aModel).ConfigureAwait(false);
            await BlockAsync(aJob, vPostCheck.Message, aCancellationToken, aModel).ConfigureAwait(false);
            return;
        }

        // SAFE-04 / FN-059: stamp the C2PA-style provenance manifest onto the released asset.
        if (aAsset is not null && vBytes is not null)
        {
            var vManifest = objProvenanceStamper.BuildManifest(aAsset, vBytes, vSafetyContext);
            await objAssetRepository.UpdateProvenanceAsync(aAsset.AssetId, aJob.UserId, vManifest, aCancellationToken).ConfigureAwait(false);
        }

        aJob.State = JobState.Succeeded;
        aJob.Progress = 100;
        aJob.Eta = TimeSpan.Zero;
        aJob.CompletedUtc = DateTime.UtcNow;
        aJob.FailureMessage = null;

        // Written before the job counts as finished: if the app ends in between, the job goes on at the
        // next start and the same call is not counted again.
        await CountAsync(aJob, aModel).ConfigureAwait(false);
        await WriteLogAsync(aJob, "succeeded", null, CancellationToken.None, VenicePriceSources.For(aModel.ProviderKind, aJob.Task), aModel).ConfigureAwait(false);
        await objJobRepository.UpdateAsync(aJob, aJob.UserId, CancellationToken.None).ConfigureAwait(false);
        await NotifyAsync(aJob, aCancellationToken).ConfigureAwait(false);

        objLogger.LogInformation("Job {JobId} succeeded; asset {AssetId} persisted", aJob.JobId, aAsset?.AssetId);
    }

    /// <summary>The number of the job's call. A job an earlier version sent has none: there the job and the second it was sent told its amounts apart.</summary>
    internal static Guid CallIdOf(GenerationJob aJob) => aJob.CallId ?? JobOutput.OldCall(aJob);

    private async Task FailAsync(GenerationJob aJob, string aReason, CancellationToken aCancellationToken, RegistryModel? aModel = null, string? aPayee = null)
    {
        var vMessage = aPayee is null || aJob.NothingOrdered ? aReason : PaidOrder.With(aReason, aPayee);
        var vHint = RemediationHints.ForFailure(vMessage);

        aJob.State = JobState.Failed;
        aJob.CompletedUtc = DateTime.UtcNow;
        aJob.FailureMessage = vMessage;
        aJob.RemediationHint = vHint;
        await objJobRepository.UpdateAsync(aJob, aJob.UserId, aCancellationToken).ConfigureAwait(false);
        await WriteLogAsync(aJob, "failed", vMessage, aCancellationToken, null, aModel).ConfigureAwait(false);
        await NotifyAsync(aJob, aCancellationToken).ConfigureAwait(false);
        objLogger.LogWarning("Job {JobId} failed: {FailureMessage}", aJob.JobId, vMessage);

        // Rethrow so the in-app runner retries the job twice (phase 3, ADR-018; the old Hangfire policy). A paid one has ended: a new order is the user's.
        throw aPayee is null ? new InvalidOperationException(vMessage) : new JobEndedException(vMessage);
    }

    /// <summary>
    /// Marks a job Blocked by the output post-check (SAFE-01..06). Unlike a failure this is TERMINAL
    /// and does NOT rethrow — a safety block must never be retried. The safety audit entry
    /// is written by the pipeline; a "blocked" generation-log row is written here for full traceability.
    /// </summary>
    private async Task BlockAsync(GenerationJob aJob, string aBlockMessage, CancellationToken aCancellationToken, RegistryModel? aModel = null)
    {
        aJob.State = JobState.Blocked;
        aJob.Progress = 0;
        aJob.CompletedUtc = DateTime.UtcNow;
        aJob.FailureMessage = aBlockMessage;
        aJob.RemediationHint = "This output was refused by a non-disableable safety floor and cannot be retried as-is.";
        await WriteLogAsync(aJob, "blocked", aBlockMessage, aCancellationToken, aModel is null ? null : VenicePriceSources.For(aModel.ProviderKind, aJob.Task), aModel).ConfigureAwait(false);
        await objJobRepository.UpdateAsync(aJob, aJob.UserId, aCancellationToken).ConfigureAwait(false);
        await NotifyAsync(aJob, aCancellationToken).ConfigureAwait(false);
        objLogger.LogWarning("Job {JobId} BLOCKED at output post-check: {BlockMessage}", aJob.JobId, aBlockMessage);
    }

    private async Task WriteLogAsync(GenerationJob aJob, string aOutcome, string? aFailureMessage, CancellationToken aCancellationToken, string? aPriceSource = null, RegistryModel? aModel = null)
    {
        // BRD-269: time taken = from the request sent to the answer received (the end of the job when no answer came).
        // A provider that measures its own call (local ComfyUI waits its turn and uploads first) states when the
        // request really went and when the result was stored; its peak memory goes into the record too.
        var vMetrics = objMetricsStore?.Get(aJob.JobId);
        var vSent = vMetrics?.RequestSentUtc ?? aJob.StartedUtc;
        var vReceived = vMetrics?.AnswerReceivedUtc ?? aJob.AnswerReceivedUtc ?? aJob.CompletedUtc;
        var vDurationMs = vSent.HasValue && vReceived.HasValue
            ? (long?)Math.Max(0, (vReceived.Value - vSent.Value).TotalMilliseconds)
            : null;

        // BRD-272: the balance just after the answer, only for a call that read one before.
        var vBalanceAfter = aJob.BalanceBeforeUsd is not null && aModel is not null && aJob.StartedUtc is not null
            ? await ReadBalanceAsync(aModel, CancellationToken.None).ConfigureAwait(false)
            : null;

        // NFR-008: emit the latency histogram + completion counter tagged with the terminal outcome
        // so error/blocked rates are queryable alongside latency.
        TrStudioTelemetry.RecordJobCompletion(aOutcome, vDurationMs);

        await objLogRepository.InsertAsync(new GenerationLogEntry
        {
            // The end of a call is written once, also when the write after it failed and the end is made again.
            LogId = aOutcome is "succeeded" or "blocked" ? JobOutput.IdOf($"{CallIdOf(aJob):N}|{aOutcome}") : Guid.NewGuid(),
            JobId = aJob.JobId,
            UserId = aJob.UserId,
            ModelId = aJob.ModelId,
            Tier = aJob.Tier,
            ParamsJson = aJob.ParamsJson,
            CostEstimate = aJob.CostEstimate,
            ActualCost = aJob.ActualCost,
            DurationMs = vDurationMs,
            Outcome = aOutcome,
            FailureMessage = aFailureMessage,
            PriceSource = aJob.ActualCost is null ? null : aPriceSource,
            RequestSentUtc = aJob.StartedUtc is null ? null : vSent,
            AnswerReceivedUtc = aJob.StartedUtc is null ? null : vReceived,
            PeakMemoryGb = vMetrics?.PeakMemoryGb is { } vPeak ? Math.Round(vPeak, 2) : null,
            PeakVramGb = vMetrics?.PeakVramGb is { } vVram ? Math.Round(vVram, 2) : null,
            BalanceBeforeUsd = aJob.StartedUtc is null ? null : aJob.BalanceBeforeUsd,
            BalanceAfterUsd = vBalanceAfter,
            CreatedUtc = DateTime.UtcNow
        }, aCancellationToken).ConfigureAwait(false);
        objMetricsStore?.Remove(aJob.JobId);
    }

    /// <summary>The provider's balance now, in US dollars, or null when it gives none or cannot be read (BRD-272).</summary>
    private async Task<decimal?> ReadBalanceAsync(RegistryModel aModel, CancellationToken aCancellationToken)
    {
        if (objBalanceReader is null)
        {
            return null;
        }

        try
        {
            var vBalance = await objBalanceReader.ReadForModelAsync(aModel, true, aCancellationToken).ConfigureAwait(false);
            return vBalance.Given ? vBalance.AmountUsd : null;
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            objLogger.LogWarning("The balance could not be read: {Reason}", vException.Message);
            return null;
        }
    }

    private Task NotifyAsync(GenerationJob aJob, CancellationToken aCancellationToken)
        => objProgressNotifier.PublishAsync(new JobProgressUpdate
        {
            JobId = aJob.JobId,
            UserId = aJob.UserId,
            State = aJob.State,
            Progress = aJob.Progress,
            Eta = aJob.Eta,
            FailureMessage = aJob.FailureMessage,
            RemediationHint = aJob.RemediationHint
        }, aCancellationToken);
}
