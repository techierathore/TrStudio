namespace TrStudio.Models.Contracts;

/// <summary>A named version of a person, place or handled object. Details are the location close-ups.</summary>
public sealed record FilmSubject
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Details { get; set; } = "";
    public bool Cartoon { get; set; }
}

/// <summary>The browser can edit descriptions, never file paths or attachment contents.</summary>
public sealed record FilmRequest(string Operation, string Story, string Camera = "", List<FilmSubject>? Subjects = null,
    string? Sheet = null, int? View = null, int? Sequence = null, Guid? Revision = null);

/// <summary>Actual PNG input in first-mention order. Repeated names use the same input.</summary>
public sealed record FilmAttachment(string Name, byte[] Png);

/// <summary>The sendable part is Text and Images; review advice is separate.</summary>
public sealed record FilmJob(string Text, List<FilmAttachment> Images, string Risk, string Fix);

/// <summary>A composite and its individually replaceable views.</summary>
public sealed record FilmSheet(string Name, string[] Views, byte[] Png);

/// <summary>The owner's latest plan. Empty Jobs means pictures are not all bound yet.</summary>
public sealed record FilmResult(Guid Revision, string Story, string Camera, List<FilmSubject> Subjects,
    List<FilmSheet> Sheets, List<FilmJob> Jobs, string Message = "", bool Cartoon = false, List<FilmShotView>? Shots = null);

public sealed record FilmShotView(int Number, int Sequence, decimal Seconds, string Lens, string Move, string Angle, string Action);

/// <summary>Snapshot per production: edits affect new films, never a resumed shot.</summary>
public sealed record FilmSettings
{
    public bool Cartoon { get; init; }
    public Dictionary<string, string> Cameras { get; init; } = new(FilmChoices.Cameras);
    public Dictionary<string, string> Lenses { get; init; } = new(FilmChoices.Lenses);
    public Dictionary<string, string> Moves { get; init; } = new(FilmChoices.Moves);
    public Dictionary<string, string> Angles { get; init; } = new(FilmChoices.Angles);

    public void Validate()
    {
        foreach (var vTable in new[] { Cameras, Lenses, Moves, Angles })
            if (vTable is null || vTable.Count is < 1 or > 64 || vTable.Any(aRow =>
                string.IsNullOrWhiteSpace(aRow.Key) || string.IsNullOrWhiteSpace(aRow.Value)
                || aRow.Key.Length > 80 || aRow.Value.Length > 300 || aRow.Key.Contains('=') ||
                (aRow.Key + aRow.Value).Any(char.IsControl)))
                throw new InvalidDataException("Each table needs 1–64 rows with a short name and purpose.");
    }
}

/// <summary>One vocabulary shared by the picker, writer and prompt compiler.</summary>
public static class FilmChoices
{
    public static readonly IReadOnlyDictionary<string, string> Cameras = new Dictionary<string, string>
    {
        ["ARRI Alexa"] = "Tender drama, gentle highlights and shadow detail",
        ["Sony Venice"] = "Large-scale action with bold colour",
        ["Sony FX3 / FX30"] = "Crisp contemporary colour for products and music",
        ["ARRI 416"] = "Intimate independent film, fine 16 mm texture",
        ["Kodak Super 8"] = "Faded family memories and flashbacks",
        ["DV camcorder"] = "Hard-edged early digital home movies"
    };

    public static readonly IReadOnlyDictionary<string, string> Lenses = new Dictionary<string, string>
    {
        ["24 mm"] = "Establish the space", ["35 mm"] = "Natural handheld presence",
        ["50 mm"] = "Faces and dialogue", ["85 mm"] = "Isolate a detail against soft focus",
        ["135 mm"] = "Observe from a distance, lonely or tense"
    };

    public static readonly IReadOnlyDictionary<string, string> Moves = new Dictionary<string, string>
    {
        ["Locked off"] = "Keep the frame still for dialogue and precise actions",
        ["Dolly in"] = "Increase pressure", ["Dolly out"] = "Open up the surroundings",
        ["Pan"] = "Reveal across the frame", ["Tilt"] = "Follow a vertical glance",
        ["Whip pan"] = "Fast transition", ["Tracking"] = "Travel beside a moving subject",
        ["Orbit"] = "Circle a hero or confrontation", ["Crane"] = "Descend to open or rise to close",
        ["Hand-held"] = "Subtle operator drift", ["Crash zoom"] = "Punchline or surprise",
        ["Dolly zoom"] = "Disorientation", ["Rack focus"] = "Shift attention between planes",
        ["Bullet time"] = "Suspend the instant"
    };

    public static readonly IReadOnlyDictionary<string, string> Angles = new Dictionary<string, string>
    {
        ["Eye level"] = "Direct conversation or approach", ["Low angle"] = "Give stature",
        ["High angle"] = "Emphasise vulnerability", ["Dutch"] = "Unsettle with a tilted horizon",
        ["Overhead"] = "Map the ground", ["Over the shoulder"] = "Frame a listener from behind",
        ["Point of view"] = "See through the character's eyes"
    };

    public static readonly IReadOnlyDictionary<string, string> Starters = new Dictionary<string, string>
    {
        ["Wardrobe check"] = "Use {approved face} for the watchmaker. Show {view} in a smoke-blue apron over a cream shirt. The apron strap has one brass buckle on the wearer's left. Flat window light, grey paper background. For the standing views include both heels. For the portrait keep the chin clear.",
        ["Opening time"] = "At {shop}, a band of morning sun reaches the third drawer. Frame the bench through the doorway, 28 mm, camera still. From 0–3 seconds {owner} lifts the blind. Hold until second 5. One blind rattles, then room tone. Keep the door closed.",
        ["The late chime"] = "One {speaker} in a chest-up 65 mm view. Warm light from camera right. In the first second {small action}. Settle, look toward {listener} and say {approved line} once. Hold the last expression for half a second. Keep the camera fixed and the mouth visible.",
        ["Missing tick"] = "Look straight down at {tray} on the green felt for two seconds. A single loose screw rocks once and stops beside {tool}. Keep the shallow shadow pointing left. No hands enter.",
        ["The first minute"] = "Show {clock front} upright against {wall}. For three seconds edge slowly closer, 50 mm, soft reflection along the rim. On {beat} cut to {approved dial detail} for two seconds. One tick lands at the cut. Keep the maker's mark and hand positions unchanged."
    };
}
