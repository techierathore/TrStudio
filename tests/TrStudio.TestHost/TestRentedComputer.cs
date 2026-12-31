using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.InProcess;
using TrStudio.Models.Contracts;

using Results = Microsoft.AspNetCore.Http.Results;

namespace TrStudio.TestHost;

/// <summary>
/// TEST ONLY (REQ-FN-168, REQ-FN-169, REQ-FN-171, REQ-UI-193): a pretend rented computer inside this test host, for
/// tests/verify/p6-rented-computer.spec.ts. Off by default. Switched on, Start on RunPod &amp; Ops gives a computer whose ComfyUI is
/// this host's own /test/pod/... address, guarded by the password the app made; a download "runs" for one look and is then listed;
/// a prompt is listed in the queue for a few looks and ends with the sample clip. Nothing is rented and nothing reaches the network.
/// </summary>
public static class TestRentedComputer
{
    private const string Models = "/pretend/ComfyUI/models";
    private static readonly string[] Folders = ["checkpoints", "diffusion_models", "loras", "text_encoders", "vae"];
    private static readonly ConcurrentDictionary<string, int> objFiles = new();
    private static readonly ConcurrentDictionary<string, int> objJobs = new();
    private static readonly ConcurrentQueue<string> objPrompts = new();
    private static string objPassword = string.Empty;
    private static int objUploads;

    /// <summary>Whether Start gives the pretend computer.</summary>
    public static bool On { get; private set; }

    /// <summary>Jarvis, 23 Dec 2026: a download that crawls (about 0.1 MB/s, never done), to show the slow line by clicks.</summary>
    public static bool Slow { get; private set; }

    /// <summary>The pretend computer, while it runs.</summary>
    public static RunPodPod? Pod { get; private set; }

    /// <summary>Starts it.</summary>
    /// <param name="aCreate">What the app asked for.</param>
    /// <returns>The computer.</returns>
    public static RunPodPod Create(RunPodCreate aCreate)
    {
        objPassword = aCreate.Env["COMFYUI_PASSWORD"];
        objFiles.Clear();
        objJobs.Clear();
        return Pod = new RunPodPod("pretend" + Guid.NewGuid().ToString("N")[..8], aCreate.Name, "RUNNING", 0.27m, aCreate.GpuId, 1, DateTime.UtcNow, aCreate.StopAt, false);
    }

    /// <summary>Reads it by id.</summary>
    /// <param name="aPodId">The id.</param>
    /// <returns>The computer, or null.</returns>
    public static RunPodPod? Get(string aPodId) => Pod?.Id == aPodId ? Pod : null;

    /// <summary>Removes it.</summary>
    /// <returns>True.</returns>
    public static bool Remove()
    {
        Pod = null;
        return true;
    }

    /// <summary>
    /// Answers the app's kinds of command: find the models folder, place the fetch script, start one file (the script with the file's
    /// folder, name and address), look at a download.
    /// </summary>
    /// <param name="aCommand">The command (never run).</param>
    /// <returns>The answer.</returns>
    public static RunPodExecResult Exec(IReadOnlyList<string> aCommand)
    {
        if (aCommand.Count == 5 && aCommand[1] == TrStudio.Engine.Infrastructure.Install.ServerModelInstaller.FetchScriptPath)
        {
            objFiles.TryAdd(aCommand[2][(Models.Length + 1)..] + "/" + aCommand[3], 0);
            return new(0, "started", string.Empty, false);
        }

        var aScript = aCommand[^1];
        if (aScript.StartsWith("d=$(", StringComparison.Ordinal))
        {
            return new(0, Models, string.Empty, false);
        }

        if (aScript.EndsWith("echo placed", StringComparison.Ordinal))
        {
            return new(0, "placed", string.Empty, false);
        }

        var vFolder = Regex.Match(aScript, "cd '" + Models + "/([^']+)'").Groups[1].Value;

        var vKey = vFolder + "/" + Regex.Match(aScript, @"-f '([^']+)' \]; then echo DONE").Groups[1].Value;
        if (Slow && objFiles.ContainsKey(vKey))
        {
            // About 0.1 MB/s: the app looks every two seconds; 0.2 MB more each look, and it never ends.
            return new(0, $"RUN {objFiles.AddOrUpdate(vKey, 1, (_, aLooks) => aLooks + 1) * 200_000L}", string.Empty, false);
        }

        return new(0, !objFiles.ContainsKey(vKey) ? "FAIL" : objFiles.AddOrUpdate(vKey, 1, (_, aLooks) => aLooks + 1) < 2 ? "RUN 400" : "DONE 900", string.Empty, false);
    }

    private static IEnumerable<string> Listed(string aFolder)
        => objFiles.Where(aFile => aFile.Value >= 2 && aFile.Key.StartsWith(aFolder + "/", StringComparison.Ordinal)).Select(aFile => aFile.Key[(aFolder.Length + 1)..]);

