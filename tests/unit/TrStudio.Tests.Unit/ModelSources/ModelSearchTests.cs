using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.ModelSources;

/// <summary>
/// REQ-UI-198 (the address a type fills in, deleting a source) and REQ-UI-199 (what a search, a file list and a
/// pasted address give), over a fake Hugging Face and Civitai; nothing reaches the network.
/// </summary>
public class ModelSearchTests
{
    private const string HuggingFaceSearchJson = """[{"id":"Kim2091/UltraSharp","downloads":1234},{"modelId":"someone/other"},{"likes":1}]""";

    private const string HuggingFaceTreeJson = """
        [{"type":"file","path":"README.md","size":10},
         {"type":"directory","path":"onnx.bin"},
         {"type":"file","path":"4x-UltraSharp.pth","size":134,"lfs":{"size":66961958}},
         {"type":"file","path":"vae/diffusion_pytorch_model.safetensors","size":5}]
        """;

    private const string CivitaiModelJson = """
        {"name":"Detail Tweaker","type":"LORA","modelVersions":[
          {"id":7,"name":"v1","files":[
            {"name":"add_detail.safetensors","sizeKB":36000.5,"type":"Model","downloadUrl":"https://civitai.com/api/download/models/7"},
            {"name":"training.zip","sizeKB":1,"downloadUrl":"https://civitai.com/api/download/models/7?type=Training"}]},
          {"id":8,"name":"v2","files":[{"name":"add_detail_v2.safetensors","downloadUrl":"https://civitai.com/api/download/models/8"}]}]}
        """;

    /// <summary>REQ-UI-199: Hugging Face's search answer becomes one row per model.</summary>
    [Fact(DisplayName = "REQ-UI-199 HuggingFaceSearchIsRead")]
    public void HuggingFaceSearchIsRead()
    {
        var vFound = ModelSearchParser.HuggingFaceSearch(HuggingFaceSearchJson);

        Assert.Equal(new[] { "Kim2091/UltraSharp", "someone/other" }, vFound.Select(aModel => aModel.Id));
        Assert.Contains("downloads", vFound[0].Detail);
    }

    /// <summary>REQ-UI-199: only model files are listed, with their real size, download address and folder.</summary>
    [Fact(DisplayName = "REQ-UI-199 HuggingFaceTreeListsOnlyModelFiles")]
    public void HuggingFaceTreeListsOnlyModelFiles()
    {
        var vFiles = ModelSearchParser.HuggingFaceFiles(HuggingFaceTreeJson, "https://huggingface.co/", "Kim2091/UltraSharp");

        Assert.Equal(2, vFiles.Count);
        Assert.Equal("4x-UltraSharp.pth", vFiles[0].FileName);
        Assert.Equal(66961958, vFiles[0].SizeBytes);
        Assert.Equal("https://huggingface.co/Kim2091/UltraSharp/resolve/main/4x-UltraSharp.pth", vFiles[0].DownloadUrl);
        Assert.Equal("upscale_models", vFiles[0].Folder);
        Assert.Equal("diffusion_pytorch_model.safetensors", vFiles[1].FileName);
        Assert.Equal("vae", vFiles[1].Folder);
    }

    /// <summary>REQ-UI-199: Civitai's search and a model's versions are read; a file that is not a model is left out.</summary>
    [Fact(DisplayName = "REQ-UI-199 CivitaiSearchAndFilesAreRead")]
    public void CivitaiSearchAndFilesAreRead()
    {
        var vFound = ModelSearchParser.CivitaiSearch("""{"items":[{"id":58390,"name":"Detail Tweaker","type":"LORA","stats":{"downloadCount":5}}]}""");
        var vFiles = ModelSearchParser.CivitaiFiles(CivitaiModelJson);

        Assert.Equal("58390", Assert.Single(vFound).Id);
        Assert.Equal(new[] { "add_detail.safetensors", "add_detail_v2.safetensors" }, vFiles.Select(aFile => aFile.FileName));
        Assert.All(vFiles, aFile => Assert.Equal("loras", aFile.Folder));
        Assert.Equal("https://civitai.com/api/download/models/7", vFiles[0].DownloadUrl);
        Assert.Equal("add_detail_v2.safetensors", Assert.Single(ModelSearchParser.CivitaiFiles(CivitaiModelJson, 8)).FileName);
    }

