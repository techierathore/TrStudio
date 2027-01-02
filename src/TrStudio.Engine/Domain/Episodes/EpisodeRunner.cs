using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Domain.Cost;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Domain.Video;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// Makes episodes in the background inside the app (BRD-260 to BRD-268). For each run, in order: one
/// reference picture per character of the series (made once, kept for every part); then every call not yet
/// finished, through the same job pipeline as the studios (so the monthly money limit and Venice's price
/// apply); a failed call is sent once more, then left out with a note; then the clips are joined with the
/// hook and closing cards into one MP4 written to the output folder with a title and description file.
/// Every call's state is stored as it changes, so a stop, an error, the money limit or closing the app
/// loses nothing: the next press of Make episode carries on from the first unfinished call. A call whose
/// job is still known is looked at before anything is sent again, so a finished call is never paid twice.
/// </summary>
public sealed partial class EpisodeRunner : IHostedService, IAsyncDisposable
{
    private static readonly JsonSerializerOptions cJson = new(JsonSerializerDefaults.Web);

    private readonly IServiceProvider objServices;
    private readonly IEpisodeRepository objRepository;
    private readonly IJobOrchestrator objOrchestrator;
    private readonly IAssetRepository objAssets;
    private readonly IConfiguration objConfiguration;
    private readonly ILogger<EpisodeRunner> objLogger;
    private readonly CancellationTokenSource objStopping = new();
    private readonly ConcurrentDictionary<string, (Task Work, CancellationTokenSource Stop)> objRunning = new();
    private int objDisposed;

    /// <summary>Initialises the runner.</summary>
    public EpisodeRunner(
        IServiceProvider aServices,
        IEpisodeRepository aRepository,
        IJobOrchestrator aOrchestrator,
        IAssetRepository aAssets,
        IConfiguration aConfiguration,
        ILogger<EpisodeRunner> aLogger)
    {
        objServices = aServices;
        objRepository = aRepository;
        objOrchestrator = aOrchestrator;
        objAssets = aAssets;
        objConfiguration = aConfiguration;
        objLogger = aLogger;
    }

    /// <summary>How often a call's job is looked at while it runs.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>How many times a step on one's own computer is made before it is left out (BRD-265: once more after a failure). A paid one is sent once (REQ-NFR-007).</summary>
    public const int MaxAttempts = 2;

