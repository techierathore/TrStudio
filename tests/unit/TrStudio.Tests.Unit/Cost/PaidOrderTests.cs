using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrStudio.Engine.Domain.Avatar;
using TrStudio.Engine.Domain.RunPod;
using TrStudio.Engine.Infrastructure.Jobs;
using TrStudio.Engine.Providers;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;
using static TrStudio.Tests.Unit.Cost.SavedResultTests;

namespace TrStudio.Tests.Unit.Cost;

/// <summary>
/// REQ-NFR-007: no second paid order by itself. The real engine on a library of its own, with pretended providers behind it: the orders are counted there and
/// the files on the disk. A full disk is the library's folder that refuses every new file.
/// </summary>
public abstract class PaidOrderKit : IDisposable
{
    private protected const string Charged = "Venice may already have charged for this order.";
    private protected const string NewPrice = "0.07";
    private protected static readonly byte[] Clip = [0, 0, 0, 24, 102, 116, 121, 112, 109, 112, 52, 50];
    private protected readonly string strFolder = DesktopEngine.NewFolder();
    private protected readonly CountingKeyProtector objKeys = new();
    private protected readonly FakeVeniceHandler objVenice = new();
    private protected readonly List<DesktopEngine> lstEngines = [];
    private protected Func<HttpRequestMessage, CancellationToken, Task>? objBefore;
    private protected Func<HttpRequestMessage, bool>? objLose;

    protected PaidOrderKit()
    {
        objVenice.Json("image/generate", $"{{\"images\":[\"{Convert.ToBase64String(VeniceTestKit.Png(64, 48))}\"]}}");
        objVenice.Json("video/queue", "{\"model\":\"test-t2v\",\"queue_id\":\"q-1\"}");
        objVenice.Json("video/complete", "{\"success\":true}");
        objVenice.Json("video/quote", $"{{\"quote\":{NewPrice}}}");
        objVenice.Json("models", $"{{\"data\":[{{\"id\":\"test-pic\",\"type\":\"image\",\"model_spec\":{{\"pricing\":{{\"generation\":{{\"usd\":{NewPrice}}}}}}}}}]}}");
    }

    private protected string Assets => Path.Combine(strFolder, "assets");

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        foreach (var vEngine in lstEngines)
        {
            vEngine.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        if (Directory.Exists(strFolder))
        {
            DiskIsFull(false);
            Directory.Delete(strFolder, true);
        }
    }

    private protected const int Tries = 2;

    private protected async Task<DesktopEngine> StartAsync(FakeVeniceHandler? aVenice = null, Action<IServiceCollection>? aMore = null)
    {
        var vOptions = new InAppJobRunnerOptions { WorkerCount = 1, RetryDelays = [.. Enumerable.Repeat(TimeSpan.FromMilliseconds(100), Tries)], StoredRetryDelay = TimeSpan.FromMilliseconds(300) };
        var vEngine = await SavedResultTests.StartAsync(strFolder, objKeys, () => new Losing(new Door(aVenice ?? objVenice, () => objBefore), () => objLose), vOptions, aMore);
        lstEngines.Add(vEngine);
        return vEngine;
    }

    private protected async Task CloseAsync(DesktopEngine aEngine)
    {
        lstEngines.Remove(aEngine);
        await aEngine.DisposeAsync();
    }

    private protected static async Task<Guid> PaidJobAsync(DesktopEngine aEngine, ProviderKind aKind, GenerationTaskType aTask, string aParams)
    {
        await aEngine.Host.Services.GetRequiredService<IRegistryRepository>().UpsertAsync(new RegistryModel
        {
            Id = "other-test", DisplayName = "Another model (test)", Task = aTask, ProviderKind = aKind, Tier = GenerationTier.Premium, ProviderModelId = "test", IsEnabled = true, IsReady = true, License = "Commercial API",
            SafetyClass = SafetyClass.SyntheticDefault,
        });
        var vJob = new GenerationJob { JobId = Guid.NewGuid(), UserId = "user-a", ModelId = "other-test", Task = aTask, Tier = GenerationTier.Premium, ParamsJson = aParams, State = JobState.Queued, CostEstimate = 0.05m, SeedUsed = 7, CreatedUtc = DateTime.UtcNow };
        await aEngine.Host.Services.GetRequiredService<IJobRepository>().InsertAsync(vJob);
        return vJob.JobId;
    }

    private protected static async Task<JsonElement> StatusAsync(DesktopEngine aEngine, Guid aJobId)
    {
        using var vClient = aEngine.Client(aEngine.SignIn(UserRole.Creator));
        return JsonDocument.Parse(await vClient.GetStringAsync($"/api/v1/jobs/{aJobId}")).RootElement.Clone();
    }

    private protected static async Task<bool> ClickAsync(DesktopEngine aEngine, Guid aJobId, string aWhat)
    {
        using var vClient = aEngine.Client(aEngine.SignIn(UserRole.Creator));
        using var vAnswer = await vClient.PostAsJsonAsync($"/api/v1/jobs/{aJobId}/{aWhat}", new { });
        return vAnswer.IsSuccessStatusCode;
    }

