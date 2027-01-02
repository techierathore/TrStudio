using System.Text.Json.Serialization;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudioUI.Pages.Compare;

// What the screen reads and sends for a comparison of two versions (REQ-UI-217). The engine's own types are in
// TrStudio.Engine.Domain.Compare, which the screens do not reference; WireShapeTests keeps the two alike.

/// <summary>What two versions are asked to make.</summary>
public sealed record LocalComparisonRequest
{
    public Guid RequestId { get; set; } = Guid.NewGuid();

    [JsonConverter(typeof(JsonStringEnumConverter<GenerationTaskType>))]
    public GenerationTaskType Task { get; set; }

    public string VersionA { get; set; } = string.Empty;

    public string VersionB { get; set; } = string.Empty;

    public string Prompt { get; set; } = string.Empty;

    public List<StudioAssetReference> References { get; set; } = [];

    public long? Seed { get; set; }

    public StudioGenerationSettings Settings { get; set; } = new();

    public int Repeats { get; set; } = 1;

    public string? PlanId { get; set; }
}

/// <summary>Asks for a comparison of two results of the library.</summary>
public sealed record LocalSavedRequest
{
    public Guid RequestId { get; set; } = Guid.NewGuid();

    public Guid AssetA { get; set; }

    public Guid AssetB { get; set; }
}

/// <summary>A version as it was when it was compared.</summary>
public sealed record LocalVersionStamp
{
    public string VersionId { get; init; } = string.Empty;

    public string ModelId { get; init; } = string.Empty;

    public string ModelName { get; init; } = string.Empty;

    public string VersionName { get; init; } = string.Empty;

    public string Engine { get; init; } = string.Empty;

    public string Format { get; init; } = string.Empty;

    public string? SourceRevision { get; init; }

    public long? SizeBytes { get; init; }
}

/// <summary>One input or setting, side by side.</summary>
public sealed record ComparedSetting(string Key, string Label, string? Asked, string? A, string? B, bool Differs, string? Line);

/// <summary>What one side would do.</summary>
public sealed record LocalSidePlan
{
    public string Side { get; init; } = string.Empty;

    public LocalVersionStamp Version { get; init; } = new();

    public bool CanRun { get; init; }

    public IReadOnlyList<StudioError> Problems { get; init; } = [];

    public bool TakesSeed { get; init; }

    public StudioGenerationSettings EffectiveSettings { get; init; } = new();
}

/// <summary>What a comparison would do.</summary>
public sealed record LocalComparisonPlan
{
    public string PlanId { get; init; } = string.Empty;

    public bool CanRun { get; init; }

    public IReadOnlyList<StudioError> Problems { get; init; } = [];

    public LocalComparisonRequest Frozen { get; init; } = new();

    public IReadOnlyList<LocalSidePlan> Sides { get; init; } = [];

    public IReadOnlyList<ComparedSetting> Settings { get; init; } = [];

    public int WorkAhead { get; init; }
}

/// <summary>One run of one side.</summary>
public sealed record LocalRunView
{
    public Guid RunId { get; init; }

    public int Number { get; init; }

    public string State { get; init; } = string.Empty;

    public string? Message { get; init; }

    public StudioGenerationJob? Job { get; init; }

    public bool ResultIsHere { get; init; }

    public double? LoggedSeconds { get; init; }

    public DateTime AskedUtc { get; init; }

    public DateTime? EndedUtc { get; init; }
}

/// <summary>The times of one side's finished runs that started the same way; null means not measured.</summary>
public sealed record LocalTimes(string Start, int Runs, int Measured, double? MedianMakeSeconds, double? MedianLoadSeconds, long? PeakMemoryBytes);

/// <summary>One side of a comparison.</summary>
public sealed record LocalSideView
{
    public string Side { get; init; } = string.Empty;

    public LocalVersionStamp Version { get; init; } = new();

    public IReadOnlyList<LocalRunView> Runs { get; init; } = [];

    public IReadOnlyList<LocalTimes> Times { get; init; } = [];

    public bool CanRetry { get; init; }

    public string? Note { get; init; }
}

/// <summary>A kept comparison.</summary>
public sealed record LocalComparisonView
{
    public Guid ComparisonId { get; init; }

    public string Kind { get; init; } = string.Empty;

    public string Source { get; init; } = string.Empty;

    public DateTime CreatedUtc { get; init; }

    public LocalComparisonRequest Inputs { get; init; } = new();

    public IReadOnlyList<ComparedSetting> Settings { get; init; } = [];

    public IReadOnlyList<ComparedSetting> Used { get; init; } = [];

    public IReadOnlyList<string> Mismatches { get; init; } = [];

    public IReadOnlyList<LocalSideView> Sides { get; init; } = [];

    public bool Running { get; init; }

    public string? Choice { get; init; }
}

/// <summary>What the user thinks of the results.</summary>
public sealed record LocalOpinion
{
    public string? Choice { get; set; }

    public string? NoteA { get; set; }

    public string? NoteB { get; set; }
}

/// <summary>One line of the saved comparisons.</summary>
public sealed record LocalComparisonItem
{
    public Guid ComparisonId { get; init; }

    public DateTime CreatedUtc { get; init; }

    public string Source { get; init; } = string.Empty;

    public string Prompt { get; init; } = string.Empty;

    public string NameA { get; init; } = string.Empty;

    public string NameB { get; init; } = string.Empty;

    public int Made { get; init; }

    public int Asked { get; init; }

    public bool Running { get; init; }

    public string? Choice { get; init; }
}