    /// <summary>REQ-UI-199: the models folder follows the kind of file.</summary>
    [Theory(DisplayName = "REQ-UI-199 FolderFollowsTheFileKind")]
    [InlineData("4x-UltraSharp.pth", "upscale_models")]
    [InlineData("RealESRGAN_x4plus.pth", "upscale_models")]
    [InlineData("pytorch_lora_weights.safetensors", "loras")]
    [InlineData("sdxl_vae.safetensors", "vae")]
    [InlineData("text_encoders/umt5_xxl_fp8.safetensors", "text_encoders")]
    [InlineData("split_files/diffusion_models/wan2.2.safetensors", "diffusion_models")]
    [InlineData("sd_xl_base_1.0_0.9vae.safetensors", "checkpoints")]
    public void FolderFollowsTheFileKind(string aPath, string aFolder) => Assert.Equal(aFolder, ModelSearchParser.SuggestFolder(aPath));

    /// <summary>REQ-UI-198: picking a type fills its address but keeps one the user typed; Custom URL leaves it empty.</summary>
    [Fact(DisplayName = "REQ-UI-198 PickingATypeFillsItsAddressButKeepsATypedOne")]
    public void PickingATypeFillsItsAddressButKeepsATypedOne()
    {
        var vDefaults = new ModelSourceOptions().ToDefaults();

        Assert.Equal("https://huggingface.co", vDefaults.For(ModelSourceKind.HuggingFace));
        Assert.Equal("https://civitai.com", vDefaults.AddressAfterPick("https://huggingface.co/", ModelSourceKind.Civitai));
        Assert.Equal("https://huggingface.co", vDefaults.AddressAfterPick("", ModelSourceKind.HuggingFace));
        Assert.Equal(string.Empty, vDefaults.AddressAfterPick("https://civitai.com", ModelSourceKind.CustomUrl));
        Assert.Equal("https://mirror.test", vDefaults.AddressAfterPick("https://mirror.test", ModelSourceKind.Civitai));
    }

    /// <summary>REQ-UI-199: the engine searches the saved source with its token and lists a result's files.</summary>
    [Fact(DisplayName = "REQ-UI-199 SearchAndFilesGoThroughTheEngineWithTheSavedToken")]
    public async Task SearchAndFilesGoThroughTheEngineWithTheSavedTokenAsync()
    {
        var vWeb = new FakeWeb();
        await using var vEngine = await DesktopEngine.StartAsync(aConfigure: aServices => aServices.AddSingleton<IHttpClientFactory>(vWeb));
        using var vOperator = vEngine.Client(vEngine.SignIn(UserRole.Operator, "op-1"));
        var vSource = await AddSourceAsync(vOperator, "Hugging Face", "https://huggingface.co", "dummy-token");

        var vFound = await vOperator.GetFromJsonAsync<List<FoundModel>>($"{ApiRoutes.Sources}/{vSource.SourceId}/search?query=Ultra%20Sharp");
        var vFiles = await vOperator.GetFromJsonAsync<ModelFilesResponse>($"{ApiRoutes.Sources}/{vSource.SourceId}/files?model=Kim2091%2FUltraSharp");

        Assert.Equal("Kim2091/UltraSharp", vFound![0].Id);
        Assert.Contains(vFiles!.Files, aFile => aFile.FileName == "4x-UltraSharp.pth");
        Assert.Contains("https://huggingface.co/api/models?search=Ultra%20Sharp&limit=20 Bearer dummy-token", vWeb.Calls);
        Assert.Contains("https://huggingface.co/api/models/Kim2091/UltraSharp/tree/main?recursive=true Bearer dummy-token", vWeb.Calls);
    }

