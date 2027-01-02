using System.Text.RegularExpressions;

namespace TrStudio.InProcess;

/// <summary>
/// Which data folder the app opens (BRD-213, owner run of 22 Nov 2026). Normally the app's own:
/// <c>TrStudio</c> under the app's data area. A Debug build started with <c>--library test-&lt;name&gt;</c>
/// opens a test library instead, <c>TrStudio-test-libraries/&lt;name&gt;</c> beside it, so the checks on the
/// real app never open or change the owner's library. A name that is not <c>test-</c> followed by small
/// letters, digits and dashes opens nothing: the app shows why. A released copy started with the same argument opens a marked
/// test workspace there (<see cref="TestWorkspace"/>) or ends; until 1 January 2027 it opened the owner's library instead.
/// </summary>
public sealed partial class DesktopLibrary
{
    /// <summary>The argument that names a test library.</summary>
    public const string Argument = "--library";

    /// <summary>
    /// With a test library, a Debug build started with this argument writes finished episodes to Movies/TrStudio instead of
    /// the test library's Exports folder (owner brief of 30 Nov 2026: the paid trial runs on a test library and its MP4s
    /// are left in Movies/TrStudio for the owner). Clip exports still go to the test library.
    /// </summary>
    public const string EpisodesToMoviesArgument = "--episodes-to-movies";

    /// <summary>
    /// With a test library, a Debug build started with <c>--library-root &lt;folder&gt;</c> keeps the library in that folder
    /// instead of under the app's data area. A relative folder is taken from the repository root baked into the Debug build,
    /// and the folder must lie under <c>tests/.artifacts</c> of that repository.
    /// </summary>
    public const string LibraryRootArgument = "--library-root";

    /// <summary>The only place, under the repository root, a <see cref="LibraryRootArgument"/> folder may be.</summary>
    public static readonly string[] AllowedRootUnderRepo = ["tests", ".artifacts"];

    /// <summary>The folder, beside the app's own, that holds the test libraries.</summary>
    public const string TestLibrariesFolder = "TrStudio-test-libraries";

    private DesktopLibrary(string aDataFolder, string? aRefusal, string? aTestName)
    {
        DataFolder = aDataFolder;
        Refusal = aRefusal;
        TestName = aTestName;
    }

    /// <summary>The data folder to open.</summary>
    public string DataFolder { get; }

    /// <summary>Why no library may be opened, or null.</summary>
    public string? Refusal { get; }

    /// <summary>The test library's name, or null for the app's own library.</summary>
    public string? TestName { get; }

    /// <summary>True for the test workspace of a released copy. It opens only after <see cref="TestWorkspace.Prepare"/> has accepted it.</summary>
    public bool IsWorkspace { get; private init; }

    /// <summary>True when a test library was opened with <see cref="EpisodesToMoviesArgument"/>.</summary>
    public bool EpisodesToMovies { get; private init; }

    /// <summary>Chooses the data folder from the start-up arguments.</summary>
    /// <param name="aAppDataArea">The app's data area (Mac: the container's Library folder).</param>
    /// <param name="aArguments">The process's arguments.</param>
    /// <param name="aTestLibrariesAllowed">True in a Debug build; a released copy opens its own library, or a test workspace.</param>
    /// <param name="aRepoRoot">The repository root baked into a Debug build, or null; needed for <see cref="LibraryRootArgument"/>.</param>
    /// <returns>The choice.</returns>
    public static DesktopLibrary Choose(string aAppDataArea, IReadOnlyList<string> aArguments, bool aTestLibrariesAllowed, string? aRepoRoot = null)
    {
        var vOwn = Path.Combine(aAppDataArea, "TrStudio");
        var vName = NamedLibrary(aArguments);
        if (!aTestLibrariesAllowed)
        {
            return ChooseReleased(aAppDataArea, vOwn, vName, aArguments);
        }

        if (vName is null)
        {
            return new DesktopLibrary(vOwn, null, null);
        }

        if (!TestNamePattern().IsMatch(vName))
        {
            return new DesktopLibrary(
                Path.Combine(aAppDataArea, TestLibrariesFolder, "refused"),
                $"This copy was started with a library name it does not accept (\"{vName}\"). A test library is named test- followed by small letters, digits or dashes. No library was opened.",
                null);
        }

        var vBase = Path.Combine(aAppDataArea, TestLibrariesFolder);
        var vRootArgument = ValueOf(aArguments, LibraryRootArgument);
        if (vRootArgument is not null)
        {
            var vRoot = ResolveRoot(vRootArgument, aRepoRoot);
            if (vRoot is null)
            {
                return new DesktopLibrary(
                    Path.Combine(aAppDataArea, TestLibrariesFolder, "refused"),
                    $"This copy was started with a library folder it does not accept (\"{vRootArgument}\"). A test library folder must be inside the project's tests/.artifacts folder, and only a Debug build made from the project knows where that is. No library was opened.",
                    null);
            }

            vBase = vRoot;
        }

        return new DesktopLibrary(Path.Combine(vBase, vName), null, vName)
        {
            EpisodesToMovies = aArguments.Any(aArgument => string.Equals(aArgument, EpisodesToMoviesArgument, StringComparison.Ordinal))
        };
    }

