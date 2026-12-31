using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Install;
using TrStudio.Engine.Domain.RunPod;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Install;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Venice;
using TrStudio.Tests.Unit.RunPod;
using TrStudioUI.Pages.Admin;

namespace TrStudio.Tests.Unit.ComfyServers;

/// <summary>
/// Jarvis, 23 Dec 2026: with the Hugging Face key saved, RunPod answered 422 "Request validation failed" for all 11 files of Install video
/// models. RunPod's own page for the call (docs.runpod.io, Run a command in a pod) allows at most 4096 characters an argument; the old
/// start sent the whole download script with the 870-letter key four times as one argument (6,110 to 6,690 letters). Now the script is
/// placed on the computer once and each file's call only runs it; the key goes in the call's values. Also: the queue's cost line moves
/// after files fail, the screen says when every file failed, and the computer stops by itself after the seconds of the settings file.
/// </summary>
public class RentedInstallRepairTests
{
    /// <summary>A key as long as the one saved on this machine (870 letters), never a real one.</summary>
    private static readonly string LongKey = "hf_" + new string('k', 867);

    /// <summary>
    /// RunPod's documented rules for POST /v2/pods/{id}/exec (PodExecRequest, read 23 Dec 2026), written out here apart from the app's
    /// code: no other fields; command 1 to 256 strings, each at most 4096 characters and without NUL, the first with a non-space
    /// character; timeoutSeconds a whole number 1 to 25; cwd absolute, at most 1024, no control characters; env at most 64 values,
    /// names 1 to 256 characters without "=" or NUL, values at most 16384 characters without NUL; the whole body at most 1 MiB.
    /// </summary>
    /// <param name="aBody">The request body as it goes on the wire.</param>
    /// <returns>Every rule broken, empty when RunPod would accept it.</returns>
    internal static List<string> RunPodRefuses(string aBody)
    {
        var vErrors = new List<string>();
        if (Encoding.UTF8.GetByteCount(aBody) > 1_048_576)
        {
            vErrors.Add("body over 1 MiB (413)");
        }

        if (JsonNode.Parse(aBody) is not JsonObject vBody)
        {
            return ["body is not an object"];
        }

        foreach (var vField in vBody.Select(aPair => aPair.Key).Where(aKey => aKey is not ("command" or "timeoutSeconds" or "cwd" or "env")))
        {
            vErrors.Add($"$: additional properties '{vField}' not allowed");
        }

        if (vBody["command"] is not JsonArray vCommand)
        {
            vErrors.Add("$.command is required");
        }
        else
        {
            if (vCommand.Count is < 1 or > 256)
            {
                vErrors.Add($"$.command has {vCommand.Count} items (1 to 256)");
            }

            for (var vIndex = 0; vIndex < vCommand.Count; vIndex++)
            {
                if (vCommand[vIndex] is not JsonValue vValue || !vValue.TryGetValue<string>(out var vPart))
                {
                    vErrors.Add($"$.command[{vIndex}] is not a string");
                    continue;
                }

                if (vPart.Length > 4096)
                {
                    vErrors.Add($"$.command[{vIndex}] has {vPart.Length} characters (at most 4096)");
                }

                if (vPart.Contains('\0'))
                {
                    vErrors.Add($"$.command[{vIndex}] holds a NUL");
                }

                if (vIndex == 0 && vPart.Trim().Length == 0)
                {
                    vErrors.Add("$.command[0] has no non-space character");
                }
            }
        }

        if (vBody["timeoutSeconds"] is { } vTimeout && !(vTimeout is JsonValue vNumber && vNumber.TryGetValue<int>(out var vSeconds) && vSeconds is >= 1 and <= 25))
        {
            vErrors.Add("$.timeoutSeconds is not 1 to 25");
        }

        if (vBody["cwd"] is { } vCwd && !(vCwd is JsonValue vCwdValue && vCwdValue.TryGetValue<string>(out var vDir) && vDir.StartsWith('/') && vDir.Length <= 1024 && !vDir.Any(aChar => aChar < 0x20 || aChar == 0x7f)))
        {
            vErrors.Add("$.cwd is not an absolute folder of at most 1024 characters");
        }

        if (vBody["env"] is { } vEnvNode)
        {
            if (vEnvNode is not JsonObject vEnv)
            {
                vErrors.Add("$.env is not an object");
            }
            else
            {
                if (vEnv.Count > 64)
                {
                    vErrors.Add($"$.env has {vEnv.Count} values (at most 64)");
                }

                foreach (var (vName, vValueNode) in vEnv)
                {
                    if (vName.Length is < 1 or > 256 || vName.Contains('=') || vName.Contains('\0'))
                    {
                        vErrors.Add($"$.env name '{vName}' breaks the name rule");
                    }

                    if (vValueNode is not JsonValue vEnvValue || !vEnvValue.TryGetValue<string>(out var vText))
                    {
                        vErrors.Add($"$.env.{vName} is not a string");
                    }
                    else if (vText.Length > 16384 || vText.Contains('\0'))
                    {
                        vErrors.Add($"$.env.{vName} has {vText.Length} characters (at most 16384, no NUL)");
                    }
                }
            }
        }

        return vErrors;
    }

