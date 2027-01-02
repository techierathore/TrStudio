using System.Globalization;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Film.Local;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>What Films sends to make a film, or only to see its plan. It takes every field the screen sent before, so an older screen still works.</summary>
public sealed record FilmMakeRequest
{
    /// <summary>Said when a story has no scenes yet. Make film asks no text model; the button Write scenes does.</summary>
    public const string NeedsScenes = "This story has no scenes yet. Press Write scenes and a text model writes them. Or write them yourself: \"Scene 1\", then People, Place and Action, and the spoken lines as Name: \"words\"; then Scene 2 and so on. Nothing was started.";

    /// <summary>The title typed, or empty.</summary>
    public string? Title { get; init; }

    /// <summary>The story's text.</summary>
    public string? Text { get; init; }

    /// <summary>The picked file's name, or empty.</summary>
    public string? FileName { get; init; }

    /// <summary>True for the cartoon look, false for realistic people.</summary>
    public bool? Cartoon { get; init; }

    /// <summary>The rented computer, as an older screen sends it.</summary>
    public bool? Rented { get; init; }

    /// <summary>TechieRag for the talking scenes, as an older screen sends it.</summary>
    public bool? TechieRag { get; init; }

    /// <summary>What makes the film, one of <see cref="FilmMadeOn"/>; null keeps to the two older fields.</summary>
    public string? MadeOn { get; init; }

    /// <summary>The saved realistic people picked for the story's names; null leaves the film's own choice as it is.</summary>
    public Dictionary<string, Guid>? Cast { get; init; }

    /// <summary>The chat the story was taken from, or null. Only the film keeps it; the chat is not changed.</summary>
    public FilmFromChat? FromChat { get; init; }

    /// <summary>Makes the sheets and waits for the person's look before anything else is made; the film keeps it.</summary>
    public bool ReviewSheets { get; init; }

    /// <summary>The very film to go on with; null finds the unfinished one of this story.</summary>
    internal Guid? Film { get; init; }

    /// <summary>Whether TrStudio's own engines make every part.</summary>
    internal bool OnThisMac => MadeOn == FilmMadeOn.Local;

    /// <summary>The same request with one meaning: the named choice sets the older fields, and an unknown one is not guessed at.</summary>
    internal FilmMakeRequest Settled() => MadeOn switch
    {
        null or "" => this with { MadeOn = null },
        FilmMadeOn.Local or FilmMadeOn.Comfy => this with { Rented = false, TechieRag = false },
        FilmMadeOn.TechieRag => this with { Rented = false, TechieRag = true },
        FilmMadeOn.Rented => this with { Rented = true, TechieRag = false },
        _ => throw new ArgumentException("Choose under Made on what makes the film."),
    };
}

/// <summary>What Films sends to let a text model write the scenes of a plain story (REQ-FN-203).</summary>
public sealed record FilmScenesRequest
{
    /// <summary>The story's text.</summary>
    public string? Text { get; init; }

    /// <summary>True for the cartoon look, false for realistic people.</summary>
    public bool Cartoon { get; init; }

    /// <summary>The exact text model the user chose, as in Chat.</summary>
    public StudioChatModelChoice? Model { get; init; }

    /// <summary>The chat the story came from, or null for a story typed in Films. Another provider on the internet than that chat's own is refused.</summary>
    public FilmFromChat? FromChat { get; init; }
}

/// <summary>The scenes as text the user can change, or why there are none.</summary>
/// <param name="Text">The scenes; null when none were written.</param>
/// <param name="Problem">One plain sentence; empty when the scenes are there.</param>
/// <param name="CanRetry">Whether the same press may work again.</param>
public sealed record FilmScenesAnswer(string? Text, string Problem, bool CanRetry);

/// <summary>What Films sends to make one scene again.</summary>
public sealed record FilmAgainRequest
{
    /// <summary>What is wrong in the scene.</summary>
    public string? Wrong { get; init; }

    /// <summary>The rented computer, as an older screen sends it.</summary>
    public bool? Rented { get; init; }

    /// <summary>TechieRag, as an older screen sends it.</summary>
    public bool? TechieRag { get; init; }

    /// <summary>What makes the scene, one of <see cref="FilmMadeOn"/>.</summary>
    public string? MadeOn { get; init; }
}

