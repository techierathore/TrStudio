using System.Text.Json;

namespace TrStudio.InProcess;

/// <summary>
/// The separate, marked folder a released copy uses for a check (REQ-NFR-026): <c>TrStudio-test-libraries/test-&lt;name&gt;</c> in the app's own
/// sandbox, with a database, an account, keys, temporary files and outputs of its own. <see cref="Prepare"/> runs before anything is written, on
/// every start. It either leaves a marked folder ready or says why not, and then the app ends: it never carries on with the owner's library.
/// </summary>
public static class TestWorkspace
{
    /// <summary>The file that marks a folder as a test workspace. The app writes it first; a folder without it is not opened.</summary>
    public const string MarkerFile = "test-workspace.json";

    /// <summary>The argument that removes a workspace instead of opening it.</summary>
    public const string RemoveArgument = "--remove-library";

    /// <summary>The first word of a refusal, for the scripts.</summary>
    public const string Refused = "REFUSED";

    /// <summary>The line the log and the output hold once a workspace is ready, for the scripts.</summary>
    public const string ReadyLine = "Test workspace ready:";

    /// <summary>The user of a workspace. AppManager never hears of it.</summary>
    public const string UserId = "test-workspace-owner";

    /// <summary>The temporary folder inside a workspace.</summary>
    public const string TemporaryFolder = "tmp";

    /// <summary>Checks the workspace, and makes it when it is new.</summary>
    /// <param name="aLibrary">What the arguments chose.</param>
    /// <param name="aAppDataArea">The app's data area.</param>
    /// <param name="aAnotherCopyRuns">Whether another copy of the app is open.</param>
    /// <returns>Null when the app may start, on its own library or in the workspace; otherwise why it may not.</returns>
    public static string? Prepare(DesktopLibrary aLibrary, string aAppDataArea, Func<bool> aAnotherCopyRuns)
    {
        ArgumentNullException.ThrowIfNull(aLibrary);
        ArgumentNullException.ThrowIfNull(aAnotherCopyRuns);
        if (aLibrary.Refusal is not null || !aLibrary.IsWorkspace)
        {
            return aLibrary.Refusal;
        }

        try
        {
            if (aAnotherCopyRuns())
            {
                return "TrStudio is already open. Nothing was started beside it.";
            }

            var vArea = Path.GetFullPath(aAppDataArea);
            var vFolder = Path.GetFullPath(aLibrary.DataFolder);
            var vParent = Path.Combine(vArea, DesktopLibrary.TestLibrariesFolder);
            if (Path.GetDirectoryName(vFolder) != vParent)
            {
                return "The test workspace is not inside the app's own folder for them.";
            }

            // The folders above first: Directory.Exists follows a link, so each is looked at by itself.
            foreach (var vAbove in new[] { vArea, vParent, vFolder, vFolder + LibraryCopies.WorkspaceEnding })
            {
                if (IsLink(vAbove))
                {
                    return $"\"{Path.GetFileName(vAbove)}\" is a link, and a test workspace follows none.";
                }
            }

            if (File.Exists(vFolder))
            {
                return "A file has the name of the test workspace.";
            }

            if (Directory.Exists(vFolder))
            {
                if (Named(Path.Combine(vFolder, MarkerFile)) != aLibrary.TestName)
                {
                    return $"The folder \"{aLibrary.TestName}\" was not made as a test workspace, so it is not opened.";
                }

                if (FirstLink(vFolder) is { } vLink)
                {
                    return $"The test workspace holds a link (\"{Path.GetRelativePath(vFolder, vLink)}\"), and it follows none.";
                }
            }
            else
            {
                Directory.CreateDirectory(vFolder);
                using var vMarker = new FileStream(Path.Combine(vFolder, MarkerFile), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                JsonSerializer.Serialize(vMarker, new Marker(aLibrary.TestName, "A test workspace of TrStudio. It holds nothing of the owner's and may be removed.", DateTime.UtcNow));
            }

            Directory.CreateDirectory(Path.Combine(vFolder, TemporaryFolder));
            return null;
        }
        catch (Exception vException) when (vException is IOException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // What cannot be checked is not started.
            return $"The test workspace could not be checked ({vException.GetType().Name}: {vException.Message}).";
        }
    }

    /// <summary>Removes a workspace that <see cref="Prepare"/> has just accepted, so only a marked folder without links can go.</summary>
    /// <param name="aLibrary">The workspace.</param>
    public static void Remove(DesktopLibrary aLibrary)
    {
        ArgumentNullException.ThrowIfNull(aLibrary);
        if (!aLibrary.IsWorkspace || Named(Path.Combine(aLibrary.DataFolder, MarkerFile)) != aLibrary.TestName)
        {
            throw new InvalidOperationException("Only a marked test workspace is removed.");
        }

        Directory.Delete(aLibrary.DataFolder, recursive: true);
        if (Directory.Exists(aLibrary.DataFolder + LibraryCopies.WorkspaceEnding))
        {
            Directory.Delete(aLibrary.DataFolder + LibraryCopies.WorkspaceEnding, recursive: true);
        }
    }

    private static bool IsLink(string aPath) => new FileInfo(aPath) is var vEntry && vEntry.LinkTarget is not null;

    private static string? FirstLink(string aFolder)
        => Directory.EnumerateFileSystemEntries(aFolder, "*", new EnumerationOptions { RecurseSubdirectories = false, AttributesToSkip = 0, IgnoreInaccessible = false })
            .Select(aEntry => IsLink(aEntry) ? aEntry : Directory.Exists(aEntry) ? FirstLink(aEntry) : null)
            .FirstOrDefault(aFound => aFound is not null);

    private static string? Named(string aMarker)
    {
        try
        {
            return IsLink(aMarker) || !File.Exists(aMarker) ? null : JsonSerializer.Deserialize<Marker>(File.ReadAllText(aMarker))?.TestWorkspace;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record Marker(string? TestWorkspace, string About, DateTime CreatedUtc);
}
