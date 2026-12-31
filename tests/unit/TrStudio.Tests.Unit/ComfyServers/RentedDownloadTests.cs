using System.Collections.Concurrent;
using System.Net;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Install;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Install;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.RunPod;
using TrStudioUI.Pages.Admin;

namespace TrStudio.Tests.Unit.ComfyServers;

/// <summary>
/// Jarvis, 23 Dec 2026: the video models came to the rented computer at 0.1 MB/s. With a saved Hugging Face key they come signed in, in
/// several streams that carry on; the queue shows each file's true size and speed; a slow file says so in one line. The rented computer
/// is a stand-in: RunPod's run-a-command call answers from this test.
/// </summary>
public class RentedDownloadTests
{
    private const string Key = "hf_TestOnlyKey_123";
    private const long H3TextSize = 15_687_142_551;

    private sealed class Answer : HttpMessageHandler, IHttpClientFactory
    {
        private readonly HttpStatusCode objStatus;

        public Answer(HttpStatusCode aStatus) => objStatus = aStatus;

        public List<HttpRequestMessage> Asked { get; } = new();

        public HttpClient CreateClient(string aName) => new(this, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            Asked.Add(aRequest);
            return Task.FromResult(new HttpResponseMessage(objStatus) { Content = new StringContent("[]") });
        }
    }

    private static IKeyStore Keys(string? aSaved)
    {
        var vKeys = Substitute.For<IKeyStore>();
        vKeys.RetrieveAsync(HuggingFaceKey.StoreName, Arg.Any<CancellationToken>()).Returns(aSaved);
        return vKeys;
    }

    /// <summary>Presses Install video models against the stand-in and returns every script the rented computer was sent.</summary>
    private static async Task<(List<string> Scripts, ConcurrentDictionary<Guid, ModelInstallItem> Rows, List<(string State, long Done, long? Total)> Saved)> InstallVideoModelsAsync(string? aSavedKey, ModelInstallItem? aEarlier = null)
    {
        var (vScripts, vRows, vSaved, _) = await InstallVideoModelsWithCallsAsync(aSavedKey, aEarlier);
        return (vScripts, vRows, vSaved);
    }

