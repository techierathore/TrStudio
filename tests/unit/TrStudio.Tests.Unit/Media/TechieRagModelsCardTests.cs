using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrBlazeUI.Primitives.Extensions;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudioUI.Pages.Admin;

namespace TrStudio.Tests.Unit.Media;

/// <summary>
/// REQ-RAG-009 (BRD-366): the Model Library's TechieRag part. Get starts the fetch, the bytes coming in show, and the row then says Ready
/// with its folder. The engine is answered here, so nothing is fetched from the network.
/// </summary>
public sealed class TechieRagModelsCardTests
{
    private const string Folder = "/Users/test/Library/TrStudio/models/techierag/sd-turbo";

    [Fact(DisplayName = "REQ-RAG-009 Get beside the picture model shows the bytes coming in, then Ready with the folder")]
    public async Task GetShowsTheBytesThenReady()
    {
        await using var vContext = new BunitContext();
        vContext.JSInterop.Mode = JSRuntimeMode.Loose;
        var vEngine = new Engine();
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(vEngine) { BaseAddress = new Uri("http://localhost") });
        vContext.Services.AddSingleton(vFactory);
        vContext.Services.AddTrBlazeUIPrimitives();

        var vCard = vContext.Render<TechieRagModelsCard>();
        vCard.WaitForAssertion(() => Assert.NotEmpty(vCard.FindAll("[data-testid=btn-techierag-picture-get]")), TimeSpan.FromSeconds(5));
        Assert.Empty(vCard.FindAll("[data-testid=text-techierag-picture-line]"));

        await vCard.InvokeAsync(() => vCard.Find("[data-testid=btn-techierag-picture-get]").Click());

        Assert.Equal(1, vEngine.Gets);
        vCard.WaitForAssertion(() => Assert.Contains("1.1 of 2.4 GB", vCard.Find("[data-testid=text-techierag-picture-line]").TextContent, StringComparison.Ordinal), TimeSpan.FromSeconds(5));
        Assert.NotEmpty(vCard.FindAll("[data-testid=progress-techierag-picture]"));
        vEngine.Finish();
        vCard.WaitForAssertion(() => Assert.Equal("Ready", vCard.Find("[data-testid=text-techierag-picture-line]").TextContent.Trim()), TimeSpan.FromSeconds(5));
        Assert.Contains(Folder, vCard.Find("[data-testid=text-techierag-picture-folder]").TextContent, StringComparison.Ordinal);
        Assert.Empty(vCard.FindAll("[data-testid=progress-techierag-picture]"));
    }

    /// <summary>The engine's TechieRag routes: no fetch, then fetching with bytes after Get, then done when told.</summary>
    private sealed class Engine : HttpMessageHandler
    {
        private TechieRagJobView? objFetch;

        public int Gets { get; private set; }

        public void Finish() => objFetch = new TechieRagJobView { JobId = "1", Label = "Get SD-Turbo", State = "done", Line = "Done", Completed = 2_400_000_000, Total = 2_400_000_000, Folder = Folder };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vPath = aRequest.RequestUri!.AbsolutePath;
            if (aRequest.Method == HttpMethod.Post && vPath == $"{ApiRoutes.TechieRag}/models/picture/get")
            {
                Gets++;
                objFetch = new TechieRagJobView { JobId = "1", Label = "Get SD-Turbo", State = "fetching", Line = "sd_turbo.safetensors: 1.1 of 2.4 GB", Completed = 1_100_000_000, Total = 2_400_000_000 };
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted));
            }

            if (aRequest.Method == HttpMethod.Get && vPath == $"{ApiRoutes.TechieRag}/models")
            {
                var vRows = new List<TechieRagModelView>
                {
                    new() { Model = "picture", Name = "SD-Turbo (pictures)", Folder = Folder, Fetch = objFetch },
                    new() { Model = "talking", Name = "MiniMax H3 (talking shots)", Folder = "/Users/test/Library/TrStudio/models/techierag/h3" },
                };
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(vRows), Encoding.UTF8, "application/json") });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
