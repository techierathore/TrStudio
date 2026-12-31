using System.Collections.Concurrent;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>
/// The one-at-a-time gate for local ComfyUI. A Mac holds one video or picture model in memory at a time, so a second call
/// while one runs makes both fail or swap to disk; every ComfyUI call in this app takes the gate before it uploads and keeps
/// it until its result is stored.
/// </summary>
public sealed class ComfyRunGate
{
    /// <summary>The gate every provider instance in the process shares.</summary>
    public static ComfyRunGate Shared { get; } = new();

    private readonly SemaphoreSlim objSemaphore = new(1, 1);

    /// <summary>True while a call holds the gate.</summary>
    public bool IsHeld => objSemaphore.CurrentCount == 0;

    /// <summary>Waits for the gate.</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>A task finished when this caller holds the gate; call <see cref="Release"/> afterwards.</returns>
    public Task WaitAsync(CancellationToken aCancellationToken) => objSemaphore.WaitAsync(aCancellationToken);

    /// <summary>Gives the gate back.</summary>
    public void Release() => objSemaphore.Release();
}

/// <summary>What a provider measured about one call, for the call record.</summary>
/// <param name="RequestSentUtc">When the request was sent (after waiting for a turn and uploading), UTC.</param>
/// <param name="AnswerReceivedUtc">When the result was stored, UTC; null while the call runs.</param>
/// <param name="PeakMemoryGb">The most RAM the Mac used while it ran (total minus free), in gigabytes.</param>
/// <param name="PeakVramGb">The most graphics memory torch held while it ran, in gigabytes.</param>
/// <param name="BytesSent">Bytes sent to the provider (the workflow and the uploaded pictures).</param>
/// <param name="BytesReceived">Bytes received (the result files).</param>
public sealed record ProviderCallMetrics(DateTime? RequestSentUtc, DateTime? AnswerReceivedUtc, decimal? PeakMemoryGb, decimal? PeakVramGb, long BytesSent, long BytesReceived);

/// <summary>
/// Where a provider leaves what it measured about a call, by job id, for the worker to write into the call record. Only
/// providers that measure something (local ComfyUI) put anything here.
/// </summary>
public sealed class ProviderCallMetricsStore
{
    private readonly ConcurrentDictionary<Guid, ProviderCallMetrics> objMetrics = new();

    /// <summary>Keeps or replaces the metrics of a job.</summary>
    /// <param name="aJobId">The job id.</param>
    /// <param name="aMetrics">What was measured.</param>
    public void Set(Guid aJobId, ProviderCallMetrics aMetrics) => objMetrics[aJobId] = aMetrics;

    /// <summary>Reads the metrics of a job.</summary>
    /// <param name="aJobId">The job id.</param>
    /// <returns>The metrics, or null when the provider measured nothing.</returns>
    public ProviderCallMetrics? Get(Guid aJobId) => objMetrics.TryGetValue(aJobId, out var vMetrics) ? vMetrics : null;

    /// <summary>Forgets a job's metrics.</summary>
    /// <param name="aJobId">The job id.</param>
    public void Remove(Guid aJobId) => objMetrics.TryRemove(aJobId, out _);
}
