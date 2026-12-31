namespace TrStudio.Engine.Domain.Episodes;

/// <summary>The states of an episode run and of a take.</summary>
public static class EpisodeStates
{
    /// <summary>Waiting its turn.</summary>
    public const string Pending = "Pending";

    /// <summary>Making the characters' pictures.</summary>
    public const string Characters = "Characters";

    /// <summary>Being made.</summary>
    public const string Running = "Running";

    /// <summary>The shots are made and are being joined.</summary>
    public const string Joining = "Joining";

    /// <summary>Done.</summary>
    public const string Succeeded = "Succeeded";

    /// <summary>A take that failed twice and was left out, with a note.</summary>
    public const string Skipped = "Skipped";

    /// <summary>Stopped by the creator; Make episode carries on from here.</summary>
    public const string Stopped = "Stopped";

    /// <summary>Stopped by an error or the money limit; Make episode carries on from here.</summary>
    public const string Failed = "Failed";

    /// <summary>True for a run that can be carried on.</summary>
    /// <param name="aState">The run's state.</param>
    /// <returns>Whether pressing Make episode again carries it on.</returns>
    public static bool CanCarryOn(string aState) => aState is Stopped or Failed or Pending or Running or Characters or Joining;
}

/// <summary>One episode run: one Lekhak part, made with one model, look and orientation (BRD-259 to BRD-268).</summary>
public sealed class EpisodeRun
{
    /// <summary>The run's id.</summary>
    public Guid EpisodeRunId { get; set; }

    /// <summary>The owner.</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>The same for the same part, model, look and orientation: the key a stopped run is found by.</summary>
    public string RunKey { get; set; } = string.Empty;

    /// <summary>The series (characters are made once per series).</summary>
    public string SeriesKey { get; set; } = string.Empty;

    /// <summary>The series title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The part's number.</summary>
    public int PartNumber { get; set; }

    /// <summary>The series with this one part, as JSON (so a carried-on run needs no file).</summary>
    public string ScriptJson { get; set; } = "{}";

    /// <summary>horizontal or vertical.</summary>
    public string Orientation { get; set; } = EpisodeOrientation.Horizontal;

    /// <summary>The video model.</summary>
    public string VideoModelId { get; set; } = string.Empty;

    /// <summary>The picture model for the characters' reference pictures, or null for the first connected.</summary>
    public string? PictureModelId { get; set; }

    /// <summary>The resolution asked of the video model; on Local the size of the clips, e.g. 1280x704.</summary>
    public string Resolution { get; set; } = "720p";

    /// <summary>On Local, the ComfyUI model that makes each shot's picture from the character's picture (keeps the face); null for a paid model.</summary>
    public string? KeepFaceModelId { get; set; }

    /// <summary>On Local, <c>local</c> when each spoken line is made into speech by the local voice, <c>none</c> for no voice; null for a paid model.</summary>
    public string? Voice { get; set; }

    /// <summary>"h3" when the talking shots are film shots (BRD-287); null for the ComfyUI video model.</summary>
    public string? Talking { get; set; }

    /// <summary>The size of the talking film shots, e.g. 480x864 (BRD-288); null otherwise.</summary>
    public string? TalkingSize { get; set; }

    /// <summary>The one shot made at 768 x 1344 for comparison (BRD-288), or null.</summary>
    public int? BigShot { get; set; }

    /// <summary>The language of the spoken lines when it is not the script's own (a second language, REQ-FN-163), e.g. Bhojpuri; null for the script's own.</summary>
    public string? Language { get; set; }

    /// <summary>Whether a tune made on Local (ACE-Step in ComfyUI) is put under the whole episode (REQ-UI-188).</summary>
    public bool Music { get; set; }

    /// <summary>The look's name (a style preset), or null.</summary>
    public string? StyleName { get; set; }

    /// <summary>The look's words, or null.</summary>
    public string? StyleText { get; set; }

    /// <summary>Whether spoken lines are drawn as captions.</summary>
    public bool Captions { get; set; }

    /// <summary>See <see cref="EpisodeStates"/>.</summary>
    public string State { get; set; } = EpisodeStates.Pending;

    /// <summary>A plain message about the run (why it stopped, or what was skipped).</summary>
    public string? Message { get; set; }

    /// <summary>What the run has cost so far, in US dollars.</summary>
    public decimal CostUsd { get; set; }

    /// <summary>The finished video in the library, or null.</summary>
    public Guid? ResultAssetId { get; set; }

    /// <summary>Where the finished MP4 was written for the creator, or null.</summary>
    public string? OutputPath { get; set; }

    /// <summary>The finished video's width.</summary>
    public int? Width { get; set; }

    /// <summary>The finished video's height.</summary>
    public int? Height { get; set; }

    /// <summary>The finished video's length.</summary>
    public double? DurationSeconds { get; set; }

