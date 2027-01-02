using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Providers;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Infrastructure.Jobs;

/// <summary>Settings of the in-app runner (not secret; defaults suit a desktop).</summary>
public sealed class InAppJobRunnerOptions
{
    /// <summary>How many jobs run at once.</summary>
    public int WorkerCount { get; set; } = 2;

    /// <summary>Retry delays after a failed attempt (two retries, as the Hangfire policy had).</summary>
    public IReadOnlyList<TimeSpan> RetryDelays { get; set; } = new[] { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5) };

    /// <summary>When a job whose result is stored, but which the library could not take, is tried once more. Its provider is not asked.</summary>
    public TimeSpan StoredRetryDelay { get; set; } = TimeSpan.FromMinutes(1);
}

/// <summary>
/// The in-app job runner (phase 3, ADR-018), replacing Hangfire and its PostgreSQL storage. Jobs are
/// rows of <c>GenerationJob</c>; <see cref="Enqueue"/> hands an id to a fixed number of workers that
/// run <see cref="GenerationJobWorker"/> in a scope each. At start, <see cref="RecoverAsync"/> queues
/// every job left Queued, resumes a Running Venice clip with its queue id, and fails any other
/// Running job with the reason (REQ-FN-091 to REQ-FN-095).
/// </summary>
public sealed class InAppJobRunner : IJobQueue, IAsyncDisposable
{
    private readonly IServiceProvider objServices;
    private readonly JobQueueStore objStore;
    private readonly InAppJobRunnerOptions objOptions;
    private readonly ILogger<InAppJobRunner> objLogger;
    private readonly OpenCopies? objCopies;
    private readonly Channel<Ticket> objChannel = Channel.CreateUnbounded<Ticket>(new UnboundedChannelOptions { SingleReader = false });
    private readonly CancellationTokenSource objStopping = new();
    private readonly List<Task> objWorkers = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, byte> objHeld = new();
    private int objRunning;
    private int objDisposed;
    private int objMaxRunning;

    /// <summary>Creates the runner; <see cref="Start"/> starts its workers.</summary>
    /// <param name="aServices">The root service provider (a scope is created per job).</param>
    /// <param name="aStore">The job queue store.</param>
    /// <param name="aOptions">Runner settings.</param>
    /// <param name="aLogger">Logger.</param>
    /// <param name="aCopies">The open copies of TrStudio on this library.</param>
    public InAppJobRunner(IServiceProvider aServices, JobQueueStore aStore, InAppJobRunnerOptions aOptions, ILogger<InAppJobRunner> aLogger, OpenCopies? aCopies = null)
    {
        objCopies = aCopies;
        objServices = aServices;
        objStore = aStore;
        objOptions = aOptions;
        objLogger = aLogger;
    }

    /// <summary>Jobs running right now.</summary>
    public int RunningCount => Volatile.Read(ref objRunning);

    /// <summary>The most jobs seen running at one time since start (for the concurrency check).</summary>
    public int MaxRunningSeen => Volatile.Read(ref objMaxRunning);

    /// <summary>The configured worker count.</summary>
    public int WorkerCount => objOptions.WorkerCount;

    /// <summary>When the workers started.</summary>
    public DateTime? StartedUtc { get; private set; }

    /// <summary>Raised after a job's execution ends (success, failure or block), with its id.</summary>
    public event Action<Guid>? JobFinished;

    /// <inheritdoc />
    public void Enqueue(Guid aJobId, string aUserId, bool aResume = false)
    {
        // One job is held once: recovery at start never queues a job a submit already queued.
        if (objHeld.TryAdd(aJobId, 0) && !objChannel.Writer.TryWrite(new Ticket(aJobId, aUserId, aResume)))
        {
            objHeld.TryRemove(aJobId, out _);
        }
    }

    /// <summary>Starts the workers once.</summary>
    public void Start()
    {
        if (StartedUtc is not null)
        {
            return;
        }

        StartedUtc = DateTime.UtcNow;
        for (var vIndex = 0; vIndex < Math.Max(1, objOptions.WorkerCount); vIndex++)
        {
            objWorkers.Add(Task.Run(() => WorkAsync(objStopping.Token)));
        }

        objLogger.LogInformation("In-app job runner started with {WorkerCount} worker(s)", objOptions.WorkerCount);
    }

