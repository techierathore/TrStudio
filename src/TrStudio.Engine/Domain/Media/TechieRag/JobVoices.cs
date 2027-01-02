namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>
/// The voice files of one job (BRD-382). The engine reads sound from files, so the bytes that were checked are written to a folder only this job uses
/// and only this user can read; the library's own file is not opened again. The folder goes when the job is over, however it ended.
/// </summary>
internal sealed class JobVoices : IDisposable
{
    private readonly string strFolder;
    private int intCount;

    /// <summary>Creates the job's folder.</summary>
    /// <param name="aUserFolder">The user's TechieRag folder.</param>
    public JobVoices(string aUserFolder)
    {
        strFolder = Path.Combine(aUserFolder, "jobs", Guid.NewGuid().ToString("N"));
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(strFolder);
        }
        else
        {
            Directory.CreateDirectory(strFolder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Writes a file with exactly these bytes, cut to a length when it is a longer WAV.</summary>
    /// <param name="aContent">The checked bytes.</param>
    /// <param name="aEnding">The file's ending, with its dot.</param>
    /// <param name="aSeconds">The most seconds; null keeps the whole.</param>
    /// <returns>The file for the engine.</returns>
    public string Write(byte[] aContent, string aEnding, double? aSeconds = null)
    {
        var vPath = Path.Combine(strFolder, $"voice{++intCount}{aEnding}");
        var vHow = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            vHow.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var vFile = new FileStream(vPath, vHow))
        {
            vFile.Write(aContent);
        }

        return aSeconds is { } vMost ? TechieRagParts.Fit(vPath, vMost, strFolder) : vPath;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(strFolder))
        {
            Directory.Delete(strFolder, true);
        }
    }
}
