using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>One spoken line's approved sound.</summary>
public sealed class CartoonLineVoice
{
    /// <summary>The WAV file.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>What the speech check heard in it (its spelling of the same words).</summary>
    public string Heard { get; set; } = string.Empty;

    /// <summary>Its length in seconds.</summary>
    public double Seconds { get; set; }
}

/// <summary>What is made of one scene so far.</summary>
public sealed class CartoonSceneState
{
    /// <summary>The scene's number.</summary>
    public int Number { get; set; }

    /// <summary>waiting, making, done or failed.</summary>
    public string State { get; set; } = CartoonStates.Waiting;

    /// <summary>What went wrong, in plain words.</summary>
    public string Note { get; set; } = string.Empty;

    /// <summary>The approved sound of each spoken line, in order.</summary>
    public List<CartoonLineVoice> Voices { get; set; } = new();

    /// <summary>The clip used in the film, or null.</summary>
    public string? ClipPath { get; set; }

    /// <summary>Where the clip stops (a repeat at its end is cut), or null for its whole length.</summary>
    public double? CutAt { get; set; }

    /// <summary>How many rounds of tries were begun; each round uses new seeds.</summary>
    public int Round { get; set; }

    /// <summary>What the person said is wrong in this scene, newest last; every one goes into the request.</summary>
    public List<string> Wrong { get; set; } = new();

    /// <summary>The scene's first picture, drawn on this Mac and kept, for shots made on the rented computer; null when none is drawn yet.</summary>
    public Guid? FirstPicture { get; set; }

    /// <summary>True while this scene is to be made again although it has a clip.</summary>
    public bool Again { get; set; }

    /// <summary>What made the scene's clip: techierag, comfyui or rented; empty for a clip kept before 30 Dec 2026 (finding 6).</summary>
    public string Maker { get; set; } = string.Empty;

    /// <summary>The best try of a scene heard wrong on every try, kept only to look at; never joined into the cartoon (finding 7).</summary>
    public string? BestTryPath { get; set; }

    /// <summary>The sound joined under this scene in place of the clip's own, when its speakers are only heard and not seen; else null.</summary>
    public string? SoundPath { get; set; }

    /// <summary>The sheets this scene was made with, each by its version; empty for a scene from before this was kept.</summary>
    public string Sheets { get; set; } = string.Empty;
}

/// <summary>One cartoon.</summary>
public sealed class CartoonReel
{
    /// <summary>The id.</summary>
    public Guid CartoonReelId { get; set; }

    /// <summary>The owner.</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>A fingerprint of the story, so the same story goes on instead of starting again.</summary>
    public string StoryKey { get; set; } = string.Empty;

    /// <summary>The title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The story as it was put in.</summary>
    public string SourceText { get; set; } = string.Empty;

    /// <summary>The file it came from, or empty.</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>The story with scenes, as JSON; empty while plain text is still to be turned into scenes.</summary>
    public string StoryJson { get; set; } = string.Empty;

    /// <summary>Every scene's state, as JSON.</summary>
    public string ScenesJson { get; set; } = "[]";

    /// <summary>making, stopped, failed or ready.</summary>
    public string State { get; set; } = CartoonStates.Making;

    /// <summary>One plain line: what is being done, or what went wrong.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>The tune's file, kept for a scene made again.</summary>
    public string? TunePath { get; set; }

    /// <summary>The finished video in the Gallery.</summary>
    public Guid? ResultAssetId { get; set; }

    /// <summary>The finished MP4 for Finder.</summary>
    public string? OutputPath { get; set; }

    /// <summary>Its measured length.</summary>
    public double? DurationSeconds { get; set; }

    /// <summary>When it was begun.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>When it last changed.</summary>
    public DateTime UpdatedUtc { get; set; }
}

/// <summary>The store of cartoons; every read is the owner's own.</summary>
public interface ICartoonRepository
{
    /// <summary>Adds a cartoon.</summary>
    Task InsertAsync(CartoonReel aReel, CancellationToken aCancellationToken = default);

    /// <summary>Saves a cartoon's progress.</summary>
    Task UpdateAsync(CartoonReel aReel, CancellationToken aCancellationToken = default);

    /// <summary>One cartoon of the user, or null.</summary>
    Task<CartoonReel?> GetAsync(Guid aReelId, string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>The user's cartoons, newest first.</summary>
    Task<IReadOnlyList<CartoonReel>> ListAsync(string aUserId, CancellationToken aCancellationToken = default);

    /// <summary>Marks every cartoon that was being made as stopped (the app was closed).</summary>
    Task StopUnfinishedAsync(string aMessage, CancellationToken aCancellationToken = default);
}
