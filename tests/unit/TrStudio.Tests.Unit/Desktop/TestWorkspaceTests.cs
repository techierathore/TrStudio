using TrStudio.InProcess;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>REQ-NFR-026: a released copy started for a check opens a marked workspace of its own or nothing, and never the owner's library.</summary>
public sealed class TestWorkspaceTests : IDisposable
{
    private readonly string objArea = Path.Combine(TestTemp.Root, "workspace-" + Guid.NewGuid().ToString("N"), "area");

    public TestWorkspaceTests()
    {
        Directory.CreateDirectory(Own);
        File.WriteAllText(Path.Combine(Own, "TrStudio.db"), "the owner's");
    }

    private string Own => Path.Combine(objArea, "TrStudio");

    private string Tests => Path.Combine(objArea, DesktopLibrary.TestLibrariesFolder);

    [Fact(DisplayName = "REQ-NFR-026 a released copy gets a marked workspace, opens it again, and removes it")]
    public void AWorkspaceIsMadeOpenedAgainAndRemoved()
    {
        var vFirst = Released("--library", "test-smoke");
        Assert.True(vFirst.IsWorkspace);
        Assert.Null(Prepare(vFirst));
        Assert.True(File.Exists(Path.Combine(vFirst.DataFolder, TestWorkspace.MarkerFile)));
        Assert.True(Directory.Exists(Path.Combine(vFirst.DataFolder, TestWorkspace.TemporaryFolder)));

        File.WriteAllText(Path.Combine(vFirst.DataFolder, "kept.txt"), "kept");
        Assert.Null(Prepare(Released("--library=test-smoke")));
        Assert.True(File.Exists(Path.Combine(vFirst.DataFolder, "kept.txt")));

        TestWorkspace.Remove(vFirst);
        Assert.False(Directory.Exists(vFirst.DataFolder));
        OwnersIsUntouched();
    }

    [Theory(DisplayName = "REQ-NFR-026 a released copy that is asked for a library wrongly opens nothing: it does not fall back to the owner's")]
    [InlineData("--library")]
    [InlineData("--library", "")]
    [InlineData("--library", "TrStudio")]
    [InlineData("--library", "../TrStudio")]
    [InlineData("--library", "test-a/../../TrStudio")]
    [InlineData("--library", "test-A")]
    [InlineData("--library", "test-a", "--library-root", "tests/.artifacts/x")]
    [InlineData("--library", "test-a", "--episodes-to-movies")]
    [InlineData("--library-root", "/tmp/x")]
    [InlineData("--episodes-to-movies")]
    [InlineData("--remove-library")]
    public void AWrongRequestOpensNothing(params string[] aArguments)
    {
        var vLibrary = Released(aArguments);
        Assert.NotNull(Prepare(vLibrary));
        Assert.NotEqual(Own, vLibrary.DataFolder);
        Assert.False(Directory.Exists(Tests));
        OwnersIsUntouched();
    }

    [Fact(DisplayName = "REQ-NFR-026 no workspace is opened beside an open TrStudio, nor when that cannot be told")]
    public void AnOpenAppIsLeftAlone()
    {
        var vLibrary = Released("--library", "test-smoke");
        Assert.Contains("already open", TestWorkspace.Prepare(vLibrary, objArea, () => true), StringComparison.Ordinal);
        Assert.Contains("could not be checked", TestWorkspace.Prepare(vLibrary, objArea, () => throw new InvalidOperationException("no list")), StringComparison.Ordinal);
        Assert.False(Directory.Exists(Tests));
    }

    [Theory(DisplayName = "REQ-NFR-026 a workspace that is a link, lies under one or holds one is refused, also when it was accepted before")]
    [InlineData("parent")]
    [InlineData("folder")]
    [InlineData("database")]
    [InlineData("deep")]
    [InlineData("dangling")]
    [InlineData("marker")]
    public void LinksAreRefused(string aWhere)
    {
        var vLibrary = Released("--library", "test-smoke");
        switch (aWhere)
        {
            case "parent":
                Directory.CreateSymbolicLink(Tests, Own);
                break;
            case "folder":
                Directory.CreateDirectory(Tests);
                Directory.CreateSymbolicLink(vLibrary.DataFolder, Own);
                break;
            default:
                Assert.Null(Prepare(vLibrary));
                var vDeep = Directory.CreateDirectory(Path.Combine(vLibrary.DataFolder, "assets", "2027")).FullName;
                var vMarker = Path.Combine(vLibrary.DataFolder, TestWorkspace.MarkerFile);
                if (aWhere == "marker")
                {
                    File.Move(vMarker, vMarker + ".moved");
                }

                _ = aWhere switch
                {
                    "database" => File.CreateSymbolicLink(Path.Combine(vLibrary.DataFolder, "TrStudio.db"), Path.Combine(Own, "TrStudio.db")),
                    "deep" => Directory.CreateSymbolicLink(Path.Combine(vDeep, "out"), Own),
                    "dangling" => File.CreateSymbolicLink(Path.Combine(vDeep, "gone"), Path.Combine(objArea, "nowhere")),
                    _ => File.CreateSymbolicLink(vMarker, vMarker + ".moved"),
                };
                break;
        }

        Assert.NotNull(Prepare(vLibrary));
        OwnersIsUntouched();
    }

    [Theory(DisplayName = "REQ-NFR-026 a folder without its own marker is not opened and not removed")]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("""{"TestWorkspace":"test-other"}""")]
    public void AnUnmarkedFolderIsRefused(string? aMarker)
    {
        var vLibrary = Released("--library", "test-smoke");
        Directory.CreateDirectory(vLibrary.DataFolder);
        if (aMarker is not null)
        {
            File.WriteAllText(Path.Combine(vLibrary.DataFolder, TestWorkspace.MarkerFile), aMarker);
        }

        Assert.NotNull(Prepare(vLibrary));
        Assert.Throws<InvalidOperationException>(() => TestWorkspace.Remove(vLibrary));
        Assert.True(Directory.Exists(vLibrary.DataFolder));
    }

    [Fact(DisplayName = "REQ-NFR-026 the owner's own library is never a workspace, so it is neither checked away nor removed")]
    public void TheOwnersLibraryIsLeftAlone()
    {
        var vOwn = Released();
        Assert.Null(TestWorkspace.Prepare(vOwn, objArea, () => true));
        Assert.Throws<InvalidOperationException>(() => TestWorkspace.Remove(vOwn));
        OwnersIsUntouched();
    }

    [Fact(DisplayName = "REQ-NFR-026 a workspace keeps its unlock key in a file only this user can read, and finds it again")]
    public void TheKeyStaysInTheWorkspace()
    {
        var vFolder = Path.Combine(objArea, "keys-test");
        var vKey = new WorkspaceKeyProtector(vFolder).GetOrCreateDataKey();
        Assert.Equal(32, vKey.Length);
        Assert.Equal(vKey, new WorkspaceKeyProtector(vFolder).GetOrCreateDataKey());
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(vFolder, "keys", "unlock.key")));
        }
    }

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(objArea)!, recursive: true);

    private DesktopLibrary Released(params string[] aArguments) => DesktopLibrary.Choose(objArea, ["TrStudio", .. aArguments], false);

    private string? Prepare(DesktopLibrary aLibrary) => TestWorkspace.Prepare(aLibrary, objArea, () => false);

    private void OwnersIsUntouched()
    {
        Assert.Equal(["TrStudio.db"], Directory.EnumerateFileSystemEntries(Own).Select(Path.GetFileName));
        Assert.Equal("the owner's", File.ReadAllText(Path.Combine(Own, "TrStudio.db")));
    }
}
