using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>
/// Reads what Hugging Face and Civitai answer (REQ-UI-199, BRD-333): the models a search found, a model's
/// files, and the ComfyUI models folder each file belongs in. No network here.
/// </summary>
public static class ModelSearchParser
{
    private static readonly string[] ModelExtensions = { ".safetensors", ".pth", ".pt", ".ckpt", ".gguf", ".bin", ".onnx" };

    /// <summary>Whether a name ends like a model file.</summary>
    /// <param name="aName">A file name or path.</param>
    /// <returns>True for a model file.</returns>
    public static bool IsModelFile(string aName) =>
        ModelExtensions.Any(aExtension => aName.EndsWith(aExtension, StringComparison.OrdinalIgnoreCase));

    /// <summary>The models in Hugging Face's <c>/api/models?search=</c> answer.</summary>
    /// <param name="aJson">The answer.</param>
    /// <returns>The models.</returns>
    public static List<FoundModel> HuggingFaceSearch(string aJson)
    {
        var vFound = new List<FoundModel>();
        foreach (var vNode in (JsonNode.Parse(aJson) as JsonArray ?? new JsonArray()).OfType<JsonObject>())
        {
            var vId = Text(vNode["id"]) ?? Text(vNode["modelId"]);
            if (string.IsNullOrWhiteSpace(vId))
            {
                continue;
            }

            var vDownloads = Whole(vNode["downloads"]);
            vFound.Add(new FoundModel
            {
                Id = vId,
                Name = vId,
                Detail = vDownloads is > 0 ? $"{vDownloads:N0} downloads" : string.Empty
            });
        }

        return vFound;
    }

    /// <summary>The model files in Hugging Face's <c>/tree/main?recursive=true</c> answer.</summary>
    /// <param name="aJson">The answer.</param>
    /// <param name="aRoot">The source's address.</param>
    /// <param name="aModelId">The model, as <c>owner/name</c>.</param>
    /// <returns>The files.</returns>
    public static List<FoundModelFile> HuggingFaceFiles(string aJson, string aRoot, string aModelId)
    {
        var vFiles = new List<FoundModelFile>();
        foreach (var vNode in (JsonNode.Parse(aJson) as JsonArray ?? new JsonArray()).OfType<JsonObject>())
        {
            var vPath = Text(vNode["path"]);
            if (vPath is null || Text(vNode["type"]) == "directory" || !IsModelFile(vPath))
            {
                continue;
            }

            var vEscaped = string.Join('/', vPath.Split('/').Select(Uri.EscapeDataString));
            vFiles.Add(new FoundModelFile
            {
                FileName = vPath.Split('/')[^1],
                Label = vPath,
                SizeBytes = Whole(vNode["lfs"]?["size"]) ?? Whole(vNode["size"]),
                DownloadUrl = $"{aRoot.TrimEnd('/')}/{aModelId}/resolve/main/{vEscaped}",
                Folder = SuggestFolder(vPath, aModelId)
            });
        }

        return vFiles;
    }

