using System.Text.Json.Serialization;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudio.Engine.Domain.Compare;

/// <summary>The two sides of a comparison of versions.</summary>
public static class LocalSides
{
    /// <summary>The first version.</summary>
    public const string A = "A";

    /// <summary>The second version.</summary>
    public const string B = "B";

    /// <summary>Both, in the order they are made.</summary>
    public static IReadOnlyList<string> All { get; } = [A, B];
}

/// <summary>Where the results of a comparison come from.</summary>
public static class LocalComparisonSources
{
    /// <summary>They were made for this comparison and measured while they were made.</summary>
    public const string Runs = "Runs";

    /// <summary>They were in the library already.</summary>
    public const string SavedResults = "SavedResults";
}

/// <summary>How one run stands.</summary>
public static class LocalRunStates
{
    /// <summary>It is not asked for yet.</summary>
    public const string Waiting = "Waiting";

    /// <summary>It waits in the shared queue.</summary>
    public const string Queued = "Queued";

    /// <summary>It is being made.</summary>
    public const string Running = "Running";

    /// <summary>There is a result.</summary>
    public const string Succeeded = "Succeeded";

    /// <summary>It failed.</summary>
    public const string Failed = "Failed";

    /// <summary>The user stopped it.</summary>
    public const string Cancelled = "Cancelled";

    /// <summary>The app closed before it ended.</summary>
    public const string Interrupted = "Interrupted";

    /// <summary>Whether a run has ended.</summary>
    /// <param name="aState">The state.</param>
    public static bool IsOver(string aState) => aState is Succeeded or Failed or Cancelled or Interrupted;
}

/// <summary>What two versions are asked to make. Everything but the version is the same for both sides (BRD-383).</summary>
public sealed record LocalComparisonRequest
{
    /// <summary>The sender's own id for this click; the same id sent again returns the same comparison.</summary>
    public Guid RequestId { get; set; } = Guid.NewGuid();

    /// <summary>The work.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter<GenerationTaskType>))]
    public GenerationTaskType Task { get; set; }

    /// <summary>The exact version of side A.</summary>
    public string VersionA { get; set; } = string.Empty;

    /// <summary>The exact version of side B.</summary>
    public string VersionB { get; set; } = string.Empty;

    /// <summary>The words.</summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>The references, in order. The check fills in the digest of each, so other bytes are refused later.</summary>
    public List<StudioAssetReference> References { get; set; } = [];

    /// <summary>The seed; the check picks one when it is empty and a version takes one.</summary>
    public long? Seed { get; set; }

    /// <summary>The settings that are asked of both.</summary>
    public StudioGenerationSettings Settings { get; set; } = new();

    /// <summary>How many times each version makes it, 1 to 5.</summary>
    public int Repeats { get; set; } = 1;

    /// <summary>The plan the user saw; a start without it, or with an older one, is refused.</summary>
    public string? PlanId { get; set; }
}

/// <summary>Asks for a comparison of two results that are in the library already.</summary>
public sealed record LocalSavedRequest
{
    /// <summary>The sender's own id for this click.</summary>
    public Guid RequestId { get; set; } = Guid.NewGuid();

    /// <summary>The result of side A.</summary>
    public Guid AssetA { get; set; }

    /// <summary>The result of side B.</summary>
    public Guid AssetB { get; set; }
}

/// <summary>What a version was when it was compared. It is kept with the comparison, so a removed version still has its name.</summary>
public sealed record LocalVersionStamp
{
    /// <summary>The exact version; empty when a saved result does not say.</summary>
    public string VersionId { get; init; } = string.Empty;

    /// <summary>The model's id.</summary>
    public string ModelId { get; init; } = string.Empty;

    /// <summary>The model's name.</summary>
    public string ModelName { get; init; } = string.Empty;

    /// <summary>The version's name.</summary>
    public string VersionName { get; init; } = string.Empty;

    /// <summary>The engine.</summary>
    public string Engine { get; init; } = string.Empty;

    /// <summary>The file format.</summary>
    public string Format { get; init; } = string.Empty;

