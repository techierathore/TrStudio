using TrStudio.Models.Enums;

namespace TrStudio.Models.Contracts;

/// <summary>
/// The voice consent of one character's recording, as Character library's Voice sample card shows it (31 Dec 2026): bound to this character
/// and this very recording, so a replaced recording starts without consent.
/// </summary>
public sealed class VoiceConsentState
{
    /// <summary>The character.</summary>
    public Guid CharacterId { get; set; }

    /// <summary>The recording the state is for (the character's voice sample now).</summary>
    public Guid? RecordingId { get; set; }

    /// <summary>"none" (no voice sample), "made" (TrStudio made it), "recording" (a real person's recording) or "unknown" (an old sample of unknown origin).</summary>
    public string Origin { get; set; } = "none";

    /// <summary>When the consent for this recording was given, if it is in force.</summary>
    public DateTime? GivenUtc { get; set; }

    /// <summary>When an earlier consent was given of which nothing says that it was for this recording. It has no effect; the card asks once more, beside the recording.</summary>
    public DateTime? GivenBeforeUtc { get; set; }

    /// <summary>The owner's choice for the character. Not chosen yet: no consent is taken. Under 18: the parent or guardian agrees. Adult: the person does.</summary>
    public CharacterAge Age { get; set; }

    /// <summary>The character's name.</summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary>Names the recording a voice consent action is for; the engine checks it is still the character's.</summary>
public sealed class CharacterVoiceConsentRequest
{
    /// <summary>The recording's asset id.</summary>
    public Guid RecordingId { get; set; }
}