    /// <summary>
    /// A released copy: its own library when no argument asks for another one, a test workspace when a proper name does, and otherwise nothing. A
    /// check that names a library wrongly, or leaves the name out, must not end in the owner's.
    /// </summary>
    private static DesktopLibrary ChooseReleased(string aAppDataArea, string aOwn, string? aName, IReadOnlyList<string> aArguments)
    {
        var vTests = Path.Combine(aAppDataArea, TestLibrariesFolder);
        var vOther = new[] { LibraryRootArgument, EpisodesToMoviesArgument }.FirstOrDefault(aArgument => ValueOf(aArguments, aArgument) is not null);
        if (vOther is not null || (aName is null && ValueOf(aArguments, TestWorkspace.RemoveArgument) is not null))
        {
            return new DesktopLibrary(Path.Combine(vTests, "refused"), $"This copy does not accept {vOther ?? TestWorkspace.RemoveArgument + " without a library name"}. No library was opened.", null);
        }

        if (aName is null)
        {
            return new DesktopLibrary(aOwn, null, null);
        }

        return TestNamePattern().IsMatch(aName)
            ? new DesktopLibrary(Path.Combine(vTests, aName), null, aName) { IsWorkspace = true }
            : new DesktopLibrary(Path.Combine(vTests, "refused"), $"This copy was started with a library name it does not accept (\"{aName}\"). A test library is named test- followed by small letters, digits or dashes. No library was opened.", null);
    }

    private static string? NamedLibrary(IReadOnlyList<string> aArguments) => ValueOf(aArguments, Argument);

    private static string? ValueOf(IReadOnlyList<string> aArguments, string aName)
    {
        for (var vIndex = 0; vIndex < aArguments.Count; vIndex++)
        {
            var vArgument = aArguments[vIndex];
            if (string.Equals(vArgument, aName, StringComparison.Ordinal))
            {
                return vIndex + 1 < aArguments.Count ? aArguments[vIndex + 1] : string.Empty;
            }

            if (vArgument.StartsWith(aName + "=", StringComparison.Ordinal))
            {
                return vArgument[(aName.Length + 1)..];
            }
        }

        return null;
    }

    /// <summary>The full folder, or null when it is not inside tests/.artifacts of the repository.</summary>
    private static string? ResolveRoot(string aFolder, string? aRepoRoot)
    {
        if (string.IsNullOrWhiteSpace(aRepoRoot) || string.IsNullOrWhiteSpace(aFolder))
        {
            return null;
        }

        var vRepo = Path.GetFullPath(aRepoRoot);
        var vFolder = Path.GetFullPath(aFolder, vRepo);
        var vAllowed = Path.GetFullPath(Path.Combine([vRepo, .. AllowedRootUnderRepo]))
            .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var vWithSeparator = vFolder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return vWithSeparator.Length > vAllowed.Length && vWithSeparator.StartsWith(vAllowed, StringComparison.Ordinal)
            ? vFolder
            : null;
    }

    [GeneratedRegex("^test-[a-z0-9-]{1,40}$")]
    private static partial Regex TestNamePattern();
}
