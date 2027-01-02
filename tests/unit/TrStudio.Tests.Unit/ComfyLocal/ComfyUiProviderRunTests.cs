using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Image;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Providers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;

namespace TrStudio.Tests.Unit.ComfyLocal;

/// <summary>
/// The local ComfyUI provider against a fake ComfyUI that replays recorded answers: a picture, a clip, an execution error,
/// a refusal with node errors, a busy queue that frees up, and two jobs at once.
/// </summary>
public class ComfyUiProviderRunTests : IDisposable
{
    private const string Graph = """
        {"6":{"class_type":"CLIPTextEncode","inputs":{"text":"x"}},
         "73":{"class_type":"RandomNoise","inputs":{"noise_seed":1}},
         "66":{"class_type":"EmptyFlux2LatentImage","inputs":{"width":1024,"height":1024,"batch_size":1}},
         "55":{"class_type":"Wan22ImageToVideoLatent","inputs":{"width":1280,"height":704,"length":121,"batch_size":1}},
         "56":{"class_type":"LoadImage","inputs":{"image":"example.png"}},
         "9":{"class_type":"SaveImage","inputs":{"images":["6",0]}}}
        """;

    private readonly IRegistryRepository objRegistry = Substitute.For<IRegistryRepository>();
    private readonly IComfyWorkflowRepository objWorkflows = Substitute.For<IComfyWorkflowRepository>();
    private readonly IAssetRepository objAssets = Substitute.For<IAssetRepository>();
    private readonly IAssetStorage objStorage = Substitute.For<IAssetStorage>();
    private readonly ComfyUiOptions objOptions = new() { BaseUrl = "http://127.0.0.1:8188" };
    private readonly ProviderCallMetricsStore objMetrics = new();
    private readonly FakeComfy objComfy = new();
    private readonly string objTemp = Path.Combine(Path.GetTempPath(), "trstudio-comfy-" + Guid.NewGuid().ToString("N"));
    private readonly List<GeneratedAsset> objInserted = new();

