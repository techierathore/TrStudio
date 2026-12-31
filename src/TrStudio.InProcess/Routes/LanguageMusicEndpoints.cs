using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.InProcess.Hosting;
using TrStudio.Models;

namespace TrStudio.InProcess.Routes;

/// <summary>What a Hardware and Setup save of one language's voice sends.</summary>
public sealed class LanguageVoiceRequest
{
    /// <summary>The language's name, e.g. Bhojpuri.</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>The speech model's address, or empty for the Local voice.</summary>
    public string? Address { get; set; }
}

/// <summary>
/// The voice-per-language table (REQ-UI-189) and the music model's state (REQ-UI-188) on Hardware and Setup. Admin-scoped like the rest of setup.
/// </summary>
public static class LanguageMusicEndpoints
{
    /// <summary>Maps the routes.</summary>
    /// <param name="aApp">The application.</param>
    /// <returns>The same application.</returns>
    public static WebApplication MapLanguageMusicEndpoints(this WebApplication aApp)
    {
        var vSetup = aApp.MapGroup(ApiRoutes.Setup).RequireAuthorization(SpineModule.AdminOnlyPolicy).WithTags("AdminSetup");
        vSetup.MapGet("language-voices", ListAsync).WithName("ListLanguageVoices");
        vSetup.MapPost("language-voices", SaveAsync).WithName("SaveLanguageVoice");
        vSetup.MapGet("music", MusicAsync).WithName("GetMusicModel");
        return aApp;
    }

    private static async Task<IResult> ListAsync(LanguageVoiceSettings aSettings, CancellationToken aCancellationToken)
        => Results.Ok(await aSettings.ListAsync(null, aCancellationToken));

    private static async Task<IResult> SaveAsync(LanguageVoiceRequest aRequest, LanguageVoiceSettings aSettings, CancellationToken aCancellationToken)
    {
        if (string.IsNullOrWhiteSpace(aRequest?.Language))
        {
            return Results.BadRequest(new { message = "Name the language." });
        }

        try
        {
            await aSettings.SaveAsync(aRequest.Language, aRequest.Address, aCancellationToken);
        }
        catch (LocalVoiceException vException)
        {
            return Results.BadRequest(new { message = vException.Message });
        }

        return Results.Ok(await aSettings.ListAsync(null, aCancellationToken));
    }

    private static async Task<IResult> MusicAsync(IServiceProvider aServices, CancellationToken aCancellationToken)
        => Results.Ok(aServices.GetService<EpisodeMusicMaker>() is { } vMaker
            ? await vMaker.ProbeAsync(aCancellationToken)
            : new MusicModelState(false, string.Empty, "Music is not available in this build."));
}
