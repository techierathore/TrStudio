using System.Text.Json.Serialization;
using TrStudio.Models.Enums;

namespace TrStudio.Models.Contracts;

/// <summary>One picture, clip or recording of a request, from the user's own library.</summary>
public sealed record StudioAssetReference
{
    /// <summary>The library asset.</summary>
    public Guid AssetId { get; set; }

    /// <summary>What it is for.</summary>
    public StudioReferenceRole Role { get; set; }

    /// <summary>The SHA-256 of the bytes that were checked; when given, other bytes are refused.</summary>
    public string? Sha256 { get; set; }

    /// <summary>The character it belongs to.</summary>
    public Guid? CharacterId { get; set; }

    /// <summary>The real person whose face or voice it is; null for an invented one. The server checks the consent itself.</summary>
    public string? PersonName { get; set; }
}

/// <summary>An adapter used with a version.</summary>
/// <param name="VersionId">The adapter's own version id.</param>
/// <param name="Strength">How strongly it counts, 1 is as made.</param>
public sealed record StudioAdapterUse(string VersionId, double Strength);

/// <summary>The settings of a generation. Null means the version's own default; the result says what was used.</summary>
public sealed record StudioGenerationSettings
{
    /// <summary>The width in pixels.</summary>
    public int? Width { get; set; }

    /// <summary>The height in pixels.</summary>
    public int? Height { get; set; }

    /// <summary>The length in seconds.</summary>
    public double? Seconds { get; set; }

    /// <summary>Frames in a second.</summary>
    public double? FramesPerSecond { get; set; }

    /// <summary>The steps.</summary>
    public int? Steps { get; set; }

    /// <summary>How closely the words are followed.</summary>
    public double? Guidance { get; set; }

    /// <summary>How much of the source may change, 0 to 1.</summary>
    public double? Change { get; set; }

    /// <summary>What must not be in the result.</summary>
    public string? NegativePrompt { get; set; }

    /// <summary>Whether the clip gets sound. False asks for a silent clip.</summary>
    public bool? WithSound { get; set; }

    /// <summary>The adapters, in order.</summary>
    public List<StudioAdapterUse> Adapters { get; set; } = [];

    /// <summary>Settings only this version has, by the key in its list of settings.</summary>
    public Dictionary<string, string> Extra { get; set; } = [];
}

/// <summary>One picture, clip, voice line, piece of music, 3D object or adapter to make on this Mac.</summary>
public sealed record StudioGenerationRequest
{
    /// <summary>The sender's own id for this click; the same id sent again returns the same job.</summary>
    public Guid RequestId { get; set; } = Guid.NewGuid();

    /// <summary>The work.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<GenerationTaskType>))]
    public GenerationTaskType Task { get; set; }

    /// <summary>The exact version. No other version is ever used in its place.</summary>
    public string ModelVersionId { get; set; } = string.Empty;

    /// <summary>The words.</summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>The references, in order: the first is Picture 1.</summary>
    public List<StudioAssetReference> References { get; set; } = [];

    /// <summary>The seed; null picks one, and the result says which.</summary>
    public long? Seed { get; set; }

    /// <summary>The settings.</summary>
    public StudioGenerationSettings Settings { get; set; } = new();

    /// <summary>What the screens call it while it waits.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>The project the result goes to.</summary>
    public Guid? ProjectId { get; set; }
}

/// <summary>One setting that would not be used as asked.</summary>
/// <param name="Key">The setting.</param>
/// <param name="Asked">What was asked.</param>
/// <param name="Used">What would be, or was, used; null when it is left out.</param>
/// <param name="Line">One plain line that says why.</param>
public sealed record StudioSettingDifference(string Key, string Asked, string? Used, string Line);

/// <summary>What would happen with a request. Nothing is loaded, made or downloaded.</summary>
public sealed record StudioGenerationCheck
{
    /// <summary>Whether it can run now.</summary>
    public bool CanRun { get; init; }

    /// <summary>Every reason why not.</summary>
    public IReadOnlyList<StudioError> Problems { get; init; } = [];

    /// <summary>The settings that would be used.</summary>
    public StudioGenerationSettings EffectiveSettings { get; init; } = new();

    /// <summary>Where they differ from what was asked.</summary>
    public IReadOnlyList<StudioSettingDifference> Differences { get; init; } = [];
}

/// <summary>One finished file in the user's library.</summary>
public sealed record StudioResultAsset
{
    /// <summary>The library asset.</summary>
    public Guid AssetId { get; init; }

    /// <summary>image, video, audio or model3d, as the library names kinds.</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>The width in pixels; null when it has none.</summary>
    public int? Width { get; init; }

    /// <summary>The height in pixels; null when it has none.</summary>
    public int? Height { get; init; }

