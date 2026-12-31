using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TrStudio.Engine.Domain.Comfy;

namespace TrStudio.Engine.Infrastructure.ComfyServers;

/// <summary>A call to the TrStudio helper did not give an answer; the message says why in plain words.</summary>
public sealed class HelperException : Exception
{
    /// <summary>Initialises the exception.</summary>
    /// <param name="aMessage">The plain message.</param>
    /// <param name="aInner">The cause, or null.</param>
    public HelperException(string aMessage, Exception? aInner = null) : base(aMessage, aInner)
    {
    }
}

/// <summary>What the helper's <c>/health</c> said.</summary>
/// <param name="Reached">True when the helper answered with the right key.</param>
/// <param name="Message">A plain sentence.</param>
/// <param name="Root">The helper's JSON answer, or null.</param>
public sealed record HelperHealth(bool Reached, string Message, JsonNode? Root)
{
    /// <summary>The machine's chip, or empty.</summary>
    public string Chip => (string?)Root?["machine"]?["chip"] ?? string.Empty;

    /// <summary>The machine's memory in GB, or null.</summary>
    public double? MemoryGb => (double?)Root?["machine"]?["memoryGb"];

    /// <summary>Free disk in GB where models go, or null.</summary>
    public double? FreeDiskGb => (double?)Root?["machine"]?["freeDiskGb"];

    /// <summary>The ComfyUI models folder as the helper knows it, or empty.</summary>
    public string ComfyModels => (string?)Root?["comfyModels"] ?? string.Empty;
}

/// <summary>
/// Calls the TrStudio helper (<c>tools/trstudio-worker</c>, ADR-055) exactly as its README says: header <c>X-TrStudio-Key</c> on every
/// call; <c>/health</c>, <c>/voice/speak</c>, <c>/speech/check</c>, <c>/models/downloads</c>, <c>/models/{folder}</c>.
/// </summary>
public sealed class HelperClient
{
    /// <summary>Name of the HTTP client.</summary>
    public const string HttpClientName = "TrStudioHelper";

    /// <summary>The header that carries the key.</summary>
    public const string KeyHeader = "X-TrStudio-Key";

    /// <summary>How long a quick call (health, a status read) waits.</summary>
    public static readonly TimeSpan QuickTimeout = TimeSpan.FromSeconds(8);

    private readonly IHttpClientFactory objFactory;

    /// <summary>Initialises the client.</summary>
    /// <param name="aFactory">Factory of HTTP clients.</param>
    public HelperClient(IHttpClientFactory aFactory) => objFactory = aFactory;

    /// <summary>The plain message for a server that has no helper (REQ-FN-166).</summary>
    /// <param name="aServerName">The server's name.</param>
    /// <param name="aFolder">The models folder wanted.</param>
    /// <returns>The sentence.</returns>
    public static string NoHelperMessage(string aServerName, string aFolder)
        => $"{aServerName} has no TrStudio helper; nothing was downloaded. Install the helper (Usage guide) or put the file yourself into <models folder>/{aFolder}.";

