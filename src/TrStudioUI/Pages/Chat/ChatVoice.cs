using System.Text.RegularExpressions;
using System.Threading.Channels;
using Microsoft.JSInterop;
using TrStudio.Models.Contracts;

namespace TrStudioUI.Pages.Chat;

/// <summary>
/// Speech in and out for one chat, through the app's own voice (BRD-380, BRD-381). When the microphone or the voice is not there, it says so in one
/// line and the text box works as before. Anything that is heard or spoken stops at once on <see cref="InterruptAsync"/>.
/// </summary>
internal sealed partial class ChatVoice : IAsyncDisposable
{
    private const int SampleRate = 16000;
    private const int ShortestPart = 40;

    private readonly ChatClient objClient;
    private readonly Func<Task> objChanged;
    private readonly IJSObjectReference objSound;
    private readonly DotNetObjectReference<ChatVoice> objSelf;
    private Channel<byte[]>? objHeard;
    private CancellationTokenSource? objListening;
    private Channel<string>? objToSay;
    private CancellationTokenSource? objSpeaking;
    private Task objInterrupting = Task.CompletedTask;
    private string strPending = string.Empty;

    public ChatVoice(ChatClient aClient, IJSObjectReference aSound, Func<Task> aChanged)
    {
        objClient = aClient;
        objSound = aSound;
        objChanged = aChanged;
        objSelf = DotNetObjectReference.Create(this);
    }

    /// <summary>The voice that speaks; empty when none is chosen.</summary>
    public string VoiceId { get; set; } = string.Empty;

    /// <summary>The language: en, hi or hinglish.</summary>
    public string Language { get; set; } = "en";

    public bool IsListening => objListening is not null;

    public bool IsSpeaking => objSpeaking is not null;

    /// <summary>Ends when no interruption is on its way any more: a late one would end what is heard or spoken next.</summary>
    public Task Quiet => objInterrupting;

    /// <summary>What went wrong, in one line; null when nothing did.</summary>
    public string? Problem { get; private set; }

    /// <summary>Listens until the user stops talking, and gives the words. An empty text means nothing was heard or it failed; see <see cref="Problem"/>.</summary>
    public async Task<string> ListenAsync(Guid aSessionId, Func<string, Task> aPartial)
    {
        Problem = null;
        using var vStop = new CancellationTokenSource();
        objListening = vStop;
        var vSound = objHeard = Channel.CreateUnbounded<byte[]>();
        var vWords = new List<string>();
        Guid? vStream = null;
        try
        {
            // The microphone comes first: without it the voice need not start at all.
            var vReason = await objSound.InvokeAsync<string?>("startMicrophone", objSelf, SampleRate);
            if (vReason is not null)
            {
                Problem = vReason switch
                {
                    "refused" => "The microphone may not be used. Allow it in System Settings, Privacy & Security, Microphone. You can type instead.",
                    "missing" => "No microphone was found. You can type instead.",
                    _ => "The microphone could not start. You can type instead.",
                };
                return string.Empty;
            }

            // The system may have asked the user first. When the chat was left meanwhile, nothing is listened to.
            vStop.Token.ThrowIfCancellationRequested();
            await objChanged();
            vStream = await objClient.ListenAsync(new StudioListenRequest { SessionId = aSessionId, Language = Language, SampleRate = SampleRate });
            var vSending = SendSoundAsync(vStream.Value, vSound.Reader, vStop.Token);
            await foreach (var vEvent in objClient.HeardAsync(vStream.Value, vStop.Token))
            {
                switch (vEvent.Kind)
                {
                    case StudioListenEventKind.Partial:
                        await aPartial(string.Join(" ", vWords.Append(vEvent.Text ?? string.Empty)));
                        break;
                    case StudioListenEventKind.Final:
                        vWords.Add(vEvent.Text ?? string.Empty);
                        await aPartial(string.Join(" ", vWords));
                        break;
                    case StudioListenEventKind.Failed:
                        Problem = (vEvent.Error?.Message ?? "Listening failed.") + " You can type instead.";
                        break;
                }
            }

            vSound.Writer.TryComplete();
            await vSending;
        }
        catch (StudioContractException vException)
        {
            Problem = vStop.IsCancellationRequested ? Problem : vException.Error.Message + " You can type instead.";
        }
        catch (OperationCanceledException)
        {
            // Interrupted.
        }
        catch (JSException)
        {
            Problem = "The microphone could not start. You can type instead.";
        }
        finally
        {
            objListening = ReferenceEquals(objListening, vStop) ? null : objListening;
            vSound.Writer.TryComplete();
            await CallSoundAsync("stopMicrophone");
        }

        return string.Join(" ", vWords).Trim();
    }

    /// <summary>The user stopped talking: the rest of the sound is sent, and the words come.</summary>
    public async Task FinishListeningAsync()
    {
        await CallSoundAsync("stopMicrophone");
        objHeard?.Writer.TryComplete();
    }

    /// <summary>Called by the page's script with a piece of sound: 16-bit, one channel, little-endian.</summary>
    [JSInvokable]
    public void OnSound(byte[] aSound) => objHeard?.Writer.TryWrite(aSound);

    /// <summary>Takes the next words of an answer; each finished sentence is spoken while the rest is still being written.</summary>
    public void Say(Guid aSessionId, string aText)
    {
        strPending += aText;
        for (var vEnd = SentenceEnd(strPending); vEnd > 0; vEnd = SentenceEnd(strPending))
        {
            Speak(aSessionId, strPending[..vEnd]);
            strPending = strPending[vEnd..];
        }
    }

