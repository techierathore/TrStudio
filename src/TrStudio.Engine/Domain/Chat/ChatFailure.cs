using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>The failures of Chat, each with one plain line.</summary>
internal static class ChatFailure
{
    /// <summary>The detail of an answer that was cut off.</summary>
    public const string NoRoom = "finish reason: length";

    public static StudioContractException NoChat() => Of(StudioErrorCode.NotFound, "This chat is not there.");

    public static StudioContractException Invalid(string aLine) => Of(StudioErrorCode.InvalidRequest, aLine);

    public static StudioContractException Of(StudioErrorCode aCode, string aLine, bool aCanRetry = false, string? aDetail = null, Exception? aInner = null) =>
        new(new StudioError(aCode, aLine, aCanRetry, aDetail), aInner);

    /// <summary>The model stopped because it had no room left. The words that came are kept, marked as not whole.</summary>
    public static StudioContractException CutOff() =>
        Of(StudioErrorCode.EngineFailed, "The answer stopped because the model has no room for more. Shorten the chat, or ask for a shorter answer.", true, NoRoom);
}
