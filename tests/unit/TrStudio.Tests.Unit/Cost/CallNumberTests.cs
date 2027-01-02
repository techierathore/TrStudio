using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Infrastructure.Jobs;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.Cost;

/// <summary>REQ-NFR-007: the number of a call, the files that carry it, and what happens when the library cannot take the end of a job for a while.</summary>
public sealed class CallNumberTests : IDisposable
{
    private const string NotNow = "BEGIN SELECT RAISE(ABORT, 'The library cannot be written now.'); END";
    private readonly string strFolder = DesktopEngine.NewFolder();
    private readonly CountingKeyProtector objKeys = new();
    private readonly FakeVeniceHandler objVenice = new();
    private Func<HttpRequestMessage, CancellationToken, Task>? objBefore;

    public void Dispose()
    {
        if (Directory.Exists(strFolder))
        {
            Directory.Delete(strFolder, true);
        }
    }

    [Fact(DisplayName = "REQ-NFR-007 the call's number is in the library before the call goes out, and the file and the amount carry it")]
    public async Task WrittenBefore()
    {
        objVenice.Json("image/generate", Made());
        await using var vEngine = await StartAsync();
        var vJob = await SavedResultTests.JobAsync(vEngine, false);
        object? vAtTheCall = null;
        objBefore = (aRequest, _) =>
        {
            vAtTheCall = aRequest.RequestUri!.AbsolutePath.EndsWith("/image/generate", StringComparison.Ordinal) ? CallOf(vEngine, vJob) : vAtTheCall;
            return Task.CompletedTask;
        };
        await vEngine.Host.StartWorkersAsync();

        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        var vCall = Guid.Parse(Assert.IsType<string>(vAtTheCall));
        Assert.Equal(vCall, Guid.Parse((string)CallOf(vEngine, vJob)!));
        Assert.Equal(vCall, Guid.Parse((string)vEngine.Scalar($"SELECT \"SpendRecordId\" FROM \"SpendRecord\" WHERE \"GenerationJobId\" = '{vJob:D}'")!));
        Assert.Equal($"{vJob}-{vCall:N}.png", Path.GetFileName((string)vEngine.Scalar($"SELECT \"StoragePath\" FROM \"GeneratedAsset\" WHERE \"GenerationJobId\" = '{vJob:D}'")!));
    }

    [Fact(DisplayName = "REQ-NFR-007 after the last try a stored result is not called failed: it waits, and is finished when the library can be written again")]
    public async Task WaitsForTheLibrary()
    {
        objVenice.Json("image/generate", Made());
        await using var vEngine = await StartAsync();
        var vJob = await SavedResultTests.JobAsync(vEngine, false);
        vEngine.Execute($"CREATE TRIGGER \"NotNow\" BEFORE INSERT ON \"GeneratedAsset\" {NotNow}");
        await vEngine.Host.StartWorkersAsync();
        await SavedResultTests.UntilAsync(() => objVenice.To("image/generate").Count > 0);
        await Task.Delay(2_000);
        Assert.Equal("Running", vEngine.StateOf(vJob));

        vEngine.Execute("DROP TRIGGER \"NotNow\"");
        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        Assert.Single(objVenice.To("image/generate"));
        Assert.Equal((1L, 1L), (SavedResultTests.Count(vEngine, "GeneratedAsset", vJob), SavedResultTests.Count(vEngine, "SpendRecord", vJob)));
    }