    /// <summary>RunPod and the computer's ComfyUI, standing in: keeps every exec body as sent and answers like a computer would.</summary>
    private sealed class FakeRunPod : HttpMessageHandler, IHttpClientFactory
    {
        private int objLooks;

        public List<string> ExecBodies { get; } = new();

        public HttpClient CreateClient(string aName) => new(this, false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vPath = aRequest.RequestUri!.AbsolutePath;
            if (vPath.EndsWith("/exec", StringComparison.Ordinal))
            {
                var vBody = await aRequest.Content!.ReadAsStringAsync(aCancellationToken);
                lock (ExecBodies) ExecBodies.Add(vBody);
                var vRefused = RunPodRefuses(vBody);
                if (vRefused.Count > 0)
                {
                    // What RunPod answers (RFC 9457 problem, as its page shows).
                    var vProblem = new JsonObject { ["title"] = "Unprocessable Entity", ["status"] = 422, ["detail"] = "Request validation failed.", ["errors"] = new JsonArray(vRefused.Select(aError => (JsonNode?)aError).ToArray()) };
                    return new HttpResponseMessage((HttpStatusCode)422) { Content = new StringContent(vProblem.ToJsonString(), Encoding.UTF8, "application/problem+json") };
                }

                var vCommand = (JsonNode.Parse(vBody)!["command"] as JsonArray)!.Select(aPart => (string)aPart!).ToList();
                var vLast = vCommand[^1];
                var vOut = vLast.StartsWith("d=$(", StringComparison.Ordinal) ? "/workspace/runpod-slim/ComfyUI/models"
                    : vLast.EndsWith("echo placed", StringComparison.Ordinal) ? "placed"
                    : vCommand[1] == ServerModelInstaller.FetchScriptPath ? "started"
                    : vLast.Contains("echo DONE", StringComparison.Ordinal) ? (++objLooks == 1 ? "FAIL" : objLooks < 3 ? "RUN 400" : "DONE 900")
                    : "stopped";
                var vResult = new JsonObject { ["stdout"] = vOut, ["stderr"] = "", ["exitCode"] = 0, ["timedOut"] = false, ["truncated"] = false, ["durationMs"] = 5 };
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(vResult.ToJsonString(), Encoding.UTF8, "application/json") };
            }