    /// <summary>The finished file's size in bytes.</summary>
    public long? FileBytes { get; set; }

    /// <summary>When the run was made.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>When the last press of Make episode started it.</summary>
    public DateTime? StartedUtc { get; set; }

    /// <summary>When it ended.</summary>
    public DateTime? FinishedUtc { get; set; }

    /// <summary>The takes, in order.</summary>
    public List<EpisodeTake> Takes { get; set; } = new();
}

/// <summary>One call to the video model: one or more shots in a row.</summary>
public sealed class EpisodeTake
{
    /// <summary>The run.</summary>
    public Guid EpisodeRunId { get; set; }

    /// <summary>The take's place, from 1.</summary>
    public int TakeIndex { get; set; }

    /// <summary>The owner.</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>The shot numbers, as a JSON list.</summary>
    public string ShotsJson { get; set; } = "[]";

    /// <summary>The prompt sent.</summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>The seconds the shots add up to.</summary>
    public int Seconds { get; set; }

    /// <summary>The clip length asked of the model.</summary>
    public int ModelSeconds { get; set; }

    /// <summary>The characters, in reference-picture order, as a JSON list.</summary>
    public string CharactersJson { get; set; } = "[]";

    /// <summary>See <see cref="EpisodeStates"/>.</summary>
    public string State { get; set; } = EpisodeStates.Pending;

    /// <summary>How many times it was sent.</summary>
    public int Attempts { get; set; }

    /// <summary>The job of the last attempt, or null.</summary>
    public Guid? JobId { get; set; }

    /// <summary>The finished clip, or null.</summary>
    public Guid? AssetId { get; set; }

    /// <summary>What its attempts cost.</summary>
    public decimal CostUsd { get; set; }

    /// <summary>A plain note (why it was skipped).</summary>
    public string? Note { get; set; }

    /// <summary>When its last attempt started.</summary>
    public DateTime? StartedUtc { get; set; }

    /// <summary>When it ended.</summary>
    public DateTime? FinishedUtc { get; set; }
}

/// <summary>The one reference picture of a character of a series, made once and reused (BRD-260).</summary>
public sealed class EpisodeCharacter
{
    /// <summary>The owner.</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>The series.</summary>
    public string SeriesKey { get; set; } = string.Empty;

    /// <summary>The character's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The look the picture was made from.</summary>
    public string Look { get; set; } = string.Empty;

    /// <summary>The character in the Character library, or null.</summary>
    public Guid? CharacterId { get; set; }

    /// <summary>The picture, or null until made.</summary>
    public Guid? PictureAssetId { get; set; }

    /// <summary>What the picture cost.</summary>
    public decimal CostUsd { get; set; }

    /// <summary>When it was made.</summary>
    public DateTime CreatedUtc { get; set; }
}

/// <summary>Stored episode runs, takes and series characters; every call is owner-scoped.</summary>
public interface IEpisodeRepository
{
    /// <summary>Stores a new run with its takes.</summary>
    Task InsertAsync(EpisodeRun aRun, CancellationToken aCancellationToken = default);

    /// <summary>One run with its takes, or null.</summary>
    Task<EpisodeRun?> GetAsync(Guid aRunId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>The newest run with this key, or null.</summary>
    Task<EpisodeRun?> FindByKeyAsync(string aRunKey, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>The newest runs, with their takes.</summary>
    Task<IReadOnlyList<EpisodeRun>> ListAsync(string aUserId, int aLimit, CancellationToken aCancellationToken = default);

    /// <summary>Saves a run's own columns.</summary>
    Task UpdateRunAsync(EpisodeRun aRun, CancellationToken aCancellationToken = default);

    /// <summary>Saves one take.</summary>
    Task UpdateTakeAsync(EpisodeTake aTake, CancellationToken aCancellationToken = default);

    /// <summary>A series character, or null.</summary>
    Task<EpisodeCharacter?> GetCharacterAsync(string aSeriesKey, string aName, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Stores or replaces a series character.</summary>
    Task SaveCharacterAsync(EpisodeCharacter aCharacter, CancellationToken aCancellationToken = default);

    /// <summary>Lists one call of a run at the next place (owner brief of 30 Nov 2026, BRD-271); the place is set on <paramref name="aCall"/>.</summary>
    Task AddCallAsync(EpisodeCall aCall, CancellationToken aCancellationToken = default);

    /// <summary>Saves what a call made and how it went (its file, the record of a spoken line).</summary>
    Task UpdateCallAsync(EpisodeCall aCall, CancellationToken aCancellationToken = default);

    /// <summary>The calls of a run, in order.</summary>
    Task<IReadOnlyList<EpisodeCall>> ListCallsAsync(Guid aRunId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Marks every run left Running (the app was closed) as Stopped, so Make episode carries it on.</summary>
    Task StopUnfinishedAsync(string aMessage, CancellationToken aCancellationToken = default);
}
