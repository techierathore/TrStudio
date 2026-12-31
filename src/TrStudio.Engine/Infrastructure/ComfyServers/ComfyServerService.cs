using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Infrastructure.ComfyServers;

/// <summary>
/// What Hardware &amp; Setup does with a ComfyUI server (REQ-UI-192, BRD-314): Test reads the server's own report, never an address
/// written in the code. ComfyUI gives its version, memory and device (<c>/system_stats</c>), its queue (<c>/queue</c>) and the
/// files in each models folder (<c>/models</c>, <c>/models/{folder}</c>); the helper, when there is one, adds the machine's chip.
/// </summary>
public sealed class ComfyServerService
{
    /// <summary>Name of the HTTP client for the report.</summary>
    public const string HttpClientName = "ComfyServerProbe";

    /// <summary>How long one read waits.</summary>
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(8);

    private readonly IComfyServerStore objStore;
    private readonly IHttpClientFactory objHttp;
    private readonly HelperClient objHelper;
    private readonly ILogger<ComfyServerService>? objLogger;

    /// <summary>Initialises the service.</summary>
    /// <param name="aStore">The saved list.</param>
    /// <param name="aHttp">Factory of HTTP clients.</param>
    /// <param name="aHelper">The helper client.</param>
    /// <param name="aLogger">Logger.</param>
    public ComfyServerService(IComfyServerStore aStore, IHttpClientFactory aHttp, HelperClient aHelper, ILogger<ComfyServerService>? aLogger = null)
    {
        objStore = aStore;
        objHttp = aHttp;
        objHelper = aHelper;
        objLogger = aLogger;
    }

    /// <summary>Tests a saved server and keeps what was read.</summary>
    /// <param name="aServerId">The server.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The result, or null when the server is not in the list.</returns>
    public async Task<ComfyServerTestResult?> TestAsync(Guid aServerId, CancellationToken aCancellationToken = default)
    {
        var vServer = await objStore.ResolveAsync(aServerId, aCancellationToken).ConfigureAwait(false);
        if (vServer is null || vServer.ServerId != aServerId)
        {
            return null;
        }

        if (vServer.IsRunPod && vServer.Password.Length == 0)
        {
            // A RunPod computer that is not running is Stopped, not an error (BRD-322); nothing is called.
            return new ComfyServerTestResult { TestedUtc = DateTime.UtcNow, HelperMessage = "No helper", Message = $"{vServer.Name} is stopped. Start it again on RunPod & Ops." };
        }

        var vResult = await ReadAsync(vServer, aCancellationToken).ConfigureAwait(false);
        await objStore.KeepTestAsync(aServerId, vResult, aCancellationToken).ConfigureAwait(false);
        if (vResult.Reached)
        {
            await PreferAnsweringAsync(aServerId, aCancellationToken).ConfigureAwait(false);
        }

        return vResult;
    }

    /// <summary>Tests every saved server, so the list, the pickers and their models are current (used at app start).</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    public async Task TestAllAsync(CancellationToken aCancellationToken = default)
    {
        var vServers = await objStore.ListAsync(aCancellationToken).ConfigureAwait(false);
        foreach (var vServer in vServers.Where(aServer => !aServer.IsStopped))
        {
            await TestAsync(vServer.ServerId, aCancellationToken).ConfigureAwait(false);
        }
    }

