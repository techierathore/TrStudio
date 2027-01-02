using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>
/// The voice models this app's own voice runs (BRD-377, BRD-378): one that speaks, one that speaks in the voice of a recording, and one that listens. The voice part
/// asks for them by these engine names. Each list is pinned to one commit, with the size and SHA-256 of every file; nothing is fetched before Get.
/// </summary>
public static class LocalVoiceModels
{
    /// <summary>The engine that speaks (Indic Parler-TTS).</summary>
    public const string SpeakEngine = "parler";

    /// <summary>The engine that speaks in the voice of a recording (Chatterbox multilingual).</summary>
    public const string CopyEngine = "chatterbox";

    /// <summary>The engine that writes down speech (faster-whisper).</summary>
    public const string ListenEngine = "faster-whisper";

    /// <summary>What each voice engine does with a version. The work itself is done by the voice part.</summary>
    public static IReadOnlyList<ILocalModelClaim> Claims { get; } =
    [
        new Claim(SpeakEngine, new StudioModelTask { Task = GenerationTaskType.TextToSpeech, TakesPrompt = true, MakesSound = true }, static _ => false),
        new Claim(CopyEngine, new StudioModelTask { Task = GenerationTaskType.TextToSpeech, TakesPrompt = true, MakesSound = true, Inputs = [new StudioModelInput(StudioReferenceRole.VoiceSample, 1, 1)] },
            static aFiles => aFiles.IsSupersetOf(["t3_mtl23ls_v2.safetensors", "s3gen.pt", "ve.pt", "grapheme_mtl_merged_expanded_v1.json"])),
        new Claim(ListenEngine, new StudioModelTask { Task = GenerationTaskType.SpeechToText },
            static aFiles => aFiles.IsSupersetOf(["model.bin", "config.json", "tokenizer.json"]) && aFiles.Any(static aFile => aFile.StartsWith("vocabulary.", StringComparison.Ordinal))),
    ];

