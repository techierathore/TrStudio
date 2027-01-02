using System.Text.RegularExpressions;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>A file as a folder or a source lists it, before it is known which version it belongs to.</summary>
/// <param name="Path">The path below the folder or the repository, with forward slashes.</param>
/// <param name="Size">The size; null when not known.</param>
/// <param name="Sha256">The digest the source gives.</param>
/// <param name="GitOid">The git object id the source gives for a small file.</param>
/// <param name="Architecture">The architecture the file's head names.</param>
/// <param name="Address">Where it is downloaded from.</param>
public sealed record ListedFile(string Path, long? Size, string? Sha256 = null, string? GitOid = null, string? Architecture = null, string? Address = null);

/// <summary>
/// Puts files together that are one version: a folder with its own index, a set of shards, a GGUF with its projector, or one file alone
/// (REQ-UI-215). What it cannot place keeps the kind Unknown; it never guesses that something can run.
/// </summary>
internal static partial class LocalModelGrouper
{
    /// <summary>Groups files into versions.</summary>
    /// <param name="aFiles">The files.</param>
    /// <param name="aName">The folder's or the repository's name, for versions that have none of their own.</param>
    /// <param name="aRevision">The pinned revision.</param>
    /// <param name="aAllText">Whether everything here is a text model, as in LM Studio and Ollama.</param>
    /// <returns>The versions, without folder and engine.</returns>
    public static IReadOnlyList<LocalModelDefinition> Group(IReadOnlyList<ListedFile> aFiles, string aName, string? aRevision, bool aAllText = false)
    {
        var vFound = new List<LocalModelDefinition>();
        var vLeft = aFiles.Where(aFile => ModelSearchParser.IsModelFile(aFile.Path) || IsCompanion(aFile.Path)).ToList();

        // A folder that carries an index of its parts is one version, with everything below it.
        foreach (var vRoot in vLeft.Where(aFile => Leaf(aFile.Path) == "model_index.json").Select(aFile => Folder(aFile.Path)).OrderBy(aFolder => aFolder.Length).ToList())
        {
            var vParts = vLeft.Where(aFile => IsBelow(aFile.Path, vRoot)).ToList();
            if (vParts.Exists(aFile => ModelSearchParser.IsModelFile(aFile.Path)))
            {
                vFound.Add(Version(vParts, vRoot.Length == 0 ? aName : vRoot.Split('/')[^1], vRoot.Length == 0 ? aName : $"{aName}/{vRoot}", aRevision, aAllText));
                vLeft.RemoveAll(vParts.Contains);
            }
        }

        foreach (var vFolder in vLeft.GroupBy(aFile => Folder(aFile.Path)))
        {
            var vWeights = vFolder.Where(aFile => ModelSearchParser.IsModelFile(aFile.Path)).ToList();
            var vNames = vFolder.Key.Length == 0 ? aName : vFolder.Key.Split('/')[^1];
            var vHint = $"{aName}/{vFolder.Key}";
            var vProjectors = vWeights.Where(aFile => aFile.Architecture == "clip" || Leaf(aFile.Path).StartsWith("mmproj", StringComparison.OrdinalIgnoreCase)).ToList();
            var vGguf = vWeights.Except(vProjectors).Where(aFile => aFile.Path.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var vSet in vGguf.GroupBy(aFile => Shard().Replace(aFile.Path, string.Empty)))
            {
                vFound.Add(Version([.. WithMissingShards([.. vSet]), .. vProjectors], Path.GetFileNameWithoutExtension(Leaf(vSet.Key)), vHint, aRevision, aAllText));
            }

            var vOthers = vWeights.Except(vGguf).Except(vProjectors).ToList();
            var vHasConfig = vFolder.Any(aFile => Leaf(aFile.Path) is "config.json" or "split_model.json" or "genai_config.json" || aFile.Path.EndsWith(".index.json", StringComparison.OrdinalIgnoreCase));
            if (vHasConfig && vOthers.Count > 0)
            {
                vFound.Add(Version([.. WithMissingShards(vOthers), .. vFolder.Where(aFile => !ModelSearchParser.IsModelFile(aFile.Path))], vNames, vHint, aRevision, aAllText || vFolder.Any(aFile => Leaf(aFile.Path) == "genai_config.json")));
            }
            else
            {
                foreach (var vSet in vOthers.GroupBy(aFile => Shard().Replace(aFile.Path, string.Empty)))
                {
                    vFound.Add(Version(WithMissingShards([.. vSet]), Path.GetFileNameWithoutExtension(Leaf(vSet.Key)), vHint, aRevision, aAllText));
                }
            }
        }

        return vFound;
    }