    /// <summary>The answer has ended: what is left is spoken too.</summary>
    public void FinishSaying(Guid aSessionId)
    {
        Speak(aSessionId, strPending);
        strPending = string.Empty;
        objToSay?.Writer.TryComplete();
    }

    /// <summary>Ends speaking and listening now.</summary>
    public Task InterruptAsync(Guid? aSessionId)
    {
        strPending = string.Empty;
        if (!IsListening && !IsSpeaking)
        {
            return Task.CompletedTask;
        }

        var vMine = EndAsync(aSessionId);
        objInterrupting = Task.WhenAll(objInterrupting, vMine);
        return vMine;
    }

    private async Task EndAsync(Guid? aSessionId)
    {
        objSpeaking?.Cancel();
        objSpeaking = null;
        objToSay?.Writer.TryComplete();
        objToSay = null;
        objListening?.Cancel();
        await CallSoundAsync("stopPlaying");
        await CallSoundAsync("stopMicrophone");
        if (aSessionId is { } vSession)
        {
            try
            {
                await objClient.InterruptAsync(vSession);
            }
            catch (StudioContractException)
            {
                // The sound is off already; there is nothing more to stop.
            }
        }

        await objChanged();
    }

    /// <summary>Ends the sound with the page.</summary>
    public async ValueTask DisposeAsync()
    {
        objListening?.Cancel();
        objSpeaking?.Cancel();
        await CallSoundAsync("stopPlaying");
        await CallSoundAsync("stopMicrophone");
        objSelf.Dispose();
    }

    private void Speak(Guid aSessionId, string aText)
    {
        var vText = Marks().Replace(aText, string.Empty).Trim();
        if (vText.Length == 0 || VoiceId.Length == 0)
        {
            return;
        }

        if (objToSay is null)
        {
            Problem = null;
            objToSay = Channel.CreateUnbounded<string>();
            objSpeaking = new CancellationTokenSource();
            _ = SpeakAllAsync(aSessionId, objToSay, objSpeaking);
        }

        objToSay.Writer.TryWrite(vText);
    }

    private async Task SpeakAllAsync(Guid aSessionId, Channel<string> aToSay, CancellationTokenSource aStop)
    {
        // One answer keeps one voice, also when another one is chosen while it is spoken.
        var (vVoice, vLanguage) = (VoiceId, Language);
        try
        {
            await foreach (var vText in aToSay.Reader.ReadAllAsync(aStop.Token))
            {
                await foreach (var vEvent in objClient.SpeakAsync(new StudioSpeakRequest { SessionId = aSessionId, Text = vText, VoiceId = vVoice, Language = vLanguage }, aStop.Token))
                {
                    if (vEvent is { Kind: StudioSpeakEventKind.Audio, Audio: { } vSound })
                    {
                        aStop.Token.ThrowIfCancellationRequested();
                        await objSound.InvokeVoidAsync("play", vSound, vEvent.SampleRate ?? 24000);
                    }
                    else if (vEvent.Kind == StudioSpeakEventKind.Failed)
                    {
                        throw new StudioContractException(vEvent.Error ?? new StudioError(StudioErrorCode.VoiceNotReady, "The voice stopped."));
                    }
                }
            }

            await objSound.InvokeVoidAsync("playedOut");
        }
        catch (StudioContractException vException)
        {
            // What was interrupted belongs to a chat or an answer that is over.
            Problem = ReferenceEquals(objSpeaking, aStop) ? vException.Error.Message + " The answer stays as text." : Problem;
        }
        catch (Exception vException) when (vException is OperationCanceledException or JSException or JSDisconnectedException or ObjectDisposedException)
        {
            // Interrupted, or the page is gone.
        }
        finally
        {
            aToSay.Writer.TryComplete();
            if (ReferenceEquals(objSpeaking, aStop))
            {
                objSpeaking = null;
                objToSay = null;
            }

            aStop.Dispose();
            await objChanged();
        }
    }

    private async Task SendSoundAsync(Guid aStreamId, ChannelReader<byte[]> aSound, CancellationToken aStop)
    {
        var vNumber = 0L;
        try
        {
            await foreach (var vPiece in aSound.ReadAllAsync(aStop))
            {
                await objClient.SendSoundAsync(aStreamId, new StudioListenAudio(++vNumber, vPiece, false));
            }

            await objClient.SendSoundAsync(aStreamId, new StudioListenAudio(++vNumber, [], true));
        }
        catch (Exception vException) when (vException is OperationCanceledException or StudioContractException)
        {
            // The events of the stream say what happened.
        }
    }

    private async Task CallSoundAsync(string aName)
    {
        try
        {
            await objSound.InvokeVoidAsync(aName);
        }
        catch (Exception vException) when (vException is JSException or JSDisconnectedException or ObjectDisposedException or OperationCanceledException)
        {
            // The page is gone, and its sound with it.
        }
    }

    /// <summary>Where the first sentence that is long enough ends; 0 when none has ended yet.</summary>
    private static int SentenceEnd(string aText)
    {
        for (var vAt = ShortestPart; vAt < aText.Length - 1; vAt++)
        {
            if (aText[vAt] == '\n' || (aText[vAt] is '.' or '?' or '!' or '।' && char.IsWhiteSpace(aText[vAt + 1])))
            {
                return vAt + 1;
            }
        }

        return 0;
    }

    [GeneratedRegex(@"[*#`|>~\[\]]+", RegexOptions.None, 1000)]
    private static partial Regex Marks();
}
