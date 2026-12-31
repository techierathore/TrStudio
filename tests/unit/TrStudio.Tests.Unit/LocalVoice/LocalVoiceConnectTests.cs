using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Components.Toast;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudioUI.Auth;
using TrStudioUI.Pages.Admin;

namespace TrStudio.Tests.Unit.LocalVoice;

/// <summary>The "Local voice" card on Hardware and Setup: the engine side (check, connect, plain messages) and the card itself.</summary>
public class LocalVoiceConnectTests : BunitContext
{
    private sealed class FakeVoice : HttpMessageHandler, IHttpClientFactory
    {
        public bool Up { get; set; } = true;
        public bool Ready { get; set; } = true;

        public HttpClient CreateClient(string aName) => new(this, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aToken)
            => Up
                ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($$"""{"model":"indic-parler-tts","ready":{{Ready.ToString().ToLowerInvariant()}},"error":null}""", Encoding.UTF8, "application/json") })
                : throw new HttpRequestException("connection refused");
    }

    private sealed class FakeApi : HttpMessageHandler
    {
        public Func<HttpRequestMessage, string, (HttpStatusCode, string)> Respond { get; set; } = (_, _) => (HttpStatusCode.NotFound, string.Empty);
        public List<string> Posts { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aToken)
        {
            var vBody = aRequest.Content is null ? string.Empty : await aRequest.Content.ReadAsStringAsync(aToken);
            if (aRequest.Method == HttpMethod.Post)
            {
                Posts.Add(aRequest.RequestUri!.AbsolutePath + " " + vBody);
            }

            var (vStatus, vText) = Respond(aRequest, vBody);
            return new HttpResponseMessage(vStatus) { Content = new StringContent(vText, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task Connect_keeps_the_address_and_says_connected_when_the_server_answers()
    {
        var vOptions = new LocalVoiceOptions();
        var vClient = new LocalVoiceClient(new FakeVoice(), vOptions);

        var vResult = await LocalVoiceConnection.ConnectAsync(vClient, " http://127.0.0.1:8191/ ");

        Assert.True(vResult.Connected);
        Assert.True(vResult.Ready);
        Assert.Equal("http://127.0.0.1:8191", vOptions.BaseUrl);
        Assert.Equal("Connected at http://127.0.0.1:8191.", vResult.Message);
    }

    [Fact]
    public async Task Connect_says_how_to_start_it_when_nothing_answers()
    {
        var vClient = new LocalVoiceClient(new FakeVoice { Up = false }, new LocalVoiceOptions());

        var vResult = await LocalVoiceConnection.ConnectAsync(vClient, "http://127.0.0.1:8190");

        Assert.False(vResult.Connected);
        Assert.Contains("bash tools/local-voice/start.sh", vResult.Message);
        Assert.Contains("http://127.0.0.1:8190", vResult.Message);
    }

    [Fact]
    public async Task Connect_names_a_bad_address_in_plain_words_and_changes_nothing()
    {
        var vOptions = new LocalVoiceOptions();
        var vResult = await LocalVoiceConnection.ConnectAsync(new LocalVoiceClient(new FakeVoice(), vOptions), "not an address");

        Assert.False(vResult.Connected);
        Assert.Contains("must start with http://", vResult.Message);
        Assert.Equal(string.Empty, vOptions.BaseUrl);
    }

    [Fact]
    public async Task A_server_that_is_up_but_still_loading_is_connected_with_a_note()
    {
        var vClient = new LocalVoiceClient(new FakeVoice { Ready = false }, new LocalVoiceOptions { BaseUrl = "http://127.0.0.1:8190" });

        var vResult = await LocalVoiceConnection.CheckSavedAsync(vClient);

        Assert.True(vResult.Connected);
        Assert.False(vResult.Ready);
        Assert.Contains("still loading its model", vResult.Message);
    }

    private IRenderedComponent<AdminHardware> OpenHardware(FakeApi aApi)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(aApi) { BaseAddress = new Uri("http://localhost") });
        var vSession = Substitute.For<IAuthSession>();
        vSession.EnsureLoadedAsync().Returns(Task.FromResult(true));
        Services.AddSingleton(vFactory);
        Services.AddSingleton(vSession);
        Services.AddTrBlazeUIPrimitives();
        Services.AddScoped<ToastService>();
        return Render<AdminHardware>();
    }

    [Fact]
    public void The_card_shows_Connected_with_the_default_address_when_the_server_answers()
    {
        var vApi = new FakeApi
        {
            Respond = (aRequest, _) => aRequest.RequestUri!.AbsolutePath == $"{ApiRoutes.Setup}/local-voice"
                ? (HttpStatusCode.OK, JsonSerializer.Serialize(new LocalVoiceConnectResult { Connected = true, Ready = true, Address = "http://127.0.0.1:8190", Message = "Connected at http://127.0.0.1:8190." }))
                : (HttpStatusCode.NotFound, string.Empty)
        };

        var vCut = OpenHardware(vApi);

        vCut.WaitForAssertion(() => Assert.Contains("Connected", vCut.Find("[data-testid='badge-local-voice-connected']").TextContent));
        Assert.DoesNotContain("Not connected", vCut.Find("[data-testid='badge-local-voice-connected']").TextContent);
        Assert.Equal("http://127.0.0.1:8190", vCut.Find("[data-testid='input-local-voice-address']").GetAttribute("value"));
        Assert.Equal("Connected at http://127.0.0.1:8190.", vCut.Find("[data-testid='text-local-voice-result']").TextContent);
    }

    [Fact]
    public void Pressing_Connect_sends_the_typed_address_and_shows_the_start_message_when_nothing_answers()
    {
        var vApi = new FakeApi
        {
            Respond = (aRequest, _) => aRequest.RequestUri!.AbsolutePath == $"{ApiRoutes.Setup}/local-voice"
                ? (HttpStatusCode.OK, JsonSerializer.Serialize(new LocalVoiceConnectResult
                {
                    Connected = false,
                    Address = "http://127.0.0.1:8191",
                    Message = "Nothing answered at http://127.0.0.1:8191. Start the local voice: bash tools/local-voice/start.sh"
                }))
                : (HttpStatusCode.NotFound, string.Empty)
        };
        var vCut = OpenHardware(vApi);
        vCut.WaitForAssertion(() => Assert.NotNull(vCut.Find("[data-testid='card-local-voice']")));

        vCut.Find("[data-testid='input-local-voice-address']").Input("http://127.0.0.1:8191");
        vCut.Find("[data-testid='btn-connect-local-voice']").Click();

        vCut.WaitForAssertion(() => Assert.Contains("Start the local voice: bash tools/local-voice/start.sh", vCut.Find("[data-testid='text-local-voice-result']").TextContent));
        Assert.Contains("Not connected", vCut.Find("[data-testid='badge-local-voice-connected']").TextContent);
        Assert.Contains(vApi.Posts, aPost => aPost.StartsWith($"{ApiRoutes.Setup}/local-voice") && aPost.Contains("127.0.0.1:8191"));
    }
}
