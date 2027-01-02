using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>
/// The versions this app knows by itself (BRD-377). A list is pinned to one commit of its source. Where a list has no digest or no size here,
/// it says so, and Get reads the exact list from the source first; nothing is read from a source before the user asks for it.
/// </summary>
public static class LocalModelCatalogue
{
    /// <summary>TechieRag's picture engine.</summary>
    public const string SdEngine = "techierag-sd";

    /// <summary>TechieRag's talking-shot engine.</summary>
    public const string H3Engine = "techierag-h3";

    /// <summary>The commit of MiniMax H3's list.</summary>
    public const string H3Revision = "12253298adb81e36757eabebb81d2ba1c0cc70cc";

    /// <summary>The commit of SD-Turbo's list.</summary>
    public const string SdTurboRevision = "b261bac6fd2cf515557d5d0707481eafa0485ec2";

    /// <summary>Gives the versions.</summary>
    /// <param name="aHuggingFace">Hugging Face's address.</param>
    /// <returns>The versions.</returns>
    public static IReadOnlyList<LocalModelDefinition> GetDefinitions(string aHuggingFace)
    {
        var vHub = aHuggingFace.TrimEnd('/');
        return
        [
            new LocalModelDefinition
            {
                ModelId = "sd-turbo", ModelName = "SD-Turbo", VersionName = "Whole", Kind = StudioModelKind.Picture, Engine = SdEngine, Format = "safetensors",
                SourceRevision = SdTurboRevision, Folder = "media/sd-turbo", NeededBytes = 8_000_000_000, ListAddress = $"{vHub}/stabilityai/sd-turbo",
                Files = [Pinned(vHub, "stabilityai/sd-turbo", SdTurboRevision, "sd_turbo.safetensors", 5214561328, "weights")],
            },
            new LocalModelDefinition
            {
                ModelId = "minimax-h3", ModelName = "MiniMax H3", VersionName = "Talking, from pictures (Ref2VA, bf16)", Kind = StudioModelKind.Video, Engine = H3Engine, Format = "safetensors",
                SourceRevision = H3Revision, Folder = "media/MiniMax-H3", NeededBytes = 23_000_000_000, ListAddress = $"{vHub}/MiniMaxAI/MiniMax-H3", Files = H3Files(vHub),
            },
            Unread("minimax-h3", "MiniMax H3", "First and last frame (FL2VA, bf16)", "safetensors", "media/MiniMax-H3", $"{vHub}/MiniMaxAI/MiniMax-H3/tree/{H3Revision}/FL2VA", H3Revision),
            Unread("ltx-2.5", "LTX 2.5", "MLX, Q8", "mlx", "trstudio/ltx-2.5-mlx-q8", $"{vHub}/dgrauet/ltx-2.5-mlx-q8", null),
            new LocalModelDefinition
            {
                ModelId = "ltx-video", ModelName = "LTX-Video 2B", VersionName = "Distilled 0.9.8, silent", Kind = StudioModelKind.Video, Format = "safetensors", Folder = "trstudio/ltx-video-2b-0.9.8-distilled",
                ListAddress = $"{vHub}/Lightricks/LTX-Video",
                Files =
                [
                    new LocalModelFile { Role = "transformer", FileName = "ltxv-2b-0.9.8-distilled.safetensors", SourceAddress = $"{vHub}/Lightricks/LTX-Video/resolve/main/ltxv-2b-0.9.8-distilled.safetensors" },
                    new LocalModelFile { Role = "text-encoder", FileName = "t5xxl_fp16.safetensors", SourceAddress = $"{vHub}/comfyanonymous/flux_text_encoders/resolve/main/t5xxl_fp16.safetensors" },
                ],
            },
            .. LocalVoiceModels.GetDefinitions(vHub),
        ];
    }

