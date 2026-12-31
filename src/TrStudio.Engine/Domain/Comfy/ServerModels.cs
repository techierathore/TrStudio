using System.Text.Json.Nodes;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>One model a ComfyUI server holds that TrStudio knows how to run.</summary>
/// <param name="Id">The stable model id (starts with <see cref="ServerModels.IdPrefix"/>).</param>
/// <param name="Name">The name shown in the pickers.</param>
/// <param name="Task">What it makes.</param>
/// <param name="Kind">Which graph runs it.</param>
/// <param name="File">The model's own file.</param>
/// <param name="Extra">The other files its graph loads (text encoder, vae).</param>
public sealed record ServerModel(string Id, string Name, GenerationTaskType Task, string Kind, string File, IReadOnlyList<string> Extra);

/// <summary>
/// REQ-UI-193 (BRD-327, ADR-061): the models a ComfyUI server brings with it. TrStudio reads the server's own file lists and,
/// for each kind of file it knows, carries the workflow that runs it, so nothing is added or imported by hand.
/// </summary>
public static class ServerModels
{
    /// <summary>The start of every id of a model read from a server.</summary>
    public const string IdPrefix = "srv-";

    /// <summary>The start of the workflow reference of such a model.</summary>
    public const string RefPrefix = "server:";

    private const string Checkpoint = "checkpoint";
    private const string Klein = "flux2-klein";
    private const string KleinEdit = "flux2-klein-edit";
    private const string Wan5B = "wan22-5b";

    private static readonly string[] ModelExtensions = { ".safetensors", ".ckpt", ".gguf" };

    // A checkpoint with one of these in its name makes sound or video, not a picture from words.
    private static readonly string[] NotPictureCheckpoints = { "ace_step", "ace-step", "ltx", "wan2", "svd", "hunyuan_video", "mochi", "audio" };

    /// <summary>Whether a model id is one read from a server.</summary>
    /// <param name="aModelId">The id.</param>
    public static bool IsServerModelId(string? aModelId) => aModelId?.StartsWith(IdPrefix, StringComparison.Ordinal) == true;

    /// <summary>Whether a server holds the ACE-Step music model.</summary>
    /// <param name="aFiles">The server's files by folder.</param>
    public static string? MusicFile(IReadOnlyDictionary<string, List<string>> aFiles)
        => In(aFiles, "checkpoints").FirstOrDefault(aFile => aFile.Contains("ace_step", StringComparison.OrdinalIgnoreCase));

    /// <summary>The models TrStudio can run with the files a server has.</summary>
    /// <param name="aFiles">The server's files by folder, as ComfyUI lists them.</param>
    /// <returns>The models.</returns>
    public static IReadOnlyList<ServerModel> Recognise(IReadOnlyDictionary<string, List<string>> aFiles)
    {
        var vModels = new List<ServerModel>();

        // FLUX.2 klein: its own file, the Qwen text encoder and the FLUX.2 vae. The bf16 file is preferred (fp8 fails on a Mac).
        var vKlein = In(aFiles, "diffusion_models").Where(aFile => Has(aFile, "flux-2-klein")).OrderBy(aFile => Has(aFile, "fp8") ? 1 : 0).FirstOrDefault();
        var vQwen = In(aFiles, "text_encoders").FirstOrDefault(aFile => Has(aFile, "qwen_3_4b"));
        var vFluxVae = In(aFiles, "vae").FirstOrDefault(aFile => Has(aFile, "flux2-vae"));
        if (vKlein is not null && vQwen is not null && vFluxVae is not null)
        {
            vModels.Add(new ServerModel(IdPrefix + Klein, "FLUX.2 klein (Local)", GenerationTaskType.TextToImage, Klein, vKlein, new[] { vQwen, vFluxVae }));
            vModels.Add(new ServerModel(IdPrefix + KleinEdit, "FLUX.2 klein, keeps the face (Local)", GenerationTaskType.ImageToImage, KleinEdit, vKlein, new[] { vQwen, vFluxVae }));
        }

        var vWan = In(aFiles, "diffusion_models").FirstOrDefault(aFile => Has(aFile, "wan2.2_ti2v_5B"));
        var vUmt = In(aFiles, "text_encoders").Where(aFile => Has(aFile, "umt5")).OrderBy(aFile => Has(aFile, "fp8") ? 1 : 0).FirstOrDefault();
        var vWanVae = In(aFiles, "vae").FirstOrDefault(aFile => Has(aFile, "wan2.2_vae"));
        if (vWan is not null && vUmt is not null && vWanVae is not null)
        {
            vModels.Add(new ServerModel(IdPrefix + Wan5B, "Wan 2.2 5B video (Local)", GenerationTaskType.ImageToVideo, Wan5B, vWan, new[] { vUmt, vWanVae }));
        }

        foreach (var vFile in In(aFiles, "checkpoints"))
        {
            if (!ModelExtensions.Any(aEnd => vFile.EndsWith(aEnd, StringComparison.OrdinalIgnoreCase)) || NotPictureCheckpoints.Any(aWord => Has(vFile, aWord)))
            {
                continue;
            }

            vModels.Add(new ServerModel(IdPrefix + "ckpt-" + Slug(vFile), PrettyName(vFile) + " (Local)", GenerationTaskType.TextToImage, Checkpoint, vFile, Array.Empty<string>()));
        }

        return vModels;
    }