/// <summary>One of the four steps from a story to a film.</summary>
/// <param name="Key">story, sheets, shots or film.</param>
/// <param name="Name">Its name on the screen.</param>
/// <param name="State">waiting, planned, working, done or failed.</param>
/// <param name="Done">How many are done.</param>
/// <param name="Planned">How many there will be.</param>
/// <param name="Text">What the badge says after the name.</param>
public sealed record FilmStepView(string Key, string Name, string State, int Done, int Planned, string Text);

/// <summary>The four steps, planned and done, and what keeps the film from starting.</summary>
/// <param name="Steps">Story, Sheets, Shots and Film.</param>
/// <param name="Cartoon">The look.</param>
/// <param name="Missing">What is missing, in plain words; empty when nothing is.</param>
/// <param name="People">The names of the story, for picking the cast.</param>
/// <param name="MadeOn">What makes the film; empty when it was not kept.</param>
public sealed record FilmPlanView(IReadOnlyList<FilmStepView> Steps, bool Cartoon, string Missing, IReadOnlyList<string> People, string MadeOn)
{
    /// <summary>Which silent shots are longer than one clip can be, how many parts each is made in, and on a line of its own the words of each part; empty when none is.</summary>
    public string Parts { get; init; } = string.Empty;

    /// <summary>Whether the story is plain text, so its scenes have to be written first.</summary>
    public bool Plain { get; init; }
}

/// <summary>Counts the four steps Story, Sheets, Shots and Film (BRD-376), the same way for Films and for Episodes on this Mac.</summary>
public static class FilmSteps
{
    /// <summary>Nothing was typed yet.</summary>
    internal static FilmPlanView Empty(bool aCartoon) => new([
        new("story", "Story", "waiting", 0, 1, "waiting"), new("sheets", "Sheets", "waiting", 0, 0, "waiting"),
        new("shots", "Shots", "waiting", 0, 0, "waiting"), new("film", "Film", "waiting", 0, 1, "waiting")], aCartoon, string.Empty, [], string.Empty);

    /// <summary>The story was typed but has no scenes that can be counted.</summary>
    internal static FilmPlanView Unread(bool aCartoon, string aProblem) => Empty(aCartoon) with
    {
        Steps = [new("story", "Story", aProblem.Length > 0 ? "failed" : "planned", 0, 1, aProblem.Length > 0 ? "not read" : "becomes scenes first"), .. Empty(aCartoon).Steps.Skip(1)], Missing = aProblem,
    };

    /// <summary>What the story will need, before it is made. An episode has no closing picture, so it gives 0 seconds for it; null is a film's own.</summary>
    internal static FilmPlanView Planned(CartoonStory aStory, bool aCartoon, string aMissing, double? aClosing = null) => View(aStory, aCartoon, 0, Sheets(aStory), 0, 0, false, null, aMissing, aClosing);

    /// <summary>Which silent shots take more than one clip of the version that moves them; empty when none does.</summary>
    internal static string Parts(CartoonStory aStory, LocalFilmModels? aModels)
    {
        if (aModels?.Move?.Of(TrStudio.Models.Enums.GenerationTaskType.ImageToVideo) is not { } vTask)
        {
            return string.Empty;
        }

        var vLong = aStory.Scenes.Where(aScene => !IsTalking(aScene)).Select(aScene => (aScene.Number, Seconds: Needed(aScene), Scene: aScene, About: aScene.Lines.Count > 0 ? "about " : string.Empty))
            .Select(aShot => (aShot.Number, aShot.Seconds, aShot.About, aShot.Scene, Parts: vTask.Parts(aShot.Seconds))).Where(aShot => aShot.Parts > 1).ToList();
        var vCounts = vLong.Select(aShot => string.Create(CultureInfo.InvariantCulture, $"hot {aShot.Number} lasts {aShot.About}{aShot.Seconds:0.#} seconds and is made in {aShot.Parts} parts")).ToList();
        var vWords = vLong.SelectMany(aShot => SilentParts.Actions(aShot.Scene, aShot.Parts).Select((aWords, aPart) => (aShot.Number, Part: aPart + 1, Words: aWords))).Where(aPart => aPart.Words.Length > 0)
            .Select(aPart => string.Create(CultureInfo.InvariantCulture, $"\nShot {aPart.Number}, part {aPart.Part}: {aPart.Words}"));
        return vLong.Count == 0 ? string.Empty : $"S{string.Join("; s", vCounts)}. Each part starts from the last picture of the one before.{string.Concat(vWords)}";
    }

