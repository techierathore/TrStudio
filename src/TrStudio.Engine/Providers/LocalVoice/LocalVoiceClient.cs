using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Data;

namespace TrStudio.Engine.Providers.LocalVoice;

/// <summary>Answer of the server's health check.</summary>
public class LocalVoiceHealth
{
    /// <summary>True when the server answered.</summary>
    public bool Reachable { get; init; }

    /// <summary>True when the server answered and its model is loaded, so lines can be spoken.</summary>
    public bool Ready { get; init; }

    /// <summary>Name of the speech model the server runs (empty when unreachable).</summary>
    public string Model { get; init; } = string.Empty;

    /// <summary>True when the server can also speak a line in the voice of a kept sample (BRD-338).</summary>
    public bool CopiesSamples { get; init; }

    /// <summary>True when it is the app's own voice, which starts by itself (BRD-380).</summary>
    public bool IsOwn { get; init; }

    /// <summary>A plain sentence for the Operator.</summary>
    public string Message { get; init; } = string.Empty;
}

/// <summary>One spoken line: the WAV bytes and the server's timings.</summary>
public class LocalVoiceSpeech
{
    /// <summary>The audio as a WAV file.</summary>
    public byte[] Wav { get; init; } = [];

    /// <summary>Length of the audio, in seconds.</summary>
    public double AudioSeconds { get; init; }

    /// <summary>Time the server needed to make it, in seconds.</summary>
    public double GenerationSeconds { get; init; }

    /// <summary>The voice key the server used (cleaned to lower case).</summary>
    public string VoiceKey { get; init; } = string.Empty;

    /// <summary>Name of the model's speaker behind that key.</summary>
    public string Speaker { get; init; } = string.Empty;

    /// <summary>Seed used for this line.</summary>
    public long Seed { get; init; }
}

/// <summary>The local voice server could not speak the line; the message says why in plain words.</summary>
public class LocalVoiceException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="aMessage">Plain message.</param>
    /// <param name="aInner">Cause, when there is one.</param>
    public LocalVoiceException(string aMessage, Exception? aInner = null) : base(aMessage, aInner)
    {
    }
}

/// <summary>
/// The voice of films, episodes and characters. One voice per character: the same voice key always gives the same voice.
/// It is the app's own voice (BRD-380), which starts on the first line and ends with the app. A server is used only when one was chosen: the
/// TrStudio helper of the chosen server, or an address the Operator saved (<see cref="LoadSavedAsync"/>). A chosen server on another machine is
/// never replaced. An address on this Mac is used while a Local voice answers there and is the app's own voice's otherwise; whatever program is
/// there is only asked how it stands, never started or stopped.
/// </summary>
public class LocalVoiceClient
{
    /// <summary>Name of the HTTP client.</summary>
    public const string HttpClientName = "LocalVoice";

    /// <summary>How long a health check waits.</summary>
    public static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(5);

    private readonly IHttpClientFactory objHttpClientFactory;
    private readonly LocalVoiceOptions objOptions;
    private readonly IAppSettingStore? objSettings;
    private readonly LocalVoiceEngine? objOwn;

    /// <summary>Creates the client.</summary>
    /// <param name="aHttpClientFactory">Factory of HTTP clients.</param>
    /// <param name="aOptions">The shared options.</param>
    /// <param name="aSettings">The app's key/value settings (null: the address is not kept).</param>
    /// <param name="aSpeech">The speech check started with the voice (null: none is wired in).</param>
    /// <param name="aOwn">The app's own voice (null: a build without it).</param>
    public LocalVoiceClient(IHttpClientFactory aHttpClientFactory, LocalVoiceOptions aOptions, IAppSettingStore? aSettings = null, SpeechCheckClient? aSpeech = null, LocalVoiceEngine? aOwn = null)
    {
        objOwn = aOwn;
        objHttpClientFactory = aHttpClientFactory;
        objOptions = aOptions;
        objSettings = aSettings;
        Speech = aSpeech;
    }