    /// <summary>The registry row of a server model, as every picker and the job path read it.</summary>
    /// <param name="aModel">The model.</param>
    /// <param name="aServerIds">The saved servers that hold it.</param>
    /// <returns>The row.</returns>
    public static RegistryModel ToRegistryModel(ServerModel aModel, IReadOnlyList<Guid> aServerIds)
    {
        var (_, vSpecs) = Build(aModel.Kind, aModel.File, aModel.Extra);
        return new RegistryModel
        {
            Id = aModel.Id,
            DisplayName = aModel.Name,
            Task = aModel.Task,
            ProviderKind = ProviderKind.ComfyUi,
            Tier = GenerationTier.Fast,
            WorkflowRef = RefPrefix + string.Join('|', new[] { aModel.Kind, aModel.File }.Concat(aModel.Extra)),
            HardwareRequirements = new HardwareRequirements { RunsOnMac = true },
            // Creators see the controls, never the graph inputs they fill.
            Params = vSpecs.DistinctBy(aSpec => aSpec.Key).Select(aSpec => new ModelParamSpec { Key = aSpec.Key, Type = aSpec.Type, Required = aSpec.Required, DefaultValue = aSpec.DefaultValue, Label = aSpec.Label }).ToList(),
            Languages = new[] { "language-agnostic" },
            License = "As the model's own licence",
            SafetyClass = SafetyClass.SyntheticDefault,
            Cost = new ModelCost { Kind = "local-free" },
            IsReady = true,
            IsEnabled = true,
            AddedByUser = true,
            TakesReferencePicture = aModel.Task is GenerationTaskType.ImageToImage or GenerationTaskType.ImageToVideo,
            KeepsFixedCharacter = aModel.Kind == KleinEdit,
            ServerIds = aServerIds.ToList()
        };
    }

    /// <summary>The graph and mapping a workflow reference of a server model names; null when it is not one.</summary>
    /// <param name="aWorkflowRef">The reference, as the registry row carries it.</param>
    public static (string Graph, IReadOnlyList<ModelParamSpec> Specs)? FromRef(string? aWorkflowRef)
    {
        if (aWorkflowRef?.StartsWith(RefPrefix, StringComparison.Ordinal) != true)
        {
            return null;
        }

        var vParts = aWorkflowRef[RefPrefix.Length..].Split('|');
        if (vParts.Length < 2)
        {
            return null;
        }

        var (vGraph, vSpecs) = Build(vParts[0], vParts[1], vParts.Skip(2).ToList());
        return (vGraph.ToJsonString(), vSpecs);
    }

