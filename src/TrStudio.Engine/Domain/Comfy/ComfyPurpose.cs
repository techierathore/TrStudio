using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>What a ComfyUI model is for, as the Operator says it when saving.</summary>
public static class ComfyPurpose
{
    /// <summary>A character picture (text to image).</summary>
    public const string CharacterPicture = "character-picture";

    /// <summary>A picture that keeps the face (image edit with a reference picture).</summary>
    public const string KeepFacePicture = "keep-face-picture";

    /// <summary>Local video (image to video).</summary>
    public const string LocalVideo = "local-video";

    /// <summary>The job param that carries the start picture's asset id (image to video).</summary>
    public const string StartPictureKey = "sourceAssetId";

    /// <summary>The job param that carries the reference picture's asset id (keep the face).</summary>
    public const string ReferencePictureKey = "referenceAssetId";

    /// <summary>The task the registry row gets for a purpose, or null for a free-form workflow.</summary>
    /// <param name="aPurpose">The purpose.</param>
    /// <returns>The task.</returns>
    public static GenerationTaskType? TaskFor(string? aPurpose) => aPurpose switch
    {
        CharacterPicture => GenerationTaskType.TextToImage,
        KeepFacePicture => GenerationTaskType.ImageToImage,
        LocalVideo => GenerationTaskType.ImageToVideo,
        _ => null
    };

    /// <summary>Whether a bypassed picture loader should be switched on for this purpose.</summary>
    /// <param name="aPurpose">The purpose.</param>
    /// <returns>True for the two that take a picture in.</returns>
    public static bool NeedsPictureIn(string? aPurpose) => aPurpose is KeepFacePicture or LocalVideo;

    private static readonly string[] LengthInputs = { "length", "frames", "num_frames", "video_frames" };

    /// <summary>
    /// Suggests the controls TrStudio fills for a purpose: <c>prompt</c>, <c>seed</c>, <c>width</c>, <c>height</c>, <c>length</c>
    /// (frames) and the picture that goes in (<c>sourceAssetId</c> for a video's start picture, <c>referenceAssetId</c> for a
    /// reference picture). A box on the page that feeds a node (a Primitive node) is mapped in place of the node's own input.
    /// </summary>
    /// <param name="aApiJson">The API-format graph.</param>
    /// <param name="aPurpose">The purpose.</param>
    /// <returns>The mappings; only the controls the graph has.</returns>
    public static List<ComfyParamMapping> Suggest(string aApiJson, string? aPurpose)
    {
        var vResult = new List<ComfyParamMapping>();
        JsonObject? vGraph;
        try
        {
            vGraph = JsonNode.Parse(aApiJson) as JsonObject;
            if (vGraph?["prompt"] is JsonObject vInner)
            {
                vGraph = vInner;
            }
        }
        catch (JsonException)
        {
            return vResult;
        }

        if (vGraph is null || aPurpose is null)
        {
            return vResult;
        }

        void Add(string aKey, string aType, string? aNodeInput, bool aRequired, string aLabel)
        {
            if (aNodeInput is null || vResult.Any(aMapping => aMapping.Key == aKey))
            {
                return;
            }

            var vParts = aNodeInput.Split('.', 2);
            var vDefault = vGraph[vParts[0]]?["inputs"]?[vParts[1]];
            vResult.Add(new ComfyParamMapping
            {
                ParamKey = aNodeInput,
                Key = aKey,
                Type = aType,
                Required = aRequired,
                DefaultValue = aType == "image" ? null : Scalar(vDefault),
                Label = aLabel
            });
        }

        Add("prompt", "text", FindPrompt(vGraph), true, "Prompt");
        Add("seed", "int", FindSeed(vGraph), false, "Seed");
        Add("width", "int", FindSize(vGraph, "width"), false, "Width");
        Add("height", "int", FindSize(vGraph, "height"), false, "Height");
        if (aPurpose == LocalVideo)
        {
            Add("length", "int", FindLength(vGraph), false, "Length (frames)");
        }

        var vPicture = vGraph.FirstOrDefault(aNode => aNode.Value?["class_type"]?.ToString() == "LoadImage");
        if (vPicture.Key is not null && NeedsPictureIn(aPurpose))
        {
            Add(aPurpose == LocalVideo ? StartPictureKey : ReferencePictureKey, "image", $"{vPicture.Key}.image", true, aPurpose == LocalVideo ? "Start picture" : "Reference picture");
        }

        return vResult;
    }

    private static string? Scalar(JsonNode? aValue)
        => aValue is JsonValue vValue ? (vValue.TryGetValue<string>(out var vText) ? vText : vValue.ToJsonString().Trim('"')) : null;

    private static bool IsPrimitive(JsonNode? aNode) => aNode?["class_type"]?.ToString().StartsWith("Primitive", StringComparison.Ordinal) == true;

