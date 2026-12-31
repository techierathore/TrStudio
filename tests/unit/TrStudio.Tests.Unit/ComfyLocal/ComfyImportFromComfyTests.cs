using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Tests.Unit.ComfyLocal;

/// <summary>
/// "From ComfyUI" on the import screen, as the engine serves it: the lists, fetch + convert, the model and sampler choices with
/// the known-on-Mac fixes, the controls suggested per purpose, and save-as-model keeping the mapping out of the creators' view.
/// </summary>
public class ComfyImportFromComfyTests
{
    private readonly Dictionary<string, RegistryModel> objModels = new();
    private readonly Dictionary<Guid, ComfyWorkflowVersion> objVersions = new();
    private readonly IRegistryRepository objRegistry = Substitute.For<IRegistryRepository>();
    private readonly IComfyWorkflowRepository objWorkflows = Substitute.For<IComfyWorkflowRepository>();

    private ComfyPipelineService CreateService(bool aConnected = true)
    {
        objRegistry.UpsertAsync(Arg.Any<RegistryModel>(), Arg.Any<CancellationToken>())
            .Returns(aCall => { var vModel = aCall.Arg<RegistryModel>(); objModels[vModel.Id] = vModel; return Task.CompletedTask; });
        objRegistry.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(aCall => objModels.TryGetValue(aCall.Arg<string>(), out var vModel) ? vModel : null);
        objWorkflows.InsertVersionAsync(Arg.Any<ComfyWorkflowVersion>(), Arg.Any<CancellationToken>())
            .Returns(aCall => { var vVersion = aCall.Arg<ComfyWorkflowVersion>(); objVersions[vVersion.VersionId] = vVersion; return Task.CompletedTask; });

        var vParser = new ComfyWorkflowParser();
        var vOptions = new ComfyUiOptions { BaseUrl = aConnected ? "http://127.0.0.1:8188" : string.Empty };
        var vFactory = new FakeComfyUi();
        return new ComfyPipelineService(
            vParser,
            new ComfyParamMapper(vParser),
            new ComfyDependencyScanner(vParser),
            new ComfyGraphBuilder(),
            objWorkflows,
            objRegistry,
            vOptions,
            NullLogger<ComfyPipelineService>.Instance,
            vFactory);
    }

    [Fact]
    public async Task ListsTheTemplatesAndTheSavedWorkflows()
    {
        var vList = await CreateService().ListSourcesAsync();

        Assert.True(vList.Connected);
        var vSaved = Assert.Single(vList.Items, aItem => aItem.Source == "saved");
        Assert.Equal("FLUX3 Klein bf16 Mac - text to image.json", vSaved.Name);
        Assert.Equal("FLUX3 Klein bf16 Mac - text to image", vSaved.Title);
        var vTemplate = Assert.Single(vList.Items, aItem => aItem.Name == "video_wan2_2_5B_ti2v");
        Assert.Equal("Wan 2.2 5B Text/Image to Video", vTemplate.Title);
        Assert.Equal("Video", vTemplate.Group);
    }

    [Fact]
    public async Task WithNoComfyUiConnected_SaysSoInPlainWords()
    {
        var vService = CreateService(aConnected: false);

        var vList = await vService.ListSourcesAsync();
        var vFetch = await vService.FetchAsync(new ComfyFetchRequest { Source = "template", Name = "x" });

        Assert.False(vList.Connected);
        Assert.Contains("Connect one in Hardware and Setup", vList.Message);
        Assert.False(vFetch.Ok);
        Assert.Contains("No ComfyUI is connected", vFetch.Error);
    }

    [Fact]
    public async Task FetchesATemplate_AndConvertsIt()
    {
        var vResult = await CreateService().FetchAsync(new ComfyFetchRequest { Source = "template", Name = "image_flux2_klein_text_to_image" });

        Assert.True(vResult.Ok, vResult.Error);
        Assert.Equal("ui", vResult.Format);
        Assert.Equal("image_flux2_klein_text_to_image", vResult.Name);
        var vGraph = JsonNode.Parse(vResult.WorkflowJson)!.AsObject();
        Assert.Equal("flux-2-klein-base-4b.safetensors", vGraph["75:70"]!["inputs"]!["unet_name"]!.ToString());
        Assert.True(new ComfyWorkflowParser().Parse(vResult.WorkflowJson).Ok);
    }