    /// <summary>The models in Civitai's <c>/api/v1/models?query=</c> answer.</summary>
    /// <param name="aJson">The answer.</param>
    /// <returns>The models.</returns>
    public static List<FoundModel> CivitaiSearch(string aJson)
    {
        var vFound = new List<FoundModel>();
        foreach (var vNode in (JsonNode.Parse(aJson)?["items"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
        {
            var vId = Whole(vNode["id"]);
            if (vId is null)
            {
                continue;
            }

            var vDownloads = Whole(vNode["stats"]?["downloadCount"]);
            var vParts = new[] { Text(vNode["type"]), vDownloads is { } vCount ? $"{vCount:N0} downloads" : null };
            vFound.Add(new FoundModel
            {
                Id = vId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Name = Text(vNode["name"]) ?? $"Model {vId}",
                Detail = string.Join(" · ", vParts.Where(aPart => !string.IsNullOrWhiteSpace(aPart)))
            });
        }

        return vFound;
    }

    /// <summary>The model files of one Civitai model (<c>modelVersions[].files[]</c>).</summary>
    /// <param name="aJson">The answer of <c>/api/v1/models/{id}</c>.</param>
    /// <param name="aVersionId">Only this version's files, or null for every version.</param>
    /// <returns>The files, one for each different download address.</returns>
    public static List<FoundModelFile> CivitaiFiles(string aJson, long? aVersionId = null)
    {
        var vModel = JsonNode.Parse(aJson);
        var vType = Text(vModel?["type"]);
        var vFiles = new List<FoundModelFile>();
        foreach (var vVersion in (vModel?["modelVersions"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
        {
            if (aVersionId is not null && Whole(vVersion["id"]) != aVersionId)
            {
                continue;
            }

            vFiles.AddRange(CivitaiVersionFiles(vVersion, vType, Text(vVersion["name"])));
        }

        return vFiles.DistinctBy(aFile => aFile.DownloadUrl).ToList();
    }

    /// <summary>The model files of one Civitai version (<c>files[]</c>).</summary>
    /// <param name="aVersion">The version.</param>
    /// <param name="aType">The model's type (Checkpoint, LORA, VAE, Upscaler, ...), or null.</param>
    /// <param name="aVersionName">The version's name, shown after the file's name, or null.</param>
    /// <returns>The files.</returns>
    public static List<FoundModelFile> CivitaiVersionFiles(JsonNode aVersion, string? aType, string? aVersionName)
    {
        var vFiles = new List<FoundModelFile>();
        foreach (var vNode in (aVersion["files"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
        {
            var vName = Text(vNode["name"]);
            var vUrl = Text(vNode["downloadUrl"]);
            if (vName is null || vUrl is null || !IsModelFile(vName))
            {
                continue;
            }

            var vKilobytes = Fraction(vNode["sizeKB"]);
            var vLeaf = vName.Replace('\\', '/').Split('/')[^1];
            vFiles.Add(new FoundModelFile
            {
                FileName = vLeaf,
                Label = string.IsNullOrWhiteSpace(aVersionName) ? vLeaf : $"{vLeaf} ({aVersionName})",
                SizeBytes = vKilobytes is { } vSize ? (long)(vSize * 1024) : null,
                DownloadUrl = vUrl,
                Folder = SuggestFolder(vLeaf, Text(vNode["type"]) == "VAE" ? "VAE" : aType)
            });
        }

        return vFiles;
    }

    /// <summary>
    /// The ComfyUI models folder for a file, from its path and what is known about it: upscale_models, loras, vae,
    /// controlnet, text_encoders, diffusion_models, else checkpoints.
    /// </summary>
    /// <param name="aPath">The file's name or path.</param>
    /// <param name="aHint">The model's id or type, or null.</param>
    /// <returns>The folder.</returns>
    public static string SuggestFolder(string aPath, string? aHint = null)
    {
        var vPath = aPath.ToLowerInvariant();
        var vName = vPath.Split('/')[^1];
        var vAll = vPath + " " + (aHint ?? string.Empty).ToLowerInvariant();

        if (Regex.IsMatch(vName, @"^\d{1,2}x[-_]") || Regex.IsMatch(vAll, "upscal|esrgan|swinir"))
        {
            return "upscale_models";
        }

        if (Regex.IsMatch(vAll, "lora|lycoris|locon"))
        {
            return "loras";
        }

        if (Regex.IsMatch(vAll, @"(^|[^a-z0-9])vae([^a-z0-9]|$)"))
        {
            return "vae";
        }

        if (vAll.Contains("controlnet", StringComparison.Ordinal))
        {
            return "controlnet";
        }

        if (Regex.IsMatch(vPath, @"text_encoder|text-encoder|t5xxl|umt5|(^|[^a-z0-9])clip([^a-z0-9]|$)"))
        {
            return "text_encoders";
        }

        if (Regex.IsMatch(vPath, @"diffusion_model|(^|/)(unet|transformer)/"))
        {
            return "diffusion_models";
        }

        return "checkpoints";
    }

    private static string? Text(JsonNode? aNode) => aNode is JsonValue vValue && vValue.TryGetValue<string>(out var vText) ? vText : null;

    private static long? Whole(JsonNode? aNode) => aNode is JsonValue vValue && vValue.TryGetValue<long>(out var vNumber) ? vNumber : null;

    private static double? Fraction(JsonNode? aNode) => aNode is JsonValue vValue && vValue.TryGetValue<double>(out var vNumber) ? vNumber : null;
}
