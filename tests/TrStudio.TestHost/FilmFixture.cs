using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace TrStudio.TestHost;

/// <summary>Test-only loopback stand-in. No model server, registry settings or private inputs.</summary>
internal static class FilmFixture
{
    internal static string Address(string? aUrls)
    {
        var vUrl = aUrls?.Split(';').FirstOrDefault();
        return Uri.TryCreate(vUrl, UriKind.Absolute, out var vUri) && vUri.IsLoopback
            ? $"{vUri.Scheme}://127.0.0.1:{vUri.Port}/test/film-fixture" : "http://127.0.0.1:9/";
    }

    internal static void Map(WebApplication aApp)
    {
        var vGroup = aApp.MapGroup("/test/film-fixture");
        var vPictures = new ConcurrentDictionary<string, byte[]>();
        var vUploads = new ConcurrentDictionary<string, bool>();
        var vTurn = 0;
        vGroup.MapPost("/v1/chat/completions", (JsonObject aBody) =>
        {
            var vStory = JsonNode.Parse(aBody["messages"]![1]!["content"]!.ToString())!;
            if (vStory["shots"] is JsonArray vMoments)
            {
                // The first and last picture of every shot: the story's own staging and action come back, so a check can look for them.
                var vStills = vMoments.Select(aShot => (Shot: aShot!, Silent: !aShot!["speaks"]!.GetValue<bool>())).Select(aItem => new
                {
                    opening = $"Medium shot, {aItem.Shot["lens"]}. {aItem.Shot["staging"]} {aItem.Shot["action"]}",
                    closing = aItem.Silent ? "Now the head is turned to the window." : "",
                    settling = aItem.Silent ? "Now the eyes look back." : "", motion = "The head turns slowly."
                });
                return Results.Ok(new { choices = new[] { new { message = new { content = JsonSerializer.Serialize(new { moments = vStills }) } } } });
            }

            // The supplied look and place come back in the sheets, as the real writer is told to keep them.
            var vLooks = vStory["characters"]!.AsArray().ToDictionary(aItem => aItem!["sheet"]!.ToString(), aItem => aItem!["appearance"]?.ToString());
            vLooks["location_shop"] = vStory["scenes"]![0]!["place"]?.ToString().TrimEnd('.');
            var vPeople = vStory["characters"]!.AsArray().Select(aItem => aItem!["sheet"]!.ToString()).ToArray();
            var vNames = vPeople.Concat(new[] { "location_shop", "prop_clock" }).ToArray();
            var vSheets = vNames.Select(aName => new
            {
                name = aName, description = vLooks.GetValueOrDefault(aName) is { Length: > 0 } vLook ? vLook : aName.Split('_')[1] + " in morning light", details = aName.StartsWith("location") ? "clock;bench" : ""
            }).ToArray();
            var vSequence = new
            {
                names = vNames, layout = "Bench at left, window at right.", continuity = "Right hand on clock throughout.",
                performance = "Listens.", wardrobe = "Blue apron.", rules = "No duplicates.",
                shots = vStory["scenes"]!.AsArray().Select((aScene, aIndex) => new
                {
                    seconds = 4, lens = aIndex == 0 ? "24 mm" : "50 mm", move = "Dolly out", angle = "Eye level", action = "Looks up.", speech = ""
                }),
                sound = "Ticking.", risk = "Clock drifts.", fix = "Keep the clock on the bench."
            };
            var vRedo = aBody["response_format"]?["json_schema"]?["schema"]?["properties"]?["shots"] is not null;
            var vText = vRedo ? JsonSerializer.Serialize(vSequence with { sound = "Quiet ticking." }) : JsonSerializer.Serialize(new
            {
                camera = aBody["response_format"]!["json_schema"]!["schema"]!["properties"]!["camera"]!["enum"]![0]!.ToString(),
                characters = vSheets.Take(vPeople.Length), locations = new[] { vSheets[^2] },
                props = new[] { new { handling = "sets a clock", vSheets[^1].name, vSheets[^1].description } },
                sequences = new[] { vSequence }
            });
            return Results.Ok(new { choices = new[] { new { message = new { content = vText } } } });
        });
        vGroup.MapGet("/queue", () => Results.Ok(new { queue_running = Array.Empty<int>(), queue_pending = Array.Empty<int>() }));
        vGroup.MapPost("/upload/image", async (HttpRequest aRequest) =>
        {
            var vFile = (await aRequest.ReadFormAsync()).Files.Single();
            vUploads[vFile.FileName] = vFile.Length > 0;
            return Results.Ok(new { name = vFile.FileName });
        });
        vGroup.MapPost("/prompt", (JsonObject aBody) =>
        {
            var vGraph = aBody["prompt"]!;
            if (vGraph["76"] is { } vLoad && !vUploads.GetValueOrDefault(vLoad["inputs"]!["image"]!.ToString()))
                return Results.BadRequest();
            var vId = Guid.NewGuid().ToString("N");
            var vNumber = Interlocked.Increment(ref vTurn);
            using var vImage = new Image<Rgb24>(64, 80, new Rgb24((byte)(vNumber * 29), (byte)(vNumber * 57), 130));
            using var vBuffer = new MemoryStream();
            vImage.SaveAsPng(vBuffer);
            vPictures[vId] = vBuffer.ToArray();
            return Results.Ok(new { prompt_id = vId });
        });
        vGroup.MapGet("/history/{id}", (string id) => Results.Ok(new Dictionary<string, object>
        {
            [id] = new { status = new { status_str = "success" }, outputs = new { result = new
                { images = new[] { new { filename = id, subfolder = "", type = "temp" } } } } }
        }));
        vGroup.MapGet("/view", (string filename) => vPictures.TryRemove(filename, out var vBytes)
            ? Results.File(vBytes, "image/png") : Results.NotFound());
    }
}
