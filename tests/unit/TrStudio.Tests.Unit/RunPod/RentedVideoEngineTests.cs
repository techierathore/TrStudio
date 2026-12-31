using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Cost;
using TrStudio.Engine.Domain.Image;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Engine.Domain.Install;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Install;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Providers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;
using TrStudioDb;

namespace TrStudio.Tests.Unit.RunPod;

/// <summary>H3 and Wan 14B clips on a rented RunPod computer: the two graphs, what may run, long renders, model installs and removal.</summary>
public class RentedVideoEngineTests
{
    private const string Line = "नमस्ते, आज हम \"मुंबई\" चलेंगे — 5 बजे।";

    private static (ComfyTestRunRequest Run, JsonObject Graph) Make(string aModel)
    {
        var vRun = RentedVideoGraph.Create(new RentedVideoRequest(Guid.NewGuid(), aModel, "  A woman greets the camera  ", Line));
        return (vRun, JsonNode.Parse(vRun.WorkflowJson)!.AsObject());
    }

    private static IEnumerable<JsonNode> Nodes(JsonObject aGraph, string aType)
        => aGraph.Select(aPair => aPair.Value!).Where(aNode => (string)aNode["class_type"]! == aType);

    private static JsonNode Inputs(JsonObject aGraph, string aType) => Assert.Single(Nodes(aGraph, aType))["inputs"]!;

    private static void AssertLinksResolve(JsonObject aGraph)
    {
        foreach (var vNode in aGraph)
        {
            foreach (var vInput in vNode.Value!["inputs"]!.AsObject())
            {
                if (vInput.Value is JsonArray vLink)
                {
                    Assert.Equal(2, vLink.Count);
                    Assert.True(aGraph.ContainsKey((string)vLink[0]!), $"node {vNode.Key} input {vInput.Key} points at missing node {vLink[0]}");
                }
            }
        }
    }

    [Fact(DisplayName = "REQ-FN-169 H3 graph speaks the Hindi line verbatim, 243 frames at 24 fps, every link resolves")]
    public void H3Graph()
    {
        var (vRun, vGraph) = Make("h3");
        AssertLinksResolve(vGraph);
        var vVideo = Inputs(vGraph, "MiniMaxH3ImageToVideo");
        Assert.Contains("“" + Line + "”", (string)vVideo["prompt"]!, StringComparison.Ordinal);
        Assert.Contains("A woman greets the camera", (string)vVideo["prompt"]!, StringComparison.Ordinal);
        Assert.Equal(243, (int)vVideo["length"]!);
        var vCreate = Inputs(vGraph, "CreateVideo");
        Assert.Equal(24d, (double)vCreate["fps"]!);
        Assert.NotNull(vCreate["audio"]);
        Assert.Equal(RentedVideoModels.H3Model.FileName, (string)Inputs(vGraph, "UNETLoader")["unet_name"]!);
        Assert.Equal("video", vRun.Purpose);
        Assert.Single(Nodes(vGraph, "SaveVideo"));
        Assert.Empty(Nodes(vGraph, "LoadImage"));
    }

