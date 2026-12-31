using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TrStudio.Engine.Domain.RunPod.Pods;

/// <summary>RunPod refused a call or could not be reached; the message is plain words and never carries the key.</summary>
public sealed class RunPodApiException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="aMessage">The plain message.</param>
    /// <param name="aStatus">The HTTP status, or 0 when RunPod was not reached.</param>
    /// <param name="aInner">What went wrong underneath.</param>
    public RunPodApiException(string aMessage, int aStatus = 0, Exception? aInner = null) : base(aMessage, aInner) => Status = aStatus;

    /// <summary>The HTTP status, or 0.</summary>
    public int Status { get; }
}

/// <summary>A card RunPod offers (<c>GET /catalog/gpus</c>).</summary>
/// <param name="Id">RunPod's id, used to create a pod.</param>
/// <param name="Name">The short name.</param>
/// <param name="MemoryGb">Memory in GB.</param>
/// <param name="SecurePrice">US dollars an hour on the secure cloud, or null when it is not offered there.</param>
/// <param name="Availability">HIGH, MEDIUM, LOW, NONE or empty.</param>
public sealed record RunPodGpu(string Id, string Name, int MemoryGb, decimal? SecurePrice, string Availability);

/// <summary>A template from RunPod's official list (<c>GET /catalog/templates</c>).</summary>
/// <param name="Id">The template id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Image">The container image.</param>
/// <param name="Disk">Its container disk in GB.</param>
/// <param name="PersistentGb">The size of its own volume in GB (TrStudio folds it into the container disk, so nothing outlives the pod).</param>
public sealed record RunPodTemplate(string Id, string Name, string Image, int Disk, int PersistentGb);

/// <summary>A pod as RunPod reports it.</summary>
/// <param name="Id">The pod id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Status">PROVISIONING, STARTING, RUNNING, EXITED, ERROR or TERMINATED.</param>
/// <param name="CostPerHour">What RunPod charges an hour for it.</param>
/// <param name="GpuId">The card's id.</param>
/// <param name="UptimeSeconds">Seconds since the container started, or null.</param>
/// <param name="StartedAt">When it started, or null.</param>
/// <param name="StopAt">When RunPod stops it by itself, or null.</param>
/// <param name="HasVolume">True when it has storage that outlives it.</param>
public sealed record RunPodPod(string Id, string Name, string Status, decimal CostPerHour, string GpuId, long? UptimeSeconds, DateTime? StartedAt, DateTime? StopAt, bool HasVolume);

/// <summary>What a command run in a pod returned (<c>POST /pods/{id}/exec</c>).</summary>
/// <param name="ExitCode">The exit code, or null when it was still running.</param>
/// <param name="Stdout">What it printed.</param>
/// <param name="Stderr">What it printed as errors.</param>
/// <param name="TimedOut">True when the call stopped waiting.</param>
public sealed record RunPodExecResult(int? ExitCode, string Stdout, string Stderr, bool TimedOut);

/// <summary>What a new pod is made of (<c>POST /pods</c>).</summary>
/// <param name="Name">Its name.</param>
/// <param name="Image">The container image (from the template).</param>
/// <param name="GpuId">The card's id.</param>
/// <param name="Disk">The container disk in GB.</param>
/// <param name="Ports">The ports opened, e.g. one http port.</param>
/// <param name="Env">The values given to the container.</param>
/// <param name="StopAt">When RunPod stops it by itself.</param>
/// <param name="MinCuda">The lowest CUDA version the image needs (read from its tag), or empty.</param>
public sealed record RunPodCreate(string Name, string Image, string GpuId, int Disk, IReadOnlyList<string> Ports, IReadOnlyDictionary<string, string> Env, DateTime StopAt, string MinCuda = "");

/// <summary>The RunPod calls TrStudio makes for computers (BRD-321). An interface so the service is tested without RunPod.</summary>
public interface IRunPodPodApi
{
    /// <summary>True when the key and RunPod's address are saved.</summary>
    bool IsConfigured { get; }

    /// <summary>The balance and billing mode.</summary>
    Task<(decimal Balance, string Mode)> GetBalanceAsync(CancellationToken aCancellationToken);

    /// <summary>What the account spends an hour now, or null when the key may not read it (RunPod's account:read).</summary>
    Task<decimal?> GetSpendRateAsync(CancellationToken aCancellationToken);

