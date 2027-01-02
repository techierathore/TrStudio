using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;

namespace TrStudio.Engine.Domain.Film.Local;

/// <summary>What a film asks of this Mac's own engines, read from its story before anything is made.</summary>
/// <param name="Speaks">Someone speaks.</param>
/// <param name="Talking">A speaker is seen while speaking.</param>
/// <param name="Silent">A shot has no seen speaker, so it starts from its first picture and only moves.</param>
/// <param name="Language">The language code of the lines, for example en or hi.</param>
/// <param name="MostSpeakers">The most people who speak in one shot.</param>
public sealed record LocalFilmNeeds(bool Speaks, bool Talking, bool Silent, string Language, int MostSpeakers = 1);

/// <summary>The exact versions a film is made with. They are picked once, before the start, and nothing takes their place later.</summary>
/// <param name="Draw">Draws a picture from words.</param>
/// <param name="Follow">Draws a picture that follows other pictures.</param>
/// <param name="Talk">Makes a face speak a given sound.</param>
/// <param name="Move">Makes a clip that starts from a picture.</param>
/// <param name="Tune">Makes music; null leaves the film without a tune.</param>
public sealed record LocalFilmModels(StudioModelVersion? Draw, StudioModelVersion? Follow, StudioModelVersion? Talk, StudioModelVersion? Move, StudioModelVersion? Tune)
{
    /// <summary>The versions' names for the film's record, each once.</summary>
    public string Names => string.Join(", ", new[] { Draw, Follow, Talk, Move, Tune }.OfType<StudioModelVersion>()
        .DistinctBy(aVersion => aVersion.VersionId).Select(aVersion => $"{aVersion.ModelName} {aVersion.VersionName}".Trim()));
}

/// <summary>What the check before a start found.</summary>
/// <param name="Models">The versions the film would use.</param>
/// <param name="Missing">Everything that is missing, in plain words; empty when the film can start.</param>
/// <param name="Note">What is good to know but stops nothing.</param>
public sealed record LocalFilmCheck(LocalFilmModels Models, string Missing, string Note)
{
    /// <summary>Whether the film can start.</summary>
    public bool Ready => Missing.Length == 0;
}

/// <summary>A picture that a new picture or a clip follows.</summary>
/// <param name="Path">The file.</param>
/// <param name="CharacterId">The saved character it shows, or null.</param>
/// <param name="RealName">The real person's name when it is a real person's likeness, else null.</param>
/// <param name="AssetId">Its own library asset when the file is that very one, else null.</param>
/// <param name="People">Every saved character on it, each real person with the photo; it is written into the picture's own record before a job gets it.</param>
internal sealed record LocalPicture(string Path, Guid? CharacterId = null, string? RealName = null, Guid? AssetId = null, IReadOnlyList<Characters.DepictedPerson>? People = null);

/// <summary>One shot for this Mac's own engines.</summary>
/// <param name="Prompt">What happens, how it looks and, in a talking shot, who says which words.</param>
/// <param name="First">The shot's first picture.</param>
/// <param name="People">The seen people's own pictures.</param>
/// <param name="Speakers">One sound for each speaker, in the order they first speak; empty for a silent shot.</param>
/// <param name="Sound">All lines in their order with their pauses, as long as the shot; null for a silent shot.</param>
/// <param name="Seconds">The length.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
/// <param name="Seed">The seed of this try.</param>
/// <param name="Output">Where the clip is written.</param>
/// <param name="Label">What the queue shows.</param>
/// <param name="Movement">The words of each part of a silent shot, in order; null makes it in one part with the prompt.</param>
/// <param name="Names">The names of <paramref name="People"/> in their order, so the words can say who each picture is.</param>
internal sealed record LocalShot(string Prompt, LocalPicture First, IReadOnlyList<LocalPicture> People, IReadOnlyList<LocalPicture> Speakers, string? Sound,
    double Seconds, int Width, int Height, long Seed, string Output, string Label, IReadOnlyList<string>? Movement = null, IReadOnlyList<string>? Names = null);

/// <summary>What the planner uses in place of the programs of the other ways: a writer that needs no server, this film's pictures, and the saved cast.</summary>
/// <param name="Writer">Writes the shots.</param>
/// <param name="Pictures">Draws the sheets.</param>
/// <param name="Saved">The saved picture of a person, by sheet name.</param>
internal sealed record FilmTools(IFilmWriter Writer, IFilmPictures Pictures, IReadOnlyDictionary<string, string> Saved)
{
    /// <summary>The other agreed pictures of a person, by sheet name; only people who have some are in it.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<Cartoons.CartoonPicture>> More { get; init; } = new Dictionary<string, IReadOnlyList<Cartoons.CartoonPicture>>();
}

/// <summary>What the choice "Made on" holds.</summary>
public static class FilmMadeOn
{
    /// <summary>This Mac: TrStudio's own engines make every part, with no other program.</summary>
    public const string Local = "local";

    /// <summary>This Mac with the talking shots by TechieRag and the rest by ComfyUI, the choice from before.</summary>
    public const string TechieRag = "techierag";

    /// <summary>This Mac (ComfyUI).</summary>
    public const string Comfy = "mac";

    /// <summary>The rented computer.</summary>
    public const string Rented = "rented";
}

/// <summary>Reads what a version says it can do.</summary>
internal static class LocalCapability
{
    /// <summary>The version's task, or null.</summary>
    internal static StudioModelTask? Of(this StudioModelVersion aVersion, GenerationTaskType aTask) => aVersion.Tasks.FirstOrDefault(aOne => aOne.Task == aTask);

    /// <summary>The most files of a role the task takes; 0 when it takes none.</summary>
    internal static int Most(this StudioModelTask aTask, StudioReferenceRole aRole) => aTask.Inputs.Where(aInput => aInput.Role == aRole).Select(aInput => aInput.Maximum).DefaultIfEmpty(0).Max();

    /// <summary>Whether the task runs without any input outside the given roles.</summary>
    internal static bool NeedsOnly(this StudioModelTask aTask, params StudioReferenceRole[] aRoles) => aTask.Inputs.All(aInput => aInput.Minimum == 0 || aRoles.Contains(aInput.Role));

    /// <summary>The setting's limits, or null when the task does not take it.</summary>
    internal static TrStudio.Models.Entities.ModelParamSpec? Setting(this StudioModelTask aTask, string aKey)
        => aTask.Settings.FirstOrDefault(aSetting => string.Equals(aSetting.Key, aKey, StringComparison.OrdinalIgnoreCase));

    /// <summary>The longest clip the task makes; null when it says no limit.</summary>
    internal static double? MostSeconds(this StudioModelTask aTask) => aTask.Setting(nameof(StudioGenerationSettings.Seconds))?.Max;

    /// <summary>How many clips, one after the other, a silent movement of this length takes.</summary>
    internal static int Parts(this StudioModelTask aTask, double aSeconds) => aTask.MostSeconds() is { } vMost and > 0 ? Math.Max(1, (int)Math.Ceiling((aSeconds - 0.05) / vMost)) : 1;

    /// <summary>The roles a shot's first picture may have, the exact first frame before a picture to change.</summary>
    internal static readonly StudioReferenceRole[] Starts = [StudioReferenceRole.FirstFrame, StudioReferenceRole.SourcePicture];
}
