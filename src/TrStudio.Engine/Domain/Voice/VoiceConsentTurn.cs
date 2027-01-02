using System.Collections.Concurrent;

namespace TrStudio.Engine.Domain.Voice;

/// <summary>
/// One voice-consent step at a time for a user: recording a consent, taking one back, and making a clone. A withdrawal is therefore either before a
/// clone's last check, and refuses it, or after the clone was made, and ends its use; it can never fall between the check and the clone.
/// </summary>
internal static class VoiceConsentTurn
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Turns = new(StringComparer.Ordinal);

    /// <summary>Waits for the user's turn.</summary>
    /// <param name="aUserId">The user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The turn; dispose it to give it back.</returns>
    public static async Task<IDisposable> EnterAsync(string aUserId, CancellationToken aCancellationToken)
    {
        var vTurn = Turns.GetOrAdd(aUserId, _ => new SemaphoreSlim(1, 1));
        await vTurn.WaitAsync(aCancellationToken).ConfigureAwait(false);
        return new Held(vTurn);
    }

    private sealed class Held(SemaphoreSlim aTurn) : IDisposable
    {
        private SemaphoreSlim? objTurn = aTurn;

        public void Dispose() => Interlocked.Exchange(ref objTurn, null)?.Release();
    }
}
