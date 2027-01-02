using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TrStudio.Tests.Unit.Chat;

/// <summary>TEST ONLY: speaks LM Studio's two addresses on a private loopback port. It holds no model; it says what the test wrote.</summary>
internal sealed class FakeLmStudio : IAsyncDisposable
{
    private readonly CancellationTokenSource objStop = new();
    private readonly HttpListener objListener;
    private readonly Task objLoop;

    public FakeLmStudio(int? aPort = null)
    {
        // A port can be taken between picking it and listening, by a test that runs beside this one. Without a wish another port is picked;
        // a test that wants one port back (a service that stops and comes again) waits a moment for it.
        var vTry = 0;
        objListener = Cartoons.LocalListener.Start(() =>
        {
            if (aPort is not null && vTry++ > 0)
            {
                Thread.Sleep(100);
            }

            return Port = aPort ?? FreePort();
        }).Listener;
        objLoop = Task.Run(LoopAsync);
    }

    public int Port { get; private set; }

    public string Address => $"http://127.0.0.1:{Port}";

    /// <summary>The models it says it has.</summary>
    public JsonArray Models { get; set; } = [Model("lm-text", "gguf", "q4")];

    /// <summary>The delta objects of the next answers.</summary>
    public Func<JsonObject, IEnumerable<JsonObject>> Says { get; set; } = _ => [Text("Good "), Text("morning")];

    /// <summary>The model it says answered; null repeats the one asked for, an empty text names none.</summary>
    public string? AnswersAs { get; set; }

    /// <summary>Names the model only after its first piece.</summary>
    public bool NamesLate { get; set; }

    /// <summary>Closes the connection after this many pieces.</summary>
    public int? BreaksAfter { get; set; }

    /// <summary>Ends as a model does that has no room left.</summary>
    public bool RunsOutOfRoom { get; set; }

    /// <summary>Waits after the first piece until the caller goes away.</summary>
    public bool Hangs { get; set; }

    /// <summary>Answers with this status instead of a stream.</summary>
    public int? Status { get; set; }

    /// <summary>Every body that was sent to it for an answer.</summary>
    public ConcurrentQueue<JsonObject> Asked { get; } = new();

    /// <summary>Every path that was asked for.</summary>
    public ConcurrentQueue<string> Paths { get; } = new();

    public static JsonObject Model(string aKey, string aFormat, string aQuantization, bool aVision = false, bool aTools = false, string[]? aEfforts = null, int aContext = 8192)
    {
        var vCapabilities = new JsonObject { ["vision"] = aVision, ["trained_for_tool_use"] = aTools };
        if (aEfforts is not null)
        {
            vCapabilities["reasoning"] = new JsonObject { ["allowed_options"] = new JsonArray(aEfforts.Select(aOne => (JsonNode)aOne).ToArray()), ["default"] = aEfforts[0] };
        }

        return new JsonObject
        {
            ["type"] = "llm", ["key"] = aKey, ["display_name"] = "Test " + aKey, ["format"] = aFormat, ["quantization"] = new JsonObject { ["name"] = aQuantization },
            ["max_context_length"] = aContext, ["capabilities"] = vCapabilities,
            ["loaded_instances"] = new JsonArray(new JsonObject { ["id"] = aKey, ["config"] = new JsonObject { ["context_length"] = aContext } }),
        };
    }

    public static JsonObject Text(string aText) => new() { ["content"] = aText };

    public static JsonObject Tool(string aId, string aName, string aArguments) => new()
    {
        ["tool_calls"] = new JsonArray(new JsonObject { ["index"] = 0, ["id"] = aId, ["function"] = new JsonObject { ["name"] = aName, ["arguments"] = aArguments } }),
    };

    public static int FreePort()
    {
        using var vProbe = new TcpListener(IPAddress.Loopback, 0);
        vProbe.Start();
        return ((IPEndPoint)vProbe.LocalEndpoint).Port;
    }

    public async ValueTask DisposeAsync()
    {
        await objStop.CancelAsync();
        objListener.Close();
        await objLoop;
    }

    private async Task LoopAsync()
    {
        while (!objStop.IsCancellationRequested)
        {
            HttpListenerContext vContext;
            try
            {
                vContext = await objListener.GetContextAsync();
            }
            catch (Exception)
            {
                return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await AnswerAsync(vContext);
                }
                catch (Exception)
                {
                    vContext.Response.Abort();
                }
            });
        }
    }

    private async Task AnswerAsync(HttpListenerContext aContext)
    {
        var vPath = aContext.Request.Url!.AbsolutePath;
        Paths.Enqueue(vPath);
        if (vPath == "/api/v1/models")
        {
            await JsonAsync(aContext, 200, new JsonObject { ["models"] = Models.DeepClone() });
            return;
        }

        if (vPath != "/v1/chat/completions")
        {
            await JsonAsync(aContext, 404, new JsonObject());
            return;
        }

        var vBody = (await JsonSerializer.DeserializeAsync<JsonObject>(aContext.Request.InputStream))!;
        Asked.Enqueue(vBody);
        if (Status is { } vStatus)
        {
            await JsonAsync(aContext, vStatus, new JsonObject { ["error"] = new JsonObject { ["message"] = "The model could not be loaded: test." } });
            return;
        }

        aContext.Response.ContentType = "text/event-stream";
        aContext.Response.SendChunked = true;
        var vCount = 0;
        var vHasTool = false;
        foreach (var vDelta in Says(vBody))
        {
            vHasTool |= vDelta.ContainsKey("tool_calls");
            var vPiece = new JsonObject { ["choices"] = new JsonArray(new JsonObject { ["index"] = 0, ["delta"] = vDelta.DeepClone() }) };
            if ((AnswersAs ?? vBody["model"]!.ToString()) is { Length: > 0 } vName && !(NamesLate && vCount == 0))
            {
                vPiece["model"] = vName;
            }

            await LineAsync(aContext, vPiece);
            vCount++;
            if (BreaksAfter == vCount)
            {
                aContext.Response.Abort();
                return;
            }

            if (Hangs)
            {
                while (true)
                {
                    await Task.Delay(20, objStop.Token);
                    await aContext.Response.OutputStream.WriteAsync(": wait\n\n"u8.ToArray());
                    await aContext.Response.OutputStream.FlushAsync();
                }
            }
        }

        await LineAsync(aContext, new JsonObject
        {
            ["choices"] = new JsonArray(new JsonObject { ["index"] = 0, ["delta"] = new JsonObject(), ["finish_reason"] = RunsOutOfRoom ? "length" : vHasTool ? "tool_calls" : "stop" }),
            ["usage"] = new JsonObject { ["prompt_tokens"] = 11, ["completion_tokens"] = 3 },
        });
        await aContext.Response.OutputStream.WriteAsync("data: [DONE]\n\n"u8.ToArray());
        aContext.Response.Close();
    }

    private static async Task LineAsync(HttpListenerContext aContext, JsonObject aLine)
    {
        await aContext.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes($"data: {aLine.ToJsonString()}\n\n"));
        await aContext.Response.OutputStream.FlushAsync();
    }

    private static async Task JsonAsync(HttpListenerContext aContext, int aStatus, JsonObject aBody)
    {
        aContext.Response.StatusCode = aStatus;
        aContext.Response.ContentType = "application/json";
        await aContext.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(aBody.ToJsonString()));
        aContext.Response.Close();
    }
}
