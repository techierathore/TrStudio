using TrStudio.Models.Contracts;

namespace TrStudio.Models.Services;

/// <summary>
/// Chat with the text model the user chose (BRD-374, BRD-381). It never changes the provider, never starts LM Studio and never makes up an
/// answer. Another user's chat throws NotFound. Prompt Studio keeps <see cref="IPromptChatService"/>.
/// </summary>
public interface IStudioChatService
{
    /// <summary>Lists the text models that can be chosen, with the reason for each that cannot answer now.</summary>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The models.</returns>
    Task<IReadOnlyList<StudioChatModel>> GetModelsAsync(string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Starts a chat.</summary>
    /// <param name="aRequest">The title, model, project and instructions.</param>
    /// <param name="aUserId">The signed-in user, who owns the chat.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The chat.</returns>
    Task<StudioChatSession> CreateSessionAsync(StudioChatSessionRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Lists the user's chats, newest first, without their messages.</summary>
    /// <param name="aProjectId">Only this project's; null gives only the account's.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The chats.</returns>
    Task<IReadOnlyList<StudioChatSession>> GetSessionsAsync(Guid? aProjectId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Reads a chat with its messages.</summary>
    /// <param name="aSessionId">The chat.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The chat.</returns>
    Task<StudioChatSession> GetSessionAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Chooses another model for the next answers.</summary>
    /// <param name="aSessionId">The chat.</param>
    /// <param name="aModel">The model.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The chat.</returns>
    Task<StudioChatSession> ChooseModelAsync(Guid aSessionId, StudioChatModelChoice aModel, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Gives a chat another title.</summary>
    /// <param name="aSessionId">The chat.</param>
    /// <param name="aRequest">The title.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The chat.</returns>
    Task<StudioChatSession> RenameSessionAsync(Guid aSessionId, PromptChatSessionRenameRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Deletes a chat and its messages.</summary>
    /// <param name="aSessionId">The chat.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>Done when it is deleted.</returns>
    Task DeleteSessionAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Sends a message and streams the answer. One answer at a time in a chat; a second send throws InUse.</summary>
    /// <param name="aSessionId">The chat.</param>
    /// <param name="aRequest">The message.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Stops the answer; what was written is saved as not whole and the stream throws <see cref="OperationCanceledException"/>.</param>
    /// <returns>Starting, then Text, Summary and tools, then one that ends it.</returns>
    IAsyncEnumerable<StudioChatEvent> SendAsync(Guid aSessionId, StudioChatSendRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Stops the answer that is being written; its stream ends with Stopped.</summary>
    /// <param name="aSessionId">The chat.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>Whether an answer was stopped.</returns>
    Task<bool> StopAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Gives the user's yes or no to a tool that waits.</summary>
    /// <param name="aSessionId">The chat.</param>
    /// <param name="aCallId">The call.</param>
    /// <param name="aAnswer">The answer; it counts for this call only.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>Done when the answer is taken.</returns>
    Task AnswerToolAsync(Guid aSessionId, Guid aCallId, StudioToolAnswer aAnswer, string aUserId, CancellationToken aCancellationToken = default);
}
