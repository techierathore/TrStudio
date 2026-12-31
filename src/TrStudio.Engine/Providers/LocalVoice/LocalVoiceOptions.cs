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

        return vOptions;
    }
}
