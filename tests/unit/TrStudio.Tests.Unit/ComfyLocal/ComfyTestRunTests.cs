using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Image;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Providers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;

namespace TrStudio.Tests.Unit.ComfyLocal;

/// <summary>
/// The import screen's real run and its checks, against a fake ComfyUI: the node check reads ComfyUI's own list, the exact JSON is the
/// real graph with the matched values, a run goes through the provider (gate, busy wait, upload, history, download) in the background,
/// and a run that worked marks the saved version tested.
/// </summary>
public class ComfyTestRunTests : IDisposable
{
    private const string Graph = """
        {"6":{"class_type":"CLIPTextEncode","inputs":{"text":"x"}},
         "73":{"class_type":"RandomNoise","inputs":{"noise_seed":1}},
         "12":{"class_type":"UNETLoader","inputs":{"unet_name":"flux-2-klein.safetensors"}},
         "13":{"class_type":"UNETLoader","inputs":{"unet_name":"gone.safetensors"}},
         "40":{"class_type":"GhostNode","inputs":{"strength":1}},
         "9":{"class_type":"SaveImage","inputs":{"images":["6",0]}}}
        """;

    private const string PictureGraph = """
        {"6":{"class_type":"CLIPTextEncode","inputs":{"text":"x"}},
         "56":{"class_type":"LoadImage","inputs":{"image":"example.png"}},
         "9":{"class_type":"SaveImage","inputs":{"images":["56",0]}}}
        """;

    private const string ObjectInfo = """
        {"CLIPTextEncode":{"input":{"required":{"text":["STRING",{}]}}},
         "RandomNoise":{"input":{"required":{"noise_seed":["INT",{}]}}},
         "SaveImage":{"input":{"required":{"images":["IMAGE"]}}},
         "LoadImage":{"input":{"required":{"image":[["a.png"],{}]}}},
         "UNETLoader":{"input":{"required":{"unet_name":[["flux-2-klein.safetensors","other.safetensors"],{}]}}}}
        """;

    private readonly ComfyUiOptions objOptions = new() { BaseUrl = "http://127.0.0.1:8188" };
    private readonly IAssetRepository objAssets = Substitute.For<IAssetRepository>();
    private readonly IAssetStorage objStorage = Substitute.For<IAssetStorage>();
    private readonly IComfyWorkflowRepository objWorkflows = Substitute.For<IComfyWorkflowRepository>();
    private readonly IRegistryRepository objRegistry = Substitute.For<IRegistryRepository>();
    private readonly ComfyWorkflowParser objParser = new();
    private readonly FakeComfy objComfy = new();
    private readonly string objTemp = Path.Combine(Path.GetTempPath(), "trstudio-testrun-" + Guid.NewGuid().ToString("N"));

