using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Install;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;

namespace TrStudio.InProcess;

/// <summary>
/// The RunPod commands of the app itself, run without a window (BRD-321 to BRD-326, owner of 10 Dec 2026: "run through TrStudio only").
/// Every RunPod call they make is the app's own code: the key is entered through Registry &amp; providers' Connect, the computer is started,
/// watched and stopped by <see cref="RunPodComputerService"/>, models go on through <see cref="ServerModelInstaller"/>, and pictures and
/// clips are made by the ComfyUI test run the import screen uses. Nothing is printed that carries the key or the computer's password.
/// <list type="bullet">
/// <item><c>--runpod-connect &lt;api address&gt;</c>: reads the key from standard input (never an argument, a file or an environment
/// value) and connects RunPod as Registry &amp; providers does.</item>
/// <item><c>--runpod-account</c>: what RunPod says about the account: pods, spend an hour, balance.</item>
/// <item><c>--runpod-proof &lt;folder&gt;</c>: starts a computer, installs the models the folder's <c>models.json</c> lists, makes the
/// folder's <c>picture.json</c> and <c>video.json</c> on it, stops it; always ends with the account check.</item>
/// </list>
/// </summary>
public static class RunPodCommandHost
{
    /// <summary>The arguments that start one of these commands.</summary>
    public static readonly string[] Arguments = ["--runpod-connect", "--runpod-account", "--runpod-proof", "--runpod-stop"];

    /// <summary>True when the arguments ask for a RunPod command.</summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <returns>True when one is asked for.</returns>
    public static bool IsRequested(string[] aArguments) => aArguments.Any(aArgument => Arguments.Contains(aArgument, StringComparer.Ordinal));

