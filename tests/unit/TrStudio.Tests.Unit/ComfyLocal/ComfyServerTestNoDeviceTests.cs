using System.Net;
using System.Text;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.ComfyServers;

namespace TrStudio.Tests.Unit.ComfyLocal;

/// <summary>
/// Owner run of 10 Dec 2026: Test on Hardware &amp; Setup said "Couldn't reach the app to test the server" for a ComfyUI that lists
/// no device ("devices": []), because the card name was read from devices[0]. An empty list now reads as no card.
/// </summary>
public class ComfyServerTestNoDeviceTests
{
    [Theory(DisplayName = "REQ-UI-192 Test reads a ComfyUI that lists no device, or one card, without failing")]
    [InlineData("{\"system\":{\"comfyui_version\":\"0.3.99\",\"ram_total\":17179869184},\"devices\":[]}", "")]
    [InlineData("{\"system\":{\"comfyui_version\":\"0.3.99\"}}", "")]
    [InlineData("{\"system\":{\"comfyui_version\":\"0.3.99\"},\"devices\":[{\"name\":\"cuda:0 NVIDIA RTX A5000 : cudaMallocAsync\"}]}", "NVIDIA RTX A5000")]
    public async Task ReadsWithOrWithoutDevices(string aStats, string aChip)
    {
        var vFake = new FakeComfy(aStats);
        var vService = new ComfyServerService(null!, vFake, new HelperClient(vFake));

        var vResult = await vService.ReadAsync(new ComfyServerContext(Guid.NewGuid(), "Test server", "http://comfy.test", string.Empty, string.Empty));

        Assert.True(vResult.Reached);
        Assert.Equal("0.3.99", vResult.Version);
        Assert.Equal(aChip, vResult.Chip);
    }

    private sealed class FakeComfy(string aStats) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string aName) => new(this, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
            => Task.FromResult(aRequest.RequestUri!.AbsolutePath == "/system_stats"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(aStats, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
