using System.Net;
using System.Runtime.CompilerServices;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>
/// The text providers the user connected in Registry and Providers (BRD-393), asked through Prompt Studio's own <see cref="IPromptChatService"/>,
/// which is used as it is. The words leave this Mac, so every model here is marked remote. That service answers with a stand-in text when a
/// provider fails; such a text is a failure here and is never shown.
/// </summary>
internal sealed class ConnectedAnswerer(IPromptChatService? aPrompt = null, IRegistryRepository? aRegistry = null, IKeyStore? aKeys = null) : IChatAnswerer
{
    public StudioChatProvider Provider => StudioChatProvider.Connected;

    public async Task<IReadOnlyList<ChatModelFacts>> GetModelsAsync(string aUserId, CancellationToken aCancellationToken)
    {
        if (aPrompt is null || aRegistry is null || aKeys is null)
        {
            return [];
        }

        var vFound = new List<ChatModelFacts>();
        foreach (var vRow in await aRegistry.ListAsync(true, aCancellationToken).ConfigureAwait(false))
        {
            if (!IsFar(vRow))
            {
                continue;
            }

            try
            {
                if (!string.IsNullOrWhiteSpace(await aKeys.RetrieveAsync(vRow.Id, aCancellationToken).ConfigureAwait(false)))
                {
                    vFound.Add(Facts(vRow));
                }
            }
            catch (InvalidOperationException vException)
            {
                // A saved key that cannot be unlocked on this computer stops this one provider and says why; every other model still answers.
                var vFacts = Facts(vRow);
                vFound.Add(vFacts with { Model = vFacts.Model with { Problem = new StudioError(StudioErrorCode.ProviderUnreachable, vException.Message, false) } });
            }
        }

        return vFound;
    }

    public async Task<ChatModelFacts> FindAsync(StudioChatModelChoice aChoice, string aUserId, CancellationToken aCancellationToken)
    {
        var vAll = await GetModelsAsync(aUserId, aCancellationToken).ConfigureAwait(false);
        return vAll.FirstOrDefault(aFacts => aFacts.Model.Choice.ModelId == aChoice.ModelId)
            ?? throw ChatFailure.Of(StudioErrorCode.ProviderUnreachable, "This provider is not connected any more. Connect it in Registry & Providers, or choose who answers again.");
    }

    public async IAsyncEnumerable<ChatPiece> AnswerAsync(ChatAsk aAsk, [EnumeratorCancellation] CancellationToken aCancellationToken)
    {
        // What the chat or the page tells the model is the only system message: Prompt Studio's own instruction is not for these words.
        var vTold = string.Join("\n\n", aAsk.Turns.Where(aTurn => aTurn.Role == "system").Select(aTurn => aTurn.Text));
        var vTurns = aAsk.Turns.Where(aTurn => aTurn.Role != "system").Select(aTurn => new PromptChatTurn { Role = aTurn.Role == "assistant" ? "assistant" : "user", Content = aTurn.Pictures.Count > 0 && !ReferenceEquals(aTurn, aAsk.Turns[^1]) ? aTurn.Text + "\n" + ChatPrompt.PictureNotShown : aTurn.Text }).ToList();
        var vLast = aAsk.Turns[^1];
        if (vLast.Pictures.Count > 1)
        {
            throw ChatFailure.Of(StudioErrorCode.InputNotSupported, "This provider takes one picture with a message. Send the pictures one by one.");
        }

        var vPicture = vLast.Pictures.FirstOrDefault();
        var vResult = await aPrompt!.CompleteAsync(new PromptChatCompletionRequest
        {
            ModelId = aAsk.Model.ModelId, Instructions = vTold, History = vTurns.Take(vTurns.Count - 1).ToList(), Message = vLast.Text, Image = vPicture?.Bytes, ImageMediaType = vPicture?.MediaType,
        }, aAsk.UserId, aCancellationToken).ConfigureAwait(false);

        // That service turns a cancelled call into a stand-in text as well.
        aCancellationToken.ThrowIfCancellationRequested();
        if (vResult.Rejected)
        {
            throw ChatFailure.Of(StudioErrorCode.ModelIncompatible, vResult.RejectionReason ?? "This provider refused the message.");
        }

        if (vResult.Degraded || vResult.Mode != "live")
        {
            throw ChatFailure.Of(StudioErrorCode.ProviderUnreachable, "The connected provider did not answer. Nobody else was asked. Press Retry, or choose who answers.", true, vResult.Mode);
        }

        yield return new ChatPiece(ChatPieceKind.Text, vResult.Content);
        yield return new ChatPiece(ChatPieceKind.Usage, InputTokens: vResult.InputTokens, OutputTokens: vResult.OutputTokens);
    }

    /// <summary>A row on this Mac (LM Studio in the registry) is not listed here: LM Studio is its own choice.</summary>
    private static bool IsFar(RegistryModel aRow) =>
        aRow is { Task: GenerationTaskType.TextChat, IsEnabled: true } && !string.IsNullOrWhiteSpace(aRow.ChatModel) && Uri.TryCreate(aRow.Endpoint, UriKind.Absolute, out var vUri)
        && !vUri.IsLoopback && !(IPAddress.TryParse(vUri.DnsSafeHost, out var vIp) && IPAddress.IsLoopback(vIp));

    private static ChatModelFacts Facts(RegistryModel aRow) => new(new StudioChatModel
    {
        Choice = new StudioChatModelChoice { Provider = StudioChatProvider.Connected, ModelId = aRow.Id },
        Name = aRow.DisplayName.Length > 0 ? aRow.DisplayName : aRow.Id,
        TakesPictures = aRow.VisionCapable,
        IsRemote = true,
    }, null);
}