    /// <summary>REQ-UI-199: a file address is offered at once, a model page lists its files, and a token never leaves its website.</summary>
    [Fact(DisplayName = "REQ-UI-199 APastedAddressOffersTheFileOrListsThePage")]
    public async Task APastedAddressOffersTheFileOrListsThePageAsync()
    {
        var vWeb = new FakeWeb();
        await using var vEngine = await DesktopEngine.StartAsync(aConfigure: aServices => aServices.AddSingleton<IHttpClientFactory>(vWeb));
        using var vOperator = vEngine.Client(vEngine.SignIn(UserRole.Operator, "op-1"));
        var vSource = await AddSourceAsync(vOperator, "Hugging Face", "https://huggingface.co", "dummy-token");

        var vDirect = await LookAsync(vOperator, "https://huggingface.co/Kim2091/UltraSharp/blob/main/4x-UltraSharp.pth", vSource.SourceId);
        Assert.Empty(vWeb.Calls);
        var vFile = Assert.Single(vDirect.Files);
        Assert.Equal("https://huggingface.co/Kim2091/UltraSharp/resolve/main/4x-UltraSharp.pth", vFile.DownloadUrl);
        Assert.Equal("upscale_models", vFile.Folder);

        var vPage = await LookAsync(vOperator, "https://huggingface.co/Kim2091/UltraSharp", vSource.SourceId);
        Assert.Contains(vPage.Files, aFile => aFile.FileName == "4x-UltraSharp.pth");

        vWeb.Calls.Clear();
        var vCivitai = await LookAsync(vOperator, "https://civitai.com/models/58390/detail-tweaker", vSource.SourceId);
        Assert.Equal("Detail Tweaker", vCivitai.ModelName);
        Assert.Equal("https://civitai.com/api/v1/models/58390 ", Assert.Single(vWeb.Calls));

        var vDownload = await LookAsync(vOperator, "https://civitai.com/api/download/models/7", vSource.SourceId);
        Assert.Equal("add_detail.safetensors", Assert.Single(vDownload.Files).FileName);

        var vRefused = await vOperator.PostAsJsonAsync($"{ApiRoutes.Sources}/look", new ModelAddressRequest { Address = "https://example.test/page" });
        Assert.Equal(HttpStatusCode.BadRequest, vRefused.StatusCode);
        Assert.Contains("not a model file", await vRefused.Content.ReadAsStringAsync());
    }

    /// <summary>REQ-UI-199: a picked file is handed to the chosen server's helper with its address, folder and name.</summary>
    [Fact(DisplayName = "REQ-UI-199 APickedFileIsDownloadedByTheChosenServer")]
    public async Task APickedFileIsDownloadedByTheChosenServerAsync()
    {
        var vWeb = new FakeWeb();
        await using var vEngine = await DesktopEngine.StartAsync(aConfigure: aServices => aServices.AddSingleton<IHttpClientFactory>(vWeb));
        using var vOperator = vEngine.Client(vEngine.SignIn(UserRole.Operator, "op-1"));
        var vSource = await AddSourceAsync(vOperator, "Hugging Face", "https://huggingface.co", "dummy-token");
        var vServer = await vEngine.Host.Services.GetRequiredService<IComfyServerStore>().SaveAsync(new ComfyServerSaveRequest
        {
            Name = "Mini",
            Address = "http://mini.test:8188",
            HelperAddress = "http://mini.test:8765",
            HelperKey = "test-key"
        });
        var vFile = Assert.Single((await LookAsync(vOperator, "https://huggingface.co/Kim2091/UltraSharp/resolve/main/4x-UltraSharp.pth", vSource.SourceId)).Files);

        var vResponse = await vOperator.PostAsJsonAsync(ApiRoutes.Installs, new ModelInstallStartRequest
        {
            ModelName = vFile.DownloadUrl,
            SourceId = vSource.SourceId,
            ServerId = vServer.Server!.ServerId,
            Folder = vFile.Folder,
            FileName = vFile.FileName
        });
        Assert.Equal(HttpStatusCode.OK, vResponse.StatusCode);

        for (var vTry = 0; vTry < 100 && vWeb.HelperDownload is null; vTry++)
        {
            await Task.Delay(100);
        }

        Assert.Contains("\"folder\":\"upscale_models\"", vWeb.HelperDownload);
        Assert.Contains("\"filename\":\"4x-UltraSharp.pth\"", vWeb.HelperDownload);
        Assert.Contains("https://huggingface.co/Kim2091/UltraSharp/resolve/main/4x-UltraSharp.pth", vWeb.HelperDownload);
    }

