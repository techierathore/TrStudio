using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudioUI.Services;

/// <summary>An answer of the model or generation routes: a value, or the reason there is none.</summary>
/// <param name="Value">The value; null when there is a reason.</param>
/// <param name="Error">The reason; null when there is a value.</param>
/// <param name="IsServed">False when this app does not have the route at all.</param>
public sealed record StudioReply<T>(T? Value, StudioError? Error, bool IsServed = true);

/// <summary>How the screens ask for the models on this Mac and for work with them (BRD-377, BRD-378, BRD-385), and the plain words they show for them.</summary>
public static class StudioModelsClient
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>Reads a route.</summary>
    /// <param name="aClient">The API client.</param>
    /// <param name="aRoute">The route.</param>
    /// <param name="aCancellationToken">Cancelled when the page closes.</param>
    /// <returns>The value or the reason.</returns>
    public static Task<StudioReply<T>> GetAsync<T>(HttpClient aClient, string aRoute, CancellationToken aCancellationToken) =>
        AskAsync<T>(() => aClient.GetAsync(aRoute, aCancellationToken), aCancellationToken);

    /// <summary>Sends to a route.</summary>
    /// <param name="aClient">The API client.</param>
    /// <param name="aRoute">The route.</param>
    /// <param name="aBody">What to send; null for nothing.</param>
    /// <param name="aCancellationToken">Cancelled when the page closes.</param>
    /// <returns>The value or the reason.</returns>
    public static Task<StudioReply<T>> PostAsync<T>(HttpClient aClient, string aRoute, object? aBody, CancellationToken aCancellationToken) =>
        AskAsync<T>(() => aClient.PostAsync(aRoute, aBody is null ? null : JsonContent.Create(aBody, aBody.GetType(), options: Web), aCancellationToken), aCancellationToken);

    /// <summary>Deletes through a route that answers without a body.</summary>
    /// <param name="aClient">The API client.</param>
    /// <param name="aRoute">The route.</param>
    /// <param name="aCancellationToken">Cancelled when the page closes.</param>
    /// <returns>No value, and the reason when it was refused.</returns>
    public static Task<StudioReply<object>> DeleteAsync(HttpClient aClient, string aRoute, CancellationToken aCancellationToken) =>
        AskAsync<object>(() => aClient.DeleteAsync(aRoute, aCancellationToken), aCancellationToken, false);

    private static async Task<StudioReply<T>> AskAsync<T>(Func<Task<HttpResponseMessage>> aSend, CancellationToken aCancellationToken, bool aHasBody = true)
    {
        try
        {
            using var vAnswer = await aSend();
            var vText = await vAnswer.Content.ReadAsStringAsync(aCancellationToken);
            if (vAnswer.IsSuccessStatusCode)
            {
                return !aHasBody ? new StudioReply<T>(default, null)
                    : JsonSerializer.Deserialize<T>(vText, Web) is { } vValue ? new StudioReply<T>(vValue, null) : new StudioReply<T>(default, new StudioError(StudioErrorCode.Unknown, "The answer was empty. Try again.", true));
            }

            if (Reason(vText) is { } vReason)
            {
                return new StudioReply<T>(default, vReason);
            }

            return vAnswer.StatusCode switch
            {
                HttpStatusCode.NotFound => new StudioReply<T>(default, new StudioError(StudioErrorCode.NotAvailable, "This part of the app is not connected yet."), false),
                HttpStatusCode.Forbidden => new StudioReply<T>(default, new StudioError(StudioErrorCode.PermissionDenied, "Only the owner or an operator can change models.")),
                HttpStatusCode.Unauthorized => new StudioReply<T>(default, new StudioError(StudioErrorCode.PermissionDenied, "Sign in again.")),
                _ => new StudioReply<T>(default, new StudioError(StudioErrorCode.Unknown, "That did not work just now. Try again.", true)),
            };
        }
        catch (Exception vFailed) when (vFailed is HttpRequestException or JsonException || (vFailed is TaskCanceledException && !aCancellationToken.IsCancellationRequested))
        {
            return new StudioReply<T>(default, new StudioError(StudioErrorCode.Unknown, "That could not be read just now. Try again.", true));
        }
    }

    private static StudioError? Reason(string aText)
    {
        try
        {
            return aText.Length > 0 && JsonSerializer.Deserialize<StudioError>(aText, Web) is { Message.Length: > 0 } vReason ? vReason : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ----- Plain words -----

    /// <summary>A number of bytes as people read it.</summary>
    /// <param name="aBytes">The bytes.</param>
    /// <returns>For example 4.9 GB.</returns>
    public static string Size(long aBytes) => aBytes switch
    {
        >= 100_000_000_000 => $"{Number(Math.Round(aBytes / 1e9))} GB",
        >= 1_000_000_000 => $"{Number(Math.Round(aBytes / 1e9, 1))} GB",
        >= 1_000_000 => $"{Number(Math.Round(aBytes / 1e6))} MB",
        >= 1_000 => $"{Number(Math.Round(aBytes / 1e3))} KB",
        _ => $"{aBytes} bytes",
    };

    /// <summary>A number without the Mac's own language signs, so a control reads it back.</summary>
    /// <param name="aNumber">The number.</param>
    /// <returns>The text.</returns>
    public static string Number(double aNumber) => aNumber.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>The version's name in a list, with its state.</summary>
    /// <param name="aVersion">The version.</param>
    /// <returns>For example SD-Turbo · Whole · verified.</returns>
    public static string Option(StudioModelVersion aVersion) => $"{Name(aVersion)} · {aVersion.Readiness.ToString().ToLowerInvariant()}";

    /// <summary>The model and the exact version, which is not said twice when a file's name ends with it already.</summary>
    /// <param name="aVersion">The version.</param>
    /// <returns>For example MiniMax H3 · Talking.</returns>
    public static string Name(StudioModelVersion aVersion) => aVersion.VersionName.Length == 0 || aVersion.ModelName.EndsWith(aVersion.VersionName, StringComparison.OrdinalIgnoreCase) ? aVersion.ModelName : $"{aVersion.ModelName} · {aVersion.VersionName}";

    /// <summary>Whether every file is here, so it can be tried. A version whose files are not all checked can be tried and says so; the user's own files need their yes first.</summary>
    /// <param name="aVersion">The version.</param>
    /// <returns>True when it can start.</returns>
    public static bool IsReady(StudioModelVersion aVersion) =>
        aVersion.Tasks.Count > 0 && (aVersion.IsAccepted || !aVersion.IsOwnFile) && aVersion.BytesLeft is null or 0 && aVersion.Readiness is StudioModelReadiness.Verified or StudioModelReadiness.Unknown && aVersion.MemoryFit.Fit != StudioFit.TooLarge;

    /// <summary>The page that tries this version, with exactly this version chosen; null when no page does.</summary>
    /// <param name="aVersion">The version.</param>
    /// <returns>The page's address.</returns>
    public static string? TryAddress(StudioModelVersion aVersion)
    {
        var vPage = aVersion.Kind switch
        {
            StudioModelKind.Picture or StudioModelKind.ThreeD => "/image",
            StudioModelKind.Video or StudioModelKind.Music => "/video",
            StudioModelKind.SpeechIn or StudioModelKind.SpeechOut => "/voice",
            StudioModelKind.Text => "/chat",
            _ => null,
        };
        return vPage is null ? null : $"{vPage}?version={Uri.EscapeDataString(aVersion.VersionId)}";
    }

    /// <summary>What a version takes, in one line.</summary>
    /// <param name="aVersion">The version.</param>
    /// <returns>For example "words and up to 4 pictures"; empty when nothing here can run it.</returns>
    public static string Takes(StudioModelVersion aVersion)
    {
        var vParts = new List<string>();
        if (aVersion.Tasks.Any(aTask => aTask.TakesPrompt))
        {
            vParts.Add("words");
        }

        int Most(params StudioReferenceRole[] aRoles) => aVersion.Tasks.Select(aTask => aTask.Inputs.Where(aInput => aRoles.Contains(aInput.Role)).Sum(aInput => aInput.Maximum)).DefaultIfEmpty(0).Max();
        void Add(int aMost, string aOne, string aMany)
        {
            if (aMost > 0)
            {
                vParts.Add(aMost == 1 ? aOne : $"up to {aMost} {aMany}");
            }
        }

        Add(Most(StudioReferenceRole.Reference, StudioReferenceRole.SourcePicture), "a picture", "pictures");
        Add(Most(StudioReferenceRole.FirstFrame), "a first picture", "first pictures");
        Add(Most(StudioReferenceRole.LastFrame), "a last picture", "last pictures");
        Add(Most(StudioReferenceRole.Mask), "a mask", "masks");
        Add(Most(StudioReferenceRole.SourceClip), "a clip", "clips");
        Add(Most(StudioReferenceRole.MotionClip), "a clip whose movement it follows", "clips whose movement it follows");
        Add(Most(StudioReferenceRole.VoiceSample), "a voice sample", "voice samples");
        Add(Most(StudioReferenceRole.Soundtrack), "a recording", "recordings");
        Add(Most(StudioReferenceRole.TrainingPicture), "a picture to learn from", "pictures to learn from");
        return vParts.Count switch { 0 => string.Empty, 1 => vParts[0], _ => $"{string.Join(", ", vParts[..^1])} and {vParts[^1]}" };
    }

    /// <summary>What a first picture does not promise with this version; empty when there is nothing to say.</summary>
    /// <param name="aVersion">The version.</param>
    /// <returns>One sentence with a space before it.</returns>
    public static string FirstPictureNote(StudioModelVersion aVersion) =>
        aVersion.ModelId.StartsWith("ltx", StringComparison.OrdinalIgnoreCase) && aVersion.Tasks.Any(aTask => aTask.Inputs.Any(aInput => aInput.Role == StudioReferenceRole.FirstFrame))
            ? " The clip starts close to your first picture, not exactly the same." : string.Empty;

    /// <summary>What a reference is called beside its file box.</summary>
    /// <param name="aRole">The role.</param>
    /// <returns>The words.</returns>
    public static string RoleLabel(StudioReferenceRole aRole) => aRole switch
    {
        StudioReferenceRole.Reference => "Pictures to work from",
        StudioReferenceRole.SourcePicture => "The picture",
        StudioReferenceRole.Mask => "The mask (white where it may change)",
        StudioReferenceRole.FirstFrame => "The first picture of the clip",
        StudioReferenceRole.LastFrame => "The last picture of the clip",
        StudioReferenceRole.SourceClip => "The clip",
        StudioReferenceRole.MotionClip => "The clip whose movement is followed",
        StudioReferenceRole.VoiceSample => "Voice samples",
        StudioReferenceRole.Soundtrack => "The recording",
        _ => "Pictures to learn from",
    };

    /// <summary>What kind of file a reference is: picture, clip or voice.</summary>
    /// <param name="aRole">The role.</param>
    /// <returns>The upload's word for it.</returns>
    public static string FileKind(StudioReferenceRole aRole) => aRole switch
    {
        StudioReferenceRole.SourceClip or StudioReferenceRole.MotionClip => "clip",
        StudioReferenceRole.VoiceSample or StudioReferenceRole.Soundtrack => "voice",
        _ => "picture",
    };
}
