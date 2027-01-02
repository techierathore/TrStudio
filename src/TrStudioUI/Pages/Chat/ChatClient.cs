using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudioUI.Pages.Chat;

/// <summary>Asks the app's Chat and voice routes. Every failure comes back as a <see cref="StudioContractException"/> with one plain line.</summary>
/// <param name="aHttp">Asks the app's routes as the user who is signed in now.</param>
/// <param name="aCheck">Runs before every request and refuses it when another user than the one this is for is signed in.</param>
internal sealed class ChatClient(HttpClient aHttp, Func<Task>? aCheck = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<List<StudioChatModel>> GetModelsAsync() => GetAsync<List<StudioChatModel>>($"{ApiRoutes.StudioChat}/models");

    public Task<List<StudioChatSession>> GetSessionsAsync(Guid? aProjectId) => GetAsync<List<StudioChatSession>>($"{ApiRoutes.StudioChat}/sessions?{Place(aProjectId)}");

    public Task<StudioChatSession> CreateSessionAsync(StudioChatSessionRequest aRequest) => SendAsync<StudioChatSession>(HttpMethod.Post, $"{ApiRoutes.StudioChat}/sessions", aRequest);

    public Task<StudioChatSession> GetSessionAsync(Guid aSessionId) => GetAsync<StudioChatSession>($"{ApiRoutes.StudioChat}/sessions/{aSessionId}");

    public Task DeleteSessionAsync(Guid aSessionId) => SendAsync(HttpMethod.Delete, $"{ApiRoutes.StudioChat}/sessions/{aSessionId}", null);

    public Task<StudioChatSession> ChooseModelAsync(Guid aSessionId, StudioChatModelChoice aModel) => SendAsync<StudioChatSession>(HttpMethod.Put, $"{ApiRoutes.StudioChat}/sessions/{aSessionId}/model", aModel);

    public Task<StudioChatSession> RenameAsync(Guid aSessionId, string aTitle) => SendAsync<StudioChatSession>(HttpMethod.Put, $"{ApiRoutes.StudioChat}/sessions/{aSessionId}/title", new PromptChatSessionRenameRequest { Title = aTitle });

    public Task<ChatDetailsDto> GetDetailsAsync(Guid aSessionId) => GetAsync<ChatDetailsDto>($"{ApiRoutes.StudioChat}/sessions/{aSessionId}/details");

    public Task<ChatDetailsDto> SetSpeakersAsync(Guid aSessionId, IReadOnlyList<Guid> aPersonaIds) => SendAsync<ChatDetailsDto>(HttpMethod.Put, $"{ApiRoutes.StudioChat}/sessions/{aSessionId}/speakers", new ChatSpeakersDto(aPersonaIds));

    public Task<bool> StopAsync(Guid aSessionId) => SendAsync<bool>(HttpMethod.Post, $"{ApiRoutes.StudioChat}/sessions/{aSessionId}/stop", null);

    public Task AnswerToolAsync(Guid aSessionId, Guid aCallId, bool aAllow) => SendAsync(HttpMethod.Post, $"{ApiRoutes.StudioChat}/sessions/{aSessionId}/tools/{aCallId}", new StudioToolAnswer(aAllow));

    /// <summary>Shortens a chat. The engine refuses when the saved choice is not the model that is meant.</summary>
    public Task<ChatCompactionDto> CompactAsync(Guid aSessionId, StudioChatModelChoice aMeant) =>
        SendAsync<ChatCompactionDto>(HttpMethod.Post, $"{ApiRoutes.StudioChat}/sessions/{aSessionId}/compact", new ChatCompactRequestDto(aMeant));

    public Task UndoCompactAsync(Guid aSessionId) => SendAsync(HttpMethod.Delete, $"{ApiRoutes.StudioChat}/sessions/{aSessionId}/compact", null);

    public Task<ChatExportDto> ExportAsync(Guid aSessionId, ChatExportKindDto aKind) => GetAsync<ChatExportDto>($"{ApiRoutes.StudioChat}/sessions/{aSessionId}/export?kind={aKind}");

    public Task<ChatImportResultDto> ImportAsync(ChatImportRequestDto aRequest) => SendAsync<ChatImportResultDto>(HttpMethod.Post, $"{ApiRoutes.StudioChat}/import", aRequest);

    public Task<ChatComparisonDto> CompareAsync(ChatCompareRequestDto aRequest) => SendAsync<ChatComparisonDto>(HttpMethod.Post, $"{ApiRoutes.StudioChat}/compare", aRequest);

    public Task<List<ChatPersonaDto>> GetPersonasAsync() => GetAsync<List<ChatPersonaDto>>($"{ApiRoutes.StudioChat}/personas");

    public Task<ChatPersonaDto> SavePersonaAsync(ChatPersonaDto aPersona) => SendAsync<ChatPersonaDto>(HttpMethod.Post, $"{ApiRoutes.StudioChat}/personas", aPersona);

    public Task<ChatPersonaDto> ImportCardAsync(ChatCardFileDto aFile) => SendAsync<ChatPersonaDto>(HttpMethod.Post, $"{ApiRoutes.StudioChat}/personas/card", aFile);

    public Task DeletePersonaAsync(Guid aPersonaId) => SendAsync(HttpMethod.Delete, $"{ApiRoutes.StudioChat}/personas/{aPersonaId}", null);

    public Task<List<ChatMemoryDto>> GetMemoriesAsync(Guid? aProjectId) => GetAsync<List<ChatMemoryDto>>($"{ApiRoutes.StudioChat}/memories?{Place(aProjectId)}");

    public Task<ChatMemoryDto> RememberAsync(ChatMemoryDto aMemory) => SendAsync<ChatMemoryDto>(HttpMethod.Post, $"{ApiRoutes.StudioChat}/memories", aMemory);

    public Task ForgetAsync(Guid aMemoryId) => SendAsync(HttpMethod.Delete, $"{ApiRoutes.StudioChat}/memories/{aMemoryId}", null);

    public Task<ChatToolBoardDto> GetToolsAsync() => GetAsync<ChatToolBoardDto>($"{ApiRoutes.StudioChat}/tools");

    public Task<ChatToolBoardDto> SaveToolsAsync(ChatToolSettingsDto aSettings) => SendAsync<ChatToolBoardDto>(HttpMethod.Put, $"{ApiRoutes.StudioChat}/tools", aSettings);

    public Task<List<ProjectResponse>> GetProjectsAsync() => GetAsync<List<ProjectResponse>>(ApiRoutes.Projects);

    /// <summary>Saves a picture in the user's library, on this Mac.</summary>
    public async Task<Guid> SavePictureAsync(byte[] aBytes, Guid? aProjectId)
    {
        var vSaved = await SendAsync<JsonElement>(HttpMethod.Post, "/api/v1/images/uploads", new ImageUploadRequest { Kind = "image", Base64Content = Convert.ToBase64String(aBytes), ProjectId = aProjectId });
        return vSaved.GetProperty("assetId").GetGuid();
    }

    /// <summary>Pictures the library has already, newest first: a project's own ones, or the ones that are in no project.</summary>
    public async Task<(List<AssetResponse> Pictures, bool HasMore)> GetPicturesAsync(Guid? aProjectId, int aPage)
    {
        const int cSize = 48;
        var vPlace = aProjectId is { } vProject ? $"&aProjectId={vProject}" : string.Empty;
        var vPage = await GetAsync<PagedResult<AssetResponse>>($"{ApiRoutes.Assets}?aKind=image&aPageSize={cSize}&aPage={aPage}{vPlace}");
        return (vPage.Items.Where(aOne => aOne.ProjectId == aProjectId).ToList(), vPage.Items.Count >= cSize);
    }

    /// <summary>Sends a message, or lets one member of a group answer, and gives the events as they come. The engine refuses when the saved choice is not the model that is meant.</summary>
    public async IAsyncEnumerable<StudioChatEvent> AskAsync(Guid aSessionId, StudioChatModelChoice aMeant, Guid? aSpeakerId, StudioChatSendRequest aRequest, [EnumeratorCancellation] CancellationToken aStop)
    {
        aStop.ThrowIfCancellationRequested();
        var vStarted = await SendAsync<StudioStreamStarted>(HttpMethod.Post, $"{ApiRoutes.StudioChat}/sessions/{aSessionId}/ask", new ChatAskRequestDto(aMeant, aRequest, aSpeakerId));
        await foreach (var vEvent in FollowAsync<StudioChatEvent>(aAfter => $"{ApiRoutes.StudioChat}/sessions/{aSessionId}/answers/{vStarted.StreamId}/events?after={aAfter}", aStop))
        {
            yield return vEvent;
        }
    }

    public Task<List<PresetVoiceResponse>> GetVoicesAsync() => GetAsync<List<PresetVoiceResponse>>($"{ApiRoutes.Voice}/preset-voices");

    public Task<List<VoiceCloneListItemResponse>> GetOwnVoicesAsync() => GetAsync<List<VoiceCloneListItemResponse>>($"{ApiRoutes.Voice}/clones");

    public Task<bool> InterruptAsync(Guid aSessionId) => SendAsync<bool>(HttpMethod.Post, $"{ApiRoutes.StudioVoice}/sessions/{aSessionId}/interrupt", null);

    public async Task<Guid> ListenAsync(StudioListenRequest aRequest) => (await SendAsync<StudioStreamStarted>(HttpMethod.Post, $"{ApiRoutes.StudioVoice}/listen", aRequest)).StreamId;

    public Task SendSoundAsync(Guid aStreamId, StudioListenAudio aSound) => SendAsync(HttpMethod.Post, $"{ApiRoutes.StudioVoice}/listen/{aStreamId}/audio", aSound);

    public IAsyncEnumerable<StudioListenEvent> HeardAsync(Guid aStreamId, CancellationToken aStop) => FollowAsync<StudioListenEvent>(aAfter => $"{ApiRoutes.StudioVoice}/listen/{aStreamId}/events?after={aAfter}", aStop);

    public async IAsyncEnumerable<StudioSpeakEvent> SpeakAsync(StudioSpeakRequest aRequest, [EnumeratorCancellation] CancellationToken aStop)
    {
        var vStarted = await SendAsync<StudioStreamStarted>(HttpMethod.Post, $"{ApiRoutes.StudioVoice}/speak", aRequest);
        await foreach (var vEvent in FollowAsync<StudioSpeakEvent>(aAfter => $"{ApiRoutes.StudioVoice}/speak/{vStarted.StreamId}/events?after={aAfter}", aStop))
        {
            yield return vEvent;
        }
    }

    /// <summary>Reads a stream's pages until its last event. The app's routes answer at once, so an empty page is asked again a little later.</summary>
    private async IAsyncEnumerable<TEvent> FollowAsync<TEvent>(Func<long, string> aAddress, [EnumeratorCancellation] CancellationToken aStop) where TEvent : IStudioEvent
    {
        var (vAfter, vWait) = (0L, 30);
        while (true)
        {
            aStop.ThrowIfCancellationRequested();
            var vPage = await GetAsync<StudioEventPage<TEvent>>(aAddress(vAfter));
            foreach (var vEvent in vPage.Events)
            {
                yield return vEvent;
            }

            if (vPage.Ended)
            {
                yield break;
            }

            vWait = vPage.Events.Count > 0 ? 30 : Math.Min(vWait * 2, 250);
            vAfter = vPage.Next;
            await Task.Delay(vWait, aStop);
        }
    }

    private static string Place(Guid? aProjectId) => aProjectId is { } vProject ? $"projectId={vProject}" : string.Empty;

    private async Task<TAnswer> GetAsync<TAnswer>(string aAddress) => await SendAsync<TAnswer>(HttpMethod.Get, aAddress, null);

    private async Task<TAnswer> SendAsync<TAnswer>(HttpMethod aMethod, string aAddress, object? aBody)
    {
        using var vResponse = await AskAsync(aMethod, aAddress, aBody);
        return await vResponse.Content.ReadFromJsonAsync<TAnswer>(Json) ?? throw NoAnswer(null);
    }

    private async Task SendAsync(HttpMethod aMethod, string aAddress, object? aBody) => (await AskAsync(aMethod, aAddress, aBody)).Dispose();

    private async Task<HttpResponseMessage> AskAsync(HttpMethod aMethod, string aAddress, object? aBody)
    {
        if (aCheck is not null)
        {
            await aCheck();
        }

        using var vRequest = new HttpRequestMessage(aMethod, aAddress) { Content = aBody is null ? null : JsonContent.Create(aBody, aBody.GetType(), options: Json) };
        HttpResponseMessage vResponse;
        try
        {
            vResponse = await aHttp.SendAsync(vRequest);
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException)
        {
            throw NoAnswer(vException);
        }

        if (vResponse.IsSuccessStatusCode)
        {
            return vResponse;
        }

        using (vResponse)
        {
            throw new StudioContractException(await ErrorAsync(vResponse));
        }
    }

    private static async Task<StudioError> ErrorAsync(HttpResponseMessage aResponse)
    {
        try
        {
            if (await aResponse.Content.ReadFromJsonAsync<StudioError>(Json) is { Message.Length: > 0 } vError)
            {
                return vError;
            }
        }
        catch (Exception vException) when (vException is JsonException or NotSupportedException)
        {
            // A route that is not there answers without a reason.
        }

        return (int)aResponse.StatusCode == 401
            ? new StudioError(StudioErrorCode.PermissionDenied, "Sign in again.")
            : new StudioError(StudioErrorCode.NotAvailable, "This part of the app is not there yet.", false, $"status {(int)aResponse.StatusCode}");
    }

    private static StudioContractException NoAnswer(Exception? aInner) => new(new StudioError(StudioErrorCode.NotAvailable, "The app did not answer. Try again.", true), aInner);
}
