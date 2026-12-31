using System.Net;
using System.Text;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Contracts;
using TrStudioUI.Pages.Episodes;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>The speech check's client, note and run-card rules (REQ-UI-180, BRD-297), against fakes; the owner's service is never called.</summary>
public class SpeechCheckTests
{
    private sealed class FakeService : HttpMessageHandler, IHttpClientFactory
    {
        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        public List<(string Method, string Url, string Body)> Calls { get; } = [];

        public HttpClient CreateClient(string aName) => new(this);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aToken)
        {
            Calls.Add((aRequest.Method.Method, aRequest.RequestUri!.ToString(), aRequest.Content is null ? string.Empty : await aRequest.Content.ReadAsStringAsync(aToken)));
            return Respond(aRequest);
        }
    }

    private static HttpResponseMessage Json(string aJson) => new(HttpStatusCode.OK) { Content = new StringContent(aJson, Encoding.UTF8, "application/json") };

    /// <summary>REQ-UI-180: the address defaults to 8191 and a sound is posted to /check with its words and language.</summary>
    [Fact(DisplayName = "REQ-UI-180 ClientPostsTheSoundAndReadsWhatWasHeard")]
    public async Task ClientPostsTheSoundAndReadsWhatWasHeard()
    {
        var vService = new FakeService { Respond = _ => Json("""{"heard":"दूध उबल गया","match":92,"same":true}""") };
        var vClient = new SpeechCheckClient(vService, new LocalVoiceOptions { BaseUrl = "http://127.0.0.1:8190", SpeechCheckUrl = "http://127.0.0.1:8191" });

        var vResult = await vClient.CheckSoundAsync([1, 2, 3], "दूध उबल गया", "hi");

        Assert.Equal("http://127.0.0.1:8191", vClient.BaseUrl);
        Assert.Equal(new SpeechCheckResult("दूध उबल गया", 92, true), vResult);
        var vCall = vService.Calls.Single();
        Assert.Equal("http://127.0.0.1:8191/check", vCall.Url);
        Assert.Contains("\"audioBase64\":\"AQID\"", vCall.Body);
        Assert.Contains("\"language\":\"hi\"", vCall.Body);
    }

    /// <summary>
    /// Owner run of 31 Dec 2026, छुपन-छुपाई scene 1: "एक… दो… तीन… आ रहा हूँ!" was heard as "एक, दो, तीन आ रहा हूं" and the helper said
    /// 83%, not the same, because हूँ and हूं are two spellings of one word; a 30-minute shot was made again for it. Spelling marks alone
    /// (chandrabindu or anusvara, a nukta, punctuation) no longer make a line wrong; a changed or missing word still does.
    /// </summary>
    [Fact(DisplayName = "REQ-UI-180 TwoSpellingsOfOneWordAreTheSameWords")]
    public async Task TwoSpellingsOfOneWordAreTheSameWords()
    {
        var vService = new FakeService { Respond = _ => Json("""{"heard":"एक, दो, तीन आ रहा हूं","match":83,"same":false}""") };
        var vClient = new SpeechCheckClient(vService, new LocalVoiceOptions { BaseUrl = "http://127.0.0.1:8190", SpeechCheckUrl = "http://127.0.0.1:8191" });

        var vResult = await vClient.CheckSoundAsync([1, 2, 3], "एक… दो… तीन… आ रहा हूँ!", "hi");

        Assert.True(vResult.Same);
        Assert.True(SpeechCheckClient.SameBySpelling("ज़रा रुको", "जरा रुको।"));
        Assert.False(SpeechCheckClient.SameBySpelling("एक… दो… तीन… आ रहा हूँ!", "एक, दो, तीन आ रहा"));
        Assert.False(SpeechCheckClient.SameBySpelling("मैं आ रहा हूँ", "मैं नहीं आ रहा हूं"));
        Assert.False(SpeechCheckClient.SameBySpelling("एक दो तीन", "एक दो चार"));
    }

    /// <summary>
    /// Astra check of 31 Dec 2026, point 4: हूँ / हूं is one word, but हँस / हंस (laugh, swan) and राज / राज़ (rule, secret) are two. A mark is
    /// forgiven only for the known equal spellings (HindiSpellings), also when the listener itself answers "same".
    /// </summary>
    [Fact(DisplayName = "REQ-UI-180 a spelling mark is forgiven only for the known equal spellings, also when the listener says same")]
    public async Task MarksAreForgivenOnlyForKnownWords()
    {
        Assert.False(SpeechCheckClient.SameBySpelling("वह हँस रहा है", "वह हंस रहा है"));
        Assert.False(SpeechCheckClient.SameBySpelling("राज़ बताओ", "राज बताओ"));
        Assert.True(SpeechCheckClient.SameBySpelling("माँ यहाँ है", "मां यहां है"));
        Assert.True(SpeechCheckClient.SameBySpelling("ज़रा रुको", "जरा रुको।"));

        var vService = new FakeService { Respond = _ => Json("""{"heard":"राज बताओ","match":97,"same":true}""") };
        var vClient = new SpeechCheckClient(vService, new LocalVoiceOptions { BaseUrl = "http://127.0.0.1:8190", SpeechCheckUrl = "http://127.0.0.1:8191" });
        Assert.False((await vClient.CheckSoundAsync([1, 2, 3], "राज़ बताओ", "hi")).Same);

        vService.Respond = _ => Json("""{"heard":"मां आ गई","match":97,"same":true}""");
        Assert.True((await vClient.CheckSoundAsync([1, 2, 3], "माँ आ गई", "hi")).Same);
    }

    /// <summary>REQ-UI-180: a service that does not answer is an error the run can name, not a crash; health says not reachable.</summary>
    [Fact(DisplayName = "REQ-UI-180 ServiceDownIsAPlainError")]
    public async Task ServiceDownIsAPlainError()
    {
        var vService = new FakeService { Respond = _ => throw new HttpRequestException("refused") };
        var vClient = new SpeechCheckClient(vService, new LocalVoiceOptions { BaseUrl = "http://127.0.0.1:8190", SpeechCheckUrl = "http://127.0.0.1:8191" });

        await Assert.ThrowsAsync<SpeechCheckException>(() => vClient.CheckFileAsync("/x.mp4", "a", "hi"));
        var vHealth = await vClient.CheckAsync();
        Assert.False(vHealth.Reachable);
        Assert.Contains("127.0.0.1:8191", vHealth.Message);
    }

    /// <summary>REQ-UI-180: Hardware and Setup's Local voice card says whether the speech check answers.</summary>
    [Fact(DisplayName = "REQ-UI-180 HardwareCardSaysWhetherTheSpeechCheckAnswers")]
    public async Task HardwareCardSaysWhetherTheSpeechCheckAnswers()
    {
        var vService = new FakeService { Respond = aRequest => aRequest.RequestUri!.Port == 8191 ? Json("""{"model":"large-v3","ready":true}""") : Json("""{"model":"parler","ready":true}""") };
        var vOptions = new LocalVoiceOptions { BaseUrl = "http://127.0.0.1:8190", SpeechCheckUrl = "http://127.0.0.1:8191" };
        var vVoice = new LocalVoiceClient(vService, vOptions, null, new SpeechCheckClient(vService, vOptions));

        var vUp = await LocalVoiceConnection.CheckSavedAsync(vVoice);
        Assert.True(vUp.SpeechCheckAnswers);
        Assert.StartsWith("Speech check: answers at http://127.0.0.1:8191", vUp.SpeechCheckMessage);

        vService.Respond = aRequest => aRequest.RequestUri!.Port == 8191 ? throw new HttpRequestException("refused") : Json("""{"model":"parler","ready":true}""");
        var vDown = await LocalVoiceConnection.CheckSavedAsync(vVoice);
        Assert.False(vDown.SpeechCheckAnswers);
        Assert.StartsWith("Speech check: does not answer at http://127.0.0.1:8191", vDown.SpeechCheckMessage);
    }

    /// <summary>REQ-UI-180: the verdict written on a call's note reads back the same.</summary>
    [Theory(DisplayName = "REQ-UI-180 NoteRoundTrips")]
    [InlineData(SpeechCheckNote.Right, 96, "", 1)]
    [InlineData(SpeechCheckNote.Differs, 60, "दूद उबल गया", 1)]
    [InlineData(SpeechCheckNote.Failed, 40, "दूध फूल गया", 3)]
    [InlineData(SpeechCheckNote.NotChecked, 0, "", 1)]
    public void NoteRoundTrips(string aState, int aPercent, string aHeard, int aTries)
    {
        var vNote = new SpeechCheckNote(aState, aPercent, aHeard, aTries);

        Assert.Equal(vNote, SpeechCheckNote.Parse(vNote.ToText() + "\nTry 1: heard \"x\" (10%)"));
        Assert.Null(SpeechCheckNote.Parse("The local voice server refused the line"));
        Assert.Null(SpeechCheckNote.Parse(null));
    }

    /// <summary>REQ-UI-180: each shot shows right, differs with what was heard, or not checked; a voice line that failed shows with its words.</summary>
    [Fact(DisplayName = "REQ-UI-180 RunCardShowsEachShotsSpeechCheck")]
    public void RunCardShowsEachShotsSpeechCheck()
    {
        var vCalls = new (string? StepKey, string? Note)[]
        {
            ("clip:1:1", new SpeechCheckNote(SpeechCheckNote.Right, 96, "a").ToText()),
            ("clip:2:1", new SpeechCheckNote(SpeechCheckNote.Right, 90, "b").ToText()),
            ("clip:2:2", new SpeechCheckNote(SpeechCheckNote.Differs, 50, "दूद उबल गया").ToText()),
            ("clip:3:1", null)
        };

        Assert.Equal(new SpeechCheckRules.Verdict("Words right", "ok"), SpeechCheckRules.ForShot(vCalls, 1));
        Assert.Equal(new SpeechCheckRules.Verdict("Words differ: heard \"दूद उबल गया\"", "warn"), SpeechCheckRules.ForShot(vCalls, 2));
        Assert.Null(SpeechCheckRules.ForShot(vCalls, 3));

        var vVoice = new (string? StepKey, string? Outcome, string? Note)[]
        {
            ("voice:8", "failed", new SpeechCheckNote(SpeechCheckNote.Failed, 40, "दूध फूल गया", 3).ToText())
        };
        Assert.Equal((8, "Failed after 3 tries: heard \"दूध फूल गया\""), SpeechCheckRules.VoiceFailed(vVoice));
        Assert.Null(SpeechCheckRules.VoiceFailed([.. vVoice, ("voice:8", "succeeded", null)]));
    }
}
