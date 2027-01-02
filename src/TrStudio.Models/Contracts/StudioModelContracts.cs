using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;

namespace TrStudio.Models.Contracts;

/// <summary>What a model version is for on the Models screen.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioModelKind>))]
public enum StudioModelKind
{
    /// <summary>Not known.</summary>
    Unknown,

    /// <summary>Text for Chat.</summary>
    Text,

    /// <summary>Pictures.</summary>
    Picture,

    /// <summary>Video.</summary>
    Video,

    /// <summary>Speech from text.</summary>
    SpeechOut,

    /// <summary>Text from speech.</summary>
    SpeechIn,

    /// <summary>A small file that changes another model's look or subject.</summary>
    Adapter,

    /// <summary>Music.</summary>
    Music,

    /// <summary>3D objects.</summary>
    ThreeD,
}

/// <summary>What stands on this Mac for a version.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioModelReadiness>))]
public enum StudioModelReadiness
{
    /// <summary>Files are here, but the app cannot tell what they are or whether they are whole.</summary>
    Unknown,

    /// <summary>Nothing is here; it can be downloaded.</summary>
    Available,

    /// <summary>Some parts are missing or not whole.</summary>
    Incomplete,

    /// <summary>The files are here, and this app has no engine that runs them.</summary>
    Incompatible,

    /// <summary>Every part is here with the size and digest its list gives, and an engine in this app takes them.</summary>
    Verified,
}

/// <summary>Whether a version fits this Mac's memory.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioFit>))]
public enum StudioFit
{
    /// <summary>Not known.</summary>
    Unknown,

    /// <summary>It fits.</summary>
    Fits,

    /// <summary>It fits when nothing else large is loaded.</summary>
    Tight,

    /// <summary>It does not fit.</summary>
    TooLarge,
}

/// <summary>Who keeps a version's files.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioModelKeeper>))]
public enum StudioModelKeeper
{
    /// <summary>Nobody; nothing is here.</summary>
    None,

    /// <summary>TrStudio downloaded them and may remove them.</summary>
    TrStudio,

    /// <summary>Another program or the user keeps them; TrStudio only reads them and never changes or removes them.</summary>
    Linked,
}

/// <summary>What a picture, clip or recording is for in a request. The order of references is the order of the list.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioReferenceRole>))]
public enum StudioReferenceRole
{
    /// <summary>A subject or a look to follow. It is not promised to become a frame.</summary>
    Reference,

    /// <summary>The picture to edit, enlarge or cut out.</summary>
    SourcePicture,

    /// <summary>White where the picture is to change.</summary>
    Mask,

    /// <summary>The exact first frame.</summary>
    FirstFrame,

    /// <summary>The exact last frame.</summary>
    LastFrame,

    /// <summary>The clip to edit or to make longer.</summary>
    SourceClip,

    /// <summary>The clip whose movement is followed.</summary>
    MotionClip,

    /// <summary>A recording whose voice is followed.</summary>
    VoiceSample,

    /// <summary>The sound the clip gets, or the speech a face follows.</summary>
    Soundtrack,

    /// <summary>One picture of a set an adapter learns from.</summary>
    TrainingPicture,
}

/// <summary>One input a version takes for a task.</summary>
/// <param name="Role">What it is for.</param>
/// <param name="Minimum">The fewest.</param>
/// <param name="Maximum">The most.</param>
public sealed record StudioModelInput(StudioReferenceRole Role, int Minimum, int Maximum);

/// <summary>What a version can do, and what it takes for it.</summary>
public sealed record StudioModelTask
{
    /// <summary>The work.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<GenerationTaskType>))]
    public GenerationTaskType Task { get; init; }

    /// <summary>The inputs besides the words; a role that is not here is not taken.</summary>
    public IReadOnlyList<StudioModelInput> Inputs { get; init; } = [];

    /// <summary>Whether it takes words.</summary>
    public bool TakesPrompt { get; init; }

    /// <summary>Whether a seed makes the same result again.</summary>
    public bool TakesSeed { get; init; }

    /// <summary>Whether the result can have sound.</summary>
    public bool MakesSound { get; init; }

    /// <summary>The settings it takes, by the key names of <see cref="StudioGenerationSettings"/>; the screens draw them from this list.</summary>
    public IReadOnlyList<ModelParamSpec> Settings { get; init; } = [];

    /// <summary>True only after a real result was made with this version on this Mac.</summary>
    public bool Proven { get; init; }
}

/// <summary>One file, or one set of shards, of a version.</summary>
public sealed record StudioModelPart
{
    /// <summary>The part's id; two versions that share a file name the same id.</summary>
    public string PartId { get; init; } = string.Empty;

    /// <summary>What it does: transformer, text-encoder, picture-decoder, sound-decoder, projector, tokenizer, adapter, weights.</summary>
    public string Role { get; init; } = string.Empty;

