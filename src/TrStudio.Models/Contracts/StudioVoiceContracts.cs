using System.Text.Json.Serialization;

namespace TrStudio.Models.Contracts;

/// <summary>How the app's own voice stands.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioVoiceState>))]
public enum StudioVoiceState
{
    /// <summary>It is not running; the first use starts it.</summary>
    Stopped,

    /// <summary>It is starting.</summary>
    Starting,

    /// <summary>It can speak and listen.</summary>
    Ready,

    /// <summary>It could not start.</summary>
    Failed,
}

/// <summary>How the app's own voice stands, for the screen.</summary>
/// <param name="State">The state.</param>
/// <param name="Line">One plain line.</param>
/// <param name="Error">Why it could not start.</param>
public sealed record StudioVoiceStatus(StudioVoiceState State, string Line, StudioError? Error = null);

/// <summary>Turns speech into text on this Mac.</summary>
public sealed record StudioListenRequest
{
    /// <summary>The session that interrupt names: a chat session, or an id the screen made.</summary>
    public Guid SessionId { get; set; }

    /// <summary>The exact speech-in version; null takes the one chosen in the app.</summary>
    public string? ModelVersionId { get; set; }

    /// <summary>The language, for example en, hi or hinglish; null lets the model tell.</summary>
    public string? Language { get; set; }

    /// <summary>The samples in a second of the sound that is sent: 16-bit, one channel, little-endian.</summary>
    public int SampleRate { get; set; } = 16000;
}

/// <summary>One piece of microphone sound, for the route that takes it.</summary>
/// <param name="Sequence">The piece's number, from 1.</param>
/// <param name="Audio">The samples.</param>
/// <param name="IsLast">Whether the user stopped talking.</param>
public sealed record StudioListenAudio(long Sequence, byte[] Audio, bool IsLast);

/// <summary>What a listening event says.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioListenEventKind>))]
public enum StudioListenEventKind
{
    /// <summary>The voice is starting.</summary>
    Starting,

    /// <summary>The microphone sound is being taken.</summary>
    Listening,

    /// <summary>Text that may still change; it replaces the partial text before it.</summary>
    Partial,

    /// <summary>A sentence that no longer changes; it is added to the ones before it.</summary>
    Final,

    /// <summary>The end: all the sound was heard.</summary>
    Completed,

    /// <summary>The end: it was interrupted. The final sentences so far count.</summary>
    Interrupted,

    /// <summary>The end: it failed.</summary>
    Failed,
}

/// <summary>One event while listening.</summary>
public sealed record StudioListenEvent : IStudioEvent
{
    /// <inheritdoc/>
    public long Sequence { get; init; }

    /// <summary>What it says.</summary>
    public StudioListenEventKind Kind { get; init; }

    /// <summary>The text of a partial or final event; the whole text on Completed.</summary>
    public string? Text { get; init; }

    /// <summary>The language that was heard, when known.</summary>
    public string? Language { get; init; }

    /// <summary>Why it failed.</summary>
    public StudioError? Error { get; init; }

    /// <inheritdoc/>
    public bool IsLast => Kind is StudioListenEventKind.Completed or StudioListenEventKind.Interrupted or StudioListenEventKind.Failed;
}

/// <summary>Speaks text on this Mac.</summary>
public sealed record StudioSpeakRequest
{
    /// <summary>The session that interrupt names: a chat session, or an id the screen made.</summary>
    public Guid SessionId { get; set; }

    /// <summary>What to say.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>A preset voice's id or a cloned voice's id, as in VoiceSynthesizeRequest.</summary>
    public string VoiceId { get; set; } = string.Empty;

    /// <summary>The character that speaks; the server checks that voice's consent itself.</summary>
    public Guid? CharacterId { get; set; }

    /// <summary>The exact speech-out version; null takes the one chosen in the app.</summary>
    public string? ModelVersionId { get; set; }

    /// <summary>The language: en, hi or hinglish.</summary>
    public string Language { get; set; } = "en";

    /// <summary>The speed, 1 is normal.</summary>
    public double Speed { get; set; } = 1;

    /// <summary>Whether the finished speech is kept in the user's library, as Films needs.</summary>
    public bool KeepInLibrary { get; set; }

    /// <summary>The project a kept file goes to.</summary>
    public Guid? ProjectId { get; set; }
}

/// <summary>What a speaking event says.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioSpeakEventKind>))]
public enum StudioSpeakEventKind
{
    /// <summary>The voice is starting.</summary>
    Starting,

    /// <summary>A piece of sound to play after the ones before it.</summary>
    Audio,

    /// <summary>The end: everything was said.</summary>
    Completed,

    /// <summary>The end: it was interrupted. Nothing is kept in the library.</summary>
    Interrupted,

    /// <summary>The end: it failed. Nothing is kept in the library.</summary>
    Failed,
}

/// <summary>One event while speaking.</summary>
public sealed record StudioSpeakEvent : IStudioEvent
{
    /// <inheritdoc/>
    public long Sequence { get; init; }

    /// <summary>What it says.</summary>
    public StudioSpeakEventKind Kind { get; init; }

    /// <summary>The sound of an Audio event: 16-bit, one channel, little-endian.</summary>
    public byte[]? Audio { get; init; }

    /// <summary>The samples in a second of <see cref="Audio"/>.</summary>
    public int? SampleRate { get; init; }

    /// <summary>On Completed: the file in the library, when it was to be kept.</summary>
    public Guid? AssetId { get; init; }

    /// <summary>On Completed: the length in seconds.</summary>
    public double? Seconds { get; init; }

    /// <summary>Why it failed.</summary>
    public StudioError? Error { get; init; }

    /// <inheritdoc/>
    public bool IsLast => Kind is StudioSpeakEventKind.Completed or StudioSpeakEventKind.Interrupted or StudioSpeakEventKind.Failed;
}
