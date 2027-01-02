using TrStudio.Models.Enums;

namespace TrStudio.Models.Providers;

/// <summary>
/// Point-in-time status of a provider job as reported by <see cref="IGenerationProvider.GetStatusAsync"/>.
/// </summary>
/// <param name="State">Current lifecycle state of the job.</param>
/// <param name="Progress">Progress percentage from 0 to 100.</param>
/// <param name="Eta">Estimated time to completion, if the provider reports one.</param>
/// <param name="FailureMessage">Failure description when the job has failed or been blocked.</param>
/// <param name="RemediationHint">Actionable hint for the UI on how to recover from a failure.</param>
public record JobStatus(
    JobState State,
    int Progress,
    TimeSpan? Eta,
    string? FailureMessage,
    string? RemediationHint)
{
    /// <summary>A failure before anything was ordered, or an order the provider refused. Nothing is paid then.</summary>
    public bool NothingOrdered { get; init; }

    /// <summary>The provider made the result; only fetching or saving it failed. It is fetched again, not made again.</summary>
    public bool IsMade { get; init; }
}
