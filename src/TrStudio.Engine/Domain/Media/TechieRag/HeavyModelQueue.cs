using TrStudio.Engine.Domain.Comfy;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>Says whether a version is loaded, running or waiting, so its files are not removed under it (REQ-FN-196).</summary>
public interface IHeavyModelUse
{
    /// <summary>Whether work with this version runs or waits, or somebody keeps it loaded.</summary>
    /// <param name="aVersionId">The version.</param>
    /// <returns>True while it is in use.</returns>
    bool IsInUse(string aVersionId);

    /// <summary>Marks versions as in use that no entry of the queue names, such as the adapters of a job.</summary>
    /// <param name="aVersionIds">The versions.</param>
    /// <returns>Dispose it when the work is over.</returns>
    IDisposable Use(IReadOnlyList<string> aVersionIds);
}

/// <summary>
/// The app's one queue for heavy models (BRD-378): first come, first served, one piece of work at a time. The turn holds
/// <see cref="ComfyRunGate"/>, so ComfyUI and <see cref="ITechieRagMedia"/> wait for it and it waits for them.
/// </summary>
public sealed class HeavyModelQueue : IHeavyModelQueue, IHeavyModelUse
{
    private readonly object objLock = new();
    private readonly List<Entry> objEntries = [];
    private readonly List<IHeavyModelHolder> objHolders = [];
    private readonly List<Mark> objMarks = [];
    private readonly ComfyRunGate objGate;
    private readonly Func<long?> objUsable;

    /// <summary>Creates the queue.</summary>
    /// <param name="aGate">The gate ComfyUI and ITechieRagMedia use; the app's shared one when null.</param>
    /// <param name="aUsableBytes">The memory this Mac can give to models; null when not known.</param>
    public HeavyModelQueue(ComfyRunGate? aGate = null, Func<long?>? aUsableBytes = null)
    {
        objGate = aGate ?? ComfyRunGate.Shared;
        objUsable = aUsableBytes ?? (static () => null);
    }

    /// <inheritdoc/>
    public async Task<IHeavyModelTurn> EnterAsync(HeavyModelWork aWork, IProgress<int>? aPlace = null, CancellationToken aCancellationToken = default)
    {
        aCancellationToken.ThrowIfCancellationRequested();
        var vEntry = new Entry(aWork, aPlace);
        lock (objLock)
        {
            if (objEntries.Exists(aEntry => aEntry.Work.WorkId == aWork.WorkId))
            {
                throw new StudioContractException(new StudioError(StudioErrorCode.InvalidRequest, "This work is in the queue already."));
            }

            objEntries.Add(vEntry);
            if (objEntries.Count == 1)
            {
                vEntry.First.TrySetResult();
            }
        }

        TellPlaces();
        var vHasGate = false;
        try
        {
            await vEntry.First.Task.WaitAsync(aCancellationToken).ConfigureAwait(false);
            await objGate.WaitAsync(aCancellationToken).ConfigureAwait(false);
            vHasGate = true;
            await LetOthersGoAsync(aWork, aCancellationToken).ConfigureAwait(false);
            aCancellationToken.ThrowIfCancellationRequested();
            lock (objLock)
            {
                vEntry.Runs = true;
            }
        }
        catch
        {
            Leave(vEntry, vHasGate);
            throw;
        }

        TellPlaces();
        return new Turn(this, vEntry);
    }

    /// <inheritdoc/>
    public IReadOnlyList<HeavyModelQueueEntry> GetEntries(string aUserId)
    {
        lock (objLock)
        {
            return objEntries.Select((aEntry, aIndex) => new HeavyModelQueueEntry(
                aEntry.Work.WorkId, aEntry.Work.UserId == aUserId ? aEntry.Work.Label : null, PlaceOf(aIndex), aEntry.SinceUtc)).ToArray();
        }
    }

    /// <inheritdoc/>
    public IDisposable AddHolder(IHeavyModelHolder aHolder)
    {
        lock (objLock)
        {
            objHolders.Add(aHolder);
        }

        return new Name(this, aHolder);
    }

    /// <inheritdoc/>
    public bool IsInUse(string aVersionId)
    {
        IHeavyModelHolder[] vHolders;
        lock (objLock)
        {
            if (objEntries.Exists(aEntry => aEntry.Work.ModelVersionId == aVersionId) || objMarks.Exists(aMark => aMark.VersionIds.Contains(aVersionId)))
            {
                return true;
            }

            vHolders = [.. objHolders];
        }

        return vHolders.Any(aHolder => aHolder.LoadedVersionId == aVersionId);
    }

    /// <inheritdoc/>
    public IDisposable Use(IReadOnlyList<string> aVersionIds)
    {
        var vMark = new Mark(this, aVersionIds);
        lock (objLock)
        {
            objMarks.Add(vMark);
        }

        return vMark;
    }