    /// <summary>The length in seconds; null when it has none.</summary>
    public double? Seconds { get; init; }

    /// <summary>Frames in a second; null when it has none.</summary>
    public double? FramesPerSecond { get; init; }

    /// <summary>Whether it has sound.</summary>
    public bool HasSound { get; init; }

    /// <summary>The SHA-256 of the file in lower-case hex.</summary>
    public string? Sha256 { get; init; }
}

/// <summary>What was measured. Null means it was not measured; it never means zero.</summary>
public sealed record StudioMeasurements
{
    /// <summary>The wait for the shared queue, in seconds.</summary>
    public double? WaitSeconds { get; init; }

    /// <summary>Loading the model, in seconds.</summary>
    public double? LoadSeconds { get; init; }

    /// <summary>Making the result, without wait and loading, in seconds.</summary>
    public double? MakeSeconds { get; init; }

    /// <summary>The most memory in use while it was made, in bytes.</summary>
    public long? PeakMemoryBytes { get; init; }

    /// <summary>Whether the model was already loaded.</summary>
    public bool? WasWarm { get; init; }
}

/// <summary>Where a generation stands, and what it made.</summary>
public sealed record StudioGenerationJob
{
    /// <summary>The job.</summary>
    public Guid JobId { get; init; }

    /// <summary>The sender's own id.</summary>
    public Guid RequestId { get; init; }

    /// <summary>The work.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<GenerationTaskType>))]
    public GenerationTaskType Task { get; init; }

    /// <summary>The exact version.</summary>
    public string ModelVersionId { get; init; } = string.Empty;

    /// <summary>What the screens call it.</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>How it stands. Succeeded only with a finished file or a finished adapter.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<JobState>))]
    public JobState State { get; init; }

    /// <summary>The progress from 0 to 100; null when the engine does not say.</summary>
    public int? Progress { get; init; }

    /// <summary>One plain line for the screen.</summary>
    public string Line { get; init; } = string.Empty;

    /// <summary>The place in the shared queue; 0 when it is its turn, null when it does not wait.</summary>
    public int? QueuePlace { get; init; }

    /// <summary>The finished files, in order.</summary>
    public IReadOnlyList<StudioResultAsset> Results { get; init; } = [];

    /// <summary>The version id of an adapter that was made; null for all other work.</summary>
    public string? MadeVersionId { get; init; }

    /// <summary>The seed that was used; null when the engine has none.</summary>
    public long? SeedUsed { get; init; }

    /// <summary>The settings that were used.</summary>
    public StudioGenerationSettings EffectiveSettings { get; init; } = new();

    /// <summary>Where they differ from what was asked.</summary>
    public IReadOnlyList<StudioSettingDifference> Differences { get; init; } = [];

    /// <summary>What was measured.</summary>
    public StudioMeasurements Measurements { get; init; } = new();

    /// <summary>Why it failed or was blocked.</summary>
    public StudioError? Error { get; init; }

    /// <summary>When it was asked for.</summary>
    public DateTime CreatedUtc { get; init; }

    /// <summary>When it ended; null while it runs.</summary>
    public DateTime? EndedUtc { get; init; }

    /// <summary>Whether it has ended.</summary>
    public bool IsOver => State is JobState.Succeeded or JobState.Failed or JobState.Cancelled or JobState.Blocked;
}

/// <summary>A step of a generation: the whole job as it stands then. The last event is the one whose job is over.</summary>
/// <param name="Sequence">The event's number.</param>
/// <param name="Job">The job.</param>
public sealed record StudioGenerationEvent(long Sequence, StudioGenerationJob Job) : IStudioEvent
{
    /// <inheritdoc/>
    public bool IsLast => Job.IsOver;
}

/// <summary>Work that needs a heavy model in memory.</summary>
public sealed record HeavyModelWork
{
    /// <summary>The work, for example the job id.</summary>
    public Guid WorkId { get; init; } = Guid.NewGuid();

    /// <summary>The user it is for.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The version it loads.</summary>
    public string ModelVersionId { get; init; } = string.Empty;

    /// <summary>The memory the version needs; null when not known.</summary>
    public long? NeededBytes { get; init; }

    /// <summary>What the screens call it.</summary>
    public string Label { get; init; } = string.Empty;
}

/// <summary>One entry of the shared queue. Another user's work has no label.</summary>
/// <param name="WorkId">The work.</param>
/// <param name="Label">What the screens call it; null for another user's work.</param>
/// <param name="Place">0 for the work that runs, then 1, 2 and so on.</param>
/// <param name="SinceUtc">Since when it runs or waits.</param>
public sealed record HeavyModelQueueEntry(Guid WorkId, string? Label, int Place, DateTime SinceUtc);
