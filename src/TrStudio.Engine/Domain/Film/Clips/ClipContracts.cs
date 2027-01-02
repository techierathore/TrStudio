namespace TrStudio.Engine.Domain.Film.Clips;

/// <summary>A clip could not be made; the message is plain words for the screen.</summary>
public sealed class ClipException : Exception
{
    /// <summary>Initialises the exception.</summary>
    /// <param name="aMessage">The plain message.</param>
    /// <param name="aIsFinal">Another try cannot help: the reason lies in what was asked, or in a consent or safety rule.</param>
    public ClipException(string aMessage, bool aIsFinal = false) : base(aMessage) => IsFinal = aIsFinal;

    /// <summary>Whether another try cannot help.</summary>
    public bool IsFinal { get; }
}

/// <summary>One spoken line of a shot, in the order spoken.</summary>
/// <param name="Name">Who says it.</param>
/// <param name="Picture">The speaker's own picture, or null when the speaker is only heard.</param>
/// <param name="Sound">The line's WAV.</param>
public sealed record ClipTurn(string Name, string? Picture, string Sound);

/// <summary>What one shot asks for.</summary>
/// <param name="Prompt">The whole direction of the shot.</param>
/// <param name="ReferenceImages">The pictures of the people, the place and the prop, in order.</param>
/// <param name="ReferenceAudio">One WAV for each speaker in order; empty when nobody speaks.</param>
/// <param name="Width">Width.</param>
/// <param name="Height">Height.</param>
/// <param name="Frames">Frames at <see cref="ClipPlan.FramesPerSecond"/>.</param>
/// <param name="Seed">The seed.</param>
/// <param name="OutputPath">Where the MP4 goes.</param>
public sealed record ClipRequest(string Prompt, IReadOnlyList<string> ReferenceImages, IReadOnlyList<string> ReferenceAudio, int Width, int Height, int Frames, long Seed, string OutputPath)
{
    /// <summary>What the first picture of the shot shows; empty uses <see cref="Prompt"/>.</summary>
    public string Opening { get; init; } = string.Empty;

    /// <summary>The opening words for one speaker drawn alone out of several; without picture numbers.</summary>
    public string Alone { get; init; } = string.Empty;

    /// <summary>What has changed in the last picture of a silent shot; empty lets the movement run free.</summary>
    public string Closing { get; init; } = string.Empty;

    /// <summary>The small reaction a longer silent shot goes on to after <see cref="Closing"/>; empty keeps one movement.</summary>
    public string Settling { get; init; } = string.Empty;

    /// <summary>The movement between the first and the last picture; empty uses <see cref="Prompt"/>.</summary>
    public string Motion { get; init; } = string.Empty;

    /// <summary>The spoken lines in order; empty takes one line for each <see cref="ReferenceAudio"/>.</summary>
    public IReadOnlyList<ClipTurn> Turns { get; init; } = [];

    /// <summary>The picture of the place, one of <see cref="ReferenceImages"/>, or null.</summary>
    public string? Place { get; init; }

    /// <summary>How many people the shot shows. With more than one, each speaker talks in a picture of their own.</summary>
    public int People { get; init; } = 1;

    /// <summary>The look is the saved cartoon's, not real people.</summary>
    public bool Cartoon { get; init; }
}

/// <summary>What one shot gave.</summary>
/// <param name="OutputPath">The MP4.</param>
/// <param name="Elapsed">How long it took.</param>
/// <param name="PeakMemoryGb">Memory in use at the worst moment, or null.</param>
public sealed record ClipResult(string OutputPath, TimeSpan Elapsed, decimal? PeakMemoryGb);
