using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Data;

namespace TrStudio.Engine.Providers.LocalVoice;

/// <summary>Answer of the speech check's health check.</summary>
public class SpeechCheckHealth
{
    /// <summary>True when TrStudio's own speech check was asked, not one at an address.</summary>
    public bool IsOwn { get; init; }

    /// <summary>True when the service answered.</summary>
    public bool Reachable { get; init; }

    /// <summary>True when it answered and its model is loaded, so sound can be checked.</summary>
    public bool Ready { get; init; }

    /// <summary>A plain sentence for the Operator.</summary>
    public string Message { get; init; } = string.Empty;
}

/// <summary>What the speech check heard in a sound, against the words it should say.</summary>
/// <param name="Heard">The words heard.</param>
/// <param name="Match">How much of the line's words were heard, in per cent.</param>
/// <param name="Same">True when the words are the same (85 per cent or more).</param>
/// <param name="Letters">How much of the line's letters were heard, spaces left out, in per cent (0 when the check did not say).</param>
public sealed record SpeechCheckResult(string Heard, int Match, bool Same, int Letters = 0)
{
    /// <summary>
    /// The letter score a line in a language checked through its nearest one must reach (REQ-FN-163, 9 Dec 2026). A Hindi listener
    /// splits Bhojpuri words in other places ("लवट आइल बानी" heard as "लगता एलबानी"), so the word score is too strict there; the two
    /// real Bhojpuri lines scored 72 and 81 on letters, an unrelated sentence 29.
    /// </summary>
    public const int NearestLetterPassMark = 70;

    /// <summary>Whether the line counts as right: the same words, or, for a language checked through its nearest one, enough letters.</summary>
    /// <param name="aNearest">True when the line's language is checked through its nearest one (Bhojpuri as Hindi).</param>
    /// <returns>True when right.</returns>
    public bool Passes(bool aNearest) => Same || (aNearest && Letters >= NearestLetterPassMark);
}

/// <summary>The speech check could not check the sound; the message says why in plain words.</summary>
public class SpeechCheckException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="aMessage">Plain message.</param>
    /// <param name="aInner">Cause, when there is one.</param>
    public SpeechCheckException(string aMessage, Exception? aInner = null) : base(aMessage, aInner)
    {
    }
}

/// <summary>
/// The speech check (BRD-297): it says what was heard in a sound and how much of the line's words it matches. The app's own voice does it
/// (BRD-380) and starts by itself. A server is used only when one was chosen: the TrStudio helper of the chosen server (<c>/speech/check</c>,
/// BRD-315, BRD-318), or the address kept with the Local voice's settings (key <see cref="SettingKey"/>), by the same rule as
/// <see cref="LocalVoiceClient"/>.
/// </summary>
public class SpeechCheckClient
{
    /// <summary>Name of the HTTP client.</summary>
    public const string HttpClientName = "SpeechCheck";

    /// <summary>The settings key (and configuration key) of the address.</summary>
    public const string SettingKey = "LocalVoice:SpeechCheckUrl";

    /// <summary>How long a health check waits.</summary>
    public static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(5);

    /// <summary>How long one check of a sound may take (a slow CPU run of the large model, with the model still loading).</summary>
    public static readonly TimeSpan SoundTimeout = TimeSpan.FromMinutes(5);

    private readonly IHttpClientFactory objHttpClientFactory;
    private readonly LocalVoiceOptions objOptions;
    private readonly IAppSettingStore? objSettings;
    private readonly LocalVoiceEngine? objOwn;

    /// <summary>Creates the client.</summary>
    /// <param name="aHttpClientFactory">Factory of HTTP clients.</param>
    /// <param name="aOptions">The Local voice's options (they carry the address).</param>
    /// <param name="aSettings">The app's key/value settings (null: no kept address is read).</param>
    /// <param name="aOwn">The app's own voice (null: a build without it).</param>
    public SpeechCheckClient(IHttpClientFactory aHttpClientFactory, LocalVoiceOptions aOptions, IAppSettingStore? aSettings = null, LocalVoiceEngine? aOwn = null)
    {
        objOwn = aOwn;
        objHttpClientFactory = aHttpClientFactory;
        objOptions = aOptions;
        objSettings = aSettings;
    }

    /// <summary>The words when no address is saved for the speech check.</summary>
    public const string NoAddressMessage = "No speech check address is saved. Type the address on Hardware & Setup, or pick a server that has a TrStudio helper.";

    /// <summary>The address in use: the chosen server's helper when the call is inside a server's scope, else the saved address (may be empty).</summary>
    public string BaseUrl => ComfyServerScope.Current is { HasHelper: true } vServer ? vServer.HelperAddress : objOptions.SpeechCheckUrl;