    /// <summary>A file name as a person reads it: no folder, no extension, no underscores.</summary>
    /// <param name="aFile">The file.</param>
    public static string PrettyName(string aFile)
    {
        var vName = Path.GetFileNameWithoutExtension(aFile.Replace('\\', '/').Split('/')[^1]);
        foreach (var vTail in new[] { "_fp16", "-fp16", "_bf16", "-bf16", "_pruned", "-pruned", "_emaonly", "-emaonly", "_RunDiffusionPhoto", "_v2" })
        {
            vName = vName.Replace(vTail, string.Empty, StringComparison.OrdinalIgnoreCase);
        }

        return vName.Replace('_', ' ').Replace("-", " ").Trim();
    }

    private static string Slug(string aFile)
        => new string(aFile.ToLowerInvariant().Select(aChar => char.IsLetterOrDigit(aChar) ? aChar : '-').ToArray()).Trim('-');

    private static IEnumerable<string> In(IReadOnlyDictionary<string, List<string>> aFiles, string aFolder)
        => aFiles.TryGetValue(aFolder, out var vList) ? vList : Enumerable.Empty<string>();

    private static bool Has(string aFile, string aPart) => aFile.Contains(aPart, StringComparison.OrdinalIgnoreCase);

    private static (JsonObject Graph, IReadOnlyList<ModelParamSpec> Specs) Build(string aKind, string aFile, IReadOnlyList<string> aExtra)
        => aKind switch
        {
            Klein => KleinGraph(aFile, aExtra, false),
            KleinEdit => KleinGraph(aFile, aExtra, true),
            Wan5B => WanGraph(aFile, aExtra),
            _ => CheckpointGraph(aFile)
        };

    private static JsonObject Node(string aClass, JsonObject aInputs) => new() { ["class_type"] = aClass, ["inputs"] = aInputs };

    private static JsonArray Link(string aNode, int aOutput) => new(aNode, aOutput);

    private static ModelParamSpec Spec(string aKey, string aType, string aNodeInput, string? aDefault, string aLabel, bool aRequired = false)
        => new() { Key = aKey, Type = aType, NodeInput = aNodeInput, DefaultValue = aDefault, Label = aLabel, Required = aRequired };

    /// <summary>The plain picture graph every SD 1.5 and SDXL checkpoint runs on.</summary>
    private static (JsonObject, IReadOnlyList<ModelParamSpec>) CheckpointGraph(string aFile)
    {
        // SD 1.5 was trained at 512 pixels, SDXL and later at 1024; a turbo or lightning file needs only a few steps.
        var vSmall = Has(aFile, "v1-5") || Has(aFile, "sd15") || Has(aFile, "sd_15") || Has(aFile, "v1_5");
        var vFast = Has(aFile, "turbo") || Has(aFile, "lightning");
        var vSize = vSmall ? 512 : 1024;
        var vGraph = new JsonObject
        {
            ["1"] = Node("CheckpointLoaderSimple", new JsonObject { ["ckpt_name"] = aFile }),
            ["2"] = Node("CLIPTextEncode", new JsonObject { ["clip"] = Link("1", 1), ["text"] = string.Empty }),
            ["3"] = Node("CLIPTextEncode", new JsonObject { ["clip"] = Link("1", 1), ["text"] = "blurry, low quality, deformed, watermark, text" }),
            ["4"] = Node("EmptyLatentImage", new JsonObject { ["width"] = vSize, ["height"] = vSize, ["batch_size"] = 1 }),
            ["5"] = Node("KSampler", new JsonObject
            {
                ["model"] = Link("1", 0), ["positive"] = Link("2", 0), ["negative"] = Link("3", 0), ["latent_image"] = Link("4", 0),
                ["seed"] = 1, ["steps"] = vFast ? 6 : 25, ["cfg"] = vFast ? 2 : 7, ["sampler_name"] = "euler", ["scheduler"] = "normal", ["denoise"] = 1
            }),
            ["6"] = Node("VAEDecode", new JsonObject { ["samples"] = Link("5", 0), ["vae"] = Link("1", 2) }),
            ["7"] = Node("SaveImage", new JsonObject { ["images"] = Link("6", 0), ["filename_prefix"] = "TrStudio" })
        };
        var vSpecs = new List<ModelParamSpec>
        {
            Spec("prompt", "text", "2.text", null, "Prompt", true),
            Spec("seed", "int", "5.seed", null, "Seed"),
            Spec("width", "int", "4.width", vSize.ToString(), "Width"),
            Spec("height", "int", "4.height", vSize.ToString(), "Height")
        };
        return (vGraph, vSpecs);
    }