    /// <summary>The pinned revision; null when not known.</summary>
    public string? SourceRevision { get; init; }

    /// <summary>The size of its files; null when not known.</summary>
    public long? SizeBytes { get; init; }
}

/// <summary>One input or setting, side by side.</summary>
/// <param name="Key">The setting.</param>
/// <param name="Label">Its name on the screen.</param>
/// <param name="Asked">What was asked; null when nothing was.</param>
/// <param name="A">What side A uses; null when it leaves it out or it is not known.</param>
/// <param name="B">What side B uses; null when it leaves it out or it is not known.</param>
/// <param name="Differs">Whether the two sides do not use the same.</param>
/// <param name="Line">Why a side uses something else than was asked; null when both do as asked.</param>
public sealed record ComparedSetting(string Key, string Label, string? Asked, string? A, string? B, bool Differs, string? Line);

/// <summary>What one side would do.</summary>
public sealed record LocalSidePlan
{
    /// <summary>A or B.</summary>
    public string Side { get; init; } = string.Empty;

    /// <summary>The version.</summary>
    public LocalVersionStamp Version { get; init; } = new();

    /// <summary>Whether it can run now.</summary>
    public bool CanRun { get; init; }

    /// <summary>Every reason why not.</summary>
    public IReadOnlyList<StudioError> Problems { get; init; } = [];

    /// <summary>Whether it takes the seed.</summary>
    public bool TakesSeed { get; init; }

    /// <summary>The settings it would use.</summary>
    public StudioGenerationSettings EffectiveSettings { get; init; } = new();
}

/// <summary>What a comparison would do. Making the plan loads, makes, downloads and sends nothing.</summary>
public sealed record LocalComparisonPlan
{
    /// <summary>The plan; it changes when an input or a setting that would be used changes.</summary>
    public string PlanId { get; init; } = string.Empty;

    /// <summary>Whether both sides can run.</summary>
    public bool CanRun { get; init; }

    /// <summary>What is wrong with the request itself.</summary>
    public IReadOnlyList<StudioError> Problems { get; init; } = [];

    /// <summary>The inputs as they are frozen: the seed and the digests are filled in. This is what to start.</summary>
    public LocalComparisonRequest Frozen { get; init; } = new();

    /// <summary>The two sides.</summary>
    public IReadOnlyList<LocalSidePlan> Sides { get; init; } = [];

    /// <summary>The settings side by side.</summary>
    public IReadOnlyList<ComparedSetting> Settings { get; init; } = [];

    /// <summary>How much other heavy work runs or waits now.</summary>
    public int WorkAhead { get; init; }
}

/// <summary>One run of one side.</summary>
public sealed record LocalRunView
{
    /// <summary>The run.</summary>
    public Guid RunId { get; init; }

    /// <summary>1, 2, 3 and so on in its side.</summary>
    public int Number { get; init; }

    /// <summary>One of <see cref="LocalRunStates"/>.</summary>
    public string State { get; init; } = LocalRunStates.Waiting;

    /// <summary>One plain line; null when there is nothing to say.</summary>
    public string? Message { get; init; }

    /// <summary>The job as it stood last: result, seed, settings and measurements. Null before it started.</summary>
    public StudioGenerationJob? Job { get; init; }

    /// <summary>False when the user deleted the result from the Gallery.</summary>
    public bool ResultIsHere { get; init; } = true;

    /// <summary>The whole time of an older run as the log has it, in seconds, with waiting and loading in it; null when there is none.</summary>
    public double? LoggedSeconds { get; init; }

    /// <summary>When it was asked for.</summary>
    public DateTime AskedUtc { get; init; }

    /// <summary>When it ended; null while it has not.</summary>
    public DateTime? EndedUtc { get; init; }
}

