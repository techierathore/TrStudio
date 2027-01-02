namespace TrStudio.Models.Contracts;

/// <summary>The states of a cartoon and of its scenes.</summary>
public static class CartoonStates
{
    /// <summary>Being made.</summary>
    public const string Making = "making";

    /// <summary>The app was closed in the middle; Make cartoon goes on.</summary>
    public const string Stopped = "stopped";

    /// <summary>Not finished: a scene or a line could not be made right.</summary>
    public const string Failed = "failed";

    /// <summary>Every scene is in the file, and the file was opened and measured.</summary>
    public const string Ready = "ready";

    /// <summary>
    /// Shots made on the rented computer, and no rented computer with MiniMax H3 was running: every first picture is drawn on this Mac and
    /// kept, so the rented computer's paid time holds only the install and the shots. Start comes next.
    /// </summary>
    public const string PicturesReady = "pictures-ready";

    /// <summary>The sheets are drawn and wait for the person's look. No voice, first picture or clip is made before they are approved.</summary>
    public const string SheetsReady = "sheets-ready";

    /// <summary>A scene that waits its turn.</summary>
    public const string Waiting = "waiting";

    /// <summary>A scene that is made and checked.</summary>
    public const string Done = "done";
}

/// <summary>What the screen sends to make a cartoon.</summary>
/// <param name="Title">The title typed, or empty.</param>
/// <param name="Text">The story's text.</param>
/// <param name="FileName">The picked file's name, or empty.</param>
/// <param name="Cartoon">Use the saved cartoon cast instead of casting real people.</param>
/// <param name="Rented">Shots made on the rented computer (BRD-356); null or false is this Mac.</param>
/// <param name="TechieRag">The talking scenes' shots made by TechieRag on this Mac (BRD-369, owner 29 Dec 2026); the silent ones stay on ComfyUI.</param>
public sealed record CartoonMakeRequest(string? Title, string? Text, string? FileName, bool? Cartoon = null, bool? Rented = null, bool? TechieRag = null);

/// <summary>What the screen sends to make one scene again.</summary>
/// <param name="Wrong">What is wrong in the scene.</param>
/// <param name="Rented">Shots made on the rented computer (BRD-356).</param>
/// <param name="TechieRag">A talking scene's shot made by TechieRag on this Mac (BRD-369).</param>
public sealed record CartoonAgainRequest(string? Wrong, bool? Rented = null, bool? TechieRag = null);

/// <summary>"Shots made on" (BRD-369, owner 29 Dec 2026): three choices, TechieRag picked at first for a new cartoon.</summary>
public static class CartoonShotsOn
{
    /// <summary>This Mac (TechieRag): the talking scenes go to TechieRag, the silent ones to ComfyUI.</summary>
    public const string TechieRag = "techierag";

    /// <summary>This Mac (ComfyUI): every shot on ComfyUI, as before.</summary>
    public const string Comfy = "thismac";

    /// <summary>The rented computer (BRD-356, parked).</summary>
    public const string Rented = "rented";
}

/// <summary>What the screen sends to add a finished film (BRD-347). A film is too long for a request's body, so the screen first writes it to <see cref="Folder"/>.</summary>
/// <param name="Title">The title.</param>
/// <param name="FileName">The name of the file the person picked.</param>
/// <param name="HeldFile">The name, in <see cref="Folder"/>, the film waits under; the screen deletes it afterwards.</param>
public sealed record CartoonFilmRequest(string? Title, string? FileName, string? HeldFile)
{
    /// <summary>Where a picked film waits until it is in the library: the app's own temporary folder.</summary>
    public static string Folder => Path.Combine(Path.GetTempPath(), "trstudio-films");
}

/// <summary>One scene as the screen shows it.</summary>
public sealed record CartoonSceneView(int Number, string Text, string State, string Note);

/// <summary>One cartoon as the screen shows it.</summary>
public sealed record CartoonReelView(Guid Id, string Title, string State, string Message, string SourceText, string FileName, IReadOnlyList<CartoonSceneView> Scenes,
    Guid? VideoAssetId, string? OutputPath, double? DurationSeconds, bool Cartoon = true)
{
    /// <summary>The chat its story came from, or null.</summary>
    public FilmFromChat? FromChat { get; init; }
}

/// <summary>The answer to Make cartoon and to Make this scene again: the cartoon, or one plain line.</summary>
/// <param name="Reel">The cartoon, or null.</param>
/// <param name="Problem">The line, or empty.</param>
public sealed record CartoonAnswer(CartoonReelView? Reel, string Problem);