    /// <summary>The path below the version's folder.</summary>
    public string FileName { get; init; } = string.Empty;

    /// <summary>The address it is downloaded from without a key in it; null for a file that was only found here.</summary>
    public string? SourceAddress { get; init; }

    /// <summary>The pinned revision at the source; null when not known.</summary>
    public string? SourceRevision { get; init; }

    /// <summary>The size in bytes; null when not known.</summary>
    public long? SizeBytes { get; init; }

    /// <summary>The bytes that are here.</summary>
    public long BytesHere { get; init; }

    /// <summary>The expected SHA-256 in lower-case hex; null when the source gives none.</summary>
    public string? Sha256 { get; init; }

    /// <summary>The SHA-256 the file was found to have when it was read through here; null until then, and again when the file was changed since.</summary>
    public string? FoundSha256 { get; init; }

    /// <summary>Where the file is on this Mac; null when it is not here.</summary>
    public string? LocalPath { get; init; }

    /// <summary>Whether another version uses the same file.</summary>
    public bool IsShared { get; init; }
}

/// <summary>Whether a version fits this Mac.</summary>
/// <param name="Fit">The answer.</param>
/// <param name="NeededBytes">The memory it needs; null when not known.</param>
/// <param name="UsableBytes">The memory this Mac can give; null when not known.</param>
/// <param name="Line">One plain line for the screen.</param>
public sealed record StudioMemoryFit(StudioFit Fit, long? NeededBytes, long? UsableBytes, string Line);

/// <summary>One exact version of a model. Other files, or another revision, make another version with another id.</summary>
public sealed record StudioModelVersion
{
    /// <summary>The id, from <see cref="StudioModelVersionId.Create"/>. It never changes and is never used for other files.</summary>
    public string VersionId { get; init; } = string.Empty;

    /// <summary>The model the version belongs to, for example minimax-h3 or ltx-2.5.</summary>
    public string ModelId { get; init; } = string.Empty;

    /// <summary>The model's name.</summary>
    public string ModelName { get; init; } = string.Empty;

    /// <summary>The version's name, for example "Distilled, Q8".</summary>
    public string VersionName { get; init; } = string.Empty;

    /// <summary>What it is for.</summary>
    public StudioModelKind Kind { get; init; }

    /// <summary>The engine that runs it; empty when this app has none.</summary>
    public string Engine { get; init; } = string.Empty;

    /// <summary>The file format, for example gguf, safetensors or onnx.</summary>
    public string Format { get; init; } = string.Empty;

    /// <summary>The pinned revision at the source; null when not known.</summary>
    public string? SourceRevision { get; init; }

    /// <summary>Its files.</summary>
    public IReadOnlyList<StudioModelPart> Parts { get; init; } = [];

    /// <summary>The ids of its parts, in the order of <see cref="Parts"/>.</summary>
    public IReadOnlyList<string> PartIds => Parts.Select(aPart => aPart.PartId).ToArray();

    /// <summary>The size of all parts; null when a part's size is not known.</summary>
    public long? SizeBytes { get; init; }

    /// <summary>What is still to download; null when not known. A shared part that is here counts as here.</summary>
    public long? BytesLeft { get; init; }

    /// <summary>What it can do in this app; empty when it cannot run here.</summary>
    public IReadOnlyList<StudioModelTask> Tasks { get; init; } = [];

    /// <summary>Whether something in this app uses it: an engine runs it, or it is an adapter of a model that is known. What nothing uses is not offered for download.</summary>
    public bool CanRun { get; init; }

    /// <summary>Whether it fits this Mac.</summary>
    public StudioMemoryFit MemoryFit { get; init; } = new(StudioFit.Unknown, null, null, string.Empty);

    /// <summary>What stands on this Mac.</summary>
    public StudioModelReadiness Readiness { get; init; }

    /// <summary>One plain line that says why, and what is missing.</summary>
    public string ReadinessLine { get; init; } = string.Empty;

    /// <summary>Who keeps the files.</summary>
    public StudioModelKeeper Keeper { get; init; }

    /// <summary>True for the user's own files in the model folder that no list names. They cannot be compared with anything, so the version is never verified.</summary>
    public bool IsOwnFile { get; init; }

    /// <summary>Whether the user said yes to use such files as they are. It counts for the bytes that were read then, and no longer when a file was changed.</summary>
    public bool IsAccepted { get; init; }
}