    public ComfyUiProviderRunTests()
    {
        Directory.CreateDirectory(objTemp);
        objAssets.InsertAsync(Arg.Do<GeneratedAsset>(aAsset => objInserted.Add(aAsset)), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        objStorage.SaveAsync(Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>())
            .Returns(aCall => Task.FromResult(Path.Combine(objTemp, Guid.NewGuid().ToString("N") + Path.GetExtension((string)aCall[0]))));
    }

    public void Dispose() => Directory.Delete(objTemp, true);

    private ComfyUiProvider CreateProvider(ComfyRunGate? aGate = null, Func<DateTime>? aClock = null, RunPodComputerService? aRunPod = null, IAssetStorage? aStorage = null)
        => new(
            objRegistry,
            objWorkflows,
            new ComfyGraphBuilder(),
            new ComfyDependencyScanner(new ComfyWorkflowParser()),
            objOptions,
            objComfy,
            NullLogger<ComfyUiProvider>.Instance,
            new ComfyAssetIo(objAssets, aStorage ?? objStorage, Substitute.For<IImageProcessor>()),
            null,
            objMetrics,
            aGate ?? new ComfyRunGate(),
            aRunPod: aRunPod)
        {
            UtcNow = aClock ?? (() => DateTime.UtcNow),
            PollInterval = TimeSpan.FromMilliseconds(10),
            QueuePollInterval = TimeSpan.FromMilliseconds(10),
            MemorySampleInterval = TimeSpan.FromMilliseconds(10)
        };

    private void SeedModel(string aModelId, params object[] aSpecs)
    {
        var vVersionId = Guid.NewGuid();
        objRegistry.GetAsync(aModelId, Arg.Any<CancellationToken>())
            .Returns(new RegistryModel { Id = aModelId, ProviderKind = ProviderKind.ComfyUi, WorkflowRef = vVersionId.ToString() });
        objWorkflows.GetVersionAsync(vVersionId, Arg.Any<CancellationToken>())
            .Returns(new ComfyWorkflowVersion { VersionId = vVersionId, GraphJson = Graph, MappedParamsJson = JsonSerializer.Serialize(aSpecs, new JsonSerializerOptions(JsonSerializerDefaults.Web)) });
    }

    private static object Spec(string aKey, string aType, string aNodeInput, bool aRequired = false)
        => new { key = aKey, type = aType, required = aRequired, nodeInput = aNodeInput };

    private static GenerationJob Job(string aModelId, GenerationTaskType aTask, object? aParams = null) => new()
    {
        JobId = Guid.NewGuid(),
        UserId = "user-1",
        ModelId = aModelId,
        Task = aTask,
        Tier = GenerationTier.Fast,
        ParamsJson = JsonSerializer.Serialize(aParams ?? new { }),
        CreatedUtc = DateTime.UtcNow
    };

    private static async Task<JobStatus> WaitDoneAsync(ComfyUiProvider aProvider, Guid aJobId)
    {
        var vLimit = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < vLimit)
        {
            var vStatus = await aProvider.GetStatusAsync(aJobId, CancellationToken.None);
            if (vStatus.State is JobState.Succeeded or JobState.Failed)
            {
                return vStatus;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("The job did not finish.");
    }

    private static ComfyServerContext RentedCard() => new(Guid.NewGuid(), "Card", "https://card.test", "", "", RunPodPodId: "pod1");

    [Fact]
    public async Task REQ_FN_169_ScopedVideo_OutlastsLocalDeadline_RenewsOnlyItsCard_AndSavesOnce()
    {
        var vStart = new DateTime(2026, 12, 23, 1, 0, 0, DateTimeKind.Utc); // whole seconds: SQLite keeps milliseconds only
        var vNow = vStart;
        var vConnectionString = $"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared;Pooling=False";
        using var vDb = new SqliteConnection(vConnectionString);
        vDb.Open();
        await vDb.ExecuteAsync("""
            CREATE TABLE RunPodComputer (PodId TEXT, LastUsedUtc TEXT, EndedUtc TEXT);
            INSERT INTO RunPodComputer (PodId) VALUES ('pod1'), ('other');
            """);
        var vFactory = Substitute.For<IDbConnectionFactory>();
        vFactory.CreateOpenConnectionAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            var vConnection = new SqliteConnection(vConnectionString);
            vConnection.Open();
            return Task.FromResult<System.Data.IDbConnection>(vConnection);
        });
        var vPods = new RunPodComputerService(Substitute.For<IRunPodPodApi>(), vFactory, Substitute.For<IAppSettingStore>(),
            objComfy, NullLogger<RunPodComputerService>.Instance) { UtcNow = () => vNow };
        objOptions.JobTimeoutMinutes = 1;
        objComfy.PromptIds.Enqueue("clip");
        objComfy.QueueJson = () => objComfy.PromptBodies.Count == 0 ? "{}" : vNow == vStart.AddMinutes(1)
            ? """{"queue_pending":[[0,"clip",{}]]}"""
            : """{"queue_running":[[0,"clip",{}]]}""";
        objComfy.HistoryJson = aRead =>
        {
            vNow = vStart.AddMinutes(aRead);
            return aRead switch
            {
                2 => throw new HttpRequestException("temporary failure"),
                29 => HistoryOf("clip", "running", "{}"),
                30 => HistoryOf("clip", "success", """{"9":{"videos":[{"filename":"clip.mp4","type":"output"}]}}"""),
                _ => "{}"
            };
        };
        objComfy.Files["clip.mp4"] = [0, 0, 0, 24, 102, 116, 121, 112];
        var vProvider = CreateProvider(aClock: () => vNow, aRunPod: vPods);
        var vRuns = new ComfyTestRunService(new ComfyParamMapper(new ComfyWorkflowParser()), vProvider, objOptions, NullLogger<ComfyTestRunService>.Instance);
        ComfyTestRunState vRun;
        using (ComfyServerScope.Enter(RentedCard()))
        {
            vRun = await vRuns.StartAsync(new ComfyTestRunRequest { WorkflowJson = Graph, Purpose = "video" }, "user-1");
        }

        await WaitDoneAsync(vProvider, vRun.RunId);
        var vEnd = vRuns.Get(vRun.RunId, "user-1")!;
        Assert.Equal("succeeded", vEnd.State);
        Assert.Equal("video", vEnd.ResultKind);
        Assert.Single(objComfy.PromptBodies);
        Assert.Single(objInserted);
        Assert.Equal(vStart.AddMinutes(29), await vDb.QuerySingleAsync<DateTime>("SELECT LastUsedUtc FROM RunPodComputer WHERE PodId='pod1'"));
        Assert.Equal(1, await vDb.ExecuteScalarAsync<int>("SELECT count(*) FROM RunPodComputer WHERE LastUsedUtc IS NOT NULL"));
    }

