using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.ModelSources;

/// <summary>One file of a model version, as a list names it (REQ-UI-215).</summary>
public sealed record LocalModelFile
{
    /// <summary>What it does; see <see cref="StudioModelPart.Role"/>.</summary>
    public string Role { get; init; } = "weights";

    /// <summary>The path below the version's folder, with forward slashes. <see cref="WholeList"/> stands for a list that was not read yet.</summary>
    public string FileName { get; init; } = string.Empty;

    /// <summary>The size; null when the list does not say.</summary>
    public long? SizeBytes { get; init; }

    /// <summary>The expected SHA-256; null when the list does not say.</summary>
    public string? Sha256 { get; init; }

    /// <summary>The git object id a source gives for a small text file in place of a SHA-256.</summary>
    public string? GitOid { get; init; }

    /// <summary>Where it is downloaded from, without a key.</summary>
    public string? SourceAddress { get; init; }

    /// <summary>The pinned revision.</summary>
    public string? SourceRevision { get; init; }

    /// <summary>A name for the content when the list says that two of its files are the same bytes.</summary>
    public string? Content { get; init; }

    /// <summary>The file name of a list that was not read yet.</summary>
    public const string WholeList = "*";
}

/// <summary>One exact version as a list describes it, before the disk is looked at.</summary>
public sealed record LocalModelDefinition
{
    /// <summary>The model's id.</summary>
    public string ModelId { get; init; } = string.Empty;

    /// <summary>The model's name.</summary>
    public string ModelName { get; init; } = string.Empty;

    /// <summary>The version's name.</summary>
    public string VersionName { get; init; } = string.Empty;

    /// <summary>What it is for.</summary>
    public StudioModelKind Kind { get; init; }

    /// <summary>The engine that runs it; empty when it is asked for from the claims.</summary>
    public string Engine { get; init; } = string.Empty;

    /// <summary>The file format.</summary>
    public string Format { get; init; } = string.Empty;

    /// <summary>The pinned revision.</summary>
    public string? SourceRevision { get; init; }

    /// <summary>The folder below the model root the files go in.</summary>
    public string Folder { get; init; } = string.Empty;

    /// <summary>The Hugging Face or Civitai address whose list completes this one; null when nothing is missing from it.</summary>
    public string? ListAddress { get; init; }

    /// <summary>Its files.</summary>
    public IReadOnlyList<LocalModelFile> Files { get; init; } = [];

    /// <summary>The memory it needs, only when it was measured.</summary>
    public long? NeededBytes { get; init; }

    /// <summary>The id of the version whose incomplete list this one completes.</summary>
    public string? Completes { get; init; }

    /// <summary>For an adapter: the id of the model it was made for; null when nobody named it.</summary>
    public string? BelongsTo { get; init; }

    /// <summary>For an adapter: the name of that model.</summary>
    public string? BelongsToName { get; init; }

    /// <summary>The id in the store that keeps this version; null for a version this library keeps itself.</summary>
    public string? StoreId { get; init; }

    /// <summary>The id of exactly these files.</summary>
    public string VersionId => StudioModelVersionId.Create(ModelId, Engine, Format, Files.Select(aFile => new StudioModelPart
    {
        Role = aFile.Role, FileName = aFile.FileName, SizeBytes = aFile.SizeBytes, SourceRevision = aFile.SourceRevision, Sha256 = aFile.Sha256,
    }));
}

/// <summary>Says that an engine of this app runs a version, and what it can do with it. Picture, video, chat and voice modules register theirs.</summary>
public interface ILocalModelClaim
{
    /// <summary>The engine's name, as versions carry it.</summary>
    string Engine { get; }

    /// <summary>What the engine does with a version.</summary>
    /// <param name="aVersion">The version, with its files.</param>
    /// <param name="aLinkSource">Always null since all models come from the one shared folder; kept so that no engine has to change.</param>
    /// <returns>The tasks; empty when this engine does not run it.</returns>
    IReadOnlyList<StudioModelTask> TasksFor(StudioModelVersion aVersion, string? aLinkSource);
}

/// <summary>Adds versions to the list Models shows: another module's models, or a package's own catalogue.</summary>
public interface ILocalModelContributor
{
    /// <summary>Gives the versions. It must not use the network.</summary>
    /// <returns>The versions.</returns>
    IReadOnlyList<LocalModelDefinition> GetDefinitions();
}

/// <summary>Where the library keeps things, and what it may use.</summary>
public sealed record LocalModelOptions
{
    /// <summary>The one folder models live in, shared by all apps of this Mac user: ~/Library/Application Support/TechieRag/models. Nothing is read or written for a model outside it.</summary>
    public required string ModelRoot { get; init; }

    /// <summary>The folder of the library's own notes: downloads, digests and removals.</summary>
    public required string StateFolder { get; init; }

    /// <summary>Hugging Face's address.</summary>
    public string HuggingFace { get; init; } = ModelSourceOptions.DefaultHuggingFaceBaseUrl;

    /// <summary>Civitai's address.</summary>
    public string Civitai { get; init; } = ModelSourceOptions.DefaultCivitaiBaseUrl;

    /// <summary>The memory this Mac can give to models; null when not known.</summary>
    public Func<long?> UsableBytes { get; init; } = static () => null;

    /// <summary>The free disk space below a folder; null when not known.</summary>
    public Func<string, long?> FreeBytes { get; init; } = static _ => null;

    /// <summary>Whether the model folder is only read: a test workspace uses the models of this Mac and never fetches, removes or puts back a file.</summary>
    public bool IsReadOnly { get; init; }

    /// <summary>How long a removed version can come back.</summary>
    public TimeSpan UndoPeriod { get; init; } = TimeSpan.FromHours(24);

    /// <summary>How long a removal's preview counts.</summary>
    public TimeSpan PreviewLifetime { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>How long a download may stand still before it counts as failed.</summary>
    public TimeSpan Stall { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>The clock.</summary>
    public TimeProvider Clock { get; init; } = TimeProvider.System;
}