    private static ComfyServerContext? Helper => ComfyServerScope.Current is { HasHelper: true } vServer ? vServer : null;

    /// <summary>Whether the app's own voice listens: the same rule as for speaking.</summary>
    private async Task<bool> OwnAsync(CancellationToken aCancellationToken)
        => objOwn is not null && Helper is null && (BaseUrl.Length == 0
            || (Uri.TryCreate(BaseUrl, UriKind.Absolute, out var vAddress) && vAddress.IsLoopback && await ThereAsync(aCancellationToken).ConfigureAwait(false) is not { IsCheck: true }));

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

        var vSaved = await objSettings.GetAsync(SettingKey, aCancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(vSaved))
        {
            objOptions.SpeechCheckUrl = vSaved.Trim();
        }
    }

    /// <summary>Uses this address from now on and keeps it in the app settings (REQ-UI-180).</summary>
    /// <param name="aAddress">The address, as typed.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    /// <exception cref="SpeechCheckException">The text is not an http address.</exception>
    public async Task SaveBaseUrlAsync(string aAddress, CancellationToken aCancellationToken = default)
    {
        var vAddress = (aAddress ?? string.Empty).Trim().TrimEnd('/');
        if (!Uri.TryCreate(vAddress, UriKind.Absolute, out var vUri) || (vUri.Scheme != Uri.UriSchemeHttp && vUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new SpeechCheckException("The speech check address must start with http:// and name the machine and port it answers on.");
        }

        objOptions.SpeechCheckUrl = vAddress;
        if (objSettings is not null)
        {
            await objSettings.SetAsync(SettingKey, vAddress, aCancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Says whether a sound can be checked. It starts nothing and never throws for a service that is down.</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The health answer.</returns>
    public virtual async Task<SpeechCheckHealth> CheckAsync(CancellationToken aCancellationToken = default)
    {
        if (await OwnAsync(aCancellationToken).ConfigureAwait(false))
        {
            var vMissing = await objOwn!.MissingAsync(VoiceRoles.Listen, aCancellationToken).ConfigureAwait(false);
            return new SpeechCheckHealth { IsOwn = true, Reachable = vMissing is null, Ready = vMissing is null, Message = vMissing?.Message ?? "TrStudio's speech check is ready. It starts by itself." };
        }

        return BaseUrl.Length == 0 ? new SpeechCheckHealth { Message = NoAddressMessage } : (await ThereAsync(aCancellationToken).ConfigureAwait(false)).Health;
    }

    /// <summary>What answers at the address (<c>GET /health</c>), and whether it is a speech check at all.</summary>
    private async Task<(SpeechCheckHealth Health, bool IsCheck)> ThereAsync(CancellationToken aCancellationToken)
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
                return (new SpeechCheckHealth { Reachable = true, Message = $"The speech check answered {(int)vResponse.StatusCode}." }, false);
            }

            using var vDoc = JsonDocument.Parse(await vResponse.Content.ReadAsStringAsync(vTimeout.Token).ConfigureAwait(false));
            var vIsCheck = vDoc.RootElement.TryGetProperty("ready", out var vR) && vR.ValueKind is JsonValueKind.True or JsonValueKind.False;
            var vReady = vR.ValueKind == JsonValueKind.True;
            // The voice that speaks answers at /health too; it names another model.
            vIsCheck &= !(vDoc.RootElement.TryGetProperty("model", out var vModel) && vModel.ValueKind == JsonValueKind.String && vModel.GetString()!.Contains("parler", StringComparison.OrdinalIgnoreCase));
            return (new SpeechCheckHealth { Reachable = true, Ready = vReady, Message = vReady ? "The speech check is ready." : "The speech check is up and still loading its model." }, vIsCheck);
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            if (aCancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return (new SpeechCheckHealth { Message = $"No speech check answers at {BaseUrl}. Start it on that machine, or check the address." }, false);
        }
    }

    /// <summary>Lets the app's own voice listen to a sound, and reads its answer as a server's.</summary>
    private async Task<T> HearOwnAsync<T>(byte[] aAudio, string aText, string aLanguage, bool aByPiece, Func<JsonElement, T> aRead, CancellationToken aCancellationToken)
    {
        using var vTimeout = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
        vTimeout.CancelAfter(objOptions.TurnWait + SoundTimeout);
        try
        {
            JsonElement? vAnswer = null;
            var vJob = new VoiceJob(VoiceRoles.Listen, null, string.Empty, "Checking a line", () => new JsonObject { ["op"] = "check", ["text"] = aText, ["language"] = aLanguage, ["pieces"] = aByPiece }) { Data = aAudio };
            await foreach (var vReply in objOwn!.RunAsync(vJob, vTimeout.Token).ConfigureAwait(false))
            {
                vAnswer = vReply.Kind == "checked" ? vReply.Head : vAnswer;
            }

            return vAnswer is { } vHeard ? aRead(vHeard) : throw new SpeechCheckException("The Local voice could not check the sound.");
        }
        catch (LocalVoiceException vException)
        {
            throw new SpeechCheckException(vException.Message, vException);
        }
        catch (OperationCanceledException vException) when (!aCancellationToken.IsCancellationRequested)
        {
            throw new SpeechCheckException(vTimeout.IsCancellationRequested ? "The speech check took too long for this sound." : "The Local voice was stopped.", vException);
        }
    }

    /// <summary>Checks a sound that is held in memory against the words it should say.</summary>
    /// <param name="aAudio">The sound (a WAV file's bytes).</param>
    /// <param name="aText">The words the sound should say.</param>
    /// <param name="aLanguage">Language code, e.g. <c>hi</c>.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>What was heard and how well it matches.</returns>
    /// <exception cref="SpeechCheckException">The service is down or refused the sound.</exception>
    public virtual async Task<SpeechCheckResult> CheckSoundAsync(byte[] aAudio, string aText, string aLanguage, CancellationToken aCancellationToken = default)
        => await OwnAsync(aCancellationToken).ConfigureAwait(false)
            ? await HearOwnAsync(aAudio, aText, aLanguage, false, aRoot => ReadResult(aRoot, aText), aCancellationToken).ConfigureAwait(false)
            : await PostAsync(new { audioBase64 = Convert.ToBase64String(aAudio), text = aText, language = aLanguage }, aRoot => ReadResult(aRoot, aText), aCancellationToken).ConfigureAwait(false);

    /// <summary>Checks a sound kept in a file (a finished clip) against the words it should say.</summary>
    /// <param name="aPath">The file; the service runs on the same Mac and reads it.</param>
    /// <param name="aText">The words the sound should say.</param>
    /// <param name="aLanguage">Language code, e.g. <c>hi</c>.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>What was heard and how well it matches.</returns>
    /// <exception cref="SpeechCheckException">The service is down or refused the sound.</exception>
    public virtual async Task<SpeechCheckResult> CheckFileAsync(string aPath, string aText, string aLanguage, CancellationToken aCancellationToken = default)
    {
        if (Helper is not null || await OwnAsync(aCancellationToken).ConfigureAwait(false))
        {
            // The helper's machine cannot read a path on this Mac: the sound goes up as bytes (the helper refuses a path). The app's own voice gets bytes too.
            return await CheckSoundAsync(await File.ReadAllBytesAsync(aPath, aCancellationToken).ConfigureAwait(false), aText, aLanguage, aCancellationToken).ConfigureAwait(false);
        }

        return await PostAsync(new { path = aPath, text = aText, language = aLanguage }, aRoot => ReadResult(aRoot, aText), aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>Hears a sound word by word, also pause by pause so a line said twice is not dropped (BRD-341).</summary>
    /// <param name="aAudio">The sound or clip (its file's bytes).</param>
    /// <param name="aText">The words it should say.</param>
    /// <param name="aLanguage">Language code, e.g. <c>hi</c>.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The words heard with their times.</returns>
    /// <exception cref="SpeechCheckException">The service is down, refused the sound, or is an older one that does not give word times.</exception>
    public virtual async Task<CartoonHeard> HearAsync(byte[] aAudio, string aText, string aLanguage, CancellationToken aCancellationToken = default)
        => await OwnAsync(aCancellationToken).ConfigureAwait(false)
            ? await HearOwnAsync(aAudio, aText, aLanguage, true, ReadHeard, aCancellationToken).ConfigureAwait(false)
            : await PostAsync(new { audioBase64 = Convert.ToBase64String(aAudio), text = aText, language = aLanguage, pieces = true }, ReadHeard, aCancellationToken).ConfigureAwait(false);

    private static CartoonHeard ReadHeard(JsonElement aRoot)
    {
        if (!aRoot.TryGetProperty("times", out var vWhole) || !aRoot.TryGetProperty("timesPieces", out var vPieces))
        {
            throw new SpeechCheckException("The speech check that answers is an older one that cannot hear a line said twice. Update the Local voice on that machine.");
        }

        return new CartoonHeard(Words(vWhole), Words(vPieces));

        static List<HeardWord> Words(JsonElement aList)
            => aList.EnumerateArray().Select(aItem => new HeardWord(aItem[0].GetString() ?? string.Empty, aItem[1].GetDouble(), aItem[2].GetDouble())).ToList();
    }

    private static SpeechCheckResult ReadResult(JsonElement aRoot, string aSaid)
    {
        var vHeard = aRoot.TryGetProperty("heard", out var vHeardText) ? vHeardText.GetString() ?? string.Empty : string.Empty;
        var vSame = aRoot.TryGetProperty("same", out var vSameFlag) && vSameFlag.ValueKind == JsonValueKind.True;
        return new SpeechCheckResult(
            vHeard,
            aRoot.TryGetProperty("match", out var vMatch) && vMatch.TryGetInt32(out var vPercent) ? vPercent : 0,
            // The listener's own "same" stands unless a word was heard a mark apart from the one said (राज for राज़).
            (vSame && !AMarkApart(aSaid, vHeard)) || SameBySpelling(aSaid, vHeard),
            aRoot.TryGetProperty("letters", out var vLetters) && vLetters.TryGetInt32(out var vLetterPercent) ? vLetterPercent : 0);
    }

    /// <summary>
    /// Whether two lines are the same words written differently (owner run of 31 Dec 2026: हूँ heard as हूं): every word in the same place,
    /// punctuation dropped, and a nukta or chandrabindu forgiven only in the known equal spellings (HindiSpellings, Astra check of 31 Dec 2026:
    /// हँस and हंस, राज and राज़ are different words). A changed, missing or added word is never the same.
    /// </summary>
    /// <param name="aSaid">The line's words.</param>
    /// <param name="aHeard">The words heard.</param>
    /// <returns>True when only the spelling differs.</returns>
    public static bool SameBySpelling(string aSaid, string aHeard)
    {
        var vSaid = Words(aSaid);
        return vSaid.Length > 0 && vSaid.SequenceEqual(Words(aHeard));
    }

    /// <summary>Whether a word heard is a mark apart from a word said, and not a known equal spelling (राज heard for राज़).</summary>
    /// <param name="aSaid">The line's words.</param>
    /// <param name="aHeard">The words heard.</param>
    /// <returns>True when such a pair is there.</returns>
    public static bool AMarkApart(string aSaid, string aHeard)
    {
        var vHeard = Words(aHeard);
        return Words(aSaid).Any(aWord => !vHeard.Contains(aWord) && vHeard.Any(aOther => HindiSpellings.OnlyAMarkApart(aWord, aOther)));
    }

    /// <summary>The words of a line: punctuation dropped, letters, digits and marks kept, in HindiSpellings' form.</summary>
    private static string[] Words(string aText)
    {
        var vText = new StringBuilder();
        foreach (var vLetter in aText.Normalize(NormalizationForm.FormC))
        {
            vText.Append(char.IsLetterOrDigit(vLetter) || char.GetUnicodeCategory(vLetter) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark ? vLetter : ' ');
        }

        return vText.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(TrStudio.Engine.Domain.Cartoons.HindiSpellings.Canon).ToArray();
    }

    private async Task<T> PostAsync<T>(object aBody, Func<JsonElement, T> aRead, CancellationToken aCancellationToken)
    {
        if (BaseUrl.Length == 0)
        {
            throw new SpeechCheckException(NoAddressMessage);
        }

        try
        {
            var vHttp = objHttpClientFactory.CreateClient(HttpClientName);
            using var vTimeout = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
            vTimeout.CancelAfter(SoundTimeout);
            using var vContent = new StringContent(JsonSerializer.Serialize(aBody), Encoding.UTF8, "application/json");
            using var vCheck = Build(HttpMethod.Post, "/check", vContent);
            using var vResponse = await vHttp.SendAsync(vCheck, vTimeout.Token).ConfigureAwait(false);
            var vAnswer = await vResponse.Content.ReadAsStringAsync(vTimeout.Token).ConfigureAwait(false);
            if (!vResponse.IsSuccessStatusCode)
            {
                throw new SpeechCheckException($"The speech check refused the sound ({(int)vResponse.StatusCode}): {(vAnswer.Length <= 300 ? vAnswer : vAnswer[..300])}");
            }

            using var vDoc = JsonDocument.Parse(vAnswer);
            return aRead(vDoc.RootElement);
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or JsonException)
        {
            if (aCancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new SpeechCheckException($"No speech check answered at {BaseUrl}.", vException);
        }
    }

    // Through a helper the check sits behind /speech (README: /speech/check, /speech/health); on its own it answers at /check and /health.
    private Uri Url(string aPath) => new(BaseUrl.TrimEnd('/') + (Helper is not null ? "/speech" : string.Empty) + aPath);
}
