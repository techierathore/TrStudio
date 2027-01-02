using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>One file of a store's version on this disk.</summary>
/// <param name="FileName">The path below the version's folder, as its definition names it.</param>
/// <param name="Path">Where it is; null when it is not here.</param>
/// <param name="BytesHere">The bytes that are here.</param>
/// <param name="IsWhole">Whether it has its size.</param>
/// <param name="IsChecked">Whether the store found it to match its digest, and it was not changed since.</param>
/// <param name="IsWrong">Whether the store found other content.</param>
/// <param name="IsManaged">Whether the store fetched it.</param>
public sealed record LocalStoreFile(string FileName, string? Path, long BytesHere, bool IsWhole, bool IsChecked, bool IsWrong, bool IsManaged);

/// <summary>What a store would remove.</summary>
/// <param name="PreviewId">The store's id of the preview.</param>
/// <param name="Removes">The files that go, as the definition names them.</param>
/// <param name="BytesFreed">What comes free when the undo time ends.</param>
/// <param name="Refusal">Why nothing can go; null when it can.</param>
/// <param name="Foreign">Files beside them that the store did not put there and leaves, with their whole paths and sizes.</param>
public sealed record LocalStorePreview(string PreviewId, IReadOnlyList<string> Removes, long BytesFreed, StudioError? Refusal, IReadOnlyList<(string Path, long Bytes)>? Foreign = null);

/// <summary>A removal of a store.</summary>
/// <param name="RemovalId">The store's id of it.</param>
/// <param name="UndoUntilUtc">Until when it can be undone.</param>
/// <param name="StoreId">The version it removed; needed only in the list of removals.</param>
/// <param name="RemovedUtc">When it was removed; needed only in the list of removals.</param>
public sealed record LocalStoreRemoved(string RemovalId, DateTime UndoUntilUtc, string StoreId = "", DateTime RemovedUtc = default);

/// <summary>
/// A store that keeps its own versions, as TechieRag's (BRD-377, BRD-385). The library shows them beside all others and leaves fetching, checking, removing and
/// undoing to the store, so no file is fetched or managed by two. A failure is a <see cref="StudioContractException"/>. Only <see cref="FetchAsync"/> uses the network.
/// </summary>
public interface ILocalModelStore
{
    /// <summary>The versions; each has <see cref="LocalModelDefinition.StoreId"/>, and <see cref="LocalModelDefinition.Completes"/> when it takes the place of one of the app's own list.</summary>
    /// <returns>The versions.</returns>
    IReadOnlyList<LocalModelDefinition> GetDefinitions();

    /// <summary>Reads what is here.</summary>
    /// <param name="aCancellationToken">Cancels the read.</param>
    /// <returns>The files by store id.</returns>
    Task<IReadOnlyDictionary<string, IReadOnlyList<LocalStoreFile>>> ReadAsync(CancellationToken aCancellationToken);

    /// <summary>Fetches what is missing and checks all of it. A stop keeps what is here; the next call goes on from there.</summary>
    /// <param name="aStoreId">The version.</param>
    /// <param name="aProgress">Told state, bytes and a line; the ids are not used.</param>
    /// <param name="aCancellationToken">Stops it; the call ends when the download has really stopped.</param>
    /// <returns>Done when every file was checked.</returns>
    Task FetchAsync(string aStoreId, IProgress<StudioModelTransfer> aProgress, CancellationToken aCancellationToken);

    /// <summary>Reads every file again and compares it with its digest. It uses no network and fetches, writes or replaces no model file.</summary>
    /// <param name="aStoreId">The version.</param>
    /// <param name="aCancellationToken">Stops it.</param>
    /// <returns>Done when every file is here and is the one its list names; otherwise it throws.</returns>
    Task CheckAsync(string aStoreId, CancellationToken aCancellationToken);

    /// <summary>The removals that can still be undone, also after a restart.</summary>
    /// <param name="aCancellationToken">Cancels the read.</param>
    /// <returns>The removals.</returns>
    Task<IReadOnlyList<LocalStoreRemoved>> RemovalsAsync(CancellationToken aCancellationToken);

    /// <summary>Shows what a removal would do.</summary>
    /// <param name="aStoreId">The version.</param>
    /// <param name="aCancellationToken">Cancels the look.</param>
    /// <returns>The preview.</returns>
    Task<LocalStorePreview> PreviewAsync(string aStoreId, CancellationToken aCancellationToken);

    /// <summary>Looks again and removes.</summary>
    /// <param name="aPreviewId">The store's preview.</param>
    /// <param name="aCancellationToken">Cancels before the first file moves.</param>
    /// <returns>The removal.</returns>
    Task<LocalStoreRemoved> RemoveAsync(string aPreviewId, CancellationToken aCancellationToken);

    /// <summary>Brings a removal back.</summary>
    /// <param name="aRemovalId">The store's removal.</param>
    /// <param name="aCancellationToken">Cancels before the first file moves.</param>
    /// <returns>Done when all of it is back.</returns>
    Task UndoAsync(string aRemovalId, CancellationToken aCancellationToken);

    /// <summary>Deletes removals whose undo time is over.</summary>
    /// <param name="aCancellationToken">Cancels it.</param>
    /// <returns>Done when they are gone.</returns>
    Task PurgeAsync(CancellationToken aCancellationToken);
}
