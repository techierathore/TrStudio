using TrStudio.Models.Contracts;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>
/// The Chat page's service: the shared contract, and what the contract has no name for yet (BRD-390 to BRD-393). The extra names stay in this
/// module until the integration window decides about them.
/// </summary>
public interface IChatStudio : IStudioChatService
{
    /// <summary>Reads who speaks, where the chat came from and what stands for its older part.</summary>
    Task<ChatDetails> GetDetailsAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Chooses the personas of a chat; more than one makes a group.</summary>
    Task<ChatDetails> SetSpeakersAsync(Guid aSessionId, ChatSpeakers aSpeakers, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Sends a message, or lets one member of the group answer, when the chat's saved model is the one that is meant. The events are those of <see cref="IStudioChatService.SendAsync"/>.</summary>
    IAsyncEnumerable<StudioChatEvent> AskAsync(Guid aSessionId, ChatAskRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Lists the user's personas and character cards.</summary>
    Task<IReadOnlyList<ChatPersona>> GetPersonasAsync(string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Saves a persona; an empty id makes a new one.</summary>
    Task<ChatPersona> SavePersonaAsync(ChatPersona aPersona, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Deletes a persona and what was remembered for it alone.</summary>
    Task DeletePersonaAsync(Guid aPersonaId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Reads a character card file and saves it as a persona. Scripts and commands in the card are not taken.</summary>
    Task<ChatPersona> ImportCardAsync(ChatCardFile aFile, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Lists what is remembered in one place: a project, or with null the account.</summary>
    Task<IReadOnlyList<ChatMemory>> GetMemoriesAsync(Guid? aProjectId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Remembers something the user wrote.</summary>
    Task<ChatMemory> RememberAsync(ChatMemory aMemory, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Forgets it: it leaves the file on disk too.</summary>
    Task ForgetAsync(Guid aMemoryId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Lets the chat's own model, when it is the one that is meant, write a short text for the older messages, which is sent in their place from then on.</summary>
    Task<ChatCompaction> CompactAsync(Guid aSessionId, ChatCompactRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Asks one exact model one thing outside every chat, and gives back all it wrote. What does not fit is not sent and not shortened.</summary>
    Task<string> AskOnceAsync(ChatOnce aOnce, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Takes the short text away; the older messages are sent again.</summary>
    Task UndoCompactAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Opens an export of ChatGPT, Claude, Gemini or TrStudio as chats. Nothing in it is fetched, run or followed.</summary>
    Task<ChatImportResult> ImportAsync(ChatImportRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Makes a file of one chat.</summary>
    Task<ChatExport> ExportAsync(Guid aSessionId, ChatExportKind aKind, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Makes two chats that ask two models the same question. The caller sends it to each.</summary>
    Task<ChatComparison> CompareAsync(ChatCompareRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Reads what tools may do, and which there are.</summary>
    Task<ChatToolBoard> GetToolsAsync(string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Saves what tools may do.</summary>
    Task<ChatToolBoard> SaveToolsAsync(ChatToolSettings aSettings, string aUserId, CancellationToken aCancellationToken = default);
}
