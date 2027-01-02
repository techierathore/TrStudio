using System.Text.Json.Serialization;

namespace TrStudio.Models.Contracts;

/// <summary>Who answers in Chat. The user chooses it; the app never changes it.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioChatProvider>))]
public enum StudioChatProvider
{
    /// <summary>Nobody is chosen; sending is refused.</summary>
    None,

    /// <summary>A downloaded text model inside TrStudio.</summary>
    ThisApp,

    /// <summary>LM Studio on this Mac, which the user started.</summary>
    LmStudio,

    /// <summary>A provider the user connected; the words leave this Mac.</summary>
    Connected,
}

/// <summary>The exact text model a session talks to.</summary>
public sealed record StudioChatModelChoice
{
    /// <summary>Who answers.</summary>
    public StudioChatProvider Provider { get; set; }

    /// <summary>The version id for ThisApp; the provider's own model id for the others.</summary>
    public string ModelId { get; set; } = string.Empty;

    /// <summary>The revision, when known.</summary>
    public string? Revision { get; set; }

    /// <summary>The file format, when known. A GGUF file is never opened as an ONNX folder.</summary>
    public string? Format { get; set; }
}

/// <summary>A text model that can be chosen.</summary>
public sealed record StudioChatModel
{
    /// <summary>What to choose.</summary>
    public StudioChatModelChoice Choice { get; init; } = new();

    /// <summary>The name.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Whether it takes pictures.</summary>
    public bool TakesPictures { get; init; }

    /// <summary>Whether it can use tools.</summary>
    public bool TakesTools { get; init; }

    /// <summary>The effort levels it offers; empty when it has none.</summary>
    public IReadOnlyList<string> Efforts { get; init; } = [];

    /// <summary>True when the words leave this Mac.</summary>
    public bool IsRemote { get; init; }

    /// <summary>Why it cannot answer now; null when it can.</summary>
    public StudioError? Problem { get; init; }

    /// <summary>What the user should know about it besides that, in a few words; empty when there is nothing.</summary>
    public string Note { get; init; } = string.Empty;
}

/// <summary>Starts a chat.</summary>
public sealed record StudioChatSessionRequest
{
    /// <summary>The title; empty takes the first words.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The model.</summary>
    public StudioChatModelChoice Model { get; set; } = new();

    /// <summary>The project the chat belongs to; null keeps it with the account.</summary>
    public Guid? ProjectId { get; set; }

    /// <summary>How the model is told to behave: a persona's or character's text.</summary>
    public string? Instructions { get; set; }
}

/// <summary>One saved message.</summary>
public sealed record StudioChatMessage
{
    /// <summary>The message.</summary>
    public Guid MessageId { get; init; }

    /// <summary>user, assistant or tool.</summary>
    public string Role { get; init; } = string.Empty;

    /// <summary>The text.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>The pictures that were sent with it.</summary>
    public IReadOnlyList<Guid> PictureAssetIds { get; init; } = [];

    /// <summary>The model that wrote it; null for the user's own.</summary>
    public StudioChatModelChoice? Model { get; init; }

    /// <summary>False when the answer was stopped or broke off.</summary>
    public bool IsWhole { get; init; } = true;

    /// <summary>When it was written.</summary>
    public DateTime CreatedUtc { get; init; }
}

/// <summary>A chat; its messages are filled only when one chat is read.</summary>
public sealed record StudioChatSession
{
    /// <summary>The chat.</summary>
    public Guid SessionId { get; init; }

    /// <summary>The title.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>The model.</summary>
    public StudioChatModelChoice Model { get; init; } = new();

    /// <summary>The project; null when it belongs to the account.</summary>
    public Guid? ProjectId { get; init; }

    /// <summary>How the model is told to behave.</summary>
    public string? Instructions { get; init; }

    /// <summary>The messages, oldest first.</summary>
    public IReadOnlyList<StudioChatMessage> Messages { get; init; } = [];

    /// <summary>When it last changed.</summary>
    public DateTime UpdatedUtc { get; init; }
}

/// <summary>Sends a message, or asks for an answer again.</summary>
public sealed record StudioChatSendRequest
{
    /// <summary>The text; empty only with <see cref="RetryMessageId"/>.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>The pictures, from the user's library.</summary>
    public List<Guid> PictureAssetIds { get; set; } = [];

    /// <summary>The user's message to answer again; the answer before it is kept.</summary>
    public Guid? RetryMessageId { get; set; }

    /// <summary>One of the model's effort levels.</summary>
    public string? Effort { get; set; }

    /// <summary>The names of the tools the user allows in this answer; empty allows none.</summary>
    public List<string> AllowedTools { get; set; } = [];
}

/// <summary>A tool the model wants to use.</summary>
/// <param name="CallId">The call the user answers.</param>
/// <param name="Tool">The tool.</param>
/// <param name="Scope">In plain words, what it would read or change.</param>
/// <param name="IsReadOnly">Whether it changes nothing.</param>
public sealed record StudioToolCall(Guid CallId, string Tool, string Scope, bool IsReadOnly);

/// <summary>The user's answer to a tool call.</summary>
/// <param name="Allow">Whether it may run, this once.</param>
public sealed record StudioToolAnswer(bool Allow);

/// <summary>What a chat event says.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioChatEventKind>))]
public enum StudioChatEventKind
{
    /// <summary>The model is being loaded or asked.</summary>
    Starting,

    /// <summary>A piece of the answer, added to the pieces before it.</summary>
    Text,

    /// <summary>A summary of its thinking that the provider itself gives out.</summary>
    Summary,

    /// <summary>A tool waits for the user's yes or no.</summary>
    ToolAsked,

    /// <summary>A tool ran, or was refused; the text says which and names its sources.</summary>
    ToolAnswered,

    /// <summary>The end: the whole answer is saved.</summary>
    Completed,

    /// <summary>The end: the user stopped it. What was written is saved as not whole.</summary>
    Stopped,

    /// <summary>The end: it failed. What was written is saved as not whole.</summary>
    Failed,
}

/// <summary>One event of an answer.</summary>
public sealed record StudioChatEvent : IStudioEvent
{
    /// <inheritdoc/>
    public long Sequence { get; init; }

    /// <summary>What it says.</summary>
    public StudioChatEventKind Kind { get; init; }

    /// <summary>The text of the event.</summary>
    public string? Text { get; init; }

    /// <summary>The tool that waits or ran.</summary>
    public StudioToolCall? Tool { get; init; }

    /// <summary>On the last event: the saved answer; null when nothing was written.</summary>
    public StudioChatMessage? Message { get; init; }

    /// <summary>Tokens read, when the provider says so.</summary>
    public int? InputTokens { get; init; }

    /// <summary>Tokens written, when the provider says so.</summary>
    public int? OutputTokens { get; init; }

    /// <summary>Why it failed.</summary>
    public StudioError? Error { get; init; }

    /// <inheritdoc/>
    public bool IsLast => Kind is StudioChatEventKind.Completed or StudioChatEventKind.Stopped or StudioChatEventKind.Failed;
}
