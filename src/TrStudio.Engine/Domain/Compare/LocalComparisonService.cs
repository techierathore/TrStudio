using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Compare;

/// <summary>
/// Compares two exact versions on this Mac, or two results that are in the library (BRD-383, REQ-UI-217). Both sides get the same frozen inputs.
/// The runs go one after the other through <see cref="IStudioGenerationService"/>, which takes the turn in the shared heavy-model queue for each;
/// nothing here takes a turn itself, uses another version, downloads or asks a paid provider. A run that has a result is never made again.
/// A call that cannot be done throws <see cref="StudioContractException"/>; another user's comparison is NotFound.
/// </summary>
public sealed class LocalComparisonService
{
    private const int MostRepeats = 5;
    private const int LongestNote = 2000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ComparisonStore objStore;
    private readonly IAssetRepository objAssets;
    private readonly IGenerationLogRepository objLog;
    private readonly IStudioModelLibrary? objLibrary;
    private readonly IStudioGenerationService? objGeneration;
    private readonly IHeavyModelQueue? objQueue;
    private readonly ILogger objLogger;
    private readonly ConcurrentDictionary<Guid, Active> objActive = new();

    // One comparison makes its runs at a time, so another one cannot unload its model between two warm runs.
    private readonly SemaphoreSlim objOneComparison = new(1, 1);
    private readonly SemaphoreSlim objOneChange = new(1, 1);

    /// <summary>Creates the service.</summary>
    /// <param name="aStore">The kept comparisons.</param>
    /// <param name="aAssets">The user's library.</param>
    /// <param name="aLog">The log of older runs, for the whole time of a saved result.</param>
    /// <param name="aLibrary">The models of the local studio; null while that part is not in the app.</param>
    /// <param name="aGeneration">What makes the results; null while that part is not in the app.</param>
    /// <param name="aQueue">The shared heavy-model queue, read to say what is ahead.</param>
    /// <param name="aLogger">The log.</param>
    public LocalComparisonService(ComparisonStore aStore, IAssetRepository aAssets, IGenerationLogRepository aLog, IStudioModelLibrary? aLibrary, IStudioGenerationService? aGeneration,
        IHeavyModelQueue? aQueue, ILogger<LocalComparisonService>? aLogger = null)
    {
        objStore = aStore;
        objAssets = aAssets;
        objLog = aLog;
        objLibrary = aLibrary;
        objGeneration = aGeneration;
        objQueue = aQueue;
        objLogger = aLogger ?? NullLogger<LocalComparisonService>.Instance;
    }

    private IStudioModelLibrary Library => objLibrary ?? throw NotThere();

    private IStudioGenerationService Generation => objGeneration ?? throw NotThere();

    /// <summary>The versions of a kind, those that are not ready too, with the reason. It never uses the network.</summary>
    /// <param name="aKind">pictures or video.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    public async Task<IReadOnlyList<StudioModelVersion>> VersionsAsync(string aKind, CancellationToken aCancellationToken = default)
        => (await Library.GetCatalogueAsync(aKind == ComparisonKinds.Video ? StudioModelKind.Video : StudioModelKind.Picture, aCancellationToken).ConfigureAwait(false)).Versions;

    /// <summary>Freezes the inputs and says what both versions would do with them. Nothing is loaded, made, kept or downloaded.</summary>
    /// <param name="aRequest">The versions and the inputs.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The plan; its frozen request is what to start.</returns>
    public async Task<LocalComparisonPlan> CheckAsync(LocalComparisonRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
        => (await PlanAsync(aRequest, aUserId, aCancellationToken).ConfigureAwait(false)).Plan;

    /// <summary>Starts a comparison the user has seen the plan of, and returns at once. The same request id returns the comparison it has.</summary>
    /// <param name="aRequest">The frozen request of the plan.</param>
    /// <param name="aUserId">The signed-in user, who owns the comparison and its results.</param>
    /// <param name="aCancellationToken">Cancels starting; one that has started is stopped with <see cref="StopAsync"/>.</param>
    public async Task<LocalComparisonView> StartAsync(LocalComparisonRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        await EnsureTablesAsync(aCancellationToken).ConfigureAwait(false);
        await objOneChange.WaitAsync(aCancellationToken).ConfigureAwait(false);
        try
        {
            if (await objStore.FindLocalByRequestAsync(aRequest.RequestId, aUserId, aCancellationToken).ConfigureAwait(false) is { } vKnown)
            {
                return await ViewAsync(vKnown, aCancellationToken).ConfigureAwait(false);
            }

            var (vPlan, vSides) = await PlanAsync(aRequest, aUserId, aCancellationToken).ConfigureAwait(false);
            if (vPlan.Problems.Concat(vPlan.Sides.SelectMany(aSide => aSide.Problems)).FirstOrDefault() is { } vProblem)
            {
                throw new StudioContractException(vProblem);
            }

            if (!vPlan.CanRun || aRequest.PlanId != vPlan.PlanId)
            {
                throw Fails(StudioErrorCode.PreviewExpired, "What would be used changed since you looked, or was not looked at. Check both versions again.");
            }

            var vRow = new LocalComparisonRow
            {
                LocalComparisonId = Guid.NewGuid(), UserId = aUserId, RequestId = aRequest.RequestId, Kind = KindOf(aRequest.Task), Source = LocalComparisonSources.Runs, Prompt = vPlan.Frozen.Prompt,
                InputsJson = Write(vPlan.Frozen), VersionsJson = Write(vSides), SettingsJson = Write(vPlan.Settings), CreatedUtc = DateTime.UtcNow,
            };
            var vRuns = LocalSides.All.SelectMany(aSide => Enumerable.Range(1, aRequest.Repeats).Select(aNumber => NewRun(vRow.LocalComparisonId, aSide, aNumber))).ToList();
            var vActive = objActive[vRow.LocalComparisonId] = new Active();
            try
            {
                await objStore.InsertLocalAsync(vRow, vRuns, aCancellationToken).ConfigureAwait(false);
            }
            catch
            {
                objActive.TryRemove(vRow.LocalComparisonId, out _);
                throw;
            }

            _ = Task.Run(() => RunAsync(vRow, vActive), CancellationToken.None);
            return await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false);
        }
        finally
        {
            objOneChange.Release();
        }
    }

