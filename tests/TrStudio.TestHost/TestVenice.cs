using System.Net;
using System.Text;

namespace TrStudio.TestHost;

/// <summary>
/// TEST ONLY (REQ-UI-086 / REQ-UI-119): how long the stand-in Venice takes to make a picture or a
/// clip. Set through <c>POST /test/seed/venice-stand-in?seconds=N</c>; the wait is real, so a check
/// can prove a studio keeps waiting past the 2 s the studios used to give a job.
/// </summary>
public sealed class TestVeniceDelay
{
    private long objMilliseconds;

    /// <summary>The delay before the stand-in answers.</summary>
    public TimeSpan Delay
    {
        get => TimeSpan.FromMilliseconds(Interlocked.Read(ref objMilliseconds));
        set => Interlocked.Exchange(ref objMilliseconds, (long)value.TotalMilliseconds);
    }
}

/// <summary>TEST ONLY: every order the pretended Venice took, and what goes wrong after it: "lost" the answer of a picture, "fetch" the fetching of a clip.</summary>
internal static class TestVeniceOrders
{
    private static readonly System.Collections.Concurrent.ConcurrentQueue<object> objTaken = new();

    internal static volatile string How = string.Empty;

    internal static void Take(string aKind, string? aBody) => objTaken.Enqueue(new { kind = aKind, body = System.Text.Json.Nodes.JsonNode.Parse(aBody ?? "{}") });

    internal static void Map(WebApplication aApp)
    {
        aApp.MapGet("/test/venice", () => Results.Ok(objTaken.ToArray()));
        aApp.MapPost("/test/venice", (string? how, bool? keep) =>
        {
            How = how ?? string.Empty;
            if (keep != true)
            {
                objTaken.Clear();
            }

            return Results.Ok(new { how = How });
        });
    }
}

/// <summary>
/// TEST ONLY: answers every call the engine makes to Venice, so no check ever reaches the network or
/// spends money. A picture answers after <see cref="TestVeniceDelay"/>; a clip is queued at once and
/// reads "still processing" until the same delay has passed, then returns a small video body.
/// </summary>
public sealed class TestVeniceHandler : DelegatingHandler
{
    // A 1x1 red PNG.
    private const string cPngBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==";

    private readonly TestVeniceDelay objDelay;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> objQueued = new();

    /// <summary>Initialises the handler.</summary>
    /// <param name="aDelay">The shared delay setting.</param>
    public TestVeniceHandler(TestVeniceDelay aDelay)
    {
        objDelay = aDelay;
        InnerHandler = new HttpClientHandler();
    }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
    {
        // A check that runs its own stand-in Venice on this computer (tests/verify/p2-venice.spec.ts) types
        // a loopback address on Registry: that call goes through to it. Every other address is answered here,
        // so nothing reaches the real Venice or costs money.
        if (aRequest.RequestUri!.IsLoopback)
        {
            return await base.SendAsync(aRequest, aCancellationToken);
        }

        var vPath = aRequest.RequestUri!.AbsolutePath.TrimEnd('/');
        string? vBody = aRequest.Content is null ? null : await aRequest.Content.ReadAsStringAsync(aCancellationToken);

        if (vPath.EndsWith("/image/generate", StringComparison.OrdinalIgnoreCase))
        {
            TestVeniceOrders.Take("picture", vBody);
            await Task.Delay(objDelay.Delay, aCancellationToken);
            if (TestVeniceOrders.How == "lost")
            {
                throw new HttpRequestException("The connection ended before the answer came (test).");
            }

            return Json($"{{\"images\":[\"{cPngBase64}\"]}}");
        }

        if (vPath.EndsWith("/video/quote", StringComparison.OrdinalIgnoreCase))
        {
            return Json("{\"quote\":0.25}");
        }

        if (vPath.EndsWith("/video/queue", StringComparison.OrdinalIgnoreCase))
        {
            TestVeniceOrders.Take("clip", vBody);
            var vId = "stand-in-" + Guid.NewGuid().ToString("N");
            objQueued[vId] = DateTime.UtcNow;
            return Json($"{{\"queue_id\":\"{vId}\"}}");
        }

        if (vPath.EndsWith("/video/retrieve", StringComparison.OrdinalIgnoreCase))
        {
            if (TestVeniceOrders.How == "fetch")
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{\"error\":\"busy (test)\"}", Encoding.UTF8, "application/json") };
            }

            var vQueueId = System.Text.Json.JsonDocument.Parse(vBody ?? "{}").RootElement.TryGetProperty("queue_id", out var vValue) ? vValue.GetString() : null;
            var vStarted = vQueueId is not null && objQueued.TryGetValue(vQueueId, out var vWhen) ? vWhen : DateTime.UtcNow.AddHours(-1);
            var vElapsed = DateTime.UtcNow - vStarted;
            if (vElapsed < objDelay.Delay)
            {
                return Json($"{{\"status\":\"PROCESSING\",\"average_execution_time\":{objDelay.Delay.TotalMilliseconds:0},\"execution_duration\":{vElapsed.TotalMilliseconds:0}}}");
            }

            var vContent = new ByteArrayContent(Encoding.ASCII.GetBytes("stand-in mp4 body"));
            vContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("video/mp4");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = vContent };
        }

        if (vPath.EndsWith("/video/complete", StringComparison.OrdinalIgnoreCase))
        {
            return Json("{\"success\":true}");
        }

        if (vPath.EndsWith("/models", StringComparison.OrdinalIgnoreCase))
        {
            return Json("{\"data\":[]}");
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("{\"error\":\"the stand-in Venice has no such route\"}", Encoding.UTF8, "application/json")
        };
    }

    private static HttpResponseMessage Json(string aBody) =>
        new(HttpStatusCode.OK) { Content = new StringContent(aBody, Encoding.UTF8, "application/json") };
}
