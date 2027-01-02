// Ported from src/TrStudioApi/Endpoints/CharacterEndpoints.cs (phase 3, ADR-015): the same routes, answered in process.
using System.Security.Claims;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;

using Microsoft.Extensions.DependencyInjection;
using TrStudio.InProcess.Hosting;

namespace TrStudio.InProcess.Routes;

/// <summary>
/// Endpoint mapping for synthetic characters and their RAG-backed bible (FN-036/RAG-004/BRD-27/55):
/// owner-scoped CRUD at <c>/api/v1/characters</c> and per-character bible add/list/delete/retrieve at
/// <c>/api/v1/characters/{id}/bible</c>. Every handler resolves the caller's AppManager user id and
/// passes it into the owner-filtered services (BRD-81).
/// </summary>
public static class CharacterEndpoints
{
    /// <summary>
    /// Maps the character + bible endpoints onto the application pipeline.
    /// </summary>
    /// <param name="aApp">The web application to map endpoints onto.</param>
    /// <returns>The same application for chaining.</returns>
    public static WebApplication MapCharacterEndpoints(this WebApplication aApp)
    {
        var vCharacters = aApp.MapGroup(ApiRoutes.Characters).WithTags("Characters");
        vCharacters.MapPost("", CreateCharacterAsync).WithName("CreateCharacter");
        vCharacters.MapGet("", ListCharactersAsync).WithName("ListCharacters");
        vCharacters.MapGet("{aCharacterId:guid}", GetCharacterAsync).WithName("GetCharacter");
        vCharacters.MapPut("{aCharacterId:guid}", UpdateCharacterAsync).WithName("UpdateCharacter");
        vCharacters.MapDelete("{aCharacterId:guid}", DeleteCharacterAsync).WithName("DeleteCharacter");

        // REQ-FN-124: the picture of a character is made from its prompt, price first.
        vCharacters.MapPost("picture/quote", QuotePictureAsync).WithName("QuoteCharacterPicture");
        vCharacters.MapPost("{aCharacterId:guid}/picture", StartPictureAsync).WithName("StartCharacterPicture");
        vCharacters.MapPost("{aCharacterId:guid}/picture/keep", KeepPictureAsync).WithName("KeepCharacterPicture");

        // REQ-UI-183 (BRD-301): a character made from a photo, on Local; REQ-UI-184 (BRD-302): the voice sample.
        vCharacters.MapGet("from-photo/model", PhotoModelAsync).WithName("CharacterFromPhotoModel");
        vCharacters.MapPost("from-photo", StartFromPhotoAsync).WithName("CharacterFromPhoto");

        // BRD-337: a finished picture kept as it is, with its voice clip; no picture model is asked.
        vCharacters.MapPost("as-is", AddAsIsAsync).WithName("CharacterAsIs");
        vCharacters.MapPost("{aCharacterId:guid}/voice-sample", SaveVoiceSampleAsync).WithName("SaveCharacterVoiceSample");
        vCharacters.MapPost("{aCharacterId:guid}/voice-sample/speak", SpeakVoiceSampleAsync).WithName("SpeakCharacterVoiceSample");

        // 31 Dec 2026: voice consent for exactly this character and recording, given on its Voice sample card; no clone, no job.
        vCharacters.MapGet("{aCharacterId:guid}/voice-consent", (Guid aCharacterId, ClaimsPrincipal aUser, CharacterVoiceConsentService aService, CancellationToken aStop)
            => ConsentAsync(aUser, aUserId => aService.GetAsync(aCharacterId, aUserId, aStop))).WithName("GetCharacterVoiceConsent");
        vCharacters.MapPost("{aCharacterId:guid}/voice-consent", (Guid aCharacterId, CharacterVoiceConsentRequest aRequest, ClaimsPrincipal aUser, CharacterVoiceConsentService aService, CancellationToken aStop)
            => ConsentAsync(aUser, aUserId => aService.GiveAsync(aCharacterId, aRequest.RecordingId, aUserId, aStop))).WithName("GiveCharacterVoiceConsent");
        vCharacters.MapPost("{aCharacterId:guid}/voice-consent/withdraw", (Guid aCharacterId, CharacterVoiceConsentRequest aRequest, ClaimsPrincipal aUser, CharacterVoiceConsentService aService, CancellationToken aStop)
            => ConsentAsync(aUser, aUserId => aService.WithdrawAsync(aCharacterId, aRequest.RecordingId, aUserId, aStop))).WithName("WithdrawCharacterVoiceConsent");
        vCharacters.MapPost("{aCharacterId:guid}/voice-consent/made-here", (Guid aCharacterId, CharacterVoiceConsentRequest aRequest, ClaimsPrincipal aUser, CharacterVoiceConsentService aService, CancellationToken aStop)
            => ConsentAsync(aUser, aUserId => aService.MarkMadeHereAsync(aCharacterId, aRequest.RecordingId, aUserId, aStop))).WithName("MarkCharacterVoiceMadeHere");

        // BRD-375: everyone realistic, with where each stands. BRD-379: Adult and the agreement of the person in this very photo.
        vCharacters.MapGet("realistic", async (ClaimsPrincipal aUser, CharacterLikenessService aService, ICharacterService aCharacters, CancellationToken aStop) =>
        {
            if (ResolveUserId(aUser) is not { } vUserId)
            {
                return Results.Unauthorized();
            }

            var vSaved = (await aCharacters.ListAsync(vUserId, aStop)).ToDictionary(aCharacter => aCharacter.CharacterId);
            return Results.Ok((await aService.PeopleAsync(vUserId, aStop)).Where(aPerson => vSaved.ContainsKey(aPerson.Person.CharacterId))
                .Select(aPerson => new { character = vSaved[aPerson.Person.CharacterId], standing = aPerson.Standing }));
        }).WithName("ListRealisticPeople");
        vCharacters.MapGet("{aCharacterId:guid}/photo-consent", (Guid aCharacterId, ClaimsPrincipal aUser, CharacterLikenessService aService, CancellationToken aStop)
            => ConsentAsync(aUser, aUserId => aService.GetAsync(aCharacterId, aUserId, aStop))).WithName("GetCharacterPhotoConsent");
        vCharacters.MapPost("{aCharacterId:guid}/photo-consent", (Guid aCharacterId, CharacterPhotoConsentRequest aRequest, ClaimsPrincipal aUser, CharacterLikenessService aService, CancellationToken aStop)
            => ConsentAsync(aUser, aUserId => aService.AgreeAsync(aCharacterId, aRequest.PhotoHash, aRequest.Adult, aRequest.Agreed, aUserId, aStop))).WithName("GiveCharacterPhotoConsent");
        vCharacters.MapPost("{aCharacterId:guid}/photo-consent/withdraw", (Guid aCharacterId, ClaimsPrincipal aUser, CharacterLikenessService aService, CancellationToken aStop)
            => ConsentAsync(aUser, aUserId => aService.WithdrawAsync(aCharacterId, aUserId, aStop))).WithName("WithdrawCharacterPhotoConsent");

        vCharacters.MapPost("{aCharacterId:guid}/bible", AddBibleEntryAsync).WithName("AddCharacterBibleEntry");
        vCharacters.MapGet("{aCharacterId:guid}/bible", ListBibleEntriesAsync).WithName("ListCharacterBibleEntries");
        vCharacters.MapGet("{aCharacterId:guid}/bible/retrieve", RetrieveBibleAsync).WithName("RetrieveCharacterBible");
        vCharacters.MapPut("bible/{aEntryId:guid}", UpdateBibleEntryAsync).WithName("UpdateCharacterBibleEntry");
        vCharacters.MapDelete("bible/{aEntryId:guid}", DeleteBibleEntryAsync).WithName("DeleteCharacterBibleEntry");
        return aApp;
    }

