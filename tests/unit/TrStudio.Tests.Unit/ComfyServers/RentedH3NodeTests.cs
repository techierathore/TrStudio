using System.Net;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Install;
using TrStudio.Models.Contracts;

namespace TrStudio.Tests.Unit.ComfyServers;

/// <summary>
/// Found 23 Dec 2026 while checking every field of an H3 shot: the app checked the rented computer's files but never whether its ComfyUI has
/// the MiniMax H3 node. Install video models now asks first, for nothing, so 59 GB are never paid for on a ComfyUI that cannot use them.
/// </summary>
public sealed class RentedH3NodeTests
{
    private sealed class Answers(HttpStatusCode aStatus, string aBody) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Asked { get; } = new();

        public HttpClient CreateClient(string aName) => new(this, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            Asked.Add(aRequest.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(aStatus) { Content = new StringContent(aBody) });
        }
    }

    private static readonly ComfyServerContext cServer = new(Guid.NewGuid(), "RunPod RTX PRO 6000", "https://pod-8188.proxy.runpod.net", string.Empty, string.Empty, "x", "pod1");

    [Fact(DisplayName = "REQ-FN-188 a rented ComfyUI without the MiniMax H3 node gets one plain line and nothing is downloaded")]
    public async Task NoNodeNoDownload()
    {
        var vHttp = new Answers(HttpStatusCode.OK, "{}");

        var vReason = await new ServerModelInstaller(new HelperClient(vHttp), vHttp).NoH3NodeReasonAsync(cServer, CancellationToken.None);

        Assert.Equal(ServerModelInstaller.NoH3NodeLine("RunPod RTX PRO 6000"), vReason);
        Assert.Contains("Nothing was downloaded. Press Stop", vReason, StringComparison.Ordinal);
        Assert.Equal("/object_info/" + RentedVideoModels.H3Node, Assert.Single(vHttp.Asked));
    }

    [Theory(DisplayName = "REQ-FN-188 the install goes on when the node is there or the question gets no answer")]
    [InlineData(HttpStatusCode.OK, "{\"MiniMaxH3ImageToVideo\":{\"input\":{}}}")]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task NodeThereOrUnknown(HttpStatusCode aStatus, string aBody)
    {
        var vHttp = new Answers(aStatus, aBody);

        Assert.Null(await new ServerModelInstaller(new HelperClient(vHttp), vHttp).NoH3NodeReasonAsync(cServer, CancellationToken.None));
    }
}
