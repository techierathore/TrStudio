using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>A call ComfyUI refused or could not answer; the message is plain words for the Operator.</summary>
public sealed class ComfyApiException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="aMessage">The plain message.</param>
    /// <param name="aInner">What went wrong underneath, if anything.</param>
    public ComfyApiException(string aMessage, Exception? aInner = null) : base(aMessage, aInner)
    {
    }
}

/// <summary>What <c>GET /system_stats</c> says about memory right now.</summary>
/// <param name="RamUsedGb">RAM in use: total minus free, in gigabytes (1e9 bytes).</param>
/// <param name="VramUsedGb">Graphics memory torch holds (total minus free), in gigabytes; 0 when ComfyUI does not say.</param>
public sealed record ComfyMemorySample(decimal RamUsedGb, decimal VramUsedGb);

/// <summary>What <c>GET /queue</c> says: how many jobs run and wait at ComfyUI right now.</summary>
/// <param name="Running">Jobs running.</param>
/// <param name="Pending">Jobs waiting.</param>
public sealed record ComfyQueueState(int Running, int Pending)
{
    /// <summary>True when anything runs or waits.</summary>
    public bool Busy => Running + Pending > 0;
}

/// <summary>One file a finished job produced.</summary>
/// <param name="FileName">The file name.</param>
/// <param name="Subfolder">The subfolder.</param>
/// <param name="Type">The folder type (<c>output</c>, <c>temp</c>).</param>
/// <param name="Section">The history section it came from (<c>images</c>, <c>videos</c>, <c>gifs</c>, <c>audio</c>).</param>
/// <param name="Animated">True when ComfyUI flagged the output animated.</param>
public sealed record ComfyOutputFile(string FileName, string Subfolder, string Type, string Section, bool Animated);

/// <summary>The end of a job at ComfyUI.</summary>
/// <param name="Success">True when ComfyUI says it succeeded.</param>
/// <param name="Error">The plain failure message when it did not.</param>
/// <param name="Files">The files it produced.</param>
public sealed record ComfyHistoryResult(bool Success, string? Error, IReadOnlyList<ComfyOutputFile> Files);

/// <summary>
/// The REST calls TrStudio makes to a ComfyUI it is connected to: the queue, memory, input upload, the prompt, history and the
/// output files, and the template and saved-workflow lists. The address is read from the shared <see cref="ComfyUiOptions"/>
/// on every call, so a new connection in Hardware and Setup is used at once.
/// </summary>
public class ComfyApiClient
{
    /// <summary>The named HTTP client.</summary>
    public const string HttpClientName = "ComfyUi";

    private readonly IHttpClientFactory objHttpClientFactory;
    private readonly ComfyUiOptions objOptions;

    /// <summary>Creates the client.</summary>
    /// <param name="aHttpClientFactory">Factory of the HTTP client.</param>
    /// <param name="aOptions">The shared ComfyUI options.</param>
    public ComfyApiClient(IHttpClientFactory aHttpClientFactory, ComfyUiOptions aOptions)
    {
        objHttpClientFactory = aHttpClientFactory;
        objOptions = aOptions;
    }

    /// <summary>Whether an address is set.</summary>
    public bool IsConfigured => objOptions.IsConfigured;

    private string Url(string aPath) => objOptions.BaseUrl.TrimEnd('/') + aPath;

    private HttpClient Client() => objHttpClientFactory.CreateClient(HttpClientName);

    private ComfyApiException Unreachable(Exception aInner)
        => new($"ComfyUI is not reachable at {objOptions.BaseUrl}. Start ComfyUI and connect it again in Hardware and Setup.", aInner);

    private async Task<string> GetStringAsync(string aPath, CancellationToken aCancellationToken)
    {
        try
        {
            using var vResponse = await Client().GetAsync(Url(aPath), aCancellationToken).ConfigureAwait(false);
            if (!vResponse.IsSuccessStatusCode)
            {
                throw new ComfyApiException($"ComfyUI answered HTTP {(int)vResponse.StatusCode} for {aPath}.");
            }

            return await vResponse.Content.ReadAsStringAsync(aCancellationToken).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is HttpRequestException or InvalidOperationException or UriFormatException
            || (vException is TaskCanceledException && !aCancellationToken.IsCancellationRequested))
        {
            // No address is saved (or a bad one), or nothing answered: all read as "not reachable".
            throw Unreachable(vException);
        }
    }

    /// <summary>Reads <c>/object_info</c>: every node type ComfyUI can run.</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The raw JSON.</returns>
    public Task<string> GetObjectInfoAsync(CancellationToken aCancellationToken) => GetStringAsync("/object_info", aCancellationToken);