    /// <summary>Keeps a comparison of two results that are in the library. Nothing is made or measured, and the files are not touched.</summary>
    /// <param name="aRequest">The two results.</param>
    /// <param name="aUserId">The signed-in user; a result that is not theirs is NotFound.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    public async Task<LocalComparisonView> KeepSavedAsync(LocalSavedRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        await EnsureTablesAsync(aCancellationToken).ConfigureAwait(false);
        await objOneChange.WaitAsync(aCancellationToken).ConfigureAwait(false);
        try
        {
            if (await objStore.FindLocalByRequestAsync(aRequest.RequestId, aUserId, aCancellationToken).ConfigureAwait(false) is { } vKnown)
            {
                return await ViewAsync(vKnown, aCancellationToken).ConfigureAwait(false);
            }

            var vA = await OwnAssetAsync(aRequest.AssetA, aUserId, aCancellationToken).ConfigureAwait(false);
            var vB = await OwnAssetAsync(aRequest.AssetB, aUserId, aCancellationToken).ConfigureAwait(false);
            if (vA.AssetId == vB.AssetId || vA.Kind != vB.Kind || vA.Kind is not ("image" or "video"))
            {
                throw Fails(StudioErrorCode.InvalidRequest, "Choose two different pictures or two different clips.");
            }

            var vId = Guid.NewGuid();
            var vSaved = new[]
            {
                await SavedSideAsync(vId, LocalSides.A, vA, aUserId, aCancellationToken).ConfigureAwait(false),
                await SavedSideAsync(vId, LocalSides.B, vB, aUserId, aCancellationToken).ConfigureAwait(false),
            };
            var vPrompt = vSaved[0].Values.GetValueOrDefault(AssetComparer.WordsKey) ?? string.Empty;
            var vRow = new LocalComparisonRow
            {
                LocalComparisonId = vId, UserId = aUserId, RequestId = aRequest.RequestId, Kind = vA.Kind == "video" ? ComparisonKinds.Video : ComparisonKinds.Pictures,
                Source = LocalComparisonSources.SavedResults, Prompt = vPrompt, InputsJson = Write(new LocalComparisonRequest { RequestId = aRequest.RequestId, Prompt = vPrompt }),
                VersionsJson = Write(vSaved.Select(aSide => new KeptSide(aSide.Version, false))), SettingsJson = Write(AssetComparer.SideBySide(vSaved[0].Values, vSaved[1].Values)), CreatedUtc = DateTime.UtcNow,
            };
            await objStore.InsertLocalAsync(vRow, vSaved.Select(aSide => aSide.Run).ToList(), aCancellationToken).ConfigureAwait(false);
            return await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false);
        }
        finally
        {
            objOneChange.Release();
        }
    }

    /// <summary>Opens a comparison as it was kept.</summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    public async Task<LocalComparisonView> GetAsync(Guid aComparisonId, string aUserId, CancellationToken aCancellationToken = default)
        => await ViewAsync(await OwnRowAsync(aComparisonId, aUserId, aCancellationToken).ConfigureAwait(false), aCancellationToken).ConfigureAwait(false);

    /// <summary>The user's comparisons of a kind, newest first.</summary>
    /// <param name="aKind">pictures or video.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    public async Task<IReadOnlyList<LocalComparisonItem>> ListAsync(string aKind, string aUserId, CancellationToken aCancellationToken = default)
    {
        await EnsureTablesAsync(aCancellationToken).ConfigureAwait(false);
        var vItems = new List<LocalComparisonItem>();
        foreach (var vRow in await objStore.ListLocalAsync(aKind, aUserId, aCancellationToken).ConfigureAwait(false))
        {
            var vRuns = await objStore.LocalRunsAsync(vRow.LocalComparisonId, aCancellationToken).ConfigureAwait(false);
            var vSides = Read<List<KeptSide>>(vRow.VersionsJson);
            vItems.Add(new LocalComparisonItem
            {
                ComparisonId = vRow.LocalComparisonId, CreatedUtc = vRow.CreatedUtc, Source = vRow.Source, Prompt = vRow.Prompt, NameA = NameOf(vSides[0].Version), NameB = NameOf(vSides[1].Version),
                Made = vRuns.Count(aRun => aRun.State == LocalRunStates.Succeeded), Asked = Read<LocalComparisonRequest>(vRow.InputsJson).Repeats * LocalSides.All.Count, Choice = vRow.Choice,
                Running = objActive.ContainsKey(vRow.LocalComparisonId),
            });
        }

        return vItems;
    }

    /// <summary>Stops the run that is going and the ones that wait. What is made stays.</summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call; the stop goes on.</param>
    public async Task<LocalComparisonView> StopAsync(Guid aComparisonId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vRow = await OwnRowAsync(aComparisonId, aUserId, aCancellationToken).ConfigureAwait(false);
        if (objActive.TryGetValue(aComparisonId, out var vActive))
        {
            await vActive.Stop.CancelAsync().ConfigureAwait(false);
            if (vActive.JobId is { } vJobId)
            {
                await Generation.CancelAsync(vJobId, aUserId, aCancellationToken).ConfigureAwait(false);
            }

            await vActive.Ended.Task.WaitAsync(aCancellationToken).ConfigureAwait(false);
        }

        return await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>Makes the results again that one side does not have. The other side, and every result that is there, stay.</summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aSide">A or B.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels starting.</param>
    public async Task<LocalComparisonView> RetryAsync(Guid aComparisonId, string aSide, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vRow = await OwnRowAsync(aComparisonId, aUserId, aCancellationToken).ConfigureAwait(false);
        await objOneChange.WaitAsync(aCancellationToken).ConfigureAwait(false);
        try
        {
            var vView = await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false);
            if (vView.Running)
            {
                throw Fails(StudioErrorCode.InUse, "This comparison is still being made. Stop it first, or wait.");
            }

            if (vView.Sides.FirstOrDefault(aItem => aItem.Side == aSide) is not { CanRetry: true } vSide)
            {
                throw Fails(StudioErrorCode.InvalidRequest, "This side has all its results, so there is nothing to make again.");
            }

            var vKept = Read<List<KeptSide>>(vRow.VersionsJson)[aSide == LocalSides.A ? 0 : 1];
            var vCheck = await Generation.CheckAsync(RequestOf(vView.Inputs, vKept, Guid.NewGuid()), aUserId, aCancellationToken).ConfigureAwait(false);
            if (!vCheck.CanRun)
            {
                throw new StudioContractException(vCheck.Problems.FirstOrDefault() ?? new StudioError(StudioErrorCode.Unknown, "This version cannot run now."));
            }

            var vMissing = vView.Inputs.Repeats - vSide.Runs.Count(aRun => aRun.State == LocalRunStates.Succeeded);
            var vLast = vSide.Runs.Max(aRun => aRun.Number);
            var vActive = objActive[aComparisonId] = new Active();
            try
            {
                await objStore.AddLocalRunsAsync(Enumerable.Range(vLast + 1, vMissing).Select(aNumber => NewRun(aComparisonId, aSide, aNumber)).ToList(), aCancellationToken).ConfigureAwait(false);
            }
            catch
            {
                objActive.TryRemove(aComparisonId, out _);
                throw;
            }

            _ = Task.Run(() => RunAsync(vRow, vActive), CancellationToken.None);
            return await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false);
        }
        finally
        {
            objOneChange.Release();
        }
    }

    /// <summary>Keeps which result the user likes better and what they wrote. It changes no time and no result.</summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aOpinion">The choice and the notes.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    public async Task<LocalComparisonView> SetOpinionAsync(Guid aComparisonId, LocalOpinion aOpinion, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vRow = await OwnRowAsync(aComparisonId, aUserId, aCancellationToken).ConfigureAwait(false);
        var vKept = new LocalOpinion { Choice = aOpinion.Choice, NoteA = Clean(aOpinion.NoteA), NoteB = Clean(aOpinion.NoteB) };
        if (vKept.Choice is not (null or LocalSides.A or LocalSides.B or "Same") || vKept.NoteA?.Length > LongestNote || vKept.NoteB?.Length > LongestNote)
        {
            throw Fails(StudioErrorCode.InvalidRequest, $"Choose A, B or the same, and keep each note under {LongestNote} letters.");
        }

        await objStore.SetLocalOpinionAsync(aComparisonId, aUserId, vKept, aCancellationToken).ConfigureAwait(false);
        (vRow.Choice, vRow.NoteA, vRow.NoteB) = (vKept.Choice, vKept.NoteA, vKept.NoteB);
        return await ViewAsync(vRow, aCancellationToken).ConfigureAwait(false);
    }

    // ---- the plan ----

    private async Task<(LocalComparisonPlan Plan, List<KeptSide> Sides)> PlanAsync(LocalComparisonRequest aRequest, string aUserId, CancellationToken aCancellationToken)
    {
        _ = Generation;
        var vFrozen = aRequest with { Prompt = aRequest.Prompt.Trim(), PlanId = null };
        var vProblems = WrongIn(vFrozen);
        vFrozen = vFrozen with { References = await FreezeReferencesAsync(vFrozen.References, aUserId, vProblems, aCancellationToken).ConfigureAwait(false) };
        if (vProblems.Count > 0)
        {
            return (new LocalComparisonPlan { Problems = vProblems, Frozen = vFrozen }, []);
        }

        var vVersions = new[] { await VersionAsync(vFrozen, vFrozen.VersionA, aCancellationToken).ConfigureAwait(false), await VersionAsync(vFrozen, vFrozen.VersionB, aCancellationToken).ConfigureAwait(false) };
        if (vFrozen.Seed is null && vVersions.Any(aVersion => aVersion.Kept.TakesSeed))
        {
            vFrozen = vFrozen with { Seed = Random.Shared.Next(1, int.MaxValue) };
        }

        var vChecks = new List<StudioGenerationCheck>();
        foreach (var (vKept, vProblem) in vVersions)
        {
            vChecks.Add(vProblem is not null ? new StudioGenerationCheck { Problems = [vProblem] } : await CheckSideAsync(vFrozen, vKept, aUserId, aCancellationToken).ConfigureAwait(false));
        }

        var vPlans = LocalSides.All.Select((aSide, aIndex) => new LocalSidePlan
        {
            Side = aSide, Version = vVersions[aIndex].Kept.Version, TakesSeed = vVersions[aIndex].Kept.TakesSeed, CanRun = vChecks[aIndex].CanRun, Problems = vChecks[aIndex].Problems, EffectiveSettings = vChecks[aIndex].EffectiveSettings,
        }).ToArray();
        var vPlanId = Digest(Encoding.UTF8.GetBytes(Write(new
        {
            vFrozen.Task, vFrozen.VersionA, vFrozen.VersionB, vFrozen.Prompt, vFrozen.References, vFrozen.Seed, vFrozen.Settings, vFrozen.Repeats, Uses = vPlans.Select(aSide => new { aSide.TakesSeed, aSide.EffectiveSettings }),
        })));
        return (new LocalComparisonPlan
        {
            PlanId = vPlanId, CanRun = vPlans.All(aSide => aSide.CanRun), Frozen = vFrozen with { PlanId = vPlanId }, Sides = vPlans,
            Settings = AssetComparer.SideBySide(vFrozen, (vPlans[0], vChecks[0].Differences), (vPlans[1], vChecks[1].Differences)), WorkAhead = objQueue?.GetEntries(aUserId).Count ?? 0,
        }, vVersions.Select(aVersion => aVersion.Kept).ToList());
    }

    private static List<StudioError> WrongIn(LocalComparisonRequest aRequest)
    {
        var vLine = aRequest switch
        {
            { Task: not (GenerationTaskType.TextToImage or GenerationTaskType.ImageToImage or GenerationTaskType.TextToVideo or GenerationTaskType.ImageToVideo) } => "Only pictures and clips can be compared here.",
            { VersionA: "" } or { VersionB: "" } => "Choose two versions.",
            _ when aRequest.VersionA == aRequest.VersionB => "Choose two different versions.",
            { Prompt: "" } => "Write what to make first.",
            { Repeats: < 1 or > MostRepeats } => $"Choose 1 to {MostRepeats} runs for each version.",
            _ => null,
        };
        return vLine is null ? [] : [new StudioError(StudioErrorCode.InvalidRequest, vLine)];
    }

    /// <summary>Fixes the very bytes of each reference, so both sides, and a retry on another day, use the same ones or are refused.</summary>
    private async Task<List<StudioAssetReference>> FreezeReferencesAsync(IEnumerable<StudioAssetReference> aReferences, string aUserId, List<StudioError> aProblems, CancellationToken aCancellationToken)
    {
        var vFrozen = new List<StudioAssetReference>();
        foreach (var vReference in aReferences)
        {
            var vAsset = await objAssets.GetAsync(vReference.AssetId, aUserId, aCancellationToken).ConfigureAwait(false);
            if (vAsset is null || !File.Exists(vAsset.StoragePath))
            {
                aProblems.Add(new StudioError(StudioErrorCode.NotFound, "The picture or clip to start from is not in your library any more."));
                continue;
            }

            await using var vFile = File.OpenRead(vAsset.StoragePath);
            var vDigest = Convert.ToHexStringLower(await SHA256.HashDataAsync(vFile, aCancellationToken).ConfigureAwait(false));
            if (vReference.Sha256 is { Length: > 0 } vKnown && !string.Equals(vKnown, vDigest, StringComparison.OrdinalIgnoreCase))
            {
                aProblems.Add(new StudioError(StudioErrorCode.BytesChanged, "The picture or clip to start from changed. Choose it again."));
            }

            vFrozen.Add(vReference with { Sha256 = vDigest });
        }

        return vFrozen;
    }

    private async Task<(KeptSide Kept, StudioError? Problem)> VersionAsync(LocalComparisonRequest aRequest, string aVersionId, CancellationToken aCancellationToken)
    {
        try
        {
            var vVersion = await Library.GetVersionAsync(aVersionId, aCancellationToken).ConfigureAwait(false);
            var vKept = new KeptSide(StampOf(vVersion), vVersion.Tasks.FirstOrDefault(aTask => aTask.Task == aRequest.Task)?.TakesSeed ?? false);
            var vKind = KindOf(aRequest.Task) == ComparisonKinds.Video ? StudioModelKind.Video : StudioModelKind.Picture;
            return (vKept, vVersion.Kind == vKind ? null : new StudioError(StudioErrorCode.InvalidRequest, $"{vVersion.ModelName} does not make this kind of result."));
        }
        catch (StudioContractException vException)
        {
            return (new KeptSide(new LocalVersionStamp { VersionId = aVersionId }, false), vException.Error);
        }
    }

    private async Task<StudioGenerationCheck> CheckSideAsync(LocalComparisonRequest aFrozen, KeptSide aSide, string aUserId, CancellationToken aCancellationToken)
    {
        try
        {
            var vCheck = await Generation.CheckAsync(RequestOf(aFrozen, aSide, Guid.NewGuid()), aUserId, aCancellationToken).ConfigureAwait(false);
            return vCheck.CanRun || vCheck.Problems.Count > 0 ? vCheck : vCheck with { Problems = [new StudioError(StudioErrorCode.Unknown, "This version cannot run now.")] };
        }
        catch (StudioContractException vException)
        {
            return new StudioGenerationCheck { Problems = [vException.Error] };
        }
    }

    /// <summary>The one place a request is built. Only the version, and the seed for a version that takes none, can differ between the sides.</summary>
    private static StudioGenerationRequest RequestOf(LocalComparisonRequest aInputs, KeptSide aSide, Guid aRequestId) => new()
    {
        RequestId = aRequestId, Task = aInputs.Task, ModelVersionId = aSide.Version.VersionId, Prompt = aInputs.Prompt, References = aInputs.References.Select(aReference => aReference with { }).ToList(),
        Seed = aSide.TakesSeed ? aInputs.Seed : null, Settings = aInputs.Settings with { Adapters = [.. aInputs.Settings.Adapters], Extra = new(aInputs.Settings.Extra) }, Label = $"Compare: {NameOf(aSide.Version)}",
    };

    // ---- the runs ----

    private async Task RunAsync(LocalComparisonRow aRow, Active aActive)
    {
        var vHasTurn = false;
        try
        {
            await objOneComparison.WaitAsync(aActive.Stop.Token).ConfigureAwait(false);
            vHasTurn = true;
            var vInputs = Read<LocalComparisonRequest>(aRow.InputsJson);
            var vSides = Read<List<KeptSide>>(aRow.VersionsJson);
            var vRuns = (await objStore.LocalRunsAsync(aRow.LocalComparisonId).ConfigureAwait(false)).Where(aRun => !LocalRunStates.IsOver(aRun.State)).ToList();
            foreach (var vSide in LocalSides.All)
            {
                LocalComparisonRunRow? vFailed = null;
                foreach (var vRun in vRuns.Where(aRun => aRun.Side == vSide))
                {
                    aActive.Stop.Token.ThrowIfCancellationRequested();
                    if (vFailed is not null)
                    {
                        await EndAsync(vRun, LocalRunStates.Cancelled, $"Not made, because run {vFailed.RunNumber} of this side did not work.").ConfigureAwait(false);
                    }
                    else if (!await MakeAsync(aRow, vRun, RequestOf(vInputs, vSides[vSide == LocalSides.A ? 0 : 1], vRun.RequestId), aActive).ConfigureAwait(false))
                    {
                        vFailed = vRun;
                    }
                }
            }
        }
        catch (OperationCanceledException) when (aActive.Stop.IsCancellationRequested)
        {
            // The user stopped it; what waits is marked below.
        }
        catch (Exception vException)
        {
            objLogger.LogError(vException, "Comparison {Comparison} ended early", aRow.LocalComparisonId);
        }
        finally
        {
            await EndTheRestAsync(aRow.LocalComparisonId, aActive.Stop.IsCancellationRequested).ConfigureAwait(false);
            objActive.TryRemove(aRow.LocalComparisonId, out _);
            if (vHasTurn)
            {
                objOneComparison.Release();
            }

            aActive.Ended.TrySetResult();
        }
    }

    private async Task EndTheRestAsync(Guid aComparisonId, bool aStopped)
    {
        try
        {
            foreach (var vRun in (await objStore.LocalRunsAsync(aComparisonId).ConfigureAwait(false)).Where(aRun => !LocalRunStates.IsOver(aRun.State)))
            {
                await EndAsync(vRun, aStopped ? LocalRunStates.Cancelled : LocalRunStates.Failed, aStopped ? "You stopped it." : "TrStudio could not go on with this comparison.").ConfigureAwait(false);
            }
        }
        catch (Exception vException)
        {
            objLogger.LogError(vException, "The end of comparison {Comparison} could not be kept", aComparisonId);
        }
    }

    /// <summary>Makes one run, or goes on following a job that lives. True when there is a result of the version that was asked.</summary>
    private async Task<bool> MakeAsync(LocalComparisonRow aRow, LocalComparisonRunRow aRun, StudioGenerationRequest aRequest, Active aActive)
    {
        try
        {
            if (aRun.JobId is null)
            {
                Take(aRun, await Generation.StartAsync(aRequest, aRow.UserId, CancellationToken.None).ConfigureAwait(false));
                await objStore.UpdateLocalRunAsync(aRun).ConfigureAwait(false);
            }

            // Stop sets its mark first and reads the job second; this is the other way round, so one of the two always ends the job.
            aActive.JobId = aRun.JobId;
            if (aActive.Stop.IsCancellationRequested)
            {
                await Generation.CancelAsync(aRun.JobId!.Value, aRow.UserId).ConfigureAwait(false);
            }

            await foreach (var vEvent in Generation.WatchAsync(aRun.JobId!.Value, aRow.UserId).ConfigureAwait(false))
            {
                aActive.Live[aRun.LocalComparisonRunId] = vEvent.Job;
                if (!vEvent.IsLast && StateOf(vEvent.Job.State) != aRun.State)
                {
                    Take(aRun, vEvent.Job);
                    await objStore.UpdateLocalRunAsync(aRun).ConfigureAwait(false);
                }
                else if (vEvent.IsLast)
                {
                    await TakeEndAsync(aRow.Kind, aRun, vEvent.Job, aRequest.ModelVersionId, aActive.Stop.IsCancellationRequested).ConfigureAwait(false);
                }
            }

            if (!LocalRunStates.IsOver(aRun.State))
            {
                await EndAsync(aRun, LocalRunStates.Failed, "The job ended without saying how.").ConfigureAwait(false);
            }
        }
        catch (StudioContractException vException)
        {
            await EndAsync(aRun, LocalRunStates.Failed, vException.Error.Message).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            // One side's trouble never takes the other side with it.
            objLogger.LogError(vException, "Run {Run} of comparison {Comparison} ended early", aRun.LocalComparisonRunId, aRow.LocalComparisonId);
            await EndAsync(aRun, LocalRunStates.Failed, "TrStudio could not make this one.").ConfigureAwait(false);
        }
        finally
        {
            aActive.JobId = null;
        }

        return aRun.State == LocalRunStates.Succeeded;
    }

    private async Task TakeEndAsync(string aKind, LocalComparisonRunRow aRun, StudioGenerationJob aJob, string aVersionId, bool aStopped)
    {
        aRun.JobJson = Write(aJob);
        var vAsset = aJob.Results.FirstOrDefault(aResult => aResult.Kind == (aKind == ComparisonKinds.Video ? "video" : "image"));
        var (vState, vMessage) = aJob switch
        {
            _ when aJob.ModelVersionId != aVersionId => (LocalRunStates.Failed, "The result came from another version than the one you chose, so it is not used."),
            { State: JobState.Succeeded } => vAsset is null ? (LocalRunStates.Failed, "The job ended without a result.") : (LocalRunStates.Succeeded, null),
            { State: JobState.Cancelled } => (LocalRunStates.Cancelled, aStopped ? "You stopped it." : "It was stopped."),
            _ => (LocalRunStates.Failed, aJob.Error?.Message ?? "It was not made."),
        };
        aRun.AssetId = vState == LocalRunStates.Succeeded ? vAsset!.AssetId : null;
        await EndAsync(aRun, vState, vMessage).ConfigureAwait(false);
    }

    private static void Take(LocalComparisonRunRow aRun, StudioGenerationJob aJob)
    {
        aRun.JobId = aJob.JobId;
        aRun.JobJson = Write(aJob);
        aRun.State = StateOf(aJob.State);
    }

    // An ended job is taken by its last event alone, so until then a run is still queued or running.
    private static string StateOf(JobState aState) => aState is JobState.Pending or JobState.Queued ? LocalRunStates.Queued : LocalRunStates.Running;

    private async Task EndAsync(LocalComparisonRunRow aRun, string aState, string? aMessage)
    {
        (aRun.State, aRun.Message, aRun.EndedUtc) = (aState, aMessage, DateTime.UtcNow);
        await objStore.UpdateLocalRunAsync(aRun).ConfigureAwait(false);
    }

    /// <summary>After a restart nothing follows an unfinished comparison: a job that ended is taken, one that lives is followed again, the rest is said to be interrupted.</summary>
    private async Task<List<LocalComparisonRunRow>> PickUpAsync(LocalComparisonRow aRow, List<LocalComparisonRunRow> aRuns, CancellationToken aCancellationToken)
    {
        var vActive = new Active();
        if (!objActive.TryAdd(aRow.LocalComparisonId, vActive))
        {
            return aRuns;
        }

        try
        {
            if (await PickUpEndedAsync(aRow, aRuns, aCancellationToken).ConfigureAwait(false))
            {
                _ = Task.Run(() => RunAsync(aRow, vActive), CancellationToken.None);
                return aRuns;
            }
        }
        catch
        {
            objActive.TryRemove(aRow.LocalComparisonId, out _);
            vActive.Ended.TrySetResult();
            throw;
        }

        objActive.TryRemove(aRow.LocalComparisonId, out _);
        vActive.Ended.TrySetResult();
        return aRuns;
    }

    /// <summary>Takes what ended while nobody followed it. True when a job still lives; else the runs without an end are marked as interrupted.</summary>
    private async Task<bool> PickUpEndedAsync(LocalComparisonRow aRow, List<LocalComparisonRunRow> aRuns, CancellationToken aCancellationToken)
    {
        var vLives = false;
        var vSides = Read<List<KeptSide>>(aRow.VersionsJson);
        foreach (var vRun in aRuns.Where(aRun => !LocalRunStates.IsOver(aRun.State) && aRun.JobId is not null))
        {
            var vJob = await FindJobAsync(vRun.JobId!.Value, aRow.UserId, aCancellationToken).ConfigureAwait(false);
            vLives |= vJob is { IsOver: false };
            if (vJob is { IsOver: true })
            {
                await TakeEndAsync(aRow.Kind, vRun, vJob, vSides[vRun.Side == LocalSides.A ? 0 : 1].Version.VersionId, false).ConfigureAwait(false);
            }
        }

        foreach (var vRun in aRuns.Where(aRun => !vLives && !LocalRunStates.IsOver(aRun.State)))
        {
            await EndAsync(vRun, LocalRunStates.Interrupted, "TrStudio closed before this was made.").ConfigureAwait(false);
        }

        return vLives;
    }

    private async Task<StudioGenerationJob?> FindJobAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken)
    {
        try
        {
            return objGeneration is null ? null : await objGeneration.GetAsync(aJobId, aUserId, aCancellationToken).ConfigureAwait(false);
        }
        catch (StudioContractException)
        {
            return null;
        }
    }

    // ---- saved results ----

    private async Task<(LocalVersionStamp Version, LocalComparisonRunRow Run, Dictionary<string, string> Values)> SavedSideAsync(Guid aComparisonId, string aSide, GeneratedAsset aAsset, string aUserId, CancellationToken aCancellationToken)
    {
        var vRun = NewRun(aComparisonId, aSide, 1);
        (vRun.State, vRun.JobId, vRun.AssetId, vRun.AskedUtc, vRun.EndedUtc) = (LocalRunStates.Succeeded, aAsset.JobId, aAsset.AssetId, aAsset.CreatedUtc, aAsset.CreatedUtc);
        if (await objStore.FindLocalRunByAssetAsync(aAsset.AssetId, aUserId, aCancellationToken).ConfigureAwait(false) is { JobJson: not null } vMeasured
            && await objStore.GetLocalAsync(vMeasured.LocalComparisonId, aUserId, aCancellationToken).ConfigureAwait(false) is { } vFrom)
        {
            var vMade = Read<StudioGenerationJob>(vMeasured.JobJson);
            (vRun.JobJson, vRun.AskedUtc, vRun.EndedUtc) = (vMeasured.JobJson, vMeasured.AskedUtc, vMeasured.EndedUtc);
            return (Read<List<KeptSide>>(vFrom.VersionsJson)[vMeasured.Side == LocalSides.A ? 0 : 1].Version, vRun, AssetComparer.Values(Read<LocalComparisonRequest>(vFrom.InputsJson), vMade.EffectiveSettings, vMade.SeedUsed is not null));
        }

        // Only what is known about it is said; every measurement that is not kept stays empty.
        var vJob = await FindJobAsync(aAsset.JobId, aUserId, aCancellationToken).ConfigureAwait(false) ?? new StudioGenerationJob
        {
            JobId = aAsset.JobId, State = JobState.Succeeded, SeedUsed = aAsset.SeedUsed, CreatedUtc = aAsset.CreatedUtc, EndedUtc = aAsset.CreatedUtc,
            Results = [new StudioResultAsset { AssetId = aAsset.AssetId, Kind = aAsset.Kind, Width = aAsset.Width, Height = aAsset.Height, Seconds = AssetResponse.ReadDurationSeconds(aAsset.ProvenanceJson) }],
        };
        vRun.JobJson = Write(vJob);
        vRun.LoggedSeconds = (await objLog.ListByJobsAsync([aAsset.JobId], aUserId, aCancellationToken).ConfigureAwait(false)).FirstOrDefault()?.DurationMs / 1000d;
        return (await StampOfSavedAsync(vJob.ModelVersionId, aAsset, aCancellationToken).ConfigureAwait(false), vRun, AssetComparer.Values(aAsset));
    }

    private async Task<LocalVersionStamp> StampOfSavedAsync(string aVersionId, GeneratedAsset aAsset, CancellationToken aCancellationToken)
    {
        try
        {
            if (aVersionId.Length > 0 && objLibrary is not null)
            {
                return StampOf(await objLibrary.GetVersionAsync(aVersionId, aCancellationToken).ConfigureAwait(false));
            }
        }
        catch (StudioContractException)
        {
            // The version is gone from the catalogue; its id still says which one it was.
        }

        return new LocalVersionStamp { VersionId = aVersionId, ModelId = aAsset.ModelId, ModelName = aAsset.ModelId };
    }

    private async Task<GeneratedAsset> OwnAssetAsync(Guid aAssetId, string aUserId, CancellationToken aCancellationToken)
        => await objAssets.GetAsync(aAssetId, aUserId, aCancellationToken).ConfigureAwait(false) ?? throw Fails(StudioErrorCode.NotFound, "That result is not in your library.");

    // ---- the view ----

    private async Task<LocalComparisonView> ViewAsync(LocalComparisonRow aRow, CancellationToken aCancellationToken)
    {
        var vRuns = await objStore.LocalRunsAsync(aRow.LocalComparisonId, aCancellationToken).ConfigureAwait(false);
        if (vRuns.Any(aRun => !LocalRunStates.IsOver(aRun.State)) && !objActive.ContainsKey(aRow.LocalComparisonId))
        {
            // It may have ended between the two looks, so it is read once more before anything is picked up.
            vRuns = await objStore.LocalRunsAsync(aRow.LocalComparisonId, aCancellationToken).ConfigureAwait(false);
            vRuns = vRuns.All(aRun => LocalRunStates.IsOver(aRun.State)) ? vRuns : await PickUpAsync(aRow, vRuns, aCancellationToken).ConfigureAwait(false);
        }

        var vInputs = Read<LocalComparisonRequest>(aRow.InputsJson);
        var vSettings = Read<List<ComparedSetting>>(aRow.SettingsJson);
        var vVersions = Read<List<KeptSide>>(aRow.VersionsJson);
        var vRunning = vRuns.Any(aRun => !LocalRunStates.IsOver(aRun.State));
        var vSides = new List<LocalSideView>();
        for (var vIndex = 0; vIndex < LocalSides.All.Count; vIndex++)
        {
            var vSide = LocalSides.All[vIndex];
            var vViews = new List<LocalRunView>();
            foreach (var vRun in vRuns.Where(aRun => aRun.Side == vSide))
            {
                vViews.Add(await ViewOfAsync(aRow, vRun, aCancellationToken).ConfigureAwait(false));
            }

            var vDone = vViews.Where(aRun => aRun.State == LocalRunStates.Succeeded).ToArray();
            vSides.Add(new LocalSideView
            {
                Side = vSide, Version = vVersions[vIndex].Version, Runs = vViews, Times = ComparisonTimes.Summarise(vDone.Select(aRun => aRun.Job!.Measurements)), Note = vSide == LocalSides.A ? aRow.NoteA : aRow.NoteB,
                CanRetry = aRow.Source == LocalComparisonSources.Runs && !vRunning && vDone.Length < vInputs.Repeats,
            });
        }

        return new LocalComparisonView
        {
            ComparisonId = aRow.LocalComparisonId, Kind = aRow.Kind, Source = aRow.Source, CreatedUtc = aRow.CreatedUtc, Inputs = vInputs, Settings = vSettings, Sides = vSides, Running = vRunning, Choice = aRow.Choice,
            Mismatches = aRow.Source == LocalComparisonSources.SavedResults ? AssetComparer.Mismatches(vSettings) : [],
            Used = aRow.Source == LocalComparisonSources.Runs ? AssetComparer.Used(vInputs, vSettings, FirstResult(vSides[0]), FirstResult(vSides[1])) : [],
        };
    }

    private static StudioGenerationJob? FirstResult(LocalSideView aSide) => aSide.Runs.FirstOrDefault(aRun => aRun.State == LocalRunStates.Succeeded)?.Job;

    private async Task<LocalRunView> ViewOfAsync(LocalComparisonRow aRow, LocalComparisonRunRow aRun, CancellationToken aCancellationToken)
    {
        // The kept job is right once a run has ended; before that the followed one knows the progress and the place in the queue.
        var vLive = !LocalRunStates.IsOver(aRun.State) && objActive.TryGetValue(aRow.LocalComparisonId, out var vActive) ? vActive.Live.GetValueOrDefault(aRun.LocalComparisonRunId) : null;
        return new LocalRunView
        {
            RunId = aRun.LocalComparisonRunId, Number = aRun.RunNumber, State = aRun.State, Message = aRun.Message, Job = vLive ?? (aRun.JobJson is null ? null : Read<StudioGenerationJob>(aRun.JobJson)),
            LoggedSeconds = aRun.LoggedSeconds, AskedUtc = aRun.AskedUtc, EndedUtc = aRun.EndedUtc,
            ResultIsHere = aRun.AssetId is { } vAssetId && await objAssets.GetAsync(vAssetId, aRow.UserId, aCancellationToken).ConfigureAwait(false) is not null,
        };
    }

    private async Task<LocalComparisonRow> OwnRowAsync(Guid aComparisonId, string aUserId, CancellationToken aCancellationToken)
    {
        await EnsureTablesAsync(aCancellationToken).ConfigureAwait(false);
        return await objStore.GetLocalAsync(aComparisonId, aUserId, aCancellationToken).ConfigureAwait(false) ?? throw Fails(StudioErrorCode.NotFound, "That comparison was not found.");
    }

    private async Task EnsureTablesAsync(CancellationToken aCancellationToken)
    {
        if (!await objStore.HasLocalTablesAsync(aCancellationToken).ConfigureAwait(false))
        {
            throw NotThere();
        }
    }

    private static LocalComparisonRunRow NewRun(Guid aComparisonId, string aSide, int aNumber) => new()
    {
        LocalComparisonRunId = Guid.NewGuid(), LocalComparisonId = aComparisonId, Side = aSide, RunNumber = aNumber, RequestId = Guid.NewGuid(), AskedUtc = DateTime.UtcNow,
    };

    private static LocalVersionStamp StampOf(StudioModelVersion aVersion) => new()
    {
        VersionId = aVersion.VersionId, ModelId = aVersion.ModelId, ModelName = aVersion.ModelName, VersionName = aVersion.VersionName, Engine = aVersion.Engine, Format = aVersion.Format,
        SourceRevision = aVersion.SourceRevision, SizeBytes = aVersion.SizeBytes,
    };

    private static string NameOf(LocalVersionStamp aVersion) => aVersion.VersionName.Length == 0 ? aVersion.ModelName : $"{aVersion.ModelName}, {aVersion.VersionName}";

    private static string KindOf(GenerationTaskType aTask) => aTask is GenerationTaskType.TextToVideo or GenerationTaskType.ImageToVideo ? ComparisonKinds.Video : ComparisonKinds.Pictures;

    private static string? Clean(string? aText) => string.IsNullOrWhiteSpace(aText) ? null : aText.Trim();

    private static string Digest(byte[] aBytes) => Convert.ToHexStringLower(SHA256.HashData(aBytes));

    private static string Write<T>(T aValue) => JsonSerializer.Serialize(aValue, Json);

    private static T Read<T>(string aText) => JsonSerializer.Deserialize<T>(aText, Json)!;

    private static StudioContractException Fails(StudioErrorCode aCode, string aMessage) => new(new StudioError(aCode, aMessage));

    private static StudioContractException NotThere() => Fails(StudioErrorCode.NotAvailable, "Comparing two versions on this Mac is not ready in this copy of TrStudio.");

    /// <summary>A version as it was, and whether it takes the seed.</summary>
    private sealed record KeptSide(LocalVersionStamp Version, bool TakesSeed);

    /// <summary>A comparison that is being made now.</summary>
    private sealed class Active
    {
        private Guid? objJobId;

        /// <summary>The user's stop.</summary>
        public CancellationTokenSource Stop { get; } = new();

        /// <summary>Done when nothing of it runs any more.</summary>
        public TaskCompletionSource Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The jobs as they stand now, by run.</summary>
        public ConcurrentDictionary<Guid, StudioGenerationJob> Live { get; } = new();

        /// <summary>The job that is going.</summary>
        public Guid? JobId
        {
            get
            {
                lock (Live)
                {
                    return objJobId;
                }
            }

            set
            {
                lock (Live)
                {
                    objJobId = value;
                }
            }
        }
    }
}
