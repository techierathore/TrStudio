using TrStudio.Models.Contracts;

namespace TrStudio.Models.Services;

/// <summary>
/// The app's own voice (BRD-374, BRD-380): speaks and listens on this Mac, starts on the first use and ends with the app. A stream ends
/// with exactly one last event. When the caller's own token is cancelled the stream throws <see cref="OperationCanceledException"/> instead.
/// Existing consent calls stay: a withdrawal is IVoiceConsentService.RecordConsentAsync with ConsentGranted false.
/// </summary>
public interface IStudioVoiceService
{
    /// <summary>Says how the voice stands. It starts nothing.</summary>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>The status.</returns>
    Task<StudioVoiceStatus> GetStatusAsync(CancellationToken aCancellationToken = default);

    /// <summary>Starts the voice, or joins a start that is on its way.</summary>
    /// <param name="aCancellationToken">Stops waiting.</param>
    /// <returns>Ready or Failed.</returns>
    Task<StudioVoiceStatus> StartAsync(CancellationToken aCancellationToken = default);

    /// <summary>Ends the voice and everything it started, and nothing else.</summary>
    /// <param name="aCancellationToken">Stops waiting.</param>
    /// <returns>Stopped.</returns>
    Task<StudioVoiceStatus> StopAsync(CancellationToken aCancellationToken = default);

    /// <summary>Turns speech into text while it is spoken.</summary>
    /// <param name="aRequest">The session, language and version.</param>
    /// <param name="aAudio">The microphone's sound, in pieces; its end means the user stopped talking.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Ends listening at once.</param>
    /// <returns>Starting, Listening, then Partial and Final, then one that ends it.</returns>
    IAsyncEnumerable<StudioListenEvent> ListenAsync(StudioListenRequest aRequest, IAsyncEnumerable<ReadOnlyMemory<byte>> aAudio, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Speaks text. The voice's consent is checked before the first sound.</summary>
    /// <param name="aRequest">The words and the voice.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Ends speaking at once.</param>
    /// <returns>Starting, then Audio, then one that ends it.</returns>
    IAsyncEnumerable<StudioSpeakEvent> SpeakAsync(StudioSpeakRequest aRequest, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Interrupts all speaking and listening of a session; each stream ends with Interrupted.</summary>
    /// <param name="aSessionId">The session.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Cancels the call.</param>
    /// <returns>Whether anything was interrupted.</returns>
    Task<bool> InterruptAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default);
}