    /// <summary>What a file does, from its path.</summary>
    /// <param name="aPath">The path below the version's folder.</param>
    /// <returns>The role, as <see cref="StudioModelPart.Role"/> names it.</returns>
    public static string RoleOf(string aPath)
    {
        var vPath = aPath.ToLowerInvariant();
        var vLeaf = vPath.Split('/')[^1];
        return vLeaf.StartsWith("mmproj", StringComparison.Ordinal) ? "projector"
            : vPath.Contains("tokenizer") || vPath.Contains("processor") || vLeaf is "vocab.json" or "merges.txt" || vLeaf.EndsWith(".model", StringComparison.Ordinal) ? "tokenizer"
            : !ModelSearchParser.IsModelFile(vLeaf) ? "configuration"
            : vPath.Contains("audio_vae") || vPath.Contains("vocoder") ? "sound-decoder"
            : vPath.Contains("text_encoder") || vPath.Contains("text-encoder") || vPath.Contains("t5xxl") || vPath.Contains("gemma") || vPath.Contains("clip_") ? "text-encoder"
            : vPath.Contains("vae") ? "picture-decoder"
            : vPath.Contains("lora") || vPath.Contains("adapter") ? "adapter"
            : vPath.Contains("transformer") || vPath.Contains("unet") || vPath.Contains("diffusion_model") ? "transformer"
            : "weights";
    }

    private static LocalModelDefinition Unread(string aModel, string aName, string aVersion, string aFormat, string aFolder, string aAddress, string? aRevision) => new()
    {
        ModelId = aModel, ModelName = aName, VersionName = aVersion, Kind = StudioModelKind.Video, Format = aFormat, Folder = aFolder, ListAddress = aAddress, SourceRevision = aRevision,
        Files = [new LocalModelFile { FileName = LocalModelFile.WholeList, SourceAddress = aAddress, SourceRevision = aRevision }],
    };

    private static LocalModelFile Pinned(string aHub, string aRepository, string aRevision, string aPath, long aSize, string aRole) => new()
    {
        Role = aRole, FileName = aPath, SizeBytes = aSize, SourceRevision = aRevision, SourceAddress = $"{aHub}/{aRepository}/resolve/{aRevision}/{aPath}",
    };

    /// <summary>
    /// The files of the talking form as TechieRag pins them. FL2VA and Ref2VA hold the same encoders and decoders; TechieRag fetches such a file
    /// once and gives it both names, so a file with the same path below them and the same size is the same content here.
    /// </summary>
    private static LocalModelFile[] H3Files(string aHub)
    {
        var vRows = H3List.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(aRow => aRow.Split('|')).ToArray();
        return [.. vRows.Select(aRow => Pinned(aHub, "MiniMaxAI/MiniMax-H3", H3Revision, aRow[0], long.Parse(aRow[1], System.Globalization.CultureInfo.InvariantCulture), RoleOf(aRow[0]))
            with { Content = $"h3:{aRow[0][(aRow[0].IndexOf('/') + 1)..]}:{aRow[1]}" })];
    }

