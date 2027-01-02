using TrStudio.Engine.Domain.Compare;
using TrStudio.Models.Contracts;

namespace TrStudio.Tests.Unit.Compare;

/// <summary>REQ-UI-217: the sums under the single times. Missing is left out; zero counts.</summary>
public class ComparisonTimesTests
{
    [Fact(DisplayName = "REQ-UI-217 the median leaves missing times out and counts a zero")]
    public void MedianLeavesMissingOut()
    {
        Assert.Null(ComparisonTimes.Median([]));
        Assert.Null(ComparisonTimes.Median([null, null]));
        Assert.Equal(0, ComparisonTimes.Median([0, null]));
        Assert.Equal(3, ComparisonTimes.Median([9, 3, 1]));
        Assert.Equal(2.5, ComparisonTimes.Median([1, 4, null, 2, 3]));
    }

    [Fact(DisplayName = "REQ-UI-217 warm or cold comes from what was measured, never from the order")]
    public void StartComesFromTheMeasurement()
    {
        Assert.Equal(ComparisonTimes.Warm, ComparisonTimes.StartOf(new StudioMeasurements { WasWarm = true }));
        Assert.Equal(ComparisonTimes.Cold, ComparisonTimes.StartOf(new StudioMeasurements { WasWarm = false }));
        Assert.Equal(ComparisonTimes.NotKnown, ComparisonTimes.StartOf(new StudioMeasurements { LoadSeconds = 0 }));
        Assert.Equal(ComparisonTimes.NotKnown, ComparisonTimes.StartOf(null));
    }

    [Fact(DisplayName = "REQ-UI-217 the summary has cold first and says how many were measured")]
    public void SummaryCountsWhatWasMeasured()
    {
        var vTimes = ComparisonTimes.Summarise(
        [
            new StudioMeasurements { WasWarm = true, MakeSeconds = 4 }, new StudioMeasurements { WasWarm = false, MakeSeconds = 10, LoadSeconds = 6 }, new StudioMeasurements { WasWarm = true, PeakMemoryBytes = 5 },
        ]);

        Assert.Equal([new LocalTimes("Cold", 1, 1, 10, 6, null), new LocalTimes("Warm", 2, 1, 4, null, 5)], vTimes);
    }
}
