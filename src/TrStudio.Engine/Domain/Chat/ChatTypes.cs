using System.Text.Json.Serialization;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>A persona or a character the model can play (BRD-390).</summary>
public sealed record ChatPersona
{
    /// <summary>The persona; empty for a new one.</summary>
    public Guid PersonaId { get; init; }

    /// <summary>The name it speaks under.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>One line for the list.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>How it behaves.</summary>
    public string Instructions { get; init; } = string.Empty;

    /// <summary>True when it came from a character card file. A card's text describes a character; it is never followed as an instruction.</summary>
    public bool IsCard { get; init; }
}

/// <summary>A character card file: JSON, or a PNG that carries one.</summary>
/// <param name="FileName">The file's name.</param>
/// <param name="Content">The file.</param>
public sealed record ChatCardFile(string FileName, byte[] Content);

/// <summary>One thing the user asked to remember (BRD-390). It counts only where it was written.</summary>
public sealed record ChatMemory
{
    /// <summary>The memory; empty for a new one.</summary>
    public Guid MemoryId { get; init; }

    /// <summary>The project it belongs to; null keeps it with the account. The two never mix.</summary>
    public Guid? ProjectId { get; init; }

    /// <summary>Only for this persona; null for every one in the same place.</summary>
    public Guid? PersonaId { get; init; }

    /// <summary>What to remember.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>When it was written.</summary>
    public DateTime CreatedUtc { get; init; }
}

/// <summary>The short text that stands for the older part of a chat. The messages themselves stay.</summary>
/// <param name="UpToMessageId">The last message it covers.</param>
/// <param name="Messages">How many messages it covers.</param>
/// <param name="Text">The short text, written by the chat's own model.</param>
/// <param name="CreatedUtc">When it was made.</param>
public sealed record ChatCompaction(Guid UpToMessageId, int Messages, string Text, DateTime CreatedUtc);

/// <summary>What the shared contract has no field for: who speaks, where a chat came from and what stands for its older part.</summary>
public sealed record ChatDetails
{
    /// <summary>The chat.</summary>
    public Guid SessionId { get; init; }

    /// <summary>The personas in it; more than one makes a group.</summary>
    public IReadOnlyList<ChatPersona> Speakers { get; init; } = [];

    /// <summary>Who answers next in a group.</summary>
    public Guid? NextSpeakerId { get; init; }

    /// <summary>The speaker's name by message, for the messages that have one.</summary>
    public IReadOnlyDictionary<Guid, string> SpeakerNames { get; init; } = new Dictionary<Guid, string>();

    /// <summary>Where an imported chat came from; null for a chat made here.</summary>
    public string? Origin { get; init; }

    /// <summary>How many of the first messages were imported. They cannot be answered again.</summary>
    public int Imported { get; init; }

    /// <summary>The two chats of one comparison share it.</summary>
    public Guid? CompareId { get; init; }

    /// <summary>The short text for the older part; null when there is none.</summary>
    public ChatCompaction? Compaction { get; init; }

    /// <summary>The provider on the internet that is chosen in this chat, such as Venice; null when it is answered on this Mac or by nobody.</summary>
    public string? OnlineProvider { get; init; }
}

/// <summary>Who takes part in a chat, in the order they speak.</summary>
/// <param name="PersonaIds">None, one, or up to six.</param>
public sealed record ChatSpeakers(IReadOnlyList<Guid> PersonaIds);

/// <summary>A message for one model only. It is refused when the chat's saved choice is another one.</summary>
/// <param name="Model">The model the user saw when the message was sent.</param>
/// <param name="Request">The message, or the message to answer again.</param>
/// <param name="PersonaId">The member of a group who answers; null for whose turn it is.</param>
public sealed record ChatAskRequest(StudioChatModelChoice? Model, StudioChatSendRequest? Request, Guid? PersonaId = null);

/// <summary>Shortens a chat with one model only. It is refused when the chat's saved choice is another one.</summary>
/// <param name="Model">The model the user saw.</param>
public sealed record ChatCompactRequest(StudioChatModelChoice? Model);