    /// <summary>
    /// Picks up the jobs left over from the last run: Queued rows run again; a Running row whose result is stored, or whose
    /// provider can resume (a Venice clip with its queue id), goes on; any other Running row
    /// is failed with <see cref="JobQueueStore.ClosedMidJobMessage"/>. A job another open copy of TrStudio works on is left alone, and looked at again later.
    /// </summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>How many were queued, resumed and failed.</returns>
    public async Task<(int Queued, int Resumed, int Failed)> RecoverAsync(CancellationToken aCancellationToken = default)
    {
        var vQueued = 0;
        var vResumed = 0;
        var vFailed = 0;
        foreach (var vTicket in await objStore.ListUnfinishedAsync(aCancellationToken).ConfigureAwait(false))
        {
            if (vTicket.State == nameof(Models.Enums.JobState.Cancelled))
            {
                // Closed between the cancelling and the next look at it: the worker counts what had arrived. An open copy does that itself.
                if (objCopies?.IsOpen(vTicket.RunnerId) != true)
                {
                    Enqueue(vTicket.JobId, vTicket.UserId);
                }

                continue;
            }

            if (vTicket.State != nameof(Models.Enums.JobState.Running))
            {
                Enqueue(vTicket.JobId, vTicket.UserId);
                vQueued++;
                continue;
            }

            switch (await RecoverOneAsync(vTicket, aCancellationToken).ConfigureAwait(false))
            {
                case true:
                    vResumed++;
                    break;
                case false:
                    vFailed++;
                    break;
            }
        }

        objLogger.LogInformation("Recovered jobs at start: {Queued} queued, {Resumed} resumed, {Failed} failed", vQueued, vResumed, vFailed);
        return (vQueued, vResumed, vFailed);
    }

    /// <summary>Stops taking work; jobs still running stay Running and are recovered on the next start.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        // The container disposes this instance once as itself and once as IJobQueue: only the first counts.
        if (Interlocked.Exchange(ref objDisposed, 1) == 1)
        {
            return;
        }

        objChannel.Writer.TryComplete();
        await objStopping.CancelAsync().ConfigureAwait(false);
        try
        {
            await Task.WhenAll(objWorkers).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Shutting down: a job cut off here is recovered on the next start.
        }