    /// <summary>How many storage volumes the account keeps (network and global; they bill while kept), or null when the key may not read them.</summary>
    Task<int?> CountVolumesAsync(CancellationToken aCancellationToken);

    /// <summary>The cards offered for pods, with availability.</summary>
    Task<IReadOnlyList<RunPodGpu>> ListGpusAsync(CancellationToken aCancellationToken);

    /// <summary>RunPod's official templates whose name has the search text.</summary>
    Task<IReadOnlyList<RunPodTemplate>> FindTemplatesAsync(string aSearch, CancellationToken aCancellationToken);

    /// <summary>Creates a pod.</summary>
    Task<RunPodPod> CreatePodAsync(RunPodCreate aCreate, CancellationToken aCancellationToken);

    /// <summary>One pod, or null when RunPod no longer has it.</summary>
    Task<RunPodPod?> GetPodAsync(string aPodId, CancellationToken aCancellationToken);

    /// <summary>Every pod in the account.</summary>
    Task<IReadOnlyList<RunPodPod>> ListPodsAsync(CancellationToken aCancellationToken);

    /// <summary>Moves the time RunPod stops the pod by itself.</summary>
    Task SetStopAtAsync(string aPodId, DateTime aStopAt, CancellationToken aCancellationToken);

    /// <summary>Removes the pod: nothing of it is kept and nothing bills. True when it is gone (or was already).</summary>
    Task<bool> TerminateAsync(string aPodId, CancellationToken aCancellationToken);

    /// <summary>
    /// Runs one command in the pod and waits up to the seconds given (1 to 25). RunPod takes at most 256 arguments of at most 4096
    /// characters each; a secret goes in <paramref name="aEnv"/> (at most 64 values of at most 16384 characters), never in the command.
    /// </summary>
    Task<RunPodExecResult> ExecAsync(string aPodId, IReadOnlyList<string> aCommand, IReadOnlyDictionary<string, string>? aEnv, int aTimeoutSeconds, CancellationToken aCancellationToken);
}

/// <summary>
/// RunPod's REST API v2 for computers (RunPod's API reference v2, read 10 Dec 2026): <c>/billing/balance</c>,
/// <c>/account/limits</c>, <c>/catalog/gpus</c>, <c>/catalog/templates</c>, <c>/pods</c>, <c>/pods/{id}</c>, <c>/pods/{id}/exec</c>. The
/// address and the key are those saved for RunPod on Registry &amp; providers; the key goes only in the Authorization header and is
/// never logged or put in a message.
/// </summary>
public sealed class RunPodPodApi : IRunPodPodApi
{
    /// <summary>The named HTTP client.</summary>
    public const string HttpClientName = "RunPodPods";

    private static readonly JsonSerializerOptions cJson = new(JsonSerializerDefaults.Web);
    private readonly IHttpClientFactory objHttp;
    private readonly RunPodOptions objOptions;

    /// <summary>Creates the client.</summary>
    /// <param name="aHttp">Factory of HTTP clients.</param>
    /// <param name="aOptions">The RunPod settings loaded from Registry &amp; providers.</param>
    public RunPodPodApi(IHttpClientFactory aHttp, RunPodOptions aOptions)
    {
        objHttp = aHttp;
        objOptions = aOptions;
    }

    /// <inheritdoc />
    public bool IsConfigured => objOptions.ComputersConfigured;

    /// <inheritdoc />
    public async Task<(decimal Balance, string Mode)> GetBalanceAsync(CancellationToken aCancellationToken)
    {
        var vNode = await SendAsync(HttpMethod.Get, "/billing/balance", null, aCancellationToken).ConfigureAwait(false);
        return (Dec(vNode?["balanceAmount"]) ?? 0m, (string?)vNode?["billingMode"] ?? string.Empty);
    }

