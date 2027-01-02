using TrStudio.Models.Contracts;

namespace TrStudio.Engine.Domain.Compare;

/// <summary>Sums up the runs of one side (BRD-383). A value that was not measured is left out and never counted as zero.</summary>
public static class ComparisonTimes
{
    /// <summary>The model was not loaded when the run started.</summary>
    public const string Cold = "Cold";

    /// <summary>The model was loaded already.</summary>
    public const string Warm = "Warm";

    /// <summary>The engine did not say.</summary>
    public const string NotKnown = "NotKnown";

    /// <summary>How a run started, from what was measured alone; the place in the row proves nothing.</summary>
    /// <param name="aMeasurements">What was measured.</param>
    public static string StartOf(StudioMeasurements? aMeasurements) => aMeasurements?.WasWarm switch { true => Warm, false => Cold, null => NotKnown };

    /// <summary>The middle value; the mean of the two middle ones for an even count; null when there is none.</summary>
    /// <param name="aValues">The values; null ones are left out.</param>
    public static double? Median(IEnumerable<double?> aValues)
    {
        var vValues = aValues.OfType<double>().Order().ToArray();
        var vMiddle = vValues.Length / 2;
        return vValues.Length == 0 ? null : vValues.Length % 2 == 1 ? vValues[vMiddle] : (vValues[vMiddle - 1] + vValues[vMiddle]) / 2;
    }

    /// <summary>The times of finished runs, one line for each way they started, cold first.</summary>
    /// <param name="aMeasurements">What was measured for each finished run.</param>
    public static IReadOnlyList<LocalTimes> Summarise(IEnumerable<StudioMeasurements> aMeasurements)
    {
        var vByStart = aMeasurements.ToLookup(StartOf);
        return new[] { Cold, Warm, NotKnown }.Where(vByStart.Contains).Select(aStart => new LocalTimes(
            aStart, vByStart[aStart].Count(), vByStart[aStart].Count(aRun => aRun.MakeSeconds is not null),
            Median(vByStart[aStart].Select(aRun => aRun.MakeSeconds)), Median(vByStart[aStart].Select(aRun => aRun.LoadSeconds)), vByStart[aStart].Max(aRun => aRun.PeakMemoryBytes))).ToArray();
    }
}