        objStopping.Dispose();
    }

    /// <summary>Goes on with a running job nobody works on, or ends it.</summary>
    /// <returns>True when it goes on, false when it ended, null when another copy works on it or has dealt with it.</returns>
    private async Task<bool?> RecoverOneAsync(StoredJobTicket aTicket, CancellationToken aCancellationToken)
    {
        if (objHeld.ContainsKey(aTicket.JobId))
        {
            return null;
        }

        if (objCopies?.IsOpen(aTicket.RunnerId) == true)
        {
            LookLater(aTicket.JobId);
            return null;
        }

        if (await CanResumeAsync(aTicket, aCancellationToken).ConfigureAwait(false))
        {
            Enqueue(aTicket.JobId, aTicket.UserId, aResume: true);
            return true;
        }

        using var vScope = objServices.CreateScope();
        var vJob = await vScope.ServiceProvider.GetRequiredService<IJobRepository>().GetAsync(aTicket.JobId, aTicket.UserId, aCancellationToken).ConfigureAwait(false);
        var vPayee = vJob is null ? null : await vScope.ServiceProvider.GetRequiredService<GenerationJobWorker>().PayeeAsync(vJob).ConfigureAwait(false);
        return await objStore.FailClosedMidJobAsync(aTicket, vPayee, aCancellationToken).ConfigureAwait(false) ? false : null;
    }

    /// <summary>The other copy may be closed before the job is done; then this one goes on with it.</summary>
    private void LookLater(Guid aJobId) => _ = LaterAsync(async () =>
    {
        if ((await objStore.ListUnfinishedAsync(objStopping.Token).ConfigureAwait(false)).FirstOrDefault(aTicket => aTicket.JobId == aJobId && aTicket.State == nameof(Models.Enums.JobState.Running)) is { } vStill)
        {
            await RecoverOneAsync(vStill, objStopping.Token).ConfigureAwait(false);
        }
    }, objStopping.Token);

    private async Task<bool> CanResumeAsync(StoredJobTicket aTicket, CancellationToken aCancellationToken)
    {
        using var vScope = objServices.CreateScope();
        var vJobs = vScope.ServiceProvider.GetRequiredService<IJobRepository>();
        var vRegistry = vScope.ServiceProvider.GetRequiredService<IRegistryRepository>();
        var vResolver = vScope.ServiceProvider.GetRequiredService<IProviderResolver>();
        var vJob = await vJobs.GetAsync(aTicket.JobId, aTicket.UserId, aCancellationToken).ConfigureAwait(false);
        if (vJob is null)
        {
            return false;
        }

        if (await IsStoredAsync(vScope.ServiceProvider, vJob, aCancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        if (string.IsNullOrEmpty(aTicket.ProviderRef))
        {
            return false;
        }

        var vModel = await vRegistry.GetAsync(vJob.ModelId, aCancellationToken).ConfigureAwait(false);
        return vModel is not null && vResolver.Resolve(vModel) is IResumableGenerationProvider;
    }

    private async Task WorkAsync(CancellationToken aStopping)
    {
        try
        {
            await foreach (var vTicket in objChannel.Reader.ReadAllAsync(aStopping).ConfigureAwait(false))
            {
                var vNow = Interlocked.Increment(ref objRunning);
                UpdateMax(vNow);
                try
                {
                    await RunWithRetriesAsync(vTicket, aStopping).ConfigureAwait(false);
                }
                finally
                {
                    Interlocked.Decrement(ref objRunning);
                    objHeld.TryRemove(vTicket.JobId, out _);
                    JobFinished?.Invoke(vTicket.JobId);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // App closing.
        }
    }

    private async Task RunWithRetriesAsync(Ticket aTicket, CancellationToken aStopping)
    {
        var vResume = aTicket.Resume;
        for (var vAttempt = 0; ; vAttempt++)
        {
            try
            {
                using var vScope = objServices.CreateScope();
                var vWorker = vScope.ServiceProvider.GetRequiredService<GenerationJobWorker>();
                var vTurn = new JobTurn { Resume = vResume, IsFirst = vAttempt == 0, IsLast = vAttempt >= objOptions.RetryDelays.Count };
                await vWorker.ExecuteAsync(aTicket.JobId, aTicket.UserId, vTurn, aStopping).ConfigureAwait(false);
                if (vTurn.IsElsewhere)
                {
                    LookLater(aTicket.JobId);
                }

                return;
            }
            catch (OperationCanceledException) when (aStopping.IsCancellationRequested)
            {
                throw;
            }
            catch (JobEndedException)
            {
                // Its end is written. Another order is the user's own click.
                return;
            }
            catch (Exception vException)
            {
                if (vAttempt >= objOptions.RetryDelays.Count)
                {
                    objLogger.LogWarning("Job {JobId} failed after {Attempts} attempt(s): {Message}", aTicket.JobId, vAttempt + 1, vException.Message);

                    await EndAsync(aTicket, Describe(vException), aStopping).ConfigureAwait(false);
                    return;
                }

                vResume = false;
                await Task.Delay(objOptions.RetryDelays[vAttempt], aStopping).ConfigureAwait(false);
            }
        }
    }

    /// <summary>After the last try. A job whose result is stored is not failed: it waits for the library and is tried again a little later, or at the next start.</summary>
    private async Task EndAsync(Ticket aTicket, string aReason, CancellationToken aStopping)
    {
        try
        {
            using var vScope = objServices.CreateScope();
            var vJob = await vScope.ServiceProvider.GetRequiredService<IJobRepository>().GetAsync(aTicket.JobId, aTicket.UserId, CancellationToken.None).ConfigureAwait(false);
            if (vJob?.State == Models.Enums.JobState.Cancelled)
            {
                // Cancelled during the last try: what had arrived still counts.
                await vScope.ServiceProvider.GetRequiredService<GenerationJobWorker>().ExecuteAsync(aTicket.JobId, aTicket.UserId, CancellationToken.None).ConfigureAwait(false);
                return;
            }

            if (vJob?.State == Models.Enums.JobState.Running && vJob.RunnerId == objCopies?.Id && (await IsStoredAsync(vScope.ServiceProvider, vJob, CancellationToken.None).ConfigureAwait(false) || await HasUnsavedAsync(vScope.ServiceProvider, vJob).ConfigureAwait(false)))
            {
                _ = LaterAsync(() =>
                {
                    Enqueue(aTicket.JobId, aTicket.UserId, aResume: true);
                    return Task.CompletedTask;
                }, aStopping);
                return;
            }

            // A provider that threw (rather than reporting a failure) must not leave the row Running.
            var vReason = vJob is null ? aReason : await vScope.ServiceProvider.GetRequiredService<GenerationJobWorker>().ReasonAsync(vJob, aReason).ConfigureAwait(false);
            await objStore.FailUnfinishedAsync(aTicket.JobId, vReason, objCopies?.Id, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception vException)
        {
            // The library cannot be read or written at all: the job stays as it is, and the worker lives on for the others.
            objLogger.LogWarning("The end of job {JobId} could not be written: {Message}", aTicket.JobId, vException.Message);
            _ = LaterAsync(() => objHeld.ContainsKey(aTicket.JobId) ? Task.CompletedTask : EndAsync(aTicket, aReason, aStopping), aStopping);
        }
    }

    /// <summary>Whether the files of the job's call are stored, under the names of this version or of the one before.</summary>
    private static async Task<bool> IsStoredAsync(IServiceProvider aServices, GenerationJob aJob, CancellationToken aCancellationToken)
    {
        var vStorage = aServices.GetService<IAssetStorage>();
        return JobOutput.Find(vStorage, aJob).Count > 0
            || (await JobOutput.FindOldAsync(vStorage, aServices.GetRequiredService<IAssetRepository>(), aJob, aCancellationToken).ConfigureAwait(false)).Count > 0;
    }

    /// <summary>Whether the job's result is here, held in memory, and could not be saved yet.</summary>
    private static async Task<bool> HasUnsavedAsync(IServiceProvider aServices, Models.Entities.GenerationJob aJob) =>
        await aServices.GetRequiredService<IRegistryRepository>().GetAsync(aJob.ModelId).ConfigureAwait(false) is { } vModel
        && aServices.GetRequiredService<IProviderResolver>().Resolve(vModel) is IResultKeeper vKeeper && vKeeper.HasUnsaved(aJob.JobId);

    private async Task LaterAsync(Func<Task> aStep, CancellationToken aStopping)
    {
        try
        {
            await Task.Delay(objOptions.StoredRetryDelay, aStopping).ConfigureAwait(false);
            await aStep().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The app is closing: the next start finds the job.
        }
        catch (Exception vException)
        {
            objLogger.LogWarning("A later look at a job did not work: {Message}", vException.Message);
        }
    }

    private static string Describe(Exception aException)
    {
        for (var vInner = aException; vInner is not null; vInner = vInner.InnerException)
        {
            if (vInner is DllNotFoundException or EntryPointNotFoundException
                && vInner.Message.Contains("onnxruntime", StringComparison.OrdinalIgnoreCase))
            {
                return JobQueueStore.OnnxUnavailableMessage;
            }
        }

        return aException.Message;
    }

    private void UpdateMax(int aNow)
    {
        int vSeen;
        while (aNow > (vSeen = Volatile.Read(ref objMaxRunning)))
        {
            if (Interlocked.CompareExchange(ref objMaxRunning, aNow, vSeen) == vSeen)
            {
                return;
            }
        }
    }

    private readonly record struct Ticket(Guid JobId, string UserId, bool Resume);
}
