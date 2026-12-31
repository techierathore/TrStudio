using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using TrStudio.Models.Entities;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>
/// Puts a job's params into a model's workflow graph through the mapping the model was saved with: each param spec names the
/// workflow input it fills (<see cref="ModelParamSpec.NodeInput"/>), a job names its values by the spec's key. The two
/// picture params (<c>sourceAssetId</c>: the start picture of a video; <c>referenceAssetId</c>: the picture whose face is kept)
/// carry TrStudio asset ids; the engine uploads each picture to ComfyUI first and the file name ComfyUI gives goes into the
/// LoadImage input.
/// </summary>
public static class ComfyParamApplier
{
    private static readonly Dictionary<string, string[]> PictureAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        [ComfyPurpose.StartPictureKey] = new[] { "sourceAssetId", "sourceAssetIds", "startImageAssetId", "startImageAssetIds" },
        [ComfyPurpose.ReferencePictureKey] = new[] { "referenceAssetId", "referenceAssetIds", "referenceImageAssetId", "referenceImageAssetIds" }
    };

    /// <summary>The specs that take a picture (type <c>image</c>) and have a workflow input.</summary>
    /// <param name="aSpecs">The model's specs.</param>
    /// <returns>The picture specs.</returns>
    public static IReadOnlyList<ModelParamSpec> PictureSpecs(IReadOnlyList<ModelParamSpec> aSpecs)
        => aSpecs.Where(aSpec => aSpec.Type == "image" && !string.IsNullOrWhiteSpace(aSpec.NodeInput)).ToList();

    /// <summary>The asset id the job gives for a picture spec (the key itself, or an alias, as one id or the first of a list); null when it gives none.</summary>
    /// <param name="aSpec">The picture spec.</param>
    /// <param name="aJobParams">The job's params.</param>
    /// <returns>The asset id, or null.</returns>
    public static Guid? PictureId(ModelParamSpec aSpec, JsonObject aJobParams)
    {
        var vNames = new List<string> { aSpec.Key, aSpec.Key + "s" };
        if (PictureAliases.TryGetValue(aSpec.Key, out var vAliases))
        {
            vNames.AddRange(vAliases);
        }

        foreach (var vName in vNames)
        {
            var vNode = aJobParams[vName];
            if (vNode is JsonArray vList)
            {
                vNode = vList.FirstOrDefault();
            }

            if (vNode is not null && Guid.TryParse(vNode.ToString(), out var vId) && vId != Guid.Empty)
            {
                return vId;
            }
        }

        return null;
    }

    /// <summary>
    /// The exact graph a call sends to ComfyUI's <c>/prompt</c>: the model's graph with the job's values and the uploaded picture names
    /// written in. The provider posts it and the import screen shows it, so what is shown is what is sent.
    /// </summary>
    /// <param name="aGraphBuilder">The graph builder (reads the graph and any direct <c>{node}.{input}</c> params).</param>
    /// <param name="aGraphJson">The API-format graph.</param>
    /// <param name="aSpecs">The model's specs.</param>
    /// <param name="aParamsJson">The job's params.</param>
    /// <param name="aPictureNames">For each picture spec key, the file name ComfyUI gave the uploaded picture.</param>
    /// <param name="aSeed">The seed to use when the job gives none.</param>
    /// <returns>The graph (the part under <c>prompt</c>).</returns>
    public static JsonObject BuildGraph(ComfyGraphBuilder aGraphBuilder, string aGraphJson, IReadOnlyList<ModelParamSpec> aSpecs, string? aParamsJson, IReadOnlyDictionary<string, string> aPictureNames, long aSeed)
    {
        var vSubmitted = JsonNode.Parse(aGraphBuilder.BuildSubmittedJson(aGraphJson, aParamsJson))!.AsObject();
        var vGraph = vSubmitted["prompt"] as JsonObject ?? throw new InvalidOperationException("The model's workflow is empty.");
        Apply(vGraph, aSpecs, ParseParams(aParamsJson), aPictureNames, aSeed);
        return JsonNode.Parse(vGraph.ToJsonString())!.AsObject();
    }

    /// <summary>Writes the job's values and the uploaded picture names into the graph.</summary>
    /// <param name="aGraph">The API-format graph (changed in place).</param>
    /// <param name="aSpecs">The model's specs.</param>
    /// <param name="aJobParams">The job's params.</param>
    /// <param name="aPictureNames">For each picture spec key, the file name ComfyUI gave the uploaded picture.</param>
    /// <param name="aSeed">The seed to use when the job gives none.</param>
    public static void Apply(JsonObject aGraph, IReadOnlyList<ModelParamSpec> aSpecs, JsonObject aJobParams, IReadOnlyDictionary<string, string> aPictureNames, long aSeed)
    {
        foreach (var vSpec in aSpecs)
        {
            if (string.IsNullOrWhiteSpace(vSpec.NodeInput))
            {
                continue;
            }

            var vParts = vSpec.NodeInput.Split('.', 2);
            if (vParts.Length != 2 || aGraph[vParts[0]]?["inputs"] is not JsonObject vInputs)
            {
                continue;
            }

            if (vSpec.Type == "image")
            {
                if (aPictureNames.TryGetValue(vSpec.Key, out var vName))
                {
                    vInputs[vParts[1]] = vName;
                }

                continue;
            }

            var vGiven = aJobParams[vSpec.Key];
            if (vGiven is null)
            {
                if (vSpec.Key == "seed")
                {
                    vInputs[vParts[1]] = aSeed;
                }

                continue;
            }

            vInputs[vParts[1]] = Coerce(vSpec.Type, vGiven);
        }
    }

    private static JsonNode? Coerce(string aType, JsonNode aValue)
    {
        var vText = aValue is JsonValue vValue && vValue.TryGetValue<string>(out var vString) ? vString : aValue.ToJsonString().Trim('"');
        switch (aType)
        {
            case "int" when long.TryParse(vText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var vLong):
                return JsonValue.Create(vLong);
            case "int" when double.TryParse(vText, NumberStyles.Float, CultureInfo.InvariantCulture, out var vRounded):
                return JsonValue.Create((long)Math.Round(vRounded));
            case "float" when double.TryParse(vText, NumberStyles.Float, CultureInfo.InvariantCulture, out var vDouble):
                return JsonValue.Create(vDouble);
            case "bool" when bool.TryParse(vText, out var vBool):
                return JsonValue.Create(vBool);
            default:
                return aType is "int" or "float" or "bool" ? aValue.DeepClone() : JsonValue.Create(vText);
        }
    }

    /// <summary>The job's params as an object (empty when blank or malformed).</summary>
    /// <param name="aParamsJson">The job's ParamsJson.</param>
    /// <returns>The object.</returns>
    public static JsonObject ParseParams(string? aParamsJson)
    {
        try
        {
            return string.IsNullOrWhiteSpace(aParamsJson) ? new JsonObject() : JsonNode.Parse(aParamsJson) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            return new JsonObject();
        }
    }
}
