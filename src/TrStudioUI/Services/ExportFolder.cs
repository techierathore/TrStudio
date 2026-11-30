namespace TrStudioUI.Services;

/// <summary>
/// Chooses the folder an exported clip is written to (REQ-UI-153). The owner's own library exports to
/// <c>Movies/TrStudio</c>; a test library (named <c>test-</c> followed by a name) exports to an
/// <c>Exports</c> folder inside the library folder, never to the owner's Movies folder. Pure, so the
/// episode export can reuse it.
/// </summary>
public static class ExportFolder
{
    /// <summary>The folder inside a test library that holds its exports.</summary>
    public const string TestExportsFolder = "Exports";

    /// <summary>Whether a library name marks a test library.</summary>
    /// <param name="aLibraryName">The library name; null or empty for the owner's own library.</param>
    public static bool IsTestLibrary(string? aLibraryName) =>
        !string.IsNullOrEmpty(aLibraryName) && aLibraryName.StartsWith("test-", StringComparison.Ordinal);

    /// <summary>Picks the export folder.</summary>
    /// <param name="aLibraryFolder">The open library's data folder.</param>
    /// <param name="aLibraryName">The library name (for a test library <c>test-&lt;name&gt;</c>); null for the owner's own.</param>
    /// <param name="aMoviesFolder">The Mac's Movies folder (in the sandbox, the container's link to it).</param>
    /// <returns>The folder the MP4 files go into.</returns>
    public static string For(string aLibraryFolder, string? aLibraryName, string aMoviesFolder) =>
        IsTestLibrary(aLibraryName)
            ? Path.Combine(aLibraryFolder, TestExportsFolder)
            : Path.Combine(aMoviesFolder, "TrStudio");
}
