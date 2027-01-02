using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Providers.LocalVoice;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>The programs on the chosen local computer that Films uses: the voice, the speech check, the video program and the tune.</summary>
public interface ICartoonStudio
{
    /// <summary>The addresses a film's words and pictures go to at this moment, for the server of the call; the app's own programs have none.</summary>
    IReadOnlyList<string> Addresses => [];

    /// <summary>Whether everything needed answers.</summary>
    /// <param name="aSpeaks">Whether anyone speaks in the story.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>One plain line about what is missing, or null.</returns>
    Task<string?> ProblemAsync(bool aSpeaks, CancellationToken aCancellationToken);

    Task<string?> CheckAsync(bool aSpeaks, bool aCopies, CancellationToken aStop) => ProblemAsync(aSpeaks, aStop);

    /// <summary>The same check; with <paramref name="aMoving"/> false no video program is asked for on this computer (BRD-356).</summary>
    Task<string?> CheckAsync(bool aSpeaks, bool aCopies, bool aMoving, CancellationToken aStop) => CheckAsync(aSpeaks, aCopies, aStop);

    /// <summary>Draws only the shot's first picture, as a PNG.</summary>
    Task<byte[]> FirstPictureAsync(ClipRequest aRequest, CancellationToken aStop)
        => throw new InvalidOperationException("This studio cannot draw a first picture.");

    Task<byte[]> SpeakAsAsync(string aWords, string aLanguage, string aVoice, long aSeed, CancellationToken aStop)
        => throw new InvalidOperationException("This studio has no local voice presets.");

    /// <summary>Speaks a line in the voice of a sample.</summary>
    /// <remarks>aRefuses is asked once more when the line has its turn: a plain line refuses it, null lets it go.</remarks>
    Task<byte[]> SpeakAsync(string aWords, string aLanguage, byte[] aSample, long aSeed, CancellationToken aCancellationToken, Func<CancellationToken, Task<string?>>? aRefuses = null);

    /// <summary>Hears a sound or a clip.</summary>
    Task<CartoonHeard> HearAsync(byte[] aSound, string aWords, string aLanguage, CancellationToken aCancellationToken);

    /// <summary>Frees the memory the voice holds, before a shot is made (best effort).</summary>
    Task FreeMemoryAsync(CancellationToken aCancellationToken);

    /// <summary>Makes one clip.</summary>
    Task<ClipResult> MakeClipAsync(ClipRequest aRequest, CancellationToken aCancellationToken);

    /// <summary>Makes the tune, or says why not.</summary>
    Task<(byte[]? Tune, string? Problem)> MakeTuneAsync(double aSeconds, long aSeed, CancellationToken aCancellationToken);
}

/// <summary>The real programs, reached the way Episodes reaches them (each on this Mac, or through the chosen server's helper).</summary>
public sealed class LocalCartoonStudio : ICartoonStudio
{
    private readonly LocalVoiceClient objVoice;
    private readonly SpeechCheckClient objSpeech;
    private readonly FilmClips objVideo;
    private readonly EpisodeMusicMaker objMusic;