    /// <summary>ComfyUI's FLUX.2 klein 4B template, as run on the mini; with a reference picture it keeps the face.</summary>
    internal static (JsonObject, IReadOnlyList<ModelParamSpec>) KleinGraph(string aFile, IReadOnlyList<string> aExtra, bool aKeepFace)
    {
        var vWidth = aKeepFace ? 1280 : 1024;
        var vHeight = aKeepFace ? 704 : 1024;
        var vGraph = new JsonObject
        {
            ["70"] = Node("UNETLoader", new JsonObject { ["unet_name"] = aFile, ["weight_dtype"] = "default" }),
            ["71"] = Node("CLIPLoader", new JsonObject { ["clip_name"] = aExtra.ElementAtOrDefault(0), ["type"] = "flux2", ["device"] = "default" }),
            ["72"] = Node("VAELoader", new JsonObject { ["vae_name"] = aExtra.ElementAtOrDefault(1) }),
            ["74"] = Node("CLIPTextEncode", new JsonObject { ["clip"] = Link("71", 0), ["text"] = string.Empty }),
            ["67"] = Node("CLIPTextEncode", new JsonObject { ["clip"] = Link("71", 0), ["text"] = string.Empty }),
            ["66"] = Node("EmptyFlux2LatentImage", new JsonObject { ["width"] = vWidth, ["height"] = vHeight, ["batch_size"] = 1 }),
            ["62"] = Node("Flux2Scheduler", new JsonObject { ["steps"] = 20, ["width"] = vWidth, ["height"] = vHeight }),
            ["61"] = Node("KSamplerSelect", new JsonObject { ["sampler_name"] = "euler" }),
            ["73"] = Node("RandomNoise", new JsonObject { ["noise_seed"] = 1 }),
            ["63"] = Node("CFGGuider", new JsonObject
            {
                ["model"] = Link("70", 0), ["positive"] = Link(aKeepFace ? "124" : "74", 0), ["negative"] = Link(aKeepFace ? "122" : "67", 0), ["cfg"] = 5
            }),
            ["64"] = Node("SamplerCustomAdvanced", new JsonObject
            {
                ["noise"] = Link("73", 0), ["guider"] = Link("63", 0), ["sampler"] = Link("61", 0), ["sigmas"] = Link("62", 0), ["latent_image"] = Link("66", 0)
            }),
            ["65"] = Node("VAEDecode", new JsonObject { ["samples"] = Link("64", 0), ["vae"] = Link("72", 0) }),
            ["9"] = Node("SaveImage", new JsonObject { ["images"] = Link("65", 0), ["filename_prefix"] = "TrStudio" })
        };
        var vSpecs = new List<ModelParamSpec>
        {
            Spec("prompt", "text", "74.text", null, "Prompt", true),
            Spec("seed", "int", "73.noise_seed", null, "Seed"),
            Spec("width", "int", "66.width", vWidth.ToString(), "Width"),
            Spec("height", "int", "66.height", vHeight.ToString(), "Height"),
            // The scheduler is told the same size as the empty picture.
            Spec("width", "int", "62.width", vWidth.ToString(), "Width"),
            Spec("height", "int", "62.height", vHeight.ToString(), "Height")
        };
        if (aKeepFace)
        {
            vGraph["76"] = Node("LoadImage", new JsonObject { ["image"] = "reference.png" });
            vGraph["80"] = Node("ImageScaleToTotalPixels", new JsonObject { ["image"] = Link("76", 0), ["upscale_method"] = "nearest-exact", ["megapixels"] = 1, ["resolution_steps"] = 1 });
            vGraph["123"] = Node("VAEEncode", new JsonObject { ["pixels"] = Link("80", 0), ["vae"] = Link("72", 0) });
            vGraph["124"] = Node("ReferenceLatent", new JsonObject { ["conditioning"] = Link("74", 0), ["latent"] = Link("123", 0) });
            vGraph["122"] = Node("ReferenceLatent", new JsonObject { ["conditioning"] = Link("67", 0), ["latent"] = Link("123", 0) });
            vSpecs.Add(Spec(ComfyPurpose.ReferencePictureKey, "image", "76.image", null, "Reference picture", true));
        }

        return (vGraph, vSpecs);
    }

