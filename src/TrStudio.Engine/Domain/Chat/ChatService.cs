using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Logging;
using TrStudio.Models.Contracts;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>
/// Chat (BRD-381, BRD-390 to BRD-393). The model the user chose answers, or there is a clear failure: nobody else is asked, LM Studio is not
/// started, and nothing is made up. This part keeps the chats, personas, memories and settings; the answer itself is in the other part.
/// </summary>
internal sealed partial class ChatService : IChatStudio
{
    private const int LongestTitle = 80;
    private const int LongestText = 200_000;
    private const int LongestInstructions = 20_000;
    private const int MostSpeakers = 6;
    private const int KeptMessages = 4;

    private readonly ChatStore objStore;
    private readonly ChatTools objTools;
    private readonly IReadOnlyList<IChatAnswerer> objAnswerers;
    private readonly IProjectRepository? objProjects;
    private readonly IAssetRepository? objAssets;
    private readonly ChatReachRule? objReach;
    private readonly TimeProvider objClock;
    private readonly ILogger<ChatService> objLog;
    private readonly ConcurrentDictionary<Guid, ChatRun> objRuns = new();

    public ChatService(ChatStore aStore, ChatTools aTools, IEnumerable<IChatAnswerer> aAnswerers, ILogger<ChatService> aLog, IProjectRepository? aProjects = null, IAssetRepository? aAssets = null, TimeProvider? aClock = null, ChatReachRule? aReach = null)
    {
        objStore = aStore;
        objTools = aTools;
        objAnswerers = aAnswerers.ToArray();
        objLog = aLog;
        objProjects = aProjects;
        objAssets = aAssets;
        objReach = aReach;
        objClock = aClock ?? TimeProvider.System;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<StudioChatModel>> GetModelsAsync(string aUserId, CancellationToken aCancellationToken = default)
    {
        var vAll = await Task.WhenAll(objAnswerers.Select(aOne => aOne.GetModelsAsync(aUserId, aCancellationToken))).ConfigureAwait(false);
        return vAll.SelectMany(aOne => aOne).Select(aFacts => aFacts.Model).ToArray();
    }

    /// <inheritdoc/>
    public async Task<StudioChatSession> CreateSessionAsync(StudioChatSessionRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        CheckInstructions(aRequest.Instructions);
        Whole(aRequest.Title, LongestTitle, "title");
        await CheckProjectAsync(aRequest.ProjectId, aUserId, aCancellationToken).ConfigureAwait(false);
        var vChat = NewChat(aRequest.Title, CheckModel(aRequest.Model), aRequest.ProjectId, aRequest.Instructions);
        await objStore.AddSessionsAsync([(vChat, [])], aUserId, aCancellationToken).ConfigureAwait(false);
        return vChat.Session;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<StudioChatSession>> GetSessionsAsync(Guid? aProjectId, string aUserId, CancellationToken aCancellationToken = default) =>
        (await objStore.GetSessionsAsync(aProjectId, aUserId, aCancellationToken).ConfigureAwait(false)).Select(aChat => aChat.Session).ToArray();

    /// <inheritdoc/>
    public async Task<StudioChatSession> GetSessionAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vChat = await ReadAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        var vMessages = await objStore.GetMessagesAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        return vChat.Session with { Messages = vMessages.Select(aOne => aOne.Message).ToArray() };
    }

    /// <inheritdoc/>
    public async Task<StudioChatSession> ChooseModelAsync(Guid aSessionId, StudioChatModelChoice aModel, string aUserId, CancellationToken aCancellationToken = default)
    {
        await ReadAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        await objStore.SetModelAsync(aSessionId, CheckModel(aModel), aUserId, aCancellationToken).ConfigureAwait(false);
        return await GetSessionAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<StudioChatSession> RenameSessionAsync(Guid aSessionId, PromptChatSessionRenameRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        await ReadAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        var vTitle = Whole(aRequest.Title, LongestTitle, "title");
        await objStore.SetTitleAsync(aSessionId, vTitle.Length > 0 ? vTitle : throw ChatFailure.Invalid("Write a title."), aUserId, aCancellationToken).ConfigureAwait(false);
        return await GetSessionAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task DeleteSessionAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        await ReadAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        if (objRuns.ContainsKey(aSessionId))
        {
            throw Busy();
        }

        await objStore.DeleteSessionAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<bool> StopAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        await ReadAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        return objRuns.TryGetValue(aSessionId, out var vRun) && vRun.Stop();
    }

    /// <inheritdoc/>
    public async Task AnswerToolAsync(Guid aSessionId, Guid aCallId, StudioToolAnswer aAnswer, string aUserId, CancellationToken aCancellationToken = default)
    {
        await ReadAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        if (!objRuns.TryGetValue(aSessionId, out var vRun))
        {
            throw ChatFailure.Of(StudioErrorCode.NotFound, "This question is not open any more.");
        }

        vRun.Answer(aCallId, aAnswer);
    }

    /// <inheritdoc/>
    public async Task<ChatDetails> GetDetailsAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vChat = await ReadAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        var vSpeakers = await SpeakersAsync(vChat, aUserId, aCancellationToken).ConfigureAwait(false);
        var vMessages = await objStore.GetMessagesAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        return new ChatDetails
        {
            SessionId = aSessionId,
            Speakers = vSpeakers,
            NextSpeakerId = vSpeakers.Count > 1 ? vSpeakers[vChat.NextSpeaker % vSpeakers.Count].PersonaId : null,
            SpeakerNames = vMessages.Where(aOne => aOne.SpeakerName is not null).ToDictionary(aOne => aOne.Message.MessageId, aOne => aOne.SpeakerName!),
            Origin = vChat.Origin,
            Imported = vMessages.Count(aOne => aOne.IsImported),
            CompareId = vChat.CompareId,
            Compaction = (await objStore.GetCompactionAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false))?.Compaction,
            OnlineProvider = objReach is null ? null : await objReach.ProviderAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false),
        };
    }

    /// <inheritdoc/>
    public async Task<ChatDetails> SetSpeakersAsync(Guid aSessionId, ChatSpeakers aSpeakers, string aUserId, CancellationToken aCancellationToken = default)
    {
        await ReadAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        var vIds = (aSpeakers.PersonaIds ?? []).Distinct().ToArray();
        if (vIds.Length > MostSpeakers)
        {
            throw ChatFailure.Invalid($"At most {MostSpeakers} personas can be in one chat.");
        }

        var vKnown = (await objStore.GetPersonasAsync(aUserId, aCancellationToken).ConfigureAwait(false)).Select(aOne => aOne.PersonaId).ToHashSet();
        if (!vIds.All(vKnown.Contains))
        {
            throw ChatFailure.Of(StudioErrorCode.NotFound, "This persona is not there.");
        }

        await objStore.SetSpeakersAsync(aSessionId, vIds, 0, aUserId, aCancellationToken).ConfigureAwait(false);
        return await GetDetailsAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<ChatPersona>> GetPersonasAsync(string aUserId, CancellationToken aCancellationToken = default) => objStore.GetPersonasAsync(aUserId, aCancellationToken);

    /// <inheritdoc/>
    public async Task<ChatPersona> SavePersonaAsync(ChatPersona aPersona, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vPersona = aPersona with { Name = Whole(aPersona.Name, LongestTitle, "name"), Description = Whole(aPersona.Description, 200, "description"), Instructions = aPersona.Instructions?.Trim() ?? string.Empty };
        if (vPersona.Name.Length == 0 || vPersona.Instructions.Length == 0)
        {
            throw ChatFailure.Invalid("A persona needs a name and a text about how it behaves.");
        }

        CheckInstructions(vPersona.Instructions, vPersona.IsCard ? LongestText : LongestInstructions);
        if (vPersona.PersonaId == Guid.Empty)
        {
            vPersona = vPersona with { PersonaId = Guid.NewGuid() };
        }
        else
        {
            var vBefore = (await objStore.GetPersonasAsync(aUserId, aCancellationToken).ConfigureAwait(false)).FirstOrDefault(aOne => aOne.PersonaId == vPersona.PersonaId)
                ?? throw ChatFailure.Of(StudioErrorCode.NotFound, "This persona is not there.");
            // A card stays a card: its text came from a file, whoever saves it again.
            vPersona = vPersona with { IsCard = vBefore.IsCard };
        }

        return await objStore.SavePersonaAsync(vPersona, aUserId, aCancellationToken).ConfigureAwait(false) ? vPersona : throw ChatFailure.Of(StudioErrorCode.NotFound, "This persona is not there.");
    }

    /// <inheritdoc/>
    public async Task DeletePersonaAsync(Guid aPersonaId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (!await objStore.DeletePersonaAsync(aPersonaId, aUserId, aCancellationToken).ConfigureAwait(false))
        {
            throw ChatFailure.Of(StudioErrorCode.NotFound, "This persona is not there.");
        }
    }

    /// <inheritdoc/>
    public Task<ChatPersona> ImportCardAsync(ChatCardFile aFile, string aUserId, CancellationToken aCancellationToken = default) => SavePersonaAsync(ChatCard.Read(aFile), aUserId, aCancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ChatMemory>> GetMemoriesAsync(Guid? aProjectId, string aUserId, CancellationToken aCancellationToken = default) =>
        await objStore.GetMemoriesAsync(aProjectId, aUserId, aCancellationToken).ConfigureAwait(false);

    /// <inheritdoc/>
    public async Task<ChatMemory> RememberAsync(ChatMemory aMemory, string aUserId, CancellationToken aCancellationToken = default)
    {
        await CheckProjectAsync(aMemory.ProjectId, aUserId, aCancellationToken).ConfigureAwait(false);
        if (aMemory.PersonaId is { } vPersona && (await objStore.GetPersonasAsync(aUserId, aCancellationToken).ConfigureAwait(false)).All(aOne => aOne.PersonaId != vPersona))
        {
            throw ChatFailure.Of(StudioErrorCode.NotFound, "This persona is not there.");
        }

        var vText = Whole(aMemory.Text, 1000, "line");
        var vMemory = aMemory with { MemoryId = Guid.NewGuid(), Text = vText.Length > 0 ? vText : throw ChatFailure.Invalid("Write what to remember."), CreatedUtc = Now };
        await objStore.AddMemoryAsync(vMemory, aUserId, aCancellationToken).ConfigureAwait(false);
        return vMemory;
    }

    /// <inheritdoc/>
    public async Task ForgetAsync(Guid aMemoryId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (!await objStore.ForgetAsync(aMemoryId, aUserId, aCancellationToken).ConfigureAwait(false))
        {
            throw ChatFailure.Of(StudioErrorCode.NotFound, "This memory is not there.");
        }
    }

    /// <inheritdoc/>
    public async Task UndoCompactAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default)
    {
        await ReadAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        await objStore.DeleteCompactionAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<ChatImportResult> ImportAsync(ChatImportRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        await CheckProjectAsync(aRequest.ProjectId, aUserId, aCancellationToken).ConfigureAwait(false);
        var vFile = ChatImport.Read(aRequest.FileName, aRequest.Content ?? []);
        var vChats = vFile.Chats.Select(aChat =>
        {
            var vNew = NewChat(aChat.Title.Trim().Length > 0 ? aChat.Title : aChat.Messages[0].Text, new StudioChatModelChoice(), aRequest.ProjectId, null);
            vNew = vNew with { Origin = vFile.Origin, CreatedUtc = aChat.CreatedUtc, Session = vNew.Session with { UpdatedUtc = aChat.Messages[^1].CreatedUtc } };
            IReadOnlyList<StoredMessage> vMessages = aChat.Messages.Select(aOne => new StoredMessage(new StudioChatMessage { MessageId = Guid.NewGuid(), Role = aOne.Role, Text = aOne.Text, CreatedUtc = aOne.CreatedUtc }, 0, true, null, null, null)).ToArray();
            return (vNew, vMessages);
        }).ToArray();
        await objStore.AddSessionsAsync(vChats, aUserId, aCancellationToken).ConfigureAwait(false);
        return new ChatImportResult(vFile.Origin, vChats.Select(aChat => aChat.vNew.Session).ToArray(), vChats.Sum(aChat => aChat.vMessages.Count), vFile.LeftOut, vFile.Attachments);
    }

    /// <inheritdoc/>
    public async Task<ChatExport> ExportAsync(Guid aSessionId, ChatExportKind aKind, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vChat = await ReadAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        var vMessages = await objStore.GetMessagesAsync(aSessionId, aUserId, aCancellationToken).ConfigureAwait(false);
        return await ChatExporter.SaveAsync(ChatExporter.Write(vChat, vMessages, aKind), objStore.Folder, aCancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<ChatComparison> CompareAsync(ChatCompareRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        CheckInstructions(aRequest.Instructions);
        if (aRequest.Title?.Length > LongestText)
        {
            // The title is made from the question. One that could not be sent makes no chats.
            throw TooLong("question", aRequest.Title.Length, LongestText, "sent");
        }

        await CheckProjectAsync(aRequest.ProjectId, aUserId, aCancellationToken).ConfigureAwait(false);
        var (vFirst, vSecond) = (CheckModel(aRequest.First), CheckModel(aRequest.Second));
        if (vFirst.Provider == StudioChatProvider.None || vSecond.Provider == StudioChatProvider.None || vFirst == vSecond)
        {
            throw ChatFailure.Invalid("Choose two different models to compare.");
        }

        var vCompare = Guid.NewGuid();
        var vChats = new[] { vFirst, vSecond }.Select(aModel => NewChat(aRequest.Title, aModel, aRequest.ProjectId, aRequest.Instructions) with { CompareId = vCompare }).ToArray();
        await objStore.AddSessionsAsync([(vChats[0], []), (vChats[1], [])], aUserId, aCancellationToken).ConfigureAwait(false);
        return new ChatComparison(vCompare, vChats[0].Session, vChats[1].Session);
    }

    /// <inheritdoc/>
    public async Task<ChatToolBoard> GetToolsAsync(string aUserId, CancellationToken aCancellationToken = default) =>
        new(await objStore.GetToolsAsync(aUserId, aCancellationToken).ConfigureAwait(false), objTools.All.Where(aTool => aTool.IsThere).Select(aTool => aTool.Info).ToArray());

    /// <inheritdoc/>
    public async Task<ChatToolBoard> SaveToolsAsync(ChatToolSettings aSettings, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vOn = (aSettings.TurnedOn ?? []).Distinct().ToArray();
        if (vOn.FirstOrDefault(aName => objTools.Find(aName) is null) is { } vUnknown)
        {
            throw ChatFailure.Invalid($"There is no tool {ChatToolRules.Show(vUnknown, 40)}.");
        }

        await objStore.SetToolsAsync(aSettings with { TurnedOn = vOn }, aUserId, aCancellationToken).ConfigureAwait(false);
        return await GetToolsAsync(aUserId, aCancellationToken).ConfigureAwait(false);
    }

    private DateTime Now => objClock.GetUtcNow().UtcDateTime;

    private static StudioContractException Busy() => ChatFailure.Of(StudioErrorCode.InUse, "An answer is still being written in this chat. Wait for it or stop it first.", true);

    private async Task<StoredChat> ReadAsync(Guid aSessionId, string aUserId, CancellationToken aStop) =>
        await objStore.GetSessionAsync(aSessionId, aUserId, aStop).ConfigureAwait(false) ?? throw ChatFailure.NoChat();

    private async Task<IReadOnlyList<ChatPersona>> SpeakersAsync(StoredChat aChat, string aUserId, CancellationToken aStop)
    {
        if (aChat.PersonaIds.Count == 0)
        {
            return [];
        }

        var vAll = (await objStore.GetPersonasAsync(aUserId, aStop).ConfigureAwait(false)).ToDictionary(aOne => aOne.PersonaId);
        return aChat.PersonaIds.Where(vAll.ContainsKey).Select(aId => vAll[aId]).ToArray();
    }

    private async Task CheckProjectAsync(Guid? aProjectId, string aUserId, CancellationToken aStop)
    {
        if (aProjectId is { } vProject && (objProjects is null || await objProjects.GetAsync(vProject, aUserId, aStop).ConfigureAwait(false) is null))
        {
            throw ChatFailure.Of(StudioErrorCode.NotFound, "This project is not there.");
        }
    }

    private static StudioChatModelChoice CheckModel(StudioChatModelChoice? aModel)
    {
        var vModel = aModel ?? new StudioChatModelChoice();
        return !Enum.IsDefined(vModel.Provider) || (vModel.Provider != StudioChatProvider.None && string.IsNullOrWhiteSpace(vModel.ModelId)) || vModel.ModelId is { Length: > 500 }
            ? throw ChatFailure.Invalid("Choose the model again.")
            : vModel.Provider == StudioChatProvider.None ? new StudioChatModelChoice() : vModel with { };
    }

    private static void CheckInstructions(string? aText, int aLongest = LongestInstructions)
    {
        if (aText?.Length > aLongest)
        {
            throw TooLong("text", aText.Length, aLongest);
        }
    }

    /// <summary>A line that somebody wrote. One that is too long is refused and never cut: words would be gone without notice.</summary>
    private static string Whole(string? aText, int aLongest, string aWhat)
    {
        var vLine = ChatToolRules.Typed(aText);
        return vLine.Length <= aLongest ? vLine : throw TooLong(aWhat, vLine.Length, aLongest);
    }

    private static StudioContractException TooLong(string aWhat, int aLength, int aLongest, string aNot = "saved") =>
        ChatFailure.Invalid(string.Create(CultureInfo.InvariantCulture, $"Not {aNot}: this {aWhat} is {aLength:N0} characters long, and at most {aLongest:N0} are possible. Make it shorter and try again."));

    private StoredChat NewChat(string? aTitle, StudioChatModelChoice aModel, Guid? aProjectId, string? aInstructions) =>
        new(new StudioChatSession { SessionId = Guid.NewGuid(), Title = Title(aTitle), Model = aModel, ProjectId = aProjectId, Instructions = string.IsNullOrWhiteSpace(aInstructions) ? null : aInstructions.Trim(), UpdatedUtc = Now }, [], 0, null, null, Now);

    /// <summary>A title the app makes by itself, from a first message or an imported chat: one line, cut at a word. With its dots it is not longer than a title may be.</summary>
    private static string Title(string? aText)
    {
        var vLine = ChatToolRules.Typed(aText);
        if (vLine.Length <= LongestTitle)
        {
            return vLine;
        }

        var vCut = vLine.LastIndexOf(' ', LongestTitle - 1);
        vCut = vCut > 20 ? vCut : LongestTitle - 1;
        while (char.IsLowSurrogate(vLine[vCut]) || vLine[vCut - 1] is '\u200C' or '\u200D')
        {
            // No half emoji and no open joining sign before the dots.
            vCut--;
        }

        return vLine[..vCut] + "…";
    }
}
