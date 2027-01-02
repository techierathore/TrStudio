using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TrStudio.TestHost;

/// <summary>
/// TEST ONLY: speaks LM Studio's two addresses on this host's own loopback port. It holds no model: a check says what it answers in Chat and what it
/// writes when it is asked for scenes, and reads back word for word what it was sent.
/// </summary>
internal static class TestTextModel
{
    private const string Path = "/test/lm-studio";
    private const string FarPath = "/test/far-text/v1";
    private static readonly ConcurrentQueue<JsonObject> objAsked = new();
    private static readonly ConcurrentQueue<JsonObject> objFar = new();
    private static volatile Says objSays = new();

    /// <summary>What the next answers are.</summary>
    /// <param name="Answer">The answer in Chat.</param>
    /// <param name="Scenes">What it writes when it is asked for scenes.</param>
    /// <param name="How">Empty for a whole answer; "error", "cut" (no room left) or "hang" for the scenes only.</param>
    /// <param name="Context">How many tokens it has room for.</param>
    /// <param name="Vision">Whether it takes pictures.</param>
    internal sealed record Says(string Answer = "", string Scenes = "", string How = "", int Context = 32768, bool Vision = true);

    /// <summary>Its address, or a closed port when this host has no loopback address.</summary>
    internal static string Address(string? aUrls) =>
        Uri.TryCreate(aUrls?.Split(';').FirstOrDefault(), UriKind.Absolute, out var vUri) && vUri.IsLoopback ? $"http://127.0.0.1:{vUri.Port}{Path}" : "http://127.0.0.1:9";

    internal static void Map(WebApplication aApp)
    {
        aApp.MapPost("/test/text-model", (Says aSays) =>
        {
            objSays = aSays;
            objAsked.Clear();
            objFar.Clear();
            return Results.Ok();
        });
        aApp.MapGet("/test/far-text", () => Results.Ok(objFar.ToArray()));
        aApp.MapPost(FarPath + "/chat/completions", FarAnswerAsync);
        aApp.MapGet("/test/text-model", () => Results.Ok(objAsked.ToArray()));
        aApp.MapGet(Path + "/api/v1/models", () => Results.Ok(new
        {
            models = new[]
            {
                new
                {
                    type = "llm", key = "test-words", display_name = "Test Words", format = "gguf", quantization = new { name = "q4" }, max_context_length = objSays.Context,
                    capabilities = new { vision = objSays.Vision, trained_for_tool_use = false },
                    loaded_instances = new[] { new { id = "test-words", config = new { context_length = objSays.Context } } },
                },
            },
        }));
        aApp.MapPost(Path + "/v1/chat/completions", AnswerAsync);
    }

    /// <summary>
    /// The address of a pretended text provider on the internet. The name does not exist (.invalid); <see cref="FarWay"/> leads it to this host's own port,
    /// so the app sends what it would send to a real one, and nothing leaves the computer.
    /// </summary>
    internal const string FarAddress = "http://far.test.invalid" + FarPath;

    /// <summary>The way out of this host: the pretended provider's name ends here, every other address goes as before.</summary>
    internal sealed class FarWay(string? aUrls, System.Net.IWebProxy aBefore) : System.Net.IWebProxy
    {
        private readonly Uri? objHere = Uri.TryCreate(aUrls?.Split(';').FirstOrDefault(), UriKind.Absolute, out var vUri) ? new Uri($"http://127.0.0.1:{vUri.Port}/") : null;

        public System.Net.ICredentials? Credentials { get; set; }

        public Uri? GetProxy(Uri aDestination) => aDestination.Host == "far.test.invalid" ? objHere : aBefore.GetProxy(aDestination);

        public bool IsBypassed(Uri aHost) => aHost.Host != "far.test.invalid" && aBefore.IsBypassed(aHost);
    }

    private static bool IsForScenes(JsonObject aBody) => aBody["messages"]!.AsArray().Any(aOne => aOne!["content"]!.ToString().StartsWith("You turn a story into the scenes", StringComparison.Ordinal));

    /// <summary>The pretended provider's answer in one piece, as the connected text service asks for it.</summary>
    private static async Task<IResult> FarAnswerAsync(JsonObject aBody)
    {
        objFar.Enqueue(aBody);
        var vSays = objSays;
        await Task.Yield();
        return vSays.How == "error"
            ? Results.Json(new { error = new { message = "The pretended provider is busy." } }, statusCode: 500)
            : Results.Ok(new { id = "far", model = "far-words", choices = new[] { new { index = 0, finish_reason = "stop", message = new { role = "assistant", content = IsForScenes(aBody) ? vSays.Scenes : vSays.Answer } } }, usage = new { prompt_tokens = 5, completion_tokens = 5, total_tokens = 10 } });
    }

    private static async Task AnswerAsync(JsonObject aBody, HttpContext aContext)
    {
        var vSays = objSays;
        objAsked.Enqueue(aBody);
        var vForScenes = aBody["messages"]![0]!["content"]!.ToString().StartsWith("You turn a story into the scenes", StringComparison.Ordinal);
        var vHow = vForScenes ? vSays.How : string.Empty;
        if (vHow == "error")
        {
            aContext.Response.StatusCode = 500;
            await aContext.Response.WriteAsJsonAsync(new { error = new { message = "The model could not be loaded: test." } });
            return;
        }

        aContext.Response.ContentType = "text/event-stream";
        var vText = vForScenes ? vSays.Scenes : vSays.Answer;
        for (var vAt = 0; vAt < vText.Length; vAt += 400)
        {
            await LineAsync(aContext, new { model = "test-words", choices = new[] { new { index = 0, delta = new { content = vText[vAt..Math.Min(vAt + 400, vText.Length)] } } } });
            if (vHow == "hang")
            {
                await Task.Delay(Timeout.Infinite, aContext.RequestAborted).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                return;
            }
        }

        await LineAsync(aContext, new { model = "test-words", choices = new[] { new { index = 0, delta = new { }, finish_reason = vHow == "cut" ? "length" : "stop" } } });
        await aContext.Response.WriteAsync("data: [DONE]\n\n");
    }

    private static async Task LineAsync(HttpContext aContext, object aLine)
    {
        await aContext.Response.WriteAsync($"data: {JsonSerializer.Serialize(aLine)}\n\n");
        await aContext.Response.Body.FlushAsync();
    }
}