    [Fact]
    public async Task REQ_FN_169_UnrelatedQueueAndMissingHistory_DoNotKeepARentalAlive()
    {
        var vNow = DateTime.UtcNow;
        var vProvider = CreateProvider(aClock: () => vNow);
        using var vScope = ComfyServerScope.Enter(RentedCard());
        objComfy.QueueJson = () => """{"queue_running":[[1,"other",{"text":"gone"}]],"queue_pending":[[2,"gone-too"]]}""";
        Assert.False(await vProvider.ResumeAsync(Job("vid", GenerationTaskType.TextToVideo), "gone", CancellationToken.None));
        objComfy.QueueJson = () => objComfy.PromptBodies.Count == 0 ? "{}" : """{"queue_running":[[1,"other",{"text":"gone"}]]}""";
        objComfy.PromptIds.Enqueue("gone");
        objComfy.HistoryJson = _ =>
        {
            vNow = vNow.AddMinutes(1);
            return """{"other":{"status":{"status_str":"running"}}}""";
        };
        var vId = vProvider.SubmitGraph(Job("vid", GenerationTaskType.TextToVideo), Graph, []);
        var vEnd = await WaitDoneAsync(vProvider, vId);
        Assert.Equal(JobState.Failed, vEnd.State);
        Assert.Contains("queue or history", vEnd.FailureMessage);
        Assert.Empty(objInserted);
    }

    [Fact]
    public async Task REQ_FN_169_ResumedRental_ExecutionErrorOverridesAStillBusyQueue()
    {
        var vProvider = CreateProvider();
        using var vScope = ComfyServerScope.Enter(RentedCard());
        objComfy.QueueJson = () => """{"queue_running":[[0,"clip"]]}""";
        objComfy.HistoryJson = aRead => aRead == 1 ? "{}" : HistoryOf("clip", "error", "{}",
            """["execution_error",{"node_type":"Sampler","exception_message":"out of memory"}]""");
        var vJob = Job("vid", GenerationTaskType.TextToVideo);
        Assert.True(await vProvider.ResumeAsync(vJob, "clip", CancellationToken.None));
        var vEnd = await WaitDoneAsync(vProvider, vJob.JobId);
        Assert.Equal(JobState.Failed, vEnd.State);
        Assert.Contains("out of memory", vEnd.FailureMessage);
        Assert.Empty(objComfy.PromptBodies);
        Assert.Single(objComfy.Requests, aPath => aPath == "GET /queue");
    }

    [Fact]
    public async Task REQ_FN_169_LocalJobsStillRespectTheConfiguredDeadline()
    {
        var vNow = DateTime.UtcNow;
        objOptions.JobTimeoutMinutes = 1;
        objComfy.PromptIds.Enqueue("local");
        objComfy.HistoryJson = _ =>
        {
            vNow = vNow.AddMinutes(2);
            return "{}";
        };
        var vProvider = CreateProvider(aClock: () => vNow);
        var vId = vProvider.SubmitGraph(Job("vid", GenerationTaskType.TextToVideo), Graph, []);
        var vEnd = await WaitDoneAsync(vProvider, vId);
        Assert.Equal(JobState.Failed, vEnd.State);
        Assert.Contains("did not finish within", vEnd.FailureMessage);
        Assert.Single(objComfy.Requests, aPath => aPath == "GET /queue");
    }

