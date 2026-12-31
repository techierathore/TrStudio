using System.Text.Json.Nodes;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.ComfyLocal;

/// <summary>The recorded ComfyUI files the local-ComfyUI tests read: ComfyUI's own templates, the owner's saved workflow and a saved <c>/object_info</c> subset.</summary>
internal static class ComfyFixtures
{
    private static string PathOf(string aName) => Path.Combine(RepoPaths.Root, "tests", "unit", "TrStudio.Tests.Unit", "ComfyLocal", "Fixtures", aName);

    public static string Text(string aName) => File.ReadAllText(PathOf(aName));

    public static ComfyNodeCatalog Catalog() => ComfyNodeCatalog.Parse(Text("object_info_subset.json"));

    public static JsonObject Json(string aName) => JsonNode.Parse(Text(aName))!.AsObject();

    /// <summary>A structure-only signature of every node that ends in a save step: class, scalar settings that matter, and what feeds each input.</summary>
    public static List<string> Signatures(JsonObject aGraph, params string[] aIgnoredInputs)
    {
        var vIgnored = new HashSet<string>(aIgnoredInputs.Concat(new[] { "text", "prompt", "seed", "noise_seed", "image", "filename_prefix", "clip_name", "format", "codec", "format.codec", "control_after_generate", "value" }));
        string Sign(string aId)
        {
            var vNode = aGraph[aId]!.AsObject();
            var vClass = vNode["class_type"]!.ToString();
            var vParts = new List<string>();
            foreach (var vInput in vNode["inputs"]!.AsObject().OrderBy(aPair => aPair.Key, StringComparer.Ordinal))
            {
                if (vIgnored.Contains(vInput.Key))
                {
                    continue;
                }

                vParts.Add(vInput.Key + "=" + (vInput.Value is JsonArray vLink ? Source(vLink) : Scalar(vInput.Value)));
            }

            return vClass + "(" + string.Join(",", vParts) + ")";
        }

        string Source(JsonArray aLink)
        {
            var vSourceId = aLink[0]!.ToString();
            var vSource = aGraph[vSourceId]!.AsObject();
            if (vSource["class_type"]!.ToString().StartsWith("Primitive", StringComparison.Ordinal))
            {
                return Scalar(vSource["inputs"]!["value"]);
            }

            return Sign(vSourceId) + "#" + aLink[1];
        }

        return aGraph.Where(aPair => aPair.Value!["class_type"]!.ToString().StartsWith("Save", StringComparison.Ordinal))
            .Select(aPair => Sign(aPair.Key))
            .OrderBy(aText => aText, StringComparer.Ordinal)
            .ToList();
    }

    private static string Scalar(JsonNode? aValue)
    {
        if (aValue is JsonValue vValue && vValue.TryGetValue<double>(out var vNumber))
        {
            return vNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return aValue?.ToJsonString() ?? "null";
    }
}