    /// <inheritdoc />
    public Task StartAsync(CancellationToken aCancellationToken)
        => objRepository.StopUnfinishedAsync("Stopped when the app was closed. Press Make episode to carry on; finished shots are kept.", aCancellationToken);

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken aCancellationToken)
    {
        if (Volatile.Read(ref objDisposed) == 1)
        {
            return;
        }

        await objStopping.CancelAsync().ConfigureAwait(false);
        try
        {
            await Task.WhenAll(objRunning.Values.Select(aEntry => aEntry.Work)).WaitAsync(TimeSpan.FromSeconds(5), aCancellationToken).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Closing: the run is stopped with the process and carried on next time.
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await StopAsync(CancellationToken.None).ConfigureAwait(false);
        if (Interlocked.Exchange(ref objDisposed, 1) == 0)
        {
            objStopping.Dispose();
        }
    }

    /// <summary>Whether an episode is being made for this user.</summary>
    /// <param name="aUserId">The user.</param>
    /// <returns>True while one is being made.</returns>
    public bool IsBusy(string aUserId) => objRunning.TryGetValue(aUserId, out var vEntry) && !vEntry.Work.IsCompleted;

    /// <summary>Stops the user's episode after the call in flight is let go (it is kept if it finishes).</summary>
    /// <param name="aUserId">The user.</param>
    /// <returns>Whether something was running.</returns>
    public bool Stop(string aUserId)
    {
        if (!objRunning.TryGetValue(aUserId, out var vEntry) || vEntry.Work.IsCompleted)
        {
            return false;
        }

        vEntry.Stop.Cancel();
        return true;
    }

    /// <summary>Waits until every running episode has ended (tests and shutdown).</summary>
    /// <returns>A task.</returns>
    public Task IdleAsync() => Task.WhenAll(objRunning.Values.Select(aEntry => aEntry.Work));

    /// <summary>Makes the runs one after another (a folder of parts, BRD-267).</summary>
    /// <param name="aRunIds">The runs, in order.</param>
    /// <param name="aUserId">The owner.</param>
    public void Enqueue(IReadOnlyList<Guid> aRunIds, string aUserId)
    {
        var vStop = CancellationTokenSource.CreateLinkedTokenSource(objStopping.Token);
        var vWork = Task.Run(async () =>
        {
            try
            {
                foreach (var vRunId in aRunIds)
                {
                    var vEnded = await RunAsync(vRunId, aUserId, vStop.Token).ConfigureAwait(false);
                    if (!vEnded)
                    {
                        break;
                    }
                }
            }
            finally
            {
                vStop.Dispose();
            }
        });
        objRunning[aUserId] = (vWork, vStop);
    }

    /// <summary>Makes one run. Returns false when the run stopped (so the next part is not started).</summary>
    private async Task<bool> RunAsync(Guid aRunId, string aUserId, CancellationToken aStop)
    {
        var vRun = await objRepository.GetAsync(aRunId, aUserId, CancellationToken.None).ConfigureAwait(false);
        if (vRun is null)
        {
            return true;
        }

        vRun.StartedUtc = DateTime.UtcNow;
        vRun.FinishedUtc = null;
        // This Mac's own engines need no ComfyUI server, so none is looked up for such a run.
        var vRunServer = LocalEpisodeMaker.OnThisMac(vRun) ? null : await ReadRunServerAsync(vRun.EpisodeRunId).ConfigureAwait(false);
        using var vServerScope = vRunServer is null ? null : ComfyServerScope.Enter(vRunServer);
        try
        {
            var vScript = JsonSerializer.Deserialize<EpisodeScriptFile>(vRun.ScriptJson, cJson)
                ?? throw new InvalidOperationException("The stored script could not be read.");
            var vPart = vScript.Parts[0];
            // Film shots are not a catalogue model (BRD-287): such a run is a Local run with no video model to look up.
            var vFilmShot = LocalEpisodeMaker.IsFilm(vRun);
            var vModel = vFilmShot ? null : await objServices.GetRequiredService<IModelCatalogService>().ListKnownAsync(aStop).ConfigureAwait(false) is { } vKnown
                ? vKnown.FirstOrDefault(aModel => aModel.Id == vRun.VideoModelId) ?? throw new InvalidOperationException("The video model is no longer in TrStudio. Pick another one.")
                : throw new InvalidOperationException("The models could not be read.");

            var vLocal = vFilmShot || vModel!.ProviderKind == ProviderKind.ComfyUi;
            IReadOnlyList<string> vVoiceProblems = Array.Empty<string>();
            if (vLocal)
            {
                // Local (BRD-279 to BRD-284): pictures, voices, shot pictures and clips, one call after another on this Mac.
                vVoiceProblems = await objServices.GetRequiredService<LocalEpisodeMaker>().MakeAsync(vRun, vScript, aStop, TakePlan(vRun.EpisodeRunId)?.OnlyShot).ConfigureAwait(false);
            }
            else
            {
                var vPictures = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
                if (vModel!.TakesReferencePicture || vModel.Task == GenerationTaskType.ImageToVideo)
                {
                    vRun.State = EpisodeStates.Characters;
                    await objRepository.UpdateRunAsync(vRun, CancellationToken.None).ConfigureAwait(false);
                    vPictures = await CharacterPicturesAsync(vRun, vScript, aStop).ConfigureAwait(false);
                }

                vRun.State = EpisodeStates.Running;
                await objRepository.UpdateRunAsync(vRun, CancellationToken.None).ConfigureAwait(false);
                Guid? vLastFrame = null;
                foreach (var vTake in vRun.Takes.OrderBy(aTake => aTake.TakeIndex))
                {
                    aStop.ThrowIfCancellationRequested();
                    if (vTake.State is EpisodeStates.Succeeded or EpisodeStates.Skipped)
                    {
                        continue;
                    }

                    await MakeTakeAsync(vRun, vTake, vModel!, vPictures, vLastFrame, aStop).ConfigureAwait(false);
                    vRun.CostUsd = vRun.Takes.Sum(aTake => aTake.CostUsd) + await CharacterCostAsync(vRun, vScript).ConfigureAwait(false);
                    await objRepository.UpdateRunAsync(vRun, CancellationToken.None).ConfigureAwait(false);
                }
            }

            vRun.State = EpisodeStates.Joining;
            await objRepository.UpdateRunAsync(vRun, CancellationToken.None).ConfigureAwait(false);
            var vMusicNote = await JoinAsync(vRun, vScript, vPart, vLocal, aStop).ConfigureAwait(false);
            var vSkipped = vRun.Takes.Where(aTake => aTake.State == EpisodeStates.Skipped).ToList();
            vRun.State = EpisodeStates.Succeeded;
            vRun.Message = vSkipped.Count == 0 && vVoiceProblems.Count == 0 && vMusicNote is null
                ? null
                : string.Join(" ", new[]
                {
                    vSkipped.Count == 0 ? null : (vLocal ? "Left out after two tries: " : "Left out: ") + string.Join("; ", vSkipped.Select(aTake => $"shot(s) {string.Join(", ", JsonSerializer.Deserialize<List<int>>(aTake.ShotsJson) ?? new List<int>())} — {aTake.Note}")),
                    vVoiceProblems.Count == 0 ? null : LocalEpisodeMaker.ProblemsText(vVoiceProblems),
                    vMusicNote
                }.Where(aPart => aPart is not null));
            vRun.FinishedUtc = DateTime.UtcNow;
            await objRepository.UpdateRunAsync(vRun, CancellationToken.None).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            await EndAsync(vRun, EpisodeStates.Stopped, "Stopped. Press Make episode to carry on from the first unfinished shot; finished shots are kept and not paid for again.").ConfigureAwait(false);
            return false;
        }
        catch (BalanceShortException vException)
        {
            // BRD-275: the call above the balance was not sent; the run pauses here and carries on with the next press.
            await EndAsync(vRun, EpisodeStates.Stopped, "Paused before a call. " + vException.Message + " Finished shots are kept and not paid for again.").ConfigureAwait(false);
            return false;
        }
        catch (SpendCapExceededException vException)
        {
            await EndAsync(vRun, EpisodeStates.Failed, "The money limit was reached: " + vException.Message + " Raise the limit on Account, then press Make episode to carry on; finished shots are kept.").ConfigureAwait(false);
            return false;
        }
        catch (Exception vException)
        {
            objLogger.LogWarning(vException, "Episode {RunId} stopped", aRunId);
            await EndAsync(vRun, EpisodeStates.Failed, "Stopped by an error: " + vException.Message + " Press Make episode to carry on; finished shots are kept.").ConfigureAwait(false);
            return false;
        }
    }

    /// <summary>
    /// REQ-FN-165, REQ-FN-167: reads the server of a run, which is then made inside its scope of the ComfyUI server it was started on (the pictures' jobs, the film shots,
    /// the Local voice and the speech check follow it). A run started from a screen already carries it; one carried on after a restart,
    /// or started by the command, reads it from the run.
    /// </summary>
    private async Task<ComfyServerContext?> ReadRunServerAsync(Guid aRunId)
    {
        if (ComfyServerScope.Current is not null || objServices.GetService<IComfyServerStore>() is not { } vStore)
        {
            return null;
        }

        try
        {
            return await vStore.ResolveAsync(await vStore.GetRunServerAsync(aRunId, CancellationToken.None).ConfigureAwait(false), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            objLogger.LogWarning(vException, "The server of episode {RunId} could not be read", aRunId);
            return null;
        }
    }

    private async Task EndAsync(EpisodeRun aRun, string aState, string aMessage)
    {
        foreach (var vTake in aRun.Takes.Where(aTake => aTake.State == EpisodeStates.Running))
        {
            // The job id stays, so a carried-on run looks at it before sending anything again.
            vTake.State = EpisodeStates.Pending;
            await objRepository.UpdateTakeAsync(vTake, CancellationToken.None).ConfigureAwait(false);
        }

        aRun.State = aState;
        aRun.Message = aMessage;
        aRun.FinishedUtc = DateTime.UtcNow;
        await objRepository.UpdateRunAsync(aRun, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>One picture per character of the series, made once and kept (BRD-260).</summary>
    private async Task<Dictionary<string, Guid>> CharacterPicturesAsync(EpisodeRun aRun, EpisodeScriptFile aScript, CancellationToken aStop)
    {
        var vNames = aRun.Takes.SelectMany(aTake => JsonSerializer.Deserialize<List<string>>(aTake.CharactersJson) ?? new List<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var vPictures = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var vCharacters = objServices.GetRequiredService<TrStudio.Models.Services.ICharacterService>();
        var vPictureService = objServices.GetRequiredService<CharacterPictureService>();
        foreach (var vName in vNames)
        {
            aStop.ThrowIfCancellationRequested();
            var vInfo = aScript.Characters.FirstOrDefault(aCharacter => string.Equals(aCharacter.Name, vName, StringComparison.OrdinalIgnoreCase));
            if (vInfo is null || vInfo.Look.Length == 0)
            {
                continue;
            }

            var vStored = await objRepository.GetCharacterAsync(aRun.SeriesKey, vInfo.Name, aRun.UserId, aStop).ConfigureAwait(false);
            if (vStored?.PictureAssetId is { } vKept && await objAssets.GetAsync(vKept, aRun.UserId, aStop).ConfigureAwait(false) is not null)
            {
                vPictures[vInfo.Name] = vKept;
                continue;
            }

            var vStyle = string.IsNullOrWhiteSpace(aRun.StyleText) ? string.Empty : " " + aRun.StyleText.Trim().TrimEnd('.') + ".";
            var vCharacterId = vStored?.CharacterId;
            if (vCharacterId is null || await vCharacters.GetAsync(vCharacterId.Value, aRun.UserId, aStop).ConfigureAwait(false) is null)
            {
                var vCreated = await vCharacters.CreateAsync(new CharacterUpsertRequest
                {
                    Name = $"{vInfo.Name} ({aRun.Title})",
                    Description = $"{vInfo.Look.TrimEnd('.')}. Front-facing portrait, head and shoulders, face fully visible, plain light background, soft even light.{vStyle}",
                    Realism = CharacterRealism.Photoreal,
                    IsAdult = true
                }, aRun.UserId, aStop).ConfigureAwait(false);
                vCharacterId = vCreated.CharacterId;
            }

            var vStarted = await vPictureService.StartAsync(vCharacterId.Value, aRun.PictureModelId, aRun.UserId, aStop).ConfigureAwait(false);
            await objRepository.AddCallAsync(new EpisodeCall
            {
                EpisodeRunId = aRun.EpisodeRunId,
                UserId = aRun.UserId,
                JobId = vStarted.JobId,
                Kind = "picture",
                Attempt = 1,
                Label = $"{vInfo.Name}'s picture",
                CreatedUtc = DateTime.UtcNow
            }, CancellationToken.None).ConfigureAwait(false);
            var vStatus = await WaitAsync(vStarted.JobId, aRun.UserId, aStop).ConfigureAwait(false);
            if (vStatus.State != JobState.Succeeded)
            {
                throw new InvalidOperationException($"{vInfo.Name}'s picture could not be made: {vStatus.FailureMessage ?? vStatus.State.ToString()}");
            }

            var vAsset = await vPictureService.AttachAsync(vCharacterId.Value, vStarted.JobId, aRun.UserId, aStop).ConfigureAwait(false);
            await objRepository.SaveCharacterAsync(new EpisodeCharacter
            {
                UserId = aRun.UserId,
                SeriesKey = aRun.SeriesKey,
                Name = vInfo.Name,
                Look = vInfo.Look,
                CharacterId = vCharacterId,
                PictureAssetId = vAsset,
                CostUsd = vStatus.ActualCost ?? vStarted.PriceUsd ?? 0m,
                CreatedUtc = DateTime.UtcNow
            }, CancellationToken.None).ConfigureAwait(false);
            vPictures[vInfo.Name] = vAsset;
        }

        return vPictures;
    }

    private async Task<decimal> CharacterCostAsync(EpisodeRun aRun, EpisodeScriptFile aScript)
    {
        // Only pictures made for this series count; the first part that made them carries their price.
        decimal vTotal = 0;
        foreach (var vCharacter in aScript.Characters)
        {
            var vStored = await objRepository.GetCharacterAsync(aRun.SeriesKey, vCharacter.Name, aRun.UserId).ConfigureAwait(false);
            if (vStored is not null && vStored.CreatedUtc >= aRun.CreatedUtc)
            {
                vTotal += vStored.CostUsd;
            }
        }

        return vTotal;
    }

    /// <summary>The order behind a shot that was left out (REQ-NFR-007); null when it has none.</summary>
    /// <param name="aTake">The shot.</param>
    /// <param name="aStop">Cancels the call.</param>
    public async Task<JobStatusResponse?> OrderOfAsync(EpisodeTake aTake, CancellationToken aStop) =>
        aTake is { State: EpisodeStates.Skipped, JobId: { } vJob } && await objOrchestrator.GetStatusAsync(vJob, aTake.UserId, aStop).ConfigureAwait(false) is { PaidTo: not null } vOrder ? vOrder : null;

    /// <summary>The user's click on a shot that was left out: the same order is fetched, or a new paid one is placed. The run then goes on with it.</summary>
    /// <param name="aTake">The shot.</param>
    /// <param name="aNewOrder">Whether a new paid order is placed.</param>
    /// <param name="aStop">Cancels the call.</param>
    /// <returns>Whether the shot's job is under way.</returns>
    public async Task<bool> OrderAgainAsync(EpisodeTake aTake, bool aNewOrder, CancellationToken aStop)
    {
        if (aTake is not { State: EpisodeStates.Skipped, JobId: { } vJob })
        {
            return false;
        }

        if (!aNewOrder)
        {
            return await objOrchestrator.FetchAgainAsync(vJob, aTake.UserId, aStop).ConfigureAwait(false) == true;
        }

        if (await objOrchestrator.OrderAgainAsync(vJob, aTake.UserId, aStop).ConfigureAwait(false) is not { } vSent)
        {
            return false;
        }

        aTake.Attempts++;
        aTake.CostUsd += vSent.CostEstimate ?? 0m;
        return true;
    }

    /// <summary>
    /// One call: look at a job already sent; else send it once and wait; without a clip the shot is left out (BRD-265, BRD-266). A paid call is never sent a
    /// second time by itself (REQ-NFR-007): the shot's own buttons fetch the same order or place a new one.
    /// </summary>
    private async Task MakeTakeAsync(EpisodeRun aRun, EpisodeTake aTake, RegistryModel aModel, IReadOnlyDictionary<string, Guid> aPictures, Guid? aLastFrame, CancellationToken aStop)
    {
        if (aTake.JobId is { } vEarlier)
        {
            var vEarlierStatus = await objOrchestrator.GetStatusAsync(vEarlier, aRun.UserId, aStop).ConfigureAwait(false);
            if (vEarlierStatus is not null && vEarlierStatus.State is JobState.Running or JobState.Pending or JobState.Queued or JobState.Succeeded)
            {
                // Sent before the stop: wait for it rather than pay for it again.
                aTake.State = EpisodeStates.Running;
                await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
                if (!await FinishAsync(aRun, aTake, vEarlier, aStop).ConfigureAwait(false))
                {
                    await LeaveOutAsync(aTake).ConfigureAwait(false);
                }

                return;
            }

            if (vEarlierStatus is { State: JobState.Failed, MayBeCharged: true })
            {
                aTake.Note = vEarlierStatus.FailureMessage;
                await LeaveOutAsync(aTake).ConfigureAwait(false);
                return;
            }
        }

        var vNames = JsonSerializer.Deserialize<List<string>>(aTake.CharactersJson) ?? new List<string>();
        var vReferences = aModel.TakesReferencePicture
            ? vNames.Where(aPictures.ContainsKey).Select(aName => aPictures[aName]).Take(10).ToList()
            : new List<Guid>();
        Guid? vStart = null;
        if (aModel.Task == GenerationTaskType.ImageToVideo)
        {
            vStart = vNames.Where(aPictures.ContainsKey).Select(aName => (Guid?)aPictures[aName]).FirstOrDefault() ?? aLastFrame ?? aPictures.Values.Select(aId => (Guid?)aId).FirstOrDefault();
        }

        var vPrompt = aTake.Prompt;
        if (vReferences.Count < vNames.Count && aModel.TakesReferencePicture)
        {
            // A character without a picture is not named as @ImageN.
            vPrompt = EpisodeTakePrompt.WithReferences(vPrompt, vNames, vNames.Where(aPictures.ContainsKey).ToList());
        }

        aStop.ThrowIfCancellationRequested();
        aTake.State = EpisodeStates.Running;
        aTake.StartedUtc = DateTime.UtcNow;
        aTake.Note = null;
        var vSubmit = await objOrchestrator.SubmitAsync(new JobSubmitRequest
        {
            ModelId = aModel.Id,
            Task = aModel.Task,
            Tier = aModel.Tier,
            ParamsJson = EpisodeService.Params(new EpisodeTake { Prompt = vPrompt, ModelSeconds = aTake.ModelSeconds }, aRun, vReferences, vStart)
        }, aRun.UserId, aStop).ConfigureAwait(false);
        // Counted only once it is sent: a call refused before sending (money limit, balance) is not an attempt.
        aTake.Attempts++;
        aTake.JobId = vSubmit.JobId;
        await objRepository.AddCallAsync(new EpisodeCall
        {
            EpisodeRunId = aRun.EpisodeRunId,
            UserId = aRun.UserId,
            JobId = vSubmit.JobId,
            Kind = "video",
            TakeIndex = aTake.TakeIndex,
            Attempt = aTake.Attempts,
            Label = "shots " + string.Join(", ", JsonSerializer.Deserialize<List<int>>(aTake.ShotsJson) ?? new List<int>()),
            CreatedUtc = DateTime.UtcNow
        }, CancellationToken.None).ConfigureAwait(false);
        aTake.CostUsd += vSubmit.CostEstimate ?? 0m;
        await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
        // The price so far shows as soon as a call is sent (Venice charges when it queues).
        aRun.CostUsd += vSubmit.CostEstimate ?? 0m;
        await objRepository.UpdateRunAsync(aRun, CancellationToken.None).ConfigureAwait(false);
        if (!await FinishAsync(aRun, aTake, vSubmit.JobId, aStop).ConfigureAwait(false))
        {
            await LeaveOutAsync(aTake).ConfigureAwait(false);
        }
    }

    private Task LeaveOutAsync(EpisodeTake aTake)
    {
        aTake.State = EpisodeStates.Skipped;
        aTake.FinishedUtc = DateTime.UtcNow;
        return objRepository.UpdateTakeAsync(aTake, CancellationToken.None);
    }

    /// <summary>Waits for a call's job; true when its clip is kept.</summary>
    private async Task<bool> FinishAsync(EpisodeRun aRun, EpisodeTake aTake, Guid aJobId, CancellationToken aStop)
    {
        var vStatus = await WaitAsync(aJobId, aRun.UserId, aStop).ConfigureAwait(false);
        if (vStatus.State == JobState.Succeeded)
        {
            var vClip = (await objAssets.ListByJobAsync(aJobId, aRun.UserId, aStop).ConfigureAwait(false)).FirstOrDefault(aAsset => aAsset.Kind == "video");
            if (vClip is not null)
            {
                aTake.AssetId = vClip.AssetId;
                aTake.State = EpisodeStates.Succeeded;
                aTake.FinishedUtc = DateTime.UtcNow;
                if (vStatus.ActualCost is { } vActual and > 0)
                {
                    aTake.CostUsd = vActual + Math.Max(0, aTake.CostUsd - (vStatus.CostEstimate ?? 0m));
                }

                await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
                return true;
            }

            aTake.Note = "the clip finished but no video was stored";
        }
        else
        {
            aTake.Note = vStatus.FailureMessage ?? $"the job ended {vStatus.State}";
        }

        aTake.State = EpisodeStates.Pending;
        await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
        return false;
    }

    private async Task<JobStatusResponse> WaitAsync(Guid aJobId, string aUserId, CancellationToken aStop)
    {
        while (true)
        {
            var vStatus = await objOrchestrator.GetStatusAsync(aJobId, aUserId, aStop).ConfigureAwait(false)
                ?? throw new InvalidOperationException("the job could not be found");
            if (vStatus.State is JobState.Succeeded or JobState.Failed or JobState.Blocked or JobState.Cancelled)
            {
                return vStatus;
            }

            await Task.Delay(PollInterval, aStop).ConfigureAwait(false);
        }
    }

    /// <summary>Joins the kept clips with the hook and closing cards; writes the MP4 and the text file (BRD-263).</summary>
    private async Task<string?> JoinAsync(EpisodeRun aRun, EpisodeScriptFile aScript, EpisodePartInfo aPart, bool aLocal, CancellationToken aStop)
    {
        var vComposer = objServices.GetService<IEpisodeComposer>();
        if (vComposer is null || !vComposer.IsAvailable)
        {
            throw new InvalidOperationException("This computer cannot join the shots yet.");
        }

        // BRD-291: no black card before or after the shots; the hook and the closing line are drawn over the first and last shot.
        var vSegments = new List<EpisodeSegment>();
        var vMade = new HashSet<int>();
        IReadOnlyList<EpisodeVoice>? vVoices = null;
        IReadOnlyDictionary<int, double>? vShotSeconds = null;
        if (aLocal)
        {
            var vJoin = await objServices.GetRequiredService<LocalEpisodeMaker>()
                .BuildJoinAsync(aRun, 0, aStop).ConfigureAwait(false);
            vSegments.AddRange(vJoin.Segments);
            vMade.UnionWith(vJoin.MadeShots);
            vVoices = vJoin.Voices;
            vShotSeconds = vJoin.ShotSeconds;
        }
        else
        {
            foreach (var vTake in aRun.Takes.OrderBy(aTake => aTake.TakeIndex).Where(aTake => aTake.State == EpisodeStates.Succeeded && aTake.AssetId is not null))
            {
                var vClip = await objAssets.GetAsync(vTake.AssetId!.Value, aRun.UserId, aStop).ConfigureAwait(false);
                if (vClip is null || !File.Exists(vClip.StoragePath))
                {
                    // The clip was deleted from Gallery: make it again next time.
                    vTake.State = EpisodeStates.Pending;
                    vTake.AssetId = null;
                    vTake.JobId = null;
                    vTake.Attempts = 0;
                    await objRepository.UpdateTakeAsync(vTake, CancellationToken.None).ConfigureAwait(false);
                    throw new InvalidOperationException($"the clip of call {vTake.TakeIndex} is no longer in the library; it will be made again");
                }

                vSegments.Add(EpisodeSegment.Clip(vClip.StoragePath, vTake.Seconds));
                foreach (var vShot in JsonSerializer.Deserialize<List<int>>(vTake.ShotsJson) ?? new List<int>())
                {
                    vMade.Add(vShot);
                }
            }
        }

        if (vMade.Count == 0)
        {
            throw new InvalidOperationException("no shot could be made, so there is nothing to join");
        }

        // REQ-UI-188: one tune made on Local (ACE-Step in ComfyUI) under the whole file; kept when a stopped run carries on. A tune that cannot be made leaves the episode without it, and says so.
        EpisodeMusic? vMusic = null;
        string? vMusicNote = null;
        if (aRun.Music && LocalEpisodeMaker.OnThisMac(aRun))
        {
            (var vPath, vMusicNote) = await objServices.GetRequiredService<LocalEpisodeMaker>().TuneOnThisMacAsync(aRun, vSegments.Sum(aSegment => aSegment.Seconds), aStop).ConfigureAwait(false);
            vMusic = vPath is null ? null : new EpisodeMusic(vPath, SpeechWindows(aRun, aPart, vMade, vShotSeconds));
        }
        else if (aRun.Music && aLocal)
        {
            var vMaker = objServices.GetService<EpisodeMusicMaker>();
            if (vMaker is null)
            {
                vMusicNote = "no music: the music maker is not available in this build.";
            }
            else
            {
                var vCalls = (await objRepository.ListCallsAsync(aRun.EpisodeRunId, aRun.UserId, CancellationToken.None).ConfigureAwait(false)).ToList();
                var vTune = await vMaker.EnsureAsync(aRun, vCalls, vSegments.Sum(aSegment => aSegment.Seconds), aStop).ConfigureAwait(false);
                vMusicNote = vTune.Note;
                if (vTune.Path is not null)
                {
                    vMusic = new EpisodeMusic(vTune.Path, SpeechWindows(aRun, aPart, vMade, vShotSeconds));
                }
            }
        }

        var (vWidth, vHeight) = EpisodeOrientation.Size(aRun.Orientation);
        var vAssetsRoot = objConfiguration["Storage:AssetsRoot"] ?? Path.Combine(EpisodeOutput.Folder(objConfiguration), "assets");
        var vAssetId = Guid.NewGuid();
        var vStoragePath = Path.Combine(vAssetsRoot, SafeFolder(aRun.UserId), "episodes", $"{vAssetId:N}.mp4");
        Directory.CreateDirectory(Path.GetDirectoryName(vStoragePath)!);
        var vResult = await vComposer.ComposeAsync(new EpisodeComposition(vSegments, EpisodePlanner.Overlays(aPart, vMade, aRun.Captions, vShotSeconds), vWidth, vHeight, vStoragePath, vVoices, vMusic), aStop).ConfigureAwait(false);
        if (!vResult.Ok || !File.Exists(vStoragePath))
        {
            throw new InvalidOperationException("the shots are made and kept, but joining them failed: " + (vResult.Problem ?? vComposer.Name + " wrote no file"));
        }

        // A joined file that does not open, or has no sound where someone speaks, is not a finished episode.
        if (LocalEpisodeMaker.OnThisMac(aRun) && objServices.GetService<TrStudio.Engine.Domain.Cartoons.ICartoonMedia>() is { } vMedia
            && await vMedia.MeasureAsync(vStoragePath, aStop).ConfigureAwait(false) is var vFacts && (!vFacts.Ok || (!vFacts.HasSound && aPart.Shots.Any(aShot => vMade.Contains(aShot.ShotNumber) && aShot.Spoken.Trim().Length > 0))))
        {
            throw new InvalidOperationException(vFacts.Ok ? "the shots are made and kept, but the joined file has no sound" : "the shots are made and kept, but the joined file cannot be opened");
        }

        var vFirstClip = aRun.Takes.First(aTake => aTake.AssetId is not null);
        var vShown = new List<Characters.DepictedPerson>();
        foreach (var vClip in (await objRepository.ListCallsAsync(aRun.EpisodeRunId, aRun.UserId, CancellationToken.None).ConfigureAwait(false)).Select(aCall => aCall.AssetId).Concat(aRun.Takes.Select(aTake => aTake.AssetId)).OfType<Guid>().Distinct())
        {
            vShown.AddRange(Characters.DepictedPeople.Of(await objAssets.GetAsync(vClip, aRun.UserId, CancellationToken.None).ConfigureAwait(false)));
        }

        var vProvenance = JsonSerializer.Serialize(new { Generator = "TrStudio Make episode", Composer = vComposer.Name, DurationSeconds = vResult.DurationSeconds, Calls = aRun.Takes.Count, CreatedUtc = DateTime.UtcNow });
        await objAssets.InsertAsync(new GeneratedAsset
        {
            AssetId = vAssetId,
            JobId = vFirstClip.JobId ?? Guid.Empty,
            UserId = aRun.UserId,
            Kind = "video",
            StoragePath = vStoragePath,
            Width = vResult.Width,
            Height = vResult.Height,
            ParamsJson = JsonSerializer.Serialize(new { episodeRunId = aRun.EpisodeRunId, title = aRun.Title, part = aRun.PartNumber, orientation = aRun.Orientation, styleName = aRun.StyleName, captions = aRun.Captions }),
            ModelId = aRun.VideoModelId,
            ProvenanceJson = Characters.DepictedPeople.With(vProvenance, vShown) ?? vProvenance,
            CreatedUtc = DateTime.UtcNow
        }, CancellationToken.None).ConfigureAwait(false);

        var vFolder = EpisodeOutput.Folder(objConfiguration);
        Directory.CreateDirectory(vFolder);
        var vName = EpisodeOutput.UniqueName(vFolder, EpisodeOutput.FileName(aRun.Title, aRun.PartNumber, aRun.Resolution, aRun.Language), aRun.EpisodeRunId, aRun.OutputPath);
        var vOutput = Path.Combine(vFolder, vName + ".mp4");
        File.Copy(vStoragePath, vOutput, true);
        await File.WriteAllTextAsync(Path.Combine(vFolder, vName + ".txt"), EpisodeDescription.For(aScript, aPart, aRun.Language), CancellationToken.None).ConfigureAwait(false);

        // BRD-271: the table of every call, with its totals, beside the MP4 as a .csv.
        var vFinished = DateTime.UtcNow;
        var vTable = await CallTableAsync(aRun, vFinished).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(vFolder, vName + ".csv"), EpisodeCallTable.ToCsv(aRun, vTable.Rows, vTable.Totals, aLocal ? "Local" : "Venice"), CancellationToken.None).ConfigureAwait(false);

        aRun.ResultAssetId = vAssetId;
        aRun.OutputPath = vOutput;
        aRun.Width = vResult.Width;
        aRun.Height = vResult.Height;
        aRun.DurationSeconds = vResult.DurationSeconds;
        aRun.FileBytes = new FileInfo(vOutput).Length;
        return vMusicNote;
    }

    /// <summary>The stretches of the finished file where someone speaks: each made shot that has a line, from where it starts to where it ends.</summary>
    /// <param name="aRun">The run (its takes are one per shot on Local).</param>
    /// <param name="aPart">The part.</param>
    /// <param name="aMade">The shots that are in the file.</param>
    /// <param name="aShotSeconds">Each made shot's seconds, or null when the file has the script's own.</param>
    /// <returns>The stretches, in order.</returns>
    public static IReadOnlyList<(double Start, double End)> SpeechWindows(EpisodeRun aRun, EpisodePartInfo aPart, IReadOnlySet<int> aMade, IReadOnlyDictionary<int, double>? aShotSeconds)
    {
        var vWindows = new List<(double Start, double End)>();
        var vAt = 0.0;
        foreach (var vTake in aRun.Takes.OrderBy(aTake => aTake.TakeIndex))
        {
            var vNumber = (JsonSerializer.Deserialize<List<int>>(vTake.ShotsJson) ?? new List<int>()).FirstOrDefault();
            if (!aMade.Contains(vNumber))
            {
                continue;
            }

            var vSeconds = aShotSeconds is not null && aShotSeconds.TryGetValue(vNumber, out var vOwn) ? vOwn : vTake.Seconds;
            if (aPart.Shots.FirstOrDefault(aShot => aShot.ShotNumber == vNumber) is { } vShot && vShot.Lines.Count > 0)
            {
                vWindows.Add((vAt, vAt + vSeconds));
            }

            vAt += vSeconds;
        }

        return vWindows;
    }

    /// <summary>The run's calls with their records and totals (BRD-271).</summary>
    /// <param name="aRun">The run.</param>
    /// <param name="aFinishedFileUtc">When the finished file was written, or null.</param>
    /// <returns>The rows and totals.</returns>
    public async Task<(List<EpisodeCallRow> Rows, EpisodeCallTotals Totals)> CallTableAsync(EpisodeRun aRun, DateTime? aFinishedFileUtc)
    {
        var vCalls = await objRepository.ListCallsAsync(aRun.EpisodeRunId, aRun.UserId, CancellationToken.None).ConfigureAwait(false);
        var vLog = objServices.GetRequiredService<IGenerationLogRepository>();
        var vRecords = await vLog.ListByJobsAsync(vCalls.Select(aCall => aCall.JobId).Distinct().ToList(), aRun.UserId, CancellationToken.None).ConfigureAwait(false);
        var vRecorded = vRecords.Select(aRecord => aRecord.JobId).ToHashSet();
        var vJobRepository = objServices.GetRequiredService<IJobRepository>();
        var vInFlight = new List<GenerationJob>();
        foreach (var vJobId in vCalls.Select(aCall => aCall.JobId).Where(aJobId => !vRecorded.Contains(aJobId)).Distinct())
        {
            if (await vJobRepository.GetAsync(vJobId, aRun.UserId, CancellationToken.None).ConfigureAwait(false) is { } vJob)
            {
                vInFlight.Add(vJob);
            }
        }

        var vRows = EpisodeCallTable.Rows(vCalls, vRecords, vInFlight);
        return (vRows, EpisodeCallTable.Totals(vRows, aFinishedFileUtc));
    }

    private static string SafeFolder(string aUserId)
    {
        var vInvalid = Path.GetInvalidFileNameChars();
        var vClean = new string(aUserId.Select(aChar => vInvalid.Contains(aChar) ? '_' : aChar).ToArray());
        return string.IsNullOrWhiteSpace(vClean) ? "unknown" : vClean;
    }
}

/// <summary>Adjusts a call's prompt when a character has no reference picture.</summary>
public static class EpisodeTakePrompt
{
    /// <summary>Renumbers the @ImageN names to the characters that have a picture; the others are named by their look in Seen only.</summary>
    /// <param name="aPrompt">The planned prompt.</param>
    /// <param name="aNames">Every character of the call, in planned order.</param>
    /// <param name="aWithPicture">The characters that have a picture, in order.</param>
    /// <returns>The prompt sent.</returns>
    public static string WithReferences(string aPrompt, IReadOnlyList<string> aNames, IReadOnlyList<string> aWithPicture)
    {
        var vPlanned = string.Join("; ", aNames.Select((aName, aIndex) => $"{aName} is the person in @Image{aIndex + 1}")) + ".";
        var vSent = aWithPicture.Count == 0
            ? string.Empty
            : string.Join("; ", aWithPicture.Select((aName, aIndex) => $"{aName} is the person in @Image{aIndex + 1}")) + ".";
        return aPrompt.Replace(vPlanned, vSent, StringComparison.Ordinal);
    }
}
