using Microsoft.Extensions.Configuration;
using TrStudio.Engine.Infrastructure.Data;

namespace TrStudio.Engine.Infrastructure.Jobs;

/// <summary>
/// This open copy of TrStudio among all that are open on the same library (REQ-NFR-007). Each holds a small file beside the library for as long as it is
/// open; the system lets go of it when the copy ends, also when it ends by a crash. So a copy can tell whether the one that sent a job still works on it.
/// </summary>
public sealed class OpenCopies : IDisposable
{
    private readonly string? strFolder;
    private readonly FileStream? objOwn;

    /// <summary>Marks this copy as open.</summary>
    /// <param name="aSettings">Names the library's file; without one there is only one copy.</param>
    public OpenCopies(IConfiguration? aSettings = null)
    {
        if (aSettings?[LocalStoreOptions.DatabasePathKey] is not { Length: > 0 } vLibrary || Path.GetDirectoryName(Path.GetFullPath(vLibrary)) is not { } vHome)
        {
            return;
        }

        strFolder = Path.Combine(vHome, "open-copies");
        Directory.CreateDirectory(strFolder);
        objOwn = new FileStream(PathOf(Id), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
    }

    /// <summary>This copy's name.</summary>
    public string Id { get; } = Guid.NewGuid().ToString("N");

    /// <summary>Whether a copy is open now: this one or another.</summary>
    /// <param name="aId">Its name, as it stands on a job; null for a job from before copies had one.</param>
    public bool IsOpen(string? aId)
    {
        if (aId == Id)
        {
            return true;
        }

        if (strFolder is null || !Guid.TryParseExact(aId, "N", out _) || !File.Exists(PathOf(aId!)))
        {
            return false;
        }

        try
        {
            // Whoever holds it lets nobody else in. One that can be opened was left behind, and is taken away.
            using var vLeft = new FileStream(PathOf(aId!), FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            return false;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (Exception vException) when (vException is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <inheritdoc/>
    public void Dispose() => objOwn?.Dispose();

    private string PathOf(string aId) => Path.Combine(strFolder!, aId + ".open");
}