    public ComfyTestRunTests()
    {
        Directory.CreateDirectory(objTemp);
        objAssets.InsertAsync(Arg.Any<GeneratedAsset>(), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        objStorage.SaveAsync(Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>())
            .Returns(aCall => Task.FromResult(Path.Combine(objTemp, Guid.NewGuid().ToString("N") + Path.GetExtension((string)aCall[0]))));
    }

    public void Dispose() => Directory.Delete(objTemp, true);

    private ComfyTestRunService CreateRuns(ComfyRunGate? aGate = null)
    {
        var vProvider = new ComfyUiProvider(
            objRegistry, objWorkflows, new ComfyGraphBuilder(), new ComfyDependencyScanner(objParser), objOptions, objComfy,
            NullLogger<ComfyUiProvider>.Instance, new ComfyAssetIo(objAssets, objStorage, Substitute.For<IImageProcessor>()),
            null, new ProviderCallMetricsStore(), aGate ?? new ComfyRunGate())
        {
            PollInterval = TimeSpan.FromMilliseconds(10),
            QueuePollInterval = TimeSpan.FromMilliseconds(10),
            MemorySampleInterval = TimeSpan.FromMilliseconds(10)
        };
        return new ComfyTestRunService(new ComfyParamMapper(objParser), vProvider, objOptions, NullLogger<ComfyTestRunService>.Instance);
    }

    private ComfyPipelineService CreatePipeline(ComfyTestRunService? aRuns = null)
        => new(objParser, new ComfyParamMapper(objParser), new ComfyDependencyScanner(objParser), new ComfyGraphBuilder(), objWorkflows, objRegistry,
            objOptions, NullLogger<ComfyPipelineService>.Instance, objComfy, null, null, aRuns);

    private static List<ComfyParamMapping> Mappings() => new()
    {
        new() { ParamKey = "6.text", Key = "prompt", Type = "string", DefaultValue = "a red fox" },
        new() { ParamKey = "73.noise_seed", Key = "seed", Type = "int", DefaultValue = "-1" }
    };

    private static async Task<ComfyTestRunState> WaitFinishedAsync(ComfyTestRunService aRuns, Guid aRunId, string aUser = "user-1")
    {
        var vLimit = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < vLimit)
        {
            var vState = aRuns.Get(aRunId, aUser)!;
            if (vState.Finished)
            {
                return vState;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("The run did not finish.");
    }

    // ---- B: node status from ComfyUI's own list ----

    /// <summary>Bug 2: RandomNoise, CFGGuider and the like were called missing from a fixed list; ComfyUI's own list decides.</summary>
    [Fact]
    public void ANodeComfyUiListsIsNotMissing_AndOnlyAnUnlistedOneIs()
    {
        var vInventory = ComfyInventory.Parse(ObjectInfo);
        var vReport = new ComfyDependencyScanner(objParser).Scan(Graph, vInventory);

        Assert.Equal(new[] { "GhostNode" }, vReport.MissingCustomNodes.Select(aNode => aNode.Name));
        Assert.DoesNotContain(vReport.MissingCustomNodes, aNode => aNode.Name == "RandomNoise");
    }

    /// <summary>Model files are missing only when ComfyUI does not list them among that input's choices.</summary>
    [Fact]
    public void AModelFileIsMissing_OnlyWhenComfyUiDoesNotListIt()
    {
        var vReport = new ComfyDependencyScanner(objParser).Scan(Graph, ComfyInventory.Parse(ObjectInfo));

        Assert.Equal(new[] { "gone.safetensors" }, vReport.MissingModelFiles.Select(aFile => aFile.Name));
        Assert.Contains("flux-2-klein.safetensors", vReport.RequiredModelFiles);
    }

    /// <summary>Without ComfyUI to ask, the old fixed list still decides (nothing else can).</summary>
    [Fact]
    public void WithoutAnInventory_TheFixedListIsTheFallback()
    {
        var vReport = new ComfyDependencyScanner(objParser).Scan(Graph);

        Assert.Contains(vReport.MissingCustomNodes, aNode => aNode.Name == "RandomNoise");
    }

    /// <summary>The debug check reads ComfyUI's /object_info and marks per node: the unlisted node and the missing file.</summary>
    [Fact]
    public async Task TheDebugCheck_JudgesEachNodeByWhatTheConnectedComfyUiLists()
    {
        var vDebug = await CreatePipeline().BuildDebugAsync(new ComfyDebugRequest { WorkflowJson = Graph, Mappings = Mappings(), Seed = 4242 });

        Assert.False(vDebug.Degraded);
        Assert.Contains("object_info", string.Join(' ', objComfy.Requests));
        Assert.Equal("missing node", vDebug.NodeStatuses.Single(aNode => aNode.NodeId == "40").Error);
        Assert.Equal("pending", vDebug.NodeStatuses.Single(aNode => aNode.NodeId == "73").Status);
        Assert.Equal("pending", vDebug.NodeStatuses.Single(aNode => aNode.NodeId == "12").Status);
        Assert.Contains("gone.safetensors", vDebug.NodeStatuses.Single(aNode => aNode.NodeId == "13").Error);
        Assert.DoesNotContain("Debug bundle built", vDebug.Message);
    }

    // ---- C: the exact JSON is the real graph ----

    /// <summary>Bug 3: the view showed a map of {{placeholders}}; it must be the graph with the matched values, as the provider posts it.</summary>
    [Fact]
    public async Task TheExactJson_IsTheRealGraphWithTheMatchedValues()
    {
        var vDebug = await CreatePipeline().BuildDebugAsync(new ComfyDebugRequest { WorkflowJson = Graph, Mappings = Mappings(), Seed = 4242 });

        Assert.DoesNotContain("{{", vDebug.SubmittedJson);
        var vSent = JsonNode.Parse(vDebug.SubmittedJson)!;
        Assert.Equal("trstudio-test", vSent["client_id"]!.ToString());
        var vPrompt = vSent["prompt"]!;
        Assert.Equal("a red fox", vPrompt["6"]!["inputs"]!["text"]!.ToString());
        Assert.Equal(4242, vPrompt["73"]!["inputs"]!["noise_seed"]!.GetValue<long>());
        Assert.Equal("SaveImage", vPrompt["9"]!["class_type"]!.ToString());
        Assert.Equal("6", vPrompt["9"]!["inputs"]!["images"]![0]!.ToString());
    }

    /// <summary>What the debug shows is what a run posts: same graph, same values, same seed.</summary>
    [Fact]
    public async Task TheJsonShown_IsTheJsonPosted()
    {
        objComfy.PromptIds.Enqueue("p1");
        objComfy.History["p1"] = SuccessHistory("p1");
        objComfy.Files["a.png"] = new byte[] { 1, 2, 3 };
        var vRuns = CreateRuns();
        var vShown = JsonNode.Parse((await CreatePipeline().BuildDebugAsync(new ComfyDebugRequest { WorkflowJson = Graph, Mappings = Mappings(), Seed = 4242 })).SubmittedJson)!["prompt"]!;

        var vStart = await vRuns.StartAsync(new ComfyTestRunRequest { WorkflowJson = Graph, Mappings = Mappings(), Seed = 4242 }, "user-1");
        await WaitFinishedAsync(vRuns, vStart.RunId);

        var vPosted = JsonNode.Parse(objComfy.PromptBodies.Single())!["prompt"]!;
        Assert.Equal(vShown.ToJsonString(), vPosted.ToJsonString());
    }

    // ---- A: the real run ----

    /// <summary>Bug 1: Run sent nothing. It now posts the graph, waits for ComfyUI, downloads the picture and reports time and memory.</summary>
    [Fact]
    public async Task ARealRun_SendsTheGraph_StoresThePicture_AndReportsTimeAndPeakMemory()
    {
        objComfy.PromptIds.Enqueue("p1");
        objComfy.History["p1"] = SuccessHistory("p1");
        objComfy.Files["a.png"] = new byte[] { 1, 2, 3, 4 };
        objComfy.Memory = new Queue<(double, double)>(new[] { (30.0, 10.0), (52.5, 20.0), (41.0, 12.0) });
        var vRuns = CreateRuns();

        var vFirst = await vRuns.StartAsync(new ComfyTestRunRequest { WorkflowJson = Graph, Mappings = Mappings(), Seed = 7 }, "user-1");
        Assert.Contains(vFirst.State, new[] { "waiting", "running" });
        var vDone = await WaitFinishedAsync(vRuns, vFirst.RunId);

        Assert.Equal("succeeded", vDone.State);
        Assert.Equal("image", vDone.ResultKind);
        Assert.NotNull(vDone.ResultAssetId);
        Assert.NotNull(vDone.TakenSeconds);
        Assert.True(vDone.PeakMemoryGb >= 41m, $"peak was {vDone.PeakMemoryGb}");
        Assert.Single(objComfy.PromptBodies);
        Assert.Contains("GET /view", string.Join(' ', objComfy.Requests.Select(aRequest => aRequest[..Math.Min(9, aRequest.Length)])));
        await objAssets.Received(1).InsertAsync(Arg.Is<GeneratedAsset>(aAsset => aAsset.ModelId == ComfyTestRunService.TestModelId && aAsset.UserId == "user-1"), Arg.Any<CancellationToken>());
        Assert.Null(vRuns.Get(vFirst.RunId, "somebody-else"));
    }

    /// <summary>REQ-UI-193: a rented clip keeps its own name and length, so Video Studio still shows them after a return, and the graph is sent unchanged.</summary>
    [Fact(DisplayName = "REQ-UI-193 A rented clip is stored under its model's name with its length, and its graph is sent unchanged")]
    public async Task ARentedClip_KeepsItsNameAndLength()
    {
        objComfy.PromptIds.Enqueue("p1");
        objComfy.History["p1"] = SuccessHistory("p1");
        objComfy.Files["a.png"] = new byte[] { 1, 2, 3, 4 };
        var vRequest = RentedVideoGraph.Create(new RentedVideoRequest(Guid.NewGuid(), "h3", "A potter at her wheel", "देखो"));
        var vRuns = CreateRuns();

        var vDone = await WaitFinishedAsync(vRuns, (await vRuns.StartAsync(vRequest, "user-1")).RunId);

        Assert.Equal("succeeded", vDone.State);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(vRequest.WorkflowJson), JsonNode.Parse(objComfy.PromptBodies.Single())!["prompt"]));
        await objAssets.Received(1).InsertAsync(Arg.Is<GeneratedAsset>(aAsset => aAsset.ModelId == "MiniMax H3"
            && (int)JsonNode.Parse(aAsset.ParamsJson!)!["durationSeconds"]! == 10 && (string)JsonNode.Parse(aAsset.ParamsJson!)!["aspectRatio"]! == "16:9"), Arg.Any<CancellationToken>());
    }

