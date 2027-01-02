using System.Text.Json.Serialization;
using TrStudio.Models.Contracts;

namespace TrStudioUI.Pages.Chat;

// The page's own copy of the Chat module's types that the shared contract has no name for yet: the screens do not reference the engine.
// They go when the integration window moves these types to TrStudio.Models. ChatPageTests sends them through the real routes, so the two cannot drift.

/// <summary>A persona or character.</summary>
public sealed record ChatPersonaDto(Guid PersonaId, string Name, string Description, string Instructions, bool IsCard);

/// <summary>A character card file.</summary>
public sealed record ChatCardFileDto(string FileName, byte[] Content);

/// <summary>Something that is remembered.</summary>
public sealed record ChatMemoryDto(Guid MemoryId, Guid? ProjectId, Guid? PersonaId, string Text, DateTime CreatedUtc);

/// <summary>The short text for the older part of a chat.</summary>
public sealed record ChatCompactionDto(Guid UpToMessageId, int Messages, string Text, DateTime CreatedUtc);

/// <summary>Who speaks in a chat, where it came from and its short text.</summary>
public sealed record ChatDetailsDto
{
    /// <summary>The personas in it.</summary>
    public IReadOnlyList<ChatPersonaDto> Speakers { get; init; } = [];

    /// <summary>Who answers next in a group.</summary>
    public Guid? NextSpeakerId { get; init; }

    /// <summary>The speaker's name by message.</summary>
    public IReadOnlyDictionary<Guid, string> SpeakerNames { get; init; } = new Dictionary<Guid, string>();

    /// <summary>Where an imported chat came from.</summary>
    public string? Origin { get; init; }

    /// <summary>How many of the first messages were imported.</summary>
    public int Imported { get; init; }

    /// <summary>The short text.</summary>
    public ChatCompactionDto? Compaction { get; init; }

    /// <summary>The provider on the internet that is chosen in this chat; null when there is none.</summary>
    public string? OnlineProvider { get; init; }
}

/// <summary>The personas of a chat.</summary>
public sealed record ChatSpeakersDto(IReadOnlyList<Guid> PersonaIds);

/// <summary>A message for the model the user sees, and for no other; with a persona, that member of the group answers.</summary>
public sealed record ChatAskRequestDto(StudioChatModelChoice Model, StudioChatSendRequest Request, Guid? PersonaId);

/// <summary>Shortens a chat with the model the user sees, and with no other.</summary>
public sealed record ChatCompactRequestDto(StudioChatModelChoice Model);

/// <summary>An export of another program.</summary>
public sealed record ChatImportRequestDto(string FileName, byte[] Content, Guid? ProjectId);

/// <summary>What an import did.</summary>
public sealed record ChatImportResultDto(string Origin, IReadOnlyList<StudioChatSession> Sessions, int Messages, int LeftOut, int AttachmentsNotTaken);

/// <summary>A chat that was saved as a file.</summary>
public sealed record ChatExportDto(string FileName, string? SavedAt);

/// <summary>Two models and one question.</summary>
public sealed record ChatCompareRequestDto(StudioChatModelChoice First, StudioChatModelChoice Second, Guid? ProjectId, string? Instructions, string Title);

/// <summary>The two chats of a comparison.</summary>
public sealed record ChatComparisonDto(Guid CompareId, StudioChatSession First, StudioChatSession Second);

/// <summary>What tools may do.</summary>
public sealed record ChatToolSettingsDto(bool ReadOnly, bool DesktopActions, IReadOnlyList<string> TurnedOn);

/// <summary>A tool.</summary>
public sealed record ChatToolInfoDto(string Name, string Line, bool IsReadOnly, bool IsDesktop);

/// <summary>The settings and the tools there are.</summary>
public sealed record ChatToolBoardDto(ChatToolSettingsDto Settings, IReadOnlyList<ChatToolInfoDto> Tools);

/// <summary>The file kinds.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChatExportKindDto>))]
public enum ChatExportKindDto
{
    /// <summary>Text with headings.</summary>
    Markdown,

    /// <summary>A file that can be imported again.</summary>
    Json,
}