    /// <inheritdoc />
    public async Task<decimal?> GetSpendRateAsync(CancellationToken aCancellationToken)
    {
        try
        {
            var vNode = await SendAsync(HttpMethod.Get, "/account/limits", null, aCancellationToken).ConfigureAwait(false);
            return Dec(vNode?["spendRate"]?["current"]) ?? 0m;
        }
        catch (RunPodApiException vException) when (vException.Status == 403)
        {
            // A key made without account:read cannot see the spend rate; the pod list still shows what runs.
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<int?> CountVolumesAsync(CancellationToken aCancellationToken)
    {
        var vCount = 0;
        foreach (var (vPath, vField) in new[] { ("/network-volumes", "networkVolumes"), ("/global-volumes", "globalVolumes") })
        {
            try
            {
                var vNode = await SendAsync(HttpMethod.Get, vPath, null, aCancellationToken).ConfigureAwait(false);
                var vItems = vNode as JsonArray ?? vNode?[vField] as JsonArray ?? vNode?["volumes"] as JsonArray ?? vNode?["data"] as JsonArray;
                vCount += vItems?.Count ?? 0;
            }
            catch (RunPodApiException vException) when (vException.Status is 403 or 404)
            {
                return null;
            }
        }

        return vCount;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RunPodGpu>> ListGpusAsync(CancellationToken aCancellationToken)
    {
        var vNode = await SendAsync(HttpMethod.Get, "/catalog/gpus?product=POD&cloud=SECURE&include=AVAILABILITY", null, aCancellationToken).ConfigureAwait(false);
        var vItems = vNode as JsonArray ?? vNode?["gpus"] as JsonArray ?? vNode?["gpuTypes"] as JsonArray ?? vNode?["data"] as JsonArray ?? new JsonArray();
        var vList = new List<RunPodGpu>();
        foreach (var vItem in vItems)
        {
            if (vItem is null || (string?)vItem["id"] is not { Length: > 0 } vId)
            {
                continue;
            }

            var vSecure = vItem["secure"] is JsonValue vFlag && vFlag.TryGetValue<bool>(out var vOn) ? vOn : true;
            vList.Add(new RunPodGpu(
                vId,
                (string?)vItem["name"] ?? vId,
                (int?)Dec(vItem["memory"]) ?? 0,
                vSecure ? Dec(vItem["price"]?["secure"]) : null,
                (string?)vItem["availability"] ?? string.Empty));
        }

        return vList;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RunPodTemplate>> FindTemplatesAsync(string aSearch, CancellationToken aCancellationToken)
    {
        var vNode = await SendAsync(HttpMethod.Get, "/catalog/templates?source=official&search=" + Uri.EscapeDataString(aSearch), null, aCancellationToken).ConfigureAwait(false);
        var vItems = vNode?["templates"] as JsonArray ?? vNode as JsonArray ?? new JsonArray();
        var vList = new List<RunPodTemplate>();
        foreach (var vItem in vItems)
        {
            if (vItem is null || (string?)vItem["id"] is not { Length: > 0 } vId || (string?)vItem["image"] is not { Length: > 0 } vImage)
            {
                continue;
            }

            if (vItem["serverless"] is JsonValue vServerless && vServerless.TryGetValue<bool>(out var vIsServerless) && vIsServerless)
            {
                continue;
            }

            vList.Add(new RunPodTemplate(vId, (string?)vItem["name"] ?? vId, vImage, (int?)Dec(vItem["disk"]) ?? 0, (int?)Dec(vItem["mounts"]?["persistent"]?["size"]) ?? 0));
        }

        return vList;
    }

    /// <inheritdoc />
    public async Task<RunPodPod> CreatePodAsync(RunPodCreate aCreate, CancellationToken aCancellationToken)
    {
        var vBody = new JsonObject
        {
            ["name"] = aCreate.Name,
            ["image"] = aCreate.Image,
            ["gpu"] = aCreate.MinCuda.Length > 0
                ? new JsonObject { ["id"] = aCreate.GpuId, ["count"] = 1, ["minCudaVersion"] = aCreate.MinCuda }
                : new JsonObject { ["id"] = aCreate.GpuId, ["count"] = 1 },
            ["cloud"] = "SECURE",
            ["disk"] = aCreate.Disk,
            ["ports"] = new JsonArray(aCreate.Ports.Select(aPort => (JsonNode?)JsonValue.Create(aPort)).ToArray()),
            ["env"] = new JsonObject(aCreate.Env.Select(aPair => new KeyValuePair<string, JsonNode?>(aPair.Key, JsonValue.Create(aPair.Value)))),
            ["startSsh"] = false,
            ["startJupyter"] = false,
            ["stopAt"] = aCreate.StopAt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture)
        };
        var vNode = await SendAsync(HttpMethod.Post, "/pods", vBody, aCancellationToken).ConfigureAwait(false);
        return ToPod(vNode) ?? throw new RunPodApiException("RunPod did not say which computer it made.");
    }

    /// <inheritdoc />
    public async Task<RunPodPod?> GetPodAsync(string aPodId, CancellationToken aCancellationToken)
    {
        try
        {
            return ToPod(await SendAsync(HttpMethod.Get, "/pods/" + Uri.EscapeDataString(aPodId), null, aCancellationToken).ConfigureAwait(false));
        }
        catch (RunPodApiException vException) when (vException.Status == 404)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RunPodPod>> ListPodsAsync(CancellationToken aCancellationToken)
    {
        var vNode = await SendAsync(HttpMethod.Get, "/pods", null, aCancellationToken).ConfigureAwait(false);
        var vItems = vNode?["pods"] as JsonArray ?? vNode as JsonArray ?? new JsonArray();
        return vItems.Select(ToPod).Where(aPod => aPod is not null).Select(aPod => aPod!).ToList();
    }

    /// <inheritdoc />
    public async Task SetStopAtAsync(string aPodId, DateTime aStopAt, CancellationToken aCancellationToken)
    {
        var vBody = new JsonObject { ["stopAt"] = aStopAt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture) };
        await SendAsync(HttpMethod.Patch, "/pods/" + Uri.EscapeDataString(aPodId), vBody, aCancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> TerminateAsync(string aPodId, CancellationToken aCancellationToken)
    {
        try
        {
            await SendAsync(HttpMethod.Delete, "/pods/" + Uri.EscapeDataString(aPodId), null, aCancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (RunPodApiException vException) when (vException.Status == 404)
        {
            return true;
        }
    }

    /// <inheritdoc />
    public async Task<RunPodExecResult> ExecAsync(string aPodId, IReadOnlyList<string> aCommand, IReadOnlyDictionary<string, string>? aEnv, int aTimeoutSeconds, CancellationToken aCancellationToken)
    {
        var vBody = new JsonObject
        {
            ["command"] = new JsonArray(aCommand.Select(aPart => (JsonNode?)JsonValue.Create(aPart)).ToArray()),
            ["timeoutSeconds"] = Math.Clamp(aTimeoutSeconds, 1, 25)
        };
        if (aEnv is { Count: > 0 })
        {
            vBody["env"] = new JsonObject(aEnv.Select(aPair => new KeyValuePair<string, JsonNode?>(aPair.Key, JsonValue.Create(aPair.Value))));
        }

        JsonNode? vNode;
        try
        {
            vNode = await SendAsync(HttpMethod.Post, "/pods/" + Uri.EscapeDataString(aPodId) + "/exec", vBody, aCancellationToken).ConfigureAwait(false);
        }
        catch (RunPodApiException vException) when (aEnv is { Count: > 0 })
        {
            // A value given to the command (the Hugging Face key) never reaches a message, a log or the screen.
            var vMessage = aEnv.Values.Where(aValue => aValue.Length > 0).Aggregate(vException.Message, (aText, aValue) => aText.Replace(aValue, "(hidden)", StringComparison.Ordinal));
            throw new RunPodApiException(vMessage, vException.Status);
        }

        return new RunPodExecResult(
            (int?)Dec(vNode?["exitCode"]),
            (string?)vNode?["stdout"] ?? string.Empty,
            (string?)vNode?["stderr"] ?? string.Empty,
            vNode?["timedOut"] is JsonValue vTimed && vTimed.TryGetValue<bool>(out var vWas) && vWas);
    }

    private async Task<JsonNode?> SendAsync(HttpMethod aMethod, string aPath, JsonNode? aBody, CancellationToken aCancellationToken)
    {
        if (!IsConfigured)
        {
            throw new RunPodApiException(RunPodComputerService.NotConfiguredMessage);
        }

        for (var vAttempt = 0; ; vAttempt++)
        {
            using var vRequest = new HttpRequestMessage(aMethod, objOptions.ApiAddress.TrimEnd('/') + aPath);
            vRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", objOptions.ApiKey);
            if (aBody is not null)
            {
                vRequest.Content = new StringContent(aBody.ToJsonString(cJson), Encoding.UTF8, "application/json");
            }

            HttpResponseMessage vResponse;
            try
            {
                vResponse = await objHttp.CreateClient(HttpClientName).SendAsync(vRequest, aCancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException vException)
            {
                throw new RunPodApiException("RunPod could not be reached: " + vException.Message, 0, vException);
            }
            catch (TaskCanceledException vException) when (!aCancellationToken.IsCancellationRequested)
            {
                throw new RunPodApiException("RunPod did not answer in time.", 0, vException);
            }

            using (vResponse)
            {
                var vText = await vResponse.Content.ReadAsStringAsync(aCancellationToken).ConfigureAwait(false);
                if (vResponse.StatusCode == HttpStatusCode.TooManyRequests && vAttempt < 3)
                {
                    // RunPod asks callers to wait the seconds it gives before trying again.
                    var vWait = vResponse.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5);
                    await Task.Delay(vWait > TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(60) : vWait, aCancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (!vResponse.IsSuccessStatusCode)
                {
                    throw new RunPodApiException(Plain((int)vResponse.StatusCode, vText), (int)vResponse.StatusCode);
                }

                return vText.Length == 0 ? null : JsonNode.Parse(vText);
            }
        }
    }

    private static string Plain(int aStatus, string aBody)
    {
        string? vDetail = null;
        try
        {
            var vNode = JsonNode.Parse(aBody);
            vDetail = (string?)vNode?["message"] ?? (string?)vNode?["detail"] ?? (string?)vNode?["error"] ?? (string?)vNode?["title"];
            // RunPod's 422 lists each rule the request broke (RFC 9457 "errors"); "Request validation failed." alone hid the reason.
            if (vNode?["errors"] is JsonArray vErrors && vErrors.Count > 0)
            {
                vDetail = (vDetail ?? string.Empty).Trim() + " " + string.Join("; ", vErrors.Select(aError => aError is JsonValue vValue && vValue.TryGetValue<string>(out var vText) ? vText : aError?.ToJsonString()).Take(5));
            }
        }
        catch (JsonException)
        {
            // Not JSON: the status says enough.
        }

        var vWhat = aStatus switch
        {
            401 => "RunPod refused the key saved on Registry & providers.",
            402 => "The RunPod balance is too low to start a computer.",
            403 => "The RunPod key may not do this (check the key's permissions on RunPod).",
            404 => "RunPod does not have that.",
            409 => "RunPod cannot do that now.",
            _ => $"RunPod answered HTTP {aStatus}."
        };
        return string.IsNullOrWhiteSpace(vDetail) ? vWhat : vWhat + " " + vDetail.Trim();
    }

    private static RunPodPod? ToPod(JsonNode? aNode)
    {
        if (aNode is null || (string?)aNode["id"] is not { Length: > 0 } vId)
        {
            return null;
        }

        var vMounts = aNode["mounts"];
        var vHasVolume = vMounts?["persistent"] is JsonObject || (vMounts?["network"] as JsonArray)?.Count > 0 || (vMounts?["global"] as JsonArray)?.Count > 0;
        return new RunPodPod(
            vId,
            (string?)aNode["name"] ?? string.Empty,
            (string?)aNode["status"] ?? string.Empty,
            Dec(aNode["cost"]) ?? 0m,
            (string?)aNode["gpu"]?["id"] ?? string.Empty,
            (long?)Dec(aNode["runtime"]?["uptime"]),
            Date(aNode["startedAt"]),
            Date(aNode["stopAt"]),
            vHasVolume);
    }

    private static decimal? Dec(JsonNode? aNode)
    {
        if (aNode is not JsonValue vValue)
        {
            return null;
        }

        if (vValue.TryGetValue<decimal>(out var vDecimal))
        {
            return vDecimal;
        }

        if (vValue.TryGetValue<double>(out var vDouble))
        {
            return (decimal)vDouble;
        }

        return vValue.TryGetValue<string>(out var vText) && decimal.TryParse(vText, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var vParsed) ? vParsed : null;
    }

    private static DateTime? Date(JsonNode? aNode)
        => aNode is JsonValue vValue && vValue.TryGetValue<string>(out var vText) && DateTime.TryParse(vText, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var vWhen) ? vWhen : null;
}
