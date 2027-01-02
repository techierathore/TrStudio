using System.Threading.Channels;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Voice;

/// <summary>
/// Keeps the events of a listening or speaking stream until the page has read them: the app's own routes give whole answers, so a page asks for the
/// next events again and again. Every stream belongs to the user who started it. One nobody asks about for five minutes is ended, so a page that is
/// gone leaves neither an open microphone nor a voice that speaks to nobody.
/// </summary>
/// <param name="aVoice">The app's own voice.</param>
/// <param name="aClock">The clock; null takes the system's.</param>
public sealed class StudioVoiceStreams(IStudioVoiceService aVoice, TimeProvider? aClock = null) : IAsyncDisposable
{
    /// <summary>How long a stream waits for its reader.</summary>
    public static readonly TimeSpan Unread = TimeSpan.FromMinutes(5);

    private const int MostStreams = 8;
    private const int MostPieces = 600;

    private readonly TimeProvider objClock = aClock ?? TimeProvider.System;
    private readonly object objLock = new();
    private readonly Dictionary<Guid, Stream> objStreams = [];

    /// <summary>Starts to speak.</summary>
    /// <param name="aRequest">The words and the voice.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <returns>The stream.</returns>
    /// <exception cref="StudioContractException">The request is refused.</exception>
    public StudioStreamStarted Speak(StudioSpeakRequest aRequest, string aUserId)
        => Start(aUserId, null, aStop => aVoice.SpeakAsync(aRequest, aUserId, aStop), aError => new StudioSpeakEvent { Kind = StudioSpeakEventKind.Failed, Error = aError }, (aEvent, aNumber) => aEvent with { Sequence = aNumber });

    /// <summary>Starts to listen; the sound comes with <see cref="Take"/>.</summary>
    /// <param name="aRequest">The session and the language.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <returns>The stream.</returns>
    /// <exception cref="StudioContractException">The request is refused.</exception>
    public StudioStreamStarted Listen(StudioListenRequest aRequest, string aUserId)
    {
        var vSound = Channel.CreateBounded<ReadOnlyMemory<byte>>(MostPieces);
        return Start(aUserId, vSound, aStop => aVoice.ListenAsync(aRequest, vSound.Reader.ReadAllAsync(aStop), aUserId, aStop),
            aError => new StudioListenEvent { Kind = StudioListenEventKind.Failed, Error = aError }, (aEvent, aNumber) => aEvent with { Sequence = aNumber });
    }

    /// <summary>Takes a piece of microphone sound. A piece that was taken before is not taken twice.</summary>
    /// <param name="aStreamId">The stream.</param>
    /// <param name="aPiece">The piece.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <exception cref="StudioContractException">There is no such stream, a piece is missing, or too much waits.</exception>
    public void Take(Guid aStreamId, StudioListenAudio aPiece, string aUserId)
    {
        lock (objLock)
        {
            var vStream = Mine(aStreamId, aUserId);
            if (vStream.Sound is null)
            {
                throw Refused(StudioErrorCode.NotFound, "That is not a listening stream.");
            }

            if (aPiece.Sequence <= vStream.Pieces)
            {
                return;
            }

            if (aPiece.Sequence != vStream.Pieces + 1 || aPiece.Audio is null || aPiece.Audio.Length > 2 * 1024 * 1024 || aPiece.Audio.Length % 2 != 0)
            {
                throw Refused(StudioErrorCode.InvalidRequest, "A piece of the microphone's sound is missing or broken. Press the microphone again.");
            }

            // Sound after the end of the stream is left out: the page hears of the end with its next question.
            if (aPiece.Audio.Length > 0 && !vStream.Ended && !vStream.Sound.Writer.TryWrite(aPiece.Audio))
            {
                throw Refused(StudioErrorCode.InUse, "The Local voice cannot keep up. Press the microphone again.");
            }

            vStream.Pieces = aPiece.Sequence;
            if (aPiece.IsLast)
            {
                vStream.Sound.Writer.TryComplete();
            }
        }
    }

    /// <summary>The events after a number; the ones before it are forgotten.</summary>
    /// <typeparam name="TEvent">The kind of event.</typeparam>
    /// <param name="aStreamId">The stream.</param>
    /// <param name="aAfter">The last number the page has.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <returns>The page, at once.</returns>
    /// <exception cref="StudioContractException">This user has no such stream.</exception>
    public StudioEventPage<TEvent> Read<TEvent>(Guid aStreamId, long aAfter, string aUserId) where TEvent : IStudioEvent
    {
        lock (objLock)
        {
            var vStream = Mine(aStreamId, aUserId);
            if (vStream.Kind != typeof(TEvent))
            {
                throw Refused(StudioErrorCode.NotFound, "That stream was not found.");
            }

            vStream.Events.RemoveAll(aEvent => aEvent.Sequence <= aAfter);
            var vEvents = vStream.Events.Cast<TEvent>().ToArray();
            return new StudioEventPage<TEvent>(vEvents, vEvents.Length > 0 ? vEvents[^1].Sequence : aAfter, vStream.Ended);
        }
    }

