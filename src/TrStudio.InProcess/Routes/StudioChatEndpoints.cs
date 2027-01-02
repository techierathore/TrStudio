using System.Security.Claims;
using TrStudio.Engine.Domain.Chat;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// Chat in the app (BRD-381, BRD-390 to BRD-393): the shared contract's routes, and below the same base the module's own ones. The user is always
/// the signed-in one. A failure answers with a StudioError as JSON.
/// </summary>
public static class StudioChatEndpoints
{
    /// <summary>Maps the routes.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The same table for chaining.</returns>
    public static WebApplication MapStudioChatEndpoints(this WebApplication aApp)
    {
        var vGroup = aApp.MapGroup(ApiRoutes.StudioChat).RequireAuthorization().WithTags("Chat");
        vGroup.MapGet(StudioRoutes.ChatModels, (ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.GetModelsAsync(aId))).WithName("ChatModels");
        vGroup.MapGet(StudioRoutes.ChatSessions, (Guid? aProjectId, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.GetSessionsAsync(aProjectId, aId))).WithName("ChatSessions");
        vGroup.MapPost(StudioRoutes.ChatSessions, (StudioChatSessionRequest aRequest, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.CreateSessionAsync(Given(aRequest), aId))).WithName("ChatNew");
        vGroup.MapGet(StudioRoutes.ChatSession, (Guid aSessionId, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.GetSessionAsync(aSessionId, aId))).WithName("ChatSession");
        vGroup.MapDelete(StudioRoutes.ChatSession, (Guid aSessionId, ClaimsPrincipal aUser, IChatStudio aChat) => DoneAsync(aUser, aId => aChat.DeleteSessionAsync(aSessionId, aId))).WithName("ChatDelete");
        vGroup.MapPut(StudioRoutes.ChatSessionModel, (Guid aSessionId, StudioChatModelChoice aModel, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.ChooseModelAsync(aSessionId, Given(aModel), aId))).WithName("ChatModel");
        vGroup.MapPut(StudioRoutes.ChatSessionTitle, (Guid aSessionId, PromptChatSessionRenameRequest aRequest, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.RenameSessionAsync(aSessionId, Given(aRequest), aId))).WithName("ChatTitle");
        vGroup.MapPost(StudioRoutes.ChatMessages, (Guid aSessionId, StudioChatSendRequest aRequest, ClaimsPrincipal aUser, IChatStudio aChat, ChatStreams aStreams) =>
            AnswerAsync(aUser, async aId => new StudioStreamStarted(await aStreams.StartAsync(aSessionId, aId, aStop => aChat.SendAsync(aSessionId, Given(aRequest), aId, aStop))))).WithName("ChatSend");
        vGroup.MapGet(StudioRoutes.ChatEvents, (Guid aSessionId, Guid aStreamId, long? aAfter, ClaimsPrincipal aUser, ChatStreams aStreams) =>
            AnswerAsync(aUser, aId => Task.FromResult(aStreams.Read(aSessionId, aStreamId, aAfter ?? 0, aId)))).WithName("ChatEvents");
        vGroup.MapPost(StudioRoutes.ChatStop, (Guid aSessionId, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.StopAsync(aSessionId, aId))).WithName("ChatStop");
        vGroup.MapPost(StudioRoutes.ChatToolAnswer, (Guid aSessionId, Guid aCallId, StudioToolAnswer aAnswer, ClaimsPrincipal aUser, IChatStudio aChat) =>
            DoneAsync(aUser, aId => aChat.AnswerToolAsync(aSessionId, aCallId, Given(aAnswer), aId))).WithName("ChatToolAnswer");
        MapOwn(vGroup);
        return aApp;
    }