    /// <summary>
    /// Holders of another version let it go, one after another, until what stays loaded and the next model are all of known size and fit
    /// together. It runs with the gate held and before the turn is given, so nobody has the turn while a model is let go.
    /// </summary>
    private async Task LetOthersGoAsync(HeavyModelWork aWork, CancellationToken aCancellationToken)
    {
        List<IHeavyModelHolder> vLoaded;
        lock (objLock)
        {
            vLoaded = objHolders.Where(aHolder => aHolder.LoadedVersionId is { } vVersion && vVersion != aWork.ModelVersionId).ToList();
        }

        while (vLoaded.Count > 0)
        {
            var vUnknown = vLoaded.Find(aHolder => aHolder.LoadedBytes is null);
            if (vUnknown is null && aWork.NeededBytes is { } vNeeded && objUsable() is { } vUsable && vLoaded.Sum(aHolder => aHolder.LoadedBytes!.Value) + vNeeded <= vUsable)
            {
                return;
            }

            var vNext = vUnknown ?? vLoaded[0];
            vLoaded.Remove(vNext);
            try
            {
                await vNext.LetGoAsync(aCancellationToken).ConfigureAwait(false);
            }
            catch (Exception vException) when (vException is not OperationCanceledException || !aCancellationToken.IsCancellationRequested)
            {
                throw new StudioContractException(
                    new StudioError(StudioErrorCode.InUse, "Another model is still in memory and did not let go, so nothing was started. Try again in a moment.", true, vException.Message), vException);
            }
        }
    }

    private void Leave(Entry aEntry, bool aHasGate)
    {
        if (aHasGate)
        {
            objGate.Release();
        }

        lock (objLock)
        {
            objEntries.Remove(aEntry);
            if (objEntries.Count > 0)
            {
                objEntries[0].First.TrySetResult();
            }
        }

        TellPlaces();
    }

    private int PlaceOf(int aIndex) => objEntries[0].Runs ? aIndex : aIndex + 1;

    /// <summary>Tells everybody whose place changed. The listeners are called outside the queue's own lock, so they may ask the queue.</summary>
    private void TellPlaces()
    {
        Entry[] vEntries;
        lock (objLock)
        {
            vEntries = [.. objEntries];
        }

        foreach (var vEntry in vEntries.Where(aEntry => aEntry.Listener is not null))
        {
            lock (vEntry.Told)
            {
                int vPlace;
                lock (objLock)
                {
                    var vIndex = objEntries.IndexOf(vEntry);
                    if (vIndex < 0)
                    {
                        continue;
                    }

                    vPlace = PlaceOf(vIndex);
                }

                if (vPlace != vEntry.LastTold)
                {
                    vEntry.LastTold = vPlace;
                    try
                    {
                        vEntry.Listener!.Report(vPlace);
                    }
                    catch (Exception)
                    {
                        // Telling a place is a courtesy. A fault in a module's listener must not cost anybody the turn, nor keep the gate shut for all.
                    }
                }
            }
        }
    }

    private sealed class Entry(HeavyModelWork aWork, IProgress<int>? aListener)
    {
        public HeavyModelWork Work { get; } = aWork;

        public IProgress<int>? Listener { get; } = aListener;

        public DateTime SinceUtc { get; private set; } = DateTime.UtcNow;

        public long Started { get; } = System.Diagnostics.Stopwatch.GetTimestamp();

        /// <summary>Done when nobody is before this work.</summary>
        public TaskCompletionSource First { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public object Told { get; } = new();

        public int? LastTold { get; set; }

        private bool boolRuns;

        public bool Runs
        {
            get => boolRuns;
            set
            {
                boolRuns = value;
                SinceUtc = DateTime.UtcNow;
            }
        }
    }

    private sealed class Turn(HeavyModelQueue aQueue, Entry aEntry) : IHeavyModelTurn
    {
        private int intGivenBack;

        public Guid WorkId => aEntry.Work.WorkId;

        public TimeSpan Waited { get; } = System.Diagnostics.Stopwatch.GetElapsedTime(aEntry.Started);

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref intGivenBack, 1) == 0)
            {
                aQueue.Leave(aEntry, true);
            }

            return ValueTask.CompletedTask;
        }
    }

    private sealed class Mark(HeavyModelQueue aQueue, IReadOnlyList<string> aVersionIds) : IDisposable
    {
        public IReadOnlyList<string> VersionIds => aVersionIds;

        public void Dispose()
        {
            lock (aQueue.objLock)
            {
                aQueue.objMarks.Remove(this);
            }
        }
    }

    private sealed class Name(HeavyModelQueue aQueue, IHeavyModelHolder aHolder) : IDisposable
    {
        private int intTakenBack;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref intTakenBack, 1) == 0)
            {
                lock (aQueue.objLock)
                {
                    aQueue.objHolders.Remove(aHolder);
                }
            }
        }
    }
}