    /// <summary>Reads <c>/system_stats</c> and returns the memory in use.</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The sample, or null when ComfyUI did not say.</returns>
    public async Task<ComfyMemorySample?> GetMemoryAsync(CancellationToken aCancellationToken)
    {
        using var vDocument = JsonDocument.Parse(await GetStringAsync("/system_stats", aCancellationToken).ConfigureAwait(false));
        if (!vDocument.RootElement.TryGetProperty("system", out var vSystem) || !vSystem.TryGetProperty("ram_total", out var vTotal) || !vSystem.TryGetProperty("ram_free", out var vFree))
        {
            return null;
        }

        var vVram = 0m;
        if (vDocument.RootElement.TryGetProperty("devices", out var vDevices) && vDevices.ValueKind == JsonValueKind.Array && vDevices.GetArrayLength() > 0)
        {
            var vDevice = vDevices[0];
            if (vDevice.TryGetProperty("torch_vram_total", out var vTorchTotal) && vDevice.TryGetProperty("torch_vram_free", out var vTorchFree))
            {
                vVram = ((decimal)vTorchTotal.GetDouble() - (decimal)vTorchFree.GetDouble()) / 1_000_000_000m;
            }
        }

        return new ComfyMemorySample(((decimal)vTotal.GetDouble() - (decimal)vFree.GetDouble()) / 1_000_000_000m, Math.Max(0m, vVram));
    }