    /// <summary>What the shared contract has no route for yet.</summary>
    private static void MapOwn(RouteGroupBuilder aGroup)
    {
        aGroup.MapGet("sessions/{aSessionId}/details", (Guid aSessionId, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.GetDetailsAsync(aSessionId, aId))).WithName("ChatDetails");
        aGroup.MapPut("sessions/{aSessionId}/speakers", (Guid aSessionId, ChatSpeakers aSpeakers, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.SetSpeakersAsync(aSessionId, Given(aSpeakers), aId))).WithName("ChatSpeakers");
        aGroup.MapPost("sessions/{aSessionId}/ask", (Guid aSessionId, ChatAskRequest aRequest, ClaimsPrincipal aUser, IChatStudio aChat, ChatStreams aStreams) =>
            AnswerAsync(aUser, async aId => new StudioStreamStarted(await aStreams.StartAsync(aSessionId, aId, aStop => aChat.AskAsync(aSessionId, Given(aRequest), aId, aStop))))).WithName("ChatAsk");
        aGroup.MapPost("sessions/{aSessionId}/compact", (Guid aSessionId, ChatCompactRequest aRequest, ClaimsPrincipal aUser, IChatStudio aChat) =>
            AnswerAsync(aUser, aId => aChat.CompactAsync(aSessionId, Given(aRequest), aId))).WithName("ChatCompact");
        aGroup.MapDelete("sessions/{aSessionId}/compact", (Guid aSessionId, ClaimsPrincipal aUser, IChatStudio aChat) => DoneAsync(aUser, aId => aChat.UndoCompactAsync(aSessionId, aId))).WithName("ChatUndoCompact");
        aGroup.MapGet("sessions/{aSessionId}/export", (Guid aSessionId, ChatExportKind? aKind, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.ExportAsync(aSessionId, aKind ?? ChatExportKind.Markdown, aId))).WithName("ChatExport");
        aGroup.MapPost("import", (ChatImportRequest aRequest, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.ImportAsync(Given(aRequest), aId))).WithName("ChatImport");
        aGroup.MapPost("compare", (ChatCompareRequest aRequest, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.CompareAsync(Given(aRequest), aId))).WithName("ChatCompare");
        aGroup.MapGet("personas", (ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.GetPersonasAsync(aId))).WithName("ChatPersonas");
        aGroup.MapPost("personas", (ChatPersona aPersona, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.SavePersonaAsync(Given(aPersona), aId))).WithName("ChatSavePersona");
        aGroup.MapPost("personas/card", (ChatCardFile aFile, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.ImportCardAsync(Given(aFile), aId))).WithName("ChatCard");
        aGroup.MapDelete("personas/{aPersonaId}", (Guid aPersonaId, ClaimsPrincipal aUser, IChatStudio aChat) => DoneAsync(aUser, aId => aChat.DeletePersonaAsync(aPersonaId, aId))).WithName("ChatDeletePersona");
        aGroup.MapGet("memories", (Guid? aProjectId, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.GetMemoriesAsync(aProjectId, aId))).WithName("ChatMemories");
        aGroup.MapPost("memories", (ChatMemory aMemory, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.RememberAsync(Given(aMemory), aId))).WithName("ChatRemember");
        aGroup.MapDelete("memories/{aMemoryId}", (Guid aMemoryId, ClaimsPrincipal aUser, IChatStudio aChat) => DoneAsync(aUser, aId => aChat.ForgetAsync(aMemoryId, aId))).WithName("ChatForget");
        aGroup.MapGet("tools", (ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.GetToolsAsync(aId))).WithName("ChatTools");
        aGroup.MapPut("tools", (ChatToolSettings aSettings, ClaimsPrincipal aUser, IChatStudio aChat) => AnswerAsync(aUser, aId => aChat.SaveToolsAsync(Given(aSettings), aId))).WithName("ChatSaveTools");
    }

    private static Task<IResult> DoneAsync(ClaimsPrincipal aUser, Func<string, Task> aCall) => RunAsync(aUser, async aId =>
    {
        await aCall(aId);
        return Results.NoContent();
    });

    private static Task<IResult> AnswerAsync<TAnswer>(ClaimsPrincipal aUser, Func<string, Task<TAnswer>> aCall) => RunAsync(aUser, async aId => Results.Ok(await aCall(aId)));

    private static async Task<IResult> RunAsync(ClaimsPrincipal aUser, Func<string, Task<IResult>> aCall)
    {
        if ((aUser.FindFirst(ClaimTypes.NameIdentifier) ?? aUser.FindFirst("sub"))?.Value is not { Length: > 0 } vUser)
        {
            return Results.Unauthorized();
        }

        try
        {
            return await aCall(vUser);
        }
        catch (StudioContractException vException)
        {
            return Results.Json(vException.Error, statusCode: vException.Error.Code switch
            {
                StudioErrorCode.NotFound => 404,
                StudioErrorCode.PermissionDenied => 403,
                StudioErrorCode.InvalidRequest => 400,
                _ => 409,
            });
        }
    }

    private static TRequest Given<TRequest>(TRequest? aRequest) where TRequest : class =>
        aRequest ?? throw new StudioContractException(new StudioError(StudioErrorCode.InvalidRequest, "The request is empty."));
}
