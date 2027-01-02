using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using TrStudio.Engine.Providers.LocalVoice;

namespace TrStudio.Tests.Unit.LocalVoice;

/// <summary>The local voice server client, against a fake HTTP handler (no server needed).</summary>
public class LocalVoiceClientTests
{
    /// <summary>The address as the owner would type it (a test fixture; the app itself has none written in, REQ-NFR-032).</summary>
    private static LocalVoiceOptions Typed() => new() { BaseUrl = "http://127.0.0.1:8190" };

    private sealed class FakeServer : HttpMessageHandler, IHttpClientFactory
    {
        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
        public List<(string Method, string Url, string Body)> Calls { get; } = [];

        /// <summary>The Content-Length each request carried before it was read (null: sent in chunks).</summary>
        public List<long?> Lengths { get; } = [];

        public HttpClient CreateClient(string aName) => new(this);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aToken)
        {
            Lengths.Add(aRequest.Content?.Headers.ContentLength);
            Calls.Add((aRequest.Method.Method, aRequest.RequestUri!.ToString(), aRequest.Content is null ? string.Empty : await aRequest.Content.ReadAsStringAsync(aToken)));
            return Respond(aRequest);
        }
    }

    private static HttpResponseMessage Json(string aJson) => new(HttpStatusCode.OK) { Content = new StringContent(aJson, Encoding.UTF8, "application/json") };

    [Fact]
    public void Options_default_to_no_address_and_read_the_configuration_key()
    {
        Assert.Equal(string.Empty, LocalVoiceOptions.FromConfiguration(new ConfigurationBuilder().Build()).BaseUrl); // REQ-NFR-032: nothing written in; the owner types it
        var vConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["LocalVoice:BaseUrl"] = "http://127.0.0.1:9999" }).Build();
        Assert.Equal("http://127.0.0.1:9999", LocalVoiceOptions.FromConfiguration(vConfig).BaseUrl);
    }

    [Fact]
    public async Task Check_reports_ready_and_the_model_name()
    {
        var vServer = new FakeServer { Respond = _ => Json("""{"model":"indic-parler-tts","ready":true,"device":"mps","error":null}""") };
        var vHealth = await new LocalVoiceClient(vServer, Typed()).CheckAsync();
        Assert.True(vHealth.Reachable);
        Assert.True(vHealth.Ready);
        Assert.Equal("indic-parler-tts", vHealth.Model);
        Assert.Equal("http://127.0.0.1:8190/health", vServer.Calls.Single().Url);
    }

    [Fact]
    public async Task Check_says_still_loading_when_not_ready()
    {
        var vServer = new FakeServer { Respond = _ => Json("""{"model":"indic-parler-tts","ready":false,"device":null,"error":null}""") };
        var vHealth = await new LocalVoiceClient(vServer, Typed()).CheckAsync();
        Assert.True(vHealth.Reachable);
        Assert.False(vHealth.Ready);
        Assert.Contains("loading", vHealth.Message);
    }

    [Fact]
    public async Task Check_of_a_server_that_is_down_returns_not_reachable_and_names_no_command()
    {
        var vServer = new FakeServer { Respond = _ => throw new HttpRequestException("refused") };
        var vHealth = await new LocalVoiceClient(vServer, Typed()).CheckAsync();
        Assert.False(vHealth.Reachable);
        Assert.False(vHealth.Ready);
        Assert.Contains("http://127.0.0.1:8190", vHealth.Message);
        Assert.DoesNotContain(".sh", vHealth.Message);
    }

    [Fact]
    public async Task Speak_posts_the_line_and_returns_wav_bytes_with_timings()
    {
        var vWav = new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 2, 3 };
        var vServer = new FakeServer
        {
            Respond = _ =>
            {
                var vResponse = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(vWav) };
                vResponse.Headers.Add("X-Audio-Seconds", "2.530");
                vResponse.Headers.Add("X-Generation-Seconds", "3.710");
                vResponse.Headers.Add("X-Voice-Key", "meera");
                vResponse.Headers.Add("X-Voice-Speaker", "Divya");
                vResponse.Headers.Add("X-Seed", "393967421");
                return vResponse;
            },
        };
        var vSpeech = await new LocalVoiceClient(vServer, Typed()).SpeakAsync("मैं वापस आ गई।", "hi", "meera");
        Assert.Equal(vWav, vSpeech.Wav);
        Assert.Equal(2.53, vSpeech.AudioSeconds, 3);
        Assert.Equal(3.71, vSpeech.GenerationSeconds, 3);
        Assert.Equal("Divya", vSpeech.Speaker);
        Assert.Equal(393967421, vSpeech.Seed);
        var vCall = vServer.Calls.Single();
        Assert.Equal("POST", vCall.Method);
        Assert.Equal("http://127.0.0.1:8190/speak", vCall.Url);
        using var vBody = JsonDocument.Parse(vCall.Body);
        Assert.Equal("मैं वापस आ गई।", vBody.RootElement.GetProperty("text").GetString());
        Assert.Equal("hi", vBody.RootElement.GetProperty("language").GetString());
        Assert.Equal("meera", vBody.RootElement.GetProperty("voice").GetString());
        // REQ-FN-154 (first real episode, 2 Dec 2026): the voice server reads Content-Length; a chunked body was refused.
        Assert.True(vServer.Lengths.Single() > 0, "the line must be sent with its Content-Length, not in chunks");
    }

    [Fact]
    public async Task Speak_turns_a_server_refusal_into_a_plain_exception()
    {
        var vServer = new FakeServer { Respond = _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("""{"error":"model still loading"}""") } };
        var vEx = await Assert.ThrowsAsync<LocalVoiceException>(() => new LocalVoiceClient(vServer, Typed()).SpeakAsync("x", "hi", "meera"));
        Assert.Contains("503", vEx.Message);
        Assert.Contains("still loading", vEx.Message);
    }

    [Fact]
    public async Task Speak_with_no_server_says_where_none_answers()
    {
        var vServer = new FakeServer { Respond = _ => throw new HttpRequestException("refused") };
        var vEx = await Assert.ThrowsAsync<LocalVoiceException>(() => new LocalVoiceClient(vServer, Typed()).SpeakAsync("x", "hi", "meera"));
        Assert.Contains("http://127.0.0.1:8190", vEx.Message);
        Assert.DoesNotContain(".sh", vEx.Message);
    }

    [Fact]
    public async Task Speak_needs_a_line_and_a_voice()
    {
        var vClient = new LocalVoiceClient(new FakeServer(), Typed());
        await Assert.ThrowsAsync<LocalVoiceException>(() => vClient.SpeakAsync(" ", "hi", "meera"));
        await Assert.ThrowsAsync<LocalVoiceException>(() => vClient.SpeakAsync("x", "hi", ""));
    }

    [Fact]
    public async Task A_saved_address_is_used_for_the_next_call_and_a_bad_one_is_refused()
    {
        var vServer = new FakeServer { Respond = _ => Json("""{"model":"m","ready":true}""") };
        var vClient = new LocalVoiceClient(vServer, Typed());
        await vClient.SaveBaseUrlAsync("http://127.0.0.1:9000/");
        await vClient.CheckAsync();
        Assert.Equal("http://127.0.0.1:9000/health", vServer.Calls.Single().Url);
        await Assert.ThrowsAsync<LocalVoiceException>(() => vClient.SaveBaseUrlAsync("not an address"));
    }
}