    /// <summary>The same, also giving every call as it was made: the command and the values it carried.</summary>
    internal static async Task<(List<string> Scripts, ConcurrentDictionary<Guid, ModelInstallItem> Rows, List<(string State, long Done, long? Total)> Saved, List<(IReadOnlyList<string> Command, IReadOnlyDictionary<string, string>? Env)> Calls)> InstallVideoModelsWithCallsAsync(string? aSavedKey, ModelInstallItem? aEarlier = null, string aModel = "h3")
    {
        var vScripts = new ConcurrentQueue<string>();
        var vCalls = new ConcurrentQueue<(IReadOnlyList<string> Command, IReadOnlyDictionary<string, string>? Env)>();
        var vApi = Substitute.For<IRunPodPodApi>();
        vApi.ExecAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(aCall =>
        {
            var vCommand = aCall.Arg<IReadOnlyList<string>>();
            vCalls.Enqueue((vCommand, aCall.Arg<IReadOnlyDictionary<string, string>?>()));
            var vScript = string.Join(' ', vCommand.Skip(1));
            vScripts.Enqueue(vScript);
            return Task.FromResult(new RunPodExecResult(0, vScript.StartsWith("-c d=$(", StringComparison.Ordinal) ? "/ComfyUI/models"
                : vScript.Contains("echo DONE", StringComparison.Ordinal) ? "FAIL"
                : vScript.EndsWith("echo placed", StringComparison.Ordinal) ? "placed" : "started", string.Empty, false));
        });
        var (vComputers, vPath) = RentedVideoEngineTests.Computers(vApi);
        RentedVideoEngineTests.TrackPod(vPath);
        var vServer = new ComfyServerContext(Guid.NewGuid(), "Card", "https://card.test", "", "", "pw", "pod1");
        var vServers = Substitute.For<IComfyServerResolver>();
        vServers.ResolveAsync(vServer.ServerId, Arg.Any<CancellationToken>()).Returns(vServer);
        var vRows = new ConcurrentDictionary<Guid, ModelInstallItem>();
        if (aEarlier is not null)
        {
            aEarlier.ServerId = vServer.ServerId;
            vRows[aEarlier.InstallId] = aEarlier;
        }

        var vRepository = Substitute.For<IModelInstallRepository>();
        vRepository.InsertAsync(Arg.Any<ModelInstallItem>(), Arg.Any<CancellationToken>()).Returns(aCall => { var vItem = aCall.Arg<ModelInstallItem>(); vRows[vItem.InstallId] = vItem; return Task.CompletedTask; });
        vRepository.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(aCall => vRows.GetValueOrDefault(aCall.Arg<Guid>()));
        vRepository.ListAsync(Arg.Any<CancellationToken>()).Returns(_ => vRows.Values.ToList());
        // Every state the earlier row is saved in, as the queue on the screen would read it.
        var vSaved = new List<(string State, long Done, long? Total)>();
        vRepository.UpdateAsync(Arg.Any<ModelInstallItem>(), Arg.Any<CancellationToken>()).Returns(aCall =>
        {
            var vItem = aCall.Arg<ModelInstallItem>();
            if (vItem.InstallId == aEarlier?.InstallId)
            {
                lock (vSaved) vSaved.Add((vItem.State, vItem.DownloadedBytes, vItem.TotalBytes));
            }

            return Task.CompletedTask;
        });
        var vDownloader = Substitute.For<IInstallDownloader>();
        vDownloader.ProbeAsync(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(new InstallProbeResult { ContentLength = H3TextSize, SupportsRanges = true });
        var vHttp = new Answer(HttpStatusCode.OK);
        var vInstaller = new ServerModelInstaller(new HelperClient(vHttp), vHttp, vComputers) { PollInterval = TimeSpan.FromMilliseconds(5) };
        var vService = new ModelInstallService(vRepository, Substitute.For<IModelSourceRepository>(), Substitute.For<IModelSourceTokenStore>(), vDownloader,
            null!, vHttp, NullLogger<ModelInstallService>.Instance, vInstaller, vServers, new HuggingFaceKey(Keys(aSavedKey), vHttp));

        await vService.StartVideoModelsAsync(vServer.ServerId, aModel: aModel);
        var vUntil = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < vUntil && !(aEarlier is not null ? aEarlier.State is InstallStates.Failed or InstallStates.Completed :
            vCalls.Count(aCall => aCall.Command[1] == ServerModelInstaller.FetchScriptPath) >= (aModel == "all" ? RentedVideoModels.Files.Count : 1)))
        {
            await Task.Delay(10);
        }

        lock (vSaved) return (vScripts.ToList(), vRows, vSaved.ToList(), vCalls.ToList());
    }

    [Fact(DisplayName = "REQ-FN-171 Public set needs no enabled sources and never sends a token, even with a saved one")]
    public async Task PublicSetUsesCatalogDestinationsWithoutAuthentication()
    {
        var (_, vRows, _, vCalls) = await InstallVideoModelsWithCallsAsync(Key, aModel: "all");
        var vStarts = vCalls.Where(aCall => aCall.Command[1] == ServerModelInstaller.FetchScriptPath).ToList();
        Assert.Equal(11, vRows.Count);
        Assert.Equal(RentedVideoModels.Files.Count, vStarts.Count);
        Assert.All(vStarts, aCall => Assert.Null(aCall.Env));
        foreach (var vFile in RentedVideoModels.Files)
        {
            Assert.Single(vStarts, aCall => aCall.Command[2] == "/ComfyUI/models/" + vFile.Folder &&
                aCall.Command[3] == vFile.FileName && aCall.Command[4] == vFile.DownloadUrl);
        }
    }