    [Fact]
    public async Task APictureJob_Succeeds_StoresTheOutput_AndRecordsTheCall()
    {
        SeedModel("pic", Spec("prompt", "text", "6.text", true), Spec("seed", "int", "73.noise_seed"), Spec("width", "int", "66.width"), Spec("height", "int", "66.height"));
        objComfy.Queue = () => (0, 0);
        objComfy.Memory = new Queue<(double Used, double Vram)>(new[] { (30.0, 10.0), (52.5, 20.0), (41.0, 12.0) });
        objComfy.PromptIds.Enqueue("p1");
        objComfy.History["p1"] = HistoryOf("p1", "success", """{"9":{"images":[{"filename":"a_00001_.png","subfolder":"","type":"output"}]}}""");
        objComfy.Files["a_00001_.png"] = new byte[] { 1, 2, 3, 4 };
        var vProvider = CreateProvider();
        var vJob = Job("pic", GenerationTaskType.TextToImage, new { prompt = "a red fox", seed = 77, width = 832, height = "1216" });

        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        var vStatus = await WaitDoneAsync(vProvider, vJob.JobId);

        Assert.Equal(JobState.Succeeded, vStatus.State);
        var vResult = await vProvider.GetResultAsync(vJob.JobId, CancellationToken.None);
        Assert.Equal("image", vResult.Kind);
        Assert.Single(objInserted);
        Assert.Equal(vJob.JobId, objInserted[0].JobId);
        Assert.Equal("image", objInserted[0].Kind);
        Assert.Equal(0m, await vProvider.EstimateCostAsync(vJob, CancellationToken.None));

        // The graph that went to ComfyUI carries the job's values, typed by the mapping.
        var vSent = JsonNode.Parse(objComfy.PromptBodies.Single())!["prompt"]!;
        Assert.Equal("a red fox", vSent["6"]!["inputs"]!["text"]!.ToString());
        Assert.Equal(77, vSent["73"]!["inputs"]!["noise_seed"]!.GetValue<int>());
        Assert.Equal(832, vSent["66"]!["inputs"]!["width"]!.GetValue<int>());
        Assert.Equal(1216, vSent["66"]!["inputs"]!["height"]!.GetValue<int>());

        // The call record: when it went, when the answer came, and the peak memory seen while it ran.
        var vMetrics = objMetrics.Get(vJob.JobId)!;
        Assert.NotNull(vMetrics.RequestSentUtc);
        Assert.True(vMetrics.AnswerReceivedUtc >= vMetrics.RequestSentUtc);
        Assert.True(vMetrics.PeakMemoryGb >= 41m, $"peak was {vMetrics.PeakMemoryGb}");
        Assert.True(vMetrics.BytesReceived == 4 && vMetrics.BytesSent > 0);
        Assert.Equal("p1", vProvider.GetProviderRef(vJob.JobId));
    }

    [Fact]
    public async Task AVideoJob_UploadsTheStartPicture_AndStoresTheClipAsVideo()
    {
        var vPicture = Path.Combine(objTemp, "start.png");
        await File.WriteAllBytesAsync(vPicture, new byte[] { 9, 9, 9 });
        var vAssetId = Guid.NewGuid();
        objAssets.GetAsync(vAssetId, "user-1", Arg.Any<CancellationToken>()).Returns(new GeneratedAsset { AssetId = vAssetId, UserId = "user-1", StoragePath = vPicture });
        SeedModel("vid", Spec("prompt", "text", "6.text", true), Spec("length", "int", "55.length"), Spec(ComfyPurpose.StartPictureKey, "image", "56.image", true));
        objComfy.Queue = () => (0, 0);
        objComfy.PromptIds.Enqueue("v1");
        objComfy.UploadName = "trstudio-start.png";
        // SaveVideo shows up under "images" with animated true.
        objComfy.History["v1"] = HistoryOf("v1", "success", """{"58":{"images":[{"filename":"TrStudio_00001_.mp4","subfolder":"video","type":"output"}],"animated":[true]}}""");
        objComfy.Files["TrStudio_00001_.mp4"] = new byte[] { 0, 0, 0, 24, 102, 116, 121, 112 };
        var vProvider = CreateProvider();
        var vJob = Job("vid", GenerationTaskType.ImageToVideo, new { prompt = "she walks", length = 49, sourceAssetId = vAssetId });

        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        var vStatus = await WaitDoneAsync(vProvider, vJob.JobId);

        Assert.Equal(JobState.Succeeded, vStatus.State);
        Assert.Equal("video", (await vProvider.GetResultAsync(vJob.JobId, CancellationToken.None)).Kind);
        Assert.EndsWith(".mp4", objInserted.Single().StoragePath);

        // The picture was uploaded with overwrite on and its ComfyUI name is in the LoadImage input.
        var vUpload = Assert.Single(objComfy.Uploads);
        Assert.Matches("name=\"?overwrite\"?\\r\\n\\r\\ntrue", vUpload);
        Assert.Matches("name=\"?image\"?; filename=", vUpload);
        var vSent = JsonNode.Parse(objComfy.PromptBodies.Single())!["prompt"]!;
        Assert.Equal("trstudio-start.png", vSent["56"]!["inputs"]!["image"]!.ToString());
        Assert.Equal(49, vSent["55"]!["inputs"]!["length"]!.GetValue<int>());
        Assert.Contains("subfolder=video", objComfy.Requests.Single(aRequest => aRequest.Contains("/view")));
    }

