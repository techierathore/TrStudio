using System.Text.RegularExpressions;

namespace TrStudio.InProcess;

/// <summary>
/// Which data folder the app opens (BRD-213, owner run of 22 Nov 2026). Normally the app's own:
/// <c>TrStudio</c> under the app's data area. A Debug build started with <c>--library test-&lt;name&gt;</c>
/// opens a test library instead, <c>TrStudio-test-libraries/&lt;name&gt;</c> beside it, so the checks on the
/// real app never open or change the owner's library. A name that is not <c>test-</c> followed by small
/// letters, digits and dashes opens nothing: the app shows why.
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

    /// <summary>True when a test library was opened with <see cref="EpisodesToMoviesArgument"/>.</summary>
    public bool EpisodesToMovies { get; private init; }

    /// <summary>Chooses the data folder from the start-up arguments.</summary>
    /// <param name="aAppDataArea">The app's data area (Mac: the container's Library folder).</param>
    /// <param name="aArguments">The process's arguments.</param>
    /// <param name="aTestLibrariesAllowed">True in a Debug build; a released copy always opens its own library.</param>
    /// <returns>The choice.</returns>
    public static DesktopLibrary Choose(string aAppDataArea, IReadOnlyList<string> aArguments, bool aTestLibrariesAllowed)
    {
        var vOwn = Path.Combine(aAppDataArea, "TrStudio");
        var vName = NamedLibrary(aArguments);
        if (vName is null)
        {
            return new DesktopLibrary(vOwn, null, null);
        }

        if (!aTestLibrariesAllowed)
        {
            // A released copy always opens the app's own library.
            return new DesktopLibrary(vOwn, null, null);
        }

        if (!TestNamePattern().IsMatch(vName))
        {
            return new DesktopLibrary(
                Path.Combine(aAppDataArea, TestLibrariesFolder, "refused"),
                $"This copy was started with a library name it does not accept (\"{vName}\"). A test library is named test- followed by small letters, digits or dashes. No library was opened.",
                null);
        }

        return new DesktopLibrary(Path.Combine(aAppDataArea, TestLibrariesFolder, vName), null, vName)
        {
            EpisodesToMovies = aArguments.Any(aArgument => string.Equals(aArgument, EpisodesToMoviesArgument, StringComparison.Ordinal))
        };
    }

    private static string? NamedLibrary(IReadOnlyList<string> aArguments)
    {
        for (var vIndex = 0; vIndex < aArguments.Count; vIndex++)
        {
            var vArgument = aArguments[vIndex];
            if (string.Equals(vArgument, Argument, StringComparison.Ordinal))
            {
                return vIndex + 1 < aArguments.Count ? aArguments[vIndex + 1] : string.Empty;
            }

            if (vArgument.StartsWith(Argument + "=", StringComparison.Ordinal))
            {
                return vArgument[(Argument.Length + 1)..];
            }
        }

        return null;
    }

    [GeneratedRegex("^test-[a-z0-9-]{1,40}$")]
    private static partial Regex TestNamePattern();
}