    [Fact(DisplayName = "REQ-UI-207 With a saved Hugging Face key the rented computer fetches signed in, in 8 streams that carry on")]
    public async Task SignedInManyStreams()
    {
        var (vScripts, vRows, _, vCalls) = await InstallVideoModelsWithCallsAsync(Key);

        // The key goes to the rented computer only in the start call's values, and from there to curl on its standard input.
        var vStart = vCalls.First(aCall => aCall.Command[1] == ServerModelInstaller.FetchScriptPath);
        Assert.Equal(Key, vStart.Env![ServerModelInstaller.KeyVariable]);
        var vScript = ServerModelInstaller.FetchScript;
        Assert.Contains("printf 'header = \"Authorization: Bearer %s\"\\n' \"$TRSTUDIO_HF_KEY\" | curl -K - \"$@\"", vScript, StringComparison.Ordinal);
        Assert.Contains("for i in 0 1 2 3 4 5 6 7", vScript, StringComparison.Ordinal);
        Assert.Contains("-r $s-$e -o \"$P\"", vScript, StringComparison.Ordinal);
        // Carrying on: each piece asks only for what it still lacks, into a side file that is added to the piece.
        Assert.Contains("-r $((s+h))-$e -o \"$P.new\"", vScript, StringComparison.Ordinal);
        Assert.Contains("-C - -o", vScript, StringComparison.Ordinal);
        Assert.All(vScripts, aScript => Assert.DoesNotContain(Key, aScript, StringComparison.Ordinal));
        Assert.All(vRows.Values, aRow => Assert.DoesNotContain(Key, aRow.ErrorMessage ?? string.Empty, StringComparison.Ordinal));
    }

