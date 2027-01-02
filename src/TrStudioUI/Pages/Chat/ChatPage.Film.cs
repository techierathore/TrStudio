using System.Web;
using TrStudio.Models.Contracts;

namespace TrStudioUI.Pages.Chat;

/// <summary>What is made out of a chat.</summary>
public enum ChatMake
{
    /// <summary>A film with realistic people.</summary>
    LiveFilm,

    /// <summary>A cartoon film.</summary>
    CartoonFilm,

    /// <summary>A clip in Video Studio.</summary>
    Video,

    /// <summary>A picture in Image Studio.</summary>
    Picture,
}

/// <summary>
/// From a chat to Films, Video or Image Studio (REQ-UI-220, REQ-UI-221). The other page is opened with the words in it; nothing is sent, made or
/// written into the chat here. Films gets the places of the messages and reads the words itself, so a long chat does not stand in an address.
/// </summary>
public partial class ChatPage
{
    private const string NotOpened = "Not opened: who answers in this chat has changed. Look at the chosen model, then press again.";

    private HashSet<Guid>? objMarked;

    /// <summary>The messages a film can be made from.</summary>
    private IReadOnlyList<Guid> StoryIds => Messages.Where(ChatThread.IsStory).Select(aMessage => aMessage.MessageId).ToArray();

    /// <summary>The chat the page was opened with, from a film that was made of it.</summary>
    private Guid? AskedChat => Guid.TryParse(HttpUtility.ParseQueryString(new Uri(Navigation.Uri).Query)["chat"], out var vChat) ? vChat : null;

    private void Mark(Guid aMessageId)
    {
        if (objMarked is { } vMarked && !vMarked.Remove(aMessageId))
        {
            vMarked.Add(aMessageId);
        }
    }

    private async Task MakeAsync((Guid MessageId, ChatMake What) aAsked)
    {
        if (Messages.FirstOrDefault(aMessage => aMessage.MessageId == aAsked.MessageId) is not { } vAnswer || objSession is not { } vChat)
        {
            return;
        }

        if (aAsked.What is ChatMake.LiveFilm or ChatMake.CartoonFilm)
        {
            await ToFilmsAsync(aAsked.What, [vAnswer.MessageId]);
            return;
        }

        // The picture of this exchange: the one in the message that was answered here.
        var vPicture = vAnswer.PictureAssetIds.Concat(Messages.TakeWhile(aMessage => aMessage.MessageId != vAnswer.MessageId).LastOrDefault(aMessage => aMessage.Role == "user")?.PictureAssetIds ?? []).Cast<Guid?>().FirstOrDefault();
        if (await MayLeaveAsync(vChat.SessionId))
        {
            // The chat goes along, so the studio knows which provider on the internet may get these words: the one chosen here, and no other.
            Navigation.NavigateTo($"{(aAsked.What == ChatMake.Video ? "/video" : "/image")}?prompt={Uri.EscapeDataString(ChatStory.Visual(vAnswer.Text))}{(vPicture is { } vId ? $"&picture={vId}" : string.Empty)}&chat={vChat.SessionId}");
        }
    }

    /// <summary>
    /// A model chosen a moment ago has to be saved first: the next page goes by the one this chat shows. When it could not be saved, or another one is
    /// saved than the page showed, the other page is not opened and the reason stands here, as for Send.
    /// </summary>
    private async Task<bool> MayLeaveAsync(Guid aSessionId)
    {
        var vMeant = Model;
        var vMay = false;
        await TryAsync(async () =>
        {
            var (vSaved, vProblem) = await SettleAsync(aSessionId);
            vMay = vProblem is null && vSaved == vMeant && Model == vMeant;
            if (!vMay && objSession?.SessionId == aSessionId)
            {
                objError = vProblem ?? new StudioError(StudioErrorCode.InvalidRequest, NotOpened, true);
            }
        });
        return vMay && !blnGone && objSession?.SessionId == aSessionId;
    }

    private Task MakeFromMarkedAsync(ChatMake aWhat) => ToFilmsAsync(aWhat, StoryIds.Where(aId => objMarked?.Contains(aId) == true));

    private async Task ToFilmsAsync(ChatMake aWhat, IEnumerable<Guid> aMessages)
    {
        if (IsWriting || objSession is not { } vChat)
        {
            return;
        }

        var vPicked = aMessages.ToHashSet();
        var vPlaces = Messages.Index().Where(aOne => vPicked.Contains(aOne.Item.MessageId)).Select(aOne => aOne.Index + 1).ToArray();

        if (await MayLeaveAsync(vChat.SessionId))
        {
            Navigation.NavigateTo($"/cartoon-reels?look={(aWhat == ChatMake.CartoonFilm ? "cartoon" : "live")}&chat={vChat.SessionId}&messages={ChatStory.WriteNumbers(vPlaces)}");
        }
    }

    /// <summary>Opens the chat of the address in its own place.</summary>
    /// <returns>False when it is not there any more; that is said, and the page goes on as always.</returns>
    private async Task<bool> OpenAskedAsync(Guid aSessionId, int aTicket)
    {
        StudioChatSession vChat;
        try
        {
            vChat = await objClient.GetSessionAsync(aSessionId);
        }
        catch (StudioContractException vException) when (vException.Error.Code == StudioErrorCode.NotFound)
        {
            strNote = "The chat you came for is not there any more. It was deleted.";
            return false;
        }

        objProjectId = objProjects.Any(aProject => aProject.ProjectId == vChat.ProjectId) ? vChat.ProjectId : null;
        await LoadSessionsAsync();
        if (aTicket == intShown)
        {
            await ShowAsync(aSessionId, true);
        }

        return true;
    }
}
