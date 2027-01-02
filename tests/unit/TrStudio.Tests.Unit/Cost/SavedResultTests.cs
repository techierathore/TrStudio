using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Venice;
using TrStudio.Engine.Infrastructure.Jobs;
using TrStudio.Engine.Providers;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;
using TrStudioDb;

namespace TrStudio.Tests.Unit.Cost;

/// <summary>
/// REQ-NFR-007: what was paid for and stored is never asked for again, never written over and counted once. The real engine on a library of its own, with a
/// pretended Venice behind it: nobody is asked and nothing is paid. A write is made to fail by the library itself, with a trigger.
/// </summary>
public sealed class SavedResultTests : IDisposable
{
    internal const string Picture = "venice-pic-test";
    private const string User = "user-a";
    private static readonly byte[] Clip = [0, 0, 0, 24, 102, 116, 121, 112, 109, 112, 52, 50];
    private readonly string strFolder = DesktopEngine.NewFolder();
    private readonly CountingKeyProtector objKeys = new();
    private readonly FakeVeniceHandler objVenice = new();
    private Func<HttpRequestMessage, CancellationToken, Task>? objBefore;

    public SavedResultTests()
    {
        objVenice.Json("image/generate", $"{{\"images\":[\"{Convert.ToBase64String(VeniceTestKit.Png(64, 48))}\"]}}");
        objVenice.Json("video/queue", "{\"model\":\"test-t2v\",\"queue_id\":\"q-1\"}");
        objVenice.Json("video/complete", "{\"success\":true}");
    }

    public void Dispose()
    {
        if (Directory.Exists(strFolder))
        {
            Directory.Delete(strFolder, true);
        }
    }

