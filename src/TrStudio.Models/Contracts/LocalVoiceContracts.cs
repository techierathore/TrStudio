namespace TrStudio.Models.Contracts;

/// <summary>Request to connect to the local voice server (Hardware and Setup, "Local voice").</summary>
public class LocalVoiceConnectRequest
{
    /// <summary>The address it answers on, as typed (no address is written in the code).</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>The address the speech check answers on, as typed; null or empty keeps the one saved (REQ-UI-180, BRD-315).</summary>
    public string? SpeechCheckAddress { get; set; }
}

/// <summary>The answer of a local voice connect or check.</summary>
public class LocalVoiceConnectResult
{
    /// <summary>True when the local voice server answered.</summary>
    public bool Connected { get; set; }

    /// <summary>True when it also has its speech model loaded, so lines can be spoken now.</summary>
    public bool Ready { get; set; }

    /// <summary>The address checked (or kept).</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>A plain sentence for the screen: what happened and, when nothing answers, how to start it.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>True when the speech check (faster-whisper, started with the Local voice) answered (BRD-297).</summary>
    public bool SpeechCheckAnswers { get; set; }

    /// <summary>The speech check's address.</summary>
    public string SpeechCheckAddress { get; set; } = string.Empty;

    /// <summary>A plain sentence on the speech check: that it answers at its address, or that it does not and how it starts.</summary>
    public string SpeechCheckMessage { get; set; } = string.Empty;
}
