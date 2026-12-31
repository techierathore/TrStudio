using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Providers.LocalVoice;

/// <summary>
/// What Hardware and Setup does with the local voice server: check the kept address, or take a new one and check it. The address is
/// kept as typed (the server may be started right after), and the message says plainly what answered.
/// </summary>
public static class LocalVoiceConnection
{
    /// <summary>Loads the kept address and checks it.</summary>
    /// <param name="aClient">The local voice client.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The result.</returns>
    public static async Task<LocalVoiceConnectResult> CheckSavedAsync(LocalVoiceClient aClient, CancellationToken aCancellationToken = default)
    {
        await aClient.LoadSavedAsync(aCancellationToken).ConfigureAwait(false);
        return await CheckAsync(aClient, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>Keeps the address, then checks it.</summary>
    /// <param name="aClient">The local voice client.</param>
    /// <param name="aAddress">The address typed.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The result.</returns>
    /// <param name="aSpeechAddress">The speech check's address as typed, or null to keep the saved one.</param>
    public static async Task<LocalVoiceConnectResult> ConnectAsync(LocalVoiceClient aClient, string? aAddress, CancellationToken aCancellationToken = default, string? aSpeechAddress = null)
    {
        try
        {
            await aClient.SaveBaseUrlAsync((aAddress ?? string.Empty).Trim().TrimEnd('/'), aCancellationToken).ConfigureAwait(false);
            if (aClient.Speech is { } vSpeech && !string.IsNullOrWhiteSpace(aSpeechAddress))
            {
                await vSpeech.SaveBaseUrlAsync(aSpeechAddress, aCancellationToken).ConfigureAwait(false);
            }
        }
        catch (LocalVoiceException vException)
        {
            return new LocalVoiceConnectResult { Address = (aAddress ?? string.Empty).Trim(), Message = vException.Message };
        }
        catch (SpeechCheckException vException)
        {
            return new LocalVoiceConnectResult { Address = (aAddress ?? string.Empty).Trim(), Message = vException.Message };
        }

        return await CheckAsync(aClient, aCancellationToken).ConfigureAwait(false);
    }

    /// <summary>What Hardware and Setup says of the speech check that starts with the voice (BRD-297).</summary>
    private static async Task<(bool Answers, string Address, string Message)> SpeechAsync(SpeechCheckClient? aSpeech, CancellationToken aCancellationToken)
    {
        if (aSpeech is null)
        {
            return (false, string.Empty, string.Empty);
        }

        await aSpeech.LoadSavedAsync(aCancellationToken).ConfigureAwait(false);
        var vHealth = await aSpeech.CheckAsync(aCancellationToken).ConfigureAwait(false);
        var vAddress = aSpeech.BaseUrl;
        if (vHealth.Ready)
        {
            return (true, vAddress, $"Speech check: answers at {vAddress} (faster-whisper large-v3)");
        }

        return (false, vAddress, vHealth.Reachable
            ? $"Speech check: answers at {vAddress}, still loading its model"
            : vAddress.Length == 0
                ? "Speech check: no address is saved. Type it below, or pick a server that has a TrStudio helper."
                : $"Speech check: does not answer at {vAddress}. It starts with the Local voice (bash tools/local-voice/start.sh on that machine).");
    }

    private static async Task<LocalVoiceConnectResult> CheckAsync(LocalVoiceClient aClient, CancellationToken aCancellationToken)
    {
        var vHealth = await aClient.CheckAsync(aCancellationToken).ConfigureAwait(false);
        var vAddress = aClient.BaseUrl;
        var vSpeech = await SpeechAsync(aClient.Speech, aCancellationToken).ConfigureAwait(false);
        if (!vHealth.Reachable)
        {
            return new LocalVoiceConnectResult
            {
                Address = vAddress,
                Message = vAddress.Length == 0
                    ? LocalVoiceClient.NoAddressMessage
                    : $"Nothing answered at {vAddress}. Start the local voice (bash tools/local-voice/start.sh on that machine), or check the address.",
                SpeechCheckAnswers = vSpeech.Answers,
                SpeechCheckAddress = vSpeech.Address,
                SpeechCheckMessage = vSpeech.Message
            };
        }

        return new LocalVoiceConnectResult
        {
            Connected = true,
            Ready = vHealth.Ready,
            Address = vAddress,
            SpeechCheckAnswers = vSpeech.Answers,
            SpeechCheckAddress = vSpeech.Address,
            SpeechCheckMessage = vSpeech.Message,
            Message = vHealth.Ready
                ? $"Connected at {vAddress}."
                : $"Connected at {vAddress}. {vHealth.Message}"
        };
    }
}