/// <summary>The times of one side's finished runs that started the same way. Null means not measured; it never means zero.</summary>
/// <param name="Start">Cold, Warm or NotKnown.</param>
/// <param name="Runs">How many finished runs started this way.</param>
/// <param name="Measured">How many of them have a making time.</param>
/// <param name="MedianMakeSeconds">The middle making time.</param>
/// <param name="MedianLoadSeconds">The middle loading time.</param>
/// <param name="PeakMemoryBytes">The most memory of any of them.</param>
public sealed record LocalTimes(string Start, int Runs, int Measured, double? MedianMakeSeconds, double? MedianLoadSeconds, long? PeakMemoryBytes);

/// <summary>One side of a comparison.</summary>
public sealed record LocalSideView
{
    /// <summary>A or B.</summary>
    public string Side { get; init; } = string.Empty;

    /// <summary>The version as it was.</summary>
    public LocalVersionStamp Version { get; init; } = new();

    /// <summary>Every run, the first first.</summary>
    public IReadOnlyList<LocalRunView> Runs { get; init; } = [];

    /// <summary>The times, cold and warm apart.</summary>
    public IReadOnlyList<LocalTimes> Times { get; init; } = [];

    /// <summary>Whether it can be tried again.</summary>
    public bool CanRetry { get; init; }

    /// <summary>What the user wrote about its quality.</summary>
    public string? Note { get; init; }
}

/// <summary>A kept comparison.</summary>
public sealed record LocalComparisonView
{
    /// <summary>The comparison.</summary>
    public Guid ComparisonId { get; init; }

    /// <summary>pictures or video, as <see cref="ComparisonKinds"/>.</summary>
    public string Kind { get; init; } = ComparisonKinds.Pictures;

    /// <summary>One of <see cref="LocalComparisonSources"/>.</summary>
    public string Source { get; init; } = LocalComparisonSources.Runs;

    /// <summary>When it was made.</summary>
    public DateTime CreatedUtc { get; init; }

    /// <summary>The frozen inputs.</summary>
    public LocalComparisonRequest Inputs { get; init; } = new();

    /// <summary>The inputs and settings side by side, as shown before it started.</summary>
    public IReadOnlyList<ComparedSetting> Settings { get; init; } = [];

    /// <summary>The settings each side's first result was really made with; a side without a result has none. Empty for saved results.</summary>
    public IReadOnlyList<ComparedSetting> Used { get; init; } = [];

    /// <summary>The names of the inputs that two saved results do not share, or that are not known.</summary>
    public IReadOnlyList<string> Mismatches { get; init; } = [];

    /// <summary>The two sides.</summary>
    public IReadOnlyList<LocalSideView> Sides { get; init; } = [];

    /// <summary>Whether something is still being made.</summary>
    public bool Running { get; init; }

    /// <summary>What the user likes better: A, B or Same; null when they did not say. It has nothing to do with speed.</summary>
    public string? Choice { get; init; }
}

/// <summary>What the user thinks of the results.</summary>
public sealed record LocalOpinion
{
    /// <summary>A, B, Same or null.</summary>
    public string? Choice { get; set; }

    /// <summary>What they wrote about side A.</summary>
    public string? NoteA { get; set; }

    /// <summary>What they wrote about side B.</summary>
    public string? NoteB { get; set; }
}

/// <summary>One line of the saved comparisons.</summary>
public sealed record LocalComparisonItem
{
    /// <summary>The comparison.</summary>
    public Guid ComparisonId { get; init; }

    /// <summary>When it was made.</summary>
    public DateTime CreatedUtc { get; init; }

    /// <summary>One of <see cref="LocalComparisonSources"/>.</summary>
    public string Source { get; init; } = LocalComparisonSources.Runs;

    /// <summary>The words.</summary>
    public string Prompt { get; init; } = string.Empty;

    /// <summary>Side A's name.</summary>
    public string NameA { get; init; } = string.Empty;

    /// <summary>Side B's name.</summary>
    public string NameB { get; init; } = string.Empty;

    /// <summary>How many of both sides' runs have a result.</summary>
    public int Made { get; init; }

    /// <summary>How many runs were asked for.</summary>
    public int Asked { get; init; }

    /// <summary>Whether it is being made now.</summary>
    public bool Running { get; init; }

    /// <summary>What the user likes better; null when they did not say.</summary>
    public string? Choice { get; init; }
}
