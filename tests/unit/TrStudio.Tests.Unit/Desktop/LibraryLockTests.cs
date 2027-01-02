using TrStudio.InProcess;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>REQ-NFR-026: normal use and putting a copy back never run at the same time.</summary>
public sealed class LibraryLockTests : IDisposable
{
    private readonly string strArea = Directory.CreateTempSubdirectory("trstudio-lock-").FullName;

    private string Library => Path.Combine(strArea, "TrStudio");

    public void Dispose() => Directory.Delete(strArea, true);

    [Fact]
    public void ManyUseALibraryTogether()
    {
        using var vOne = LibraryLock.Together(strArea, Library);
        using var vTwo = LibraryLock.Together(strArea, Library);

        Assert.NotNull(vOne);
        Assert.NotNull(vTwo);
    }

    [Fact]
    public void NobodyReplacesALibraryThatIsInUse()
    {
        var vUse = LibraryLock.Together(strArea, Library);
        Assert.NotNull(vUse);
        Assert.Null(LibraryLock.Alone(strArea, Library));

        vUse.Dispose();
        using var vAlone = LibraryLock.Alone(strArea, Library);
        Assert.NotNull(vAlone);
    }

    [Fact]
    public void WhereTheDiskKnowsNoLocksNobodyReplacesOrRemovesALibrary()
    {
        // Such a disk opens a file as often as it is asked, whatever the opener wants for itself.
        using var vAlone = LibraryLock.Alone(strArea, Library, (aFile, _) => new FileStream(aFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite));

        Assert.Null(vAlone);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANormalStartGoesOnAtOnceWhenNoLockCanBeMadeAndNobodyReplacesTheLibraryThen(bool aIsClosed)
    {
        var vPlace = Path.GetDirectoryName(LibraryLock.FileOf(strArea, Library))!;
        if (aIsClosed)
        {
            Directory.CreateDirectory(vPlace, UnixFileMode.UserRead);
        }
        else
        {
            File.WriteAllText(vPlace, "a file where the folder should be");
        }

        var vStart = System.Diagnostics.Stopwatch.GetTimestamp();
        using var vUse = LibraryLock.Together(strArea, Library, TimeSpan.FromSeconds(5));

        Assert.NotNull(vUse);
        Assert.True(System.Diagnostics.Stopwatch.GetElapsedTime(vStart) < TimeSpan.FromSeconds(2), "It waited for somebody who is not there.");
        Assert.Null(LibraryLock.Alone(strArea, Library));
    }

    [Fact]
    public void NobodyOpensALibraryThatIsBeingReplaced()
    {
        var vAlone = LibraryLock.Alone(strArea, Library);
        Assert.NotNull(vAlone);
        Assert.Null(LibraryLock.Together(strArea, Library));
        Assert.Null(LibraryLock.Alone(strArea, Library));

        vAlone.Dispose();
        using var vUse = LibraryLock.Together(strArea, Library);
        Assert.NotNull(vUse);
    }

    [Fact]
    public async Task AStartWaitsUntilTheCopyIsBack()
    {
        var vAlone = LibraryLock.Alone(strArea, Library);
        Assert.NotNull(vAlone);
        var vStart = Task.Run(() => LibraryLock.Together(strArea, Library, TimeSpan.FromSeconds(20)));
        await Task.Delay(300);
        Assert.False(vStart.IsCompleted);

        vAlone.Dispose();
        using var vUse = await vStart;
        Assert.NotNull(vUse);
    }

    [Fact]
    public void TheAppTakesTheLockBeforeItOpensReplacesOrRemovesALibrary()
    {
        var vStart = File.ReadAllText(Path.Combine(Venice.RepoPaths.Root, "src", "TrStudio", "MauiProgram.cs"));
        var vBody = vStart[vStart.IndexOf("PrepareWorkspace(string[] aArguments)", StringComparison.Ordinal)..vStart.IndexOf("internal static DesktopLibrary ChooseLibrary", StringComparison.Ordinal)];

        Assert.Matches(@"LibraryCopy\.PutBack\([^;]*LibraryLock\.Alone\(", vBody);
        Assert.InRange(vBody.IndexOf("TestWorkspace.Remove(", StringComparison.Ordinal), vBody.LastIndexOf("LibraryLock.Alone(", StringComparison.Ordinal), vBody.Length);
        Assert.InRange(vBody.IndexOf("LibraryLock.Together(", StringComparison.Ordinal), 0, vBody.IndexOf("WorkspaceName = vLibrary.TestName", StringComparison.Ordinal));
        Assert.InRange(vBody.IndexOf("LibraryLock.Together(", StringComparison.Ordinal), 0, vBody.IndexOf("if (!vLibrary.IsWorkspace)", StringComparison.Ordinal));
    }

    [Fact]
    public void AnotherLibraryHasItsOwnLock()
    {
        using var vAlone = LibraryLock.Alone(strArea, Library);
        using var vOther = LibraryLock.Together(strArea, Path.Combine(strArea, "test-libraries", "test-first-app"));

        Assert.NotNull(vAlone);
        Assert.NotNull(vOther);
    }

    [Fact]
    public void TheLockIsNeverInsideTheLibrary()
    {
        using var vUse = LibraryLock.Together(strArea, Library + Path.DirectorySeparatorChar);

        Assert.NotNull(vUse);
        Assert.False(Directory.Exists(Library));
        Assert.True(File.Exists(Path.Combine(strArea, OpenCopies.FolderName, "TrStudio.lock")));
    }

    [Fact]
    public void NobodyReplacesALibraryInAnAreaThatCannotBeWrittenAndItStillOpens()
    {
        var vFile = Path.Combine(strArea, "a-file");
        File.WriteAllText(vFile, "x");

        Assert.NotNull(LibraryLock.Together(vFile, Library));
        Assert.Null(LibraryLock.Alone(vFile, Library));
    }
}