    [Fact]
    public async Task AMissingRequiredPicture_FailsInPlainWords_WithoutSendingAnything()
    {
        SeedModel("vid", Spec(ComfyPurpose.StartPictureKey, "image", "56.image", true));
        objComfy.Queue = () => (0, 0);
        var vProvider = CreateProvider();
        var vJob = Job("vid", GenerationTaskType.ImageToVideo, new { prompt = "x" });

        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        var vStatus = await WaitDoneAsync(vProvider, vJob.JobId);

        Assert.Equal(JobState.Failed, vStatus.State);
        Assert.Contains("needs a picture", vStatus.FailureMessage);
        Assert.Empty(objComfy.PromptBodies);
    }

    [Fact]
    public async Task AnExecutionError_BecomesAPlainMessage_NamingTheNodeAndTheReason()
    {
        SeedModel("pic");
        objComfy.Queue = () => (0, 0);
        objComfy.PromptIds.Enqueue("e1");
        objComfy.History["e1"] = HistoryOf("e1", "error", "{}",
            """["execution_error",{"node_id":"38","node_type":"CLIPLoader","exception_message":"Trying to convert Float8_e4m3fn to the MPS framework but it does not exist","exception_type":"TypeError"}]""");
        var vProvider = CreateProvider();
        var vJob = Job("pic", GenerationTaskType.TextToImage);

        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        var vStatus = await WaitDoneAsync(vProvider, vJob.JobId);

        Assert.Equal(JobState.Failed, vStatus.State);
        Assert.Contains("CLIPLoader", vStatus.FailureMessage);
        Assert.Contains("node 38", vStatus.FailureMessage);
        Assert.Contains("Float8_e4m3fn", vStatus.FailureMessage);
        Assert.Empty(objInserted);
    }

    [Fact]
    public async Task ARefusal_WithNodeErrors_NamesTheNodeAndTheInput()
    {
        SeedModel("pic");
        objComfy.Queue = () => (0, 0);
        objComfy.RefusePrompt = """
            {"error":{"type":"prompt_outputs_failed_validation","message":"Prompt outputs failed validation","details":"","extra_info":{}},
             "node_errors":{"71":{"errors":[{"type":"value_not_in_list","message":"Value not in list","details":"clip_name: 'umt5_xxl_fp8.safetensors' not in ['umt5_xxl_fp16.safetensors']","extra_info":{"input_name":"clip_name","input_config":null,"received_value":"umt5_xxl_fp8.safetensors"}}],"dependent_outputs":["9"],"class_type":"CLIPLoader"}}}
            """;
        var vProvider = CreateProvider();
        var vJob = Job("pic", GenerationTaskType.TextToImage);

        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        var vStatus = await WaitDoneAsync(vProvider, vJob.JobId);

        Assert.Equal(JobState.Failed, vStatus.State);
        Assert.Contains("CLIPLoader (node 71)", vStatus.FailureMessage);
        Assert.Contains("input 'clip_name'", vStatus.FailureMessage);
        Assert.Contains("umt5_xxl_fp16.safetensors", vStatus.FailureMessage);
    }

    [Fact]
    public async Task ABusyQueue_IsWaitedOut_BeforeAnythingIsSent()
    {
        SeedModel("pic");
        var vQueueReads = 0;
        objComfy.Queue = () => ++vQueueReads <= 3 ? (1, 1) : (0, 0);
        objComfy.PromptIds.Enqueue("b1");
        objComfy.History["b1"] = HistoryOf("b1", "success", """{"9":{"images":[{"filename":"b.png","subfolder":"","type":"output"}]}}""");
        objComfy.Files["b.png"] = new byte[] { 1 };
        var vProvider = CreateProvider();
        var vJob = Job("pic", GenerationTaskType.TextToImage);

        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        string? vNote = null;
        var vLimit = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < vLimit && vNote != ComfyUiProvider.BusyNote)
        {
            vNote = vProvider.GetNote(vJob.JobId);
            await Task.Delay(1);
        }

        Assert.Equal("Waiting: ComfyUI is busy with another job", vNote);
        var vStatus = await WaitDoneAsync(vProvider, vJob.JobId);

