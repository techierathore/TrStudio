namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>
/// One fetch at a time for a model, among all apps that share the model folder. Each app opens the same small file alone: a program that ends, in whatever
/// way, lets it go with it. The file holds nothing and is never deleted. Half files wait in a folder of their own beside the locks until they are whole.
/// </summary>
internal sealed class SharedModelLock : IDisposable
{
    /// <summary>What is said when another app holds the lock for longer than a moment.</summary>
    public const string WaitingWords = "Another app is fetching this model.";

    private const string Apart = ".techierag";
    private static readonly TimeSpan cAgain = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan cMoment = TimeSpan.FromSeconds(2);
    private readonly FileStream objHeld;

    private SharedModelLock(FileStream aHeld) => objHeld = aHeld;

    /// <summary>The lock of a model: its folder below the shared one, with a dash for every slash.</summary>
    /// <param name="aRoot">The shared model folder.</param>
    /// <param name="aFolder">The model's folder below it.</param>
    /// <returns>The file.</returns>
    public static string PathOf(string aRoot, string aFolder) => Path.Combine(aRoot, Apart, "locks", $"write-{aFolder.Trim('/').Replace('/', '-')}.lock");

    /// <summary>A new place for a half file; nobody else has it.</summary>
    /// <param name="aRoot">The shared model folder.</param>
    /// <param name="aBelow">Where the file goes below it when it is whole.</param>
    /// <param name="aEnd">What the half file's name ends with.</param>
    /// <returns>The path; nothing is made yet.</returns>
    public static string NewStaging(string aRoot, string aBelow, string aEnd) => Path.Combine(aRoot, Apart, "staging", Guid.NewGuid().ToString("N"), aBelow + aEnd);

    /// <summary>Where a half file goes when it is whole; null for a path that is not in the staging folder.</summary>
    /// <param name="aPath">The half file.</param>
    /// <returns>The place, still with the end of the half file's name.</returns>
    public static string? TargetOf(string aPath)
    {
        const string cMark = $"/{Apart}/staging/";
        return aPath.IndexOf(cMark, StringComparison.Ordinal) is > 0 and var vAt && aPath.IndexOf('/', vAt + cMark.Length) is > 0 and var vEnd ? aPath[..vAt] + aPath[vEnd..] : null;
    }

    /// <summary>Takes away the empty folders a half file leaves in the staging folder.</summary>
    /// <param name="aPath">The half file, which is gone.</param>
    public static void TidyStaging(string aPath)
    {
        if (TargetOf(aPath) is null)
        {
            return;
        }

        for (var vFolder = Path.GetDirectoryName(aPath); vFolder is not null && Path.GetFileName(vFolder) != "staging"; vFolder = Path.GetDirectoryName(vFolder))
        {
            try
            {
                Directory.Delete(vFolder, false);
            }
            catch (Exception vStays) when (vStays is IOException or UnauthorizedAccessException)
            {
                // Something is still in it, or it is gone already.
                if (Directory.Exists(vFolder))
                {
                    return;
                }
            }
        }
    }

    /// <summary>Takes the lock when nobody has it now.</summary>
    /// <param name="aRoot">The shared model folder.</param>
    /// <param name="aFolder">The model's folder below it.</param>
    /// <returns>The lock, to be let go when the work is over; null when another has it.</returns>
    public static SharedModelLock? TryTake(string aRoot, string aFolder)
    {
        var vPath = PathOf(aRoot, aFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(vPath)!);
        try
        {
            return new SharedModelLock(new FileStream(vPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
        }
        catch (IOException) when (File.Exists(vPath))
        {
            return null;
        }
    }

    /// <summary>Waits until the lock is free and takes it.</summary>
    /// <param name="aRoot">The shared model folder.</param>
    /// <param name="aFolder">The model's folder below it.</param>
    /// <param name="aWaits">Told once, when the wait is longer than a moment.</param>
    /// <param name="aCancellationToken">Ends the wait.</param>
    /// <returns>The lock, to be let go when the work is over.</returns>
    public static async Task<SharedModelLock> TakeAsync(string aRoot, string aFolder, Action aWaits, CancellationToken aCancellationToken)
    {
        var vStart = Environment.TickCount64;
        var vIsTold = false;
        while (true)
        {
            aCancellationToken.ThrowIfCancellationRequested();
            if (TryTake(aRoot, aFolder) is { } vTaken)
            {
                return vTaken;
            }

            if (!vIsTold && Environment.TickCount64 - vStart >= cMoment.TotalMilliseconds)
            {
                vIsTold = true;
                aWaits();
            }

            await Task.Delay(cAgain, aCancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public void Dispose() => objHeld.Dispose();
}
