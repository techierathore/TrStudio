namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>A file found in the shared model folder.</summary>
/// <param name="Path">The path below the folder, with forward slashes.</param>
/// <param name="FullPath">Where it is.</param>
/// <param name="Size">Its size.</param>
/// <param name="Ticks">Its date.</param>
internal sealed record FoundFile(string Path, string FullPath, long Size, long Ticks);

/// <summary>
/// Reads the names, sizes and heads of the files in the one model folder all apps of this Mac user share (REQ-UI-215). It changes nothing, looks nowhere
/// else, and does not follow a link that leaves the folder. Hidden folders, such as the one for locks and half files, are never read.
/// </summary>
internal static class SharedModelFolder
{
    /// <summary>Where TechieRag's package keeps its versions. Only the package lists, writes and removes there.</summary>
    public const string Media = "media/";

    private const int MostFiles = 20_000;
    private const int MostDepth = 8;

    /// <summary>A folder without the slash at its end.</summary>
    public static string Trim(string aFolder) => aFolder.TrimEnd('/');

    /// <summary>Whether a path is below a folder by its name. A path with a step back in it is not.</summary>
    public static bool IsBelow(string aFolder, string aPath) => aPath.StartsWith(Trim(aFolder) + "/", StringComparison.Ordinal) && !aPath.Split('/').Contains("..");

    /// <summary>Whether the folder is there and the Mac does not let this app read it.</summary>
    public static bool IsClosed(string aFolder)
    {
        try
        {
            // Asking for the first entry is enough: the Mac refuses it where it refuses the folder.
            _ = Directory.Exists(aFolder) && Directory.EnumerateFileSystemEntries(aFolder).Any();
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Lists the files.</summary>
    public static IReadOnlyList<FoundFile> Read(string aFolder, CancellationToken aCancellationToken)
    {
        var vFiles = new List<FoundFile>();
        var vRoot = Trim(ModelFileFacts.RealPath(aFolder));
        Walk(aFolder, string.Empty, 0, [vRoot]);
        return vFiles;

        void Walk(string aPlace, string aBelow, int aDepth, HashSet<string> aAbove)
        {
            aCancellationToken.ThrowIfCancellationRequested();
            IEnumerable<FileSystemInfo> vEntries;
            try
            {
                vEntries = new DirectoryInfo(aPlace).EnumerateFileSystemInfos().OrderBy(aEntry => aEntry.Name, StringComparer.Ordinal).ToArray();
            }
            catch (Exception vClosed) when (vClosed is IOException or UnauthorizedAccessException)
            {
                return;
            }

            foreach (var vEntry in vEntries)
            {
                if (vFiles.Count >= MostFiles || vEntry.Name.StartsWith('.') || vEntry.Name.EndsWith(".part", StringComparison.Ordinal))
                {
                    continue;
                }

                var vReal = vEntry.FullName;
                if (vEntry.LinkTarget is not null)
                {
                    vReal = ModelFileFacts.RealPath(vEntry.FullName);
                    if (!vReal.StartsWith(vRoot + "/", StringComparison.Ordinal))
                    {
                        continue;
                    }
                }

                var vBelow = aBelow.Length == 0 ? vEntry.Name : $"{aBelow}/{vEntry.Name}";
                if (Directory.Exists(vReal))
                {
                    var vWhole = ModelFileFacts.RealPath(vReal);
                    if (aDepth < MostDepth && aAbove.Add(vWhole))
                    {
                        Walk(vEntry.FullName, vBelow, aDepth + 1, aAbove);
                        aAbove.Remove(vWhole);
                    }
                }
                else if (File.Exists(vReal))
                {
                    var vFacts = new FileInfo(vReal);
                    vFiles.Add(new FoundFile(vBelow, vEntry.FullName, vFacts.Length, vFacts.LastWriteTimeUtc.Ticks));
                }
            }
        }
    }
}
