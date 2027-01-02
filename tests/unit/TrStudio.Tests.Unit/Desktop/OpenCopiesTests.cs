using System.Diagnostics;
using TrStudio.InProcess;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>
/// An open copy of the app is seen by the next one (REQ-NFR-026). The released app was started twice on 1 January 2027 and did not see itself: the list of
/// processes shows nothing of others inside the sandbox. The real start check (tests/verify/mac-release-start.sh) proves it with the signed app.
/// </summary>
public sealed class OpenCopiesTests : IDisposable
{
    private readonly string strArea = DesktopEngine.NewFolder();

    public OpenCopiesTests() => Directory.CreateDirectory(strArea);

    public void Dispose() => Directory.Delete(strArea, true);

    private string Folder => Path.Combine(strArea, OpenCopies.FolderName);

    [Fact(DisplayName = "REQ-NFR-026 two open copies see each other, one alone sees nobody, and a closed one is not seen")]
    public void TwoSeeEachOther()
    {
        using var vFirst = OpenCopies.Mark(strArea)!;
        Assert.False(vFirst.AnotherIsOpen());

        var vSecond = OpenCopies.Mark(strArea)!;
        Assert.True(vFirst.AnotherIsOpen());
        Assert.True(vSecond.AnotherIsOpen());

        vSecond.Dispose();
        Assert.False(vFirst.AnotherIsOpen());
        Assert.Single(Directory.GetFiles(Folder));
    }

    [Fact(DisplayName = "REQ-NFR-026 the file of a copy that crashed does not count as open, and is cleared")]
    public void ALeftFileIsNobody()
    {
        using var vMine = OpenCopies.Mark(strArea)!;
        var vLeft = Path.Combine(Folder, "1-left.open");
        File.WriteAllText(vLeft, string.Empty);

        Assert.False(vMine.AnotherIsOpen());
        Assert.False(File.Exists(vLeft));
    }

    [Fact(DisplayName = "REQ-NFR-026 another process is seen while it lives, and no more when it was killed")]
    public void AnotherProcessIsSeenUntilItDies()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        using var vMine = OpenCopies.Mark(strArea)!;
        var vTheirs = Path.Combine(Folder, "2-theirs.open");
        using var vOther = Process.Start(new ProcessStartInfo("/usr/bin/perl", ["-e", "use Fcntl ':flock'; $| = 1; open(F, '+>', $ARGV[0]) or die; flock(F, LOCK_EX) or die; print \"held\\n\"; sleep 60;", vTheirs]) { RedirectStandardOutput = true })!;
        try
        {
            Assert.Equal("held", vOther.StandardOutput.ReadLine());
            Assert.True(vMine.AnotherIsOpen());
            Assert.True(File.Exists(vTheirs));
        }
        finally
        {
            vOther.Kill();
            vOther.WaitForExit();
        }

        Assert.False(vMine.AnotherIsOpen());
    }

    [Fact(DisplayName = "REQ-NFR-026 without a place for its mark the app still starts, and has none")]
    public void NoPlaceForTheMark()
    {
        File.WriteAllText(Folder, "a file with the name of the folder");

        Assert.Null(OpenCopies.Mark(strArea));
    }

    [Fact(DisplayName = "REQ-NFR-026 the Mac app marks itself before it looks for others, and every guard asks the marks")]
    public void TheAppMarksItselfFirst()
    {
        var vStart = File.ReadAllText(Path.Combine(Venice.RepoPaths.Root, "src", "TrStudio", "MauiProgram.cs"));
        var vBody = vStart[vStart.IndexOf("PrepareWorkspace(string[] aArguments)", StringComparison.Ordinal)..];
        var vMark = vBody.IndexOf("OpenCopies.Enter(", StringComparison.Ordinal);

        Assert.InRange(vMark, 1, vBody.IndexOf("TestWorkspace.Prepare(", StringComparison.Ordinal));
        Assert.Contains("OpenCopies.Mine", File.ReadAllText(Path.Combine(Venice.RepoPaths.Root, "src", "TrStudio.InProcess", "EpisodeCommandHost.cs")), StringComparison.Ordinal);
    }
}