    /// <summary>What a name says a file is for; Unknown when it says nothing.</summary>
    public static StudioModelKind KindOf(string aText, string? aArchitecture = null)
    {
        var vText = aText.ToLowerInvariant();
        return aArchitecture switch
        {
            "flux" or "sd1" or "sd2" or "sd3" or "sdxl" or "qwen_image" or "lumina2" or "hidream" => StudioModelKind.Picture,
            "ltxv" or "wan" or "hunyuan-video" or "hyvid" or "cosmos" or "mochi" => StudioModelKind.Video,
            "t5" or "t5encoder" or "clip" => StudioModelKind.Unknown,
            { Length: > 0 } => StudioModelKind.Text,
            _ => EncoderName().IsMatch(vText) ? StudioModelKind.Unknown
                : AdapterName().IsMatch(vText) ? StudioModelKind.Adapter
                : ThreeDName().IsMatch(vText) ? StudioModelKind.ThreeD
                : VideoName().IsMatch(vText) ? StudioModelKind.Video
                : MusicName().IsMatch(vText) ? StudioModelKind.Music
                : HearingName().IsMatch(vText) ? StudioModelKind.SpeechIn
                : SpeakingName().IsMatch(vText) ? StudioModelKind.SpeechOut
                : PictureName().IsMatch(vText) ? StudioModelKind.Picture
                : StudioModelKind.Unknown,
        };
    }

    /// <summary>The model's id from its name; every LTX and MiniMax H3 file goes to its own family, so each has one list of versions.</summary>
    public static string ModelIdOf(string aText, string aName)
    {
        var vText = aText.ToLowerInvariant();
        var vLtx = LtxName().Match(vText);
        if (vLtx.Success)
        {
            return vLtx.Groups[1].Success && !vText.Contains("ltxv-", StringComparison.Ordinal) && !vText.Contains("ltx-video", StringComparison.Ordinal) ? $"ltx-{vLtx.Groups[1].Value}" : "ltx-video";
        }

        if (H3Name().IsMatch(vText))
        {
            return "minimax-h3";
        }

        var vSlug = NotSlug().Replace(aName.ToLowerInvariant(), "-").Trim('-', '.');
        return vSlug.Length == 0 ? "model" : vSlug;
    }

    private static LocalModelDefinition Version(IReadOnlyList<ListedFile> aFiles, string aName, string aHint, string? aRevision, bool aAllText)
    {
        var vWeights = aFiles.Where(aFile => ModelSearchParser.IsModelFile(aFile.Path)).ToList();
        var vMain = vWeights.Find(aFile => LocalModelCatalogue.RoleOf(aFile.Path) == "transformer") ?? vWeights[0];
        var vText = vWeights.Count > 1 && vMain.Architecture is null ? $"{aHint}/{aName}" : $"{aHint}/{aName}/{vMain.Path}";
        var vKind = aAllText ? StudioModelKind.Text : KindOf(vText, vMain.Architecture);
        var vQuant = QuantName().Match(aName);
        return new LocalModelDefinition
        {
            ModelId = ModelIdOf(vText, aName), ModelName = aName, VersionName = vQuant.Success ? vQuant.Value.Trim('-', '_', '.') : "As found", Kind = vKind,
            Format = Path.GetExtension(vMain.Path).TrimStart('.').ToLowerInvariant(), SourceRevision = aRevision,
            Files =
            [
                .. aFiles.Select(aFile => new LocalModelFile
                {
                    Role = vKind == StudioModelKind.Adapter && ModelSearchParser.IsModelFile(aFile.Path) ? "adapter" : aFile.Architecture == "clip" ? "projector" : LocalModelCatalogue.RoleOf(aFile.Path),
                    FileName = aFile.Path, SizeBytes = aFile.Size, Sha256 = aFile.Sha256?.ToLowerInvariant(), GitOid = aFile.GitOid, SourceAddress = aFile.Address, SourceRevision = aRevision,
                }),
            ],
        };
    }

