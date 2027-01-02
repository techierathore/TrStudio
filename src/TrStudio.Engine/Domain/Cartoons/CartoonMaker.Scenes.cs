using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Chat;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>
/// Write scenes (REQ-FN-203): the exact text model the user chose turns a plain story, or the words of a chat, into scenes the user can change
/// before anything is made. It goes through Chat's own connection to that model. What the model writes is given back as it is; no other model is
/// asked, no film is started, and no chat is read or changed.
/// </summary>
public sealed partial class CartoonMaker
{
    private const int LeastAnswer = 1024;

    /// <summary>Lets the chosen model write the scenes.</summary>
    /// <param name="aRequest">The story, the look and the model.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to stop the model.</param>
    /// <returns>The scenes as text, or one plain sentence. The story itself is never touched.</returns>
    public async Task<FilmScenesAnswer> WriteScenesAsync(FilmScenesRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vText = (aRequest.Text ?? string.Empty).Trim();
        var vRead = CartoonStoryReader.Read(vText, null);
        if (!vRead.IsPlainText)
        {
            return new FilmScenesAnswer(null, vRead.Problem ?? "This story has scenes already. Nothing was sent.", false);
        }

        if (objChat is null || aRequest.Model is not { Provider: not StudioChatProvider.None } vModel)
        {
            return new FilmScenesAnswer(null, objChat is null ? "No text model can be asked in this app." : "Choose who writes the scenes first. Nothing was sent.", false);
        }

        // A provider on the internet gets only the names the story itself has, not everybody in Characters.
        var vNames = aRequest.Cartoon ? await objCast.NamesAsync(aUserId, aCancellationToken).ConfigureAwait(false) : [];
        vNames = vModel.Provider == StudioChatProvider.Connected ? [.. vNames.Where(aName => vText.Contains(aName, StringComparison.OrdinalIgnoreCase))] : vNames;
        var vTold = CartoonWriter.Instruction(vNames, aRequest.Cartoon, ChatStory.IsSeveral(vText));
        try
        {
            var (vStory, vProblem) = await CartoonWriter.WriteAsync([("system", vTold), ("user", ChatPrompt.Quote("story", vText))], (aTurns, aStop) => objChat.AskOnceAsync(new ChatOnce
            {
                // The scenes hold at least the story's own words again.
                Model = vModel, Instructions = aTurns[0].Text, Text = aTurns[1].Text, FromChat = aRequest.FromChat?.ChatId, Label = "Scenes for a film", AnswerTokens = Math.Max(LeastAnswer, ChatPrompt.Tokens(vText)),
            }, aUserId, aStop), vModel.Provider != StudioChatProvider.Connected, aCancellationToken).ConfigureAwait(false);
            return vStory is null ? new FilmScenesAnswer(null, vProblem, true) : new FilmScenesAnswer(CartoonSceneText.Write(vStory), string.Empty, false);
        }
        catch (StudioContractException vException)
        {
            return new FilmScenesAnswer(null, vException.Error.Message, vException.Error.CanRetry);
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            objLogger.LogWarning(vException, "The scenes of a story could not be written");
            return new FilmScenesAnswer(null, "The chosen text model did not answer. Press Retry, or choose another one.", true);
        }
    }
}