    /// <summary>The input to fill for a node's value: its own when typed in, or the page box ("Primitive") that feeds it.</summary>
    private static string? Own(JsonObject aGraph, string aNodeId, string aInput)
    {
        var vValue = aGraph[aNodeId]?["inputs"]?[aInput];
        if (vValue is JsonArray vLink && vLink.Count == 2 && aGraph[vLink[0]!.ToString()] is { } vSource && IsPrimitive(vSource))
        {
            return $"{vLink[0]}.value";
        }

        return vValue is JsonValue ? $"{aNodeId}.{aInput}" : null;
    }

    private static string? FindPrompt(JsonObject aGraph)
    {
        // Follow the sampler's or guider's positive wire back to a text encoder, then its text back to a typed value.
        var vSampler = aGraph.FirstOrDefault(aNode => aNode.Value?["inputs"]?["positive"] is JsonArray);
        var vFrom = vSampler.Key is null ? null : ((JsonArray)vSampler.Value!["inputs"]!["positive"]!)[0]!.ToString();
        for (var vDepth = 0; vFrom is not null && vDepth < 8; vDepth++)
        {
            var vNode = aGraph[vFrom];
            if (vNode?["class_type"]?.ToString() == "CLIPTextEncode" || vNode?["inputs"]?["text"] is not null)
            {
                return FollowText(aGraph, vFrom, 0);
            }

            var vNext = (vNode?["inputs"] as JsonObject)?.FirstOrDefault(aInput => aInput.Value is JsonArray && aInput.Key is "conditioning" or "positive").Value as JsonArray;
            vFrom = vNext?[0]?.ToString();
        }

        var vEncoder = aGraph.FirstOrDefault(aNode => aNode.Value?["class_type"]?.ToString() == "CLIPTextEncode" && !string.IsNullOrWhiteSpace(Scalar(aNode.Value["inputs"]?["text"])));
        return vEncoder.Key is null ? null : FollowText(aGraph, vEncoder.Key, 0);
    }

    private static string? FollowText(JsonObject aGraph, string aNodeId, int aDepth)
    {
        var vText = aGraph[aNodeId]?["inputs"]?["text"];
        if (vText is JsonValue)
        {
            return $"{aNodeId}.text";
        }

        if (vText is not JsonArray vLink)
        {
            return null;
        }

        // Breadth-first through whatever feeds the text until a typed string box is found.
        var vQueue = new Queue<(string Id, int Depth)>();
        vQueue.Enqueue((vLink[0]!.ToString(), 0));
        var vSeen = new HashSet<string>();
        while (vQueue.Count > 0)
        {
            var (vId, vDepth) = vQueue.Dequeue();
            if (!vSeen.Add(vId) || vDepth > 6 || aGraph[vId] is not JsonObject vNode)
            {
                continue;
            }

            var vClass = vNode["class_type"]?.ToString() ?? string.Empty;
            if (vClass.StartsWith("Primitive", StringComparison.Ordinal) && vClass.Contains("String", StringComparison.Ordinal))
            {
                return $"{vId}.value";
            }

            foreach (var vInput in (vNode["inputs"] as JsonObject) ?? new JsonObject())
            {
                if (vInput.Value is JsonArray vNext && vNext.Count == 2)
                {
                    vQueue.Enqueue((vNext[0]!.ToString(), vDepth + 1));
                }
            }
        }

        return null;
    }

    private static string? FindSeed(JsonObject aGraph)
    {
        foreach (var vName in new[] { "noise_seed", "seed" })
        {
            foreach (var vNode in aGraph)
            {
                if (vNode.Value?["inputs"]?[vName] is JsonValue)
                {
                    return $"{vNode.Key}.{vName}";
                }
            }
        }

        return null;
    }

    private static string? FindSize(JsonObject aGraph, string aInput)
    {
        // The empty picture or video the run starts from decides the size; a box on the page that feeds it is mapped instead.
        foreach (var vNode in aGraph)
        {
            var vClass = vNode.Value?["class_type"]?.ToString() ?? string.Empty;
            if ((vClass.StartsWith("Empty", StringComparison.Ordinal) || vClass.Contains("Latent", StringComparison.Ordinal)) && vNode.Value?["inputs"]?[aInput] is not null)
            {
                var vMapped = Own(aGraph, vNode.Key, aInput);
                if (vMapped is not null)
                {
                    return vMapped;
                }
            }
        }

        return null;
    }

    private static string? FindLength(JsonObject aGraph)
    {
        foreach (var vName in LengthInputs)
        {
            foreach (var vNode in aGraph)
            {
                var vClass = vNode.Value?["class_type"]?.ToString() ?? string.Empty;
                if ((vClass.Contains("Latent", StringComparison.Ordinal) || vClass.Contains("Video", StringComparison.Ordinal)) && vNode.Value?["inputs"]?[vName] is not null)
                {
                    var vMapped = Own(aGraph, vNode.Key, vName);
                    if (vMapped is not null)
                    {
                        return vMapped;
                    }
                }
            }
        }

        return null;
    }
}
