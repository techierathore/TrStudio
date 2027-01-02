using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Providers.LocalVoice;

/// <summary>The app's own voice could not do what was asked; it carries the reason the screens show.</summary>
public class VoiceFaultException : LocalVoiceException
{
    /// <summary>Creates the failure.</summary>
    /// <param name="aError">The reason.</param>
    /// <param name="aInner">The cause.</param>
    public VoiceFaultException(StudioError aError, Exception? aInner = null) : base(aError.Message, aInner) => Error = aError;

    /// <summary>The reason.</summary>
    public StudioError Error { get; }

    internal static VoiceFaultException Of(StudioErrorCode aCode, string aMessage, bool aCanRetry = false, string? aDetail = null, Exception? aInner = null)
        => new(new StudioError(aCode, aMessage, aCanRetry, aDetail), aInner);
}

/// <summary>The helper ended while something was asked of it.</summary>
internal sealed class VoiceHelperGoneException(string aRole) : VoiceFaultException(new StudioError(StudioErrorCode.EngineFailed, "The Local voice stopped unexpectedly. Press again; TrStudio starts it once more.", true, $"The {aRole} helper ended."));