    [Fact]
    public async Task FetchesTheOwnersSavedWorkflow()
    {
        var vResult = await CreateService().FetchAsync(new ComfyFetchRequest { Source = "saved", Name = "FLUX3 Klein bf16 Mac - text to image.json" });

        Assert.True(vResult.Ok, vResult.Error);
        var vGraph = JsonNode.Parse(vResult.WorkflowJson)!.AsObject();
        Assert.Equal(605452029419059L, vGraph["18:7"]!["inputs"]!["seed"]!.GetValue<long>());
    }

    [Fact]
    public async Task APictureIn_SwitchesTheBypassedStartPictureOn()
    {
        var vService = CreateService();

        var vWithout = await vService.FetchAsync(new ComfyFetchRequest { Source = "template", Name = "video_wan2_2_5B_ti2v" });
        var vWith = await vService.FetchAsync(new ComfyFetchRequest { Source = "template", Name = "video_wan2_2_5B_ti2v", Purpose = ComfyPurpose.LocalVideo });

        Assert.DoesNotContain("LoadImage", vWithout.WorkflowJson);
        Assert.Contains("LoadImage", vWith.WorkflowJson);
    }

    [Fact]
    public async Task TheKnownMacFailures_AreNamedWithWhatIsInstalled()
    {
        var vService = CreateService();
        var vWan = await vService.FetchAsync(new ComfyFetchRequest { Source = "template", Name = "video_wan2_2_5B_ti2v", Purpose = ComfyPurpose.LocalVideo });
        var vEdit = await vService.FetchAsync(new ComfyFetchRequest { Source = "template", Name = "image_flux2_klein_image_edit_4b_base" });

        var vWanChoices = await vService.GetChoicesAsync(new ComfyChoicesRequest { WorkflowJson = vWan.WorkflowJson });
        var vEditChoices = await vService.GetChoicesAsync(new ComfyChoicesRequest { WorkflowJson = vEdit.WorkflowJson });

        Assert.True(vWanChoices.Connected);
        var vClip = Assert.Single(vWanChoices.Inputs, aInput => aInput.ClassType == "CLIPLoader" && aInput.InputName == "clip_name");
        Assert.Equal("umt5_xxl_fp8_e4m3fn_scaled.safetensors", vClip.Current);
        Assert.Equal("umt5_xxl_fp16.safetensors", vClip.Suggested);
        Assert.Equal("umt5_xxl_fp8_e4m3fn_scaled fails on a Mac; umt5_xxl_fp16 is installed.", vClip.Reason);
        Assert.Contains("umt5_xxl_fp16.safetensors", vClip.Choices);

        var vSampler = Assert.Single(vWanChoices.Inputs, aInput => aInput.InputName == "sampler_name" && aInput.ClassType == "KSampler");
        Assert.Equal("euler", vSampler.Suggested);
        Assert.Equal("uni_pc fails on a Mac; euler works.", vSampler.Reason);

        Assert.Equal("flux-2-klein-base-4b.safetensors", Assert.Single(vEditChoices.Inputs, aInput => aInput.ClassType == "UNETLoader").Suggested);
        Assert.Equal("flux2-vae.safetensors", Assert.Single(vEditChoices.Inputs, aInput => aInput.ClassType == "VAELoader").Suggested);
        // A value that is fine gets no suggestion.
        Assert.Null(Assert.Single(vWanChoices.Inputs, aInput => aInput.ClassType == "VAELoader").Suggested);
    }

    [Fact]
    public async Task AFileThisComfyUiLacks_IsFlagged_WithTheOnlyOneItHasOffered()
    {
        var vService = CreateService();
        const string Graph = """{"1":{"class_type":"VAELoader","inputs":{"vae_name":"not-installed.safetensors"}}}""";

        var vChoices = await vService.GetChoicesAsync(new ComfyChoicesRequest { WorkflowJson = Graph });

        var vVae = Assert.Single(vChoices.Inputs);
        Assert.False(vVae.Installed);
        Assert.Contains("not installed in this ComfyUI", vVae.Reason);
        Assert.Contains("flux2-vae.safetensors", vVae.Choices);
    }