    private protected static string? Text(JsonElement aStatus, string aName) => aStatus.TryGetProperty(aName, out var vValue) ? vValue.GetString() : null;

    private protected static bool Is(JsonElement aStatus, string aName) => aStatus.TryGetProperty(aName, out var vValue) && vValue.ValueKind == JsonValueKind.True;

    /// <summary>TEST ONLY: the folder of the results takes no new file, as on a full disk.</summary>
    private protected void DiskIsFull(bool aIsFull) =>
        File.SetUnixFileMode(Directory.CreateDirectory(Assets).FullName, UnixFileMode.UserRead | UnixFileMode.UserExecute | (aIsFull ? 0 : UnixFileMode.UserWrite));

    /// <summary>TEST ONLY: the request arrives, and its answer is lost on the way back.</summary>
    private protected sealed class Losing(HttpMessageHandler aInner, Func<Func<HttpRequestMessage, bool>?> aIsLost) : DelegatingHandler(aInner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vAnswer = await base.SendAsync(aRequest, aCancellationToken);
            if (aIsLost()?.Invoke(aRequest) != true)
            {
                return vAnswer;
            }

            vAnswer.Dispose();
            throw new HttpRequestException(HttpRequestError.ResponseEnded, "The connection was closed before the answer arrived.");
        }
    }

    /// <summary>TEST ONLY: answers as HeyGen's published interface does and counts the orders.</summary>
    private protected sealed class PretendedHeyGen : HttpMessageHandler
    {
        public int Orders { get; private set; }

        public bool IsFileThere { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vUrl = aRequest.RequestUri!.ToString();
            if (vUrl.EndsWith("/v2/video/generate", StringComparison.Ordinal))
            {
                Orders++;
                return Task.FromResult(Json("""{"error":null,"data":{"video_id":"vid-1"}}"""));
            }

            if (vUrl.Contains("video_id=vid-1", StringComparison.Ordinal))
            {
                return Task.FromResult(Json("""{"code":100,"data":{"id":"vid-1","status":"completed","video_url":"https://files.heygen.test/vid-1.mp4","error":null}}"""));
            }

            return Task.FromResult(IsFileThere && vUrl.EndsWith("vid-1.mp4", StringComparison.Ordinal) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Clip) } : new HttpResponseMessage(HttpStatusCode.BadGateway));
        }

        private static HttpResponseMessage Json(string aBody) => new(HttpStatusCode.OK) { Content = new StringContent(aBody, Encoding.UTF8, "application/json") };
    }
}