/// <summary>Makes the id of a version from what the version is.</summary>
public static class StudioModelVersionId
{
    /// <summary>
    /// The id: <c>{model}--{twelve hex signs}</c>, lower case, safe in an address. The signs come from the engine, the format and every
    /// part's role, name, size, revision and digest; the order of the parts, the folder and what has been downloaded do not count.
    /// </summary>
    /// <param name="aModelId">The model's id: a to z, 0 to 9, dot and hyphen.</param>
    /// <param name="aEngine">The engine; empty when there is none.</param>
    /// <param name="aFormat">The file format.</param>
    /// <param name="aParts">The parts.</param>
    /// <returns>The id.</returns>
    public static string Create(string aModelId, string aEngine, string aFormat, IEnumerable<StudioModelPart> aParts)
    {
        if (string.IsNullOrEmpty(aModelId) || !aModelId.All(aSign => aSign is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '-'))
        {
            throw new ArgumentException("A model id has only a to z, 0 to 9, dot and hyphen.", nameof(aModelId));
        }

        var vLines = aParts
            .Select(aPart => string.Join('\t', aPart.Role, aPart.FileName, aPart.SizeBytes?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?",
                aPart.SourceRevision ?? "?", aPart.Sha256?.ToLowerInvariant() ?? "?"))
            .Order(StringComparer.Ordinal);
        var vText = string.Join('\n', new[] { aEngine, aFormat }.Concat(vLines));
        return $"{aModelId}--{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(vText)))[..12]}";
    }
}

/// <summary>Everything the Models screen shows. Reading it never uses the network.</summary>
public sealed record StudioModelCatalogue
{
    /// <summary>The versions, here and available.</summary>
    public IReadOnlyList<StudioModelVersion> Versions { get; init; } = [];

    /// <summary>How many of them come from the app's built-in list.</summary>
    public int BuiltIn { get; init; }

    /// <summary>The disk space of all versions here, each shared file counted once.</summary>
    public long DiskBytes { get; init; }

    /// <summary>When the disk was read.</summary>
    public DateTime ReadUtc { get; init; }
}

/// <summary>Asks what is at an address, before anything is downloaded.</summary>
public sealed record StudioModelInspectRequest
{
    /// <summary>A Hugging Face or Civitai address the user typed. Only this makes the app ask the network.</summary>
    public string? Address { get; set; }
}

/// <summary>What was found at an address. Nothing was downloaded.</summary>
/// <param name="Versions">The versions found.</param>
/// <param name="Line">One plain line for the screen.</param>
public sealed record StudioModelInspection(IReadOnlyList<StudioModelVersion> Versions, string Line);

/// <summary>How a download stands.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioTransferState>))]
public enum StudioTransferState
{
    /// <summary>It waits for its turn.</summary>
    Waiting,

    /// <summary>It downloads.</summary>
    Downloading,

    /// <summary>It compares the files with their digests.</summary>
    Checking,

    /// <summary>It was stopped by the user; what is here is kept for resume.</summary>
    Cancelled,

    /// <summary>It failed; what is here is kept for resume.</summary>
    Failed,

    /// <summary>Every part is here and checked.</summary>
    Completed,
}

/// <summary>A download of one version.</summary>
public sealed record StudioModelTransfer
{
    /// <summary>The download.</summary>
    public Guid TransferId { get; init; }

    /// <summary>The version.</summary>
    public string VersionId { get; init; } = string.Empty;

    /// <summary>How it stands.</summary>
    public StudioTransferState State { get; init; }

    /// <summary>The bytes that are here.</summary>
    public long BytesHere { get; init; }

    /// <summary>What is still to download; null when not known.</summary>
    public long? BytesLeft { get; init; }

    /// <summary>The bytes that came over the network since the last start or resume.</summary>
    public long BytesFetched { get; init; }

    /// <summary>One plain line for the screen.</summary>
    public string Line { get; init; } = string.Empty;

    /// <summary>Why it failed.</summary>
    public StudioError? Error { get; init; }
}

/// <summary>What removing a version would do. Making it removes nothing.</summary>
public sealed record StudioModelRemovalPreview
{
    /// <summary>The preview to confirm.</summary>
    public Guid PreviewId { get; init; }

    /// <summary>The version.</summary>
    public string VersionId { get; init; } = string.Empty;

    /// <summary>The files that would go.</summary>
    public IReadOnlyList<StudioModelPart> Removes { get; init; } = [];

    /// <summary>The files that stay, because another version uses them or TrStudio does not keep them.</summary>
    public IReadOnlyList<StudioModelPart> Keeps { get; init; } = [];

    /// <summary>The disk space that comes free when the undo time is over.</summary>
    public long BytesFreed { get; init; }

    /// <summary>Why it cannot be removed; null when it can.</summary>
    public StudioError? Refusal { get; init; }

    /// <summary>After this the preview no longer counts.</summary>
    public DateTime ExpiresUtc { get; init; }
}

/// <summary>A version that was removed and can still come back.</summary>
public sealed record StudioModelRemoval
{
    /// <summary>The removal to undo.</summary>
    public Guid RemovalId { get; init; }

    /// <summary>The version.</summary>
    public string VersionId { get; init; } = string.Empty;

    /// <summary>When it was removed.</summary>
    public DateTime RemovedUtc { get; init; }

    /// <summary>Until when it can come back; null means until the user empties it.</summary>
    public DateTime? UndoUntilUtc { get; init; }
}