    [Theory]
    [InlineData("image_flux2_klein_text_to_image", ComfyPurpose.CharacterPicture, "prompt=76.value|seed=75:73.noise_seed|width=75:68.value|height=75:69.value")]
    [InlineData("image_flux2_klein_image_edit_4b_base", ComfyPurpose.KeepFacePicture, "referenceAssetId=76.image")]
    [InlineData("video_wan2_2_5B_ti2v", ComfyPurpose.LocalVideo, "prompt=6.text|seed=3.seed|width=55.width|height=55.height|length=55.length|sourceAssetId=56.image")]
    public async Task SuggestsTheControlsForThePurpose(string aTemplate, string aPurpose, string aExpected)
    {
        var vService = CreateService();
        var vGraph = await vService.FetchAsync(new ComfyFetchRequest { Source = "template", Name = aTemplate, Purpose = aPurpose });

        var vSuggested = (await vService.GetChoicesAsync(new ComfyChoicesRequest { WorkflowJson = vGraph.WorkflowJson, Purpose = aPurpose })).Suggested
            .ToDictionary(aMapping => aMapping.Key!, aMapping => aMapping.ParamKey);

        foreach (var vPair in aExpected.Split('|').Select(aPair => aPair.Split('=')))
        {
            Assert.True(vSuggested.TryGetValue(vPair[0], out var vNodeInput), $"{vPair[0]} not suggested; got {string.Join(", ", vSuggested.Keys)}");
            Assert.Equal(vPair[1], vNodeInput);
        }
    }

    [Fact]
    public async Task TheKeepTheFaceTemplate_AlsoSuggestsTheStepsPrompt()
    {
        var vService = CreateService();
        var vGraph = await vService.FetchAsync(new ComfyFetchRequest { Source = "template", Name = "image_flux2_klein_image_edit_4b_base", Purpose = ComfyPurpose.KeepFacePicture });

        var vSuggested = (await vService.GetChoicesAsync(new ComfyChoicesRequest { WorkflowJson = vGraph.WorkflowJson, Purpose = ComfyPurpose.KeepFacePicture })).Suggested;

        Assert.Contains(vSuggested, aMapping => aMapping.Key == "prompt");
        Assert.Contains(vSuggested, aMapping => aMapping.Key == "seed");
        Assert.Equal("image", vSuggested.Single(aMapping => aMapping.Key == ComfyPurpose.ReferencePictureKey).Type);
    }

    [Fact]
    public async Task SaveAsModel_ForALocalVideo_SetsTheTask_AndKeepsTheMappingOnTheVersionOnly()
    {
        var vService = CreateService();
        var vGraph = await vService.FetchAsync(new ComfyFetchRequest { Source = "template", Name = "video_wan2_2_5B_ti2v", Purpose = ComfyPurpose.LocalVideo });

        var vModel = await vService.SaveAsModelAsync(new ComfySaveAsModelRequest
        {
            ModelId = "wan-local",
            DisplayName = "Wan local",
            WorkflowJson = vGraph.WorkflowJson,
            Purpose = ComfyPurpose.LocalVideo
        }, "owner-1");

        Assert.Equal(GenerationTaskType.ImageToVideo, vModel.Task);
        Assert.Contains(vModel.Params, aParam => aParam.Key == "sourceAssetId" && aParam.Type == "image" && aParam.Required);
        Assert.Contains(vModel.Params, aParam => aParam.Key == "length" && aParam.DefaultValue == "121");
        Assert.All(vModel.Params, aParam => Assert.Null(aParam.NodeInput));

        var vStored = JsonSerializer.Deserialize<List<ModelParamSpec>>(objVersions.Values.Single().MappedParamsJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal("55.length", vStored.Single(aParam => aParam.Key == "length").NodeInput);
        Assert.Equal("56.image", vStored.Single(aParam => aParam.Key == "sourceAssetId").NodeInput);
    }

    [Fact]
    public void TheApiParserRefusesAnEditorWorkflow_InPlainWords()
    {
        var vResult = new ComfyWorkflowParser().Parse(ComfyFixtures.Text("flux3-saved.json"));

        Assert.False(vResult.Ok);
        Assert.Contains("not the API format", vResult.Error);
    }

    /// <summary>A fake ComfyUI that serves the recorded templates, the saved workflow and the object_info subset.</summary>
    private sealed class FakeComfyUi : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string aName) => new(this, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vPath = aRequest.RequestUri!.OriginalString.Replace("http://127.0.0.1:8188", string.Empty, StringComparison.Ordinal);
            string? vBody = null;
            if (vPath == "/templates/index.json")
            {
                vBody = """
                    [{"moduleName":"default","title":"Image","templates":[{"name":"image_flux2_klein_text_to_image","title":"Text to Image (FLUX.2 Klein)"},{"name":"image_flux2_klein_image_edit_4b_base","title":"Image Edit (FLUX.2 Klein)"}]},
                     {"moduleName":"default","title":"Video","templates":[{"name":"video_wan2_2_5B_ti2v","title":"Wan 2.2 5B Text/Image to Video"}]}]
                    """;
            }
            else if (vPath.StartsWith("/templates/", StringComparison.Ordinal))
            {
                vBody = ComfyFixtures.Text(Uri.UnescapeDataString(vPath["/templates/".Length..]));
            }
            else if (vPath.StartsWith("/api/userdata?dir=workflows", StringComparison.Ordinal))
            {
                vBody = "[\"FLUX3 Klein bf16 Mac - text to image.json\"]";
            }
            else if (vPath.StartsWith("/api/userdata/", StringComparison.Ordinal))
            {
                vBody = Uri.UnescapeDataString(vPath["/api/userdata/".Length..]).StartsWith("workflows/FLUX3", StringComparison.Ordinal) ? ComfyFixtures.Text("flux3-saved.json") : null;
            }
            else if (vPath == "/object_info")
            {
                vBody = ComfyFixtures.Text("object_info_subset.json");
            }

            return Task.FromResult(vBody is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(vBody, Encoding.UTF8, "application/json") });
        }
    }
}