    /// <summary>While ComfyUI runs someone else's job the run says it waits, with the elapsed time; it sends only when ComfyUI is free.</summary>
    [Fact]
    public async Task ARun_WaitsWhileComfyUiIsBusy_AndSaysSo()
    {
        var vBusy = true;
        objComfy.Queue = () => vBusy ? (1, 0) : (0, 0);
        objComfy.PromptIds.Enqueue("p1");
        objComfy.History["p1"] = SuccessHistory("p1");
        objComfy.Files["a.png"] = new byte[] { 1 };
        var vRuns = CreateRuns();

        var vStart = await vRuns.StartAsync(new ComfyTestRunRequest { WorkflowJson = Graph, Mappings = Mappings() }, "user-1");
        ComfyTestRunState? vWaiting = null;
        var vLimit = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < vLimit && vWaiting?.State != "waiting")
        {
            await Task.Delay(20);
            vWaiting = vRuns.Get(vStart.RunId, "user-1");
        }

        Assert.Equal("waiting", vWaiting!.State);
        Assert.Contains("ComfyUI is busy with another job", vWaiting.Note);
        Assert.True(vWaiting.ElapsedSeconds >= 0);
        Assert.Empty(objComfy.PromptBodies);

        vBusy = false;
        Assert.Equal("succeeded", (await WaitFinishedAsync(vRuns, vStart.RunId)).State);
    }

    /// <summary>One call at a time: two runs started together never reach ComfyUI at the same moment.</summary>
    [Fact]
    public async Task TwoRuns_GoThroughTheSameGate_OneAtATime()
    {
        objComfy.PromptIds.Enqueue("p1");
        objComfy.PromptIds.Enqueue("p2");
        objComfy.History["p1"] = SuccessHistory("p1");
        objComfy.History["p2"] = SuccessHistory("p2");
        objComfy.Files["a.png"] = new byte[] { 1 };
        objComfy.SlowDownloads = true;
        var vRuns = CreateRuns();

        var vA = await vRuns.StartAsync(new ComfyTestRunRequest { WorkflowJson = Graph, Mappings = Mappings() }, "user-1");
        var vB = await vRuns.StartAsync(new ComfyTestRunRequest { WorkflowJson = Graph, Mappings = Mappings() }, "user-1");
        await WaitFinishedAsync(vRuns, vA.RunId);
        await WaitFinishedAsync(vRuns, vB.RunId);

        Assert.Equal(1, objComfy.MostJobsAtOnce);
    }

    /// <summary>ComfyUI's error comes back in plain words naming the node.</summary>
    [Fact]
    public async Task AnErrorFromComfyUi_IsShownInPlainWords_NamingTheNode()
    {
        objComfy.PromptIds.Enqueue("p1");
        objComfy.History["p1"] = """{"p1":{"status":{"status_str":"error","completed":false,"messages":[["execution_error",{"node_id":"73","node_type":"RandomNoise","exception_message":"out of memory"}]]},"outputs":{}}}""";
        var vRuns = CreateRuns();

        var vStart = await vRuns.StartAsync(new ComfyTestRunRequest { WorkflowJson = Graph, Mappings = Mappings() }, "user-1");
        var vDone = await WaitFinishedAsync(vRuns, vStart.RunId);

        Assert.Equal("failed", vDone.State);
        Assert.Contains("RandomNoise (node 73)", vDone.Error);
        Assert.Contains("out of memory", vDone.Error);
        Assert.Null(vDone.ResultAssetId);
    }

    /// <summary>ComfyUI's refusal (400 with node_errors) names the node and the input.</summary>
    [Fact]
    public async Task ARefusal_NamesTheNodeAndTheInput()
    {
        objComfy.RefusePrompt = """{"error":{"message":"Prompt outputs failed validation"},"node_errors":{"12":{"class_type":"UNETLoader","errors":[{"message":"Value not in list","extra_info":{"input_name":"unet_name"}}]}}}""";
        var vRuns = CreateRuns();

        var vStart = await vRuns.StartAsync(new ComfyTestRunRequest { WorkflowJson = Graph, Mappings = Mappings() }, "user-1");
        var vDone = await WaitFinishedAsync(vRuns, vStart.RunId);

        Assert.Equal("failed", vDone.State);
        Assert.Contains("UNETLoader (node 12), input 'unet_name'", vDone.Error);
    }

    /// <summary>With no ComfyUI connected nothing is sent, and the message says what to do.</summary>
    [Fact]
    public async Task WithNoComfyUi_NothingIsSent_AndTheMessageSaysWhy()
    {
        objOptions.BaseUrl = string.Empty;
        var vState = await CreateRuns().StartAsync(new ComfyTestRunRequest { WorkflowJson = Graph, Mappings = Mappings() }, "user-1");

        Assert.Equal("failed", vState.State);
        Assert.Contains("Connect one in Hardware and Setup", vState.Error);
        Assert.Empty(objComfy.Requests);
    }

    /// <summary>A purpose that works on a picture asks for one; with one, it is uploaded through the provider's path and used in the graph.</summary>
    [Fact]
    public async Task APictureWorkflow_NeedsAPicture_AndUploadsTheOneGiven()
    {
        var vMappings = new List<ComfyParamMapping>
        {
            new() { ParamKey = "6.text", Key = "prompt", Type = "string", DefaultValue = "hello" },
            new() { ParamKey = "56.image", Key = ComfyPurpose.ReferencePictureKey, Type = "image", Required = true }
        };
        var vRuns = CreateRuns();

        var vNone = await vRuns.StartAsync(new ComfyTestRunRequest { WorkflowJson = PictureGraph, Mappings = vMappings }, "user-1");
        Assert.Equal("failed", vNone.State);
        Assert.Contains("needs a picture", vNone.Error);
        Assert.Empty(objComfy.PromptBodies);

        var vPicture = Path.Combine(objTemp, "face.png");
        await File.WriteAllBytesAsync(vPicture, new byte[] { 9, 9, 9 });
        var vAssetId = Guid.NewGuid();
        objAssets.GetAsync(vAssetId, "user-1", Arg.Any<CancellationToken>()).Returns(new GeneratedAsset { AssetId = vAssetId, UserId = "user-1", StoragePath = vPicture });
        objComfy.UploadName = "trstudio-face.png";
        objComfy.PromptIds.Enqueue("p1");
        objComfy.History["p1"] = SuccessHistory("p1");
        objComfy.Files["a.png"] = new byte[] { 1 };

        var vStart = await vRuns.StartAsync(new ComfyTestRunRequest { WorkflowJson = PictureGraph, Mappings = vMappings, PictureAssetId = vAssetId }, "user-1");
        var vDone = await WaitFinishedAsync(vRuns, vStart.RunId);

        Assert.Equal("succeeded", vDone.State);
        Assert.Single(objComfy.Uploads);
        Assert.Equal("trstudio-face.png", JsonNode.Parse(objComfy.PromptBodies.Single())!["prompt"]!["56"]!["inputs"]!["image"]!.ToString());
    }

    // ---- save marks the version tested ----

    /// <summary>A run that worked, on this very graph, lets the saved version count as tested; any other graph or run does not.</summary>
    [Fact]
    public async Task SavingAfterASuccessfulRun_MarksTheVersionTested()
    {
        objComfy.PromptIds.Enqueue("p1");
        objComfy.History["p1"] = SuccessHistory("p1");
        objComfy.Files["a.png"] = new byte[] { 1 };
        var vRuns = CreateRuns();
        var vStart = await vRuns.StartAsync(new ComfyTestRunRequest { WorkflowJson = Graph, Mappings = Mappings() }, "user-1");
        await WaitFinishedAsync(vRuns, vStart.RunId);
        objRegistry.GetAsync("m1", Arg.Any<CancellationToken>()).Returns(new RegistryModel { Id = "m1" });
        var vPipeline = CreatePipeline(vRuns);

        await vPipeline.SaveAsModelAsync(new ComfySaveAsModelRequest { ModelId = "m1", DisplayName = "M1", WorkflowJson = Graph, Mappings = Mappings(), TestRunId = vStart.RunId }, "user-1");
        await objWorkflows.Received(1).UpdateSmokeStatusAsync(Arg.Any<Guid>(), "Passed", Arg.Any<string?>(), Arg.Any<CancellationToken>());

        objWorkflows.ClearReceivedCalls();
        await vPipeline.SaveAsModelAsync(new ComfySaveAsModelRequest { ModelId = "m1", DisplayName = "M1", WorkflowJson = Graph.Replace("\"x\"", "\"y\""), Mappings = Mappings(), TestRunId = vStart.RunId }, "user-1");
        await vPipeline.SaveAsModelAsync(new ComfySaveAsModelRequest { ModelId = "m1", DisplayName = "M1", WorkflowJson = Graph, Mappings = Mappings(), TestRunId = Guid.NewGuid() }, "user-1");
        await vPipeline.SaveAsModelAsync(new ComfySaveAsModelRequest { ModelId = "m1", DisplayName = "M1", WorkflowJson = Graph, Mappings = Mappings(), TestRunId = vStart.RunId }, "another-user");
        await objWorkflows.DidNotReceive().UpdateSmokeStatusAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    private static string SuccessHistory(string aId)
        => "{\"" + aId + "\":{\"status\":{\"status_str\":\"success\",\"completed\":true,\"messages\":[]},\"outputs\":{\"9\":{\"images\":[{\"filename\":\"a.png\",\"subfolder\":\"\",\"type\":\"output\"}]}}}}";

    private sealed class FakeComfy : HttpMessageHandler, IHttpClientFactory
    {
        private readonly object objLock = new();
        private int objActive;
        private int objHistoryReads;

        public Func<(int Running, int Pending)> Queue { get; set; } = () => (0, 0);
        public Queue<(double Used, double Vram)> Memory { get; set; } = new(new[] { (20.0, 5.0) });
        public Queue<string> PromptIds { get; } = new();
        public Dictionary<string, string> History { get; } = new();
        public Dictionary<string, byte[]> Files { get; } = new();
        public string? RefusePrompt { get; set; }
        public string UploadName { get; set; } = "up.png";
        public bool SlowDownloads { get; set; }
        public ConcurrentQueue<string> PromptBodiesQueue { get; } = new();
        public List<string> PromptBodies => PromptBodiesQueue.ToList();
        public ConcurrentQueue<string> UploadQueue { get; } = new();
        public List<string> Uploads => UploadQueue.ToList();
        public ConcurrentQueue<string> RequestQueue { get; } = new();
        public List<string> Requests => RequestQueue.ToList();
        public int MostJobsAtOnce { get; private set; }

        public HttpClient CreateClient(string aName) => new(this, false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vPath = aRequest.RequestUri!.PathAndQuery;
            RequestQueue.Enqueue(aRequest.Method + " " + vPath);

            if (vPath.StartsWith("/object_info", StringComparison.Ordinal))
            {
                return Json(ObjectInfo);
            }

            if (vPath.StartsWith("/queue", StringComparison.Ordinal))
            {
                var (vRunning, vPending) = Queue();
                return Json($$"""{"queue_running":[{{string.Join(",", Enumerable.Repeat("[0]", vRunning))}}],"queue_pending":[{{string.Join(",", Enumerable.Repeat("[0]", vPending))}}]}""");
            }

            if (vPath.StartsWith("/system_stats", StringComparison.Ordinal))
            {
                (double Used, double Vram) vSample;
                lock (objLock)
                {
                    vSample = Memory.Count > 1 ? Memory.Dequeue() : Memory.Peek();
                }

                return Json($$"""{"system":{"ram_total":64000000000,"ram_free":{{(64e9 - vSample.Used * 1e9).ToString("0", System.Globalization.CultureInfo.InvariantCulture)}}},"devices":[{"name":"mps","torch_vram_total":64000000000,"torch_vram_free":{{(64e9 - vSample.Vram * 1e9).ToString("0", System.Globalization.CultureInfo.InvariantCulture)}}}]}""");
            }

            if (vPath.StartsWith("/upload/image", StringComparison.Ordinal))
            {
                UploadQueue.Enqueue(await aRequest.Content!.ReadAsStringAsync(aCancellationToken));
                return Json($$"""{"name":"{{UploadName}}","subfolder":"","type":"input"}""");
            }

            if (vPath.StartsWith("/prompt", StringComparison.Ordinal))
            {
                PromptBodiesQueue.Enqueue(await aRequest.Content!.ReadAsStringAsync(aCancellationToken));
                if (RefusePrompt is not null)
                {
                    return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent(RefusePrompt, Encoding.UTF8, "application/json") };
                }

                lock (objLock)
                {
                    objActive++;
                    MostJobsAtOnce = Math.Max(MostJobsAtOnce, objActive);
                }

                return Json("{\"prompt_id\":\"" + PromptIds.Dequeue() + "\",\"number\":1,\"node_errors\":{}}");
            }

            if (vPath.StartsWith("/history/", StringComparison.Ordinal))
            {
                var vId = vPath["/history/".Length..];
                int vReads;
                lock (objLock)
                {
                    vReads = ++objHistoryReads;
                }

                return Json(vReads % 4 != 0 || !History.TryGetValue(vId, out var vEntry) ? "{}" : vEntry);
            }

            if (vPath.StartsWith("/view", StringComparison.Ordinal))
            {
                var vName = Uri.UnescapeDataString(vPath.Split("filename=")[1].Split('&')[0]);
                if (SlowDownloads)
                {
                    await Task.Delay(60, aCancellationToken);
                }

                lock (objLock)
                {
                    objActive = Math.Max(0, objActive - 1);
                }

                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Files[vName]) };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string aBody)
            => new(HttpStatusCode.OK) { Content = new StringContent(aBody, Encoding.UTF8, "application/json") };
    }
}
