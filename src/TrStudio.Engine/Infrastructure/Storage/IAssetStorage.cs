namespace TrStudio.Engine.Infrastructure.Storage;

/// <summary>
/// The local object store for generated asset binaries. Metadata lives in Postgres
/// (<c>"GeneratedAsset"</c>); the bytes live under the configured assets root
/// (<c>Storage:AssetsRoot</c>, default <c>~/.trstudio/assets</c>).
/// </summary>
public interface IAssetStorage
{
    /// <summary>
    /// Writes an asset binary under the assets root.
    /// </summary>
    /// <param name="aRelativePath">Relative path/key within the assets root (e.g. <c>"user/jobId.png"</c>).</param>
    /// <param name="aContent">The binary content to persist.</param>
    /// <param name="aCancellationToken">Token to cancel the write.</param>
    /// <returns>The absolute storage path recorded on the asset row.</returns>
    /// <exception cref="System.ArgumentException"><paramref name="aRelativePath"/> escapes the assets root.</exception>
    Task<string> SaveAsync(string aRelativePath, byte[] aContent, CancellationToken aCancellationToken = default);

    /// <summary>Writes a file under the assets root from a stream, so a long film is never held in memory whole (BRD-347).</summary>
    /// <param name="aRelativePath">Relative path within the assets root.</param>
    /// <param name="aContent">The content, read to its end.</param>
    /// <param name="aCancellationToken">Token to cancel the write.</param>
    /// <returns>The absolute storage path.</returns>
    /// <exception cref="System.ArgumentException"><paramref name="aRelativePath"/> escapes the assets root.</exception>
    Task<string> SaveAsync(string aRelativePath, Stream aContent, CancellationToken aCancellationToken = default);

    /// <summary>The folder every stored file lives under (REQ-FN-136, REQ-UI-157).</summary>
    string RootPath { get; }

    /// <summary>
    /// Deletes one stored file. Refuses (returns false) a path outside <see cref="RootPath"/>; a file that is
    /// already gone counts as deleted (REQ-FN-136).
    /// </summary>
    /// <param name="aFullPath">The full path of the file.</param>
    /// <returns>True when the file is gone afterwards; false when the path is outside the storage folder.</returns>
    bool TryDelete(string aFullPath);
}
