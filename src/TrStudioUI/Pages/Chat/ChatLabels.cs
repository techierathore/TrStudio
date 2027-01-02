using TrStudio.Models.Contracts;

namespace TrStudioUI.Pages.Chat;

/// <summary>The words the Chat page uses for who answers.</summary>
internal static class ChatLabels
{
    /// <summary>Who this is, before the model's name.</summary>
    public static string Who(StudioChatProvider aProvider) => aProvider switch
    {
        StudioChatProvider.LmStudio => "LM Studio",
        StudioChatProvider.ThisApp => "This app",
        StudioChatProvider.Connected => "Connected",
        _ => "Nobody",
    };

    /// <summary>One line for the list: who, which model, which version, the first words of its note, and whether the words leave this Mac. The whole note stands below the box.</summary>
    public static string Line(StudioChatModel aModel) =>
        $"{Who(aModel.Choice.Provider)}: {aModel.Name}{Version(aModel.Choice)}{(aModel.Note.Length == 0 ? string.Empty : $" · {char.ToLowerInvariant(aModel.Note[0])}{aModel.Note[1..].Split(',')[0]}")}{(aModel.IsRemote ? " · leaves this Mac" : string.Empty)}{(aModel.Problem is null ? string.Empty : " · cannot answer")}";

    /// <summary>The model of a chat when it is not in the list now.</summary>
    public static string Line(StudioChatModelChoice aChoice) => $"{Who(aChoice.Provider)}: {aChoice.ModelId}{Version(aChoice)} · not there now";

    /// <summary>The name below an answer.</summary>
    public static string Short(StudioChatModelChoice? aChoice, IEnumerable<StudioChatModel> aModels) =>
        aChoice is null ? string.Empty : $"{Who(aChoice.Provider)}: {aModels.FirstOrDefault(aModel => aModel.Choice == aChoice)?.Name ?? aChoice.ModelId}";

    /// <summary>One value for the list box; the parts are kept apart by a sign that no name has.</summary>
    public static string Key(StudioChatModelChoice aChoice) => string.Join('\u001f', aChoice.Provider, aChoice.ModelId, aChoice.Revision, aChoice.Format);

    /// <summary>A tool in plain words. A tool without words of its own keeps its name.</summary>
    public static string Tool(string aName) => aName switch
    {
        "search-library" => "Search my library",
        "search-chats" => "Search my other chats",
        "remember" => "Remember a line",
        "read-field" => "Read a field in another program",
        "write-field" => "Write in a field of another program",
        _ => aName,
    };

    /// <summary>One chat, two chats.</summary>
    public static string Count(int aNumber, string aWord) => $"{aNumber} {aWord}{(aNumber == 1 ? string.Empty : "s")}";

    private static string Version(StudioChatModelChoice aChoice) =>
        string.Join(" ", new[] { aChoice.Revision, aChoice.Format }.Where(aWord => !string.IsNullOrEmpty(aWord))) is { Length: > 0 } vWords ? $" ({vWords})" : string.Empty;
}
