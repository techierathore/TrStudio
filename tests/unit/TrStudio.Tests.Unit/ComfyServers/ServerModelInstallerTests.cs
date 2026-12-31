using System.Net;
using System.Text;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Install;
using TrStudio.Models.Entities;

namespace TrStudio.Tests.Unit.ComfyServers;

/// <summary>REQ-FN-166: a model install goes through the server's helper, is confirmed in ComfyUI's list, and never lands on this machine.</summary>
public class ServerModelInstallerTests
{
    private sealed class Fake : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Calls { get; } = new();

        public bool FileListed { get; set; } = true;

        public bool HelperSilent { get; set; }

        public HttpClient CreateClient(string aName) => new(this, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vKey = aRequest.Method + " " + aRequest.RequestUri!.AbsolutePath;
            Calls.Add(vKey + (aRequest.Headers.Contains(HelperClient.KeyHeader) ? " [key]" : string.Empty));
            if (HelperSilent && aRequest.RequestUri.Port == 8765)
            {
                throw new HttpRequestException("refused");
            }

            string vBody = vKey switch
            {
                "GET /health" => "{\"machine\":{\"chip\":\"M4\"}}",
                "POST /models/downloads" => "{\"id\":\"d1\"}",
                "GET /models/downloads/d1" => "{\"state\":\"done\",\"bytes\":10,\"total\":10,\"bytesPerSecond\":5}",
                "GET /models/upscale_models" => FileListed ? "[\"4x.pth\"]" : "[]",
                _ => "{}"
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(vBody, Encoding.UTF8, "application/json") });
        }
    }

    private static ServerModelInstaller Make(Fake aFake) => new(new HelperClient(aFake), aFake) { PollInterval = TimeSpan.FromMilliseconds(5) };

    private static readonly ComfyServerContext WithHelper = new(Guid.NewGuid(), "Mini", "http://mini.test:8188", "http://mini.test:8765", "k");

    private static ModelInstallItem Item() => new() { InstallId = Guid.NewGuid(), DownloadUrl = "https://example.test/4x.pth", Folder = "upscale_models", FileName = "4x.pth", ServerName = "Mini" };

    [Fact(DisplayName = "REQ-FN-166 NoHelper_DownloadsNothing_AndSaysSo")]
    public async Task REQ_FN_166_NoHelper_DownloadsNothing_AndSaysSo()
    {
        var vFake = new Fake();
        var vServer = new ComfyServerContext(Guid.NewGuid(), "This MacBook", "http://book.test:8188", string.Empty, string.Empty);
        var vProblem = await Make(vFake).RunAsync(Item(), vServer, null, _ => Task.CompletedTask, CancellationToken.None);
        Assert.StartsWith("This MacBook has no TrStudio helper; nothing was downloaded.", vProblem);
        Assert.Contains("<models folder>/upscale_models", vProblem);
        Assert.Empty(vFake.Calls);
    }

    [Fact(DisplayName = "REQ-FN-166 SilentHelper_DownloadsNothing")]
    public async Task REQ_FN_166_SilentHelper_DownloadsNothing()
    {
        var vFake = new Fake { HelperSilent = true };
        var vProblem = await Make(vFake).RunAsync(Item(), WithHelper, null, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Contains("nothing was downloaded", vProblem);
        Assert.DoesNotContain(vFake.Calls, aCall => aCall.StartsWith("POST /models/downloads", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "REQ-FN-166 Helper_Downloads_ThenConfirmsInComfyList")]
    public async Task REQ_FN_166_Helper_Downloads_ThenConfirmsInComfyList()
    {
        var vFake = new Fake();
        var vItem = Item();
        var vProblem = await Make(vFake).RunAsync(vItem, WithHelper, null, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Null(vProblem);
        Assert.Equal("d1", vItem.HelperJobId);
        Assert.Contains("POST /models/downloads [key]", vFake.Calls);
        Assert.Contains("GET /models/upscale_models", vFake.Calls);
    }

    [Fact(DisplayName = "REQ-FN-166 FileMissingInComfyList_IsNotCalledDone")]
    public async Task REQ_FN_166_FileMissingInComfyList_IsNotCalledDone()
    {
        var vFake = new Fake { FileListed = false };
        var vProblem = await Make(vFake).RunAsync(Item(), WithHelper, null, _ => Task.CompletedTask, CancellationToken.None);
        Assert.Contains("does not list it", vProblem);
    }
}