    /// <summary>Initialises the studio.</summary>
    public LocalCartoonStudio(LocalVoiceClient aVoice, SpeechCheckClient aSpeech, FilmClips aVideo, EpisodeMusicMaker aMusic)
    {
        objVoice = aVoice;
        objSpeech = aSpeech;
        objVideo = aVideo;
        objMusic = aMusic;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Addresses => [.. new[] { objVideo.Address, objVoice.BaseUrl, objSpeech.BaseUrl }.Where(aAddress => aAddress.Length > 0)];

    /// <inheritdoc />
    public Task<string?> ProblemAsync(bool aSpeaks, CancellationToken aCancellationToken) => CheckAsync(aSpeaks, true, aCancellationToken);

    public Task<string?> CheckAsync(bool aSpeaks, bool aCopies, CancellationToken aCancellationToken) => CheckAsync(aSpeaks, aCopies, true, aCancellationToken);

    /// <inheritdoc />
    public async Task<string?> CheckAsync(bool aSpeaks, bool aCopies, bool aMoving, CancellationToken aCancellationToken)
    {
        if (await (aMoving ? objVideo.ReadyProblemAsync(aCancellationToken) : objVideo.ReadyProblemAsync(false, aCancellationToken)).ConfigureAwait(false) is { } vVideo)
        {
            return vVideo;
        }

        if (!aSpeaks)
        {
            return null;
        }

        // The addresses saved on Hardware and Setup, read again so a change there counts at once.
        await objVoice.LoadSavedAsync(aCancellationToken).ConfigureAwait(false);
        await objSpeech.LoadSavedAsync(aCancellationToken).ConfigureAwait(false);
        var vVoice = await objVoice.CheckAsync(aCancellationToken).ConfigureAwait(false);
        if (!vVoice.Reachable)
        {
            return vVoice.IsOwn || objVoice.BaseUrl.Length == 0 ? vVoice.Message : $"The Local voice does not answer at {objVoice.BaseUrl}, the address on Hardware and Setup. Choose This Mac under Made on to use TrStudio's own voice.";
        }

        if (aCopies && !vVoice.CopiesSamples)
        {
            return vVoice.IsOwn ? "TrStudio's own voice can speak, but the voice that copies a recording is not on this Mac, so the characters' voices cannot be used. Get Chatterbox in Model Library."
                : "The Local voice answers, but its sample-copying program does not, so the characters' voices cannot be used. Choose This Mac under Made on to use TrStudio's own voice.";
        }

        var vSpeech = await objSpeech.CheckAsync(aCancellationToken).ConfigureAwait(false);
        return vSpeech.Ready ? null
            : vSpeech.IsOwn || vSpeech.Reachable || objSpeech.BaseUrl.Length == 0 ? vSpeech.Message
            : $"The speech check does not answer at {objSpeech.BaseUrl}, the address on Hardware and Setup. Choose This Mac under Made on to use TrStudio's own.";
    }

    /// <inheritdoc />
    public async Task<byte[]> SpeakAsync(string aWords, string aLanguage, byte[] aSample, long aSeed, CancellationToken aCancellationToken, Func<CancellationToken, Task<string?>>? aRefuses = null)
        => (await objVoice.SpeakLikeAsync(aWords, aLanguage, aSample, aSeed, aCancellationToken, aRefuses).ConfigureAwait(false)).Wav;

    public async Task<byte[]> SpeakAsAsync(string aWords, string aLanguage, string aVoice, long aSeed, CancellationToken aStop)
        => (await objVoice.SpeakAsync(aWords, aLanguage, aVoice, aSeed, aStop)).Wav;

    /// <inheritdoc />
    public Task<CartoonHeard> HearAsync(byte[] aSound, string aWords, string aLanguage, CancellationToken aCancellationToken)
        => objSpeech.HearAsync(aSound, aWords, aLanguage, aCancellationToken);

    /// <inheritdoc />
    public async Task FreeMemoryAsync(CancellationToken aCancellationToken)
    {
        // ComfyUI makes every shot and lets its own models go when it needs room; emptying it here would load them all again for each shot.
        await objVoice.FreeAsync(aCancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<byte[]> FirstPictureAsync(ClipRequest aRequest, CancellationToken aStop) => objVideo.FirstPictureAsync(aRequest, aStop);

    /// <inheritdoc />
    public Task<ClipResult> MakeClipAsync(ClipRequest aRequest, CancellationToken aCancellationToken) => objVideo.MakeAsync(aRequest, aCancellationToken);

    /// <inheritdoc />
    public async Task<(byte[]? Tune, string? Problem)> MakeTuneAsync(double aSeconds, long aSeed, CancellationToken aCancellationToken)
    {
        // The tune comes from the same ComfyUI as the shots.
        using var vScope = ComfyServerScope.Enter(null);
        return await objMusic.On(objVideo.Comfy()).MakeAsync(aSeconds, aSeed, aCancellationToken).ConfigureAwait(false);
    }
}