    /// <summary>The speech check that runs beside this voice (BRD-297); its address is kept with the voice's settings.</summary>
    public SpeechCheckClient? Speech { get; }

    /// <summary>The words when no address is saved for the Local voice (BRD-320: no address is written in the code).</summary>
    public const string NoAddressMessage = "No Local voice address is saved. Type the address on Hardware & Setup, or pick a server that has a TrStudio helper.";

    /// <summary>The address in use: the chosen server's helper (REQ-FN-167) when the call is inside a server's scope, else the saved address (may be empty).</summary>
    public string BaseUrl => ComfyServerScope.Current is { HasHelper: true } vServer ? vServer.HelperAddress : objOptions.BaseUrl;

    private static ComfyServerContext? Helper => ComfyServerScope.Current is { HasHelper: true } vServer ? vServer : null;

    /// <summary>Whether the app's own voice does it: no helper and no server on another machine is chosen, and no Local voice answers at an address on this Mac.</summary>
    private async Task<bool> OwnAsync(CancellationToken aCancellationToken)
        => objOwn is not null && Helper is null && (BaseUrl.Length == 0
            || (Uri.TryCreate(BaseUrl, UriKind.Absolute, out var vAddress) && vAddress.IsLoopback && await ThereAsync(aCancellationToken).ConfigureAwait(false) is not { IsVoice: true }));

    private HttpRequestMessage Build(HttpMethod aMethod, string aPath, HttpContent? aContent = null)
    {
        var vRequest = new HttpRequestMessage(aMethod, Url(aPath)) { Content = aContent };
        if (Helper is { } vHelper)
        {
            vRequest.Headers.TryAddWithoutValidation(HelperClient.KeyHeader, vHelper.HelperKey);
        }

        return vRequest;
    }

    /// <summary>Loads the kept address (if any) into the shared options.</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task LoadSavedAsync(CancellationToken aCancellationToken = default)
    {
        if (objSettings is null)
        {
            return;
        }

        var vSaved = await objSettings.GetAsync(AppSettingStore.LocalVoiceBaseUrlKey, aCancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(vSaved))
        {
            objOptions.BaseUrl = vSaved.Trim();
        }
    }

