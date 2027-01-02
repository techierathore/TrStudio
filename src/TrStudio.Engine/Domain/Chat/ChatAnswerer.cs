using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>What a piece of an answer is.</summary>
public enum ChatPieceKind
{
    /// <summary>Words of the answer.</summary>
    Text,

    /// <summary>A summary the provider itself gives out for the user. Raw thinking is never passed on.</summary>
    Summary,

    /// <summary>The model wants a tool.</summary>
    Tool,

    /// <summary>The provider's own token counts.</summary>
    Usage,
}

/// <summary>One piece of an answer as a provider gives it.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Text">The words.</param>
/// <param name="Tool">The tool call.</param>
/// <param name="InputTokens">Tokens read, when the provider says so.</param>
/// <param name="OutputTokens">Tokens written, when the provider says so.</param>
public sealed record ChatPiece(ChatPieceKind Kind, string? Text = null, ChatToolAsk? Tool = null, int? InputTokens = null, int? OutputTokens = null);

/// <summary>A tool call as the model wrote it.</summary>
/// <param name="ProviderCallId">The provider's own id for it.</param>
/// <param name="Name">The tool's name.</param>
/// <param name="ArgumentsJson">Its arguments, as text the model wrote; read with care.</param>
public sealed record ChatToolAsk(string ProviderCallId, string Name, string ArgumentsJson);

/// <summary>A picture that goes with a message.</summary>
/// <param name="Bytes">The file.</param>
/// <param name="MediaType">Its type.</param>
public sealed record ChatPicture(byte[] Bytes, string MediaType);

/// <summary>One turn as it is sent.</summary>
public sealed record ChatTurn
{
    /// <summary>system, user, assistant or tool.</summary>
    public string Role { get; init; } = string.Empty;

    /// <summary>The words.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>The pictures.</summary>
    public IReadOnlyList<ChatPicture> Pictures { get; init; } = [];

    /// <summary>The tools the model asked for in this turn.</summary>
    public IReadOnlyList<ChatToolAsk> Tools { get; init; } = [];

    /// <summary>The call a tool turn answers.</summary>
    public string? ProviderCallId { get; init; }
}

/// <summary>A tool as it is described to the model.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Line">What it does.</param>
/// <param name="SchemaJson">Its arguments, as a JSON schema.</param>
public sealed record ChatToolOffer(string Name, string Line, string SchemaJson);

/// <summary>Everything one answer needs.</summary>
public sealed record ChatAsk
{
    /// <summary>The exact model.</summary>
    public StudioChatModelChoice Model { get; init; } = new();

    /// <summary>The turns, oldest first.</summary>
    public IReadOnlyList<ChatTurn> Turns { get; init; } = [];

    /// <summary>One of the model's effort levels, or null.</summary>
    public string? Effort { get; init; }

    /// <summary>The most the answer may take, in tokens, when more is needed than a chat's answer gets; null leaves it to the provider.</summary>
    public int? AnswerTokens { get; init; }

    /// <summary>The tools the model may ask for.</summary>
    public IReadOnlyList<ChatToolOffer> Tools { get; init; } = [];

    /// <summary>The signed-in user.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The chat's title, for the queue.</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>
    /// Throws when another model was chosen for the chat since. Whoever waits before the words go out, for a turn or for a model to be loaded, calls it
    /// after that wait.
    /// </summary>
    public Func<CancellationToken, Task> CheckAsync { get; init; } = _ => Task.CompletedTask;
}

/// <summary>A model as its provider describes it now.</summary>
/// <param name="Model">What the screen shows.</param>
/// <param name="ContextTokens">How many tokens it reads at once; null when the provider does not say.</param>
public sealed record ChatModelFacts(StudioChatModel Model, int? ContextTokens);

/// <summary>One of the three who can answer. It is asked only when the user chose it, and never passes a question on.</summary>
public interface IChatAnswerer
{
    /// <summary>Who this is.</summary>
    StudioChatProvider Provider { get; }

    /// <summary>Lists its models. A provider that is not there gives no model and no failure.</summary>
    Task<IReadOnlyList<ChatModelFacts>> GetModelsAsync(string aUserId, CancellationToken aCancellationToken);

    /// <summary>Finds exactly the chosen model, revision and format, or says in one line why it cannot answer.</summary>
    /// <exception cref="StudioContractException">The model is not there, is another one now, or the provider does not answer.</exception>
    Task<ChatModelFacts> FindAsync(StudioChatModelChoice aChoice, string aUserId, CancellationToken aCancellationToken);

    /// <summary>Asks for one answer.</summary>
    /// <exception cref="StudioContractException">The answer failed or broke off.</exception>
    IAsyncEnumerable<ChatPiece> AnswerAsync(ChatAsk aAsk, CancellationToken aCancellationToken);
}
