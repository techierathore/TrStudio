namespace TrStudio.Engine.Infrastructure.Storage;

/// <summary>
/// REQ-UI-157: how much room a user's library takes on the Mac: the sum of every file under the library folder.
/// </summary>
public static class LibrarySize
{
    /// <summary>The folder of the other users' libraries inside the first owner's data folder.</summary>
    public const string OtherLibrariesFolder = "users";

    /// <summary>Adds up the size of every file under a library folder, counting no other user's library.</summary>
    /// <param name="aLibraryFolder">The library folder.</param>
    /// <param name="aSkipOtherLibraries">True for the data folder of the first owner, which holds other users' libraries under <c>users</c>.</param>
    /// <returns>The size in bytes; 0 when the folder does not exist.</returns>
    public static long MeasureBytes(string aLibraryFolder, bool aSkipOtherLibraries)
    {
        if (string.IsNullOrWhiteSpace(aLibraryFolder) || !Directory.Exists(aLibraryFolder))
        {
            return 0;
        }

        var vTotal = 0L;
        var vPending = new Stack<string>();
        vPending.Push(aLibraryFolder);
        while (vPending.Count > 0)
        {
            var vFolder = vPending.Pop();
            try
            {
                foreach (var vFile in Directory.EnumerateFiles(vFolder))
                {
                    try
                    {
                        vTotal += new FileInfo(vFile).Length;
                    }
                    catch (IOException)
                    {
                        // A file that vanished while counting is not counted.
                    }
                }

                foreach (var vChild in Directory.EnumerateDirectories(vFolder))
                {
                    var vIsOthers = aSkipOtherLibraries
                        && string.Equals(vFolder, aLibraryFolder, StringComparison.Ordinal)
                        && string.Equals(Path.GetFileName(vChild), OtherLibrariesFolder, StringComparison.Ordinal);
                    if (!vIsOthers)
                    {
                        vPending.Push(vChild);
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                // A folder the app may not read is not counted.
            }
            catch (IOException)
            {
                // A folder that vanished while counting is not counted.
            }
        }

        return vTotal;
    }
}