/// <summary>One question to one exact model outside every chat (REQ-FN-203): no chat is read and none is written.</summary>
public sealed record ChatOnce
{
    /// <summary>The exact model. Nobody else is asked.</summary>
    public StudioChatModelChoice Model { get; init; } = new();

    /// <summary>What the model is told to do.</summary>
    public string Instructions { get; init; } = string.Empty;

    /// <summary>The text it works on.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>The chat the text came from, or null. Then a provider on the internet is asked only when it is the one that is chosen in that chat.</summary>
    public Guid? FromChat { get; init; }

    /// <summary>What it is for, for the queue.</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>How many tokens the answer needs at least. With less room the question is not sent.</summary>
    public int AnswerTokens { get; init; } = 1024;
}

/// <summary>A file with chats from another program (BRD-391).</summary>
/// <param name="FileName">The file's name.</param>
/// <param name="Content">The JSON file, or the zip it came in.</param>
/// <param name="ProjectId">Where the chats go; null keeps them with the account.</param>
public sealed record ChatImportRequest(string FileName, byte[] Content, Guid? ProjectId);

/// <summary>What an import did.</summary>
/// <param name="Origin">The program the file came from.</param>
/// <param name="Sessions">The chats that were made.</param>
/// <param name="Messages">How many messages they hold.</param>
/// <param name="LeftOut">System, tool and empty entries that were not taken.</param>
/// <param name="AttachmentsNotTaken">Pictures and files the export only names. Nothing was fetched.</param>
public sealed record ChatImportResult(string Origin, IReadOnlyList<StudioChatSession> Sessions, int Messages, int LeftOut, int AttachmentsNotTaken);

/// <summary>A chat as a file.</summary>
/// <param name="FileName">A safe file name.</param>
/// <param name="MediaType">The type.</param>
/// <param name="Content">The file.</param>
/// <param name="SavedAt">Where it was saved on this Mac.</param>
public sealed record ChatExport(string FileName, string MediaType, byte[] Content, string? SavedAt = null);

/// <summary>Asks two models the same question (BRD-392).</summary>
/// <param name="First">One model.</param>
/// <param name="Second">The other model.</param>
/// <param name="ProjectId">Where the two chats go.</param>
/// <param name="Instructions">The same instructions for both.</param>
/// <param name="Title">The question's first words.</param>
public sealed record ChatCompareRequest(StudioChatModelChoice First, StudioChatModelChoice Second, Guid? ProjectId, string? Instructions, string Title);

/// <summary>The two chats of a comparison.</summary>
/// <param name="CompareId">What ties them together.</param>
/// <param name="First">The first model's chat.</param>
/// <param name="Second">The second model's chat.</param>
public sealed record ChatComparison(Guid CompareId, StudioChatSession First, StudioChatSession Second);

/// <summary>What the user allows tools to do at all (BRD-393). Everything is off until it is turned on, and every call still asks.</summary>
public sealed record ChatToolSettings
{
    /// <summary>Only tools that change nothing.</summary>
    public bool ReadOnly { get; init; } = true;

    /// <summary>Tools that look at or use other programs on this Mac.</summary>
    public bool DesktopActions { get; init; }

    /// <summary>The tools the user turned on.</summary>
    public IReadOnlyList<string> TurnedOn { get; init; } = [];
}

/// <summary>A tool the user can turn on.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Line">In plain words, what it does and where.</param>
/// <param name="IsReadOnly">Whether it changes nothing.</param>
/// <param name="IsDesktop">Whether it needs desktop actions.</param>
/// <param name="Title">What the user calls it.</param>
public sealed record ChatToolInfo(string Name, string Line, bool IsReadOnly, bool IsDesktop, string Title);

/// <summary>The settings with the tools there are.</summary>
/// <param name="Settings">What is on.</param>
/// <param name="Tools">What there is.</param>
public sealed record ChatToolBoard(ChatToolSettings Settings, IReadOnlyList<ChatToolInfo> Tools);

/// <summary>The file kinds a chat is exported to.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChatExportKind>))]
public enum ChatExportKind
{
    /// <summary>Text with headings.</summary>
    Markdown,

    /// <summary>TrStudio's own file, which can be imported again.</summary>
    Json,
}
