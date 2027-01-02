using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using TrStudio.Models.Contracts;
using TrStudioUI.Auth;

namespace TrStudioUI.Pages.Chat;

/// <summary>
/// What one user has written and not sent, by project and chat, where they were, and which model choices are still being saved. It is kept while the
/// app's window is open, so it is there again when the Chat page is left and opened. It is held in memory only: nothing unsent is written to the disk,
/// and closing the app ends it.
/// </summary>
internal sealed class ChatDrafts
{
    // The signed-in session lives as long as the window, and this goes with it. So no other part of the app has to register anything.
    private static readonly ConditionalWeakTable<IAuthSession, Dictionary<string, ChatDrafts>> Windows = new();

    private readonly Dictionary<(Guid? ProjectId, Guid? SessionId), ChatDraft> objAll = [];

    // By chat: a chat has an id of its own and is in one project only.
    private readonly ConcurrentDictionary<Guid, Choice> objChoices = new();
    private readonly ConcurrentDictionary<Guid, int> objTurns = new();
    private readonly ConcurrentDictionary<Guid, Task> objSaves = new();
    private readonly ConcurrentDictionary<Guid, Task> objStops = new();
    private Task<bool> objChange = Task.FromResult(true);
    private int intChanges;

    private sealed record Choice(StudioChatModelChoice Model, Task<StudioError?> Saving);

    /// <summary>What is typed in the other fields of the page.</summary>
    public ChatForms Forms { get; } = new();

    /// <summary>The place and chat that were shown last; null before the first visit.</summary>
    public (Guid? ProjectId, Guid? SessionId)? Shown { get; set; }

    /// <summary>The drafts of one user in this window, and of nobody else.</summary>
    /// <param name="aWindow">The window's session.</param>
    /// <param name="aUserId">The user the page was opened for. The session is not asked here: somebody else may be signed in by now.</param>
    public static ChatDrafts Of(IAuthSession aWindow, string? aUserId)
    {
        if (aUserId is not { Length: > 0 } vUser)
        {
            return new ChatDrafts();
        }

        var vUsers = Windows.GetOrCreateValue(aWindow);
        lock (vUsers)
        {
            return vUsers.TryGetValue(vUser, out var vOwn) ? vOwn : vUsers[vUser] = new ChatDrafts();
        }
    }

    /// <summary>Goes up when a choice begins and when it ends, so a chat that was read meanwhile is read again.</summary>
    public int Changes => Volatile.Read(ref intChanges);

    /// <summary>The model that was chosen for this chat and is still being saved; null when none is.</summary>
    public StudioChatModelChoice? Choosing(Guid? aSessionId) => aSessionId is { } vId && objChoices.TryGetValue(vId, out var vChoice) ? vChoice.Model : null;

    /// <summary>
    /// Saves a choice for its own chat. It counts from now on. One that is not the newest of its chat any more when its turn comes is dropped, so an
    /// older one never covers a newer one. It goes on when the page is left.
    /// </summary>
    /// <param name="aSessionId">The chat that was open when it was made.</param>
    /// <param name="aModel">The model that was chosen.</param>
    /// <param name="aFirst">What has to end before it is saved: the Stop of an answer.</param>
    /// <param name="aSave">Saves it.</param>
    /// <returns>Why it could not be saved; null when it was, or when a newer one took its place.</returns>
    public async Task<StudioError?> ChooseAsync(Guid aSessionId, StudioChatModelChoice aModel, Task aFirst, Func<Task> aSave)
    {
        Interlocked.Increment(ref intChanges);
        var vTurn = objTurns.AddOrUpdate(aSessionId, 1, (_, aBefore) => aBefore + 1);
        var vMine = new Choice(aModel, SaveAsync(aSessionId, vTurn, aFirst, aSave));
        objChoices[aSessionId] = vMine;
        var vProblem = await vMine.Saving;
        objChoices.TryRemove(new KeyValuePair<Guid, Choice>(aSessionId, vMine));
        Interlocked.Increment(ref intChanges);
        return vProblem;
    }

