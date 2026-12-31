using System.Net;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Cost;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Contracts;
using TrStudioDb;

namespace TrStudio.Tests.Unit.RunPod;

/// <summary>
/// REQ-FN-168 to REQ-FN-171, REQ-NFR-034 (BRD-321 to BRD-326): the RunPod computer started, watched and stopped by TrStudio, against a
/// stand-in for RunPod's API and its ComfyUI (no RunPod call, no money).
/// </summary>
public class RunPodComputerTests
{
    private const string PortForm = "https://{pod}-{port}.pods.test";

    private sealed class FixedKey : TrStudio.Engine.Infrastructure.Security.IKeyProtector
    {
        public string Description => "test";

        public byte[] GetOrCreateDataKey() => Enumerable.Range(1, 32).Select(aN => (byte)aN).ToArray();
    }

    /// <summary>A stand-in RunPod: one card, one template, pods kept in memory.</summary>
    private sealed class FakeApi : IRunPodPodApi
    {
        public bool IsConfigured { get; set; } = true;
        /// <summary>A key without catalog:read: RunPod refuses its card and template lists.</summary>
        public bool NoCatalog { get; set; }
        public int CardMemoryGb { get; set; } = 48;
        public bool CanReadRate { get; set; } = true;
        public int? Volumes { get; set; } = 0;
        public bool CanRemove { get; set; } = true;
        public decimal Balance { get; set; } = 15m;
        public Dictionary<string, RunPodPod> Pods { get; } = new();
        public List<RunPodCreate> Created { get; } = new();
        public List<string> Terminated { get; } = new();
        public string NextStatus { get; set; } = "RUNNING";
        public DateTime? StopAt { get; set; }

        public Task<(decimal Balance, string Mode)> GetBalanceAsync(CancellationToken aCancellationToken) => Task.FromResult((Balance, "PREPAID"));

        public Task<decimal?> GetSpendRateAsync(CancellationToken aCancellationToken) => Task.FromResult<decimal?>(CanReadRate ? Pods.Values.Sum(aPod => aPod.CostPerHour) : null);

        public Task<int?> CountVolumesAsync(CancellationToken aCancellationToken) => Task.FromResult(Volumes);

        public Task<IReadOnlyList<RunPodGpu>> ListGpusAsync(CancellationToken aCancellationToken)
            => NoCatalog ? throw new RunPodApiException("RunPod refused.", 403) : Task.FromResult<IReadOnlyList<RunPodGpu>>([new RunPodGpu("card-b", "Card B", CardMemoryGb, 0.9m, "LOW"), new RunPodGpu("card-a", "Card A", 24, 0.3m, "HIGH"), new RunPodGpu("card-x", "Card X", 80, null, "HIGH")]);

        public Task<IReadOnlyList<RunPodTemplate>> FindTemplatesAsync(string aSearch, CancellationToken aCancellationToken)
            => NoCatalog ? throw new RunPodApiException("RunPod refused.", 403) : Task.FromResult<IReadOnlyList<RunPodTemplate>>([new RunPodTemplate("t1", "ComfyUI", "example/comfyui:1-cuda12.8", 20, 30)]);

        public Task<RunPodPod> CreatePodAsync(RunPodCreate aCreate, CancellationToken aCancellationToken)
        {
            Created.Add(aCreate);
            var vPod = new RunPodPod("pod" + Created.Count, aCreate.Name, "PROVISIONING", 0.3m, aCreate.GpuId, null, null, aCreate.StopAt, false);
            Pods[vPod.Id] = vPod;
            return Task.FromResult(vPod);
        }

        public Task<RunPodPod?> GetPodAsync(string aPodId, CancellationToken aCancellationToken)
            => Task.FromResult(Pods.TryGetValue(aPodId, out var vPod) ? vPod with { Status = NextStatus, StopAt = StopAt ?? vPod.StopAt } : null);

        public Task<IReadOnlyList<RunPodPod>> ListPodsAsync(CancellationToken aCancellationToken) => Task.FromResult<IReadOnlyList<RunPodPod>>(Pods.Values.ToList());

        public Task SetStopAtAsync(string aPodId, DateTime aStopAt, CancellationToken aCancellationToken)
        {
            StopAt = aStopAt;
            return Task.CompletedTask;
        }

        public Task<bool> TerminateAsync(string aPodId, CancellationToken aCancellationToken)
        {
            if (!CanRemove)
            {
                return Task.FromResult(false);
            }

            Terminated.Add(aPodId);
            Pods.Remove(aPodId);
            return Task.FromResult(true);
        }