    [Fact(DisplayName = "REQ-FN-169 Wan graph is 1280x720, 81 frames, 4 steps split over high and low with both LoRAs")]
    public void WanGraph()
    {
        var (_, vGraph) = Make("wan");
        AssertLinksResolve(vGraph);
        var vVideo = Inputs(vGraph, "WanImageToVideo");
        Assert.Equal((1280, 720, 81), ((int)vVideo["width"]!, (int)vVideo["height"]!, (int)vVideo["length"]!));
        var vSamplers = Nodes(vGraph, "KSamplerAdvanced").Select(aNode => aNode["inputs"]!).OrderBy(aInputs => (int)aInputs["start_at_step"]!).ToList();
        Assert.Equal(2, vSamplers.Count);
        Assert.All(vSamplers, aInputs => Assert.Equal(4, (int)aInputs["steps"]!));
        Assert.Equal([(0, 2), (2, 4)], vSamplers.Select(aInputs => ((int)aInputs["start_at_step"]!, (int)aInputs["end_at_step"]!)));

        // Each sampler's model chain is its own UNet through its own LoRA.
        string Follow(JsonNode aInputs, string aKey) => (string)aInputs[aKey]![0]!;
        var vChains = vSamplers.Select(aSampler =>
        {
            var vShift = vGraph[Follow(aSampler, "model")]!["inputs"]!;
            var vLora = vGraph[Follow(vShift, "model")]!["inputs"]!;
            var vUnet = vGraph[Follow(vLora, "model")]!["inputs"]!;
            return ((string)vUnet["unet_name"]!, (string)vLora["lora_name"]!);
        }).ToList();
        Assert.Equal((RentedVideoModels.WanHigh.FileName, RentedVideoModels.LoraHigh.FileName), vChains[0]);
        Assert.Equal((RentedVideoModels.WanLow.FileName, RentedVideoModels.LoraLow.FileName), vChains[1]);
    }

    [Theory(DisplayName = "REQ-FN-169 A request with a missing model, prompt or H3 spoken line builds nothing")]
    [InlineData("other", "p", "s")]
    [InlineData("h3", " ", "s")]
    [InlineData("h3", "p", " ")]
    [InlineData("wan", "", "")]
    public void BadRequest(string aModel, string aPrompt, string aLine)
        => Assert.Throws<ArgumentException>(() => RentedVideoGraph.Create(new RentedVideoRequest(Guid.NewGuid(), aModel, aPrompt, aLine)));

    internal static ComfyServerView View(IEnumerable<RentedModelFile> aFiles, string aPod = "pod1") => new()
    {
        ServerId = Guid.NewGuid(),
        RunPodPodId = aPod,
        LastTest = new ComfyServerTestResult { Reached = true, Files = aFiles.GroupBy(aFile => aFile.Folder).ToDictionary(aGroup => aGroup.Key, aGroup => aGroup.Select(aFile => aFile.FileName).ToList()) }
    };

    [Fact(DisplayName = "REQ-FN-169 A model is available only with its full set, the start-picture model and a running RunPod computer")]
    public void Availability()
    {
        var vAll = RentedVideoModels.Files;
        Assert.Equal(11, vAll.Count);
        Assert.Equal(["h3", "wan"], RentedVideoModels.Available(View(vAll)));
        foreach (var vFile in vAll)
        {
            var vLeft = RentedVideoModels.Available(View(vAll.Where(aOther => aOther != vFile))).ToList();
            var vName = vFile.FileName;
            if (vFile == RentedVideoModels.Picture) Assert.Empty(vLeft);
            else if (vName.Contains("minimax", StringComparison.Ordinal)) Assert.Equal(["wan"], vLeft);
            else Assert.Equal(["h3"], vLeft);
        }

        var vStopped = View(vAll);
        vStopped.IsStopped = true;
        Assert.Empty(RentedVideoModels.Available(vStopped));
        Assert.Empty(RentedVideoModels.Available(View(vAll, string.Empty)));
        Assert.Empty(RentedVideoModels.Available(new ComfyServerView { RunPodPodId = "pod1" }));
    }

    /// <summary>A ComfyUI that knows one prompt: the test decides, minute by minute, what its queue says.</summary>
    private sealed class OneJobComfy : HttpMessageHandler, IHttpClientFactory
    {
        public DateTime Start { get; } = new(2026, 12, 23, 1, 0, 0, DateTimeKind.Utc);
        public DateTime Now { get; private set; } = new(2026, 12, 23, 1, 0, 0, DateTimeKind.Utc);
        public int ListedForMinutes { get; init; }
        public int? DoneAtMinute { get; init; }
        private bool objSent;

