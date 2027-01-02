using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.RunPod;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;
using static TrStudio.Tests.Unit.Cost.SavedResultTests;

namespace TrStudio.Tests.Unit.Cost;

/// <summary>
/// REQ-NFR-007: a library as the version before leaves it when it is closed while it works. Its jobs carry no call number, and its files are named after the
/// job alone. What it has is finished; nothing paid is ordered while a job is brought home.
/// </summary>
public sealed class OlderLibraryTests : PaidOrderKit
{
    private const string StandIn = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";
    private static readonly DateTime Sent = new(2026, 12, 31, 10, 20, 30, DateTimeKind.Utc);

    private string Under(string aFolder, string aName)
    {
        var vPath = Path.Combine(Assets, "user-a", aFolder, aName);
        Directory.CreateDirectory(Path.GetDirectoryName(vPath)!);
        return vPath;
    }

    private string Store(string aFolder, string aName, byte[] aBytes)
    {
        var vPath = Under(aFolder, aName);
        File.WriteAllBytes(vPath, aBytes);
        return vPath;
    }

    private static async Task<Guid> ListAsync(DesktopEngine aEngine, Guid aJob, string aPath, Guid? aId = null)
    {
        var vId = aId ?? Guid.NewGuid();
        await aEngine.Host.Services.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset { AssetId = vId, JobId = aJob, UserId = "user-a", Kind = "image", StoragePath = aPath, ModelId = Picture, CreatedUtc = Sent });
        return vId;
    }

    /// <summary>Closes the library with its jobs as the version before writes them: no call number, no copy, and the provider's number where that version kept one.</summary>
    private async Task LeaveAsync(DesktopEngine aEngine, string aState, string? aReference, params Guid[] aJobs)
    {
        foreach (var vJob in aJobs)
        {
            aEngine.Execute($"UPDATE \"GenerationJob\" SET \"State\" = '{aState}', \"StartedUtc\" = {(aState == "Running" ? "'2026-12-31 10:20:30'" : "NULL")}, \"ProviderRef\" = {(aReference is null ? "NULL" : $"'{aReference}'")} WHERE \"GenerationJobId\" = '{vJob:D}'");
        }

        aEngine.Execute("ALTER TABLE \"GenerationJob\" DROP COLUMN \"CallId\"; ALTER TABLE \"GenerationJob\" DROP COLUMN \"RunnerId\"; ALTER TABLE \"GenerationJob\" DROP COLUMN \"NothingOrdered\"; DELETE FROM \"SchemaVersions\" WHERE \"ScriptName\" LIKE '%JobCall%'");
        await CloseAsync(aEngine);
    }

    private static string Hash(string aPath) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(aPath)));

    [Theory(DisplayName = "REQ-NFR-007 a picture the version before had stored finishes its job: no order, the file and its row stay as they are, and the amount counts once")]
    [InlineData("Running", true)]
    [InlineData("Running", false)]
    [InlineData("Queued", false)]
    public async Task ASavedPicture(string aState, bool aIsListed)
    {
        var vEngine = await StartAsync();
        var vJob = await JobAsync(vEngine, false);
        var vPath = Store("venice", $"{vJob}.png", VeniceTestKit.Png(64, 48));
        Store("venice", $"{vJob}_thumb.png", VeniceTestKit.Png(8, 6));
        var vHash = Hash(vPath);
        var vRow = aIsListed ? await ListAsync(vEngine, vJob, vPath) : Guid.Empty;
        await LeaveAsync(vEngine, aState, null, vJob);

        vEngine = await StartAsync();
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        Assert.Empty(objVenice.To("image/generate"));
        Assert.Equal(vHash, Hash(vPath));
        Assert.Equal(2, Files(strFolder, vJob).Length);
        Assert.Equal((1L, 1L, 0.05m), (Count(vEngine, "GeneratedAsset", vJob), Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
        var vKept = Assert.Single(await vEngine.Host.Services.GetRequiredService<IAssetRepository>().ListByJobAsync(vJob, "user-a"));
        Assert.Equal(vPath, vKept.StoragePath);
        Assert.True(!aIsListed || vKept.AssetId == vRow);

        // The next start finds it finished.
        await CloseAsync(vEngine);
        vEngine = await StartAsync();
        await vEngine.Host.StartWorkersAsync();
        await Task.Delay(700);
        Assert.Equal((1L, 1L), (Count(vEngine, "GeneratedAsset", vJob), Count(vEngine, "SpendRecord", vJob)));
    }

    [Theory(DisplayName = "REQ-NFR-007 a file that was cut off, a small picture and RunPod's stand-in are no results: the job ends, keeps what is there, says that it may have been charged, and nothing is ordered")]
    [InlineData("cut")]
    [InlineData("cut at the end")]
    [InlineData("small")]
    [InlineData("stand-in")]
    public async Task NotAResult(string aWhat)
    {
        var vEngine = await StartAsync();
        var vJob = await JobAsync(vEngine, false);
        var vWhole = VeniceTestKit.Png(64, 48);
        var vPath = aWhat switch
        {
            "cut" => Store("venice", $"{vJob}.png", vWhole[..(vWhole.Length / 2)]),
            "cut at the end" => Store("venice", $"{vJob}.png", vWhole[..^3]),
            "small" => Store("venice", $"{vJob}_thumb.png", vWhole),
            _ => Store(string.Empty, $"{vJob}.png", Convert.FromBase64String(StandIn)),
        };
        await LeaveAsync(vEngine, "Running", null, vJob);

        vEngine = await StartAsync();
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Failed", await vEngine.WaitForEndAsync(vJob));
        await Task.Delay(500);
        Assert.Empty(objVenice.To("image/generate"));
        Assert.Contains(Charged, Text(await StatusAsync(vEngine, vJob), "failureMessage"), StringComparison.Ordinal);
        Assert.True(File.Exists(vPath));
        Assert.Equal((0L, 0L), (Count(vEngine, "GeneratedAsset", vJob), Count(vEngine, "SpendRecord", vJob)));
    }

    [Theory(DisplayName = "REQ-NFR-007 a clip the version before had ordered is fetched under its own number, also when its job still counts as waiting, and a cut-off file of it is not taken")]
    [InlineData("Running", "in its data")]
    [InlineData("Running", "before its data")]
    [InlineData("Running", "behind the head of its data")]
    [InlineData("Running", null)]
    [InlineData("Queued", null)]
    public async Task AnOrderedClip(string aState, string? aCut)
    {
        var vMovie = Movie(200);
        objVenice.Binary("video/retrieve", vMovie, "video/mp4");
        var vEngine = await StartAsync();
        var vJob = await JobAsync(vEngine, true);
        if (aCut is not null)
        {
            Store("venice", $"{vJob}.mp4", vMovie[..^(aCut switch { "in its data" => 50, "before its data" => 208, _ => 200 })]);
        }

        await LeaveAsync(vEngine, aState, "q-1", vJob);

        vEngine = await StartAsync();
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        Assert.Empty(objVenice.To("video/queue"));
        Assert.All(objVenice.To("video/retrieve"), aRequest => Assert.Contains("q-1", aRequest.Body, StringComparison.Ordinal));
        var vKept = Assert.Single(await vEngine.Host.Services.GetRequiredService<IAssetRepository>().ListByJobAsync(vJob, "user-a"));
        Assert.Equal(vMovie, await File.ReadAllBytesAsync(vKept.StoragePath));
        Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
    }

    [Fact(DisplayName = "REQ-NFR-007 a whole clip the version before had stored is taken without asking Venice")]
    public async Task AStoredClip()
    {
        var vEngine = await StartAsync();
        var vJob = await JobAsync(vEngine, true);
        var vPath = Store("venice", $"{vJob}.mp4", Movie(200));
        await LeaveAsync(vEngine, "Running", "q-1", vJob);

        vEngine = await StartAsync();
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        Assert.Empty(objVenice.To("video/queue"));
        Assert.Empty(objVenice.To("video/retrieve"));
        Assert.Equal(vPath, Assert.Single(await vEngine.Host.Services.GetRequiredService<IAssetRepository>().ListByJobAsync(vJob, "user-a")).StoragePath);
        Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
    }

    [Theory(DisplayName = "REQ-NFR-007 a clip is whole when every part of it is there, its picture data too, and as long as it says")]
    [InlineData("data last", true)]
    [InlineData("data first", true)]
    [InlineData("long size", true)]
    [InlineData("an empty part beside the data", true)]
    [InlineData("no data", false)]
    [InlineData("empty data", false)]
    [InlineData("long size, empty data", false)]
    [InlineData("long size, cut", false)]
    [InlineData("data of no stated size", false)]
    [InlineData("data but nothing that says how to play it", false)]
    public void AWholeClip(string aWhat, bool aIsWhole)
    {
        byte[] vStart = [.. Box("ftyp", 16), .. Box("moov", 40)];
        byte[] vClip = aWhat switch
        {
            "data last" => Movie(200),
            "data first" => [.. Box("ftyp", 16), .. Box("mdat", 200), .. Box("moov", 40)],
            "long size" => [.. vStart, .. LongBox("mdat", 200)],
            "an empty part beside the data" => [.. vStart, .. Box("mdat", 0), .. Box("mdat", 200)],
            "no data" => [.. vStart, .. Box("free", 200)],
            "empty data" => Movie(0),
            "long size, empty data" => [.. vStart, .. LongBox("mdat", 0)],
            "long size, cut" => [.. vStart, .. LongBox("mdat", 200)[..^1]],
            "data of no stated size" => [.. vStart, 0, 0, 0, 0, .. Box("mdat", 200)[4..]],
            _ => [.. Box("ftyp", 16), .. Box("mdat", 200)],
        };

        Assert.Equal(aIsWhole, StoredFile.IsWhole(Store("venice", $"{Guid.NewGuid()}.mp4", vClip)));
    }

    [Theory(DisplayName = "REQ-NFR-007 a ComfyUI run that had stored one of its two pictures is asked for the missing one and not made again; when ComfyUI does not know it any more, what is there is its result")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HalfAComfyRun(bool aIsKnown)
    {
        var (vOne, vTwo) = (VeniceTestKit.Png(64, 48), VeniceTestKit.Png(48, 64));
        var vComfy = new PretendedComfy(aIsKnown, new() { ["one.png"] = vOne, ["two.png"] = vTwo });
        void Pretend(IServiceCollection aServices) => aServices.AddHttpClient(ComfyApiClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => vComfy);
        var vEngine = await StartAsync(null, Pretend);
        var vJob = await PaidJobAsync(vEngine, ProviderKind.ComfyUi, GenerationTaskType.TextToImage, "{\"prompt\":\"a calm sea\"}");
        var vFirst = Guid.NewGuid();
        var vPath = Store("comfyui", $"{vJob}-{vFirst:N}.png", vOne);
        await ListAsync(vEngine, vJob, vPath, vFirst);
        await LeaveAsync(vEngine, "Running", "run-1", vJob);

        vEngine = await StartAsync(null, Pretend);
        vEngine.Host.Services.GetRequiredService<ComfyUiOptions>().BaseUrl = "http://127.0.0.1:8188";
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        Assert.Equal(0, vComfy.Runs);
        var vRows = await vEngine.Host.Services.GetRequiredService<IAssetRepository>().ListByJobAsync(vJob, "user-a");
        Assert.Equal(aIsKnown ? 2 : 1, vRows.Count);
        Assert.Equal(vPath, vRows.Single(aRow => aRow.AssetId == vFirst).StoragePath);
        Assert.Equal(aIsKnown ? [vOne, vTwo] : new[] { vOne }, vRows.OrderByDescending(aRow => aRow.AssetId == vFirst).Select(aRow => File.ReadAllBytes(aRow.StoragePath)));
        Assert.Equal(vRows.Count, Files(strFolder, vJob).Length);
    }

    [Fact(DisplayName = "REQ-NFR-007 a RunPod run ordered by an earlier version is followed under its number; its end is no made-up picture, and neither fetching it again nor the click for a new one orders anything")]
    public async Task AnEarlierRunPodRun()
    {
        var vRunPod = Substitute.For<IRunPodClient>();
        vRunPod.GetRunStatusAsync("run-1", Arg.Any<CancellationToken>()).Returns(new RunPodRunStatus("COMPLETED", 100, null, null));
        vRunPod.SubmitAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("run-2");
        void Pretend(IServiceCollection aServices) => aServices.AddSingleton(vRunPod);
        var vEngine = await StartAsync(null, Pretend);
        var vJob = await PaidJobAsync(vEngine, ProviderKind.RunPod, GenerationTaskType.TextToImage, "{\"prompt\":\"a calm sea\"}");
        Store(string.Empty, $"{vJob}.png", Convert.FromBase64String(StandIn));
        await LeaveAsync(vEngine, "Running", "run-1", vJob);

        vEngine = await StartAsync(null, Pretend);
        var vSettings = vEngine.Host.Services.GetRequiredService<RunPodOptions>();
        (vSettings.ApiKey, vSettings.EndpointId) = ("test-key", "test");
        await vEngine.Host.StartWorkersAsync();
        for (var vClick = 0; vClick < 3; vClick++)
        {
            Assert.Equal("Failed", await vEngine.WaitForEndAsync(vJob));
            Assert.Equal(0L, Count(vEngine, "GeneratedAsset", vJob));
            Assert.Empty(vRunPod.ReceivedCalls().Where(aCall => aCall.GetMethodInfo().Name == nameof(IRunPodClient.SubmitAsync)));
            if (vClick < 2)
            {
                var vStatus = await StatusAsync(vEngine, vJob);
                Assert.Equal((true, true), (Is(vStatus, "canFetchOrder"), Is(vStatus, "mayBeCharged")));
                Assert.Contains("TrStudio cannot read its result yet. Look for it in your RunPod account. RunPod may already have charged for this order.", Text(vStatus, "failureMessage"), StringComparison.Ordinal);
                Assert.Equal("run-1", Reference(vEngine, vJob));
                Assert.True(await ClickAsync(vEngine, vJob, vClick == 0 ? "fetch-order" : "new-order"));
            }
        }

        Assert.Contains("nothing was ordered", Text(await StatusAsync(vEngine, vJob), "failureMessage"), StringComparison.Ordinal);
    }

    /// <summary>TEST ONLY: a file with the boxes of an MP4: what it is, how to play it, and its picture data.</summary>
    private static byte[] Movie(int aData) => [.. Box("ftyp", 16), .. Box("moov", 40), .. Box("mdat", aData)];

    private static byte[] Box(string aName, int aBytes)
    {
        var vBox = new byte[8 + aBytes];
        BinaryPrimitives.WriteUInt32BigEndian(vBox, (uint)vBox.Length);
        Encoding.ASCII.GetBytes(aName, vBox.AsSpan(4));
        return vBox;
    }

    /// <summary>TEST ONLY: the same with its length written in eight bytes, as a clip over 4 GB has it.</summary>
    private static byte[] LongBox(string aName, int aBytes)
    {
        var vBox = new byte[16 + aBytes];
        BinaryPrimitives.WriteUInt32BigEndian(vBox, 1);
        Encoding.ASCII.GetBytes(aName, vBox.AsSpan(4));
        BinaryPrimitives.WriteInt64BigEndian(vBox.AsSpan(8), vBox.Length);
        return vBox;
    }

    /// <summary>TEST ONLY: a ComfyUI that made one run with its files, or does not know it any more.</summary>
    private sealed class PretendedComfy(bool aIsKnown, Dictionary<string, byte[]> aFiles) : HttpMessageHandler
    {
        public int Runs { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vUrl = aRequest.RequestUri!;
            Runs += vUrl.AbsolutePath == "/prompt" && aRequest.Method == HttpMethod.Post ? 1 : 0;
            if (vUrl.AbsolutePath == "/view" && aFiles.FirstOrDefault(aFile => vUrl.Query.Contains(aFile.Key, StringComparison.Ordinal)).Value is { } vBytes)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(vBytes) });
            }

            var vMade = string.Join(',', aFiles.Keys.Select(aName => $$"""{"filename":"{{aName}}","type":"output"}"""));
            var vBody = vUrl.AbsolutePath switch
            {
                "/history/run-1" when aIsKnown => """{"run-1":{"status":{"status_str":"success","completed":true},"outputs":{"9":{"images":[MADE]}}}}""".Replace("MADE", vMade, StringComparison.Ordinal),
                "/queue" => """{"queue_running":[],"queue_pending":[]}""",
                _ => "{}",
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(vBody, Encoding.UTF8, "application/json") });
        }
    }
}