/// <summary>REQ-NFR-007: what happens when an order cannot be fetched or its answer is lost.</summary>
public sealed class PaidOrderTests : PaidOrderKit
{
    [Fact(DisplayName = "REQ-NFR-007 a clip that cannot be fetched is asked for under its own number; then the job ends and keeps the number, and the user's click fetches the same order")]
    public async Task FetchingFails()
    {
        objVenice.Json("video/retrieve", "{\"error\":\"busy\"}", HttpStatusCode.InternalServerError);
        var vEngine = await StartAsync();
        var vJob = await JobAsync(vEngine, true);
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Failed", await vEngine.WaitForEndAsync(vJob));
        Assert.Single(objVenice.To("video/queue"));
        Assert.True(objVenice.To("video/retrieve").Count > 1);
        Assert.Equal("q-1", vEngine.Scalar($"SELECT \"ProviderRef\" FROM \"GenerationJob\" WHERE \"GenerationJobId\" = '{vJob:D}'"));
        var vStatus = await StatusAsync(vEngine, vJob);
        Assert.Equal(("Venice", true, true), (Text(vStatus, "paidTo"), Is(vStatus, "canFetchOrder"), Is(vStatus, "mayBeCharged")));
        Assert.Contains(Charged, Text(vStatus, "failureMessage"));

        // The studios list it for its owner, also after the page was left; the ordinary repeat points there instead of ordering again.
        var vListed = Assert.Single(await ListedAsync(vEngine));
        Assert.Equal((vJob, "Venice", true), (vListed.JobId, vListed.PaidTo, vListed.CanFetchOrder));
        Assert.Empty(await ListedAsync(vEngine, "user-b"));
        using (var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator)))
        {
            using var vRepeat = await vClient.PostAsync($"{ApiRoutes.GenerationLog}/{vJob}/reproduce", null);
            Assert.Equal(HttpStatusCode.BadRequest, vRepeat.StatusCode);
            Assert.Contains("fetch the same order or place a new paid order", await vRepeat.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // The click when it still does not work: the same number once more, and never a new order.
        Assert.True(await ClickAsync(vEngine, vJob, "fetch-order"));
        Assert.Equal("Failed", await vEngine.WaitForEndAsync(vJob));
        Assert.Single(objVenice.To("video/queue"));

        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        Assert.True(await ClickAsync(vEngine, vJob, "fetch-order"));
        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        Assert.Single(objVenice.To("video/queue"));
        Assert.All(objVenice.To("video/retrieve"), aRequest => Assert.Contains("q-1", aRequest.Body, StringComparison.Ordinal));
        Assert.Single(Files(strFolder, vJob));
        Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
        Assert.False(await ClickAsync(vEngine, vJob, "fetch-order"));
        Assert.Empty(await ListedAsync(vEngine));
    }

    private static async Task<List<PaidOrderView>> ListedAsync(DesktopEngine aEngine, string aUser = "user-a")
    {
        using var vClient = aEngine.Client(aEngine.SignIn(UserRole.Creator, aUser));
        return (await vClient.GetFromJsonAsync<List<PaidOrderView>>($"{ApiRoutes.Jobs}{ApiRoutes.PaidOrders}"))!;
    }

    [Theory(DisplayName = "REQ-NFR-007 when the answer to an order is lost, nothing is ordered by itself; two orders that were really placed, the second by the user's click, count twice")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheAnswerIsLost(bool aIsClip)
    {
        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        var vPath = aIsClip ? "video/queue" : "image/generate";
        var vEngine = await StartAsync();
        var vJob = await JobAsync(vEngine, aIsClip);
        objLose = aRequest => aRequest.RequestUri!.AbsolutePath.EndsWith("/" + vPath, StringComparison.Ordinal);
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Failed", await vEngine.WaitForEndAsync(vJob));
        await Task.Delay(500);
        Assert.Single(objVenice.To(vPath));
        var vStatus = await StatusAsync(vEngine, vJob);
        Assert.Equal(("Venice", false, true), (Text(vStatus, "paidTo"), Is(vStatus, "canFetchOrder"), Is(vStatus, "mayBeCharged")));
        Assert.Contains(Charged, Text(vStatus, "failureMessage"));

        // There is no number to ask for, and the click that fetches never becomes an order.
        Assert.False(await ClickAsync(vEngine, vJob, "fetch-order"));
        Assert.Equal("Failed", vEngine.StateOf(vJob));
        Assert.Single(objVenice.To(vPath));

        objLose = null;
        Assert.True(await ClickAsync(vEngine, vJob, "new-order"));
        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        Assert.Equal(2, objVenice.To(vPath).Count);
        Assert.Single(Files(strFolder, vJob));
        Assert.Equal((2L, 0.12m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
        Assert.False(await ClickAsync(vEngine, vJob, "new-order"));
        Assert.Equal(2, objVenice.To(vPath).Count);
    }

    [Fact(DisplayName = "REQ-NFR-007 an order Venice refused was not placed: it is not sent again by itself, and nothing says that it was charged")]
    public async Task Refused()
    {
        var vVenice = new FakeVeniceHandler();
        vVenice.Json("image/generate", "{\"error\":\"Too many requests.\"}", HttpStatusCode.TooManyRequests);
        var vEngine = await StartAsync(vVenice);
        var vJob = await JobAsync(vEngine, false);
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Failed", await vEngine.WaitForEndAsync(vJob));
        await Task.Delay(500);
        Assert.Single(vVenice.To("image/generate"));
        var vStatus = await StatusAsync(vEngine, vJob);
        Assert.Equal(("Venice", false, false), (Text(vStatus, "paidTo"), Is(vStatus, "canFetchOrder"), Is(vStatus, "mayBeCharged")));
        Assert.DoesNotContain("charged", Text(vStatus, "failureMessage"));
        Assert.Equal(0L, Count(vEngine, "SpendRecord", vJob));
    }

    [Fact(DisplayName = "REQ-NFR-007 a model on this Mac keeps its automatic tries, and there is no paid order to fetch or to place again")]
    public async Task OnThisMacItIsTriedAgain()
    {
        var vEngine = await StartAsync();
        var vJob = await PaidJobAsync(vEngine, ProviderKind.OnnxLocal, GenerationTaskType.TextToImage, "{\"prompt\":\"a calm sea\"}");
        await vEngine.Host.StartWorkersAsync();
        await UntilAsync(() => Count(vEngine, "GenerationLog", vJob) == Tries + 1);
        Assert.Equal("Failed", vEngine.StateOf(vJob));
        var vStatus = await StatusAsync(vEngine, vJob);
        Assert.Equal((null, false, false), (Text(vStatus, "paidTo"), Is(vStatus, "canFetchOrder"), Is(vStatus, "mayBeCharged")));
        Assert.DoesNotContain("charged", Text(vStatus, "failureMessage"));
        Assert.False(await ClickAsync(vEngine, vJob, "new-order"));
        Assert.False(await ClickAsync(vEngine, vJob, "fetch-order"));
    }
}

/// <summary>REQ-NFR-007: what has arrived is kept, and it is paid.</summary>
public sealed class PaidResultTests : PaidOrderKit
{
    [Theory(DisplayName = "REQ-NFR-007 a paid result that cannot be saved stays in memory and is saved when the disk has room again: one order, one file, one amount")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FullDisk(bool aIsClip)
    {
        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        var vEngine = await StartAsync();
        var vJob = await JobAsync(vEngine, aIsClip);
        DiskIsFull(true);
        await vEngine.Host.StartWorkersAsync();
        await UntilAsync(() => objVenice.To(aIsClip ? "video/retrieve" : "image/generate").Count > 0);

        // Longer than all the quick tries.
        await Task.Delay(3000);
        Assert.Equal("Running", vEngine.StateOf(vJob));
        Assert.Contains("could not be saved", (await StatusAsync(vEngine, vJob)).GetProperty("failureMessage").GetString());
        Assert.Empty(Files(strFolder, vJob));
        DiskIsFull(false);

        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        Assert.Single(objVenice.To(aIsClip ? "video/queue" : "image/generate"));
        Assert.Equal(aIsClip ? 1 : 0, objVenice.To("video/retrieve").Count);
        Assert.Single(Files(strFolder, vJob));
        Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
    }

    [Theory(DisplayName = "REQ-NFR-007 a paid result that is still not saved when TrStudio closes is not ordered again: the job says that it may have been charged")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClosedWithAFullDisk(bool aIsClip)
    {
        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        var vEngine = await StartAsync();
        var vJob = await JobAsync(vEngine, aIsClip);
        DiskIsFull(true);
        await vEngine.Host.StartWorkersAsync();
        await UntilAsync(() => objVenice.To(aIsClip ? "video/retrieve" : "image/generate").Count > 0);
        await Task.Delay(1000);
        await CloseAsync(vEngine);
        DiskIsFull(false);

        vEngine = await StartAsync();
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal(aIsClip ? "Succeeded" : "Failed", await vEngine.WaitForEndAsync(vJob));
        Assert.Single(objVenice.To(aIsClip ? "video/queue" : "image/generate"));
        Assert.Equal(aIsClip ? 1 : 0, Files(strFolder, vJob).Length);
        Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
        if (!aIsClip)
        {
            Assert.Contains(Charged, (await StatusAsync(vEngine, vJob)).GetProperty("failureMessage").GetString());
        }
    }

    [Theory(DisplayName = "REQ-NFR-007 what has arrived is paid and counts once, also when the user cancels then")]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task CancelledAfterTheDelivery(bool aIsClip, bool aIsDiskFull)
    {
        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        var vEngine = await StartAsync();
        var vJob = await JobAsync(vEngine, aIsClip);
        DiskIsFull(aIsDiskFull);
        await vEngine.Host.StartWorkersAsync();
        await UntilAsync(() => aIsDiskFull ? objVenice.To(aIsClip ? "video/retrieve" : "image/generate").Count > 0 : Count(vEngine, "GeneratedAsset", vJob) == 1);
        Assert.True(await ClickAsync(vEngine, vJob, "cancel"));
        await UntilAsync(() => Count(vEngine, "GenerationLog", vJob) > 0);
        DiskIsFull(false);
        await Task.Delay(1500);

        Assert.Equal("Cancelled", vEngine.StateOf(vJob));
        Assert.Single(objVenice.To(aIsClip ? "video/queue" : "image/generate"));
        Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
        Assert.Equal(aIsDiskFull ? 0 : 1, Files(strFolder, vJob).Length);
    }

    [Theory(DisplayName = "REQ-NFR-007 a result the safety check blocks was made and paid: its amount counts once")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Blocked(bool aIsClip)
    {
        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        var vSafety = Substitute.For<ISafetyPipeline>();
        vSafety.PostCheckAsync(Arg.Any<SafetyEvaluationContext>(), Arg.Any<SafetyContentSample>(), Arg.Any<CancellationToken>()).Returns(SafetyDecision.Block(default, "test", "The safety check refused this result."));
        var vEngine = await StartAsync(null, aServices => aServices.AddSingleton(vSafety));
        var vJob = await JobAsync(vEngine, aIsClip);
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Blocked", await vEngine.WaitForEndAsync(vJob));
        await Task.Delay(500);
        Assert.Single(objVenice.To(aIsClip ? "video/queue" : "image/generate"));
        Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
    }
}

/// <summary>REQ-NFR-007: two open copies of TrStudio, and the other paid services.</summary>
public sealed class PaidOrderCopiesTests : PaidOrderKit
{
    [Fact(DisplayName = "REQ-NFR-007 two open copies of TrStudio on one library start at the same moment: every waiting job is ordered by one of them only")]
    public async Task TwoCopiesStartTogether()
    {
        objBefore = (_, aStop) => Task.Delay(150, aStop);
        var (vFirst, vSecond) = (await StartAsync(), await StartAsync());
        var vJobs = new List<Guid>();
        for (var vNumber = 0; vNumber < 6; vNumber++)
        {
            vJobs.Add(await JobAsync(vFirst, false));
        }

        await Task.WhenAll(vFirst.Host.StartWorkersAsync(), vSecond.Host.StartWorkersAsync());
        foreach (var vJob in vJobs)
        {
            Assert.Equal("Succeeded", await vFirst.WaitForEndAsync(vJob));
            Assert.Single(Files(strFolder, vJob));
            Assert.Equal((1L, 1L, 0.05m, 1L), (Count(vFirst, "GeneratedAsset", vJob), Count(vFirst, "SpendRecord", vJob), Amount(vFirst, vJob), Count(vFirst, "GenerationLog", vJob)));
        }

        await Task.Delay(500);
        Assert.Equal(6, objVenice.To("image/generate").Count);
    }

    [Fact(DisplayName = "REQ-NFR-007 a second copy of TrStudio leaves a call alone that the first one is waiting for")]
    public async Task TheOtherCopysCall()
    {
        var vOpen = new TaskCompletionSource();
        objBefore = (aRequest, aStop) => aRequest.RequestUri!.AbsolutePath.EndsWith("/image/generate", StringComparison.Ordinal) ? vOpen.Task.WaitAsync(aStop) : Task.CompletedTask;
        var vFirst = await StartAsync();
        var vJob = await JobAsync(vFirst, false);
        await vFirst.Host.StartWorkersAsync();
        await UntilAsync(() => vFirst.StateOf(vJob) == "Running");
        var vSecond = await StartAsync();
        await vSecond.Host.StartWorkersAsync();
        await Task.Delay(1000);
        Assert.Equal("Running", vSecond.StateOf(vJob));
        vOpen.SetResult();

        Assert.Equal("Succeeded", await vFirst.WaitForEndAsync(vJob));
        await Task.Delay(500);
        Assert.Single(objVenice.To("image/generate"));
        Assert.Equal((1L, 1L, "succeeded"), (Count(vFirst, "SpendRecord", vJob), Count(vFirst, "GenerationLog", vJob), vFirst.Scalar($"SELECT \"Outcome\" FROM \"GenerationLog\" WHERE \"GenerationJobId\" = '{vJob:D}'")));
    }

    [Fact(DisplayName = "REQ-NFR-007 when the copy of TrStudio that waits for a clip is closed, the other one goes on with the same order")]
    public async Task TheOtherCopyGoesOn()
    {
        for (var vLook = 0; vLook < 2; vLook++)
        {
            objVenice.Json("video/retrieve", "{\"status\":\"PROCESSING\",\"average_execution_time\":1000,\"execution_duration\":500}");
        }

        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        var vFirst = await StartAsync();
        var vJob = await JobAsync(vFirst, true);
        await vFirst.Host.StartWorkersAsync();
        await UntilAsync(() => vFirst.Scalar($"SELECT \"ProviderRef\" FROM \"GenerationJob\" WHERE \"GenerationJobId\" = '{vJob:D}'") is "q-1");
        var vSecond = await StartAsync();
        await vSecond.Host.StartWorkersAsync();
        await CloseAsync(vFirst);

        Assert.Equal("Succeeded", await vSecond.WaitForEndAsync(vJob));
        Assert.Single(objVenice.To("video/queue"));
        Assert.Single(Files(strFolder, vJob));
        Assert.Equal((1L, 0.05m, 1L), (Count(vSecond, "SpendRecord", vJob), Amount(vSecond, vJob), Count(vSecond, "GenerationLog", vJob)));
    }

    [Fact(DisplayName = "REQ-NFR-007 HeyGen gets one order: a video that cannot be fetched is fetched again under its own number")]
    public async Task HeyGenIsAskedOnce()
    {
        var vHeyGen = new PretendedHeyGen();
        var vEngine = await StartAsync(null, aServices =>
        {
            aServices.AddHttpClient(HeyGenProvider.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => vHeyGen);
            aServices.AddHttpClient(HeyGenProvider.HttpClientName + "Download").ConfigurePrimaryHttpMessageHandler(() => vHeyGen);
        });
        var vSettings = vEngine.Host.Services.GetRequiredService<AvatarOptions>();
        (vSettings.HeyGenApiKey, vSettings.HeyGenAvatarId, vSettings.HeyGenVoiceId, vSettings.HeyGenPollInterval) = ("test-key", "a", "v", TimeSpan.FromMilliseconds(20));
        var vJob = await PaidJobAsync(vEngine, ProviderKind.HeyGen, GenerationTaskType.LipSync, "{\"script\":\"Good morning\"}");
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Failed", await vEngine.WaitForEndAsync(vJob));
        Assert.Equal(1, vHeyGen.Orders);
        var vStatus = await StatusAsync(vEngine, vJob);
        Assert.Equal(("HeyGen", true, true), (Text(vStatus, "paidTo"), Is(vStatus, "canFetchOrder"), Is(vStatus, "mayBeCharged")));

        vHeyGen.IsFileThere = true;
        Assert.True(await ClickAsync(vEngine, vJob, "fetch-order"));
        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        Assert.Equal(1, vHeyGen.Orders);
        Assert.Single(Files(strFolder, vJob));
        Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
    }

    [Fact(DisplayName = "REQ-NFR-007 RunPod's direct way orders nothing, because its result cannot be fetched yet: the job ends with one plain sentence, and nothing counts as charged")]
    public async Task RunPodGetsNoOrder()
    {
        var vRunPod = Substitute.For<IRunPodClient>();
        var vEngine = await StartAsync(null, aServices => aServices.AddSingleton(vRunPod));
        var vSettings = vEngine.Host.Services.GetRequiredService<RunPodOptions>();
        (vSettings.ApiKey, vSettings.EndpointId) = ("test-key", "test");
        var vJob = await PaidJobAsync(vEngine, ProviderKind.RunPod, GenerationTaskType.TextToImage, "{\"prompt\":\"a calm sea\"}");
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Failed", await vEngine.WaitForEndAsync(vJob));
        await Task.Delay(500);
        var vStatus = await StatusAsync(vEngine, vJob);
        Assert.Equal((false, false), (Is(vStatus, "canFetchOrder"), Is(vStatus, "mayBeCharged")));
        Assert.Contains("nothing was ordered and nothing costs money", Text(vStatus, "failureMessage"), StringComparison.Ordinal);
        Assert.Empty(vRunPod.ReceivedCalls().Where(aCall => aCall.GetMethodInfo().Name == nameof(IRunPodClient.SubmitAsync)));
        Assert.Empty(Files(strFolder, vJob));
        Assert.Equal(0L, Count(vEngine, "SpendRecord", vJob));
    }

    [Theory(DisplayName = "REQ-NFR-007 closed just after the provider gave the order's number: the next start follows that order and places no other")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClosedAfterTheNumber(bool aIsHeyGen)
    {
        // The number comes only after the worker's first look for it, and the app closes before the worker's next one.
        var (vHeyGen, vAsked) = (new PretendedHeyGen(), new TaskCompletionSource());
        objBefore = async (aRequest, aStop) =>
        {
            var vUrl = aRequest.RequestUri!.ToString();
            if (vUrl.EndsWith("/v2/video/generate", StringComparison.Ordinal) || vUrl.EndsWith("/video/queue", StringComparison.Ordinal))
            {
                await Task.Delay(700, aStop);
            }
            else if (vUrl.Contains("video_id=", StringComparison.Ordinal) || vUrl.EndsWith("/video/retrieve", StringComparison.Ordinal))
            {
                vAsked.TrySetResult();
                await Task.Delay(Timeout.Infinite, aStop);
            }
        };
        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        void Pretend(IServiceCollection aServices)
        {
            aServices.AddHttpClient(HeyGenProvider.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new Door(vHeyGen, () => objBefore));
            aServices.AddHttpClient(HeyGenProvider.HttpClientName + "Download").ConfigurePrimaryHttpMessageHandler(() => vHeyGen);
        }

        static void Connect(DesktopEngine aEngine)
        {
            var vSettings = aEngine.Host.Services.GetRequiredService<AvatarOptions>();
            (vSettings.HeyGenApiKey, vSettings.HeyGenAvatarId, vSettings.HeyGenVoiceId, vSettings.HeyGenPollInterval) = ("test-key", "a", "v", TimeSpan.FromMilliseconds(20));
        }

        var vEngine = await StartAsync(null, Pretend);
        Connect(vEngine);
        var vJob = aIsHeyGen ? await PaidJobAsync(vEngine, ProviderKind.HeyGen, GenerationTaskType.LipSync, "{\"script\":\"Good morning\"}") : await JobAsync(vEngine, true);
        await vEngine.Host.StartWorkersAsync();
        await vAsked.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await CloseAsync(vEngine);

        (objBefore, vHeyGen.IsFileThere) = (null, true);
        vEngine = await StartAsync(null, Pretend);
        Connect(vEngine);
        Assert.Equal(("Running", aIsHeyGen ? "vid-1" : "q-1"), (vEngine.StateOf(vJob), Reference(vEngine, vJob)));
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        Assert.Equal(1, aIsHeyGen ? vHeyGen.Orders : objVenice.To("video/queue").Count);
        Assert.Single(Files(strFolder, vJob));
        Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
    }

    [Theory(DisplayName = "REQ-NFR-007 an order the version before left as waiting, with its number: closed while it is asked for, the next start fetches that order and places no other, also when only its call number had been written")]
    [InlineData("Queued", false)]
    [InlineData("Pending", false)]
    [InlineData("Queued", true)]
    [InlineData("Pending", true)]
    public async Task ClosedWhileAnOldOrderIsAskedFor(string aState, bool aHasCallNumber)
    {
        var vAsked = new TaskCompletionSource();
        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        var vEngine = await StartAsync();
        var vJob = await JobAsync(vEngine, true);
        var vCall = await LeaveWaitingAsync(vEngine, vJob, aState, aHasCallNumber);
        objBefore = async (aRequest, aStop) =>
        {
            if (aRequest.RequestUri!.AbsolutePath.EndsWith("/video/retrieve", StringComparison.Ordinal))
            {
                vAsked.TrySetResult();
                await Task.Delay(Timeout.Infinite, aStop);
            }
        };
        await vEngine.Host.StartWorkersAsync();
        await vAsked.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await CloseAsync(vEngine);

        objBefore = null;
        vEngine = await StartAsync();
        var vAtTheStart = (vEngine.StateOf(vJob), Reference(vEngine, vJob));
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        Assert.Empty(objVenice.To("video/queue"));
        Assert.Equal(("Running", "q-1"), vAtTheStart);
        Assert.Equal(vCall, (await vEngine.Host.Services.GetRequiredService<IJobRepository>().GetAsync(vJob, "user-a"))!.CallId);
        Assert.Single(Files(strFolder, vJob));
        Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
    }

    [Fact(DisplayName = "REQ-NFR-007 an order the version before left as waiting, with its number, is asked for by one open copy of TrStudio only, and the other one places no new order")]
    public async Task OneCopyAsksForAnOldOrder()
    {
        var (vAsks, vOpen) = (0, new TaskCompletionSource());
        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        var vFirst = await StartAsync();
        var vJob = await JobAsync(vFirst, true);
        await LeaveWaitingAsync(vFirst, vJob, "Queued", false);
        objBefore = (aRequest, aStop) => aRequest.RequestUri!.AbsolutePath.EndsWith("/video/retrieve", StringComparison.Ordinal) && Interlocked.Increment(ref vAsks) > 0 ? vOpen.Task.WaitAsync(aStop) : Task.CompletedTask;
        await vFirst.Host.StartWorkersAsync();
        await UntilAsync(() => Volatile.Read(ref vAsks) == 1);
        var vSecond = await StartAsync();
        await vSecond.Host.StartWorkersAsync();
        await Task.Delay(1500);
        var vAsksOfBoth = Volatile.Read(ref vAsks);
        vOpen.SetResult();
        Assert.Equal("Succeeded", await vFirst.WaitForEndAsync(vJob));
        await Task.Delay(500);
        Assert.Empty(objVenice.To("video/queue"));
        Assert.Equal(1, vAsksOfBoth);
        Assert.Single(Files(strFolder, vJob));
        Assert.Equal((1L, 1L), (Count(vFirst, "SpendRecord", vJob), Count(vFirst, "GenerationLog", vJob)));
    }

    /// <summary>TEST ONLY: the job as the version before leaves it, waiting beside the number of its order; or as it was when only its call number had been written since.</summary>
    /// <returns>The number its call counts under.</returns>
    private static async Task<Guid> LeaveWaitingAsync(DesktopEngine aEngine, Guid aJobId, string aState, bool aHasCallNumber)
    {
        var vJobs = aEngine.Host.Services.GetRequiredService<IJobRepository>();
        var vJob = (await vJobs.GetAsync(aJobId, "user-a"))!;
        var vCall = TrStudio.Engine.Domain.Jobs.JobOutput.OldCall(vJob);
        (vJob.State, vJob.CallId) = (Enum.Parse<JobState>(aState), aHasCallNumber ? vCall : null);
        await vJobs.UpdateAsync(vJob, "user-a");
        aEngine.Execute($"UPDATE \"GenerationJob\" SET \"ProviderRef\" = 'q-1' WHERE \"GenerationJobId\" = '{aJobId:D}'");
        return vCall;
    }

    [Fact(DisplayName = "REQ-NFR-007 a job is there as waiting from its first write on: a second copy of TrStudio that starts right then takes it, and the first one does not order it again")]
    public async Task StartedBetweenTheWrites()
    {
        var vOpen = new TaskCompletionSource();
        objBefore = (aRequest, aStop) => aRequest.RequestUri!.AbsolutePath.EndsWith("/image/generate", StringComparison.Ordinal) ? vOpen.Task.WaitAsync(aStop) : Task.CompletedTask;
        DesktopEngine? vSecond = null;
        var vFirst = await StartAsync(null, aServices =>
        {
            var vReal = aServices.Last(aOne => aOne.ServiceType == typeof(IJobRepository));
            aServices.AddSingleton(aProvider => AfterTheInsert.Of(
                (IJobRepository)(vReal.ImplementationInstance ?? vReal.ImplementationFactory?.Invoke(aProvider) ?? ActivatorUtilities.CreateInstance(aProvider, vReal.ImplementationType!)),
                async aJobId =>
                {
                    vSecond = await StartAsync();
                    await vSecond.Host.StartWorkersAsync();
                    await UntilAsync(() => vSecond.StateOf(aJobId) == "Running");
                }));
        });
        await vFirst.Host.StartWorkersAsync();
        Guid vJob;
        using (var vScope = vFirst.Host.Services.CreateScope())
        {
            vJob = (await vScope.ServiceProvider.GetRequiredService<TrStudio.Engine.Domain.Jobs.IJobOrchestrator>().SubmitAsync(
                new JobSubmitRequest { ModelId = Picture, Task = GenerationTaskType.TextToImage, Tier = GenerationTier.Premium, ParamsJson = "{\"prompt\":\"a calm sea\"}" }, "user-a")).JobId;
        }

        await Task.Delay(1500);
        vOpen.SetResult();
        Assert.Equal("Succeeded", await vFirst.WaitForEndAsync(vJob));
        await Task.Delay(500);
        Assert.Single(objVenice.To("image/generate"));
        Assert.Single(Files(strFolder, vJob));
        Assert.Equal((1L, 1L), (Count(vFirst, "SpendRecord", vJob), Count(vFirst, "GenerationLog", vJob)));
    }

    [Theory(DisplayName = "REQ-UI-221 a waiting job with words of a chat is asked about once more right before it is sent: when the chat has another provider by then, nothing is ordered and it is not tried again")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AskedAgainBeforeItIsSent(bool aIsChanged)
    {
        const string cNo = "This came from a chat, and Venice is not the provider chosen in that chat. Nothing was sent.";
        var vIsChanged = false;
        var vRule = Substitute.For<TrStudio.Engine.Domain.Chat.IChatReachRule>();
        vRule.RefusalAsync(null!, null, null!).ReturnsForAnyArgs(_ => vIsChanged ? cNo : null);
        var vEngine = await StartAsync(null, aServices => aServices.AddSingleton(vRule));
        Guid vJob;
        using (var vScope = vEngine.Host.Services.CreateScope())
        {
            vJob = (await vScope.ServiceProvider.GetRequiredService<TrStudio.Engine.Domain.Jobs.IJobOrchestrator>().SubmitAsync(
                new JobSubmitRequest { ModelId = Picture, Task = GenerationTaskType.TextToImage, Tier = GenerationTier.Premium, ParamsJson = TrStudio.Models.Contracts.ChatMaterial.With("{\"prompt\":\"a calm sea\"}", Guid.NewGuid()) }, "user-a")).JobId;
        }

        vIsChanged = aIsChanged;
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal(aIsChanged ? "Failed" : "Succeeded", await vEngine.WaitForEndAsync(vJob));
        await Task.Delay(aIsChanged ? 1000 : 0);
        Assert.Equal(aIsChanged ? 0 : 1, objVenice.To("image/generate").Count);
        Assert.Equal(aIsChanged ? 0L : 1L, Count(vEngine, "SpendRecord", vJob));
        if (aIsChanged)
        {
            var vStatus = await StatusAsync(vEngine, vJob);
            Assert.Equal((cNo, false, false), (Text(vStatus, "failureMessage"), Is(vStatus, "mayBeCharged"), Is(vStatus, "canFetchOrder")));
        }
    }

    [Fact(DisplayName = "REQ-NFR-007 cancelled after the delivery and closed before the next look: the next start counts the amount once, and the start after it nothing more")]
    public async Task CancelledAndClosed()
    {
        var vEngine = await StartAsync();
        var vJob = await JobAsync(vEngine, false);
        await vEngine.Host.StartWorkersAsync();
        await UntilAsync(() => Count(vEngine, "GeneratedAsset", vJob) == 1);
        await CloseAsync(vEngine);

        // Nobody looks at the job here: its workers never start, as when the app closes at once after the click.
        vEngine = await StartAsync();
        Assert.Equal("Running", vEngine.StateOf(vJob));
        Assert.True(await ClickAsync(vEngine, vJob, "cancel"));
        await CloseAsync(vEngine);
        for (var vStart = 0; vStart < 2; vStart++)
        {
            vEngine = await StartAsync();
            await vEngine.Host.StartWorkersAsync();
            await Task.Delay(1500);
            Assert.Equal("Cancelled", vEngine.StateOf(vJob));
            Assert.Equal((1L, 0.05m, 1L), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob), Count(vEngine, "GenerationLog", vJob)));
            await CloseAsync(vEngine);
        }

        Assert.Single(objVenice.To("image/generate"));
    }

    /// <summary>TEST ONLY: the real library; something happens between the insert of a job and whatever the engine does next.</summary>
    public class AfterTheInsert : System.Reflection.DispatchProxy
    {
        private IJobRepository objReal = null!;
        private Func<Guid, Task> objThen = null!;

        public static IJobRepository Of(IJobRepository aReal, Func<Guid, Task> aThen)
        {
            var vProxy = Create<IJobRepository, AfterTheInsert>();
            (((AfterTheInsert)(object)vProxy).objReal, ((AfterTheInsert)(object)vProxy).objThen) = (aReal, aThen);
            return vProxy;
        }

        protected override object? Invoke(System.Reflection.MethodInfo? aMethod, object?[]? aValues)
        {
            var vAnswer = aMethod!.Invoke(objReal, aValues);
            return aMethod.Name != nameof(IJobRepository.InsertAsync) ? vAnswer : ThenAsync((Task)vAnswer!, ((GenerationJob)aValues![0]!).JobId);
        }

        private async Task ThenAsync(Task aInsert, Guid aJobId)
        {
            await aInsert;
            await objThen(aJobId);
        }
    }
}