    /// <summary>ComfyUI's Wan 2.2 5B image-to-video template, as run on the mini.</summary>
    private static (JsonObject, IReadOnlyList<ModelParamSpec>) WanGraph(string aFile, IReadOnlyList<string> aExtra)
    {
        var vGraph = new JsonObject
        {
            ["37"] = Node("UNETLoader", new JsonObject { ["unet_name"] = aFile, ["weight_dtype"] = "default" }),
            ["38"] = Node("CLIPLoader", new JsonObject { ["clip_name"] = aExtra.ElementAtOrDefault(0), ["type"] = "wan", ["device"] = "default" }),
            ["39"] = Node("VAELoader", new JsonObject { ["vae_name"] = aExtra.ElementAtOrDefault(1) }),
            ["48"] = Node("ModelSamplingSD3", new JsonObject { ["model"] = Link("37", 0), ["shift"] = 8 }),
            ["6"] = Node("CLIPTextEncode", new JsonObject { ["clip"] = Link("38", 0), ["text"] = string.Empty }),
            ["7"] = Node("CLIPTextEncode", new JsonObject { ["clip"] = Link("38", 0), ["text"] = "static, blurry, low quality, subtitles, deformed hands, deformed face" }),
            ["56"] = Node("LoadImage", new JsonObject { ["image"] = "start.png" }),
            ["55"] = Node("Wan22ImageToVideoLatent", new JsonObject { ["vae"] = Link("39", 0), ["width"] = 1280, ["height"] = 704, ["length"] = 121, ["batch_size"] = 1, ["start_image"] = Link("56", 0) }),
            ["3"] = Node("KSampler", new JsonObject
            {
                ["model"] = Link("48", 0), ["positive"] = Link("6", 0), ["negative"] = Link("7", 0), ["latent_image"] = Link("55", 0),
                ["seed"] = 1, ["steps"] = 20, ["cfg"] = 5, ["sampler_name"] = "euler", ["scheduler"] = "simple", ["denoise"] = 1
            }),
            ["8"] = Node("VAEDecode", new JsonObject { ["samples"] = Link("3", 0), ["vae"] = Link("39", 0) }),
            ["57"] = Node("CreateVideo", new JsonObject { ["images"] = Link("8", 0), ["fps"] = 24 }),
            ["58"] = Node("SaveVideo", new JsonObject { ["video"] = Link("57", 0), ["filename_prefix"] = "video/TrStudio", ["format"] = "auto", ["codec"] = "auto" })
        };
        var vSpecs = new List<ModelParamSpec>
        {
            Spec("prompt", "text", "6.text", null, "Prompt", true),
            Spec("seed", "int", "3.seed", null, "Seed"),
            Spec("width", "int", "55.width", "1280", "Width"),
            Spec("height", "int", "55.height", "704", "Height"),
            Spec("length", "int", "55.length", "121", "Length (frames)"),
            Spec(ComfyPurpose.StartPictureKey, "image", "56.image", null, "Start picture", true)
        };
        return (vGraph, vSpecs);
    }
}