    /// <summary>Asks the helper how it is (<c>GET /health</c>). Never throws.</summary>
    /// <param name="aServer">The server.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The health.</returns>
    public async Task<HelperHealth> HealthAsync(ComfyServerContext aServer, CancellationToken aCancellationToken = default)
    {
        if (!aServer.HasHelper)
        {
            return new HelperHealth(false, $"{aServer.Name} has no TrStudio helper.", null);
        }

        try
        {
            using var vResponse = await SendAsync(aServer, HttpMethod.Get, "/health", null, QuickTimeout, aCancellationToken).ConfigureAwait(false);
            if (vResponse.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return new HelperHealth(false, vResponse.StatusCode == HttpStatusCode.Unauthorized
                    ? "The helper refused the key. Check the key in the helper's settings file."
                    : "The helper refused this Mac's network. Add it to the helper's allowed networks.", null);
            }

            vResponse.EnsureSuccessStatusCode();
            var vRoot = JsonNode.Parse(await vResponse.Content.ReadAsStringAsync(aCancellationToken).ConfigureAwait(false));
            return new HelperHealth(true, "Helper answers", vRoot);
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or JsonException or HelperException)
        {
            if (aCancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return new HelperHealth(false, $"The helper did not answer at {aServer.HelperAddress}.", null);
        }
    }

    /// <summary>Sends a call to the helper with the key.</summary>
    /// <param name="aServer">The server.</param>
    /// <param name="aMethod">The method.</param>
    /// <param name="aPath">The path, e.g. <c>/health</c>.</param>
    /// <param name="aJson">The JSON body, or null.</param>
    /// <param name="aTimeout">How long to wait.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The response (the caller disposes it).</returns>
    public async Task<HttpResponseMessage> SendAsync(ComfyServerContext aServer, HttpMethod aMethod, string aPath, string? aJson, TimeSpan aTimeout, CancellationToken aCancellationToken)
    {
        if (!aServer.HasHelper)
        {
            throw new HelperException($"{aServer.Name} has no TrStudio helper.");
        }

        using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
        vLimit.CancelAfter(aTimeout);
        using var vRequest = new HttpRequestMessage(aMethod, aServer.HelperAddress.TrimEnd('/') + aPath);
        vRequest.Headers.TryAddWithoutValidation(KeyHeader, aServer.HelperKey);
        if (aJson is not null)
        {
            // A sized body: the helper (Python's http.server) reads Content-Length.
            vRequest.Content = new StringContent(aJson, Encoding.UTF8, "application/json");
        }

        var vHttp = objFactory.CreateClient(HttpClientName);
        try
        {
            return await vHttp.SendAsync(vRequest, HttpCompletionOption.ResponseHeadersRead, vLimit.Token).ConfigureAwait(false);
        }
        catch (TaskCanceledException) when (!aCancellationToken.IsCancellationRequested)
        {
            throw new HelperException($"The helper at {aServer.HelperAddress} did not answer in time.");
        }
        catch (HttpRequestException vException)
        {
            throw new HelperException($"The helper at {aServer.HelperAddress} did not answer.", vException);
        }
    }

    /// <summary>Sends a call and reads its JSON answer; a refusal or error becomes a <see cref="HelperException"/> with the helper's own words.</summary>
    /// <param name="aServer">The server.</param>
    /// <param name="aMethod">The method.</param>
    /// <param name="aPath">The path.</param>
    /// <param name="aBody">The body object (serialised as JSON), or null.</param>
    /// <param name="aTimeout">How long to wait.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The answer.</returns>
    public async Task<JsonNode> JsonAsync(ComfyServerContext aServer, HttpMethod aMethod, string aPath, object? aBody, TimeSpan aTimeout, CancellationToken aCancellationToken)
    {
        using var vResponse = await SendAsync(aServer, aMethod, aPath, aBody is null ? null : JsonSerializer.Serialize(aBody), aTimeout, aCancellationToken).ConfigureAwait(false);
        var vText = await vResponse.Content.ReadAsStringAsync(aCancellationToken).ConfigureAwait(false);
        JsonNode? vNode = null;
        try
        {
            vNode = string.IsNullOrWhiteSpace(vText) ? null : JsonNode.Parse(vText);
        }
        catch (JsonException)
        {
            // Not JSON: the text is used as the message below.
        }

        if (!vResponse.IsSuccessStatusCode)
        {
            var vWords = (string?)vNode?["error"] ?? (vText.Length <= 200 ? vText : vText[..200]);
            throw new HelperException(vResponse.StatusCode switch
            {
                HttpStatusCode.Unauthorized => "The helper refused the key. Check the key in the helper's settings file.",
                HttpStatusCode.Forbidden => "The helper refused this Mac's network. Add it to the helper's allowed networks.",
                _ => $"The helper said: {vWords}"
            });
        }

        return vNode ?? new JsonObject();
    }

    /// <summary>Reads the files of one ComfyUI models folder from the helper (<c>GET /models/{folder}</c>).</summary>
    /// <param name="aServer">The server.</param>
    /// <param name="aFolder">The folder.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The file names.</returns>
    public async Task<IReadOnlyList<string>> FolderFilesAsync(ComfyServerContext aServer, string aFolder, CancellationToken aCancellationToken)
    {
        var vAnswer = await JsonAsync(aServer, HttpMethod.Get, "/models/" + Uri.EscapeDataString(aFolder), null, QuickTimeout, aCancellationToken).ConfigureAwait(false);
        return (vAnswer["files"] as JsonArray)?.Select(aNode => aNode?.GetValue<string>() ?? string.Empty).Where(aName => aName.Length > 0).ToList()
            ?? new List<string>();
    }
}