    /// <summary>Maps the switch and the pretend ComfyUI.</summary>
    /// <param name="aApp">The host.</param>
    public static void Map(Microsoft.AspNetCore.Builder.WebApplication aApp)
    {
        aApp.MapPost("/test/rented-computer", async (bool on, bool? slow, EngineHost aHost, HttpRequest aRequest) =>
        {
            Slow = slow == true;
            var vService = aHost.Services.GetRequiredService<RunPodComputerService>();
            if (!on)
            {
                // A spec's unfinished video model downloads (the slow mode's never end) must not hold the next spec's install behind them.
                var vInstalls = aHost.Services.GetRequiredService<TrStudio.Models.Services.IModelInstallService>();
                foreach (var vItem in (await vInstalls.ListAsync()).Where(aItem => aItem.SourceId == Guid.Empty && aItem.State is "queued" or "downloading" or "paused"))
                {
                    await vInstalls.CancelAsync(vItem.InstallId);
                }

                await vService.StopAsync();
                var vStore = aHost.Services.GetRequiredService<IComfyServerStore>();
                foreach (var vServer in (await vStore.ListAsync()).Where(aServer => aServer.RunPodPodId.Length > 0))
                {
                    await vStore.RemoveAsync(vServer.ServerId);
                }
            }

            On = on;
            objPrompts.Clear();
            objUploads = 0;
            var vProblem = await vService.SaveSettingsAsync(new TrStudio.Models.Contracts.RunPodComputerSettingsRequest
            {
                IdleMinutes = 15,
                PortAddress = on ? $"{aRequest.Scheme}://{aRequest.Host.Value}/test/pod/{{pod}}/{{port}}" : string.Empty
            });
            return Results.Ok(new { on, problem = vProblem });
        });
        // The money limit of the settings file, set low so a browser test sees the app stop the computer by itself (REQ-FN-171).
        aApp.MapPost("/test/money-limit", (decimal dollars, EngineHost aHost) =>
        {
            aHost.Services.GetRequiredService<MoneyLimitStop>().Limit = dollars;
            return Results.Ok(new { dollars });
        });
        aApp.MapGet("/test/rented-computer", () => Results.Ok(new { running = Pod is not null, files = objFiles.Where(aFile => aFile.Value >= 2).Select(aFile => aFile.Key).Order(), prompts = objPrompts.ToArray(), uploads = objUploads }));

        var vComfy = aApp.MapGroup("/test/pod/{pod}/8188").AddEndpointFilter(async (aContext, aNext) =>
            Pod?.Id != (string?)aContext.HttpContext.Request.RouteValues["pod"] ? Results.NotFound()
            : aContext.HttpContext.Request.Headers.Authorization != "Bearer " + objPassword ? Results.Unauthorized() : await aNext(aContext));
        vComfy.MapGet("/system_stats", () => Results.Json(new { system = new { comfyui_version = "0.45.0", os = "posix" }, devices = new[] { new { name = "cuda:0 NVIDIA RTX A5000", type = "cuda", vram_total = 25757220864L, vram_free = 25000000000L } } }));
        vComfy.MapGet("/object_info", () => Results.Text("{}", "application/json"));
        // The stand-in is a ComfyUI that has the MiniMax H3 node, as the real image must.
        vComfy.MapGet("/object_info/{node}", (string node) => Results.Json(node == RentedVideoModels.H3Node
            ? new Dictionary<string, object> { [node] = new { } } : new Dictionary<string, object>()));
        vComfy.MapGet("/models", () => Results.Json(Folders));
        vComfy.MapGet("/models/{folder}", (string folder) => Results.Json(Listed(folder)));
        vComfy.MapGet("/queue", () => Results.Json(new { queue_running = objJobs.Where(aJob => aJob.Value < 3).Select(aJob => new object[] { 0, aJob.Key, new { } }), queue_pending = Array.Empty<object>() }));
        vComfy.MapPost("/upload/{**rest}", () =>
        {
            Interlocked.Increment(ref objUploads);
            return Results.BadRequest();
        });
        vComfy.MapPost("/prompt", async (HttpRequest aRequest) =>
        {
            objPrompts.Enqueue(((JsonNode.Parse(await new StreamReader(aRequest.Body).ReadToEndAsync()) as JsonObject)?["prompt"] ?? new JsonObject()).ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            var vId = Guid.NewGuid().ToString("D");
            objJobs[vId] = 0;
            return Results.Json(new { prompt_id = vId, number = 1, node_errors = new { } });
        });
        vComfy.MapGet("/history/{id}", (string id) => objJobs.ContainsKey(id) && objJobs.AddOrUpdate(id, 1, (_, aLooks) => aLooks + 1) >= 3
            ? Results.Text("{\"" + id + "\":{\"status\":{\"status_str\":\"success\",\"completed\":true},\"outputs\":{\"31\":{\"videos\":[{\"filename\":\"clip.mp4\",\"subfolder\":\"\",\"type\":\"output\"}]}}}}", "application/json")
            : Results.Text("{}", "application/json"));
        vComfy.MapGet("/view", () => Results.File(Path.Combine(SeedMedia.Source, "sample-clip.mp4"), "video/mp4"));
    }
}