        public HttpClient CreateClient(string aName) => new(this, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vPath = aRequest.RequestUri!.AbsolutePath;
            var vBody = "{}";
            if (vPath == "/prompt")
            {
                objSent = true;
                vBody = """{"prompt_id":"mine","node_errors":{}}""";
            }
            else if (vPath.StartsWith("/history/", StringComparison.Ordinal))
            {
                Now = Now.AddMinutes(1);
                if (DoneAtMinute is { } vDone && (Now - Start).TotalMinutes >= vDone)
                {
                    vBody = """{"mine":{"status":{"status_str":"success","completed":true},"outputs":{"31":{"videos":[{"filename":"a.mp4","type":"output"}]}}}}""";
                }
            }
            else if (vPath == "/queue" && objSent)
            {
                vBody = (Now - Start).TotalMinutes <= ListedForMinutes
                    ? """{"queue_running":[[0,"mine",{}]]}"""
                    : """{"queue_running":[[1,"other",{"text":"mine"}]],"queue_pending":[[2,"mine-too"]]}""";
            }
            else if (vPath == "/view")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([0, 0, 0, 24, 102, 116, 121, 112]) });
            }
            else if (vPath != "/queue")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(vBody, Encoding.UTF8, "application/json") });
        }
    }

    private static async Task<JobStatus> RunRentedAsync(OneJobComfy aComfy)
    {
        var vOptions = new ComfyUiOptions { BaseUrl = "http://127.0.0.1:8188", JobTimeoutMinutes = 25 };
        var vStorage = Substitute.For<IAssetStorage>();
        vStorage.SaveAsync(Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult("/tmp/a.mp4"));
        var vProvider = new ComfyUiProvider(Substitute.For<IRegistryRepository>(), Substitute.For<IComfyWorkflowRepository>(), new ComfyGraphBuilder(),
            new ComfyDependencyScanner(new ComfyWorkflowParser()), vOptions, aComfy, NullLogger<ComfyUiProvider>.Instance,
            new ComfyAssetIo(Substitute.For<IAssetRepository>(), vStorage, Substitute.For<IImageProcessor>()), aGate: new ComfyRunGate())
        {
            UtcNow = () => aComfy.Now,
            PollInterval = TimeSpan.FromMilliseconds(5),
            QueuePollInterval = TimeSpan.FromMilliseconds(5)
        };
        var vJob = new GenerationJob { JobId = Guid.NewGuid(), UserId = "u", ModelId = "m", Task = GenerationTaskType.TextToVideo, ParamsJson = "{}", CreatedUtc = DateTime.UtcNow };
        using var vScope = ComfyServerScope.Enter(new ComfyServerContext(Guid.NewGuid(), "Card", "https://card.test", "", "", RunPodPodId: "pod1"));
        var vId = vProvider.SubmitGraph(vJob, """{"1":{"class_type":"X","inputs":{}}}""", []);
        var vLimit = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < vLimit)
        {
            var vStatus = await vProvider.GetStatusAsync(vId, CancellationToken.None);
            if (vStatus.State is JobState.Succeeded or JobState.Failed) return vStatus;
            await Task.Delay(5);
        }

        throw new TimeoutException("The job did not finish.");
    }

    [Fact(DisplayName = "REQ-FN-169 A 90-minute rented render succeeds past the 25-minute limit while ComfyUI lists it")]
    public async Task LongRentedRender()
    {
        var vComfy = new OneJobComfy { ListedForMinutes = 90, DoneAtMinute = 90 };
        var vEnd = await RunRentedAsync(vComfy);
        Assert.True(vEnd.State == JobState.Succeeded, vEnd.FailureMessage);
    }

    [Fact(DisplayName = "REQ-FN-169 A rented render fails 2 minutes after ComfyUI stops listing it, whatever else is queued")]
    public async Task LostRentedRender()
    {
        var vComfy = new OneJobComfy { ListedForMinutes = 40 };
        var vEnd = await RunRentedAsync(vComfy);
        Assert.Equal(JobState.Failed, vEnd.State);
        Assert.Contains("queue or history", vEnd.FailureMessage);
        Assert.Equal(TimeSpan.FromMinutes(42), vComfy.Now - vComfy.Start);
    }

    private sealed class FixedKey : TrStudio.Engine.Infrastructure.Security.IKeyProtector
    {
        public string Description => "test";

        public byte[] GetOrCreateDataKey() => Enumerable.Range(1, 32).Select(aN => (byte)aN).ToArray();
    }

    internal static (RunPodComputerService Service, string Path) Computers(IRunPodPodApi aApi, decimal aCap = 100m)
    {
        var vPath = Path.Combine(TestTemp.Root, "trstudio-unit-" + Guid.NewGuid().ToString("N"), "TrStudio.db");
        SqliteDatabaseMigrator.MigrateDatabase(vPath);
        var vConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [LocalStoreOptions.DatabasePathKey] = vPath, ["Cost:MonthlyCapUsd"] = aCap.ToString(System.Globalization.CultureInfo.InvariantCulture) }).Build();
        var vFactory = new DbConnectionFactory(vConfiguration);
        var vSettings = new AppSettingStore(vFactory);
        var vLedger = new SpendLedger(new SpendRepository(vFactory), CostOptions.FromConfiguration(vConfiguration), NullLogger<SpendLedger>.Instance, vSettings);
        aApi.IsConfigured.Returns(true);
        var vService = new RunPodComputerService(aApi, vFactory, vSettings, Substitute.For<IHttpClientFactory>(), NullLogger<RunPodComputerService>.Instance,
            new FixedKey(), new ComfyServerStore(vFactory, new FixedKey(), vSettings), vLedger, RunPodShippedSettings.Options());
        return (vService, vPath);
    }

    internal static void TrackPod(string aPath)
    {
        using var vConnection = new SqliteConnection($"Data Source={aPath}");
        vConnection.Execute("""INSERT INTO "RunPodComputer" ("PodId", "CardId", "CardName", "PricePerHour", "PasswordEnc", "StartedUtc", "LastUsedUtc") VALUES ('pod1', 'c', 'C', 1, '', @aNow, @aNow)""", new { aNow = DateTime.UtcNow });
    }

    [Fact(DisplayName = "REQ-FN-168 Stop is not reported done when RunPod answers removal with an error")]
    public async Task StopRefusedByError()
    {
        var vApi = Substitute.For<IRunPodPodApi>();
        vApi.TerminateAsync("pod1", Arg.Any<CancellationToken>()).ThrowsAsync(new RunPodApiException("no", 500));
        var (vService, vPath) = Computers(vApi);
        TrackPod(vPath);
        var vStop = await vService.StopAsync();
        Assert.False(vStop.Done);
        Assert.True(await vService.IsRunningAsync("pod1"));
    }

    [Fact(DisplayName = "REQ-FN-170 A computer over the cap whose removal is refused is not reported removed, and Stop can still remove it")]
    public async Task OverCapRemovalRefused()
    {
        var vApi = Substitute.For<IRunPodPodApi>();
        vApi.ListGpusAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new RunPodApiException("refused", 403));
        vApi.FindTemplatesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).ThrowsAsync(new RunPodApiException("refused", 403));
        vApi.GetBalanceAsync(Arg.Any<CancellationToken>()).Returns((15m, "PREPAID"));
        vApi.CreatePodAsync(Arg.Any<RunPodCreate>(), Arg.Any<CancellationToken>())
            .Returns(new RunPodPod("pod9", "n", "PROVISIONING", 8m, "g", null, null, null, false));
        vApi.TerminateAsync("pod9", Arg.Any<CancellationToken>()).Returns(false);
        var (vService, _) = Computers(vApi, aCap: 1m);
        var vCard = RunPodShippedSettings.Options().DefaultCards.Split(',')[0].Trim().Split('|')[0];

        var vStart = await vService.StartAsync(vCard);

        await vApi.Received().TerminateAsync("pod9", Arg.Any<CancellationToken>());
        Assert.DoesNotContain("It was removed", vStart.Message, StringComparison.Ordinal);
        Assert.True(await vService.IsRunningAsync("pod9"), "the pod RunPod did not remove is not tracked: " + vStart.Message);
    }

    private static ModelInstallService Installs(IModelInstallRepository aRows, IComfyServerResolver aServers, RunPodComputerService aComputers)
    {
        var vHttp = Substitute.For<IHttpClientFactory>();
        return new ModelInstallService(aRows, Substitute.For<IModelSourceRepository>(), Substitute.For<IModelSourceTokenStore>(), Substitute.For<IInstallDownloader>(),
            null!, vHttp, NullLogger<ModelInstallService>.Instance,
            new ServerModelInstaller(new HelperClient(vHttp), vHttp, aComputers), aServers);
    }

    [Fact(DisplayName = "REQ-FN-166 Install video models queues each of the 4 H3 files once, biggest first, even when pressed twice")]
    public async Task VideoModelsQueuedOnce()
    {
        var vApi = Substitute.For<IRunPodPodApi>();
        var vHang = new TaskCompletionSource<RunPodExecResult>();
        vApi.ExecAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(vHang.Task);
        var (vComputers, vPath) = Computers(vApi);
        TrackPod(vPath);
        var vServer = new ComfyServerContext(Guid.NewGuid(), "Card", "https://card.test", "", "", "pw", "pod1");
        var vServers = Substitute.For<IComfyServerResolver>();
        vServers.ResolveAsync(vServer.ServerId, Arg.Any<CancellationToken>()).Returns(vServer);
        var vStore = new System.Collections.Concurrent.ConcurrentDictionary<Guid, ModelInstallItem>();
        var vRows = Substitute.For<IModelInstallRepository>();
        vRows.InsertAsync(Arg.Any<ModelInstallItem>(), Arg.Any<CancellationToken>()).Returns(aCall => { var vItem = aCall.Arg<ModelInstallItem>(); Assert.True(vStore.TryAdd(vItem.InstallId, vItem)); return Task.CompletedTask; });
        vRows.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(aCall => vStore.GetValueOrDefault(aCall.Arg<Guid>()));
        vRows.ListAsync(Arg.Any<CancellationToken>()).Returns(_ => vStore.Values.ToList());
        var vService = Installs(vRows, vServers, vComputers);

        var vBoth = await Task.WhenAll(vService.StartVideoModelsAsync(vServer.ServerId), vService.StartVideoModelsAsync(vServer.ServerId));

        Assert.Equal(4, vStore.Count);
        Assert.Equal(4, vStore.Values.Select(aItem => aItem.Folder + "/" + aItem.FileName).Distinct().Count());
        Assert.Equal(RentedVideoModels.For("h3").Select(aFile => aFile.FileName), vBoth[0].Select(aItem => aItem.FileName));
        Assert.Equal(vBoth[0].Select(aItem => aItem.InstallId), vBoth[1].Select(aItem => aItem.InstallId));
        Assert.All(vStore.Values, aItem => Assert.Equal(vServer.ServerId, aItem.ServerId));
    }

    [Theory(DisplayName = "REQ-FN-166 Install video models refuses a server that is not a running RunPod computer")]
    [InlineData("", false)]
    [InlineData("pod-gone", false)]
    [InlineData("pod1", true)]
    public async Task VideoModelsRefused(string aPod, bool aEmptyId)
    {
        var (vComputers, vPath) = Computers(Substitute.For<IRunPodPodApi>());
        TrackPod(vPath);
        var vServer = new ComfyServerContext(Guid.NewGuid(), "Mini", "http://mini.test:8188", "http://mini.test:8765", "k", "pw", aPod);
        var vServers = Substitute.For<IComfyServerResolver>();
        vServers.ResolveAsync(Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(vServer);
        var vRows = Substitute.For<IModelInstallRepository>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => Installs(vRows, vServers, vComputers).StartVideoModelsAsync(aEmptyId ? Guid.Empty : vServer.ServerId));

        await vRows.DidNotReceive().InsertAsync(Arg.Any<ModelInstallItem>(), Arg.Any<CancellationToken>());
    }
}