    /// <summary>Adds the shards a set names but does not hold, with no size, so the version is incomplete and says which are missing.</summary>
    private static IReadOnlyList<ListedFile> WithMissingShards(IReadOnlyList<ListedFile> aSet)
    {
        var vAll = aSet.ToList();
        foreach (var vShard in aSet.Select(aFile => (aFile.Path, Match: Shard().Match(aFile.Path))).Where(aFile => aFile.Match.Success).DistinctBy(aFile => Shard().Replace(aFile.Path, string.Empty)))
        {
            var vCount = Math.Min(int.Parse(vShard.Match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), 500);
            for (var vNumber = 1; vNumber <= vCount; vNumber++)
            {
                var vPath = Shard().Replace(vShard.Path, $"-{vNumber.ToString(new string('0', vShard.Match.Groups[1].Length), System.Globalization.CultureInfo.InvariantCulture)}-of-{vShard.Match.Groups[2].Value}");
                if (!vAll.Exists(aFile => aFile.Path == vPath))
                {
                    vAll.Add(new ListedFile(vPath, null));
                }
            }
        }

        return vAll;
    }

    private static bool IsCompanion(string aPath)
    {
        var vLeaf = Leaf(aPath);
        return !vLeaf.StartsWith('.') && !vLeaf.StartsWith("README", StringComparison.OrdinalIgnoreCase)
            && (vLeaf.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || vLeaf.EndsWith(".onnx.data", StringComparison.OrdinalIgnoreCase) || vLeaf.EndsWith(".onnx_data", StringComparison.OrdinalIgnoreCase) || vLeaf is "merges.txt" or "vocab.txt" or "config.yaml" || vLeaf.EndsWith(".model", StringComparison.OrdinalIgnoreCase) || vLeaf.EndsWith(".jinja", StringComparison.OrdinalIgnoreCase));
    }

    private static string Leaf(string aPath) => aPath[(aPath.LastIndexOf('/') + 1)..];

    private static string Folder(string aPath) => aPath.LastIndexOf('/') is >= 0 and var vAt ? aPath[..vAt] : string.Empty;

    private static bool IsBelow(string aPath, string aFolder) => aFolder.Length == 0 || aPath.StartsWith(aFolder + "/", StringComparison.Ordinal);

    [GeneratedRegex(@"-(\d{5})-of-(\d{5})")]
    private static partial Regex Shard();

    [GeneratedRegex(@"ltx[-_ ]?v?(?:ideo)?[-_ /]?(\d\.\d)?")]
    private static partial Regex LtxName();

    [GeneratedRegex(@"minimax[-_ ]?h3|(^|[/_-])h3([/_.-]|$)")]
    private static partial Regex H3Name();

    [GeneratedRegex("[^a-z0-9.]+")]
    private static partial Regex NotSlug();

    [GeneratedRegex(@"[-_.](q\d(_k)?(_[smlx]+|_\d)?|iq\d\w*|fp(4|8|16|32)\w*|bf16|int(4|8)|\dbit|\d-bit)", RegexOptions.IgnoreCase)]
    private static partial Regex QuantName();

    [GeneratedRegex(@"text_encoders?/|(^|[/_-])(t5xxl|umt5|clip_[glh])|(^|/)(vae|clip|text_encoders|clip_vision)/")]
    private static partial Regex EncoderName();

    [GeneratedRegex("lora|lycoris|locon")]
    private static partial Regex AdapterName();

    [GeneratedRegex("ltx|minimax[-_ ]?h3|(^|[/_-])wan[-_ ]?\\d|hunyuan[-_ ]?video|cogvideo|mochi")]
    private static partial Regex VideoName();

    [GeneratedRegex("trellis|hunyuan3d|triposr|stable-fast-3d|sf3d")]
    private static partial Regex ThreeDName();

    [GeneratedRegex("ace[-_ ]?step|musicgen|stable-audio")]
    private static partial Regex MusicName();

    [GeneratedRegex("whisper|parakeet|moonshine")]
    private static partial Regex HearingName();

    [GeneratedRegex("kokoro|parler|xtts|(^|[/_-])tts|f5-tts|chatterbox|orpheus|piper|cosyvoice")]
    private static partial Regex SpeakingName();

    [GeneratedRegex("flux|klein|sdxl|sd[-_]?(turbo|xl|3|1)|stable-diffusion|juggernaut|realvis|qwen[-_]image|z-image")]
    private static partial Regex PictureName();
}
