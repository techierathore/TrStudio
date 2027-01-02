using System.Web;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using TrStudio.Models.Contracts;

namespace TrStudioUI.Pages.Chat;

/// <summary>What the Chat page does. The engine decides; the page shows and asks.</summary>
public partial class ChatPage
{
    internal const string NoEffort = "own";
    private const string LmStudioAway = "LM Studio is not there. To use it, open LM Studio, start its local server and press Look again. TrStudio does not start it for you.";
    private const string OtherChoice = "Not sent: who answers in this chat has changed. Look at the chosen model, then press again.";
    private const string AnotherUser = "Another user is signed in to this window now. Open Chat again.";
    private const string NotSaved = "Not sent: a change that was made just before could not be saved. Look at it, then press again.";
    private const long LargestPicture = 20 * 1024 * 1024;
    private const long LargestCard = 20 * 1024 * 1024;
    private static readonly (string Key, string Text)[] Panels = [("people", "Personas"), ("memory", "Memory"), ("tools", "Tools"), ("files", "Import and save"), ("compare", "Compare"), ("voice", "Voice")];
    private static readonly (string Value, string Text)[] Languages = [("en", "English"), ("hi", "Hindi"), ("hinglish", "Hinglish")];

    private ChatClient objClient = default!;
    private ChatVoice? objVoice;
    private IJSObjectReference? objScript;
    private ElementReference objThread;
    private ElementReference objBox;

    private List<StudioChatModel> objModels = [];
    private List<StudioChatSession> objSessions = [];
    private List<ProjectResponse> objProjects = [];
    private List<ChatPersonaDto> objPersonas = [];
    private List<ChatMemoryDto> objMemories = [];
    private List<(string Value, string Text)> objVoices = [];
    private ChatToolBoardDto objTools = new(new ChatToolSettingsDto(true, false, []), []);
    private ChatDetailsDto objDetails = new();
    private StudioChatSession? objSession;
    private StudioChatSession? objDeleting;
    private ChatPersonaDto? objDeletingPersona;
    private ChatImportResultDto? objImported;
    private ChatExportDto? objExported;
    private StudioChatModelChoice objNextModel = new();
    private Guid? objProjectId;
    private StudioError? objError;
    private StudioToolCall? objQuestion;
    private CancellationTokenSource? objWriting;
    private List<string> objSummaries = [];
    private ChatDrafts objDrafts = new();
    private ChatDraft objDraft = new();
    private List<AssetResponse>? objLibrary;
    private Task<Guid?>? objMaking;
    private string? strUser;
    private string? strPanel;
    private string? strWriting;
    private string? strNote;
    private string strWritingName = string.Empty;
    private string strVoice = string.Empty;
    private string strLanguage = "en";
    private int intPick;
    private int intShown;
    private int intLeft;
    private int intMaking = -1;
    private int intAsked;
    private int intListed;
    private int intLooked;
    private int intLibrary;
    private int intLibraryPage;
    private bool blnMoreLibrary;
    private bool blnLoading = true;
    private bool blnSpeak;
    private bool blnShortening;
    private bool blnStartingToListen;
    private bool blnGone;
    private bool blnStopAsked;
    private bool blnTaken;
    private bool blnOwn;
    private bool blnAsked;

    private bool IsWriting => objWriting is not null;

    private bool IsListening => objVoice?.IsListening == true;

    /// <summary>The model of the chat that is open. A choice that is still being saved counts already, so every button names who will get the words.</summary>
    private StudioChatModelChoice Model => objSession is null ? objNextModel : objDrafts.Choosing(objSession.SessionId) ?? objSession.Model;

    private StudioChatModel? Current => objModels.FirstOrDefault(aModel => aModel.Choice == Model);

    private IReadOnlyList<StudioChatMessage> Messages => objSession?.Messages ?? [];

    private IReadOnlyList<Guid> SpeakerIds => objDetails.Speakers.Select(aOne => aOne.PersonaId).ToArray();

    /// <summary>A remote choice is named on every button that sends words to it (BRD-395).</summary>
    private string RemoteName => Model.Provider == StudioChatProvider.Connected ? $" to {Current?.Name ?? Model.ModelId}" : string.Empty;

    /// <summary>The user's last message that was written here: an imported one cannot be asked again.</summary>
    private StudioChatMessage? LastAsked => Messages.Skip(objDetails.Imported).LastOrDefault(aMessage => aMessage.Role == "user");

    private bool NeedsRetry => Messages.LastOrDefault() is { } vLast && (vLast.Role != "assistant" || !vLast.IsWhole);

    /// <summary>The tools that are on, fit the settings and can be used in this chat.</summary>
    private IReadOnlyList<string> ToolsNow => Current?.TakesTools != true || objDetails.Origin is not null ? [] : objTools.Tools
        .Where(aTool => objTools.Settings.TurnedOn.Contains(aTool.Name) && (aTool.IsReadOnly || !objTools.Settings.ReadOnly) && (!aTool.IsDesktop || objTools.Settings.DesktopActions)).Select(aTool => aTool.Name).ToArray();

    private (string Text, bool IsProblem)? ModelLine => Model.Provider switch
    {
        // Before the first look nothing is known, so nothing is said.
        _ when blnLoading => null,
        _ when Current?.Problem is { } vProblem => (vProblem.Message, true),
        StudioChatProvider.LmStudio when Current is null => (LmStudioAway, true),
        StudioChatProvider.ThisApp when Current is null => ("That exact version is not on this Mac any more. If it is on another disk, connect that disk and press Look again. Or look at the Models page, or choose another one.", true),
        StudioChatProvider.Connected => ($"Your words go to {Current?.Name ?? Model.ModelId}. They leave this Mac.", false),
        _ when Current?.Note is { Length: > 0 } vNote => ($"{vNote}.", false),
        StudioChatProvider.None when !objModels.Any(aModel => aModel.Choice.Provider == StudioChatProvider.LmStudio) => (LmStudioAway, false),
        _ => null,
    };