    [Fact(DisplayName = "REQ-UI-207 Without a saved Hugging Face key the install works as before, not signed in")]
    public async Task WithoutKeyAsBefore()
    {
        var (vScripts, _, _, vCalls) = await InstallVideoModelsWithCallsAsync(null);

        var vStart = vCalls.First(aCall => aCall.Command[1] == ServerModelInstaller.FetchScriptPath);
        Assert.Null(vStart.Env);
        Assert.All(vScripts, aScript => Assert.DoesNotContain("Authorization", aScript, StringComparison.Ordinal));
        Assert.Contains("until (fetch)", ServerModelInstaller.FetchScript, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-UI-207 The Hugging Face key goes only to huggingface.co over https")]
    public async Task KeyOnlyToHuggingFace()
    {
        var vKey = new HuggingFaceKey(Keys(Key), new Answer(HttpStatusCode.OK));

        Assert.Equal(Key, await vKey.ForAsync(RentedVideoModels.H3Text.DownloadUrl));
        Assert.Null(await vKey.ForAsync("https://example.test/model.safetensors"));
        Assert.Null(await vKey.ForAsync("http://huggingface.co/x/resolve/main/model.safetensors"));
        Assert.Null(await vKey.ForAsync("https://huggingface.co.evil.test/model.safetensors"));
    }

    [Fact(DisplayName = "REQ-UI-207 A key Hugging Face does not know is not kept, and no answer shows the key")]
    public async Task UnknownKeyNotKept()
    {
        var vKeys = Keys(null);
        var vRefused = await new HuggingFaceKey(vKeys, new Answer(HttpStatusCode.Unauthorized)).SaveAsync(Key);
        Assert.False(vRefused.Connected);
        Assert.DoesNotContain(Key, vRefused.Message, StringComparison.Ordinal);
        await vKeys.DidNotReceive().StoreAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());

        var vHttp = new Answer(HttpStatusCode.OK);
        var vSaved = await new HuggingFaceKey(vKeys, vHttp).SaveAsync("  " + Key + "  ");
        Assert.True(vSaved.Connected);
        Assert.DoesNotContain(Key, vSaved.Message, StringComparison.Ordinal);
        await vKeys.Received(1).StoreAsync(HuggingFaceKey.StoreName, Key, Arg.Any<CancellationToken>());
        Assert.Equal(HuggingFaceKey.CheckAddress, Assert.Single(vHttp.Asked).RequestUri!.ToString());

        var vEmpty = await new HuggingFaceKey(vKeys, vHttp).SaveAsync("   ");
        Assert.False(vEmpty.Connected);
        Assert.Single(vHttp.Asked);
    }

    // One file of the set was installed before, on an earlier computer, and is installed again.
    [Fact(DisplayName = "REQ-UI-208 A file installed again starts from nothing and shows its true size, never the earlier install's numbers")]
    public async Task InstalledAgainShowsTrueSize()
    {
        var vEarlier = new ModelInstallItem
        {
            InstallId = Guid.NewGuid(), SourceId = Guid.Empty, ModelName = RentedVideoModels.H3Model.FileName, DownloadUrl = RentedVideoModels.H3Model.DownloadUrl,
            Folder = RentedVideoModels.H3Model.Folder, FileName = RentedVideoModels.H3Model.FileName, State = InstallStates.Completed,
            DownloadedBytes = 1_200_000_000, TotalBytes = 1_200_000_000, SpeedBytesPerSec = 88_000_000, Destination = "old", CreatedUtc = DateTime.UtcNow
        };

        var (_, _, vSaved) = await InstallVideoModelsAsync(null, vEarlier);

        // While it waits it shows nothing of the earlier install; once it starts, its true size and nothing come yet.
        var vWaiting = vSaved.Where(aSave => aSave.State == InstallStates.Queued).ToList();
        Assert.NotEmpty(vWaiting);
        Assert.All(vWaiting, aSave => Assert.Equal((0L, (long?)null), (aSave.Done, aSave.Total)));
        Assert.Equal("Waiting", InstallQueueText.Size(new ModelInstallItem { State = InstallStates.Queued, DownloadedBytes = vWaiting[0].Done, TotalBytes = vWaiting[0].Total }));
        var vStarted = vSaved.First(aSave => aSave.State == InstallStates.Downloading);
        Assert.Equal((0L, (long?)H3TextSize), (vStarted.Done, vStarted.Total));
        Assert.Equal("0.0 / 15.7 GB · 0%", InstallQueueText.Size(new ModelInstallItem { State = vStarted.State, DownloadedBytes = vStarted.Done, TotalBytes = vStarted.Total }));
    }

    [Fact(DisplayName = "REQ-UI-208 A waiting file says Waiting and its size; a slow speed is shown as 0.1 MB/s, not 0")]
    public void QueueWords()
    {
        var vWaiting = new ModelInstallItem { State = "queued", DownloadedBytes = 1_200_000_000, TotalBytes = 1_200_000_000 };
        Assert.Equal("Waiting · 1.2 GB", InstallQueueText.Size(vWaiting));
        Assert.Equal(0, InstallQueueText.Percent(vWaiting));

        var vSlow = new ModelInstallItem { State = "downloading", DownloadedBytes = 140_000_000, TotalBytes = H3TextSize, SpeedBytesPerSec = 100_000 };
        Assert.Equal("0.1 / 15.7 GB · 1% · 0.1 MB/s", InstallQueueText.Size(vSlow));
        Assert.Equal("0.0 MB/s", InstallQueueText.Speed(0));
        Assert.Equal("88 MB/s", InstallQueueText.Speed(88_000_000));
    }

    [Fact(DisplayName = "REQ-UI-208 The speed is what came in the last half minute, 0 once nothing comes")]
    public void TrueSpeed()
    {
        var vStart = new DateTime(2026, 12, 23, 14, 0, 0, DateTimeKind.Utc);
        var vPace = new DownloadPace(TimeSpan.FromMinutes(2));
        vPace.Add(vStart, 0);
        vPace.Add(vStart.AddSeconds(10), 100_000_000);
        Assert.Equal(10_000_000, vPace.BytesPerSecond);
        vPace.Add(vStart.AddSeconds(40), 100_000_000);
        Assert.Equal(0, vPace.BytesPerSecond);
    }

    [Fact(DisplayName = "REQ-UI-208 Slower than 2 MB/s for two minutes gives one plain line with the speed; faster or shorter gives none")]
    public void SlowLine()
    {
        var vStart = new DateTime(2026, 12, 23, 14, 0, 0, DateTimeKind.Utc);
        var vSlow = new DownloadPace(TimeSpan.FromMinutes(2));
        var vFast = new DownloadPace(TimeSpan.FromMinutes(2));
        for (var vSecond = 0; vSecond <= 120; vSecond += 2)
        {
            vSlow.Add(vStart.AddSeconds(vSecond), vSecond * 100_000L);
            vFast.Add(vStart.AddSeconds(vSecond), vSecond * 5_000_000L);
            if (vSecond == 60)
            {
                Assert.Null(vSlow.SlowLine(vStart.AddSeconds(vSecond)));
            }
        }

        var vLine = vSlow.SlowLine(vStart.AddSeconds(120));
        Assert.NotNull(vLine);
        Assert.StartsWith(DownloadPace.SlowStart, vLine);
        Assert.Contains("0.1 MB/s", vLine, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', vLine);
        Assert.Null(vFast.SlowLine(vStart.AddSeconds(120)));
    }

    [Fact(DisplayName = "REQ-UI-208 A slow file on the rented computer gets the slow line on its row, and it goes when the file is in")]
    public async Task SlowLineOnTheRow()
    {
        var vPath = Path.Combine(TestTemp.Root, "trstudio-unit-" + Guid.NewGuid().ToString("N"), "TrStudio.db");
        TrStudioDb.SqliteDatabaseMigrator.MigrateDatabase(vPath);
        var vDb = new DbConnectionFactory(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [LocalStoreOptions.DatabasePathKey] = vPath }).Build());
        using (var vConnection = await vDb.CreateOpenConnectionAsync(CancellationToken.None))
        {
            await vConnection.ExecuteAsync("""INSERT INTO "RunPodComputer" ("PodId", "CardId", "CardName", "PricePerHour", "PasswordEnc", "StartedUtc", "LastUsedUtc") VALUES ('p1', 'c', 'C', 1, '', @aNow, @aNow)""", new { aNow = DateTime.UtcNow });
        }

        var vLooks = 0;
        var vApi = Substitute.For<IRunPodPodApi>();
        vApi.ExecAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(aCall =>
        {
            var vScript = aCall.Arg<IReadOnlyList<string>>()[^1];
            var vOut = vScript.StartsWith("d=$(", StringComparison.Ordinal) ? "/ComfyUI/models"
                : vScript.EndsWith("echo placed", StringComparison.Ordinal) ? "placed"
                : !vScript.Contains("echo DONE", StringComparison.Ordinal) ? "ok"
                : ++vLooks == 1 ? "FAIL"
                : vLooks < 60 ? $"RUN {vLooks * 10}"
                : "DONE 900";
            return new RunPodExecResult(0, vOut, string.Empty, false);
        });
        var vComfy = new ListsFile("big.safetensors");
        var vComputers = new RunPodComputerService(vApi, vDb, new AppSettingStore(vDb), vComfy, NullLogger<RunPodComputerService>.Instance);
        var vInstaller = new ServerModelInstaller(new HelperClient(vComfy), vComfy, vComputers)
        {
            PollInterval = TimeSpan.FromMilliseconds(5), StallLimit = TimeSpan.FromMinutes(5), SlowLimit = TimeSpan.FromMilliseconds(40)
        };
        var vServer = new ComfyServerContext(Guid.NewGuid(), "RunPod", "http://pod.test", string.Empty, string.Empty) { RunPodPodId = "p1", Password = "x" };
        var vItem = new ModelInstallItem { InstallId = Guid.NewGuid(), DownloadUrl = "https://example.test/big.safetensors", Folder = "vae", FileName = "big.safetensors", TotalBytes = 900 };
        var vNotes = new List<string>();

        var vProblem = await vInstaller.RunAsync(vItem, vServer, null, aRow =>
        {
            if (aRow.ErrorMessage is { } vNote) vNotes.Add(vNote);
            return Task.CompletedTask;
        }, CancellationToken.None);

        Assert.Null(vProblem);
        var vSlow = vNotes.Where(aNote => aNote.StartsWith(DownloadPace.SlowStart, StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(vSlow);
        Assert.All(vSlow, aNote => Assert.Matches(@"\d+\.\d MB/s", aNote));
        Assert.Null(vItem.ErrorMessage);
    }

    [Fact(DisplayName = "REQ-UI-208 The cost of the rented computer stays in sight beside the queue while it runs")]
    public void CostLine()
    {
        var vComputer = new RunPodComputerView { State = "Running", PricePerHour = 2.69m, RanSeconds = 14 * 60, CostSoFar = 0.638m };
        Assert.Equal("Rented computer · $2.69 an hour · ran 0:14 · $0.638 so far", InstallQueueText.Cost(vComputer));
        Assert.Null(InstallQueueText.Cost(new RunPodComputerView { State = "Stopped" }));
        Assert.Null(InstallQueueText.Cost(null));
    }

    private sealed class ListsFile : HttpMessageHandler, IHttpClientFactory
    {
        private readonly string objName;

        public ListsFile(string aName) => objName = aName;

        public HttpClient CreateClient(string aName) => new(this, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"[\"{objName}\"]") });
    }
}
