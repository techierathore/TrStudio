using System.Text.Json.Serialization;

namespace TrStudio.Models.Contracts;

/// <summary>The version of the local studio's shared contract (BRD-374). A changed name or signature needs a new version.</summary>
public static class StudioContract
{
    /// <summary>The version every module of the local studio is built against.</summary>
    public const string Version = "2.0.0";
}

/// <summary>Why a studio call did not do what was asked. Never reported as a success.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StudioErrorCode>))]
public enum StudioErrorCode
{
    /// <summary>No reason was given; treat as a failure.</summary>
    Unknown,

    /// <summary>The part of the app that does this is not there yet.</summary>
    NotAvailable,

    /// <summary>Nothing with this id belongs to this user; somebody else's id gets the same answer.</summary>
    NotFound,

    /// <summary>The request itself is wrong.</summary>
    InvalidRequest,

    /// <summary>The user may not do this.</summary>
    PermissionDenied,

    /// <summary>The chosen version's files are not all here.</summary>
    ModelNotReady,

    /// <summary>The chosen version cannot run in this app.</summary>
    ModelIncompatible,

    /// <summary>The chosen version does not take this input or this setting.</summary>
    InputNotSupported,

    /// <summary>The chosen version needs more memory than this Mac can give it.</summary>
    NotEnoughMemory,

    /// <summary>The disk has no room.</summary>
    NotEnoughDisk,

    /// <summary>A real person's current consent for this very picture or recording is missing or withdrawn.</summary>
    ConsentMissing,

    /// <summary>The safety check refused the request.</summary>
    SafetyRefused,

    /// <summary>A file's bytes are not the ones that were checked.</summary>
    BytesChanged,

    /// <summary>A preview is too old, or the files changed since it was made.</summary>
    PreviewExpired,

    /// <summary>The files are in use.</summary>
    InUse,

    /// <summary>The network, or the server a download comes from, did not answer.</summary>
    NetworkFailed,

    /// <summary>The chosen text provider did not answer.</summary>
    ProviderUnreachable,

    /// <summary>The local voice could not start.</summary>
    VoiceNotReady,

    /// <summary>The microphone may not be used.</summary>
    MicrophoneRefused,

    /// <summary>The engine started and failed.</summary>
    EngineFailed,
}

/// <summary>A failure as the screens show it.</summary>
/// <param name="Code">The reason.</param>
/// <param name="Message">One plain line for the screen.</param>
/// <param name="CanRetry">Whether the same request may work when sent again.</param>
/// <param name="Detail">The engine's own words, for the log; never a key or a path of another user.</param>
public sealed record StudioError(StudioErrorCode Code, string Message, bool CanRetry = false, string? Detail = null);

/// <summary>Thrown by every studio call that fails before there is a job or a stream to report the failure on.</summary>
public sealed class StudioContractException : Exception
{
    /// <summary>Creates the failure.</summary>
    /// <param name="aError">What went wrong.</param>
    /// <param name="aInner">The cause.</param>
    public StudioContractException(StudioError aError, Exception? aInner = null) : base(aError.Message, aInner) => Error = aError;

    /// <summary>What went wrong.</summary>
    public StudioError Error { get; }
}

/// <summary>One event of a studio stream. Numbers start at 1 and rise by 1; exactly one event, the last, has <see cref="IsLast"/>.</summary>
public interface IStudioEvent
{
    /// <summary>The event's number in its stream.</summary>
    long Sequence { get; }

    /// <summary>Whether the stream ends with this event.</summary>
    bool IsLast { get; }
}

/// <summary>The answer of a route that starts a stream.</summary>
/// <param name="StreamId">The stream to read events from.</param>
public sealed record StudioStreamStarted(Guid StreamId);

/// <summary>The answer of an events route: the events after the number asked for. An empty page means nothing new yet.</summary>
/// <typeparam name="TEvent">The kind of event.</typeparam>
/// <param name="Events">The events, in order.</param>
/// <param name="Next">The number to ask after next time.</param>
/// <param name="Ended">Whether the last event has been given.</param>
public sealed record StudioEventPage<TEvent>(IReadOnlyList<TEvent> Events, long Next, bool Ended) where TEvent : IStudioEvent;