    /// <summary>Runs the command asked for and returns the exit code (0 done, 1 failed, 2 could not start).</summary>
    /// <param name="aLibraries">The app's libraries.</param>
    /// <param name="aArguments">The process arguments.</param>
    /// <param name="aInput">Standard input (the key, for connect).</param>
    /// <param name="aLog">Where lines are written.</param>
    /// <returns>The exit code.</returns>
    public static int RunProcess(LibraryRouter aLibraries, string[] aArguments, TextReader aInput, TextWriter aLog)
    {
        try
        {
            return Task.Run(() => RunAsync(aLibraries, aArguments, aInput, aLog)).GetAwaiter().GetResult();
        }
        finally
        {
            aLibraries.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static string? ValueAfter(string[] aArguments, string aName)
    {
        var vIndex = Array.IndexOf(aArguments, aName);
        return vIndex >= 0 && vIndex < aArguments.Length - 1 ? aArguments[vIndex + 1] : null;
    }

    private static async Task<int> RunAsync(LibraryRouter aLibraries, string[] aArguments, TextReader aInput, TextWriter aLog)
    {
        void Line(string aText)
        {
            aLog.WriteLine($"{DateTime.Now:HH:mm:ss} {aText}");
            aLog.Flush();
        }

        if (!await aLibraries.StartAsync().ConfigureAwait(false))
        {
            Line("exit=2 the library could not be opened: " + aLibraries.Root.StartupProblem);
            return 2;
        }

        var vServices = aLibraries.Root.Services;
        var vComputers = vServices.GetRequiredService<RunPodComputerService>();
        await vServices.GetRequiredService<TrStudio.Engine.Infrastructure.Security.DesktopProviderSettings>().RefreshAsync().ConfigureAwait(false);

        if (ValueAfter(aArguments, "--runpod-connect") is { } vAddress)
        {
            var vKey = (await aInput.ReadToEndAsync().ConfigureAwait(false)).Trim();
            if (vKey.Length == 0)
            {
                Line("exit=2 no key came on standard input");
                return 2;
            }

            var vResult = await vServices.GetRequiredService<ProviderSetupService>().ConnectAsync("runpod", new ProviderConnectRequest { Address = vAddress, ApiKey = vKey }).ConfigureAwait(false);
            Line($"connect: {(vResult.Connected ? "connected" : "not connected")} — {vResult.Message}");
            return vResult.Connected ? 0 : 1;
        }

        if (aArguments.Contains("--runpod-stop", StringComparer.Ordinal))
        {
            // Stops the computer TrStudio tracks and removes every pod TrStudio named, then reads the account (BRD-326).
            using var vLimit = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var vRemoved = await vComputers.RemoveEveryTrStudioPodAsync(vLimit.Token).ConfigureAwait(false);
            Line("removed: " + (vRemoved.Count == 0 ? "nothing was running" : string.Join(", ", vRemoved)));
            await Task.Delay(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            Line("account: " + Describe(await vComputers.CheckAccountAsync().ConfigureAwait(false)));
            return 0;
        }

        if (aArguments.Contains("--runpod-account", StringComparer.Ordinal))
        {
            Line("account: " + Describe(await vComputers.CheckAccountAsync().ConfigureAwait(false)));
            return 0;
        }

        var vFolder = ValueAfter(aArguments, "--runpod-proof");
        if (vFolder is null || !Directory.Exists(vFolder))
        {
            Line("exit=2 --runpod-proof needs the folder of the proof's files after it");
            return 2;
        }

        return await ProofAsync(aLibraries, vServices, vComputers, vFolder, aArguments, Line).ConfigureAwait(false);
    }

    private static string Describe(RunPodAccountCheck aCheck)
        => aCheck.Read
            ? $"read {aCheck.CheckedUtc:yyyy-MM-dd HH:mm:ss}Z · volumes {(aCheck.Volumes is { } vVolumes ? vVolumes.ToString(System.Globalization.CultureInfo.InvariantCulture) : "not readable with this key")} · pods {aCheck.Pods.Count}{(aCheck.Pods.Count > 0 ? " (" + string.Join("; ", aCheck.Pods) + ")" : string.Empty)} · spending {(aCheck.SpendRatePerHour is { } vRate ? "$" + vRate.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) + " an hour" : "rate not readable with this key")} · balance ${aCheck.Balance:0.0000} · {aCheck.Message}"
            : "not read: " + aCheck.Message;

    private static async Task<int> ProofAsync(LibraryRouter aLibraries, IServiceProvider aServices, RunPodComputerService aComputers, string aFolder, string[] aArguments, Action<string> aLine)
    {
        var vMaxUsd = decimal.TryParse(ValueAfter(aArguments, "--max-usd"), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var vMax) ? vMax : 5m;
        var vMinMemory = int.TryParse(ValueAfter(aArguments, "--min-memory"), out var vMemory) ? vMemory : 16;
        var vUser = aLibraries.OwnerUserId() ?? "runpod-proof";
        aComputers.SpendUserId = vUser;
        var vExit = 1;
        var vBefore = await aComputers.CheckAccountAsync().ConfigureAwait(false);
        aLine("before: " + Describe(vBefore));
        if (!vBefore.Read)
        {
            return 2;
        }

        try
        {
            if (ValueAfter(aArguments, "--port-address") is { } vPort)
            {
                var vSaved = await aComputers.SaveSettingsAsync(new RunPodComputerSettingsRequest { IdleMinutes = 15, PortAddress = vPort, FallbackCards = ValueAfter(aArguments, "--cards"), FallbackImage = ValueAfter(aArguments, "--image") }).ConfigureAwait(false);
                aLine("settings: " + (vSaved.Length == 0 ? "idle 15 minutes, port address saved" : vSaved));
            }

            var vOverview = await aComputers.GetOverviewAsync().ConfigureAwait(false);
            aLine($"overview: balance ${vOverview.Balance:0.00} · {vOverview.Cards.Count} cards offered · month ${vOverview.MonthSpent:0.00} of ${vOverview.MonthCap:0.00} · {vOverview.Message}");
            var vTry = vOverview.CardsFromSettings
                ? vOverview.Cards
                : vOverview.Cards.Where(aCard => aCard.MemoryGb >= vMinMemory).OrderByDescending(aCard => aCard.Availability is "HIGH" or "MEDIUM").ThenBy(aCard => aCard.PricePerHour).ToList();
            var vRunning = false;
            foreach (var vCard in vTry.Take(5))
            {
                aLine("card: " + vCard.Label);
                var vStart = await aComputers.StartAsync(vCard.Id).ConfigureAwait(false);
                aLine("start: " + vStart.Message);
                if (vStart.Done)
                {
                    vRunning = true;
                    break;
                }
            }

            if (!vRunning)
            {
                aLine("no card could be started");
                return 1;
            }

            // Wait for its ComfyUI to answer (the first start pulls the image and sets ComfyUI up).
            RunPodComputerView? vComputer = null;
            var vWaitUntil = DateTime.UtcNow.AddMinutes(40);
            while (DateTime.UtcNow < vWaitUntil)
            {
                vComputer = await aComputers.RefreshAsync().ConfigureAwait(false);
                if (vComputer is null)
                {
                    aLine("the computer ended while starting: " + ((await aComputers.GetOverviewAsync().ConfigureAwait(false)).Computer?.Note ?? string.Empty));
                    return 1;
                }

                if (vComputer.ComfyAnswers && vComputer.ServerId is not null)
                {
                    break;
                }

                if (vComputer.CostSoFar > vMaxUsd)
                {
                    aLine("over the money limit while starting");
                    return 1;
                }

                await Task.Delay(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            }

            if (vComputer?.ServerId is not { } vServerId)
            {
                aLine("its ComfyUI did not answer in 40 minutes");
                return 1;
            }

            aLine($"running: ComfyUI answers after {vComputer.RanSeconds} s · ${vComputer.PricePerHour:0.000} an hour");
            var vStore = aServices.GetRequiredService<IComfyServerStore>();
            var vListed = (await vStore.ListAsync().ConfigureAwait(false)).FirstOrDefault(aServer => aServer.ServerId == vServerId);
            aLine($"server list: \"{vListed?.Name}\" is in the ComfyUI servers (RunPod {(vListed?.IsStopped == true ? "stopped" : "running")})");
            var vTest = await aServices.GetRequiredService<ComfyServerService>().TestAsync(vServerId).ConfigureAwait(false);
            aLine($"test: {vTest?.Message} · version {vTest?.Version} · card {vTest?.Chip} · models {string.Join(", ", vTest?.Models.Select(aPair => aPair.Key + " " + aPair.Value) ?? [])}");
            var vServer = await vStore.ResolveAsync(vServerId).ConfigureAwait(false) ?? throw new InvalidOperationException("The server vanished.");

            // Without the password, its ComfyUI refuses (BRD-326).
            // A socket client with no password handler (a plain HttpClient on Mac Catalyst goes through the native URL session, which
            // blocked later calls in this window-less process).
            using (var vPlain = new HttpClient(new SocketsHttpHandler(), true) { Timeout = TimeSpan.FromSeconds(30) })
            {
                using var vRefused = await vPlain.GetAsync(vServer.Address + "/system_stats").ConfigureAwait(false);
                aLine($"without the password: HTTP {(int)vRefused.StatusCode}");
            }

            // BRD-324: the models go on through the app's installer, by RunPod's run-a-command call.
            var vInstaller = aServices.GetRequiredService<ServerModelInstaller>();
            var vModels = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(aFolder, "models.json")).ConfigureAwait(false)) as JsonArray ?? new JsonArray();
            foreach (var vModel in vModels)
            {
                var vItem = new ModelInstallItem
                {
                    InstallId = Guid.NewGuid(),
                    ModelName = (string?)vModel?["file"] ?? string.Empty,
                    DownloadUrl = (string?)vModel?["url"] ?? string.Empty,
                    Folder = (string?)vModel?["folder"],
                    FileName = (string?)vModel?["file"],
                    ServerId = vServerId,
                    State = "Downloading"
                };
                var vStarted = DateTime.UtcNow;
                var vLastShown = DateTime.MinValue;
                var vError = await vInstaller.RunAsync(vItem, vServer, null, aItem =>
                {
                    if (DateTime.UtcNow - vLastShown > TimeSpan.FromSeconds(30))
                    {
                        vLastShown = DateTime.UtcNow;
                        aLine($"  install {aItem.FileName}: {aItem.DownloadedBytes / 1_000_000} MB");
                    }

                    return Task.CompletedTask;
                }, CancellationToken.None).ConfigureAwait(false);
                aLine($"install {vItem.Folder}/{vItem.FileName}: {(vError is null ? "confirmed in ComfyUI's list" : vError)} · {vItem.DownloadedBytes / 1_000_000} MB in {(DateTime.UtcNow - vStarted).TotalSeconds:0} s");
                if (vError is not null)
                {
                    return 1;
                }
            }

            var vPicture = await MakeAsync(aServices, vServer, vUser, Path.Combine(aFolder, "picture.json"), "picture", aLibraries.DataFolder, aLine).ConfigureAwait(false);
            var vVideo = await MakeAsync(aServices, vServer, vUser, Path.Combine(aFolder, "video.json"), "video", aLibraries.DataFolder, aLine).ConfigureAwait(false);
            vExit = vPicture && vVideo ? 0 : 1;
        }
        catch (Exception vException)
        {
            aLine("failed: " + vException.GetType().Name + ": " + vException.Message);
            vExit = 1;
        }
        finally
        {
            // Always: stop the computer, remove anything TrStudio started, and read the account (BRD-326). Each step has a time limit.
            aLine("stopping the computer");
            using var vStopLimit = new CancellationTokenSource(TimeSpan.FromMinutes(4));
            var vStop = await aComputers.StopAsync("Stopped at the end of the RunPod proof.", vStopLimit.Token).ConfigureAwait(false);
            aLine($"stop: {vStop.Message}{(vStop.Computer is { } vEnded ? $" · ran {vEnded.RanSeconds} s · cost ${vEnded.CostSoFar:0.0000}" : string.Empty)}");
            using var vRemoveLimit = new CancellationTokenSource(TimeSpan.FromMinutes(4));
            var vRemoved = await aComputers.RemoveEveryTrStudioPodAsync(vRemoveLimit.Token).ConfigureAwait(false);
            aLine("removed: " + (vRemoved.Count == 0 ? "nothing else was left" : string.Join(", ", vRemoved)));
            var vServers = await aServices.GetRequiredService<IComfyServerStore>().ListAsync().ConfigureAwait(false);
            aLine("server list after: " + string.Join("; ", vServers.Where(aServer => aServer.RunPodPodId.Length > 0).Select(aServer => $"\"{aServer.Name}\" {(aServer.IsStopped ? "Stopped" : "Running")}")));
            await Task.Delay(TimeSpan.FromSeconds(20)).ConfigureAwait(false);
            var vAfter = await aComputers.CheckAccountAsync().ConfigureAwait(false);
            aLine("after: " + Describe(vAfter));
            if (vBefore.Balance is { } vB && vAfter.Balance is { } vA)
            {
                aLine($"balance before ${vB:0.0000} · after ${vA:0.0000} · RunPod charged ${vB - vA:0.0000} so far (RunPod may post the last minutes a little later)");
            }

            aLine($"exit={vExit}");
        }

        return vExit;
    }

    private static async Task<bool> MakeAsync(IServiceProvider aServices, ComfyServerContext aServer, string aUser, string aGraphFile, string aWhat, string aDataFolder, Action<string> aLine)
    {
        var vRuns = aServices.GetRequiredService<ComfyTestRunService>();
        ComfyTestRunState vState;
        using (ComfyServerScope.Enter(aServer))
        {
            vState = await vRuns.StartAsync(new ComfyTestRunRequest { WorkflowJson = await File.ReadAllTextAsync(aGraphFile).ConfigureAwait(false), Purpose = aWhat == "video" ? "video" : "picture", Seed = 7 }, aUser).ConfigureAwait(false);
            // Only the provider knows whether ComfyUI still has this particular prompt.
            while (!vState.Finished)
            {
                await Task.Delay(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                vState = vRuns.Get(vState.RunId, aUser) ?? throw new InvalidOperationException("TrStudio lost track of the RunPod run.");
            }
        }

        var vFile = string.Empty;
        if (vState.ResultAssetId is { } vAssetId && await aServices.GetRequiredService<IAssetRepository>().GetAsync(vAssetId, aUser).ConfigureAwait(false) is { } vAsset)
        {
            var vPath = Path.IsPathRooted(vAsset.StoragePath) ? vAsset.StoragePath : Path.Combine(aDataFolder, "assets", vAsset.StoragePath);
            var vInfo = new FileInfo(vPath);
            vFile = $" · {vAsset.Kind} {vAsset.Width}x{vAsset.Height} · {(vInfo.Exists ? vInfo.Length : 0)} bytes at {vPath}";
        }

        aLine($"{aWhat}: {vState.State} in {vState.ElapsedSeconds:0} s{vFile}{(vState.Error is { Length: > 0 } vError ? " · " + vError : string.Empty)}");
        return vState.State == "succeeded";
    }
}
