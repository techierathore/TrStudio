using TrStudio.Engine.Domain.Episodes;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>A new episode never overwrites another run's file (REQ-FN-144).</summary>
public sealed class EpisodeOutputNameTests : IDisposable
{
    private readonly string objFolder = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".artifacts", "tmp", "out-" + Guid.NewGuid().ToString("N"));

    public EpisodeOutputNameTests() => Directory.CreateDirectory(objFolder);

    public void Dispose() => Directory.Delete(objFolder, true);

    private static string Csv(Guid aRun) => EpisodeCallTable.ToCsv(new EpisodeRun { EpisodeRunId = aRun, Title = "T", PartNumber = 1, Resolution = "480p" }, Array.Empty<EpisodeCallRow>(), EpisodeCallTable.Totals(Array.Empty<EpisodeCallRow>(), null), "Local");

    private void Write(string aName, Guid aRun)
    {
        File.WriteAllText(Path.Combine(objFolder, aName + ".mp4"), "x");
        File.WriteAllText(Path.Combine(objFolder, aName + ".txt"), "x");
        File.WriteAllText(Path.Combine(objFolder, aName + ".csv"), Csv(aRun));
    }

    [Fact]
    [Trait("Req", "REQ-FN-144")]
    public void Free_name_is_kept()
        => Assert.Equal("The Tea Stall - Part 1 - 480x864", EpisodeOutput.UniqueName(objFolder, "The Tea Stall - Part 1 - 480x864", Guid.NewGuid()));

    [Fact]
    [Trait("Req", "REQ-FN-144")]
    public void Another_runs_file_gets_2_then_3()
    {
        const string vName = "The Tea Stall - Part 1 - 480x864";
        Write(vName, Guid.NewGuid());
        var vSecond = EpisodeOutput.UniqueName(objFolder, vName, Guid.NewGuid());
        Assert.Equal(vName + " (2)", vSecond);
        Write(vSecond, Guid.NewGuid());
        Assert.Equal(vName + " (3)", EpisodeOutput.UniqueName(objFolder, vName, Guid.NewGuid()));
    }

    [Fact]
    [Trait("Req", "REQ-FN-144")]
    public void Same_run_rejoin_replaces_its_own_file_even_after_the_path_was_cleared()
    {
        var vRun = Guid.NewGuid();
        Write("N", Guid.NewGuid());
        Write("N (2)", vRun);
        Assert.Equal("N (2)", EpisodeOutput.UniqueName(objFolder, "N", vRun, null));
        Assert.Equal("N (2)", EpisodeOutput.UniqueName(objFolder, "N", vRun, Path.Combine(objFolder, "N (2).mp4")));
    }

    [Fact]
    [Trait("Req", "REQ-FN-144")]
    public void Old_file_without_a_run_id_is_never_taken_as_own()
    {
        File.WriteAllText(Path.Combine(objFolder, "N.mp4"), "x");
        File.WriteAllText(Path.Combine(objFolder, "N.csv"), "Episode,T\n");
        Assert.Equal("N (2)", EpisodeOutput.UniqueName(objFolder, "N", Guid.NewGuid()));
    }
}
