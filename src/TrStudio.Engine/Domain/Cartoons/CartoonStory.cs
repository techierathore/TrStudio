using System.Text.Json.Serialization;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>One spoken line of a scene: who says it and the words, exactly as the story has them.</summary>
/// <param name="By">The speaker's name as the story writes it.</param>
/// <param name="Words">The words.</param>
public sealed record CartoonLine(string By, string Words);

/// <summary>One scene of a cartoon: one clip of the video program, never joined with another, dropped or moved (BRD-335, BRD-340).</summary>
public sealed class CartoonScene
{
    /// <summary>The scene's place in the story, from 1.</summary>
    public int Number { get; set; }

    /// <summary>The people seen, in the story's order.</summary>
    public List<string> People { get; set; } = new();

    /// <summary>Where the scene is.</summary>
    public string Place { get; set; } = string.Empty;

    /// <summary>Who stands where and where every hand is.</summary>
    public string Hands { get; set; } = string.Empty;

    /// <summary>The things in the scene, when the story lists them apart.</summary>
    public string Props { get; set; } = string.Empty;

    /// <summary>What happens.</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>Original shot direction, before combining it with the list of actions for Cartoon reels.</summary>
    internal string? OriginalSeen { get; init; }

    /// <summary>The spoken lines, in order.</summary>
    public List<CartoonLine> Lines { get; set; } = new();

    /// <summary>Words the story wants drawn over the picture, or empty.</summary>
    public string OnScreenText { get; set; } = string.Empty;

    /// <summary>The seconds the story asks for a scene nobody speaks in, or 0 when it does not say.</summary>
    public double Seconds { get; set; }

    /// <summary>Every name the scene needs: the people seen, then anyone who only speaks.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Names => People.Concat(Lines.Select(aLine => aLine.By)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The speakers, each once, in the order they first speak.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Speakers => Lines.Select(aLine => aLine.By).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The scene's spoken words in one string.</summary>
    [JsonIgnore]
    public string Words => string.Join(" ", Lines.Select(aLine => aLine.Words));
}

/// <summary>A story with its scenes, ready to be made.</summary>
public sealed class CartoonStory
{
    /// <summary>The title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The language of the spoken lines, e.g. Hindi.</summary>
    public string Language { get; set; } = "English";

    /// <summary>The words of the closing picture when the story names them, or empty (then the last spoken line is used).</summary>
    public string EndText { get; set; } = string.Empty;

    /// <summary>Other clothes for this story only, by the person's name.</summary>
    public Dictionary<string, string> Looks { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The scenes, in order.</summary>
    public List<CartoonScene> Scenes { get; set; } = new();

    /// <summary>The words on the closing picture: the story's own, else its last spoken line, else its title (BRD-342).</summary>
    [JsonIgnore]
    public string ClosingWords => EndText.Trim().Length > 0
        ? EndText.Trim()
        : Scenes.SelectMany(aScene => aScene.Lines).LastOrDefault()?.Words ?? Title;
}

/// <summary>What reading a story gave: the story, or that it is plain text, or why it cannot be used.</summary>
/// <param name="Story">The story with scenes, or null.</param>
/// <param name="IsPlainText">True when the text has no scenes, so the text model has to write them (BRD-336).</param>
/// <param name="Problem">A plain sentence when the file cannot be used, else null.</param>
public sealed record CartoonReadResult(CartoonStory? Story, bool IsPlainText, string? Problem);