    /// <summary>Ends every stream.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        Stream[] vStreams;
        lock (objLock)
        {
            vStreams = [.. objStreams.Values];
            objStreams.Clear();
        }

        foreach (var vStream in vStreams)
        {
            await vStream.Stop.CancelAsync().ConfigureAwait(false);
        }

        await Task.WhenAll(vStreams.Select(aStream => aStream.Work)).ConfigureAwait(false);
        foreach (var vStream in vStreams)
        {
            await vStream.Timer.DisposeAsync().ConfigureAwait(false);
            vStream.Stop.Dispose();
        }
    }

    private StudioStreamStarted Start<TEvent>(string aUserId, Channel<ReadOnlyMemory<byte>>? aSound, Func<CancellationToken, IAsyncEnumerable<TEvent>> aRun, Func<StudioError, TEvent> aFailed, Func<TEvent, long, TEvent> aNumbered)
        where TEvent : IStudioEvent
    {
        var vStop = new CancellationTokenSource();
        IAsyncEnumerable<TEvent> vEvents;
        try
        {
            // What is wrong with the request itself is told here, before there is a stream.
            vEvents = aRun(vStop.Token);
        }
        catch
        {
            vStop.Dispose();
            throw;
        }

        var vId = Guid.NewGuid();
        var vStream = new Stream(aUserId, typeof(TEvent), vStop, aSound) { Asked = objClock.GetTimestamp() };
        lock (objLock)
        {
            if (objStreams.Values.Count(aOne => aOne.User == aUserId && !aOne.Ended) >= MostStreams)
            {
                vStop.Dispose();
                throw Refused(StudioErrorCode.InUse, "The Local voice already does several things for you. Stop one first.");
            }

            objStreams[vId] = vStream;
            vStream.Timer = objClock.CreateTimer(_ => Forget(vId), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
            vStream.Work = Task.Run(() => FillAsync(vStream, vEvents, aFailed, aNumbered));
        }

        return new StudioStreamStarted(vId);
    }

    private async Task FillAsync<TEvent>(Stream aStream, IAsyncEnumerable<TEvent> aEvents, Func<StudioError, TEvent> aFailed, Func<TEvent, long, TEvent> aNumbered) where TEvent : IStudioEvent
    {
        var vLast = 0L;
        try
        {
            await foreach (var vEvent in aEvents.ConfigureAwait(false))
            {
                vLast = vEvent.Sequence;
                Put(vEvent);
            }
        }
        catch (OperationCanceledException)
        {
            // Ended because nobody reads it any more.
        }
        catch (Exception vException)
        {
            Put(aNumbered(aFailed((vException as StudioContractException)?.Error ?? new StudioError(StudioErrorCode.EngineFailed, "The Local voice could not do that.", true, vException.GetType().Name)), vLast + 1));
        }
        finally
        {
            lock (objLock)
            {
                aStream.Ended = true;
            }

            aStream.Sound?.Writer.TryComplete();
        }

        void Put(TEvent aEvent)
        {
            lock (objLock)
            {
                aStream.Events.Add(aEvent);
                aStream.Ended |= aEvent.IsLast;
            }
        }
    }

    private void Forget(Guid aId)
    {
        Stream? vStream;
        lock (objLock)
        {
            if (!objStreams.TryGetValue(aId, out vStream) || objClock.GetElapsedTime(vStream.Asked) < Unread)
            {
                return;
            }

            objStreams.Remove(aId);
        }

        vStream.Timer.Dispose();
        vStream.Stop.Cancel();
    }

    /// <summary>The user's own stream; asking for it keeps it alive. Another user's is not found.</summary>
    private Stream Mine(Guid aId, string aUserId)
    {
        if (!objStreams.TryGetValue(aId, out var vStream) || vStream.User != aUserId)
        {
            throw Refused(StudioErrorCode.NotFound, "That stream was not found.");
        }

        vStream.Asked = objClock.GetTimestamp();
        return vStream;
    }

    private static StudioContractException Refused(StudioErrorCode aCode, string aMessage) => new(new StudioError(aCode, aMessage));

    private sealed class Stream(string aUser, Type aKind, CancellationTokenSource aStop, Channel<ReadOnlyMemory<byte>>? aSound)
    {
        public string User => aUser;

        public Type Kind => aKind;

        public CancellationTokenSource Stop => aStop;

        public Channel<ReadOnlyMemory<byte>>? Sound => aSound;

        public List<IStudioEvent> Events { get; } = [];

        public long Pieces { get; set; }

        public bool Ended { get; set; }

        public long Asked { get; set; }

        public ITimer Timer { get; set; } = null!;

        public Task Work { get; set; } = Task.CompletedTask;
    }
}