    /// <inheritdoc/>
    protected override async Task OnAfterRenderAsync(bool aFirstRender)
    {
        if (!aFirstRender)
        {
            return;
        }

        blnAsked = AskedVersion is not null;
        objClient = new ChatClient(HttpClientFactory.CreateClient("TrStudioApi"), CheckUserAsync);

        // Before every other wait, and only once: what is typed here belongs to the user of this moment. In the Mac app the answer is there at once,
        // before the first letter can be typed.
        await TakeUserAsync();
        await LoadScriptAsync();
        if (await AuthSession.EnsureLoadedAsync())
        {
            if (strUser is null)
            {
                await TakeUserAsync();
            }

            if (blnGone)
            {
                // What was typed is with its user already. When nobody was known while the page was open, nobody gets it: another user may be signed in now.
                return;
            }

            await TryAsync(async () => objProjects = (await objClient.GetProjectsAsync()).Where(aProject => !aProject.IsArchived).ToList());
            await TryAsync(OpenWhereItWasLeftAsync);
            await TryAsync(LoadToolsAsync);
        }

        if (!blnGone && !objDrafts.Has(objDraft))
        {
            TakeDraft(true);
        }

        (blnLoading, blnOwn) = (false, true);
        StateHasChanged();
    }

    /// <summary>Takes the user who is signed in, and their own drafts. Not after the page was left: then it could be somebody else.</summary>
    private async Task TakeUserAsync()
    {
        var vUser = (await AuthSession.GetAsync())?.UserId;
        if (!blnGone && vUser is not null)
        {
            (strUser, objDrafts, blnOwn) = (vUser, ChatDrafts.Of(AuthSession, vUser), true);
        }
    }

    /// <summary>The place and chat the user left, or the newest chat on the first visit. With a version to try, a new chat instead.</summary>
    private async Task OpenWhereItWasLeftAsync()
    {
        if (blnGone)
        {
            return;
        }

        objNextModel = AskedVersion is { } vVersion ? new StudioChatModelChoice { Provider = StudioChatProvider.ThisApp, ModelId = vVersion } : objNextModel;
        var vTicket = intShown;
        await LoadModelsAsync();
        if (vTicket != intShown)
        {
            // The user has gone somewhere already.
            return;
        }

        if (AskedChat is { } vAskedChat && await OpenAskedAsync(vAskedChat, vTicket))
        {
            return;
        }

        var vLeft = AskedVersion is null ? objDrafts.Shown : null;
        objProjectId = objProjects.Any(aProject => aProject.ProjectId == vLeft?.ProjectId) ? vLeft?.ProjectId : null;
        await LoadSessionsAsync();
        if (vTicket != intShown)
        {
            return;
        }

        var vWasNew = vLeft is { SessionId: null } vPlace && objDrafts.Find(vPlace)?.HasContent == true;
        if (AskedVersion is null && !vWasNew && (objSessions.Find(aSession => aSession.SessionId == vLeft?.SessionId) ?? objSessions.FirstOrDefault()) is { } vOpen)
        {
            await ShowAsync(vOpen.SessionId, true);
        }
    }