    /// <summary>Gives the versions.</summary>
    /// <param name="aHub">Hugging Face's address without a slash at its end.</param>
    /// <returns>The versions.</returns>
    internal static IReadOnlyList<LocalModelDefinition> GetDefinitions(string aHub) =>
    [
        Version(aHub, "indic-parler-tts", "Indic Parler-TTS", "Speaks, with its second word list", StudioModelKind.SpeechOut, SpeakEngine, "safetensors", "RXD03/indic-parler-tts", "6ffcecc3b3d72a6256019897be0610fa3317bec2", """
            model.safetensors|3751321772|c68daecb60f80c8f1faf0a6d2e6ddd6de8e224fb19750f3e9a33bca43c552c90
            config.json|7612|692a245600b7c0c1aa08c54bab1ab1809070e095b807510db74d56b98dcdb6cf
            generation_config.json|233|9d7fc5047712025bba9c78e93178d9a846370678d1ec8eb649676ad8f8d4d1dc
            special_tokens_map.json|582|b305557c9ad739c0d21641cb09874e374f3eff99a3101d715bda1c93b26e763e
            tokenizer.json|10971770|a356681c7eeca5f2b65c0a151da2d5c1c79f2f965517883d25e421615fe79ada
            tokenizer.model|1795391|bc8fa773221597d09cfadb23a2b1bd717488a0481505469ea56d42cb044de9b5
            tokenizer_config.json|1033|84bf062a41d058cfaf341ac56fc7274523763a1b1b7f9a4a1ae9f267f7bb7d77
            """, [.. Files(aHub, "google/flan-t5-large", "0613663d0d48ea86ba8cb3d7a44f0f65dc596a2a", "description-tokenizer/", """
            special_tokens_map.json|2201|5c87151ef0f72a99d1f766a4c418bd2a1f90aaa30a8e22fe5eca9641daebb64f
            spiece.model|791656|d60acb128cf7b7f2536e8f38a5b18a05535c9e14c7a355904270e15b0945ea86
            tokenizer.json|2424064|fe2ebbbbde2985be723e0ce18217853e4020c5e9d35bd07be2c27ab9d3ead57a
            tokenizer_config.json|2539|5d19985330a9123285cc583fc60616d083aa9df7435812b5d8bb3e749f435d56
            """)]),
        Version(aHub, "chatterbox-multilingual", "Chatterbox", "Multilingual, speaks in the voice of a recording", StudioModelKind.SpeechOut, CopyEngine, "safetensors", "ResembleAI/chatterbox", "5bb1f6ee58e50c3b8d408bc82a6d3740c2db6e18", """
            t3_mtl23ls_v2.safetensors|2143989752|b1237586127ce98e7800a68e49938eb5092846862aabcb6e17b2fda7889a6c75
            s3gen.pt|1057165844|9b9ff07e60b20c136e2b1b3d7563a24604e8d2c4c267888d1ee929dd0151d2a3
            ve.pt|5698626|4b16d836bc598509860f6fa068165a8bb5e9ac84f05582dfcf278a5a372879f1
            conds.pt|107374|6552d70568833628ba019c6b03459e77fe71ca197d5c560cef9411bee9d87f4e
            grapheme_mtl_merged_expanded_v1.json|69989|69632f47220a788a52ce2661d096453c5655e9bf25289d89a8d832c46ee07dbf
            Cangjie5_TC.json|1920163|7073fd9de919443ae88e0bd2449917a65fe54898a4413ed1edcc4b67f28bce8c
            """, []),
        Version(aHub, "faster-whisper", "Whisper large v3", "For faster-whisper, listens", StudioModelKind.SpeechIn, ListenEngine, "ctranslate2", "Systran/faster-whisper-large-v3", "edaa852ec7e145841d8ffdb056a99866b5f0a478", """
            model.bin|3087284237|69f74147e3334731bc3a76048724833325d2ec74642fb52620eda87352e3d4f1
            config.json|2394|a9306624f5ec14270a014b647e5c316b6e03a662c369758d1b90697a7b0655b9
            preprocessor_config.json|340|7ccc62c6f2765af1f3b46c00c9b5894426835a05021c8b9c01eecb6dfb542711
            tokenizer.json|2480617|6d8cbd7cd0d8d5815e478dac67b85a26bbe77c1f5e0c6d76d1ce2abc0e5f21ca
            vocabulary.json|1068114|c69260f2ab26d659b7c398f9a2b2b48ed0df16c3b47d7326782fd9cba71690c1
            """, []),
    ];

    private static LocalModelDefinition Version(string aHub, string aModel, string aName, string aVersion, StudioModelKind aKind, string aEngine, string aFormat, string aRepository, string aRevision, string aFiles, LocalModelFile[] aMore) => new()
    {
        ModelId = aModel, ModelName = aName, VersionName = aVersion, Kind = aKind, Engine = aEngine, Format = aFormat, SourceRevision = aRevision, Folder = $"trstudio/voice/{aModel}",
        ListAddress = $"{aHub}/{aRepository}", Files = [.. Files(aHub, aRepository, aRevision, string.Empty, aFiles), .. aMore],
    };

    private static IEnumerable<LocalModelFile> Files(string aHub, string aRepository, string aRevision, string aBelow, string aRows) =>
        aRows.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(static aRow => aRow.Split('|')).Select(aRow => new LocalModelFile
        {
            Role = LocalModelCatalogue.RoleOf(aBelow + aRow[0]), FileName = aBelow + aRow[0], SizeBytes = long.Parse(aRow[1], System.Globalization.CultureInfo.InvariantCulture), Sha256 = aRow[2],
            SourceRevision = aRevision, SourceAddress = $"{aHub}/{aRepository}/resolve/{aRevision}/{aRow[0]}",
        });

    /// <summary>Takes the versions that carry its name, and one from an address or a folder when it has exactly the files the engine reads.</summary>
    private sealed class Claim(string aEngine, StudioModelTask aTask, Func<HashSet<string>, bool> aHasItsFiles) : ILocalModelClaim
    {
        public string Engine => aEngine;

        public IReadOnlyList<StudioModelTask> TasksFor(StudioModelVersion aVersion, string? aLinkSource) =>
            aVersion.Engine == aEngine || (aVersion.Engine.Length == 0 && aHasItsFiles([.. aVersion.Parts.Select(static aPart => aPart.FileName)])) ? [aTask] : [];
    }
}