/// <summary>
/// The list of what ComfyUI holds is kept for 30 seconds, but only for the address it came from (fix cycle 1, 3 Dec 2026):
/// connecting another ComfyUI in Hardware and Setup must ask the new one at once, not answer from the old one.
/// </summary>
public class ComfyInventoryCacheTests
{
    private const string Graph = """{"1":{"class_type":"AlphaOnlyNode","inputs":{}}}""";

    [Fact]
    public async Task ANewAddressIsAskedAtOnce_NotAnsweredFromTheOldOne()
    {
        var vOptions = new ComfyUiOptions { BaseUrl = "http://127.0.0.1:8188" };
        var vFactory = new PerAddressComfy(new Dictionary<string, string>
        {
            ["127.0.0.1:8188"] = """{"AlphaOnlyNode":{"input":{"required":{}}}}""",
            ["127.0.0.1:8199"] = """{"BetaOnlyNode":{"input":{"required":{}}}}"""
        });
        var vParser = new ComfyWorkflowParser();
        var vService = new ComfyPipelineService(vParser, new ComfyParamMapper(vParser), new ComfyDependencyScanner(vParser), new ComfyGraphBuilder(),
            Substitute.For<IComfyWorkflowRepository>(), Substitute.For<IRegistryRepository>(), vOptions, NullLogger<ComfyPipelineService>.Instance, vFactory);

        var vFirst = await vService.ScanDependenciesAsync(Graph);
        vOptions.BaseUrl = "http://127.0.0.1:8199";
        var vSecond = await vService.ScanDependenciesAsync(Graph);
        var vSecondAgain = await vService.ScanDependenciesAsync(Graph);

        Assert.Empty(vFirst.MissingCustomNodes);
        Assert.Contains(vSecond.MissingCustomNodes, aMissing => aMissing.Name == "AlphaOnlyNode");
        Assert.Contains(vSecondAgain.MissingCustomNodes, aMissing => aMissing.Name == "AlphaOnlyNode");
        Assert.Equal(1, vFactory.Asked["127.0.0.1:8188"]);
        Assert.Equal(1, vFactory.Asked["127.0.0.1:8199"]);
    }

    private sealed class PerAddressComfy : HttpMessageHandler, IHttpClientFactory
    {
        private readonly Dictionary<string, string> objBodies;

        public PerAddressComfy(Dictionary<string, string> aBodies) => objBodies = aBodies;

        public Dictionary<string, int> Asked { get; } = new();

        public HttpClient CreateClient(string aName) => new(this, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vHost = aRequest.RequestUri!.Authority;
            Asked[vHost] = Asked.GetValueOrDefault(vHost) + 1;
            return Task.FromResult(objBodies.TryGetValue(vHost, out var vBody)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(vBody, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