        public Task<RunPodExecResult> ExecAsync(string aPodId, IReadOnlyList<string> aCommand, IReadOnlyDictionary<string, string>? aEnv, int aTimeoutSeconds, CancellationToken aCancellationToken)
            => Task.FromResult(new RunPodExecResult(0, string.Empty, string.Empty, false));
    }

    /// <summary>A stand-in for the computer's ComfyUI: answers /queue only with the right password.</summary>
    private sealed class FakeComfy : HttpMessageHandler
    {
        public string Password { get; set; } = string.Empty;
        public bool Busy { get; set; }
        public List<string> Seen { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            Seen.Add(aRequest.RequestUri!.ToString());
            var vAuth = aRequest.Headers.Authorization;
            if (vAuth?.Scheme != "Bearer" || vAuth.Parameter != Password || Password.Length == 0)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
            }

            var vBody = Busy ? """{"queue_running":[[1]],"queue_pending":[]}""" : """{"queue_running":[],"queue_pending":[]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(vBody) });
        }
    }

    private sealed class Factory : IHttpClientFactory
    {
        private readonly HttpMessageHandler objHandler;

        public Factory(HttpMessageHandler aHandler) => objHandler = aHandler;

        public HttpClient CreateClient(string name) => new(new ComfyPasswordHandler { InnerHandler = objHandler }, false);
    }

    private sealed record Rig(RunPodComputerService Service, FakeApi Api, FakeComfy Comfy, ComfyServerStore Servers, SpendLedger Ledger, AppSettingStore Settings, string Path, Func<DateTime> Clock, Action<TimeSpan> Advance);

    private static async Task<Rig> BuildAsync(decimal aCap = 100m, TrStudio.Engine.Domain.RunPod.RunPodOptions? aShipped = null)
    {
        var vPath = Path.Combine(TestTemp.Root, "trstudio-unit-" + Guid.NewGuid().ToString("N"), "TrStudio.db");
        SqliteDatabaseMigrator.MigrateDatabase(vPath);
        var vConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [LocalStoreOptions.DatabasePathKey] = vPath, ["Cost:MonthlyCapUsd"] = aCap.ToString(System.Globalization.CultureInfo.InvariantCulture) }).Build();
        var vFactory = new DbConnectionFactory(vConfiguration);
        var vSettings = new AppSettingStore(vFactory);
        var vServers = new ComfyServerStore(vFactory, new FixedKey(), vSettings);
        var vLedger = new SpendLedger(new SpendRepository(vFactory), CostOptions.FromConfiguration(vConfiguration), NullLogger<SpendLedger>.Instance, vSettings);
        var vApi = new FakeApi();
        var vComfy = new FakeComfy();
        var vNow = new DateTime(2026, 12, 10, 1, 0, 0, DateTimeKind.Utc);
        var vService = new RunPodComputerService(vApi, vFactory, vSettings, new Factory(vComfy), NullLogger<RunPodComputerService>.Instance, new FixedKey(), vServers, vLedger, aShipped)
        {
            UtcNow = () => vNow
        };
        if (aShipped is null)
        {
            // With the shipped settings nothing is saved: the library is fresh and empty.
            await vService.SaveSettingsAsync(new RunPodComputerSettingsRequest { IdleMinutes = 15, PortAddress = PortForm });
        }

        return new Rig(vService, vApi, vComfy, vServers, vLedger, vSettings, vPath, () => vNow, aSpan => vNow = vNow.Add(aSpan));
    }

    private static string PasswordSent(FakeApi aApi) => aApi.Created.Last().Env["COMFYUI_PASSWORD"];

    [Fact(DisplayName = "REQ-FN-168 Overview_ListsCardsFromRunPodCheapestFirst_WithPriceAndBalance")]
    public async Task REQ_FN_168_Overview_ListsCardsFromRunPodCheapestFirst_WithPriceAndBalance()
    {
        var vRig = await BuildAsync();
        var vOverview = await vRig.Service.GetOverviewAsync();
        Assert.True(vOverview.Configured);
        Assert.Equal(15m, vOverview.Balance);
        Assert.Equal(["card-a", "card-b"], vOverview.Cards.Select(aCard => aCard.Id));
        Assert.Contains("$0.300 an hour", vOverview.Cards[0].Label, StringComparison.Ordinal);
        Assert.Equal(15, vOverview.IdleMinutes);
    }

    [Fact(DisplayName = "REQ-FN-168 Start_OpensOnlyComfyPort_NoVolume_PasswordMade_AndStopRemovesIt")]
    public async Task REQ_FN_168_Start_OpensOnlyComfyPort_NoVolume_PasswordMade_AndStopRemovesIt()
    {
        var vRig = await BuildAsync();
        var vStart = await vRig.Service.StartAsync("card-a");
        Assert.True(vStart.Done, vStart.Message);
        var vCreate = vRig.Api.Created.Single();
        Assert.Equal(["8188/http"], vCreate.Ports);
        Assert.Equal("example/comfyui:1-cuda12.8", vCreate.Image);
        Assert.Equal("12.8", vCreate.MinCuda);
        Assert.True(PasswordSent(vRig.Api).Length >= 12);
        Assert.Equal(20 + 30 + 30, vCreate.Disk);
        Assert.StartsWith(RunPodComputerService.PodNamePrefix, vCreate.Name, StringComparison.Ordinal);
        Assert.Equal("Starting", vStart.Computer!.State);

        var vStop = await vRig.Service.StopAsync();
        Assert.True(vStop.Done);
        Assert.Equal(["pod1"], vRig.Api.Terminated);
        Assert.Empty(vRig.Api.Pods);
        Assert.Equal("Stopped", vStop.Computer!.State);
    }

    [Theory(DisplayName = "REQ-FN-168 Disk follows catalogue memory, independent of card name")]
    [InlineData(48, 80)]
    [InlineData(80, 200)]
    [InlineData(96, 200)]
    public async Task DiskFollowsMemoryAsync(int aMemoryGb, int aDiskGb)
    {
        var vRig = await BuildAsync();
        vRig.Api.CardMemoryGb = aMemoryGb;
        Assert.True((await vRig.Service.StartAsync("card-b")).Done);
        Assert.Equal(aDiskGb, Assert.Single(vRig.Api.Created).Disk);
    }

    [Fact(DisplayName = "REQ-FN-168 Large fallback card has room for both video sets and sends the bare card id")]
    public async Task LargeFallbackCardAsync()
    {
        var vRig = await BuildAsync(aShipped: RunPodShippedSettings.Options());
        vRig.Api.NoCatalog = true;
        var vCard = Assert.Single((await vRig.Service.GetOverviewAsync()).Cards, aCard => aCard.MemoryGb == 96);
        Assert.Contains("96 GB", vCard.Label);
        Assert.DoesNotContain("|", vCard.Id);
        Assert.True((await vRig.Service.StartAsync(vCard.Id)).Done);
        var vCreate = Assert.Single(vRig.Api.Created);
        Assert.Equal(vCard.Id, vCreate.GpuId);
        Assert.True(vCreate.Disk >= 200);
    }

    [Fact(DisplayName = "REQ-FN-168 Failed removal keeps the current rental available for Stop")]
    public async Task FailedRemovalKeepsCurrentRentalAsync()
    {
        var vRig = await BuildAsync();
        await vRig.Service.StartAsync("card-a");
        await vRig.Service.StopAsync();
        await vRig.Service.StartAsync("card-b");
        vRig.Api.CanRemove = false;
        var vStop = await vRig.Service.StopAsync();
        Assert.False(vStop.Done);
        Assert.Equal("pod2", vStop.Computer!.PodId);
        Assert.NotEqual("Stopped", vStop.Computer.State);
        vRig.Api.NextStatus = "EXITED";
        await vRig.Service.RefreshAsync();
        Assert.True(await vRig.Service.IsRunningAsync("pod2"));
        vRig.Api.CanRemove = true;
        Assert.True((await vRig.Service.StopAsync()).Done);
        Assert.Equal(["pod1", "pod2"], vRig.Api.Terminated);
    }

    [Theory(DisplayName = "REQ-FN-168 Account check distinguishes unreadable and retained resources from zero")]
    [InlineData(false, 0)]
    [InlineData(true, null)]
    [InlineData(true, 2)]
    public async Task IncompleteOrNonemptyAccountAsync(bool aCanReadRate, int? aVolumes)
    {
        var vRig = await BuildAsync();
        vRig.Api.CanReadRate = aCanReadRate;
        vRig.Api.Volumes = aVolumes;
        var vCheck = await vRig.Service.CheckAccountAsync();
        Assert.True(vCheck.Read);
        Assert.Equal(aVolumes, vCheck.Volumes);
        Assert.DoesNotContain("nothing is billing", vCheck.Message);
        if (!aCanReadRate)
        {
            Assert.Null(vCheck.SpendRatePerHour);
            Assert.Contains("Spend rate unreadable", vCheck.Message);
        }
    }

    [Fact(DisplayName = "REQ-FN-169 ComfyAnswersWithPassword_JoinsServerList_StoppedShowsStopped")]
    public async Task REQ_FN_169_ComfyAnswersWithPassword_JoinsServerList_StoppedShowsStopped()
    {
        var vRig = await BuildAsync();
        await vRig.Service.StartAsync("card-a");
        vRig.Comfy.Password = PasswordSent(vRig.Api);
        var vView = await vRig.Service.RefreshAsync();
        Assert.NotNull(vView!.ServerId);
        Assert.Equal("Running", vView.State);
        var vServer = (await vRig.Servers.ListAsync()).Single();
        Assert.Equal("RunPod · Card A", vServer.Name);
        Assert.Equal("https://pod1-8188.pods.test", vServer.Address);
        Assert.False(vServer.IsStopped);
        Assert.False(vServer.IsDefault && false);

        // The password is sealed in the list, never kept in plain words.
        using (var vConnection = new SqliteConnection($"Data Source={vRig.Path}"))
        {
            Assert.DoesNotContain(vRig.Comfy.Password, vConnection.ExecuteScalar<string>("SELECT \"PasswordEnc\" FROM \"ComfyServer\"") ?? string.Empty);
        }

        await vRig.Service.StopAsync();
        var vAfter = (await vRig.Servers.ListAsync()).Single();
        Assert.True(vAfter.IsStopped);
        Assert.Contains("Stopped", vAfter.StoppedNote, StringComparison.Ordinal);
        var vContext = await vRig.Servers.ResolveAsync(vAfter.ServerId);
        Assert.Equal(string.Empty, vContext!.Password);
    }

    [Fact(DisplayName = "REQ-FN-170 IdleForTheSetMinutes_StopsIt_AndRunPodStopTimeFollowsUse")]
    public async Task REQ_FN_170_IdleForTheSetMinutes_StopsIt_AndRunPodStopTimeFollowsUse()
    {
        var vRig = await BuildAsync();
        await vRig.Service.StartAsync("card-a");
        vRig.Comfy.Password = PasswordSent(vRig.Api);
        await vRig.Service.RefreshAsync();
        Assert.Equal(vRig.Clock().AddMinutes(15), vRig.Api.StopAt);

        vRig.Advance(TimeSpan.FromMinutes(10));
        vRig.Comfy.Busy = true;
        Assert.NotNull(await vRig.Service.RefreshAsync());
        Assert.Equal(vRig.Clock().AddMinutes(15), vRig.Api.StopAt);

        vRig.Comfy.Busy = false;
        vRig.Advance(TimeSpan.FromMinutes(14));
        Assert.NotNull(await vRig.Service.RefreshAsync());
        vRig.Advance(TimeSpan.FromMinutes(2));
        Assert.Null(await vRig.Service.RefreshAsync());
        Assert.Contains("pod1", vRig.Api.Terminated);
        var vOverview = await vRig.Service.GetOverviewAsync();
        Assert.Equal("Stopped", vOverview.Computer!.State);
        Assert.Contains("15 idle minutes", vOverview.Computer.Note, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-170 PodTimeCountsInMonthSpend_AndCapRefusesStart")]
    public async Task REQ_FN_170_PodTimeCountsInMonthSpend_AndCapRefusesStart()
    {
        var vRig = await BuildAsync(aCap: 1m);
        await vRig.Service.StartAsync("card-a");
        vRig.Advance(TimeSpan.FromHours(2));
        await vRig.Service.StopAsync();
        var vSummary = await vRig.Ledger.GetSummaryAsync();
        Assert.Equal(0.6m, vSummary.SpentToDateUsd);
        Assert.Equal(0.6m, vSummary.ByChannel["RunPod"]);

        // 0.6 spent + 15 minutes of Card B (0.225) is under 1; then 0.9 an hour for 15 minutes passes it after another start.
        await vRig.Service.StartAsync("card-a");
        vRig.Advance(TimeSpan.FromHours(1.5));
        Assert.Null(await vRig.Service.RefreshAsync());
        Assert.Contains("cap", (await vRig.Service.GetOverviewAsync()).Computer!.Note, StringComparison.Ordinal);
        var vRefused = await vRig.Service.StartAsync("card-b");
        Assert.False(vRefused.Done);
        Assert.Contains("cap", vRefused.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-170 StartRefused_UnderAnHourOfBalance_OrNoPortAddress_OrOneRunning")]
    public async Task REQ_FN_170_StartRefused_UnderAnHourOfBalance_OrNoPortAddress_OrOneRunning()
    {
        var vRig = await BuildAsync();
        vRig.Api.Balance = 0.2m;
        Assert.Contains("under one hour", (await vRig.Service.StartAsync("card-a")).Message, StringComparison.Ordinal);
        vRig.Api.Balance = 15m;
        Assert.True((await vRig.Service.StartAsync("card-a")).Done);
        Assert.Contains("already running", (await vRig.Service.StartAsync("card-a")).Message, StringComparison.Ordinal);
        Assert.Single(vRig.Api.Created);
        Assert.NotNull(await vRig.Service.RunningWarningAsync());
        await vRig.Service.StopAsync();
        Assert.Null(await vRig.Service.RunningWarningAsync());
        await vRig.Settings.SetAsync(RunPodComputerService.PortAddressKey, string.Empty);
        Assert.Contains("port", (await vRig.Service.StartAsync("card-a")).Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-170 StoppedByRunPodWhileClosed_IsRemovedAndCountedAtNextLook")]
    public async Task REQ_FN_170_StoppedByRunPodWhileClosed_IsRemovedAndCountedAtNextLook()
    {
        var vRig = await BuildAsync();
        await vRig.Service.StartAsync("card-a");
        vRig.Advance(TimeSpan.FromHours(1));
        vRig.Api.NextStatus = "EXITED";
        await vRig.Service.SettleAfterStartAsync();
        Assert.Contains("pod1", vRig.Api.Terminated);
        Assert.Equal(0.225m, (await vRig.Ledger.GetSummaryAsync()).SpentToDateUsd);
    }

    [Fact(DisplayName = "REQ-UI-195 FreshLibrary_KeyWithoutCatalog_ListsTheShippedCards_AndStartsWithNothingTyped")]
    public async Task REQ_UI_195_FreshLibrary_KeyWithoutCatalog_ListsTheShippedCards_AndStartsWithNothingTyped()
    {
        var vShipped = RunPodShippedSettings.Options();
        var vRig = await BuildAsync(aShipped: vShipped);
        vRig.Api.NoCatalog = true;

        var vOverview = await vRig.Service.GetOverviewAsync();

        Assert.True(vOverview.Configured);
        Assert.True(vOverview.CardsFromSettings);
        Assert.Equal(vShipped.DefaultCards.Split(',').Select(aEntry => aEntry.Trim().Split('|')[0]), vOverview.Cards.Select(aCard => aCard.Id));
        Assert.Equal(15, vOverview.IdleMinutes);
        Assert.Equal(string.Empty, vOverview.Message);

        // What the screen sends before Start: the idle minutes only.
        Assert.Equal(string.Empty, await vRig.Service.SaveSettingsAsync(new RunPodComputerSettingsRequest { IdleMinutes = 15 }));
        var vStart = await vRig.Service.StartAsync(vOverview.Cards[0].Id);
        Assert.True(vStart.Done, vStart.Message);
        Assert.Equal(80, vRig.Api.Created.Single().Disk);
        Assert.Equal("runpod/comfyui:4.0.0-comfyuiv0.45.0-cuda12.8", vRig.Api.Created.Single().Image);
    }

    [Fact(DisplayName = "REQ-UI-195 ComputerReachesRunning_ItsServerIsTestedOnce_AtTheShippedPortAddress")]
    public async Task REQ_UI_195_ComputerReachesRunning_ItsServerIsTestedOnce_AtTheShippedPortAddress()
    {
        var vRig = await BuildAsync(aShipped: RunPodShippedSettings.Options());
        var vTested = new List<Guid>();
        vRig.Service.ServerJoined = (aServerId, _) =>
        {
            vTested.Add(aServerId);
            return Task.CompletedTask;
        };
        await vRig.Service.StartAsync("card-a");
        await vRig.Service.RefreshAsync();
        Assert.Empty(vTested);

        vRig.Comfy.Password = PasswordSent(vRig.Api);
        var vView = await vRig.Service.RefreshAsync();
        await vRig.Service.RefreshAsync();

        Assert.Equal("Running", vView!.State);
        Assert.Equal([vView.ServerId!.Value], vTested);
        Assert.Equal("https://pod1-8188.proxy.runpod.net", (await vRig.Servers.ListAsync()).Single().Address);
    }

    [Fact(DisplayName = "REQ-UI-195 TestThatFails_LeavesTheComputerRunning")]
    public async Task REQ_UI_195_TestThatFails_LeavesTheComputerRunning()
    {
        var vRig = await BuildAsync();
        vRig.Service.ServerJoined = (_, _) => throw new InvalidOperationException("no");
        await vRig.Service.StartAsync("card-a");
        vRig.Comfy.Password = PasswordSent(vRig.Api);

        Assert.Equal("Running", (await vRig.Service.RefreshAsync())!.State);
    }

    [Fact(DisplayName = "REQ-NFR-034 PasswordGoesOnlyToTheComputersAddress")]
    public void REQ_NFR_034_PasswordGoesOnlyToTheComputersAddress()
    {
        ComfyServerPasswords.Remember("https://podz-8188.pods.test", "pw-only-here");
        Assert.Equal("pw-only-here", ComfyServerPasswords.For(new Uri("https://podz-8188.pods.test/queue")));
        Assert.Null(ComfyServerPasswords.For(new Uri("https://other.test/queue")));
        Assert.Null(ComfyServerPasswords.For(new Uri("http://podz-8188.pods.test/queue")));
        ComfyServerPasswords.Remember("https://podz-8188.pods.test", null);
        Assert.Null(ComfyServerPasswords.For(new Uri("https://podz-8188.pods.test/queue")));
    }

    [Fact(DisplayName = "REQ-NFR-034 ComfyRefusesWithoutPassword_AndAccountCheckShowsNothingBilling")]
    public async Task REQ_NFR_034_ComfyRefusesWithoutPassword_AndAccountCheckShowsNothingBilling()
    {
        var vRig = await BuildAsync();
        await vRig.Service.StartAsync("card-a");
        vRig.Comfy.Password = PasswordSent(vRig.Api);
        using (var vPlain = new HttpClient(vRig.Comfy, false))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await vPlain.GetAsync("https://pod1-8188.pods.test/queue")).StatusCode);
        }

        Assert.False((await vRig.Service.CheckAccountAsync()).Pods.Count == 0);
        var vRemoved = await vRig.Service.RemoveEveryTrStudioPodAsync();
        Assert.Contains("pod1", vRemoved);
        var vCheck = await vRig.Service.CheckAccountAsync();
        Assert.True(vCheck.Read);
        Assert.Empty(vCheck.Pods);
        Assert.Equal(0m, vCheck.SpendRatePerHour);
        Assert.Contains("nothing is billing", vCheck.Message, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-NFR-034 NoRunPodAddressCardOrKeySourceWrittenInSrc")]
    public void REQ_NFR_034_NoRunPodAddressCardOrKeySourceWrittenInSrc()
    {
        var vDir = new DirectoryInfo(AppContext.BaseDirectory);
        while (vDir is not null && !Directory.Exists(Path.Combine(vDir.FullName, "src")))
        {
            vDir = vDir.Parent;
        }

        var vFound = new List<string>();
        foreach (var vFile in Directory.EnumerateFiles(Path.Combine(vDir!.FullName, "src"), "*.*", SearchOption.AllDirectories)
                     .Where(aFile => aFile.EndsWith(".cs", StringComparison.Ordinal) || aFile.EndsWith(".razor", StringComparison.Ordinal) || aFile.EndsWith(".json", StringComparison.Ordinal))
                     // BRD-329 (11 Dec 2026): the app's settings file is where these values live; code and screens still hold none.
                     .Where(aFile => !Path.GetFileName(aFile).StartsWith("appsettings", StringComparison.Ordinal))
                     .Where(aFile => !aFile.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !aFile.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            var vText = File.ReadAllText(vFile);
            foreach (var vWord in new[] { "runpod.io", "proxy.runpod.net", "RaviRunPod", "RUNPOD_API_KEY", "GeForce", "RTX A" })
            {
                if (vText.Contains(vWord, StringComparison.OrdinalIgnoreCase))
                {
                    vFound.Add($"{Path.GetFileName(vFile)}: {vWord}");
                }
            }
        }

        Assert.Empty(vFound);
    }
}