    private const string H3List = """
        FL2VA/audio_vae/config.json|1973
        FL2VA/audio_vae/config.yaml|91
        FL2VA/audio_vae/dac_activations.py|2189
        FL2VA/audio_vae/dac_alias_free_act.py|835
        FL2VA/audio_vae/dac_alias_free_filter.py|3300
        FL2VA/audio_vae/dac_alias_free_resample.py|1740
        FL2VA/audio_vae/dac_attn_proj.py|3317
        FL2VA/audio_vae/dac_audio_vae.py|7266
        FL2VA/audio_vae/dac_bigvgan.py|7102
        FL2VA/audio_vae/dac_utils.py|362
        FL2VA/audio_vae/metadata.json|440
        FL2VA/audio_vae/minimax_h3_audio_vae.py|3532
        FL2VA/audio_vae/model.safetensors|605429308
        FL2VA/model_index.json|719
        FL2VA/processor/chat_template.json|5499
        FL2VA/processor/merges.txt|1671839
        FL2VA/processor/preprocessor_config.json|390
        FL2VA/processor/tokenizer.json|7032403
        FL2VA/processor/tokenizer_config.json|11003
        FL2VA/processor/video_preprocessor_config.json|385
        FL2VA/processor/vocab.json|2776833
        FL2VA/text_encoder/chat_template.json|5499
        FL2VA/text_encoder/config.json|1474
        FL2VA/text_encoder/merges.txt|1671839
        FL2VA/text_encoder/model-00001-of-00014.safetensors|4932328944
        FL2VA/text_encoder/model-00002-of-00014.safetensors|4875990528
        FL2VA/text_encoder/model-00003-of-00014.safetensors|4875990552
        FL2VA/text_encoder/model-00004-of-00014.safetensors|4875990584
        FL2VA/text_encoder/model-00005-of-00014.safetensors|4875990584
        FL2VA/text_encoder/model-00006-of-00014.safetensors|4875990584
        FL2VA/text_encoder/model-00007-of-00014.safetensors|4875990584
        FL2VA/text_encoder/model-00008-of-00014.safetensors|4875990584
        FL2VA/text_encoder/model-00009-of-00014.safetensors|4875990584
        FL2VA/text_encoder/model-00010-of-00014.safetensors|4875990584
        FL2VA/text_encoder/model-00011-of-00014.safetensors|4875990584
        FL2VA/text_encoder/model-00012-of-00014.safetensors|4875990584
        FL2VA/text_encoder/model-00013-of-00014.safetensors|4875990584
        FL2VA/text_encoder/model-00014-of-00014.safetensors|3270697008
        FL2VA/text_encoder/model.safetensors.index.json|97831
        FL2VA/text_encoder/preprocessor_config.json|390
        FL2VA/text_encoder/tokenizer.json|7032403
        FL2VA/text_encoder/tokenizer_config.json|11003
        FL2VA/text_encoder/video_preprocessor_config.json|385
        FL2VA/text_encoder/vocab.json|2776833
        FL2VA/tokenizer/merges.txt|1671839
        FL2VA/tokenizer/tokenizer.json|7032403
        FL2VA/tokenizer/tokenizer_config.json|11003
        FL2VA/tokenizer/vocab.json|2776833
        FL2VA/video_vae/attention.py|5785
        FL2VA/video_vae/base_module.py|9520
        FL2VA/video_vae/config.json|1807
        FL2VA/video_vae/conv.py|4487
        FL2VA/video_vae/flash.py|5763
        FL2VA/video_vae/func.py|5840
        FL2VA/video_vae/klvae.py|48594
        FL2VA/video_vae/minimax_h3_video_vae.py|5123
        FL2VA/video_vae/norm.py|10686
        FL2VA/video_vae/normalize.py|1200
        FL2VA/video_vae/parallel.py|12997
        FL2VA/video_vae/source/config.json|1164
        FL2VA/video_vae/source/model.safetensors|10415548320
        FL2VA/video_vae/utils.py|764
        FL2VA/video_vae/vae_cnn.py|8836
        FL2VA/video_vae/vae_module.py|1884
        FL2VA/video_vae/vae_processor.py|8369
        FL2VA/video_vae/vae_vit.py|13490
        Ref2VA/audio_vae/config.json|1973
        Ref2VA/audio_vae/config.yaml|91
        Ref2VA/audio_vae/dac_activations.py|2189
        Ref2VA/audio_vae/dac_alias_free_act.py|835
        Ref2VA/audio_vae/dac_alias_free_filter.py|3300
        Ref2VA/audio_vae/dac_alias_free_resample.py|1740
        Ref2VA/audio_vae/dac_attn_proj.py|3317
        Ref2VA/audio_vae/dac_audio_vae.py|7266
        Ref2VA/audio_vae/dac_bigvgan.py|7102
        Ref2VA/audio_vae/dac_utils.py|362
        Ref2VA/audio_vae/metadata.json|440
        Ref2VA/audio_vae/minimax_h3_audio_vae.py|3532
        Ref2VA/audio_vae/model.safetensors|605429308
        Ref2VA/model_index.json|707
        Ref2VA/processor/chat_template.json|5499
        Ref2VA/processor/merges.txt|1671839
        Ref2VA/processor/preprocessor_config.json|390
        Ref2VA/processor/tokenizer.json|7032403
        Ref2VA/processor/tokenizer_config.json|11003
        Ref2VA/processor/video_preprocessor_config.json|385
        Ref2VA/processor/vocab.json|2776833
        Ref2VA/text_encoder/chat_template.json|5499
        Ref2VA/text_encoder/config.json|1474
        Ref2VA/text_encoder/merges.txt|1671839
        Ref2VA/text_encoder/model-00001-of-00014.safetensors|4932328944
        Ref2VA/text_encoder/model-00002-of-00014.safetensors|4875990528
        Ref2VA/text_encoder/model-00003-of-00014.safetensors|4875990552
        Ref2VA/text_encoder/model-00004-of-00014.safetensors|4875990584
        Ref2VA/text_encoder/model-00005-of-00014.safetensors|4875990584
        Ref2VA/text_encoder/model-00006-of-00014.safetensors|4875990584
        Ref2VA/text_encoder/model-00007-of-00014.safetensors|4875990584
        Ref2VA/text_encoder/model-00008-of-00014.safetensors|4875990584
        Ref2VA/text_encoder/model-00009-of-00014.safetensors|4875990584
        Ref2VA/text_encoder/model-00010-of-00014.safetensors|4875990584
        Ref2VA/text_encoder/model-00011-of-00014.safetensors|4875990584
        Ref2VA/text_encoder/model-00012-of-00014.safetensors|4875990584
        Ref2VA/text_encoder/model-00013-of-00014.safetensors|4875990584
        Ref2VA/text_encoder/model-00014-of-00014.safetensors|3270697008
        Ref2VA/text_encoder/model.safetensors.index.json|97831
        Ref2VA/text_encoder/preprocessor_config.json|390
        Ref2VA/text_encoder/tokenizer.json|7032403
        Ref2VA/text_encoder/tokenizer_config.json|11003
        Ref2VA/text_encoder/video_preprocessor_config.json|385
        Ref2VA/text_encoder/vocab.json|2776833
        Ref2VA/tokenizer/merges.txt|1671839
        Ref2VA/tokenizer/tokenizer.json|7032403
        Ref2VA/tokenizer/tokenizer_config.json|11003
        Ref2VA/tokenizer/vocab.json|2776833
        Ref2VA/transformer/config.json|604
        Ref2VA/transformer/model-00001-of-00013.safetensors|5227812968
        Ref2VA/transformer/model-00002-of-00013.safetensors|5164578856
        Ref2VA/transformer/model-00003-of-00013.safetensors|5164578872
        Ref2VA/transformer/model-00004-of-00013.safetensors|5164578896
        Ref2VA/transformer/model-00005-of-00013.safetensors|5164578896
        Ref2VA/transformer/model-00006-of-00013.safetensors|5164578896
        Ref2VA/transformer/model-00007-of-00013.safetensors|5164578896
        Ref2VA/transformer/model-00008-of-00013.safetensors|5164578896
        Ref2VA/transformer/model-00009-of-00013.safetensors|5164578896
        Ref2VA/transformer/model-00010-of-00013.safetensors|5164578896
        Ref2VA/transformer/model-00011-of-00013.safetensors|5164578896
        Ref2VA/transformer/model-00012-of-00013.safetensors|5164578896
        Ref2VA/transformer/model-00013-of-00013.safetensors|4242305176
        Ref2VA/transformer/model.safetensors.index.json|38323
        Ref2VA/video_vae/attention.py|5785
        Ref2VA/video_vae/base_module.py|9520
        Ref2VA/video_vae/config.json|1807
        Ref2VA/video_vae/conv.py|4487
        Ref2VA/video_vae/flash.py|5763
        Ref2VA/video_vae/func.py|5840
        Ref2VA/video_vae/klvae.py|48594
        Ref2VA/video_vae/minimax_h3_video_vae.py|5123
        Ref2VA/video_vae/norm.py|10686
        Ref2VA/video_vae/normalize.py|1200
        Ref2VA/video_vae/parallel.py|12997
        Ref2VA/video_vae/source/config.json|1164
        Ref2VA/video_vae/source/model.safetensors|10415548320
        Ref2VA/video_vae/utils.py|764
        Ref2VA/video_vae/vae_cnn.py|8836
        Ref2VA/video_vae/vae_module.py|1884
        Ref2VA/video_vae/vae_processor.py|8369
        Ref2VA/video_vae/vae_vit.py|13490
        """;
}