        Assert.Equal(JobState.Succeeded, vStatus.State);
        Assert.True(vQueueReads >= 4, "the queue was read until it was empty");
        Assert.Single(objComfy.PromptBodies);
    }

    [Fact]
    public async Task TwoJobsAtOnce_RunOneAfterTheOther()
    {
        SeedModel("pic");
        objComfy.Queue = () => (0, 0);
        objComfy.PromptIds.Enqueue("t1");
        objComfy.PromptIds.Enqueue("t2");
        foreach (var vId in new[] { "t1", "t2" })
        {
            objComfy.History[vId] = HistoryOf(vId, "success", "{\"9\":{\"images\":[{\"filename\":\"" + vId + ".png\",\"subfolder\":\"\",\"type\":\"output\"}]}}");
            objComfy.Files[vId + ".png"] = new byte[] { 5 };
        }

        objComfy.SlowDownloads = true;
        var vProvider = CreateProvider();
        var vFirst = Job("pic", GenerationTaskType.TextToImage);
        var vSecond = Job("pic", GenerationTaskType.TextToImage);

        await vProvider.SubmitAsync(vFirst, CancellationToken.None);
        await vProvider.SubmitAsync(vSecond, CancellationToken.None);
        var vStatuses = await Task.WhenAll(WaitDoneAsync(vProvider, vFirst.JobId), WaitDoneAsync(vProvider, vSecond.JobId));

        Assert.All(vStatuses, aStatus => Assert.Equal(JobState.Succeeded, aStatus.State));
        Assert.Equal(2, objComfy.PromptBodies.Count);
        Assert.Equal(1, objComfy.MostJobsAtOnce);
    }

    [Fact]
    public async Task AJobComfyUiStillHas_IsFollowedAfterARestart_AndAnUnknownOneAsksForAResend()
    {
        SeedModel("pic");
        var vProvider = CreateProvider();
        var vJob = Job("pic", GenerationTaskType.TextToImage);

        // Nothing known about the job and ComfyUI idle: it must be sent again.
        objComfy.Queue = () => (0, 0);
        Assert.False(await vProvider.ResumeAsync(vJob, "gone", CancellationToken.None));
        var vLost = await vProvider.GetStatusAsync(vJob.JobId, CancellationToken.None);
        Assert.Equal(JobState.Failed, vLost.State);
        Assert.Contains("lost track", vLost.FailureMessage);

        // ComfyUI already finished it while the app was closed.
        objComfy.History["done1"] = HistoryOf("done1", "success", """{"9":{"images":[{"filename":"d.png","subfolder":"","type":"output"}]}}""");
        objComfy.Files["d.png"] = new byte[] { 7, 7 };
        objComfy.Immediate.Add("done1");
        Assert.True(await vProvider.ResumeAsync(vJob, "done1", CancellationToken.None));
        var vStatus = await WaitDoneAsync(vProvider, vJob.JobId);

        Assert.Equal(JobState.Succeeded, vStatus.State);
        Assert.Equal("image", (await vProvider.GetResultAsync(vJob.JobId, CancellationToken.None)).Kind);
        Assert.Empty(objComfy.PromptBodies);
    }

    [Fact]
    public async Task ComfyUiNotReachable_FailsWithAPlainMessage()
    {
        SeedModel("pic");
        objComfy.Unreachable = true;
        var vProvider = CreateProvider();
        var vJob = Job("pic", GenerationTaskType.TextToImage);

        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        var vStatus = await WaitDoneAsync(vProvider, vJob.JobId);

        Assert.Equal(JobState.Failed, vStatus.State);
        Assert.Contains("not reachable", vStatus.FailureMessage);
    }

    /// <summary>REQ-NFR-007: of a run with two files one could not be fetched. The stored one stays as it is, only the missing one is fetched, and the run is not sent again.</summary>
    [Fact(DisplayName = "REQ-NFR-007 a ComfyUI run that was saved in part keeps its stored file as it is and fetches only the missing one")]
    public async Task OnlyTheMissingFileIsFetched()
    {
        SeedModel("pic", Spec("prompt", "string", "6.text"));
        var vStorage = new LocalAssetStorage(new ConfigurationBuilder().AddInMemoryCollection([new("Storage:AssetsRoot", objTemp)]).Build());
        var vProvider = CreateProvider(aStorage: vStorage);
        objComfy.PromptIds.Enqueue("two");
        objComfy.Immediate.Add("two");
        objComfy.History["two"] = HistoryOf("two", "success", """{"9":{"images":[{"filename":"a.png","subfolder":"","type":"output"},{"filename":"b.png","subfolder":"","type":"output"}]}}""");
        objComfy.Files["a.png"] = [1, 1, 1];
        var vJob = Job("pic", GenerationTaskType.TextToImage, new { prompt = "a calm sea" });
        vJob.CallId = Guid.NewGuid();

        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        Assert.Equal(JobState.Failed, (await WaitDoneAsync(vProvider, vJob.JobId)).State);
        var vFirst = Assert.Single(Directory.GetFiles(objTemp, "*of2.png", SearchOption.AllDirectories));
        var vWritten = File.GetLastWriteTimeUtc(vFirst);

        // ComfyUI would give other bytes for the first file now: it is not asked for it.
        objComfy.Files["a.png"] = [9, 9, 9];
        objComfy.Files["b.png"] = [2, 2, 2];
        Assert.True(await vProvider.ResumeAsync(vJob, vProvider.GetProviderRef(vJob.JobId)!, CancellationToken.None));
        Assert.Equal(JobState.Succeeded, (await WaitDoneAsync(vProvider, vJob.JobId)).State);
        Assert.Equal((1, 1, 2), (objComfy.PromptBodies.Count, objComfy.Requests.Count(aRequest => aRequest.Contains("a.png", StringComparison.Ordinal)), objComfy.Requests.Count(aRequest => aRequest.Contains("b.png", StringComparison.Ordinal))));
        Assert.Equal([[1, 1, 1], [2, 2, 2]], Directory.GetFiles(objTemp, "*of2.png", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(File.ReadAllBytes));
        Assert.Equal(vWritten, File.GetLastWriteTimeUtc(vFirst));
        Assert.Equal(2, objInserted.Count);
    }

    private static string HistoryOf(string aId, string aStatus, string aOutputs, string? aMessage = null)
        => "{\"" + aId + "\":{\"outputs\":" + aOutputs + ",\"status\":{\"status_str\":\"" + aStatus + "\",\"completed\":" + (aStatus == "success" ? "true" : "false") + ",\"messages\":[" + (aMessage ?? string.Empty) + "]}}}";

    /// <summary>A fake ComfyUI: routes the REST calls the provider makes and records them.</summary>
    private sealed class FakeComfy : HttpMessageHandler, IHttpClientFactory
    {
        private readonly object objLock = new();
        private int objActive;
        private int objHistoryReads;

        public Func<(int Running, int Pending)> Queue { get; set; } = () => (0, 0);
        public Func<string>? QueueJson { get; set; }
        public Func<int, string>? HistoryJson { get; set; }
        public Queue<(double Used, double Vram)> Memory { get; set; } = new(new[] { (20.0, 5.0) });
        public Queue<string> PromptIds { get; } = new();
        public Dictionary<string, string> History { get; } = new();
        public Dictionary<string, byte[]> Files { get; } = new();
        public HashSet<string> Immediate { get; } = new();
        public string? RefusePrompt { get; set; }
        public string UploadName { get; set; } = "up.png";
        public bool SlowDownloads { get; set; }
        public bool Unreachable { get; set; }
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
            if (Unreachable)
            {
                throw new HttpRequestException("connection refused");
            }

            var vPath = aRequest.RequestUri!.PathAndQuery;
            RequestQueue.Enqueue(aRequest.Method + " " + vPath);

            if (vPath.StartsWith("/queue", StringComparison.Ordinal))
            {
                if (QueueJson is not null)
                {
                    return Json(QueueJson());
                }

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

                // Most answers say "not yet", as ComfyUI does while the job runs (the memory sampler gets several turns).
                if (HistoryJson is not null)
                {
                    return Json(HistoryJson(vReads));
                }

                return Json((vReads % 8 != 0 && !Immediate.Contains(vId)) || !History.TryGetValue(vId, out var vEntry) ? "{}" : vEntry);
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

                return Files.TryGetValue(vName, out var vFile) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(vFile) } : new HttpResponseMessage(HttpStatusCode.BadGateway);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string aBody)
            => new(HttpStatusCode.OK) { Content = new StringContent(aBody, Encoding.UTF8, "application/json") };
    }
}
