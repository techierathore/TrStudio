using System.Globalization;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>One question outside every chat (REQ-FN-203), for a page that needs the model the user chose: nothing is saved here.</summary>
internal sealed partial class ChatService
{
    /// <inheritdoc/>
    public async Task<string> AskOnceAsync(ChatOnce aOnce, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vModel = Meant(aOnce.Model);
        var vAnswerer = Answerer(vModel);
        var vFacts = await vAnswerer.FindAsync(vModel, aUserId, aCancellationToken).ConfigureAwait(false);
        if (vFacts.Model.IsRemote && aOnce.FromChat is { } vChatId && (await objStore.GetSessionAsync(vChatId, aUserId, aCancellationToken).ConfigureAwait(false))?.Session.Model != vModel)
        {
            throw ChatFailure.Invalid($"This text came from a chat, and {vFacts.Model.Name} is not the model chosen in that chat. Nothing was sent. Choose a model on this Mac, or choose {vFacts.Model.Name} in the chat first.");
        }

        if (vFacts.Model.Problem is { } vProblem)
        {
            throw new StudioContractException(vProblem);
        }

        var vAsked = ChatPrompt.Tokens(aOnce.Instructions) + ChatPrompt.Tokens(aOnce.Text);
        if (vFacts.ContextTokens is { } vRoom && vAsked + aOnce.AnswerTokens > vRoom)
        {
            throw ChatFailure.Invalid(string.Create(CultureInfo.InvariantCulture, $"This is too long for {vFacts.Model.Name}: it has room for {vRoom:N0} tokens (parts of words), and the text with its answer needs about {vAsked + aOnce.AnswerTokens:N0}. Nothing was sent and nothing was left out. Take less text, or choose a model with more room."));
        }

        try
        {
            return await WholeAnswerAsync(vAnswerer, new ChatAsk
            {
                Model = vModel, UserId = aUserId, Label = aOnce.Label,
                AnswerTokens = Math.Max(aOnce.AnswerTokens, (vFacts.ContextTokens ?? 0) - vAsked),
                Turns = [new ChatTurn { Role = "system", Text = aOnce.Instructions }, new ChatTurn { Role = "user", Text = aOnce.Text }],
            }, $"{vFacts.Model.Name} wrote nothing. Press Retry, or choose another model.", aCancellationToken).ConfigureAwait(false);
        }
        catch (StudioContractException vException) when (vException.Error.Detail == ChatFailure.NoRoom)
        {
            throw ChatFailure.Of(StudioErrorCode.EngineFailed, $"{vFacts.Model.Name} stopped before it was finished, because it has no room for more. What it wrote was not used. Take less text, or choose a model with more room.", true, ChatFailure.NoRoom, vException);
        }
    }
}
