using System.Globalization;
using System.Text.Json;

namespace TrStudioUI.Navigation;

/// <summary>
/// Pure rules the Library and the studios share (no Razor, no network), so they can be unit-tested:
/// reading the <c>?preset=</c> and <c>?prompt=</c> queries, adding an active style to a prompt,
/// building the picture request params, the Library search and the Prompt Studio token labels.
/// </summary>
public static class StudioPresets
{
    /// <summary>The preset type a Style preset is saved with (the API's wire word).</summary>
    public const string StyleType = "style-preset";

    /// <summary>Reads the <c>preset</c> id the Library carries when a preset is used, or null.</summary>
    /// <param name="aUri">The current absolute URI.</param>
    public static Guid? ReadPresetId(string aUri) =>
        Guid.TryParse(ReadValue(aUri, "preset"), out var vId) ? vId : null;

    /// <summary>Reads one decoded query value from an absolute URI, or null when absent.</summary>
    /// <param name="aUri">The current absolute URI.</param>
    /// <param name="aKey">The query key.</param>
    public static string? ReadValue(string aUri, string aKey)
    {
        if (string.IsNullOrWhiteSpace(aUri) || !Uri.TryCreate(aUri, UriKind.Absolute, out var vParsed) || string.IsNullOrEmpty(vParsed.Query))
        {
            return null;
        }

        foreach (var vPair in vParsed.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var vEquals = vPair.IndexOf('=');
            var vKey = vEquals >= 0 ? vPair[..vEquals] : vPair;
            if (string.Equals(vKey, aKey, StringComparison.Ordinal))
            {
                return Uri.UnescapeDataString((vEquals >= 0 ? vPair[(vEquals + 1)..] : string.Empty).Replace('+', ' '));
            }
        }

        return null;
    }

    /// <summary>
    /// REQ-UI-141: a studio opened from Prompt Studio (it carries a new prompt) shows no earlier
    /// picture or clip; only a plain visit reopens the last run.
    /// </summary>
    /// <param name="aUri">The current absolute URI.</param>
    public static bool ShouldReopenLastRun(string aUri) => ReadValue(aUri, "prompt") is null;

    /// <summary>REQ-FN-127: the prompt that is really sent: the creator's prompt followed by the active style text.</summary>
    /// <param name="aPrompt">The prompt the creator typed.</param>
    /// <param name="aStyle">The active style text, or empty when no style is on.</param>
    public static string ApplyStyle(string? aPrompt, string? aStyle)
    {
        var vPrompt = (aPrompt ?? string.Empty).Trim();
        var vStyle = (aStyle ?? string.Empty).Trim();
        if (vStyle.Length == 0)
        {
            return vPrompt;
        }

        return vPrompt.Length == 0 ? vStyle : $"{vPrompt.TrimEnd('.', ',', ' ')}, {vStyle}";
    }

    /// <summary>REQ-FN-127: the picture request's params JSON; the <c>prompt</c> carries the active style.</summary>
    /// <param name="aText">The text params (including <c>prompt</c>).</param>
    /// <param name="aNumbers">The number params.</param>
    /// <param name="aFlags">The on/off params.</param>
    /// <param name="aStyle">The active style text, or empty.</param>
    public static string BuildParamsJson(
        IEnumerable<KeyValuePair<string, string?>> aText,
        IEnumerable<KeyValuePair<string, double>> aNumbers,
        IEnumerable<KeyValuePair<string, bool>> aFlags,
        string? aStyle)
    {
        var vBag = new Dictionary<string, object?>();
        foreach (var vPair in aText)
        {
            vBag[vPair.Key] = vPair.Value;
        }

        foreach (var vPair in aNumbers)
        {
            vBag[vPair.Key] = vPair.Value;
        }

        foreach (var vPair in aFlags)
        {
            vBag[vPair.Key] = vPair.Value;
        }

        if (!string.IsNullOrWhiteSpace(aStyle))
        {
            var vPrompt = vBag.TryGetValue("prompt", out var vValue) ? vValue as string : null;
            vBag["prompt"] = ApplyStyle(vPrompt, aStyle);
        }

        return JsonSerializer.Serialize(vBag);
    }

    /// <summary>REQ-UI-136: the Library search finds a preset by its name, its text or one of its tags.</summary>
    /// <param name="aName">The preset name.</param>
    /// <param name="aText">The preset content.</param>
    /// <param name="aTags">The preset tags.</param>
    /// <param name="aSearch">What the creator typed.</param>
    public static bool SearchMatches(string aName, string aText, IEnumerable<string> aTags, string? aSearch)
    {
        if (string.IsNullOrWhiteSpace(aSearch))
        {
            return true;
        }

        var vHay = $"{aName} {aText} {string.Join(' ', aTags)}";
        return vHay.Contains(aSearch.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>REQ-UI-149: the label beside the Model box: whether the chosen model takes a picture.</summary>
    /// <param name="aTakesPicture">Whether the chosen model takes a picture (the registry's vision flag).</param>
    public static string VisionLabel(bool aTakesPicture) => aTakesPicture ? "Takes a picture" : "Text only";

    /// <summary>REQ-UI-140: the label for the open chat's own tokens.</summary>
    /// <param name="aTokens">The tokens of this chat only.</param>
    public static string ChatTokensLabel(int aTokens) =>
        $"this chat: {aTokens.ToString("N0", CultureInfo.InvariantCulture)} tokens";

    /// <summary>REQ-UI-140: the label for the month's tokens over all chats.</summary>
    /// <param name="aTokens">The tokens of the month.</param>
    public static string MonthTokensLabel(int aTokens) =>
        $"{aTokens.ToString("N0", CultureInfo.InvariantCulture)} tokens this month";
}
