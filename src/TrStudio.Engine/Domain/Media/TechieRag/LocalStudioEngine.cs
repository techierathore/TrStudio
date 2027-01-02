using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>One picture, clip or recording of a piece of work, as a file on this Mac.</summary>
/// <param name="Role">What it is for.</param>
/// <param name="Path">The file.</param>
public sealed record LocalStudioInput(StudioReferenceRole Role, string Path);

/// <summary>An adapter to use, with its file.</summary>
/// <param name="Version">The adapter's version.</param>
/// <param name="Path">The file.</param>
/// <param name="Strength">How strongly it counts.</param>
public sealed record LocalStudioAdapter(StudioModelVersion Version, string Path, double Strength);

/// <summary>Everything an engine needs for one piece of work. It loads exactly <see cref="Version"/>.</summary>
public sealed record LocalStudioWork
{
    /// <summary>The exact version, with the paths of its files.</summary>
    public required StudioModelVersion Version { get; init; }

    /// <summary>The work.</summary>
    public required GenerationTaskType Task { get; init; }

    /// <summary>The words.</summary>
    public string Prompt { get; init; } = string.Empty;

    /// <summary>The seed; null when the version takes none.</summary>
    public long? Seed { get; init; }

    /// <summary>The settings, with every default filled in.</summary>
    public StudioGenerationSettings Settings { get; init; } = new();

    /// <summary>The references, in the order they were given.</summary>
    public IReadOnlyList<LocalStudioInput> Inputs { get; init; } = [];

    /// <summary>The adapters, in order.</summary>
    public IReadOnlyList<LocalStudioAdapter> Adapters { get; init; } = [];

    /// <summary>The path of the result without its ending; the engine adds the ending of what it makes and writes nothing else beside it.</summary>
    public required string OutputBase { get; init; }

    /// <summary>The files of one role, in order.</summary>
    /// <param name="aRole">The role.</param>
    /// <returns>The paths.</returns>
    public IReadOnlyList<string> Files(StudioReferenceRole aRole) => [.. Inputs.Where(aInput => aInput.Role == aRole).Select(aInput => aInput.Path)];
}

/// <summary>Where an engine is.</summary>
/// <param name="Line">One plain line for the screen.</param>
/// <param name="Percent">0 to 100; null when the engine does not say.</param>
public sealed record LocalStudioStep(string Line, int? Percent);

/// <summary>What an engine made. What it did not measure stays null.</summary>
/// <param name="FilePath">The finished file.</param>
public sealed record LocalStudioMade(string FilePath)
{
    /// <summary>Loading the model.</summary>
    public TimeSpan? Load { get; init; }

    /// <summary>The most memory in use.</summary>
    public long? PeakMemoryBytes { get; init; }

    /// <summary>Whether the model was loaded already.</summary>
    public bool? WasWarm { get; init; }

    /// <summary>What a trained adapter is, for the list of versions; null for all other work.</summary>
    public LocalModelDefinition? Adapter { get; init; }
}

/// <summary>
/// An engine inside this app that makes pictures, clips, music, 3D objects or adapters with an exact version (REQ-FN-191). It is called while
/// the work has the turn in the shared queue, so it must not call ITechieRagMedia's making methods or ComfyUI. It never downloads, and it never
/// uses other files than the version's.
/// </summary>
public interface ILocalStudioEngine : ILocalModelClaim
{
    /// <summary>What the engine itself refuses, before anything is loaded.</summary>
    /// <param name="aWork">The work.</param>
    /// <returns>The reason, or null.</returns>
    StudioError? Refusal(LocalStudioWork aWork) => null;

    /// <summary>Whether an adapter belongs to a version though the list does not say so. The list's own word needs no answer here.</summary>
    /// <param name="aVersion">The version.</param>
    /// <param name="aAdapter">The adapter.</param>
    /// <returns>True only when the engine knows it does.</returns>
    bool TakesAdapter(StudioModelVersion aVersion, StudioModelVersion aAdapter) => false;

    /// <summary>The settings the engine would really use, when it cannot use them to the letter.</summary>
    /// <param name="aTask">The work.</param>
    /// <param name="aSettings">The settings with defaults.</param>
    /// <returns>The settings, and every difference with its reason.</returns>
    (StudioGenerationSettings Settings, IReadOnlyList<StudioSettingDifference> Differences) Settle(GenerationTaskType aTask, StudioGenerationSettings aSettings) => (aSettings, []);

    /// <summary>Makes it.</summary>
    /// <param name="aWork">The work.</param>
    /// <param name="aProgress">Told each step.</param>
    /// <param name="aCancellationToken">Stops it as soon as the engine can.</param>
    /// <returns>What was made; a failure throws.</returns>
    Task<LocalStudioMade> MakeAsync(LocalStudioWork aWork, IProgress<LocalStudioStep> aProgress, CancellationToken aCancellationToken);
}
