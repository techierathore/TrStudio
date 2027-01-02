using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>
/// The text models TechieRag.Local knows by name (REQ-UI-215, BRD-381). The package, or another app that uses it, keeps them directly in the shared model
/// folder. The package does not give out its list of files, so their sizes and digests are pinned here; a test compares them with the package that is built
/// in. A version is listed only when its folder is there: TrStudio recognises it and can finish it, but does not offer it to everybody. The package's fourth
/// model is marked as needing a GPU version of the package and is left out.
/// </summary>
internal static class LocalTextModels
{
    /// <summary>Chat's own engine, which opens them.</summary>
    public const string Engine = "techierag-text";

    private static readonly Row[] Rows =
    [
        new("qwen2.5-0.5b-instruct", "Qwen2.5 0.5B Instruct", "ONNX, INT4", "qwen2.5-0.5b-instruct-onnx", "techierathore/Qwen2.5-0.5B-Instruct-onnx-genai", "c056eda7447d7df98eba0950ffabd1f95d7aab55", "", """
            chat_template.jinja|2507|cd8e9439f0570856fd70470bf8889ebd8b5d1107207f67a5efb46e342330527f
            genai_config.json|1581|a023918fb6dfdf680b0267bdb4ead00083a954194d8178d8fb1af7a0d9adbe63
            model.onnx|191725|4bab94c84fbdd6f3ef6351505aa3cad6d8011e99c5886b2e3def4ddd99f74cd3
            model.onnx.data|320970752|049349730cf56adaf79e2444c11eddc76ac4b114b2953c3959274952a17d5b6c
            tokenizer.json|11421892|3fd169731d2cbde95e10bf356d66d5997fd885dd8dbb6fb4684da3f23b2585d8
            tokenizer_config.json|691|bd9df05957db8b747d5b6fae78d8a00cc1f1bebe46f7bf3d159c17e0aaf9a5b2
            """),
        new("phi-3-mini-4k-instruct", "Phi-3 Mini 4k Instruct", "ONNX, INT4", "phi-3-mini-4k-instruct-onnx", "microsoft/Phi-3-mini-4k-instruct-onnx", "5f5f794c1c23c9d5ee142af85df02a6cc52d6945", "cpu_and_mobile/cpu-int4-rtn-block-32-acc-level-4/", """
            added_tokens.json|306|f8e5a880c6c563a126d9efacb654e105fc4b66f21e5a540f04436e9487a955fb
            config.json|919|132bb3dca45e641008dce2ba8bbbf3fd877cf8b76a7c18919e0bae1ef13a20ce
            genai_config.json|1576|d5ec04466a3d080de412409bf762219628f375314cfff303976733364baec5a2
            phi3-mini-4k-instruct-cpu-int4-rtn-block-32-acc-level-4.onnx|231335|385cd1b908a0d2f8634e86d30236f6dbb7ae660eb3943fd1ef5bdc3847326480
            phi3-mini-4k-instruct-cpu-int4-rtn-block-32-acc-level-4.onnx.data|2722861056|5db30ce699aee1123cf9045742488db5928006fa618a42cb3c0840322a85ad0f
            special_tokens_map.json|599|810adc6e6c6ef2f56c285ef930d243358a3a9f05e36a01c5a10bafc6fac4609b
            tokenizer.json|1937869|072ab882d6c7192a42f78790945d16c064691321a73251a4b18f6a380f0fbe39
            tokenizer.model|499723|9e556afd44213b6bd1be2b850ebbbd98f5481437a8021afaf58ee7fb1818d347
            tokenizer_config.json|3441|32f66c2bab499baaa8341819ad9a13342f957501ce1e989bcb90853a01336cc0
            """),
        new("phi-3.5-vision-instruct", "Phi-3.5 Vision Instruct", "ONNX, INT4, reads pictures", "phi-3.5-vision-instruct-onnx", "microsoft/Phi-3.5-vision-instruct-onnx", "672d73375fa86f3d7787e40ac593e33a4f04a055", "cpu_and_mobile/cpu-int4-rtn-block-32-acc-level-4/", """
            genai_config.json|2121|aab58b61ca85a8bf2d4781fe1b4299e3d0f20a4cd902bc5c02adfe361b62aad9
            phi-3.5-v-instruct-embedding.onnx|6091|83bb330b0a319812eccdf6b6bc5ce17eb6a120bcf76120f6af27c19c3d396ea1
            phi-3.5-v-instruct-embedding.onnx.data|394002432|2dcbf0fcb14433ac8fa82b35c39675c01fb552512b4c0e5d54e8f247046ef393
            phi-3.5-v-instruct-text.onnx|52123846|f7580bd589693e87e3825ffe8eda3f5fda4158d2d82d27803c263aa0e7454a81
            phi-3.5-v-instruct-text.onnx.data|2327285760|214fd2e8a09b8c7b141f9095171aed6f994768a36803b7eeb9ea3be16da99dd6
            phi-3.5-v-instruct-vision.onnx|414021|e06ccb2d2c35c2565f0abe507241f33cae9d7f63a1d79f6170b317d12f35c3bf
            phi-3.5-v-instruct-vision.onnx.data|444916232|45af0e626ba0eff702d9c1873c84f9e60f1f17bb2036bf1abc045968b5e645df
            processor_config.json|752|b6f5a3ceb16ad076b31430e358d68f0ebb53d9ddeb91270e9e5c4ff8fefed67f
            special_tokens_map.json|670|f9535fada19315e0d8eb89521cebe111c008fee98d16e7c6744acfb50505d8c3
            tokenizer.json|1851388|478fb6fd0bf1403eb2ffda892e285f5ae968b9e0c06eb2815552ebedacb8ca93
            tokenizer_config.json|9547|d637971d627e4f8ce0422401bd0a305d9f763657ad21e8205afe8d36b6672524
            """),
    ];

    /// <summary>Gives the versions whose folder stands in the shared model folder.</summary>
    /// <param name="aHuggingFace">Hugging Face's address.</param>
    /// <param name="aModelRoot">The shared model folder; null for every version.</param>
    /// <returns>The versions.</returns>
    public static IReadOnlyList<LocalModelDefinition> GetDefinitions(string aHuggingFace, string? aModelRoot)
    {
        var vHub = aHuggingFace.TrimEnd('/');
        return [.. Rows.Where(aRow => aModelRoot is null || Directory.Exists(Path.Combine(aModelRoot, aRow.Folder))).Select(aRow => new LocalModelDefinition
        {
            ModelId = aRow.ModelId, ModelName = aRow.Name, VersionName = aRow.Version, Kind = StudioModelKind.Text, Engine = Engine, Format = "onnx", SourceRevision = aRow.Revision, Folder = aRow.Folder,
            ListAddress = $"{vHub}/{aRow.Repository}",
            Files =
            [
                .. aRow.Files.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(static aLine => aLine.Split('|')).Select(aFile => new LocalModelFile
                {
                    Role = aFile[0].EndsWith(".onnx.data", StringComparison.Ordinal) ? "weights" : LocalModelCatalogue.RoleOf(aFile[0]), FileName = aFile[0], SizeBytes = long.Parse(aFile[1], System.Globalization.CultureInfo.InvariantCulture), Sha256 = aFile[2],
                    SourceRevision = aRow.Revision, SourceAddress = $"{vHub}/{aRow.Repository}/resolve/{aRow.Revision}/{aRow.Below}{aFile[0]}",
                }),
            ],
        })];
    }

    private sealed record Row(string ModelId, string Name, string Version, string Folder, string Repository, string Revision, string Below, string Files);
}
