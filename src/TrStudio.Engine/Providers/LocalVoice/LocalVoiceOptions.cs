using Microsoft.Extensions.Configuration;

namespace TrStudio.Engine.Providers.LocalVoice;

/// <summary>Settings of the local voice server (section <c>LocalVoice</c>): where it listens and how long one line may take.</summary>
public class LocalVoiceOptions
{
    /// <summary>Base address of the speech check (BRD-297). Empty until the Operator saves one: no address is written in the code (BRD-320).</summary>
    public string SpeechCheckUrl { get; set; } = string.Empty;

    /// <summary>Base address of the local voice server. Empty until the Operator saves one (BRD-320).</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Minutes one spoken line may take before it is given up (the lines queue, so keep this generous).</summary>
    public int SpeakTimeoutMinutes { get; set; } = 10;

    /// <summary>The folder of the app's own voice component; empty takes the one inside the app (<see cref="VoiceComponent.DefaultFolder"/>).</summary>
    public string ComponentFolder { get; set; } = string.Empty;

    /// <summary>Where the app's own voice keeps its working files while it runs; empty takes a folder below the app's data folder.</summary>
    public string WorkFolder { get; set; } = string.Empty;

    /// <summary>How long one start of a helper may take before it is given up.</summary>
    public TimeSpan StartWait { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>How often one use tries to start a helper, the first time included.</summary>
    public int StartAttempts { get; set; } = 2;

    /// <summary>How long a helper has to end by itself, or to confirm a cancel, before it is ended.</summary>
    public TimeSpan StopWait { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>How long loading a model may take.</summary>
    public TimeSpan LoadWait { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>How long a use waits for its turn in the queue for heavy models.</summary>
    public TimeSpan TurnWait { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>Builds the options from configuration (keys <c>LocalVoice:BaseUrl</c>, <c>LocalVoice:SpeakTimeoutMinutes</c>); missing keys keep their defaults.</summary>
    /// <param name="aConfiguration">The application configuration.</param>
    /// <returns>The options.</returns>
    public static LocalVoiceOptions FromConfiguration(IConfiguration aConfiguration)
    {
        var vOptions = new LocalVoiceOptions();
        var vUrl = aConfiguration["LocalVoice:BaseUrl"];
        if (!string.IsNullOrWhiteSpace(vUrl))
        {
            vOptions.BaseUrl = vUrl.Trim();
        }

        var vSpeechUrl = aConfiguration[SpeechCheckClient.SettingKey];
        if (!string.IsNullOrWhiteSpace(vSpeechUrl))
        {
            vOptions.SpeechCheckUrl = vSpeechUrl.Trim();
        }

        if (int.TryParse(aConfiguration["LocalVoice:SpeakTimeoutMinutes"], out var vMinutes) && vMinutes > 0)
        {
            vOptions.SpeakTimeoutMinutes = vMinutes;
        }

        vOptions.ComponentFolder = aConfiguration["LocalVoice:ComponentFolder"]?.Trim() ?? string.Empty;
        var vData = aConfiguration[Infrastructure.Data.LocalStoreOptions.DataFolderKey];
        vOptions.WorkFolder = string.IsNullOrWhiteSpace(vData) ? string.Empty : Path.Combine(vData, "voice-work");
        return vOptions;
    }
}
