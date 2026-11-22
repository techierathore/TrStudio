using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudioUI.Services;

namespace TrStudio.Tests.Unit.Studios;

/// <summary>REQ-UI-086 / REQ-UI-010 / REQ-UI-040: the shared wait follows a job to a final state, never giving up early.</summary>
public class JobWaiterTests
{
    private static readonly TimeSpan cFast = TimeSpan.FromMilliseconds(10);

    private static Func<CancellationToken, Task<JobStatusResponse?>> Script(params JobState[] aStates)
    {
        var vIndex = 0;
        return _ =>
        {
            var vState = aStates[Math.Min(vIndex, aStates.Length - 1)];
            vIndex++;
            return Task.FromResult<JobStatusResponse?>(new JobStatusResponse { State = vState, Progress = Math.Min(100, vIndex * 10) });
        };
    }

    [Fact]
    public async Task Follows_a_job_that_runs_far_longer_than_the_old_eight_looks()
    {
        var vLooks = 0;
        var vStates = Enumerable.Repeat(JobState.Running, 40).Append(JobState.Succeeded).ToArray();
        var vFetch = Script(vStates);
        var vResult = await JobWaiter.WaitAsync(vFetch, _ => { vLooks++; return Task.CompletedTask; }, CancellationToken.None, TimeSpan.FromSeconds(30), cFast);

        Assert.False(vResult.TimedOut);
        Assert.Equal(JobState.Succeeded, vResult.FinalState);
        Assert.Equal(41, vLooks);
    }

    [Theory]
    [InlineData(JobState.Succeeded)]
    [InlineData(JobState.Failed)]
    [InlineData(JobState.Blocked)]
    [InlineData(JobState.Cancelled)]
    public async Task Stops_at_each_final_state(JobState aFinal)
    {
        var vResult = await JobWaiter.WaitAsync(Script(JobState.Queued, JobState.Running, aFinal), null, CancellationToken.None, TimeSpan.FromSeconds(30), cFast);
        Assert.Equal(aFinal, vResult.FinalState);
        Assert.True(JobWaiter.IsFinal(aFinal));
    }

    [Theory]
    [InlineData(JobState.Pending)]
    [InlineData(JobState.Queued)]
    [InlineData(JobState.Running)]
    public void A_job_that_is_not_settled_is_not_final(JobState aState) => Assert.False(JobWaiter.IsFinal(aState));

    [Fact]
    public async Task Reports_progress_on_every_look()
    {
        var vSeen = new List<int>();
        await JobWaiter.WaitAsync(Script(JobState.Running, JobState.Running, JobState.Succeeded), aStatus => { vSeen.Add(aStatus.Progress); return Task.CompletedTask; }, CancellationToken.None, TimeSpan.FromSeconds(30), cFast);
        Assert.Equal(new[] { 10, 20, 30 }, vSeen);
    }

    [Fact]
    public async Task Gives_up_only_when_the_budget_runs_out_and_says_so()
    {
        var vResult = await JobWaiter.WaitAsync(Script(JobState.Running), null, CancellationToken.None, TimeSpan.FromMilliseconds(120), cFast);
        Assert.True(vResult.TimedOut);
        Assert.Null(vResult.FinalState);
        Assert.Equal(JobState.Running, vResult.Status!.State);
    }

    [Fact]
    public async Task Is_cancelled_when_the_page_closes()
    {
        using var vCts = new CancellationTokenSource();
        var vTask = JobWaiter.WaitAsync(Script(JobState.Running), null, vCts.Token, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(50));
        vCts.CancelAfter(100);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => vTask);
    }

    [Fact]
    public void The_default_budget_matches_the_video_studio_twenty_minutes() =>
        Assert.Equal(TimeSpan.FromMinutes(20), JobWaiter.DefaultBudget);
}