    // The lines are about two and a half words a second.
    private static double Needed(CartoonScene aScene) => CartoonPrompt.Needed(aScene, aScene.Lines.Select(aLine => aLine.Words.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length / 2.5).ToList());

    /// <summary>What is planned and done of a film that was started.</summary>
    internal static FilmPlanView Of(CartoonStory aStory, bool aCartoon, FilmResult? aPlan, IReadOnlyList<CartoonSceneState> aScenes, bool aReady, double? aSeconds, double? aClosing = null)
        => View(aStory, aCartoon, aPlan?.Sheets.Count ?? 0, aPlan?.Subjects.Count ?? Sheets(aStory), aScenes.Count(aScene => aScene.State == CartoonStates.Done), aScenes.Count(aScene => aScene.State == CartoonStates.Failed), aReady, aSeconds, string.Empty, aClosing);

    /// <summary>Whether a speaker is seen while speaking; a voice that is only heard is laid under a silent shot.</summary>
    internal static bool IsTalking(CartoonScene aScene) => aScene.Lines.Any(aLine => aScene.People.Contains(aLine.By, StringComparer.OrdinalIgnoreCase));

    /// <summary>What the film asks of this Mac's own engines.</summary>
    internal static LocalFilmNeeds Needs(CartoonStory aStory)
    {
        return new(aStory.Scenes.Any(aScene => aScene.Lines.Count > 0), aStory.Scenes.Any(IsTalking), aStory.Scenes.Any(aScene => !IsTalking(aScene)),
            LocalEpisodePlan.LanguageCode(aStory.Language), aStory.Scenes.Select(aScene => aScene.Speakers.Count).DefaultIfEmpty(1).Max());
    }

    private static FilmPlanView View(CartoonStory aStory, bool aCartoon, int aSheets, int aAllSheets, int aShots, int aFailed, bool aReady, double? aSeconds, string aMissing, double? aClosing)
    {
        var vShots = aStory.Scenes.Count;
        // The film's own length is told once it is made.
        var vLength = aSeconds ?? aStory.Scenes.Sum(aScene => Math.Max(aScene.Seconds, Needed(aScene))) + (aClosing ?? CartoonClosingPicture.SecondsOf(aCartoon));
        return new([
            new("story", "Story", "done", 1, 1, "read"),
            Step("sheets", "Sheets", aSheets, aAllSheets, 0),
            Step("shots", "Shots", aShots, vShots, aFailed),
            new("film", "Film", aReady ? "done" : "planned", aReady ? 1 : 0, 1, $"{(aReady ? string.Empty : "about ")}{Length(vLength)}"),
        ], aCartoon, aMissing, aStory.Scenes.SelectMany(aScene => aScene.Names).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), aStory.MadeOn);
    }

    /// <summary>A step that is counted.</summary>
    internal static FilmStepView Step(string aKey, string aName, int aDone, int aPlanned, int aFailed) => new(aKey, aName,
        aFailed > 0 ? "failed" : aPlanned > 0 && aDone >= aPlanned ? "done" : aDone > 0 ? "working" : "planned", aDone, aPlanned,
        aPlanned > 0 && aDone >= aPlanned ? $"{aPlanned} done" : aDone > 0 || aFailed > 0 ? $"{aDone} of {aPlanned}{(aFailed > 0 ? $", {aFailed} not right" : string.Empty)}" : $"{aPlanned} planned");

    /// <summary>A length in words.</summary>
    internal static string Length(double aSeconds) => aSeconds < 55 ? string.Create(CultureInfo.InvariantCulture, $"{aSeconds:0} seconds")
        : Math.Round(aSeconds / 60, 1) is var vMinutes && vMinutes < 1.1 ? "1 minute" : string.Create(CultureInfo.InvariantCulture, $"{vMinutes:0.#} minutes");

    private static int Sheets(CartoonStory aStory)
    {
        try
        {
            return LocalFilmWriter.Count(aStory);
        }
        catch (InvalidDataException)
        {
            return 0;
        }
    }
}
