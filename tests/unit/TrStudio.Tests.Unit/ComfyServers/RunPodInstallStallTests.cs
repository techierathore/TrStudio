using System.Net;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Install;
using TrStudio.Models.Entities;

namespace TrStudio.Tests.Unit.ComfyServers;

/// <summary>REQ-FN-171 (owner, 23 Dec 2026): a download on the RunPod computer that stops moving is noticed and started again.</summary>
public class RunPodInstallStallTests
{
    private const string FileName = "big.safetensors";

    private sealed class Comfy : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string aName) => new(this, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"[\"{FileName}\"]") });
    }

    private readonly List<string> objScripts = new();
    private readonly List<string> objNotes = new();

    private async Task<string?> InstallAsync(Func<string, string> aLook, CancellationToken aToken = default, bool aStopFails = false)
    {
        var vPath = Path.Combine(TestTemp.Root, "trstudio-unit-" + Guid.NewGuid().ToString("N"), "TrStudio.db");
        TrStudioDb.SqliteDatabaseMigrator.MigrateDatabase(vPath);
        var vDb = new DbConnectionFactory(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [LocalStoreOptions.DatabasePathKey] = vPath }).Build());
        using (var vConnection = await vDb.CreateOpenConnectionAsync(CancellationToken.None))
        {
            await vConnection.ExecuteAsync("""INSERT INTO "RunPodComputer" ("PodId", "CardId", "CardName", "PricePerHour", "PasswordEnc", "StartedUtc", "LastUsedUtc") VALUES ('p1', 'c', 'C', 1, '', @aNow, @aNow)""", new { aNow = DateTime.UtcNow });
        }

        var vApi = Substitute.For<IRunPodPodApi>();
        vApi.ExecAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(aCall =>
        {
            var vCommand = aCall.Arg<IReadOnlyList<string>>();
            // A file's start is the placed script called with its folder, name and address.
            var vScript = vCommand[1] == ServerModelInstaller.FetchScriptPath ? "START " + string.Join(' ', vCommand) : vCommand[^1];
            objScripts.Add(vScript);
            if (aStopFails && IsStop(vScript))
            {
                return new RunPodExecResult(1, "", "", false);
            }

            return new RunPodExecResult(0, vScript.StartsWith("d=$(", StringComparison.Ordinal) ? "/ComfyUI/models" : vScript.EndsWith("echo placed", StringComparison.Ordinal) ? "placed" : vScript.Contains("echo DONE", StringComparison.Ordinal) ? aLook(vScript) : "ok", string.Empty, false);
        });
        var vComfy = new Comfy();
        var vComputers = new RunPodComputerService(vApi, vDb, new AppSettingStore(vDb), vComfy, NullLogger<RunPodComputerService>.Instance);
        var vInstaller = new ServerModelInstaller(new HelperClient(vComfy), vComfy, vComputers) { PollInterval = TimeSpan.FromMilliseconds(5), StallLimit = TimeSpan.FromMilliseconds(60) };
        var vServer = new ComfyServerContext(Guid.NewGuid(), "RunPod", "http://pod.test", string.Empty, string.Empty) { RunPodPodId = "p1", Password = "x" };
        var vItem = new ModelInstallItem { InstallId = Guid.NewGuid(), DownloadUrl = "https://example.test/" + FileName, Folder = "vae", FileName = FileName };
        return await vInstaller.RunAsync(vItem, vServer, null, aItem =>
        {
            if (aItem.ErrorMessage is { } vNote) objNotes.Add(vNote);
            return Task.CompletedTask;
        }, aToken);
    }

    private int Starts => objScripts.Count(aScript => aScript.StartsWith("START ", StringComparison.Ordinal));

    private static bool IsStop(string aScript) => aScript.Contains("/bin/kill", StringComparison.Ordinal);

    private int Stops => objScripts.Count(IsStop);

    [Fact(DisplayName = "REQ-FN-171 StalledDownload_IsEndedAndStartedAgain_ThenFinishes")]
    public async Task REQ_FN_171_StalledDownload_IsEndedAndStartedAgain_ThenFinishes()
    {
        var vLooks = 0;
        Assert.Null(await InstallAsync(_ => vLooks++ == 0 ? "FAIL" : Starts < 2 ? "RUN 377" : "DONE 900"));
        Assert.Equal(2, Starts);
        Assert.Equal(1, Stops);
        Assert.Contains("try 1 of 5", Assert.Single(objNotes.Distinct()));
        Assert.All(objScripts.Where(aScript => aScript.StartsWith("START ", StringComparison.Ordinal)), aScript => Assert.Equal($"START sh {ServerModelInstaller.FetchScriptPath} /ComfyUI/models/vae {FileName} https://example.test/{FileName}", aScript));
    }

    [Fact(DisplayName = "REQ-FN-171 DownloadThatNeverMoves_FailsInPlainWords")]
    public async Task REQ_FN_171_DownloadThatNeverMoves_FailsInPlainWords()
    {
        var vLooks = 0;
        Assert.Contains("stopped moving", await InstallAsync(_ => vLooks++ == 0 ? "FAIL" : "RUN 377"));
        Assert.Equal(1 + ServerModelInstaller.StallRestarts, Starts);
    }

    [Fact(DisplayName = "REQ-FN-171 RunningDownload_IsFollowed_NeverStartedTwice")]
    public async Task REQ_FN_171_RunningDownload_IsFollowed_NeverStartedTwice()
    {
        var vLooks = 0;
        Assert.Null(await InstallAsync(_ => vLooks++ < 3 ? $"RUN {vLooks}" : "DONE 9"));
        Assert.Equal(0, Starts);
    }

    [Fact(DisplayName = "REQ-FN-171 LookAndStop_NeverFindTheirOwnCommandLine")]
    public async Task REQ_FN_171_LookAndStop_NeverFindTheirOwnCommandLine()
    {
        var vLooks = 0;
        await InstallAsync(_ => vLooks++ == 0 ? "FAIL" : Starts < 2 ? "RUN 1" : "DONE 2");
        Assert.Equal(1, Stops);
        foreach (var vScript in objScripts.Where(aScript => IsStop(aScript) || aScript.Contains("echo DONE", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain("pgrep", vScript, StringComparison.Ordinal);
            Assert.DoesNotContain("pkill", vScript, StringComparison.Ordinal);
            Assert.Contains(FileName + ".lock", vScript, StringComparison.Ordinal);
        }
    }

    [Fact(DisplayName = "REQ-FN-171 No second writer starts if the pod cannot confirm the first stopped")]
    public async Task RefusedStopNeverRestarts()
    {
        var vLooks = 0;
        var vError = await InstallAsync(_ => vLooks++ == 0 ? "FAIL" : "RUN 12", aStopFails: true);
        Assert.Contains("Resume", vError);
        Assert.Equal(1, Stops);
        Assert.Equal(1, Starts);
    }

    [Fact(DisplayName = "REQ-FN-171 The last curl failure is shown when the worker exits")]
    public async Task ExitedWorkerDoesNotPollForever()
    {
        var vLooks = 0;
        var vError = await InstallAsync(_ => ++vLooks switch { 1 => "FAIL", 2 => "RUN 137", _ => "FAIL\nTransfer failed after 6 attempts (exit 28)." });
        Assert.Contains("exit 28", vError);
        Assert.Equal(3, vLooks);
        Assert.Equal(1, Starts);
        Assert.Equal(0, Stops);
    }

    [Fact(DisplayName = "REQ-FN-171 Intermittent bytes do not reset the restart budget")]
    public async Task IntermittentStallIsBounded()
    {
        using var vDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var vError = await InstallAsync(_ => Starts == 0 ? "FAIL" : $"RUN {Starts}", vDeadline.Token);
        Assert.Contains("stopped moving", vError);
        Assert.Equal(1 + ServerModelInstaller.StallRestarts, Starts);
    }
}
