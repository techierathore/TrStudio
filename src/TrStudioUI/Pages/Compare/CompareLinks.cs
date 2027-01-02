using TrStudio.Models.Contracts;

namespace TrStudioUI.Pages.Compare;

/// <summary>
/// The addresses of the comparison of two versions (REQ-UI-217), for every screen that leads there: Try it, Gallery, Models and Chat.
/// An address only fills in the form; nothing runs before the user has checked both versions and started it.
/// </summary>
public static class CompareLinks
{
    /// <summary>The screen.</summary>
    public const string Page = "/compare/versions";

    /// <summary>Came from Try it.</summary>
    public const string FromTryIt = "try";

    /// <summary>Came from the Gallery.</summary>
    public const string FromGallery = "gallery";

    /// <summary>Came from Models.</summary>
    public const string FromModels = "models";

    /// <summary>Came from Chat.</summary>
    public const string FromChat = "chat";

    /// <summary>A new comparison with some of it filled in.</summary>
    /// <param name="aKind">pictures or video.</param>
    /// <param name="aVersionA">The first version's id.</param>
    /// <param name="aVersionB">The second version's id.</param>
    /// <param name="aPrompt">The words.</param>
    /// <param name="aFrom">Where the user came from, for the way back.</param>
    public static string New(string aKind, string? aVersionA = null, string? aVersionB = null, string? aPrompt = null, string? aFrom = null)
        => Build(("kind", aKind), ("a", aVersionA), ("b", aVersionB), ("prompt", aPrompt), ("from", aFrom));

    /// <summary>A kept comparison.</summary>
    /// <param name="aComparisonId">The comparison.</param>
    /// <param name="aFrom">Where the user came from.</param>
    public static string Open(Guid aComparisonId, string? aFrom = null) => Build(("id", aComparisonId.ToString()), ("from", aFrom));

    /// <summary>Two results of the library next to each other.</summary>
    /// <param name="aAssetA">The first result.</param>
    /// <param name="aAssetB">The second result.</param>
    /// <param name="aFrom">Where the user came from.</param>
    public static string Results(Guid aAssetA, Guid aAssetB, string? aFrom = null) => Build(("results", $"{aAssetA},{aAssetB}"), ("from", aFrom));

    /// <summary>The studio with one version chosen.</summary>
    /// <param name="aKind">pictures or video.</param>
    /// <param name="aVersionId">The version.</param>
    public static string TryIt(string aKind, string aVersionId) => $"{(aKind == ComparisonKinds.Video ? "/video" : "/image")}?version={Uri.EscapeDataString(aVersionId)}";

    /// <summary>The way back; null when the user came from nowhere this screen knows, so an address can never lead out of the app.</summary>
    /// <param name="aFrom">Where they came from.</param>
    /// <param name="aKind">pictures or video.</param>
    public static (string Href, string Label)? Back(string? aFrom, string aKind) => aFrom switch
    {
        FromTryIt => (aKind == ComparisonKinds.Video ? "/video" : "/image", "Back to Try it"),
        FromGallery => ("/gallery", "Back to Gallery"),
        FromModels => ("/admin/models", "Back to Model Library"),
        FromChat => ("/chat", "Back to Chat"),
        _ => null,
    };

    /// <summary>Reads the values of an address by name.</summary>
    /// <param name="aAddress">The whole address.</param>
    public static IReadOnlyDictionary<string, string> Read(string aAddress)
    {
        var vValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var vPair in new Uri(aAddress).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var vParts = vPair.Split('=', 2);
            vValues[Uri.UnescapeDataString(vParts[0])] = vParts.Length == 2 ? Uri.UnescapeDataString(vParts[1].Replace('+', ' ')) : string.Empty;
        }

        return vValues;
    }

    private static string Build(params (string Name, string? Value)[] aValues)
        => Page + "?" + string.Join('&', aValues.Where(aValue => !string.IsNullOrEmpty(aValue.Value)).Select(aValue => $"{aValue.Name}={Uri.EscapeDataString(aValue.Value!)}"));
}
