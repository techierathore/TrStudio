// The same routes as src/TrStudioApi/Endpoints/StudioVoiceEndpoints.cs, answered in process.
using System.Security.Claims;
using TrStudio.Engine.Domain.Voice;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// The app's own voice over <see cref="ApiRoutes.StudioVoice"/> (BRD-374, BRD-380): how it stands, start and stop, listening, speaking and interrupt.
/// The user is always the signed-in one, never one a request names.
/// </summary>
public static class StudioVoiceEndpoints
{
    /// <summary>Maps the routes.</summary>
    /// <param name="aApp">The route table.</param>
    /// <returns>The same table for chaining.</returns>
    public static WebApplication MapStudioVoiceEndpoints(this WebApplication aApp)
    {
        var vVoice = aApp.MapGroup(ApiRoutes.StudioVoice).RequireAuthorization().WithTags("StudioVoice");
        vVoice.MapGet(StudioRoutes.VoiceStatus, (ClaimsPrincipal aUser, IStudioVoiceService aVoice, CancellationToken aCancellationToken) =>
            AnswerAsync(aUser, async _ => await aVoice.GetStatusAsync(aCancellationToken))).WithName("StudioVoiceStatus");
        vVoice.MapPost(StudioRoutes.VoiceStart, (ClaimsPrincipal aUser, IStudioVoiceService aVoice, CancellationToken aCancellationToken) =>
            AnswerAsync(aUser, async _ => await aVoice.StartAsync(aCancellationToken))).WithName("StudioVoiceStart");
        vVoice.MapPost(StudioRoutes.VoiceStop, (ClaimsPrincipal aUser, IStudioVoiceService aVoice, CancellationToken aCancellationToken) =>
            AnswerAsync(aUser, async _ => await aVoice.StopAsync(aCancellationToken))).WithName("StudioVoiceStop");
        vVoice.MapPost(StudioRoutes.VoiceListen, (StudioListenRequest aRequest, ClaimsPrincipal aUser, StudioVoiceStreams aStreams) =>
            AnswerAsync(aUser, aUserId => Task.FromResult<object?>(aStreams.Listen(aRequest ?? new StudioListenRequest(), aUserId)))).WithName("StudioVoiceListen");
        vVoice.MapPost(StudioRoutes.VoiceListenAudio, (Guid aStreamId, StudioListenAudio aPiece, ClaimsPrincipal aUser, StudioVoiceStreams aStreams) =>
            AnswerAsync(aUser, aUserId =>
            {
                aStreams.Take(aStreamId, aPiece, aUserId);
                return Task.FromResult<object?>(null);
            })).WithName("StudioVoiceListenAudio");
        vVoice.MapGet(StudioRoutes.VoiceListenEvents, (Guid aStreamId, ClaimsPrincipal aUser, StudioVoiceStreams aStreams, [FromQuery(Name = "after")] long aAfter = 0) =>
            AnswerAsync(aUser, aUserId => Task.FromResult<object?>(aStreams.Read<StudioListenEvent>(aStreamId, aAfter, aUserId)))).WithName("StudioVoiceListenEvents");
        vVoice.MapPost(StudioRoutes.VoiceSpeak, (StudioSpeakRequest aRequest, ClaimsPrincipal aUser, StudioVoiceStreams aStreams) =>
            AnswerAsync(aUser, aUserId => Task.FromResult<object?>(aStreams.Speak(aRequest ?? new StudioSpeakRequest(), aUserId)))).WithName("StudioVoiceSpeak");
        vVoice.MapGet(StudioRoutes.VoiceSpeakEvents, (Guid aStreamId, ClaimsPrincipal aUser, StudioVoiceStreams aStreams, [FromQuery(Name = "after")] long aAfter = 0) =>
            AnswerAsync(aUser, aUserId => Task.FromResult<object?>(aStreams.Read<StudioSpeakEvent>(aStreamId, aAfter, aUserId)))).WithName("StudioVoiceSpeakEvents");
        vVoice.MapPost(StudioRoutes.VoiceInterrupt, (Guid aSessionId, ClaimsPrincipal aUser, IStudioVoiceService aVoice, CancellationToken aCancellationToken) =>
            AnswerAsync(aUser, async aUserId => await aVoice.InterruptAsync(aSessionId, aUserId, aCancellationToken))).WithName("StudioVoiceInterrupt");
        return aApp;
    }

    /// <summary>Answers for the signed-in user; a refusal is its StudioError with the status the contract names.</summary>
    private static async Task<IResult> AnswerAsync(ClaimsPrincipal aUser, Func<string, Task<object?>> aDo)
    {
        if ((aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? aUser.FindFirst("sub")?.Value) is not { Length: > 0 } vUserId)
        {
            return Results.Unauthorized();
        }

        try
        {
            return await aDo(vUserId) is { } vAnswer ? Results.Ok(vAnswer) : Results.NoContent();
        }
        catch (StudioContractException vException)
        {
            return Results.Json(vException.Error, statusCode: vException.Error.Code switch
            {
                StudioErrorCode.NotFound => StatusCodes.Status404NotFound,
                StudioErrorCode.PermissionDenied => StatusCodes.Status403Forbidden,
                StudioErrorCode.InvalidRequest => StatusCodes.Status400BadRequest,
                _ => StatusCodes.Status409Conflict,
            });
        }
    }
}
