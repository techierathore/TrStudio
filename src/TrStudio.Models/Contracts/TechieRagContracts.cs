namespace TrStudio.Models.Contracts;

/// <summary>The registry ids of TechieRag's two models (BRD-363, ADR-077).</summary>
public static class TechieRagModels
{
    /// <summary>SD-Turbo, a picture from a line of text.</summary>
    public const string PictureId = "techierag-sd-turbo";

    /// <summary>MiniMax H3, a shot with sound from pictures, a direction and voice samples.</summary>
    public const string ShotId = "techierag-minimax-h3";

    /// <summary>The picture model's name in every list.</summary>
    public const string PictureName = "SD-Turbo · This Mac (TechieRag)";

    /// <summary>The shot model's name in every list.</summary>
    public const string ShotName = "MiniMax H3 · This Mac (TechieRag)";

    /// <summary>Whether a registry id is one of TechieRag's.</summary>
    /// <param name="aModelId">The id.</param>
    public static bool Is(string? aModelId) => aModelId is PictureId or ShotId;
}

/// <summary>A picture through TechieRag (BRD-364, BRD-365).</summary>
public sealed class TechieRagPictureRequest
{
    /// <summary>The line of text.</summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>Width, a multiple of 64.</summary>
    public int Width { get; set; } = 512;

    /// <summary>Height, a multiple of 64.</summary>
    public int Height { get; set; } = 512;

    /// <summary>Steps, 1 to 4.</summary>
    public int Steps { get; set; } = 4;

    /// <summary>The seed; null picks one.</summary>
    public long? Seed { get; set; }

    /// <summary>When set, the finished picture is kept as this character's picture (New Character, BRD-365).</summary>
    public Guid? CharacterId { get; set; }

    /// <summary>The chat the line came from, or null. It is kept with the picture, so that a repeat knows it too (REQ-UI-221).</summary>
    public Guid? FromChat { get; set; }
}

/// <summary>A shot through TechieRag (BRD-366, BRD-367): pictures, a direction and none to three voice samples.</summary>
public sealed class TechieRagShotRequest
{
    /// <summary>The direction: scene, action, camera and the spoken line in quotes.</summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>The pictures, Picture 1 first, as library asset ids (uploads and characters' kept pictures).</summary>
    public List<Guid> PictureAssetIds { get; set; } = [];

    /// <summary>The voice samples, as library asset ids (characters' kept samples or picked files).</summary>
    public List<Guid> VoiceAssetIds { get; set; } = [];

    /// <summary>The chat the direction or a picture came from, or null. It is kept with the clip, so that a repeat knows it too (REQ-UI-221).</summary>
    public Guid? FromChat { get; set; }

    /// <summary>The length in seconds, up to 15.</summary>
    public double Seconds { get; set; } = 5;

    /// <summary>Width, a multiple of 32.</summary>
    public int Width { get; set; } = 480;

    /// <summary>Height, a multiple of 32.</summary>
    public int Height { get; set; } = 864;

    /// <summary>The seed; null picks one.</summary>
    public long? Seed { get; set; }

    /// <summary>What the screen calls the shot, for the waiting line of the next one.</summary>
    public string? Label { get; set; }

    /// <summary>Whose face an uploaded photo is (a recording or photo is a real person's: Codex check of 30 Dec 2026, point A).</summary>
    public string? FaceOf { get; set; }

    /// <summary>Whose voice an uploaded recording is; it needs that person's recorded voice consent, as a voice clone does.</summary>
    public string? VoiceOf { get; set; }
}

/// <summary>Where a TechieRag picture, shot or fetch stands (BRD-363, BRD-366, BRD-371).</summary>
public sealed class TechieRagJobView
{
    /// <summary>The job.</summary>
    public string JobId { get; set; } = string.Empty;

    /// <summary>What it makes.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>waiting, fetching, making, done, failed or cancelled.</summary>
    public string State { get; set; } = "waiting";

    /// <summary>One plain line for the screen.</summary>
    public string Line { get; set; } = string.Empty;

    /// <summary>The stage TechieRag reports.</summary>
    public string? Stage { get; set; }

    /// <summary>Done in the stage.</summary>
    public long Completed { get; set; }

    /// <summary>The stage's size; 0 when unknown.</summary>
    public long Total { get; set; }

    /// <summary>The finished picture or clip in the library.</summary>
    public Guid? AssetId { get; set; }

    /// <summary>How long the making took, in seconds.</summary>
    public double Seconds { get; set; }

    /// <summary>The model's folder, for a fetch.</summary>
    public string? Folder { get; set; }

    /// <summary>Whether the job has ended.</summary>
    public bool IsOver => State is "done" or "failed" or "cancelled";
}

/// <summary>One of TechieRag's two models, and whether it is ready here (BRD-363).</summary>
public sealed class TechieRagModelView
{
    /// <summary>picture or shot.</summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>The name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The folder its files land in.</summary>
    public string Folder { get; set; } = string.Empty;

    /// <summary>True when the model's files are on disk, so it can make pictures or shots on this Mac now (finding 8).</summary>
    public bool Ready { get; set; }
}

/// <summary>The talking avatar through TechieRag (BRD-368): the character's kept picture and voice, and the script.</summary>
public sealed class TechieRagAvatarRequest
{
    /// <summary>The character.</summary>
    public Guid CharacterId { get; set; }

    /// <summary>The script.</summary>
    public string Script { get; set; } = string.Empty;
}