    /// <summary>Uses this address from now on and keeps it in the app settings.</summary>
    /// <param name="aAddress">The address, as typed on Hardware &amp; Setup.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task SaveBaseUrlAsync(string aAddress, CancellationToken aCancellationToken = default)
    {
        var vAddress = (aAddress ?? string.Empty).Trim();
        if (!Uri.TryCreate(vAddress, UriKind.Absolute, out var vUri) || (vUri.Scheme != Uri.UriSchemeHttp && vUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new LocalVoiceException("The address must start with http:// and name the machine and port the Local voice answers on.");
        }

        objOptions.BaseUrl = vAddress;
        if (objSettings is not null)
        {
            await objSettings.SetAsync(AppSettingStore.LocalVoiceBaseUrlKey, vAddress, aCancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Says whether lines can be spoken. It starts nothing and never throws for a server that is down.</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The health answer.</returns>
    public virtual async Task<LocalVoiceHealth> CheckAsync(CancellationToken aCancellationToken = default)
    {
        if (await OwnAsync(aCancellationToken).ConfigureAwait(false))
        {
            var vSpeak = await objOwn!.MissingAsync(VoiceRoles.Speak, aCancellationToken).ConfigureAwait(false);
            var vCopy = await objOwn.MissingAsync(VoiceRoles.Copy, aCancellationToken).ConfigureAwait(false);
            return new LocalVoiceHealth
            {
                IsOwn = true, Reachable = vSpeak is null || vCopy is null, Ready = vSpeak is null, CopiesSamples = vCopy is null, Model = vSpeak is null ? LibraryVoiceModelSource.SpeakEngine : string.Empty,
                Message = vSpeak?.Message ?? "TrStudio's Local voice is ready. It starts by itself.",
            };
        }

        return BaseUrl.Length == 0 ? new LocalVoiceHealth { Message = NoAddressMessage } : (await ThereAsync(aCancellationToken).ConfigureAwait(false)).Health;
    }

    /// <summary>What answers at the address (<c>GET /health</c>), and whether it is a Local voice at all.</summary>
    private async Task<(LocalVoiceHealth Health, bool IsVoice)> ThereAsync(CancellationToken aCancellationToken)
    {
        try
        {
            var vHttp = objHttpClientFactory.CreateClient(HttpClientName);
            using var vTimeout = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
            vTimeout.CancelAfter(CheckTimeout);
            using var vProbe = Build(HttpMethod.Get, "/health");
            using var vResponse = await vHttp.SendAsync(vProbe, vTimeout.Token).ConfigureAwait(false);
            if (!vResponse.IsSuccessStatusCode)
            {
                return (new LocalVoiceHealth { Reachable = true, Message = $"The voice server answered {(int)vResponse.StatusCode}." }, false);
            }

            using var vDoc = JsonDocument.Parse(await vResponse.Content.ReadAsStringAsync(vTimeout.Token).ConfigureAwait(false));
            var vRoot = vDoc.RootElement;
            var vReady = vRoot.TryGetProperty("ready", out var vR) && vR.ValueKind == JsonValueKind.True;
            var vModel = vRoot.TryGetProperty("model", out var vM) ? vM.GetString() ?? string.Empty : string.Empty;
            var vError = vRoot.TryGetProperty("error", out var vE) && vE.ValueKind == JsonValueKind.String ? vE.GetString() : null;
            var vMessage = vReady ? "The local voice server is ready." : vError is null ? "The local voice server is up and still loading its model." : "The local voice server could not load its model: " + vError;
            return (new LocalVoiceHealth { Reachable = true, Ready = vReady, Model = vModel, Message = vMessage, CopiesSamples = vRoot.TryGetProperty("copiesSamples", out var vCopies) && vCopies.ValueKind == JsonValueKind.True },
                vR.ValueKind is JsonValueKind.True or JsonValueKind.False && vModel.Contains("parler", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception vEx) when (vEx is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            aCancellationToken.ThrowIfCancellationRequested();
            return (new LocalVoiceHealth { Message = $"No local voice server answers at {BaseUrl}. Start it on that machine, or check the address." }, false);
        }
    }

    /// <summary>Speaks a line with the app's own voice, as one piece.</summary>
    private async Task<LocalVoiceSpeech> SpeakOwnAsync(string aText, string aLanguage, string aVoiceKey, byte[]? aSample, long? aSeed, CancellationToken aCancellationToken, Func<CancellationToken, Task<string?>>? aRefuses = null)
    {
        using var vTimeout = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
        vTimeout.CancelAfter(objOptions.TurnWait + TimeSpan.FromMinutes(objOptions.SpeakTimeoutMinutes));
        var vWatch = Stopwatch.StartNew();
        using var vSound = new MemoryStream();
        var vRate = 24000;
        try
        {
            var vJob = new VoiceJob(aSample is null ? VoiceRoles.Speak : VoiceRoles.Copy, null, string.Empty, "Speaking a line", () => new JsonObject
            {
                ["op"] = "speak", ["text"] = aText, ["language"] = aLanguage, ["voice"] = aVoiceKey, ["seed"] = aSeed, ["whole"] = true,
            }) 
            {
                Data = aSample ?? [], Begun = vWatch.Restart,
                DataInTurn = aSample is null || aRefuses is null ? null : async aNow => await aRefuses(aNow).ConfigureAwait(false) is { } vNo ? throw new LocalVoiceException(vNo) : aSample,
            };
            await foreach (var vReply in objOwn!.RunAsync(vJob, vTimeout.Token).ConfigureAwait(false))
            {
                if (vReply.Kind == "audio")
                {
                    vRate = (int)(vReply.Number("rate") ?? vRate);
                    vSound.Write(vReply.Data);
                }
            }
        }
        catch (OperationCanceledException) when (!aCancellationToken.IsCancellationRequested)
        {
            throw new LocalVoiceException(vTimeout.IsCancellationRequested ? "The Local voice took too long for this line." : "The Local voice was stopped.");
        }

        return vSound.Length == 0 ? throw new LocalVoiceException("The Local voice made no sound for this line.") : new LocalVoiceSpeech
        {
            Wav = VoiceWave.Of(vSound.GetBuffer().AsSpan(0, (int)vSound.Length), vRate), AudioSeconds = vSound.Length / 2d / vRate, GenerationSeconds = vWatch.Elapsed.TotalSeconds,
            VoiceKey = aVoiceKey.Trim().ToLowerInvariant(), Seed = aSeed ?? 0,
        };
    }

    /// <summary>Speaks one line. The voice speaks one line at a time; this call waits its turn.</summary>
    /// <param name="aText">The line to speak.</param>
    /// <param name="aLanguage">Language code (e.g. <c>hi</c>); the server detects it from the text, so it is advisory.</param>
    /// <param name="aVoiceKey">Stable key of the character's voice (e.g. <c>meera</c>, or a short description such as "a 62-year-old Indian man").</param>
    /// <param name="aSeed">Seed for this line; null keeps the voice's own seed (the same voice every time).</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The WAV and timings.</returns>
    /// <exception cref="LocalVoiceException">The server is down, busy loading, or refused the line.</exception>
    public virtual async Task<LocalVoiceSpeech> SpeakAsync(string aText, string aLanguage, string aVoiceKey, long? aSeed = null, CancellationToken aCancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(aText) || string.IsNullOrWhiteSpace(aVoiceKey))
        {
            throw new LocalVoiceException("A line and a voice key are both needed to speak.");
        }

        return await OwnAsync(aCancellationToken).ConfigureAwait(false)
            ? await SpeakOwnAsync(aText, aLanguage, aVoiceKey, null, aSeed, aCancellationToken).ConfigureAwait(false)
            : await SendSpeakAsync(new { text = aText, language = aLanguage, voice = aVoiceKey, seed = aSeed }, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>Speaks one line in the voice of a kept sample (BRD-338, REQ-UI-184).</summary>
    /// <param name="aText">The line to speak.</param>
    /// <param name="aLanguage">Language code (e.g. <c>hi</c>).</param>
    /// <param name="aSample">The kept sample (a WAV or MP3 file's bytes, 2 to 15 seconds).</param>
    /// <param name="aSeed">Seed for this line; another seed speaks it a little differently.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The WAV and timings.</returns>
    /// <param name="aRefuses">Asked once more when the line has its turn, right before the sample is given: a plain line refuses it, null lets it go.</param>
    /// <exception cref="LocalVoiceException">The server or its sample-copying program is down, or refused the line.</exception>
    public virtual async Task<LocalVoiceSpeech> SpeakLikeAsync(string aText, string aLanguage, byte[] aSample, long aSeed, CancellationToken aCancellationToken = default, Func<CancellationToken, Task<string?>>? aRefuses = null)
    {
        if (string.IsNullOrWhiteSpace(aText) || aSample.Length == 0)
        {
            throw new LocalVoiceException("A line and a voice sample are both needed to speak.");
        }

        if (await OwnAsync(aCancellationToken).ConfigureAwait(false))
        {
            return await SpeakOwnAsync(aText, aLanguage, string.Empty, aSample, aSeed, aCancellationToken, aRefuses).ConfigureAwait(false);
        }

        return aRefuses is not null && await aRefuses(aCancellationToken).ConfigureAwait(false) is { } vNo ? throw new LocalVoiceException(vNo)
            : await SendSpeakAsync(new { text = aText, language = aLanguage, sampleBase64 = Convert.ToBase64String(aSample), seed = aSeed }, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>Asks the sample-copying program to let go of its memory, so the video program has it (best effort).</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    public virtual async Task FreeAsync(CancellationToken aCancellationToken = default)
    {
        if (objOwn is not null)
        {
            await objOwn.FreeAsync(VoiceRoles.Copy).WaitAsync(aCancellationToken).ConfigureAwait(false);
            if (await OwnAsync(aCancellationToken).ConfigureAwait(false))
            {
                return;
            }
        }

        if (BaseUrl.Length == 0)
        {
            return;
        }

        try
        {
            using var vTimeout = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
            vTimeout.CancelAfter(TimeSpan.FromSeconds(60));
            using var vBody = new StringContent("{\"free\": true}", System.Text.Encoding.UTF8, "application/json");
            using var vRequest = Build(HttpMethod.Post, "/speak", vBody);
            using var vResponse = await objHttpClientFactory.CreateClient(HttpClientName).SendAsync(vRequest, vTimeout.Token).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException)
        {
            aCancellationToken.ThrowIfCancellationRequested();
        }
    }

    private async Task<LocalVoiceSpeech> SendSpeakAsync(object aBody, CancellationToken aCancellationToken)
    {
        if (BaseUrl.Length == 0)
        {
            throw new LocalVoiceException(NoAddressMessage);
        }

        try
        {
            var vHttp = objHttpClientFactory.CreateClient(HttpClientName);
            using var vTimeout = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
            vTimeout.CancelAfter(TimeSpan.FromMinutes(objOptions.SpeakTimeoutMinutes));
            // A sized body: PostAsJsonAsync streams the JSON in chunks with no Content-Length, and the voice server (Python's
            // http.server) refused every line with "body missing or too large" on the first real episode (2 Dec 2026).
            using var vBody = new StringContent(JsonSerializer.Serialize(aBody), System.Text.Encoding.UTF8, "application/json");
            using var vSpeak = Build(HttpMethod.Post, "/speak", vBody);
            using var vResponse = await vHttp.SendAsync(vSpeak, vTimeout.Token).ConfigureAwait(false);
            if (!vResponse.IsSuccessStatusCode)
            {
                var vAnswer = await vResponse.Content.ReadAsStringAsync(vTimeout.Token).ConfigureAwait(false);
                throw new LocalVoiceException($"The local voice server refused the line ({(int)vResponse.StatusCode}): {Truncate(vAnswer)}");
            }

            return new LocalVoiceSpeech
            {
                Wav = await vResponse.Content.ReadAsByteArrayAsync(vTimeout.Token).ConfigureAwait(false),
                AudioSeconds = Number(vResponse, "X-Audio-Seconds"),
                GenerationSeconds = Number(vResponse, "X-Generation-Seconds"),
                VoiceKey = Header(vResponse, "X-Voice-Key"),
                Speaker = Header(vResponse, "X-Voice-Speaker"),
                Seed = (long)Number(vResponse, "X-Seed"),
            };
        }
        catch (Exception vEx) when (vEx is HttpRequestException or TaskCanceledException)
        {
            if (aCancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new LocalVoiceException($"No local voice server answered at {BaseUrl}. Start it on that machine, or check the address.", vEx);
        }
    }

    // Through a helper the voice sits behind /voice (README: /voice/speak, /voice/health); on its own it answers at /speak and /health.
    private Uri Url(string aPath) => new(BaseUrl.TrimEnd('/') + (Helper is not null ? "/voice" : string.Empty) + aPath);

    private static string Truncate(string aText) => aText.Length <= 300 ? aText : aText[..300];

    private static string Header(HttpResponseMessage aResponse, string aName) =>
        aResponse.Headers.TryGetValues(aName, out var vValues) ? vValues.FirstOrDefault() ?? string.Empty : string.Empty;

    private static double Number(HttpResponseMessage aResponse, string aName) =>
        double.TryParse(Header(aResponse, aName), NumberStyles.Float, CultureInfo.InvariantCulture, out var vNumber) ? vNumber : 0;
}