    [Fact(DisplayName = "REQ-NFR-007 when not even a failure can be written, the worker goes on with the other jobs, and the failed call is not sent again")]
    public async Task TheWorkerLivesOn()
    {
        objVenice.Json("image/generate", "{\"error\":\"No picture today.\"}", System.Net.HttpStatusCode.InternalServerError);
        objVenice.Json("image/generate", Made());
        await using var vEngine = await StartAsync();
        var vFirst = await SavedResultTests.JobAsync(vEngine, false);
        vEngine.Execute($"CREATE TRIGGER \"NotNow\" BEFORE UPDATE ON \"GenerationJob\" WHEN NEW.\"State\" = 'Failed' {NotNow}");
        await vEngine.Host.StartWorkersAsync();
        await SavedResultTests.UntilAsync(() => objVenice.To("image/generate").Count > 0);
        await Task.Delay(1_000);

        var vSecond = await SavedResultTests.JobAsync(vEngine, false);
        vEngine.Host.Services.GetRequiredService<InAppJobRunner>().Enqueue(vSecond, "user-a");
        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vSecond));
        Assert.Equal("Running", vEngine.StateOf(vFirst));

        vEngine.Execute("DROP TRIGGER \"NotNow\"");
        Assert.Equal("Failed", await vEngine.WaitForEndAsync(vFirst));
        Assert.Equal(2, objVenice.To("image/generate").Count);
    }

    [Fact(DisplayName = "REQ-NFR-007 a call that made several files is complete only when all of them are there; each gets its row once, and the small picture beside it is not one of them")]
    public async Task SeveralFiles()
    {
        await using var vEngine = await StartAsync();
        var vStorage = vEngine.Host.Services.GetRequiredService<IAssetStorage>();
        var vAssets = vEngine.Host.Services.GetRequiredService<IAssetRepository>();
        var vJob = new GenerationJob { JobId = Guid.NewGuid(), CallId = Guid.NewGuid(), UserId = "user-a", ModelId = "m", Task = GenerationTaskType.TextToImage, CreatedUtc = DateTime.UtcNow };
        for (var vNumber = 11; vNumber >= 1; vNumber--)
        {
            Assert.Empty(JobOutput.Find(vStorage, vJob));
            await vStorage.SaveAsync(Path.Combine("user-a", "comfyui", JobOutput.FileName(vJob, vNumber == 2 ? ".mp4" : ".png", vNumber, 11)), VeniceTestKit.Png(16, 8));
        }

        await vStorage.SaveAsync(Path.Combine("user-a", "comfyui", JobOutput.SmallName(JobOutput.FileName(vJob, ".png", 1, 11))), VeniceTestKit.Png(8, 4));
        var vFound = JobOutput.Find(vStorage, vJob);
        Assert.Equal(Enumerable.Range(1, 11).Select(aNumber => $"-{aNumber}of11"), vFound.Select(aPath => Path.GetFileNameWithoutExtension(aPath)[(36 + 1 + 32)..]));

        var vRows = await JobOutput.KeepAsync(vAssets, vJob, vFound, CancellationToken.None);
        Assert.Equal(vRows.Select(aRow => aRow.AssetId), (await JobOutput.KeepAsync(vAssets, vJob, vFound, CancellationToken.None)).Select(aRow => aRow.AssetId));
        Assert.Equal(11, (await vAssets.ListByJobAsync(vJob.JobId, "user-a")).Count);
        Assert.Equal(("image", 16, 8, true), (vRows[0].Kind, vRows[0].Width, vRows[0].Height, vRows[0].ThumbnailPath!.EndsWith("_thumb.png", StringComparison.Ordinal)));
        Assert.Equal(("video", null), (vRows[1].Kind, vRows[1].ThumbnailPath));
        Assert.Same(vRows[0], JobOutput.MainOf(GenerationTaskType.TextToImage, vRows, aRow => aRow.Kind));
        Assert.Same(vRows[1], JobOutput.MainOf(GenerationTaskType.ImageToVideo, vRows, aRow => aRow.Kind));

        // Another call of the same job has none of them.
        vJob.CallId = Guid.NewGuid();
        Assert.Empty(JobOutput.Find(vStorage, vJob));
    }

    [Fact(DisplayName = "REQ-NFR-007 a file is stored whole or not at all: a write that breaks off leaves the file that was there")]
    public async Task WholeOrNotAtAll()
    {
        var vStorage = new LocalAssetStorage(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Storage:AssetsRoot"] = strFolder }).Build());
        var vPath = await vStorage.SaveAsync("a/b.png", new byte[] { 1, 2, 3 });
        await Assert.ThrowsAsync<IOException>(() => vStorage.SaveAsync("a/b.png", new Breaking()));
        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(vPath));
        Assert.Equal([vPath], Directory.EnumerateFiles(strFolder, "*", SearchOption.AllDirectories));
    }

    private static string Made() => $"{{\"images\":[\"{Convert.ToBase64String(VeniceTestKit.Png(64, 48))}\"]}}";

    private static object? CallOf(DesktopEngine aEngine, Guid aJobId) => aEngine.Scalar($"SELECT \"CallId\" FROM \"GenerationJob\" WHERE \"GenerationJobId\" = '{aJobId:D}'");

    private Task<DesktopEngine> StartAsync() => SavedResultTests.StartAsync(strFolder, objKeys, () => new SavedResultTests.Door(objVenice, () => objBefore),
        new InAppJobRunnerOptions { WorkerCount = 1, RetryDelays = [], StoredRetryDelay = TimeSpan.FromMilliseconds(400) });

    /// <summary>TEST ONLY: gives some bytes and then breaks off.</summary>
    private sealed class Breaking : MemoryStream
    {
        private bool blnGave;

        public override ValueTask<int> ReadAsync(Memory<byte> aBuffer, CancellationToken aCancellationToken = default)
        {
            if (blnGave)
            {
                throw new IOException("It broke off.");
            }

            blnGave = true;
            aBuffer.Span[0] = 9;
            return ValueTask.FromResult(1);
        }

        public override Task CopyToAsync(Stream aDestination, int aBufferSize, CancellationToken aCancellationToken) => CopyAsync(aDestination, aCancellationToken);

        private async Task CopyAsync(Stream aDestination, CancellationToken aCancellationToken)
        {
            var vSome = new byte[1];
            while (await ReadAsync(vSome.AsMemory(), aCancellationToken) > 0)
            {
                await aDestination.WriteAsync(vSome, aCancellationToken);
            }
        }
    }
}
