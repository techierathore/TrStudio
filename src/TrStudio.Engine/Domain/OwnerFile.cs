namespace TrStudio.Engine.Domain;

/// <summary>A file the owner names on a Terminal command (BRD-337, BRD-348). The sandboxed app may read only some folders, and says which.</summary>
public static class OwnerFile
{
    /// <summary>The folders in the owner's home the sandboxed app may read; its entitlements name the same ones.</summary>
    public static readonly string[] ReadableFolders = ["FamilyCartoon", "Movies"];

    /// <summary>Opens the file for reading; nothing is written to it.</summary>
    /// <param name="aPath">The path as typed; <c>~/</c> is the owner's real home.</param>
    /// <param name="aHome">The owner's real home folder.</param>
    /// <returns>The open file.</returns>
    /// <exception cref="ArgumentException">The file is missing or may not be read; the message is plain words.</exception>
    public static FileStream Open(string aPath, string aHome)
    {
        var vPath = Path.GetFullPath(aPath.StartsWith("~/", StringComparison.Ordinal) ? Path.Combine(aHome, aPath[2..]) : aPath);
        try
        {
            return new FileStream(vPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (UnauthorizedAccessException)
        {
            // What the sandbox answers for a file outside the folders its entitlements name.
            throw new ArgumentException($"TrStudio may not read {vPath}. It can read files in {string.Join(" and ", ReadableFolders.Select(aFolder => Path.Combine(aHome, aFolder) + "/"))}; put the file there");
        }
        catch (IOException vException)
        {
            throw new ArgumentException(vException is FileNotFoundException or DirectoryNotFoundException ? $"{vPath} was not found" : $"{vPath} could not be read: {vException.Message}");
        }
    }
}
