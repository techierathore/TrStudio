using System.Collections.Concurrent;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>What one press of Make this shot again or Make final asks of the runner beyond a plain carry-on (BRD-298, BRD-299).</summary>
/// <param name="OnlyShot">The one shot to make again, or null for every unfinished shot.</param>
public sealed record EpisodeRunPlan(int? OnlyShot);

public sealed partial class EpisodeRunner
{
    private readonly ConcurrentDictionary<Guid, EpisodeRunPlan> objPlans = new();

    /// <summary>Makes one run, with a plan (only one shot made again, BRD-298).</summary>
    /// <param name="aRunId">The run.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aPlan">What to make.</param>
    public void Enqueue(Guid aRunId, string aUserId, EpisodeRunPlan aPlan)
    {
        objPlans[aRunId] = aPlan;
        Enqueue(new[] { aRunId }, aUserId);
    }

    private EpisodeRunPlan? TakePlan(Guid aRunId) => objPlans.TryRemove(aRunId, out var vPlan) ? vPlan : null;
}
