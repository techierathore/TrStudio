using System.Collections.Concurrent;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>
/// Keeps the events of the answers that are being written, for the page that reads them by number: the app's routes answer once and cannot stream.
/// A stream nobody reads for five minutes is stopped and dropped; what was written is saved by then.
/// </summary>
public sealed class ChatStreams : IAsyncDisposable
{
    /// <summary>How long a stream lives without a reader.</summary>
    public static readonly TimeSpan Unread = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<Guid, Entry> objStreams = new();
    private readonly TimeProvider objClock;

    /// <summary>Creates the keeper.</summary>
    /// <param name="aClock">The clock; the system's own when null.</param>
    public ChatStreams(TimeProvider? aClock = null) => objClock = aClock ?? TimeProvider.System;

    /// <summary>Starts an answer. A request that is refused before its first event throws here, so the caller gets the reason at once.</summary>
    /// <param name="aSessionId">The chat.</param>
    /// <param name="aUserId">The signed-in user, the only one who can read it.</param>
    /// <param name="aOpen">Opens the answer.</param>
    /// <returns>The stream.</returns>
    public async Task<Guid> StartAsync(Guid aSessionId, string aUserId, Func<CancellationToken, IAsyncEnumerable<StudioChatEvent>> aOpen)
    {
        var vEntry = new Entry(aSessionId, aUserId);
        var vEvents = aOpen(vEntry.Stop.Token).GetAsyncEnumerator(vEntry.Stop.Token);
        try
        {
            if (await vEvents.MoveNextAsync().ConfigureAwait(false))
            {
                vEntry.Add(vEvents.Current);
            }
        }
        catch
        {
            await vEvents.DisposeAsync().ConfigureAwait(false);
            vEntry.Stop.Dispose();
            throw;
        }

        var vId = Guid.NewGuid();
        objStreams[vId] = vEntry;
        vEntry.Timer = objClock.CreateTimer(_ => Drop(vId), null, Unread, Timeout.InfiniteTimeSpan);
        vEntry.Reading = Task.Run(() => ReadAsync(vEntry, vEvents));
        return vId;
    }

    /// <summary>Gives the events after a number, at once.</summary>
    /// <param name="aSessionId">The chat.</param>
    /// <param name="aStreamId">The stream.</param>
    /// <param name="aAfter">The last number the reader has.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <returns>The page.</returns>
    public StudioEventPage<StudioChatEvent> Read(Guid aSessionId, Guid aStreamId, long aAfter, string aUserId)
    {
        if (!objStreams.TryGetValue(aStreamId, out var vEntry) || vEntry.SessionId != aSessionId || vEntry.UserId != aUserId)
        {
            throw ChatFailure.Of(StudioErrorCode.NotFound, "This answer is not being written any more. Open the chat again to see what was saved.");
        }

        vEntry.Timer?.Change(Unread, Timeout.InfiniteTimeSpan);
        var vEvents = vEntry.After(aAfter);
        return new StudioEventPage<StudioChatEvent>(vEvents, vEvents.Count > 0 ? vEvents[^1].Sequence : aAfter, vEvents.Count > 0 ? vEvents[^1].IsLast : vEntry.EndedBy(aAfter));
    }

    /// <summary>Stops every answer; what was written is saved.</summary>
    public async ValueTask DisposeAsync()
    {
        foreach (var vPair in objStreams.ToArray())
        {
            Drop(vPair.Key);
            await vPair.Value.Reading.ConfigureAwait(false);
        }
    }

    private void Drop(Guid aStreamId)
    {
        if (objStreams.TryRemove(aStreamId, out var vEntry))
        {
            vEntry.Timer?.Dispose();
            vEntry.Leave();
        }
    }

    private static async Task ReadAsync(Entry aEntry, IAsyncEnumerator<StudioChatEvent> aEvents)
    {
        try
        {
            while (await aEvents.MoveNextAsync().ConfigureAwait(false))
            {
                aEntry.Add(aEvents.Current);
            }
        }
        catch (Exception vException)
        {
            // Only a dropped stream ends this way; if somebody still reads it, the page gets a last event and not an endless wait.
            aEntry.Add(new StudioChatEvent
            {
                Sequence = aEntry.Last + 1, Kind = StudioChatEventKind.Failed,
                Error = new StudioError(StudioErrorCode.EngineFailed, "The answer ended early. What was written is kept.", true, vException.GetType().Name),
            });
        }
        finally
        {
            await aEvents.DisposeAsync().ConfigureAwait(false);
            aEntry.Stop.Dispose();
        }
    }

    private sealed class Entry(Guid aSessionId, string aUserId)
    {
        private readonly List<StudioChatEvent> objEvents = [];

        public Guid SessionId { get; } = aSessionId;

        public string UserId { get; } = aUserId;

        public CancellationTokenSource Stop { get; } = new();

        public ITimer? Timer { get; set; }

        public Task Reading { get; set; } = Task.CompletedTask;

        public long Last
        {
            get
            {
                lock (objEvents)
                {
                    return objEvents.Count;
                }
            }
        }

        public void Add(StudioChatEvent aEvent)
        {
            lock (objEvents)
            {
                objEvents.Add(aEvent);
            }
        }

        public IReadOnlyList<StudioChatEvent> After(long aNumber)
        {
            lock (objEvents)
            {
                return objEvents.Skip((int)Math.Clamp(aNumber, 0, objEvents.Count)).ToArray();
            }
        }

        public bool EndedBy(long aNumber)
        {
            lock (objEvents)
            {
                return objEvents.Count > 0 && objEvents[^1].IsLast && objEvents[^1].Sequence <= aNumber;
            }
        }

        public void Leave()
        {
            try
            {
                Stop.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // It ended by itself.
            }
        }
    }
}