    /// <summary>Leaving the page ends the answer and the sound: nothing goes on unseen. What was written is kept.</summary>
    public async ValueTask DisposeAsync()
    {
        // A chat that is still being opened is not shown any more, here or on the next visit.
        blnGone = true;
        KeepForNextVisit();
        Leave();
        if (objWriting is not null)
        {
            await StopAsync();
        }

        if (objVoice is not null)
        {
            await objVoice.DisposeAsync();
        }

        try
        {
            if (objScript is not null)
            {
                await objScript.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
            // The window is closed.
        }
    }

    private async Task LoadScriptAsync()
    {
        try
        {
            objScript = await Js.InvokeAsync<IJSObjectReference>("import", "./_content/TrStudioUI/Pages/Chat/ChatPage.razor.js");
            await objScript.InvokeVoidAsync("sendOnEnter", objBox, "chat-send");
            objVoice = new ChatVoice(objClient, objScript, ShowChangesAsync);
        }
        catch (JSException)
        {
            // Without the script there is no speech, and Send is a click. Writing works.
            objScript = null;
        }
    }

    /// <summary>The exact version the page was opened with (Try it on the Models page). It is asked in a new chat, so the last chat keeps its own model.</summary>
    private string? AskedVersion => HttpUtility.ParseQueryString(new Uri(Navigation.Uri).Query)["version"] is { Length: > 0 } vVersion ? vVersion : null;

    /// <summary>The page shows one user's chats and words. When somebody else is signed in to the window now, it asks nothing more.</summary>
    private async Task CheckUserAsync()
    {
        if (strUser is not null && (await AuthSession.GetAsync())?.UserId is var vNow && vNow != strUser)
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.PermissionDenied, vNow is null ? "Sign in again." : AnotherUser));
        }
    }

    /// <summary>The user goes to another chat or place. What was begun before belongs to the one they leave, and is not shown or carried on in the next one.</summary>
    /// <returns>The ticket: when it is not the newest any more after a wait, something else was pressed since.</returns>
    private int Leave()
    {
        KeepFirstWords((objProjectId, null));
        intLeft++;
        return ++intShown;
    }

    /// <summary>Words that are typed while the page is still opening belong to no chat yet. Before the page goes somewhere else they get a place, so they are not lost.</summary>
    private void KeepFirstWords((Guid? ProjectId, Guid? SessionId) aPlace)
    {
        if (!blnOwn || !objDraft.HasContent || objDrafts.Has(objDraft))
        {
            return;
        }

        if (objDrafts.Find(aPlace) is { } vThere)
        {
            vThere.Add(objDraft);
            objDraft = vThere;
        }
        else
        {
            objDrafts.Put(aPlace, objDraft);
        }
    }

    /// <summary>The page is left while it is still opening: what was typed goes where the next visit opens.</summary>
    private void KeepForNextVisit()
    {
        if (blnOwn && objDraft.HasContent && !objDrafts.Has(objDraft))
        {
            var vNext = blnAsked ? (objProjectId, null) : objDrafts.Shown ?? (objProjectId, null);
            KeepFirstWords(vNext);
            objDrafts.Shown = vNext;
        }
    }

    /// <summary>The models there are now. When it was asked twice, the newer answer stays. A version that was asked for by its id only gets its revision and format; when it is not there it stays chosen, and none takes its place.</summary>
    private Task LoadModelsAsync() => TryAsync(async () =>
    {
        var vLook = ++intLooked;
        var vAll = await objClient.GetModelsAsync();
        if (vLook != intLooked)
        {
            return;
        }

        objModels = vAll;
        if (objNextModel is { Provider: StudioChatProvider.ThisApp, Revision: null, Format: null })
        {
            objNextModel = objModels.FirstOrDefault(aModel => aModel.Choice.Provider == StudioChatProvider.ThisApp && aModel.Choice.ModelId == objNextModel.ModelId)?.Choice ?? objNextModel;
        }
    });

    /// <summary>The chats of the place that is chosen now. A list that comes after the place was left, or after a newer one was asked for, is not shown.</summary>
    private Task LoadSessionsAsync() => TryAsync(async () =>
    {
        var (vPlace, vList) = (objProjectId, ++intListed);
        var vAll = await objClient.GetSessionsAsync(vPlace);
        objSessions = vPlace == objProjectId && vList == intListed ? vAll : objSessions;
    });

    /// <summary>Shows a chat with its own draft. When another chat was asked for meanwhile, that one wins.</summary>
    /// <param name="aSessionId">The chat.</param>
    /// <param name="aBringDraft">Whether what is in the text box goes along, because it was written before there was a chat.</param>
    private async Task ShowAsync(Guid aSessionId, bool aBringDraft = false)
    {
        var vTicket = ++intShown;
        var vSession = await ReadAsync(aSessionId);
        var vDetails = await objClient.GetDetailsAsync(aSessionId);
        if (vTicket == intShown)
        {
            (objSession, objDetails) = (vSession, vDetails);
            TakeDraft(aBringDraft);
            if (objDrafts.Choosing(aSessionId) is not null)
            {
                // The choice was made before this chat was opened, maybe on a page that was left since. It counts already; what comes of it is shown when it is there.
                _ = TryAsync(() => SettleAsync(aSessionId));
            }
        }
    }

    /// <summary>A chat as it is now. When a choice began or ended while it was read, it is read again, so an older state never covers it.</summary>
    private async Task<StudioChatSession> ReadAsync(Guid aSessionId)
    {
        while (true)
        {
            var vChanges = objDrafts.Changes;
            var vSession = await objClient.GetSessionAsync(aSessionId);
            if (vChanges == objDrafts.Changes)
            {
                return vSession;
            }
        }
    }

    /// <summary>Waits until no choice of this chat is being saved any more, reads the saved one, and shows it while the chat is open.</summary>
    /// <returns>The saved choice, or why the one that was waited for could not be saved.</returns>
    private async Task<(StudioChatModelChoice Saved, StudioError? Problem)> SettleAsync(Guid aSessionId)
    {
        var vProblem = await objDrafts.SavedAsync(aSessionId);
        var vSaved = (await ReadAsync(aSessionId)).Model;
        if (objSession?.SessionId == aSessionId)
        {
            objSession = objSession with { Model = vSaved };
            objError = vProblem ?? objError;
        }

        await ShowChangesAsync();
        return (vSaved, vProblem);
    }

    /// <summary>
    /// The one gate for everything that sends words to a model. They may go only when the saved choice, read again now, is the model the page showed when
    /// the button was pressed. The engine looks at the same once more in the moment it sends. What was changed or stopped just before has to have arrived.
    /// </summary>
    /// <param name="aSessionId">The chat; null when it is only made now, with the model that is meant.</param>
    /// <param name="aMeant">The model the page showed.</param>
    private async Task<bool> MayGoOutAsync(Guid? aSessionId, StudioChatModelChoice aMeant)
    {
        await objDrafts.StoppedAsync(aSessionId);
        if (!await objDrafts.ChangedAsync())
        {
            objError ??= new StudioError(StudioErrorCode.InvalidRequest, NotSaved, true);
            return false;
        }

        var (vSaved, vProblem) = aSessionId is { } vId ? await SettleAsync(vId) : (objNextModel, null);
        objError = vProblem ?? (vSaved == aMeant && Model == aMeant ? objError : new StudioError(StudioErrorCode.InvalidRequest, OtherChoice, true));
        return vProblem is null && vSaved == aMeant && Model == aMeant && !blnStopAsked && !blnGone;
    }

    /// <summary>Takes the draft of the place and chat that are shown now.</summary>
    /// <param name="aBring">Whether the present draft moves to this chat. A chat that has words of its own keeps them, and the present draft stays where it is.</param>
    private void TakeDraft(bool aBring = false)
    {
        var vKey = (objProjectId, objSession?.SessionId);
        objDrafts.Shown = vKey;
        var vThere = objDrafts.Find(vKey);

        // What was written before there was a chat. While the page is opening it has no place yet; later it waits in the place without a chat.
        var vMine = aBring && objDrafts.Has(objDraft) ? objDrafts.Find((objProjectId, null)) ?? objDraft : objDraft;
        if (aBring && (vThere is null || (vMine.IsTouched && !vThere.HasContent)))
        {
            if (!ReferenceEquals(vMine, objDraft))
            {
                objDraft = vMine;
                CloseLibrary();
            }

            objDrafts.Put(vKey, objDraft);
        }
        else if (vThere is null || !ReferenceEquals(vThere, objDraft))
        {
            if (aBring && vThere is not null && !objDrafts.Has(objDraft))
            {
                // Written while the page was still opening, for the chat that is shown now.
                vThere.Add(objDraft);
            }

            objDraft = vThere ?? objDrafts.Put(vKey, new ChatDraft());
            CloseLibrary();
        }
    }

    private async Task OpenAsync(Guid aSessionId)
    {
        if (IsWriting)
        {
            return;
        }

        var vTicket = Leave();
        await InterruptVoiceAsync();
        if (vTicket != intShown)
        {
            return;
        }

        Clear();
        await TryAsync(() => ShowAsync(aSessionId));
    }

    private async Task ChoosePlaceAsync(Guid? aProjectId)
    {
        if (IsWriting)
        {
            return;
        }

        var vTicket = Leave();
        await InterruptVoiceAsync();
        if (vTicket != intShown)
        {
            return;
        }

        Clear();
        (objProjectId, objSession, objDetails) = (aProjectId, null, new ChatDetailsDto());
        (objSessions, objMemories, objImported) = ([], [], null);
        TakeDraft();
        await LoadSessionsAsync();
        if (strPanel == "memory")
        {
            await LoadPanelAsync();
        }
    }

    private async Task NewAsync()
    {
        if (IsWriting || (intMaking == intLeft && objMaking is { IsCompleted: false }))
        {
            // One is being made already.
            return;
        }

        var vTicket = Leave();
        await InterruptVoiceAsync();
        if (vTicket != intShown)
        {
            return;
        }

        Clear();
        // A chat nobody has written in yet is used again; an empty one more helps nobody.
        await TryAsync(async () =>
        {
            objNextModel = Model;
            // What was written before there was a chat goes into the new one. What belongs to a chat stays there.
            var (vHadNone, vKeep) = (objSession is null, Model);
            var vBring = vHadNone || objDrafts.Find((objProjectId, null))?.HasContent == true;
            if (objSessions.FirstOrDefault(aSession => aSession.Title.Length == 0) is { } vEmpty)
            {
                await ShowAsync(vEmpty.SessionId, vBring);

                // A model that was chosen while no chat was open is for this one. One that was chosen in the chat before stays there.
                vKeep = vHadNone ? objNextModel : vKeep;
                if (objSession?.SessionId == vEmpty.SessionId && vKeep.Provider != StudioChatProvider.None && Model != vKeep)
                {
                    // It was made with another model once. New chat goes on with the one that is chosen now.
                    await ChooseModelAsync(vKeep);
                }

                return;
            }

            await StartSessionAsync(vBring);
        });
    }

    /// <summary>Makes a chat in the place that is open now. Whoever needs one while it is being made gets the same.</summary>
    /// <returns>The chat; null when the user went somewhere else meanwhile. Then it is not shown, and nothing goes on in it.</returns>
    private Task<Guid?> StartSessionAsync(bool aBringDraft = true)
    {
        if (intMaking != intLeft || objMaking is null or { IsFaulted: true } or { IsCanceled: true })
        {
            intMaking = intLeft;
            objMaking = MakeSessionAsync(aBringDraft);
        }

        return objMaking;
    }

    /// <summary>A message, or a short text, is for the chat that is open. A New chat that is still on its way would come between, so it is not opened any more; it is in the list.</summary>
    private void Stay()
    {
        intShown++;
        intMaking = objSession is null ? intMaking : -1;
    }

    private async Task<Guid?> MakeSessionAsync(bool aBringDraft)
    {
        var (vLeft, vModel, vHadNone) = (intLeft, objNextModel, objSession is null);
        var vNew = await objClient.CreateSessionAsync(new StudioChatSessionRequest { Model = vModel, ProjectId = objProjectId });
        if (vLeft != intLeft || intMaking != vLeft)
        {
            await (blnGone ? Task.CompletedTask : LoadSessionsAsync());
            return null;
        }

        await ShowAsync(vNew.SessionId, aBringDraft);
        if (vHadNone && vModel != objNextModel && objSession?.SessionId == vNew.SessionId)
        {
            // A model that was chosen while the chat was being made is this chat's.
            await ChooseModelAsync(objNextModel);
        }

        await LoadSessionsAsync();
        return vLeft == intLeft ? vNew.SessionId : null;
    }

    private Task RenameAsync((Guid SessionId, string Title) aNew) => TryAsync(async () =>
    {
        var vNamed = await objClient.RenameAsync(aNew.SessionId, aNew.Title);
        objDrafts.Forms.SavedTitle(aNew.SessionId, aNew.Title);
        objSession = objSession?.SessionId == aNew.SessionId ? objSession with { Title = vNamed.Title } : objSession;
        await LoadSessionsAsync();
    });

    private Task DeleteAsync() => TryAsync(async () =>
    {
        var (vGone, vPlace) = (objDeleting!.SessionId, objProjectId);
        objDeleting = null;
        await objClient.DeleteSessionAsync(vGone);
        objDrafts.Remove((vPlace, vGone));
        objDrafts.Forms.Titles.Remove(vGone);
        objMaking = null;
        if (objSession?.SessionId == vGone)
        {
            Clear();
            intLeft++;
            (objNextModel, objSession, objDetails) = (Model, null, new ChatDetailsDto());
            TakeDraft();
        }

        await LoadSessionsAsync();
    });

    /// <summary>
    /// Chooses who answers in the chat that is open now. It counts at once: words that are on their way to the model before it are stopped, and what was
    /// written so far is kept. It belongs to the chat that was open when it was made, however late the Stop arrives.
    /// </summary>
    private async Task ChooseModelAsync(StudioChatModelChoice aModel)
    {
        var (vOpen, vStopped) = (objSession?.SessionId, IsWriting && aModel != Model ? StopAsync() : Task.CompletedTask);
        objError = null;
        (objDraft.Effort, objNextModel) = (NoEffort, aModel);
        if (vOpen is not { } vId)
        {
            await vStopped;
            return;
        }

        // The choice is kept outside the page: it is saved, and counts, also when the page is left meanwhile.
        var vProblem = await objDrafts.ChooseAsync(vId, aModel, vStopped, () => objClient.ChooseModelAsync(vId, aModel));
        await TryAsync(() => SettleAsync(vId));
        objError = objSession?.SessionId == vId ? vProblem ?? objError : objError;
    }

    private async Task SendAsync()
    {
        if (IsListening)
        {
            // The words that are still being heard belong to this message.
            await objVoice!.FinishListeningAsync();
            return;
        }

        if (objDraft.Text.Trim().Length == 0 && objDraft.Pictures.Count == 0)
        {
            objError = new StudioError(StudioErrorCode.InvalidRequest, "Write something first.");
            return;
        }

        await AskAsync(null, new StudioChatSendRequest { Text = objDraft.Text, PictureAssetIds = [.. objDraft.Pictures] });
    }

    /// <summary>Asks and shows the answer while it comes. The text box is emptied only when the message has been taken.</summary>
    private async Task AskAsync(Guid? aSpeakerId, StudioChatSendRequest aRequest)
    {
        if (IsWriting)
        {
            return;
        }

        // From here on the chat cannot be changed, and one that was just being opened is not shown any more.
        using var vStop = new CancellationTokenSource();
        (objWriting, blnStopAsked, blnTaken) = (vStop, false, false);
        Stay();
        var (vSession, vMeant, vAsk) = (objSession?.SessionId, Model, ++intAsked);
        var vDraft = objDraft;
        Clear();
        try
        {
            await InterruptVoiceAsync();
            await (objVoice?.Quiet ?? Task.CompletedTask);
            if (!await MayGoOutAsync(vSession, vMeant))
            {
                return;
            }

            aRequest.Effort = vDraft.Effort == NoEffort || Current?.Efforts.Contains(vDraft.Effort) != true ? null : vDraft.Effort;
            aRequest.AllowedTools = vDraft.UseTools ? ToolsNow.ToList() : [];

            // A chat that a change just before has made is the one for this message.
            vSession ??= objSession?.SessionId ?? await StartSessionAsync();
            if (blnStopAsked || blnGone || vSession is null)
            {
                return;
            }

            if (objSession?.SessionId != vSession)
            {
                // It was made just now and is not shown yet. The message, and what is typed from here on, belong to it.
                objDrafts.Put((objProjectId, vSession), vDraft);
                objDrafts.Shown = (objProjectId, vSession);
            }

            strWritingName = ChatLabels.Short(Model, objModels);
            strWriting = string.Empty;
            if (objVoice is not null)
            {
                (objVoice.VoiceId, objVoice.Language) = (strVoice, strLanguage);
            }

            await foreach (var vEvent in objClient.AskAsync(vSession.Value, vMeant, aSpeakerId, aRequest, vStop.Token))
            {
                if (vEvent.Kind == StudioChatEventKind.Starting)
                {
                    await TakenAsync(vSession.Value, vStop);
                }

                if (vEvent.Kind == StudioChatEventKind.Starting && aRequest.RetryMessageId is null)
                {
                    // Only what was sent is taken away; what was typed after that stays.
                    vDraft.Text = vDraft.Text == aRequest.Text ? string.Empty : vDraft.Text;
                    vDraft.Pictures = [.. vDraft.Pictures.Except(aRequest.PictureAssetIds)];
                    CloseLibrary();
                    objSession = await ReadAsync(vSession.Value);
                }

                Take(vSession.Value, vEvent);
                await ShowChangesAsync();
                await ScrollAsync();
            }
        }
        catch (StudioContractException vException)
        {
            objError = vException.Error;
        }
        catch (OperationCanceledException)
        {
            // The page is gone.
        }
        finally
        {
            (objWriting, strWriting, objQuestion) = (null, null, null);
        }

        if (!blnGone && vSession is { } vShown)
        {
            var (vError, vLeft) = (objError, intLeft);
            await TryAsync(async () =>
            {
                await ShowAsync(vShown);
                await LoadSessionsAsync();
            });

            // Why it failed belongs to this answer, not to another chat or a next answer that was begun meanwhile.
            objError = vLeft == intLeft && vAsk == intAsked ? vError ?? objError : objError;
            await ShowChangesAsync();
            await ScrollAsync();
        }
    }

    /// <summary>The message has been taken. When Stop was pressed, or the page was left, before the answer had begun, it is stopped now.</summary>
    private async Task TakenAsync(Guid aSessionId, CancellationTokenSource aStop)
    {
        blnTaken = true;
        if (blnStopAsked || blnGone)
        {
            await StopChatAsync(aSessionId);
        }

        if (blnGone)
        {
            await aStop.CancelAsync();
        }
    }

    private void Take(Guid aSessionId, StudioChatEvent aEvent)
    {
        switch (aEvent.Kind)
        {
            case StudioChatEventKind.Starting:
                strNote = aEvent.Text;
                break;
            case StudioChatEventKind.Text:
                strWriting += aEvent.Text;
                if (blnSpeak)
                {
                    objVoice?.Say(aSessionId, aEvent.Text ?? string.Empty);
                }

                break;
            case StudioChatEventKind.Summary:
                objSummaries.Add(aEvent.Text ?? string.Empty);
                break;
            case StudioChatEventKind.ToolAsked:
                objQuestion = aEvent.Tool;
                break;
            case StudioChatEventKind.ToolAnswered:
                (objQuestion, strNote) = (null, aEvent.Text);
                break;
            case StudioChatEventKind.Completed when blnSpeak:
                objVoice?.FinishSaying(aSessionId);
                break;
            case StudioChatEventKind.Failed:
                objError = aEvent.Error;
                break;
        }
    }

    private async Task StopAsync()
    {
        blnStopAsked = true;
        if (objSession is { } vSession)
        {
            _ = InterruptVoiceAsync();
            await StopChatAsync(vSession.SessionId);
        }

        // Before the message has been taken the page still listens: it must know whether the words were sent.
        if (blnGone && blnTaken)
        {
            objWriting?.Cancel();
        }
    }

    /// <summary>Every Stop goes through here: the next message to that chat waits until it has arrived.</summary>
    private Task StopChatAsync(Guid aSessionId) => objDrafts.StopAsync(aSessionId, () => TryAsync(() => objClient.StopAsync(aSessionId)));

    /// <summary>A yes counts for the very question it was pressed at.</summary>
    private Task AnswerToolAsync((Guid CallId, bool Allow) aAnswer) => TryAsync(async () =>
    {
        if (objQuestion is { } vQuestion && vQuestion.CallId == aAnswer.CallId && objSession is { } vSession)
        {
            objQuestion = null;

            // What a tool finds goes to the model. A no goes always.
            await objClient.AnswerToolAsync(vSession.SessionId, vQuestion.CallId, aAnswer.Allow && await MayGoOutAsync(vSession.SessionId, Model));
        }
    });

    private async Task ToggleMicrophoneAsync()
    {
        if (objVoice is null)
        {
            objError = new StudioError(StudioErrorCode.VoiceNotReady, "Speech could not start on this page. You can type instead.");
            return;
        }

        if (IsListening)
        {
            await objVoice.FinishListeningAsync();
            return;
        }

        if (blnStartingToListen)
        {
            return;
        }

        // What is said belongs to the chat where the button was pressed. When it is left before the microphone runs, the microphone stays off.
        var vLeft = intLeft;
        blnStartingToListen = true;

        // The microphone interrupts an answer that is being spoken.
        await InterruptVoiceAsync();
        await objVoice.Quiet;
        await TryAsync(async () =>
        {
            if (vLeft != intLeft || (objSession?.SessionId ?? await StartSessionAsync()) is not { } vSession || vLeft != intLeft || IsWriting || blnGone)
            {
                return;
            }

            var vDraft = objDraft;
            var vBefore = vDraft.Text.Trim();
            objVoice.Language = strLanguage;
            var vHeard = await objVoice.ListenAsync(vSession, async aWords =>
            {
                vDraft.Text = Join(vBefore, aWords);
                await ShowChangesAsync();
            });
            vDraft.Text = vHeard.Length > 0 ? Join(vBefore, vHeard) : vBefore;
        });
        blnStartingToListen = false;

        static string Join(string aBefore, string aWords) => aBefore.Length == 0 ? aWords : $"{aBefore} {aWords}";
    }

    private Task InterruptVoiceAsync() => objVoice?.InterruptAsync(objSession?.SessionId) ?? Task.CompletedTask;

    private async Task SpeakAnswersAsync(bool aOn)
    {
        blnSpeak = aOn;
        if (!aOn)
        {
            await InterruptVoiceAsync();
        }
    }

    private async Task OpenPanelAsync(string aKey)
    {
        strPanel = strPanel == aKey ? null : aKey;
        await LoadPanelAsync();
    }

    private Task LoadPanelAsync() => TryAsync(async () =>
    {
        switch (strPanel)
        {
            case "people":
                await LoadPersonasAsync();
                break;
            case "memory":
                await LoadPersonasAsync();
                await LoadMemoriesAsync();
                break;
            case "tools":
                await LoadToolsAsync();
                break;
            case "voice" when objVoices.Count == 0:
                objVoices = (await objClient.GetVoicesAsync()).Select(aVoice => (aVoice.VoiceId, $"{aVoice.DisplayName} ({aVoice.Language})"))
                    .Concat((await objClient.GetOwnVoicesAsync()).Select(aVoice => (aVoice.CloneId.ToString(), $"{aVoice.VoiceName} (your voice)"))).ToList();
                break;
        }
    });

    /// <summary>A change to what goes along with a message. They run one after the other, and a message waits for them, also on a page that is opened later.</summary>
    private Task ChangeAsync(Func<Task> aCall)
    {
        var vLeft = intLeft;
        return objDrafts.ChangeAsync(() => TryAsync(aCall, vLeft));
    }

    /// <summary>Before Compare sends: what was changed just before is saved.</summary>
    private async Task ReadyAsync()
    {
        if (!await objDrafts.ChangedAsync())
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.InvalidRequest, NotSaved, true));
        }
    }

    /// <summary>Ticks or unticks one persona in the chat that is open now. The others stay as they are saved by then.</summary>
    private Task SetSpeakerAsync((Guid PersonaId, bool IsIn) aOne)
    {
        var (vOpen, vLeft) = (objSession?.SessionId, intLeft);
        return ChangeAsync(async () =>
        {
            // Without a chat one is made, in the place where it was ticked.
            if ((vOpen ?? (vLeft != intLeft ? null : objSession?.SessionId ?? await StartSessionAsync())) is not { } vId)
            {
                return;
            }

            var vOthers = (await objClient.GetDetailsAsync(vId)).Speakers.Select(aSpeaker => aSpeaker.PersonaId).Where(aId => aId != aOne.PersonaId);
            TakeDetails(vId, await objClient.SetSpeakersAsync(vId, aOne.IsIn ? [.. vOthers, aOne.PersonaId] : [.. vOthers]));
        });
    }

    /// <summary>Shows a chat's details while that chat is open. A reply that comes after it was left is not shown.</summary>
    private void TakeDetails(Guid aSessionId, ChatDetailsDto aDetails) => objDetails = objSession?.SessionId == aSessionId ? aDetails : objDetails;

    /// <summary>What is remembered in the place that is open now. A list that comes after the place was left is not shown.</summary>
    private async Task LoadMemoriesAsync()
    {
        var vPlace = objProjectId;
        var vAll = await objClient.GetMemoriesAsync(vPlace);
        objMemories = vPlace == objProjectId ? vAll : objMemories;
    }

    /// <summary>The user's personas. A list that was read before the last change began is not shown over what that change shows.</summary>
    private async Task LoadPersonasAsync()
    {
        await objDrafts.ChangedAsync();
        var vBegun = objDrafts.Begun;
        var vAll = await objClient.GetPersonasAsync();
        objPersonas = vBegun == objDrafts.Begun ? vAll : objPersonas;
    }

    /// <summary>The tools and their settings, in the same way.</summary>
    private async Task LoadToolsAsync()
    {
        await objDrafts.ChangedAsync();
        var vBegun = objDrafts.Begun;
        var vAll = await objClient.GetToolsAsync();
        objTools = vBegun == objDrafts.Begun || objTools.Tools.Count == 0 ? vAll : objTools;
    }

    private Task SavePersonaAsync(ChatPersonaDto aPersona) => ChangeAsync(async () =>
    {
        await objClient.SavePersonaAsync(aPersona);
        objDrafts.Forms.Personas.Saved(aPersona);
        await PeopleChangedAsync();
    });

    private Task ImportCardAsync(IBrowserFile aFile) => ChangeAsync(async () =>
    {
        await objClient.ImportCardAsync(new ChatCardFileDto(aFile.Name, await ChatFiles.ReadAsync(aFile, LargestCard)));
        await PeopleChangedAsync();
    });

    private Task DeletePersonaAsync()
    {
        var vGone = objDeletingPersona!.PersonaId;
        objDeletingPersona = null;
        return ChangeAsync(async () =>
        {
            await objClient.DeletePersonaAsync(vGone);
            objDrafts.Forms.Deleted(vGone);
            await PeopleChangedAsync();
        });
    }

    private async Task PeopleChangedAsync()
    {
        objPersonas = await objClient.GetPersonasAsync();
        if (objSession is { } vSession)
        {
            TakeDetails(vSession.SessionId, await objClient.GetDetailsAsync(vSession.SessionId));
        }
    }

    private Task RememberAsync((string Text, Guid? PersonaId) aNew)
    {
        var vPlace = objProjectId;
        return ChangeAsync(async () =>
        {
            await objClient.RememberAsync(new ChatMemoryDto(Guid.Empty, vPlace, aNew.PersonaId, aNew.Text, default));
            objDrafts.Forms.In(vPlace).Remembered(aNew.Text);
            await LoadMemoriesAsync();
        });
    }

    private Task ForgetAsync(Guid aMemoryId) => ChangeAsync(async () =>
    {
        await objClient.ForgetAsync(aMemoryId);
        await LoadMemoriesAsync();
    });

    /// <summary>Saves the one switch that was pressed. The others stay as they are saved by then, so two that are pressed quickly both count.</summary>
    private Task SaveToolsAsync(ChatToolSettingsDto aSettings)
    {
        var vShown = objTools.Settings;
        var (vOn, vOff) = (aSettings.TurnedOn.Except(vShown.TurnedOn).ToArray(), vShown.TurnedOn.Except(aSettings.TurnedOn).ToArray());
        return ChangeAsync(async () =>
        {
            var vSaved = objTools.Settings;
            objTools = await objClient.SaveToolsAsync(new ChatToolSettingsDto(
                aSettings.ReadOnly == vShown.ReadOnly ? vSaved.ReadOnly : aSettings.ReadOnly,
                aSettings.DesktopActions == vShown.DesktopActions ? vSaved.DesktopActions : aSettings.DesktopActions,
                [.. vSaved.TurnedOn.Except(vOff).Union(vOn)]));
        });
    }

    /// <summary>Takes a file into the place where it was picked, also when it is read slowly.</summary>
    private Task ImportAsync(IBrowserFile aFile)
    {
        var vPlace = objProjectId;
        return TryAsync(async () =>
        {
            var vMade = await objClient.ImportAsync(new ChatImportRequestDto(aFile.Name, await ChatFiles.ReadAsync(aFile, ChatFilesPanel.Largest), vPlace));
            objImported = vPlace == objProjectId ? vMade : objImported;
            await LoadSessionsAsync();
        });
    }

    private Task ExportAsync(ChatExportKindDto aKind) => TryAsync(async () =>
    {
        var vId = objSession!.SessionId;
        var vSaved = await objClient.ExportAsync(vId, aKind);
        objExported = objSession?.SessionId == vId ? vSaved : objExported;
        if (vSaved.SavedAt is { } vPath)
        {
            await FileReveal.RevealAsync(vPath);
        }
    });

    /// <summary>Lets the chat's model write the short text. Stop, another model and leaving the page end it.</summary>
    private async Task ShortenAsync()
    {
        if (IsWriting || objSession is not { SessionId: var vId })
        {
            return;
        }

        using var vStop = new CancellationTokenSource();
        (objWriting, blnStopAsked, blnTaken) = (vStop, false, false);
        Stay();
        var vMeant = Model;
        Clear();
        await TryAsync(async () =>
        {
            if (!await MayGoOutAsync(vId, vMeant))
            {
                return;
            }

            blnShortening = true;
            await ShowChangesAsync();
            var vShort = objClient.CompactAsync(vId, vMeant);
            while (await Task.WhenAny(vShort, Task.Delay(100)) != vShort)
            {
                if (blnStopAsked || blnGone)
                {
                    // Stop may have come before the engine had begun, so it is said until the work has ended.
                    await StopChatAsync(vId);
                }
            }

            await vShort;
            TakeDetails(vId, await objClient.GetDetailsAsync(vId));
        });
        (objWriting, blnShortening) = (null, false);
        if (!blnGone)
        {
            await TryAsync(() => SettleAsync(vId));
        }
    }

    private Task UndoShortenAsync()
    {
        var vId = objSession!.SessionId;
        return ChangeAsync(async () =>
        {
            await objClient.UndoCompactAsync(vId);
            TakeDetails(vId, await objClient.GetDetailsAsync(vId));
        });
    }

    /// <summary>Saves a picture in the library and puts it to the message. When the chat was left meanwhile it is not put anywhere.</summary>
    private async Task AttachAsync(InputFileChangeEventArgs aArgs)
    {
        var (vDraft, vProject) = (objDraft, objProjectId);
        var (vPicture, vError) = ((Guid?)null, (StudioError?)null);
        try
        {
            vPicture = await objClient.SavePictureAsync(await ChatFiles.ReadAsync(aArgs.File, LargestPicture), vProject);
        }
        catch (StudioContractException vException)
        {
            vError = vException.Error;
        }
        catch (IOException)
        {
            vError = new StudioError(StudioErrorCode.InvalidRequest, "The file could not be read.");
        }

        intPick++;
        if (ReferenceEquals(vDraft, objDraft))
        {
            objError = vError ?? objError;
            vDraft.Pictures = vPicture is { } vNew ? [.. vDraft.Pictures, vNew] : vDraft.Pictures;
        }
    }

    private Task ToggleLibraryAsync()
    {
        if (objLibrary is not null)
        {
            CloseLibrary();
            return Task.CompletedTask;
        }

        intLibraryPage = 0;
        return MoreLibraryAsync();
    }

    /// <summary>The next pictures of this place: a project's own ones, or the ones outside projects. They are not shown when the list was closed or asked for again meanwhile.</summary>
    private Task MoreLibraryAsync() => TryAsync(async () =>
    {
        var vTurn = ++intLibrary;
        var vPage = await objClient.GetPicturesAsync(objProjectId, intLibraryPage + 1);
        if (vTurn == intLibrary)
        {
            intLibraryPage++;
            blnMoreLibrary = vPage.HasMore;
            objLibrary = [.. objLibrary ?? [], .. vPage.Pictures];
        }
    });

    private void CloseLibrary() => (objLibrary, intLibrary) = (null, intLibrary + 1);

    private void PickPicture(Guid aAssetId) =>
        objDraft.Pictures = objDraft.Pictures.Contains(aAssetId) ? [.. objDraft.Pictures.Where(aOne => aOne != aAssetId)] : [.. objDraft.Pictures, aAssetId];

    private void Clear() => (objError, strNote, objSummaries, objExported, objMarked) = (null, null, [], null, null);

    /// <summary>Whether a chat has words in its text box that were not sent.</summary>
    private bool HasUnsent(StudioChatSession? aSession) => aSession is not null && objDrafts.Find((objProjectId, aSession.SessionId))?.HasContent == true;

    private Task ShowChangesAsync() => blnGone ? Task.CompletedTask : InvokeAsync(StateHasChanged);

    private async Task ScrollAsync()
    {
        try
        {
            if (objScript is not null && !blnGone)
            {
                await objScript.InvokeVoidAsync("showNewest", objThread);
            }
        }
        catch (JSException)
        {
            // The words are there; only the scrolling is not.
        }
    }

    /// <summary>One plain line on the page for whatever goes wrong, while the chat is open where it was begun.</summary>
    /// <param name="aCall">What is done.</param>
    /// <param name="aLeft">Where it was begun, when that was before now.</param>
    /// <returns>Whether it was done.</returns>
    private async Task<bool> TryAsync(Func<Task> aCall, int? aLeft = null)
    {
        var vLeft = aLeft ?? intLeft;
        StudioError vError;
        try
        {
            await aCall();
            return true;
        }
        catch (StudioContractException vException)
        {
            vError = vException.Error;
        }
        catch (IOException)
        {
            vError = new StudioError(StudioErrorCode.InvalidRequest, "The file could not be read.");
        }

        objError = vLeft == intLeft ? vError : objError;
        return false;
    }
}