    /// <summary>FN-036: creates a character and mints its locked identity.</summary>
    private static async Task<IResult> CreateCharacterAsync(
        CharacterUpsertRequest aRequest,
        ClaimsPrincipal aUser,
        ICharacterService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            var vResponse = await aService.CreateAsync(aRequest, vUserId, aCancellationToken);
            return Results.Created($"{ApiRoutes.Characters}/{vResponse.CharacterId}", vResponse);
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    /// <summary>REQ-FN-124: the picture model and its price, before anything is sent.</summary>
    private static async Task<IResult> QuotePictureAsync(
        CharacterPictureRequest? aRequest,
        ClaimsPrincipal aUser,
        CharacterPictureService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aService.QuoteAsync(aRequest?.ModelId, vUserId, aCancellationToken));
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            return Results.BadRequest(new { error = "The picture price could not be read: " + vException.Message });
        }
    }

    /// <summary>REQ-FN-124: queues the character's picture on the connected picture model.</summary>
    private static async Task<IResult> StartPictureAsync(
        Guid aCharacterId,
        CharacterPictureRequest? aRequest,
        ClaimsPrincipal aUser,
        CharacterPictureService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aService.StartAsync(aCharacterId, aRequest?.ModelId, vUserId, aCancellationToken, aRememberModel: true));
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    /// <summary>REQ-FN-124: keeps a finished picture job's picture as the character's reference.</summary>
    private static async Task<IResult> KeepPictureAsync(
        Guid aCharacterId,
        CharacterPictureKeepRequest aRequest,
        ClaimsPrincipal aUser,
        CharacterPictureService aService,
        ICharacterService aCharacters,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            await aService.AttachAsync(aCharacterId, aRequest.JobId, vUserId, aCancellationToken);
            var vCharacter = await aCharacters.GetAsync(aCharacterId, vUserId, aCancellationToken);
            return vCharacter is null ? Results.NotFound() : Results.Ok(vCharacter);
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    /// <summary>REQ-UI-183: the Local keep-the-face model and a plain line about it, before anything is made.</summary>
    private static async Task<IResult> PhotoModelAsync(CharacterPhotoService aService, CancellationToken aCancellationToken)
    {
        var (vModel, vNote) = await aService.ModelAsync(aCancellationToken);
        return Results.Ok(new { available = vModel is not null, modelName = vModel?.DisplayName, message = vNote });
    }

    /// <summary>REQ-UI-183: keeps the photo on this Mac, makes the character and queues the keep-the-face picture.</summary>
    private static async Task<IResult> StartFromPhotoAsync(
        CharacterFromPhotoRequest aRequest,
        ClaimsPrincipal aUser,
        CharacterPhotoService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aService.StartAsync(aRequest, vUserId, aCancellationToken));
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    /// <summary>BRD-337: adds a character with a finished picture, unchanged, and its voice clip when one is given.</summary>
    private static async Task<IResult> AddAsIsAsync(
        CharacterAsIsRequest aRequest,
        ClaimsPrincipal aUser,
        CharacterPhotoService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aService.AddAsIsAsync(aRequest, vUserId, aCancellationToken));
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    /// <summary>REQ-UI-184: keeps a 2 to 15 second clip from the Mac as the character's voice sample.</summary>
    private static async Task<IResult> SaveVoiceSampleAsync(
        Guid aCharacterId,
        CharacterVoiceSampleRequest aRequest,
        ClaimsPrincipal aUser,
        CharacterPhotoService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aService.SaveVoiceSampleAsync(aCharacterId, aRequest.FileName, Convert.FromBase64String(aRequest.Base64Content ?? string.Empty), vUserId, aCancellationToken));
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }
        catch (Exception vException) when (vException is ArgumentException or FormatException)
        {
            return Results.BadRequest(new { error = vException is FormatException ? "The voice clip could not be read. Pick it again." : vException.Message });
        }
    }

    /// <summary>Runs a consent action for the signed-in user: 404 for another's character, 409 when the recording or photo changed, 400 otherwise.</summary>
    private static async Task<IResult> ConsentAsync<TState>(ClaimsPrincipal aUser, Func<string, Task<TState>> aAction)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aAction(vUserId));
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }
        catch (InvalidOperationException vChanged)
        {
            return Results.Conflict(new { error = vChanged.Message });
        }
        catch (ArgumentException vWrong)
        {
            return Results.BadRequest(new { error = vWrong.Message });
        }
    }

    /// <summary>REQ-UI-184: the Local voice speaks a sample for the character and it is kept as the voice sample.</summary>
    private static async Task<IResult> SpeakVoiceSampleAsync(
        Guid aCharacterId,
        ClaimsPrincipal aUser,
        CharacterPhotoService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            return Results.Ok(await aService.SpeakVoiceSampleAsync(aCharacterId, vUserId, aCancellationToken));
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    /// <summary>FN-036: lists the caller's characters.</summary>
    private static async Task<IResult> ListCharactersAsync(
        ClaimsPrincipal aUser,
        ICharacterService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        return Results.Ok(await aService.ListAsync(vUserId, aCancellationToken));
    }

    /// <summary>FN-036: gets one character (owner-filtered).</summary>
    private static async Task<IResult> GetCharacterAsync(
        Guid aCharacterId,
        ClaimsPrincipal aUser,
        ICharacterService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vResponse = await aService.GetAsync(aCharacterId, vUserId, aCancellationToken);
        return vResponse is null ? Results.NotFound() : Results.Ok(vResponse);
    }

    /// <summary>FN-036: updates a character, preserving the locked identity.</summary>
    private static async Task<IResult> UpdateCharacterAsync(
        Guid aCharacterId,
        CharacterUpsertRequest aRequest,
        ClaimsPrincipal aUser,
        ICharacterService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            var vResponse = await aService.UpdateAsync(aCharacterId, aRequest, vUserId, aCancellationToken);
            return vResponse is null ? Results.NotFound() : Results.Ok(vResponse);
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    /// <summary>FN-036: deletes a character (owner-filtered).</summary>
    private static async Task<IResult> DeleteCharacterAsync(
        Guid aCharacterId,
        ClaimsPrincipal aUser,
        TrStudio.Engine.Domain.Library.LibraryDeletionService aDeletion,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        // REQ-FN-136: the character, its Bible notes and its reference files; its picture stays in the Gallery.
        var vDeleted = await aDeletion.DeleteCharacterAsync(aCharacterId, vUserId, aCancellationToken);
        return vDeleted ? Results.NoContent() : Results.NotFound();
    }

    /// <summary>RAG-004: adds a persona-notes entry to a character's bible.</summary>
    private static async Task<IResult> AddBibleEntryAsync(
        Guid aCharacterId,
        CharacterBibleEntryRequest aRequest,
        ClaimsPrincipal aUser,
        ICharacterBibleService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            var vResponse = await aService.AddEntryAsync(aCharacterId, aRequest, vUserId, aCancellationToken);
            return vResponse is null ? Results.NotFound() : Results.Ok(vResponse);
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    /// <summary>RAG-004: lists a character's persisted bible entries.</summary>
    private static async Task<IResult> ListBibleEntriesAsync(
        Guid aCharacterId,
        ClaimsPrincipal aUser,
        ICharacterBibleService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vResponse = await aService.ListEntriesAsync(aCharacterId, vUserId, aCancellationToken);
        return vResponse is null ? Results.NotFound() : Results.Ok(vResponse);
    }

    /// <summary>RAG-004: retrieves the persona notes most relevant to a script-assist query (degrades to keyword).</summary>
    private static async Task<IResult> RetrieveBibleAsync(
        Guid aCharacterId,
        ClaimsPrincipal aUser,
        ICharacterBibleService aService,
        CancellationToken aCancellationToken,
        string? aQuery = null,
        int aTopK = 5)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vResponse = await aService.RetrieveAsync(aCharacterId, aQuery ?? string.Empty, vUserId, aTopK, aCancellationToken);
        return vResponse is null ? Results.NotFound() : Results.Ok(vResponse);
    }

    /// <summary>REQ-FN-126: changes a bible note (owner-filtered).</summary>
    private static async Task<IResult> UpdateBibleEntryAsync(
        Guid aEntryId,
        CharacterBibleEntryRequest aRequest,
        ClaimsPrincipal aUser,
        ICharacterBibleService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        try
        {
            var vResponse = await aService.UpdateEntryAsync(aEntryId, aRequest, vUserId, aCancellationToken);
            return vResponse is null ? Results.NotFound() : Results.Ok(vResponse);
        }
        catch (ArgumentException vException)
        {
            return Results.BadRequest(new { error = vException.Message });
        }
    }

    /// <summary>RAG-004: deletes a bible entry (owner-filtered).</summary>
    private static async Task<IResult> DeleteBibleEntryAsync(
        Guid aEntryId,
        ClaimsPrincipal aUser,
        ICharacterBibleService aService,
        CancellationToken aCancellationToken)
    {
        var vUserId = ResolveUserId(aUser);
        if (vUserId is null)
        {
            return Results.Unauthorized();
        }

        var vDeleted = await aService.DeleteEntryAsync(aEntryId, vUserId, aCancellationToken);
        return vDeleted ? Results.NoContent() : Results.NotFound();
    }

    private static string? ResolveUserId(ClaimsPrincipal aUser)
        => aUser.FindFirst(ClaimTypes.NameIdentifier)?.Value
           ?? aUser.FindFirst("sub")?.Value;
}

/// <summary>Which picture model to use; empty for the first connected one.</summary>
public sealed class CharacterPictureRequest
{
    /// <summary>The registry id of the model.</summary>
    public string? ModelId { get; set; }
}

/// <summary>The card "This photo is a real person", saved for the photo it showed.</summary>
/// <param name="PhotoHash">The hash of the photo the card showed.</param>
/// <param name="Adult">Adult was chosen.</param>
/// <param name="Agreed">The person's agreement was ticked.</param>
public sealed record CharacterPhotoConsentRequest(string? PhotoHash, bool Adult, bool Agreed);

/// <summary>The finished picture job whose picture is kept.</summary>
public sealed class CharacterPictureKeepRequest
{
    /// <summary>The job.</summary>
    public Guid JobId { get; set; }
}

/// <summary>A voice clip from the Mac for a character's voice sample.</summary>
public sealed class CharacterVoiceSampleRequest
{
    /// <summary>The clip's file name (WAV or MP3).</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>The clip's bytes, base64.</summary>
    public string? Base64Content { get; set; }
}