    /// <summary>Waits until no choice of this chat is being saved any more.</summary>
    /// <returns>Why the last one that was waited for could not be saved; null when it was, or when there was none.</returns>
    public async Task<StudioError?> SavedAsync(Guid? aSessionId)
    {
        var (vProblem, vSeen) = ((StudioError?)null, (Choice?)null);
        while (aSessionId is { } vId && objChoices.TryGetValue(vId, out var vChoice) && vChoice != vSeen)
        {
            vSeen = vChoice;
            vProblem = await vChoice.Saving;
        }

        return vProblem;
    }

    /// <summary>Sends a Stop at once and remembers it until it has arrived. It names the chat and not the answer, so a late one would end the next answer.</summary>
    public Task StopAsync(Guid aSessionId, Func<Task> aStop)
    {
        var vMine = aStop();
        objStops[aSessionId] = objStops.TryGetValue(aSessionId, out var vBefore) ? Task.WhenAll(vBefore, vMine) : vMine;
        return vMine;
    }

    /// <summary>Waits until no Stop is on its way to this chat any more.</summary>
    public async Task StoppedAsync(Guid? aSessionId)
    {
        while (aSessionId is { } vId && objStops.TryGetValue(vId, out var vStop) && !vStop.IsCompleted)
        {
            await vStop;
        }
    }

    /// <summary>How many changes have begun. What was read before the last one began is not shown over it.</summary>
    public int Begun { get; private set; }

    /// <summary>
    /// A change to what goes along with a message: who takes part, what is remembered, the tools, the short text. They run one after the other, each on
    /// what the one before has saved, and a message waits for them.
    /// </summary>
    /// <param name="aCall">Makes the change; false when it could not be saved.</param>
    public Task<bool> ChangeAsync(Func<Task<bool>> aCall)
    {
        Begun++;
        return objChange = RunAsync(objChange.IsCompleted ? Task.FromResult(true) : objChange);

        async Task<bool> RunAsync(Task<bool> aBefore)
        {
            var vBefore = await aBefore;
            return await aCall() && vBefore;
        }
    }

    /// <summary>Waits until every change that has begun has ended.</summary>
    /// <returns>False when one that was waited for could not be saved.</returns>
    public async Task<bool> ChangedAsync()
    {
        var vAll = true;
        while (objChange is { IsCompleted: false } vChange)
        {
            vAll = await vChange && vAll;
        }

        return vAll;
    }

    private async Task<StudioError?> SaveAsync(Guid aSessionId, int aTurn, Task aFirst, Func<Task> aSave)
    {
        await aFirst;
        await (objSaves.TryGetValue(aSessionId, out var vBefore) ? vBefore : Task.CompletedTask);
        if (objTurns[aSessionId] != aTurn)
        {
            return null;
        }

        var vMine = TryAsync(aSave);
        objSaves[aSessionId] = vMine;
        return await vMine;
    }

    private static async Task<StudioError?> TryAsync(Func<Task> aSave)
    {
        try
        {
            await aSave();
            return null;
        }
        catch (StudioContractException vException)
        {
            return vException.Error;
        }
    }

    /// <summary>The draft of a place and chat; null when nothing was begun there.</summary>
    public ChatDraft? Find((Guid? ProjectId, Guid? SessionId) aPlace) => objAll.GetValueOrDefault(aPlace);

    /// <summary>Whether this draft belongs to a place already.</summary>
    public bool Has(ChatDraft aDraft) => objAll.ContainsValue(aDraft);

    /// <summary>Puts a draft to a place and chat. It is taken away from where it was.</summary>
    public ChatDraft Put((Guid? ProjectId, Guid? SessionId) aPlace, ChatDraft aDraft)
    {
        foreach (var vOld in objAll.Where(aPair => ReferenceEquals(aPair.Value, aDraft)).Select(aPair => aPair.Key).ToArray())
        {
            objAll.Remove(vOld);
        }

        return objAll[aPlace] = aDraft;
    }

    /// <summary>Forgets a draft: its chat was deleted.</summary>
    public void Remove((Guid? ProjectId, Guid? SessionId) aPlace) => objAll.Remove(aPlace);
}
