using TrStudio.Models.Contracts;

namespace TrStudio.Models.Services;

/// <summary>
/// The one queue for heavy models: pictures, video, voice and text (BRD-374, BRD-378). One piece of work has the turn at a time, first
/// come first served. There is one instance for the app, and it holds the gate that ComfyUI and ITechieRagMedia use too; code that has
/// the turn must not call either of them, because they wait for the same gate.
/// </summary>
public interface IHeavyModelQueue
{
    /// <summary>
    /// Waits for the turn. Before it is given, holders of another model let it go, unless both sizes are known and fit in this Mac's memory together.
    /// </summary>
    /// <param name="aWork">The work.</param>
    /// <param name="aPlace">Told the place each time it changes; 0 when it is this work's turn.</param>
    /// <param name="aCancellationToken">Leaves the queue; throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>The turn; dispose it to give it back.</returns>
    Task<IHeavyModelTurn> EnterAsync(HeavyModelWork aWork, IProgress<int>? aPlace = null, CancellationToken aCancellationToken = default);

    /// <summary>Lists what runs and waits.</summary>
    /// <param name="aUserId">The signed-in user; other users' work comes without its label.</param>
    /// <returns>The entries, the running one first.</returns>
    IReadOnlyList<HeavyModelQueueEntry> GetEntries(string aUserId);

    /// <summary>Names somebody who keeps a model loaded between two pieces of work, as Chat does between two answers.</summary>
    /// <param name="aHolder">The holder.</param>
    /// <returns>Dispose it to take the name back.</returns>
    IDisposable AddHolder(IHeavyModelHolder aHolder);
}

/// <summary>The turn in the queue. Disposing it twice does nothing the second time.</summary>
public interface IHeavyModelTurn : IAsyncDisposable
{
    /// <summary>The work that has the turn.</summary>
    Guid WorkId { get; }

    /// <summary>How long it waited.</summary>
    TimeSpan Waited { get; }
}

/// <summary>Somebody who keeps a model loaded between two pieces of work.</summary>
public interface IHeavyModelHolder
{
    /// <summary>The version that is loaded; null when none is.</summary>
    string? LoadedVersionId { get; }

    /// <summary>The memory it takes; null when not known.</summary>
    long? LoadedBytes { get; }

    /// <summary>Lets the model go. It is called only while nobody has the turn.</summary>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>Done when the memory is free.</returns>
    Task LetGoAsync(CancellationToken aCancellationToken = default);
}