    [Theory(DisplayName = "REQ-NFR-007 when a write fails after the result is stored, only what is missing is written: one call, one file, one row, one amount, one line in the record")]
    [InlineData("BEFORE INSERT ON \"GeneratedAsset\"", false, false)]
    [InlineData("BEFORE UPDATE ON \"GeneratedAsset\"", false, false)]
    [InlineData("BEFORE INSERT ON \"SpendRecord\"", false, false)]
    [InlineData("BEFORE INSERT ON \"GenerationLog\"", false, false)]
    [InlineData("BEFORE UPDATE ON \"GenerationJob\" WHEN NEW.\"State\" = 'Succeeded'", false, false)]
    [InlineData("BEFORE INSERT ON \"GeneratedAsset\"", false, true)]
    [InlineData("BEFORE UPDATE ON \"GeneratedAsset\"", false, true)]
    [InlineData("BEFORE INSERT ON \"SpendRecord\"", false, true)]
    [InlineData("BEFORE INSERT ON \"GenerationLog\"", false, true)]
    [InlineData("BEFORE UPDATE ON \"GenerationJob\" WHEN NEW.\"State\" = 'Succeeded'", false, true)]
    [InlineData("BEFORE INSERT ON \"GeneratedAsset\"", true, true)]
    [InlineData("BEFORE UPDATE ON \"GenerationJob\" WHEN NEW.\"State\" = 'Succeeded'", true, true)]
    public async Task OnlyTheMissingWrites(string aWrite, bool aIsClip, bool aIsClosedBetween)
    {
        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        var vEngine = await StartAsync();
        try
        {
            var vJob = await JobAsync(vEngine, aIsClip);
            vEngine.Execute($"CREATE TRIGGER \"NotNow\" {aWrite} BEGIN SELECT RAISE(ABORT, 'The library cannot be written now.'); END");
            await vEngine.Host.StartWorkersAsync();
            await UntilAsync(() => Files(vJob).Length > 0);
            var vFirst = Files(vJob);

            // Long enough for several tries.
            await Task.Delay(1500);
            if (aIsClosedBetween)
            {
                await vEngine.DisposeAsync();
                vEngine = await StartAsync();
            }

            vEngine.Execute("DROP TRIGGER \"NotNow\"");
            if (aIsClosedBetween)
            {
                await vEngine.Host.StartWorkersAsync();
            }

            Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
            Assert.Single(objVenice.To(aIsClip ? "video/queue" : "image/generate"));
            Assert.Equal(vFirst, Files(vJob));
            Assert.Single(vFirst);
            Assert.Equal((1L, 1L, 0.05m, 1L), (Count(vEngine, "GeneratedAsset", vJob), Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob), Count(vEngine, "GenerationLog", vJob)));
            Assert.Equal("succeeded", vEngine.Scalar($"SELECT \"Outcome\" FROM \"GenerationLog\" WHERE \"GenerationJobId\" = '{vJob:D}'"));
            Assert.Equal(vFirst[0].Split('|')[0], vEngine.Scalar($"SELECT \"StoragePath\" FROM \"GeneratedAsset\" WHERE \"GenerationJobId\" = '{vJob:D}'"));
        }
        finally
        {
            await vEngine.DisposeAsync();
        }
    }

    [Fact(DisplayName = "REQ-NFR-007 when the app closes between the stored picture and the next look at it, the next start finishes the job and counts the amount")]
    public async Task ClosedBeforeTheNextLook()
    {
        var vEngine = await StartAsync();
        try
        {
            var vJob = await JobAsync(vEngine, false);
            await vEngine.Host.StartWorkersAsync();
            await UntilAsync(() => Count(vEngine, "GeneratedAsset", vJob) == 1);
            await vEngine.DisposeAsync();

            vEngine = await StartAsync();
            Assert.Equal("Running", vEngine.StateOf(vJob));
            Assert.Equal(0L, Count(vEngine, "SpendRecord", vJob));
            await vEngine.Host.StartWorkersAsync();
            Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
            Assert.Single(objVenice.To("image/generate"));
            Assert.Single(Files(vJob));
            Assert.Equal((1L, 1L, 0.05m, 1L), (Count(vEngine, "GeneratedAsset", vJob), Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob), Count(vEngine, "GenerationLog", vJob)));
        }
        finally
        {
            await vEngine.DisposeAsync();
        }
    }

    [Fact(DisplayName = "REQ-NFR-007 a new order, placed by the user's click, never stands beside the reference of the one before: after a restart the old order is not taken for the new one, and nothing is ordered by itself")]
    public async Task NoOldReference()
    {
        // The first order cannot be fetched from Venice. The second is on its way when the app closes, so nobody knows its number.
        objVenice.Json("video/retrieve", "{\"error\":\"The clip could not be made.\"}", System.Net.HttpStatusCode.InternalServerError);
        objVenice.Json("video/quote", "{\"quote\":0.05}");
        var vOrders = 0;
        objBefore = (aRequest, aStop) => aRequest.RequestUri!.AbsolutePath.EndsWith("/video/queue", StringComparison.Ordinal) && Interlocked.Increment(ref vOrders) == 2 ? Task.Delay(Timeout.Infinite, aStop) : Task.CompletedTask;
        var vOptions = new InAppJobRunnerOptions { WorkerCount = 1, RetryDelays = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100)] };
        var vEngine = await StartAsync(strFolder, objKeys, () => new Door(objVenice, () => objBefore), vOptions);
        try
        {
            var vJob = await JobAsync(vEngine, true);
            await vEngine.Host.StartWorkersAsync();
            Assert.Equal("Failed", await vEngine.WaitForEndAsync(vJob));
            Assert.Equal(1, Volatile.Read(ref vOrders));
            Assert.Equal("q-1", Reference(vEngine, vJob));
            var vFetched = objVenice.To("video/retrieve").Count;
            using (var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, User)))
            {
                (await vClient.PostAsync($"/api/v1/jobs/{vJob}/new-order", null)).EnsureSuccessStatusCode();
            }

            await UntilAsync(() => Volatile.Read(ref vOrders) == 2);
            await vEngine.DisposeAsync();

            vEngine = await StartAsync(strFolder, objKeys, () => new Door(objVenice, () => objBefore), vOptions);
            Assert.Equal("Running", vEngine.StateOf(vJob));
            Assert.Equal(DBNull.Value, Reference(vEngine, vJob));
            await vEngine.Host.StartWorkersAsync();
            Assert.Equal("Failed", await vEngine.WaitForEndAsync(vJob));
            Assert.Equal((vFetched, 2), (objVenice.To("video/retrieve").Count, Volatile.Read(ref vOrders)));
            Assert.Contains("Venice may already have charged for this order.", (string)vEngine.Scalar($"SELECT \"FailureMessage\" FROM \"GenerationJob\" WHERE \"GenerationJobId\" = '{vJob:D}'")!);

            // The first order counts since the second was placed; whether the second arrived nobody knows.
            Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
        }
        finally
        {
            await vEngine.DisposeAsync();
        }
    }

    internal static object? Reference(DesktopEngine aEngine, Guid aJobId) => aEngine.Scalar($"SELECT \"ProviderRef\" FROM \"GenerationJob\" WHERE \"GenerationJobId\" = '{aJobId:D}'");

    [Fact(DisplayName = "REQ-NFR-007 when the library cannot be written while Venice works on a clip, the clip is not ordered a second time")]
    public async Task NotOrderedTwice()
    {
        objVenice.Json("video/retrieve", "{\"status\":\"PROCESSING\",\"average_execution_time\":1000,\"execution_duration\":500}");
        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        await using var vEngine = await StartAsync();
        var vJob = await JobAsync(vEngine, true);
        vEngine.Execute("CREATE TRIGGER \"NotNow\" BEFORE UPDATE ON \"GenerationJob\" WHEN OLD.\"State\" = 'Running' AND NEW.\"State\" = 'Running' BEGIN SELECT RAISE(ABORT, 'The library cannot be written now.'); END");
        await vEngine.Host.StartWorkersAsync();
        await UntilAsync(() => objVenice.To("video/queue").Count > 0);
        await Task.Delay(1500);
        vEngine.Execute("DROP TRIGGER \"NotNow\"");

        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vJob));
        Assert.Single(objVenice.To("video/queue"));
        Assert.Equal("q-1", vEngine.Scalar($"SELECT \"ProviderRef\" FROM \"GenerationJob\" WHERE \"GenerationJobId\" = '{vJob:D}'"));
        Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vJob), Amount(vEngine, vJob)));
    }

    [Theory(DisplayName = "REQ-NFR-007 a second call for the same job leaves the files of the first as they are")]
    [InlineData(typeof(VeniceProvider), GenerationTaskType.TextToImage)]
    [InlineData(typeof(StubEchoProvider), GenerationTaskType.TextToImage)]
    [InlineData(typeof(VoiceProvider), GenerationTaskType.TextToSpeech)]
    public async Task NothingIsWrittenOver(Type aProvider, GenerationTaskType aTask)
    {
        objVenice.Json("image/generate", $"{{\"images\":[\"{Convert.ToBase64String(VeniceTestKit.Png(32, 32))}\"]}}");
        await using var vEngine = await StartAsync();
        var vProvider = vEngine.Host.Services.GetServices<IGenerationProvider>().Single(aOne => aOne.GetType() == aProvider);
        var vJob = new GenerationJob { JobId = Guid.NewGuid(), UserId = User, ModelId = Picture, Task = aTask, ParamsJson = "{\"prompt\":\"p\",\"text\":\"Good morning\",\"durationSeconds\":\"0.2\"}", CreatedUtc = DateTime.UtcNow };

        await MadeAsync(vProvider, vJob);
        var vFirst = Files(vJob.JobId);
        Assert.NotEmpty(vFirst);
        await MadeAsync(vProvider, vJob);
        var vBoth = Files(vJob.JobId);
        Assert.Equal(vFirst, vFirst.Intersect(vBoth));
        Assert.Equal(vFirst.Length * 2, vBoth.Length);
    }

    [Fact(DisplayName = "REQ-NFR-007 no provider names a stored file after the job alone")]
    public void NamesCarryTheCall()
    {
        var vFolder = Path.Combine(RepoPaths.Root, "src", "TrStudio.Engine");
        var vStoring = Directory.EnumerateFiles(Path.Combine(vFolder, "Providers"), "*.cs").Append(Path.Combine(vFolder, "Domain", "Venice", "VeniceAssetIo.cs")).Append(Path.Combine(vFolder, "Domain", "Comfy", "ComfyAssetIo.cs"))
            .Select(aPath => (Name: Path.GetFileName(aPath), Text: File.ReadAllText(aPath)))
            .Where(aFile => aFile.Text.Contains("SaveAsync(Path.Combine(", StringComparison.Ordinal) || aFile.Text.Contains("JobOutput.SaveAsync(", StringComparison.Ordinal))
            .ToArray();
        Assert.Equal(["ComfyAssetIo.cs", "HeyGenProvider.cs", "OnnxLocalProvider.cs", "StubEchoProvider.cs", "VeniceAssetIo.cs", "VoiceProvider.cs"], vStoring.Select(aFile => aFile.Name).Order(StringComparer.Ordinal));
        Assert.All(vStoring, aFile => Assert.Contains("JobOutput.FileName(aJob", aFile.Text, StringComparison.Ordinal));
        Assert.All(vStoring, aFile => Assert.DoesNotContain("$\"{aJob.JobId}", aFile.Text, StringComparison.Ordinal));
    }

    [Fact(DisplayName = "REQ-NFR-007 a copy of a library from before the call numbers opens with every row, and a clip that was on its way is finished and counted once")]
    public async Task AnOlderLibrary()
    {
        objVenice.Binary("video/retrieve", Clip, "video/mp4");
        var vStarted = new DateTime(2026, 12, 31, 10, 20, 30, DateTimeKind.Utc);
        var vOld = await StartAsync();
        var vJobs = vOld.Host.Services.GetRequiredService<IJobRepository>();
        var vClip = await JobAsync(vOld, true);
        var vDone = await JobAsync(vOld, false);
        var vFailed = await JobAsync(vOld, false);
        foreach (var (vId, vState) in new[] { (vClip, JobState.Running), (vDone, JobState.Succeeded), (vFailed, JobState.Failed) })
        {
            var vRow = (await vJobs.GetAsync(vId, User))!;
            vRow.State = vState;
            vRow.StartedUtc = vStarted;
            await vJobs.UpdateAsync(vRow, User);
        }

        vOld.Execute($"UPDATE \"GenerationJob\" SET \"ProviderRef\" = 'q-1' WHERE \"GenerationJobId\" = '{vClip:D}'");
        await vOld.Host.Services.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset { AssetId = Guid.NewGuid(), JobId = vDone, UserId = User, Kind = "image", StoragePath = Path.Combine(strFolder, "assets", "old.png"), ModelId = Picture, CreatedUtc = vStarted });

        // The version before had written the amount of the clip already when it ended, under the number it gave it then.
        var vNumber = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{vClip:N}|{vStarted.Ticks / TimeSpan.TicksPerSecond}")).AsSpan(0, 16));
        await vOld.Host.Services.GetRequiredService<ISpendRepository>().InsertAsync(new SpendRecord { SpendRecordId = vNumber, UserId = User, JobId = vClip, ModelId = VeniceSetup.ModelId, Channel = SpendChannel.ClosedApi, AmountUsd = 0.05m, CreatedUtc = DateTime.UtcNow });
        if (Convert.ToInt64(vOld.Scalar("SELECT COUNT(*) FROM pragma_table_info('GenerationJob') WHERE name = 'CallId'"), CultureInfo.InvariantCulture) == 1)
        {
            vOld.Execute("ALTER TABLE \"GenerationJob\" DROP COLUMN \"CallId\"; ALTER TABLE \"GenerationJob\" DROP COLUMN \"RunnerId\"; ALTER TABLE \"GenerationJob\" DROP COLUMN \"NothingOrdered\"; DELETE FROM \"SchemaVersions\" WHERE \"ScriptName\" LIKE '%JobCall%'");
        }

        await vOld.DisposeAsync();
        var vPath = Path.Combine(strFolder, "TrStudio.db");
        var vKept = Path.Combine(strFolder, "before.db");
        File.Copy(vPath, vKept);
        var vBefore = Rows(vKept);
        // A new library brings one picture row of its own.
        Assert.Equal((3, 2, 1), (vBefore["GenerationJob"].Length, vBefore["GeneratedAsset"].Length, vBefore["SpendRecord"].Length));
        Assert.Single(vBefore["GeneratedAsset"], aRow => aRow.Contains(vDone.ToString(), StringComparison.OrdinalIgnoreCase));

        var vApplied = SqliteDatabaseMigrator.MigrateDatabase(vPath);
        Assert.Equal([SqliteDatabaseMigrator.ScriptPrefix + "1940_JobCall.sql"], vApplied);
        var vAfter = Rows(vPath);
        Assert.Equal(vBefore.Keys.Order(StringComparer.Ordinal), vAfter.Keys.Order(StringComparer.Ordinal));
        Assert.All(vBefore.Where(aTable => aTable.Key != "SchemaVersions"), aTable => Assert.Equal(aTable.Value.Select(aRow => aTable.Key == "GenerationJob" ? aRow + "|CallId=|RunnerId=|NothingOrdered=0" : aRow), vAfter[aTable.Key]));

        await using var vEngine = await StartAsync();
        await vEngine.Host.StartWorkersAsync();
        Assert.Equal("Succeeded", await vEngine.WaitForEndAsync(vClip));
        Assert.Empty(objVenice.To("video/queue"));
        Assert.Equal((1L, 0.05m), (Count(vEngine, "SpendRecord", vClip), Amount(vEngine, vClip)));
    }

    private Task<DesktopEngine> StartAsync() => StartAsync(strFolder, objKeys, () => new Door(objVenice, () => objBefore), new InAppJobRunnerOptions { WorkerCount = 1, RetryDelays = [.. Enumerable.Repeat(TimeSpan.FromMilliseconds(100), 200)] });

    /// <summary>The real engine on a library of the test, with its picture and its clip model; its workers wait for the test.</summary>
    internal static async Task<DesktopEngine> StartAsync(string aFolder, CountingKeyProtector aKeys, Func<HttpMessageHandler> aVenice, InAppJobRunnerOptions aOptions, Action<IServiceCollection>? aMore = null)
    {
        var vEngine = await DesktopEngine.StartAsync(aFolder, aStartWorkers: false, aProtector: aKeys, aConfigure: aServices =>
        {
            aServices.AddHttpClient(VeniceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(aVenice);
            aServices.AddSingleton(aOptions);
            aMore?.Invoke(aServices);
        });
        vEngine.KeepFolder = true;
        Assert.Null(vEngine.Host.StartupProblem);
        await VeniceSetup.AddVeniceVideoModelAsync(vEngine);
        await vEngine.Host.Services.GetRequiredService<IRegistryRepository>().UpsertAsync(new RegistryModel
        {
            Id = Picture, DisplayName = "Venice picture (test)", Task = GenerationTaskType.TextToImage, ProviderKind = ProviderKind.Venice, Tier = GenerationTier.Premium, ProviderModelId = "test-pic", IsEnabled = true, IsReady = true,
            License = "Commercial API", SafetyClass = SafetyClass.SyntheticDefault,
        });
        return vEngine;
    }

    /// <summary>A job that waits in the library; it starts with the workers.</summary>
    internal static async Task<Guid> JobAsync(DesktopEngine aEngine, bool aIsClip)
    {
        var vJob = new GenerationJob
        {
            JobId = Guid.NewGuid(), UserId = User, ModelId = aIsClip ? VeniceSetup.ModelId : Picture, Task = aIsClip ? GenerationTaskType.TextToVideo : GenerationTaskType.TextToImage, Tier = GenerationTier.Premium,
            ParamsJson = aIsClip ? "{\"prompt\":\"a calm sea\",\"duration\":\"5s\",\"resolution\":\"480p\"}" : "{\"prompt\":\"a calm sea\"}", State = JobState.Queued, CostEstimate = 0.05m, SeedUsed = 7, CreatedUtc = DateTime.UtcNow,
        };
        await aEngine.Host.Services.GetRequiredService<IJobRepository>().InsertAsync(vJob);
        return vJob.JobId;
    }

    internal static long Count(DesktopEngine aEngine, string aTable, Guid aJobId) => Convert.ToInt64(aEngine.Scalar($"SELECT COUNT(*) FROM \"{aTable}\" WHERE \"GenerationJobId\" = '{aJobId:D}'"), CultureInfo.InvariantCulture);

    internal static async Task UntilAsync(Func<bool> aIsSo)
    {
        for (var vTry = 0; vTry < 3_000; vTry++)
        {
            if (aIsSo())
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("What the test waits for did not happen.");
    }

    internal static decimal Amount(DesktopEngine aEngine, Guid aJobId) => Convert.ToDecimal(aEngine.Scalar($"SELECT COALESCE(SUM(\"AmountUsd\"), 0) FROM \"SpendRecord\" WHERE \"GenerationJobId\" = '{aJobId:D}'"), CultureInfo.InvariantCulture);

    /// <summary>Every whole file that carries the job's number, with what is in it.</summary>
    private string[] Files(Guid aJobId) => Files(strFolder, aJobId);

    /// <summary>Every whole file of a library that carries the job's number, with what is in it.</summary>
    internal static string[] Files(string aFolder, Guid aJobId)
    {
        var vRoot = Path.Combine(aFolder, "assets");
        return Directory.Exists(vRoot)
            ? [.. Directory.EnumerateFiles(vRoot, $"*{aJobId}*", SearchOption.AllDirectories).Where(aPath => !aPath.EndsWith(".part", StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(aPath => $"{aPath}|{Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(aPath)))}")]
            : [];
    }

    private static async Task MadeAsync(IGenerationProvider aProvider, GenerationJob aJob)
    {
        await aProvider.SubmitAsync(aJob, CancellationToken.None);
        for (var vTry = 0; vTry < 1_000; vTry++)
        {
            var vStatus = await aProvider.GetStatusAsync(aJob.JobId, CancellationToken.None);
            Assert.True(vStatus.State != JobState.Failed, vStatus.FailureMessage);
            if (vStatus.State == JobState.Succeeded)
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("The provider did not finish.");
    }

    /// <summary>Every row of every table, column by column.</summary>
    private static Dictionary<string, string[]> Rows(string aPath)
    {
        using var vConnection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = aPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        vConnection.Open();
        using var vCommand = vConnection.CreateCommand();
        vCommand.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'";
        var vTables = new List<string>();
        using (var vReader = vCommand.ExecuteReader())
        {
            while (vReader.Read())
            {
                vTables.Add(vReader.GetString(0));
            }
        }

        var vAll = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var vTable in vTables)
        {
            vCommand.CommandText = $"SELECT * FROM \"{vTable}\" ORDER BY rowid";
            using var vReader = vCommand.ExecuteReader();
            var vRows = new List<string>();
            while (vReader.Read())
            {
                vRows.Add(string.Join('|', Enumerable.Range(0, vReader.FieldCount).Select(aIndex => $"{vReader.GetName(aIndex)}={Convert.ToString(vReader.GetValue(aIndex), CultureInfo.InvariantCulture)}")));
            }

            vAll[vTable] = [.. vRows];
        }

        return vAll;
    }

    /// <summary>TEST ONLY: the way to the pretended Venice, where a request can be held up.</summary>
    internal sealed class Door(HttpMessageHandler aInner, Func<Func<HttpRequestMessage, CancellationToken, Task>?> aBefore) : DelegatingHandler(aInner)
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            await (aBefore()?.Invoke(aRequest, aCancellationToken) ?? Task.CompletedTask);
            return await base.SendAsync(aRequest, aCancellationToken);
        }
    }
}
