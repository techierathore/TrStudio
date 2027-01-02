using System.Collections.Concurrent;
using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>One answer that is being written. It either ends by itself or is stopped, never both.</summary>
internal sealed class ChatRun : IDisposable
{
    private readonly CancellationTokenSource objStop;
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<bool>> objCalls = new();
    private int intState;

    public ChatRun(CancellationToken aCaller) => objStop = CancellationTokenSource.CreateLinkedTokenSource(aCaller);

    public CancellationToken Token => objStop.Token;

    /// <summary>Whether the user pressed Stop before it ended.</summary>
    public bool IsStopped => Volatile.Read(ref intState) == 1;

    /// <summary>The user's Stop. False when it had ended already.</summary>
    public bool Stop()
    {
        if (Interlocked.CompareExchange(ref intState, 1, 0) != 0)
        {
            return false;
        }

        Leave();
        return true;
    }

    /// <summary>Its own end. False when the user stopped it first.</summary>
    public bool End() => Interlocked.CompareExchange(ref intState, 2, 0) == 0;

    /// <summary>The reader went away.</summary>
    public void Leave()
    {
        try
        {
            objStop.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // It ended a moment ago.
        }
    }

    /// <summary>Opens a question. It is open before it is shown, so that a fast answer is not lost.</summary>
    public Task<bool> Ask(Guid aCallId)
    {
        var vAnswer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        objCalls[aCallId] = vAnswer;
        return vAnswer.Task;
    }

    /// <summary>Waits for the user's yes or no. No answer in time is a no.</summary>
    public async Task<bool> WaitAsync(Guid aCallId, Task<bool> aAnswer, TimeSpan aLimit, TimeProvider aClock)
    {
        try
        {
            return await aAnswer.WaitAsync(aLimit, aClock, Token).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            objCalls.TryRemove(aCallId, out _);
        }
    }

    /// <summary>The user's answer.</summary>
    public void Answer(Guid aCallId, StudioToolAnswer aAnswer)
    {
        if (!objCalls.TryRemove(aCallId, out var vWaiting) || !vWaiting.TrySetResult(aAnswer.Allow))
        {
            throw ChatFailure.Of(StudioErrorCode.NotFound, "This question is not open any more.");
        }
    }

    public void Dispose() => objStop.Dispose();
}