    /// <summary>REQ-UI-198: an operator deletes a source and its token; a creator may not.</summary>
    [Fact(DisplayName = "REQ-UI-198 DeleteRemovesTheSourceAndItsToken")]
    public async Task DeleteRemovesTheSourceAndItsTokenAsync()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        using var vOperator = vEngine.Client(vEngine.SignIn(UserRole.Operator, "op-1"));
        using var vCreator = vEngine.Client(vEngine.SignIn(UserRole.Creator));
        var vSource = await AddSourceAsync(vOperator, "Hugging Face", "https://huggingface.co", "dummy-token");

        Assert.Equal(HttpStatusCode.Forbidden, (await vCreator.DeleteAsync($"{ApiRoutes.Sources}/{vSource.SourceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await vOperator.DeleteAsync($"{ApiRoutes.Sources}/{vSource.SourceId}")).StatusCode);

        Assert.Empty((await vOperator.GetFromJsonAsync<List<ModelSource>>(ApiRoutes.Sources))!);
        Assert.Equal(HttpStatusCode.NotFound, (await vOperator.DeleteAsync($"{ApiRoutes.Sources}/{vSource.SourceId}")).StatusCode);
    }

    private static async Task<ModelSource> AddSourceAsync(HttpClient aClient, string aName, string aAddress, string aToken)
    {
        var vResponse = await aClient.PostAsJsonAsync(ApiRoutes.Sources, new ModelSourceUpsertRequest
        {
            Name = aName,
            Kind = ModelSourceKind.HuggingFace,
            BaseUrl = aAddress,
            ApiToken = aToken,
            IsEnabled = true
        });
        vResponse.EnsureSuccessStatusCode();
        var vList = await aClient.GetFromJsonAsync<List<ModelSource>>(ApiRoutes.Sources);
        return vList!.Single(aSource => aSource.Name == aName);
    }

    private static async Task<ModelFilesResponse> LookAsync(HttpClient aClient, string aAddress, Guid aSourceId)
    {
        var vResponse = await aClient.PostAsJsonAsync($"{ApiRoutes.Sources}/look", new ModelAddressRequest { Address = aAddress, SourceId = aSourceId });
        Assert.Equal(HttpStatusCode.OK, vResponse.StatusCode);
        return (await vResponse.Content.ReadFromJsonAsync<ModelFilesResponse>())!;
    }

    /// <summary>A fake Hugging Face and Civitai; remembers each address asked and the token sent with it.</summary>
    private sealed class FakeWeb : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Calls { get; } = new();

        /// <summary>The body the server's helper was asked to download with.</summary>
        public string? HelperDownload { get; private set; }

        public HttpClient CreateClient(string aName) => new(this, false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vUri = aRequest.RequestUri!;
            if (vUri.Host == "mini.test")
            {
                if (aRequest.Method == HttpMethod.Post && vUri.AbsolutePath == "/models/downloads")
                {
                    HelperDownload = await aRequest.Content!.ReadAsStringAsync(aCancellationToken);
                    return Json("{\"id\":\"d1\"}");
                }

                return Json(vUri.AbsolutePath switch
                {
                    "/models/downloads/d1" => "{\"state\":\"done\",\"bytes\":10,\"total\":10}",
                    "/models/upscale_models" => "[\"4x-UltraSharp.pth\"]",
                    _ => "{}"
                });
            }

            if (vUri.Host is not ("huggingface.co" or "civitai.com"))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            Calls.Add($"{vUri.AbsoluteUri} {aRequest.Headers.Authorization}");
            var vBody = vUri.AbsolutePath switch
            {
                "/api/models" => HuggingFaceSearchJson,
                "/api/models/Kim2091/UltraSharp/tree/main" => HuggingFaceTreeJson,
                "/api/v1/models/58390" => CivitaiModelJson,
                "/api/v1/model-versions/7" => """{"model":{"type":"LORA"},"files":[{"name":"add_detail.safetensors","downloadUrl":"https://civitai.com/api/download/models/7"}]}""",
                _ => "{}"
            };
            return Json(vBody);
        }

        private static HttpResponseMessage Json(string aBody) =>
            new(HttpStatusCode.OK) { Content = new StringContent(aBody, Encoding.UTF8, "application/json") };
    }
}