    /// <summary>
    /// Asks ComfyUI to let go of its models and free its memory (<c>POST /free</c>), so what runs next has the Mac's
    /// memory. Best effort: true when ComfyUI answered.
    /// </summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>True when ComfyUI took the request.</returns>
    public async Task<bool> FreeMemoryAsync(CancellationToken aCancellationToken)
    {
        try
        {
            using var vContent = new StringContent("{\"unload_models\":true,\"free_memory\":true}", System.Text.Encoding.UTF8, "application/json");
            using var vResponse = await Client().PostAsync(Url("/free"), vContent, aCancellationToken).ConfigureAwait(false);
            return vResponse.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (TaskCanceledException) when (!aCancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>Reads <c>/queue</c>.</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>How many jobs run and wait.</returns>
    public async Task<ComfyQueueState> GetQueueAsync(CancellationToken aCancellationToken)
    {
        using var vDocument = JsonDocument.Parse(await GetStringAsync("/queue", aCancellationToken).ConfigureAwait(false));
        int Count(string aName) => vDocument.RootElement.TryGetProperty(aName, out var vList) && vList.ValueKind == JsonValueKind.Array ? vList.GetArrayLength() : 0;
        return new ComfyQueueState(Count("queue_running"), Count("queue_pending"));
    }

    // Queue entries are [priority, prompt_id, graph, ...]. Another job, even one that mentions
    // this id in its graph, is not evidence that the rented computer still has our job.
    private async Task<bool> IsQueuedAsync(string aPromptId, CancellationToken aCancellationToken)
    {
        using var vDocument = JsonDocument.Parse(await GetStringAsync("/queue", aCancellationToken).ConfigureAwait(false));
        bool Contains(string aName) => vDocument.RootElement.ValueKind == JsonValueKind.Object
            && vDocument.RootElement.TryGetProperty(aName, out var vList) && vList.ValueKind == JsonValueKind.Array
            && vList.EnumerateArray().Any(aRow => aRow.ValueKind == JsonValueKind.Array && aRow.GetArrayLength() >= 2
                && aRow[1].ValueKind == JsonValueKind.String && aRow[1].ValueEquals(aPromptId));
        return Contains("queue_running") || Contains("queue_pending");
    }

    /// <summary>Uploads a picture to ComfyUI's input folder (<c>POST /upload/image</c>, overwrite on).</summary>
    /// <param name="aBytes">The picture.</param>
    /// <param name="aFileName">The file name to store it under.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The name a LoadImage node must use (with its subfolder when ComfyUI put it in one).</returns>
    public async Task<string> UploadImageAsync(byte[] aBytes, string aFileName, CancellationToken aCancellationToken)
    {
        using var vForm = new MultipartFormDataContent();
        var vFile = new ByteArrayContent(aBytes);
        vFile.Headers.ContentType = new MediaTypeHeaderValue(MediaTypeFor(aFileName));
        vForm.Add(vFile, "image", aFileName);
        vForm.Add(new StringContent("true"), "overwrite");
        try
        {
            using var vResponse = await Client().PostAsync(Url("/upload/image"), vForm, aCancellationToken).ConfigureAwait(false);
            var vBody = await vResponse.Content.ReadAsStringAsync(aCancellationToken).ConfigureAwait(false);
            if (!vResponse.IsSuccessStatusCode)
            {
                throw new ComfyApiException($"ComfyUI did not take the input picture (HTTP {(int)vResponse.StatusCode}): {Trim(vBody)}");
            }

            var vAnswer = JsonNode.Parse(vBody);
            var vName = vAnswer?["name"]?.ToString();
            if (string.IsNullOrWhiteSpace(vName))
            {
                throw new ComfyApiException("ComfyUI took the input picture but did not say what it is called.");
            }

            var vSubfolder = vAnswer?["subfolder"]?.ToString();
            return string.IsNullOrWhiteSpace(vSubfolder) ? vName : $"{vSubfolder}/{vName}";
        }
        catch (HttpRequestException vException)
        {
            throw Unreachable(vException);
        }
    }

    /// <summary>Sends the graph (<c>POST /prompt</c>).</summary>
    /// <param name="aGraphJson">The API-format graph.</param>
    /// <param name="aClientId">The client id.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The prompt id.</returns>
    /// <exception cref="ComfyApiException">ComfyUI refused it; the message names the node and the input.</exception>
    public async Task<string> PostPromptAsync(string aGraphJson, string aClientId, CancellationToken aCancellationToken)
    {
        var vBody = new JsonObject { ["prompt"] = JsonNode.Parse(aGraphJson), ["client_id"] = aClientId };
        using var vContent = new StringContent(vBody.ToJsonString(), Encoding.UTF8, "application/json");
        try
        {
            using var vResponse = await Client().PostAsync(Url("/prompt"), vContent, aCancellationToken).ConfigureAwait(false);
            var vText = await vResponse.Content.ReadAsStringAsync(aCancellationToken).ConfigureAwait(false);
            if (!vResponse.IsSuccessStatusCode)
            {
                throw new ComfyApiException(DescribeRefusal(vText, (int)vResponse.StatusCode));
            }

            var vId = JsonNode.Parse(vText)?["prompt_id"]?.ToString();
            return string.IsNullOrWhiteSpace(vId) ? throw new ComfyApiException("ComfyUI took the workflow but gave no job id.") : vId;
        }
        catch (HttpRequestException vException)
        {
            throw Unreachable(vException);
        }
    }

    /// <summary>
    /// Turns ComfyUI's 400 answer (<c>error</c> and <c>node_errors</c>) into one plain message naming each node and input.
    /// </summary>
    /// <param name="aBody">The answer body.</param>
    /// <param name="aStatus">The HTTP status.</param>
    /// <returns>The message.</returns>
    public static string DescribeRefusal(string aBody, int aStatus)
    {
        try
        {
            var vRoot = JsonNode.Parse(aBody);
            var vParts = new List<string>();
            var vTop = vRoot?["error"] is JsonObject vError ? vError["message"]?.ToString() : vRoot?["error"]?.ToString();
            var vDetails = vRoot?["error"] is JsonObject vErrorObject ? vErrorObject["details"]?.ToString() : null;
            if (!string.IsNullOrWhiteSpace(vTop))
            {
                vParts.Add(string.IsNullOrWhiteSpace(vDetails) ? vTop! : $"{vTop} ({vDetails})");
            }

            if (vRoot?["node_errors"] is JsonObject vNodeErrors)
            {
                foreach (var vNode in vNodeErrors)
                {
                    var vClass = vNode.Value?["class_type"]?.ToString() ?? "a node";
                    if (vNode.Value?["errors"] is not JsonArray vErrors)
                    {
                        continue;
                    }

                    foreach (var vProblem in vErrors.OfType<JsonObject>())
                    {
                        var vInput = vProblem["extra_info"]?["input_name"]?.ToString();
                        var vMessage = vProblem["message"]?.ToString() ?? "refused";
                        var vMore = vProblem["details"]?.ToString();
                        vParts.Add($"{vClass} (node {vNode.Key}){(vInput is null ? string.Empty : $", input '{vInput}'")}: {vMessage}{(string.IsNullOrWhiteSpace(vMore) ? string.Empty : $" - {vMore}")}");
                    }
                }
            }

            return vParts.Count == 0 ? $"ComfyUI refused the workflow (HTTP {aStatus}): {Trim(aBody)}" : "ComfyUI refused the workflow: " + string.Join("; ", vParts);
        }
        catch (JsonException)
        {
            return $"ComfyUI refused the workflow (HTTP {aStatus}): {Trim(aBody)}";
        }
    }

    /// <summary>Reads the end of one job from <c>/history/{id}</c>.</summary>
    /// <param name="aPromptId">The prompt id.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The result, or null while ComfyUI has no record of the job yet.</returns>
    public async Task<ComfyHistoryResult?> GetHistoryAsync(string aPromptId, CancellationToken aCancellationToken)
        => (await ReadHistoryAsync(aPromptId, aCancellationToken).ConfigureAwait(false)).End;

    // REQ-FN-169: the normal client timeout allows large file transfers. Status reads need
    // separate short limits so a stalled history request still leaves time to check the queue.
    internal async Task<(ComfyHistoryResult? End, bool Active)> ProbeRentedPromptAsync(string aPromptId, CancellationToken aCancellationToken)
    {
        try
        {
            using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
            vLimit.CancelAfter(TimeSpan.FromSeconds(10));
            var vHistory = await ReadHistoryAsync(aPromptId, vLimit.Token, aRented: true).ConfigureAwait(false);
            if (vHistory.End is not null || vHistory.Active)
            {
                return vHistory;
            }
        }
        catch (Exception vException) when (!aCancellationToken.IsCancellationRequested && vException is ComfyApiException or JsonException or OperationCanceledException)
        {
            // A proxy can lose a history read while the queue still answers.
        }

        using var vQueueLimit = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
        vQueueLimit.CancelAfter(TimeSpan.FromSeconds(10));
        return (null, await IsQueuedAsync(aPromptId, vQueueLimit.Token).ConfigureAwait(false));
    }

    private async Task<(ComfyHistoryResult? End, bool Active)> ReadHistoryAsync(string aPromptId, CancellationToken aCancellationToken, bool aRented = false)
    {
        var vText = await GetStringAsync($"/history/{Uri.EscapeDataString(aPromptId)}", aCancellationToken).ConfigureAwait(false);
        var vRoot = JsonNode.Parse(vText) as JsonObject;
        if (vRoot?[aPromptId] is not JsonObject vEntry)
        {
            return (null, false);
        }

        var vStatus = vEntry["status"] as JsonObject;
        var vState = vStatus?["status_str"]?.ToString();
        var vCompleted = vStatus?["completed"] is JsonValue vFlag && vFlag.TryGetValue<bool>(out var vDone) && vDone;
        var vFiles = ReadFiles(vEntry["outputs"] as JsonObject);

        string? vError = null;
        if (vStatus?["messages"] is JsonArray vMessages)
        {
            foreach (var vMessage in vMessages.OfType<JsonArray>())
            {
                var vKind = vMessage.Count > 0 ? vMessage[0]?.ToString() : null;
                var vData = vMessage.Count > 1 ? vMessage[1] as JsonObject : null;
                if (vKind == "execution_error")
                {
                    var vNodeType = vData?["node_type"]?.ToString() ?? "a node";
                    var vNodeId = vData?["node_id"]?.ToString();
                    var vWhy = vData?["exception_message"]?.ToString()?.Trim() ?? vData?["exception_type"]?.ToString() ?? "it failed";
                    vError = $"ComfyUI stopped at {vNodeType}{(vNodeId is null ? string.Empty : $" (node {vNodeId})")}: {vWhy}";
                }
                else if (vKind == "execution_interrupted" && vError is null)
                {
                    vError = "ComfyUI stopped this job before it finished (it was interrupted).";
                }
            }
        }

        if (vError is null && (vState == "success" || (vState is null && vCompleted)))
        {
            return (new ComfyHistoryResult(true, null, vFiles), false);
        }

        if (aRented && vError is null && vState is "running" or "pending" or "queued" or "executing" or "in_progress")
        {
            return (null, true);
        }

        if (aRented && vError is null && string.IsNullOrWhiteSpace(vState))
        {
            return (null, false); // An incomplete history record needs confirmation from the queue.
        }

        return (new ComfyHistoryResult(false, vError ?? $"ComfyUI ended the job without a result (status '{vState ?? "unknown"}').", vFiles), false);
    }

    private static List<ComfyOutputFile> ReadFiles(JsonObject? aOutputs)
    {
        var vFiles = new List<ComfyOutputFile>();
        if (aOutputs is null)
        {
            return vFiles;
        }

        foreach (var vNode in aOutputs)
        {
            if (vNode.Value is not JsonObject vOutput)
            {
                continue;
            }

            var vAnimated = vOutput["animated"] is JsonArray vFlags && vFlags.Any(aFlag => aFlag is JsonValue vValue && vValue.TryGetValue<bool>(out var vTrue) && vTrue);
            foreach (var vSection in new[] { "images", "videos", "gifs", "audio" })
            {
                if (vOutput[vSection] is not JsonArray vList)
                {
                    continue;
                }

                foreach (var vItem in vList.OfType<JsonObject>())
                {
                    var vName = vItem["filename"]?.ToString();
                    if (string.IsNullOrWhiteSpace(vName))
                    {
                        continue;
                    }

                    vFiles.Add(new ComfyOutputFile(vName, vItem["subfolder"]?.ToString() ?? string.Empty, vItem["type"]?.ToString() ?? "output", vSection, vAnimated));
                }
            }
        }

        return vFiles;
    }

    /// <summary>Downloads one output (<c>GET /view</c>).</summary>
    /// <param name="aFile">The file.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The bytes.</returns>
    public async Task<byte[]> DownloadAsync(ComfyOutputFile aFile, CancellationToken aCancellationToken)
    {
        var vPath = "/view?filename=" + Uri.EscapeDataString(aFile.FileName) + "&subfolder=" + Uri.EscapeDataString(aFile.Subfolder) + "&type=" + Uri.EscapeDataString(aFile.Type);
        try
        {
            using var vResponse = await Client().GetAsync(Url(vPath), aCancellationToken).ConfigureAwait(false);
            if (!vResponse.IsSuccessStatusCode)
            {
                throw new ComfyApiException($"ComfyUI would not give the result file '{aFile.FileName}' (HTTP {(int)vResponse.StatusCode}).");
            }

            return await vResponse.Content.ReadAsByteArrayAsync(aCancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException vException)
        {
            throw Unreachable(vException);
        }
    }

    /// <summary>Lists ComfyUI's templates (<c>/templates/index.json</c>): a name and a title each.</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>(group, name, title) per template.</returns>
    public async Task<IReadOnlyList<(string Group, string Name, string Title)>> ListTemplatesAsync(CancellationToken aCancellationToken)
    {
        var vResult = new List<(string, string, string)>();
        var vRoot = JsonNode.Parse(await GetStringAsync("/templates/index.json", aCancellationToken).ConfigureAwait(false));
        if (vRoot is JsonArray vGroups)
        {
            foreach (var vGroup in vGroups.OfType<JsonObject>())
            {
                var vGroupTitle = vGroup["title"]?.ToString() ?? string.Empty;
                if (vGroup["templates"] is not JsonArray vTemplates)
                {
                    continue;
                }

                foreach (var vTemplate in vTemplates.OfType<JsonObject>())
                {
                    var vName = vTemplate["name"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(vName))
                    {
                        vResult.Add((vGroupTitle, vName, vTemplate["title"]?.ToString() ?? vName));
                    }
                }
            }
        }

        return vResult;
    }

    /// <summary>Reads one template's workflow (<c>/templates/{name}.json</c>).</summary>
    /// <param name="aName">The template name.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The raw JSON.</returns>
    public Task<string> GetTemplateAsync(string aName, CancellationToken aCancellationToken)
        => GetStringAsync($"/templates/{Uri.EscapeDataString(aName)}.json", aCancellationToken);

    /// <summary>Lists the workflows saved in ComfyUI (<c>/api/userdata?dir=workflows</c>).</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The file names, e.g. <c>my-flow.json</c>.</returns>
    public async Task<IReadOnlyList<string>> ListSavedAsync(CancellationToken aCancellationToken)
    {
        var vRoot = JsonNode.Parse(await GetStringAsync("/api/userdata?dir=workflows", aCancellationToken).ConfigureAwait(false));
        return vRoot is JsonArray vFiles
            ? vFiles.Select(aFile => aFile?.ToString() ?? string.Empty).Where(aFile => aFile.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).ToList()
            : new List<string>();
    }

    /// <summary>Reads one saved workflow.</summary>
    /// <param name="aFileName">The file name.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The raw JSON.</returns>
    public Task<string> GetSavedAsync(string aFileName, CancellationToken aCancellationToken)
        => GetStringAsync($"/api/userdata/{Uri.EscapeDataString("workflows/" + aFileName)}", aCancellationToken);

    private static string MediaTypeFor(string aFileName) => Path.GetExtension(aFileName).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        _ => "image/png"
    };

    private static string Trim(string aText) => aText.Length > 400 ? aText[..400] + "..." : aText;
}