    // REQ-UI-197: when the default server does not answer and this one does, this one becomes the default, so a screen
    // that uses "the default" never says nothing is connected while a saved server is answering.
    private async Task PreferAnsweringAsync(Guid aServerId, CancellationToken aCancellationToken)
    {
        var vServers = await objStore.ListAsync(aCancellationToken).ConfigureAwait(false);
        var vDefault = vServers.FirstOrDefault(aServer => aServer.IsDefault);
        if (vDefault is null || (vDefault.ServerId != aServerId && vDefault.LastTest?.Reached != true))
        {
            await objStore.MakeDefaultAsync(aServerId, aCancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Reads a server's own report.</summary>
    /// <param name="aServer">The server.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<ComfyServerTestResult> ReadAsync(ComfyServerContext aServer, CancellationToken aCancellationToken = default)
    {
        var vResult = new ComfyServerTestResult { TestedUtc = DateTime.UtcNow, HasHelper = aServer.HasHelper };
        var vHelper = await objHelper.HealthAsync(aServer, aCancellationToken).ConfigureAwait(false);
        vResult.HelperAnswers = vHelper.Reached;
        vResult.HelperMessage = aServer.HasHelper ? vHelper.Message : "No helper";
        if (vHelper.Reached)
        {
            vResult.Chip = vHelper.Chip;
            vResult.MemoryGb = vHelper.MemoryGb;
        }

        try
        {
            var vStats = await GetStatsAsync(aServer.Address, aCancellationToken).ConfigureAwait(false);
            vResult.Reached = true;
            vResult.Version = (string?)vStats?["system"]?["comfyui_version"] ?? string.Empty;
            // A ComfyUI may list no device at all ("devices": []): an empty list is read as no card, never indexed (owner run of 10 Dec 2026).
            if (vResult.Chip.Length == 0 && (string?)(vStats?["devices"] as JsonArray)?.FirstOrDefault()?["name"] is { Length: > 0 } vCardName)
            {
                // A server with no helper (a RunPod computer) names its graphics card in ComfyUI's own report.
                // ComfyUI names it like "cuda:0 <card> : cudaMallocAsync"; only the card's name is kept.
                var vClean = System.Text.RegularExpressions.Regex.Replace(vCardName, @"^\w+:\d+\s+", string.Empty);
                var vColon = vClean.IndexOf(" :", StringComparison.Ordinal);
                vResult.Chip = (vColon > 0 ? vClean[..vColon] : vClean).Trim();
            }
            if (vResult.MemoryGb is null && (double?)vStats?["system"]?["ram_total"] is { } vRam && vRam > 0)
            {
                vResult.MemoryGb = Math.Round(vRam / 1024 / 1024 / 1024, 0);
            }

            if (vResult.Chip.Length == 0 && (vStats?["devices"] as JsonArray)?.FirstOrDefault() is { } vDevice)
            {
                vResult.Chip = (string?)vDevice["name"] ?? string.Empty;
            }
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            if (aCancellationToken.IsCancellationRequested)
            {
                throw;
            }

            objLogger?.LogInformation("ComfyUI server {Name} did not answer: {Reason}", aServer.Name, vException.GetType().Name);
            vResult.NetworkBlocked = HomeNetworkBlock.Looks(aServer.Address, vException, OnMac);
            vResult.Message = vResult.NetworkBlocked
                ? HomeNetworkBlock.Message(aServer.Address)
                : $"Nothing answered at {aServer.Address}. Start ComfyUI there (and check the address), then press Test again.";
            return vResult;
        }

        try
        {
            var vQueue = await GetAsync(aServer.Address + "/queue", aCancellationToken).ConfigureAwait(false);
            vResult.Running = (vQueue?["queue_running"] as JsonArray)?.Count ?? 0;
            vResult.Waiting = (vQueue?["queue_pending"] as JsonArray)?.Count ?? 0;
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            if (aCancellationToken.IsCancellationRequested)
            {
                throw;
            }

            vResult.Message = $"ComfyUI answered at {aServer.Address}, but not everything could be read ({vException.GetType().Name}).";
            return vResult;
        }

        try
        {
            // An older ComfyUI has no model list; the server still answers, and its helper's counts (below) are used instead.
            var vFolders = await GetAsync(aServer.Address + "/models", aCancellationToken).ConfigureAwait(false) as JsonArray;
            foreach (var vFolder in vFolders?.Select(aNode => aNode?.GetValue<string>()).Where(aName => !string.IsNullOrEmpty(aName)).Cast<string>() ?? [])
            {
                var vFiles = await GetAsync(aServer.Address + "/models/" + Uri.EscapeDataString(vFolder), aCancellationToken).ConfigureAwait(false) as JsonArray;
                vResult.Models[vFolder] = vFiles?.Count ?? 0;
                vResult.Files[vFolder] = vFiles?.Select(aNode => aNode?.ToString() ?? string.Empty).Where(aName => aName.Length > 0).ToList() ?? new();
            }
        }
        catch (Exception vException) when (vException is HttpRequestException or System.Text.Json.JsonException or InvalidOperationException)
        {
            objLogger?.LogInformation("ComfyUI server {Name} gave no model list: {Reason}", aServer.Name, vException.GetType().Name);
            vResult.Models.Clear();
            vResult.Files.Clear();
        }

        if (vResult.Models.Count == 0 && vHelper.Reached && vHelper.Root?["modelFolders"] is JsonObject vCounts)
        {
            foreach (var vPair in vCounts)
            {
                vResult.Models[vPair.Key] = vPair.Value?.GetValue<int>() ?? 0;
            }
        }

        vResult.Message = $"{aServer.Name} answers{(vResult.Version.Length > 0 ? $" (ComfyUI {vResult.Version})" : string.Empty)}.";
        return vResult;
    }

    private static bool OnMac => OperatingSystem.IsMacCatalyst() || OperatingSystem.IsMacOS();

    // While macOS is still asking "allow TrStudio to find devices on your local network?", a call fails at once.
    // So a call that looks blocked is tried again a few times before the person is told.
    private async Task<JsonNode?> GetStatsAsync(string aAddress, CancellationToken aCancellationToken)
    {
        for (var vAttempt = 1; ; vAttempt++)
        {
            try
            {
                return await GetAsync(aAddress + "/system_stats", aCancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException vException) when (vAttempt < 4 && HomeNetworkBlock.Looks(aAddress, vException, OnMac))
            {
                await Task.Delay(TimeSpan.FromSeconds(3), aCancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task<JsonNode?> GetAsync(string aUrl, CancellationToken aCancellationToken)
    {
        using var vTimeout = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
        vTimeout.CancelAfter(ReadTimeout);
        var vClient = objHttp.CreateClient(HttpClientName);
        using var vResponse = await vClient.GetAsync(aUrl, vTimeout.Token).ConfigureAwait(false);
        vResponse.EnsureSuccessStatusCode();
        return JsonNode.Parse(await vResponse.Content.ReadAsStringAsync(vTimeout.Token).ConfigureAwait(false));
    }
}