            // The computer's ComfyUI lists every file asked for.
            var vName = Path.GetFileName(vPath);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"[\"{RentedVideoModels.Files.First(aFile => aFile.Folder == vName).FileName}\"]") };
        }
    }

    private static RunPodPodApi Api(FakeRunPod aRunPod) => new(aRunPod, new RunPodOptions { ApiKey = "runpod-test-key", ApiAddress = "https://api.runpod.test/v2" });

    [Fact(DisplayName = "REQ-UI-207 The request the old install sent with an 870-letter key breaks RunPod's 4096-letter rule; the check refuses it")]
    public void OldRequestRefused()
    {
        // The old shape: the whole download script, with the key in it four times, as one argument.
        var vOld = "mkdir -p '/workspace/runpod-slim/ComfyUI/models/text_encoders' && " + string.Concat(Enumerable.Repeat($"curl -fL -H 'Authorization: Bearer {LongKey}' -r $s-$e -o \"$P\" 'https://huggingface.co/x' & ", 4)) + new string(' ', 2500);
        var vBody = new JsonObject { ["command"] = new JsonArray("sh", "-c", vOld), ["timeoutSeconds"] = 20 }.ToJsonString();

        var vRefused = RunPodRefuses(vBody);

        Assert.Contains(vRefused, aError => aError.StartsWith("$.command[2] has", StringComparison.Ordinal) && aError.EndsWith("(at most 4096)", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "REQ-UI-207 Every call of one file's install with an 870-letter key passes RunPod's documented rules, as sent on the wire")]
    public async Task RealRequestShapeAccepted()
    {
        var vRunPod = new FakeRunPod();
        var vPath = Path.Combine(TestTemp.Root, "trstudio-unit-" + Guid.NewGuid().ToString("N"), "TrStudio.db");
        TrStudioDb.SqliteDatabaseMigrator.MigrateDatabase(vPath);
        var vDb = new TrStudio.Engine.Infrastructure.Data.DbConnectionFactory(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [TrStudio.Engine.Infrastructure.Data.LocalStoreOptions.DatabasePathKey] = vPath }).Build());
        RentedVideoEngineTests.TrackPod(vPath);
        // The real RunPod client builds every request body; only the network answers from this test.
        var vComputers = new RunPodComputerService(Api(vRunPod), vDb, new TrStudio.Engine.Infrastructure.Data.AppSettingStore(vDb), vRunPod, Microsoft.Extensions.Logging.Abstractions.NullLogger<RunPodComputerService>.Instance);
        var vInstaller = new ServerModelInstaller(new HelperClient(vRunPod), vRunPod, vComputers) { PollInterval = TimeSpan.FromMilliseconds(5) };
        var vServer = new ComfyServerContext(Guid.NewGuid(), "RunPod", "http://pod.test", string.Empty, string.Empty) { RunPodPodId = "pod1", Password = "x" };
        // The longest name and address of the 11 files.
        var vFile = RentedVideoModels.Files.MaxBy(aFile => aFile.DownloadUrl.Length + aFile.FileName.Length)!;
        var vItem = new ModelInstallItem { InstallId = Guid.NewGuid(), DownloadUrl = vFile.DownloadUrl, Folder = vFile.Folder, FileName = vFile.FileName };

        var vProblem = await vInstaller.RunAsync(vItem, vServer, LongKey, _ => Task.CompletedTask, CancellationToken.None);

        Assert.Null(vProblem);
        Assert.True(vRunPod.ExecBodies.Count >= 4, "find, place, start and looks");
        Assert.All(vRunPod.ExecBodies, aBody => Assert.Empty(RunPodRefuses(aBody)));
        // The key is in exactly one place: the start call's values; never in a command.
        var vWithKey = vRunPod.ExecBodies.Where(aBody => aBody.Contains(LongKey, StringComparison.Ordinal)).ToList();
        var vStart = Assert.Single(vWithKey);
        Assert.Equal(LongKey, (string?)JsonNode.Parse(vStart)!["env"]![ServerModelInstaller.KeyVariable]);
        Assert.All(vRunPod.ExecBodies, aBody => Assert.DoesNotContain(LongKey, JsonNode.Parse(aBody)!["command"]!.ToJsonString(), StringComparison.Ordinal));
        // The script is placed once; each file's call only runs it with the file's folder, name and address.
        Assert.Single(vRunPod.ExecBodies, aBody => aBody.Contains(ServerModelInstaller.ScriptVariable, StringComparison.Ordinal));
        var vCommand = (JsonNode.Parse(vStart)!["command"] as JsonArray)!.Select(aPart => (string)aPart!).ToList();
        Assert.Equal(["sh", ServerModelInstaller.FetchScriptPath, "/workspace/runpod-slim/ComfyUI/models/" + vFile.Folder, vFile.FileName, vFile.DownloadUrl], vCommand);
    }

    [Fact(DisplayName = "REQ-UI-207 The fetch script never holds a key and fits in one of RunPod's values")]
    public void ScriptHoldsNoKey()
    {
        Assert.True(ServerModelInstaller.FetchScript.Length < 16384, $"{ServerModelInstaller.FetchScript.Length} letters");
        Assert.DoesNotContain("hf_", ServerModelInstaller.FetchScript, StringComparison.Ordinal);
        Assert.Contains("curl -K -", ServerModelInstaller.FetchScript, StringComparison.Ordinal);
        Assert.All(ServerModelInstaller.PlaceCommand, aPart => Assert.True(aPart.Length <= 4096));
    }

    [Fact(DisplayName = "REQ-UI-207 A 422 shows each rule RunPod names, and never the key the call carried")]
    public async Task RefusalNamesRuleHidesKey()
    {
        var vHandler = new Refuses(LongKey);
        var vApi = new RunPodPodApi(vHandler, new RunPodOptions { ApiKey = "runpod-test-key", ApiAddress = "https://api.runpod.test/v2" });

        var vError = await Assert.ThrowsAsync<RunPodApiException>(() => vApi.ExecAsync("pod1", ["sh", "x"], new Dictionary<string, string> { [ServerModelInstaller.KeyVariable] = LongKey }, 20, CancellationToken.None));

        Assert.Equal(422, vError.Status);
        Assert.Contains("$.command[1] has 5000 characters", vError.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(LongKey, vError.Message, StringComparison.Ordinal);
    }

    private sealed class Refuses(string aEcho) : HttpMessageHandler, IHttpClientFactory
    {
        public HttpClient CreateClient(string aName) => new(this, false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vProblem = new JsonObject { ["title"] = "Unprocessable Entity", ["status"] = 422, ["detail"] = "Request validation failed.", ["errors"] = new JsonArray("$.command[1] has 5000 characters (at most 4096)", "$.env value " + aEcho) };
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)422) { Content = new StringContent(vProblem.ToJsonString()) });
        }
    }

    [Fact(DisplayName = "REQ-UI-208 The cost line follows the real running time after files fail, not the last number read")]
    public void CostLineMoves()
    {
        var vComputer = new RunPodComputerView { State = "Running", PricePerHour = 2.69m, RanSeconds = 60, CostSoFar = 0.052m };

        Assert.Equal("Rented computer · $2.69 an hour · ran 0:01 · $0.052 so far", InstallQueueText.Cost(vComputer));
        // 40 seconds after the last read: 40 more seconds and their price.
        Assert.Equal("Rented computer · $2.69 an hour · ran 0:01 · $0.082 so far", InstallQueueText.Cost(vComputer, TimeSpan.FromSeconds(40)));
        // Never more than a minute is guessed.
        Assert.Equal(InstallQueueText.Cost(vComputer, TimeSpan.FromMinutes(1)), InstallQueueText.Cost(vComputer, TimeSpan.FromMinutes(9)));
    }

    [Fact(DisplayName = "REQ-UI-208 When every file failed the queue says so in one plain line and the heading counts the failed files")]
    public void AllFailedLine()
    {
        var vComputer = new RunPodComputerView { State = "Running", PricePerHour = 2.69m };

        Assert.Equal("0 active · 11 failed", InstallQueueText.Heading(0, 11));
        Assert.Equal("3 active", InstallQueueText.Heading(3, 0));
        var vLine = InstallQueueText.AllFailed(11, 11, vComputer, 45, false);
        Assert.Equal("Every file failed (11 of 11), and the rented computer still costs $2.69 an hour. It stops by itself in 45 s.", vLine);
        Assert.DoesNotContain('\n', vLine);
        Assert.EndsWith("It keeps running until you press Stop.", InstallQueueText.AllFailed(11, 11, vComputer, null, true));
        Assert.Null(InstallQueueText.AllFailed(11, 10, vComputer, 45, false));
        Assert.Null(InstallQueueText.AllFailed(11, 11, new RunPodComputerView { State = "Stopped" }, 45, false));
        Assert.Null(InstallQueueText.AllFailed(0, 0, vComputer, null, false));
    }

    private static AllFailedStop Stop(IRunPodPodApi aApi, string? aSeconds, out string aPath)
    {
        var (vComputers, vPath) = RentedVideoEngineTests.Computers(aApi);
        RentedVideoEngineTests.TrackPod(vPath);
        aPath = vPath;
        var vSettings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [AllFailedStop.SecondsKey] = aSeconds }).Build();
        return new AllFailedStop(vComputers, vSettings);
    }

    [Fact(DisplayName = "REQ-FN-171 When every file failed the rented computer is stopped by itself after the seconds of the settings file")]
    public async Task StopsByItself()
    {
        var vApi = Substitute.For<IRunPodPodApi>();
        vApi.TerminateAsync("pod1", Arg.Any<CancellationToken>()).Returns(true);
        var vStop = Stop(vApi, "0", out _);

        vStop.AllFailed();
        await vStop.Pending;

        await vApi.Received(1).TerminateAsync("pod1", Arg.Any<CancellationToken>());
        Assert.Null(vStop.StopsAtUtc);
    }

    [Fact(DisplayName = "REQ-FN-171 Keep running stops the countdown; the computer is not stopped")]
    public async Task KeepRunningHolds()
    {
        var vApi = Substitute.For<IRunPodPodApi>();
        vApi.TerminateAsync("pod1", Arg.Any<CancellationToken>()).Returns(true);
        var vStop = Stop(vApi, "1", out _);

        vStop.AllFailed();
        Assert.NotNull(vStop.StopsAtUtc);
        vStop.KeepRunning();
        await vStop.Pending;
        vStop.AllFailed();
        await Task.Delay(1300);

        await vApi.DidNotReceive().TerminateAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.True(vStop.Kept);
        Assert.Null(vStop.StopsAtUtc);
    }

    [Fact(DisplayName = "REQ-FN-171 The seconds are 60 unless the settings file's one line sets them")]
    public void SecondsFromSettings()
    {
        var vApi = Substitute.For<IRunPodPodApi>();
        Assert.Equal(60, Stop(vApi, null, out _).Seconds);
        Assert.Equal(90, Stop(vApi, "90", out _).Seconds);
        Assert.Equal(60, Stop(vApi, "soon", out _).Seconds);
        var vTemplate = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "TrStudio", "appsettings.template.json")))!;
        Assert.Equal("60", (string?)vTemplate["RunPod"]!["AllFailedStopSeconds"]);
    }

    [Fact(DisplayName = "REQ-FN-171 Install video models with every file refused by RunPod starts the stop by itself")]
    public async Task AllRefusedStartsStop()
    {
        var vApi = Substitute.For<IRunPodPodApi>();
        vApi.ExecAsync(Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<IReadOnlyDictionary<string, string>?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new RunPodApiException("RunPod answered HTTP 422. Request validation failed.", 422));
        vApi.TerminateAsync("pod1", Arg.Any<CancellationToken>()).Returns(true);
        var (vComputers, vPath) = RentedVideoEngineTests.Computers(vApi);
        RentedVideoEngineTests.TrackPod(vPath);
        var vStop = new AllFailedStop(vComputers) { Seconds = 0 };
        var vServer = new ComfyServerContext(Guid.NewGuid(), "Card", "https://card.test", "", "", "pw", "pod1");
        var vServers = Substitute.For<IComfyServerResolver>();
        vServers.ResolveAsync(vServer.ServerId, Arg.Any<CancellationToken>()).Returns(vServer);
        var vRows = new System.Collections.Concurrent.ConcurrentDictionary<Guid, ModelInstallItem>();
        var vRepository = Substitute.For<TrStudio.Models.Repositories.IModelInstallRepository>();
        vRepository.InsertAsync(Arg.Any<ModelInstallItem>(), Arg.Any<CancellationToken>()).Returns(aCall => { var vItem = aCall.Arg<ModelInstallItem>(); vRows[vItem.InstallId] = vItem; return Task.CompletedTask; });
        vRepository.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(aCall => vRows.GetValueOrDefault(aCall.Arg<Guid>()));
        vRepository.ListAsync(Arg.Any<CancellationToken>()).Returns(_ => vRows.Values.ToList());
        var vHttp = Substitute.For<IHttpClientFactory>();
        var vService = new ModelInstallService(vRepository, Substitute.For<TrStudio.Models.Repositories.IModelSourceRepository>(), Substitute.For<TrStudio.Engine.Domain.ModelSources.IModelSourceTokenStore>(),
            Substitute.For<TrStudio.Engine.Domain.Install.IInstallDownloader>(), null!, vHttp, Microsoft.Extensions.Logging.Abstractions.NullLogger<ModelInstallService>.Instance,
            new ServerModelInstaller(new HelperClient(vHttp), vHttp, vComputers), vServers, null, vStop);

        await vService.StartVideoModelsAsync(vServer.ServerId);
        var vUntil = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < vUntil && vApi.ReceivedCalls().All(aCall => aCall.GetMethodInfo().Name != nameof(IRunPodPodApi.TerminateAsync)))
        {
            await Task.Delay(20);
        }

        Assert.All(vRows.Values, aRow => Assert.Equal(InstallStates.Failed, aRow.State));
        Assert.Equal(4, vRows.Count);
        await vApi.Received(1).TerminateAsync("pod1", Arg.Any<CancellationToken>());
    }

    [Fact(DisplayName = "REQ-FN-186 A Cartoon reels shot on the rented computer keeps its first picture in the job, so it is not refused for lacking one")]
    public void ShotKeepsFirstPicture()
    {
        // Jarvis, 23 Dec 2026 (paid run, 23:33:16): "This model needs a picture (image) and none was given."
        var vPicture = Guid.NewGuid();
        var vRequest = TrStudio.Engine.Domain.Comfy.RentedVideoGraph.Create(
            new RentedVideoRequest(Guid.NewGuid(), "h3", "Papa counts with his hands over his eyes.", "एक… दो… तीन… आ रहा हूँ!"),
            new TrStudio.Engine.Domain.Comfy.RentedShot(vPicture, 121, 768, 1344));
        var vPlan = TrStudio.Engine.Domain.Comfy.ComfyTestPlan.Create(new TrStudio.Engine.Domain.Comfy.ComfyParamMapper(new TrStudio.Engine.Domain.Comfy.ComfyWorkflowParser()),
            vRequest.WorkflowJson, vRequest.Mappings, vRequest.Seed, null, vRequest.PictureAssetId);

        var vJob = JsonNode.Parse(TrStudio.Engine.Domain.Comfy.ComfyTestRunService.JobParams(vPlan.ParamsJson, vRequest.ResultParamsJson))!.AsObject();

        var vSpec = Assert.Single(vPlan.PictureSpecs);
        Assert.Equal(vPicture, TrStudio.Engine.Domain.Comfy.ComfyParamApplier.PictureId(vSpec, vJob));
        // What the result shows is kept too.
        Assert.Equal("एक… दो… तीन… आ रहा हूँ!", (string?)vJob["spokenLine"]);
        // The old way, the result's values alone, has no picture: the refusal the paid run met.
        Assert.Null(TrStudio.Engine.Domain.Comfy.ComfyParamApplier.PictureId(vSpec, JsonNode.Parse(vRequest.ResultParamsJson!)!.AsObject()));
    }
}
