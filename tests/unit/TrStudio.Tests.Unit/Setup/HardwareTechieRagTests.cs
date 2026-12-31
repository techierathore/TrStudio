using System.Net;
using System.Text;
using TrStudioUI.Services;

namespace TrStudio.Tests.Unit.Setup;

/// <summary>
/// Codex review of 30 Dec 2026, finding 8: Hardware &amp; Setup said "Nothing is connected yet" while TechieRag made pictures and shots on
/// this Mac. A TechieRag model ready on disk counts as something that works here.
/// </summary>
public sealed class HardwareTechieRagTests
{
    private sealed class Answer(string aJson, HttpStatusCode aCode = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<string> Asked { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            Asked.Add(aRequest.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(aCode) { Content = new StringContent(aJson, Encoding.UTF8, "application/json") });
        }
    }

    private static HttpClient Client(Answer aAnswer) => new(aAnswer) { BaseAddress = new Uri("http://trstudio.local") };

    [Fact(DisplayName = "REQ-FN-189 HardwareAndSetupCountsATechieRagModelReadyOnThisMacAsConnected")]
    public async Task ATechieRagModelReadyCountsAsConnected()
    {
        var vReady = new Answer("[{\"model\":\"picture\",\"ready\":true},{\"model\":\"shot\",\"ready\":false}]");
        Assert.True(await LandingResolver.TechieRagReadyAsync(Client(vReady)));
        Assert.Equal("/api/v1/techierag/models", Assert.Single(vReady.Asked));

        Assert.False(await LandingResolver.TechieRagReadyAsync(Client(new Answer("[{\"model\":\"picture\",\"ready\":false},{\"model\":\"shot\",\"ready\":false}]"))));
        Assert.False(await LandingResolver.TechieRagReadyAsync(Client(new Answer("{}", HttpStatusCode.InternalServerError))));

        // The "Nothing is connected yet" line shows only when no key, no ComfyUI and no TechieRag works.
        Assert.True(LandingResolver.NothingWorks(aProvider: false, aComfy: false, aTechieRag: false));
        Assert.False(LandingResolver.NothingWorks(aProvider: false, aComfy: false, aTechieRag: true));
        Assert.False(LandingResolver.NothingWorks(aProvider: false, aComfy: true, aTechieRag: false));
        Assert.False(LandingResolver.NothingWorks(aProvider: true, aComfy: false, aTechieRag: false));
    }
}
