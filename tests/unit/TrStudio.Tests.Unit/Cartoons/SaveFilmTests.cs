using System.Security.Cryptography;
using System.Text;
using TrStudioUI.Services;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>
/// Save the film: a whole copy where the person wants it, and nothing changed when it is cancelled or fails (film of 1 Jan 2027). The files are a few bytes
/// of made data; the window is a stand-in, and the rest is the very code of the Mac app.
/// </summary>
public sealed class SaveFilmTests : IDisposable
{
    private readonly string objRoot = Path.Combine(TestTemp.Root, "save-film-" + Guid.NewGuid().ToString("N"));
    private readonly string objFilm;
    private readonly string objChosen;
    private readonly byte[] objBytes = RandomNumberGenerator.GetBytes(300_000);
    private readonly byte[] objOld = Encoding.UTF8.GetBytes("the holiday film that was there before");

    public SaveFilmTests()
    {
        objFilm = Path.Combine(objRoot, "library", "assets", "film.mp4");
        objChosen = Path.Combine(objRoot, "chosen", "The Last Tram.mp4");
        foreach (var vFile in new[] { objFilm, objChosen })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(vFile)!);
        }

        File.WriteAllBytes(objFilm, objBytes);
    }

    public void Dispose() => Directory.Delete(objRoot, true);

    [Theory(DisplayName = "REQ-UI-222 a saved film is the same byte for byte, the page is told where it is, and the one in the library stays")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SavedWhole(bool aReplaces)
    {
        if (aReplaces)
        {
            File.WriteAllBytes(objChosen, objOld);
        }

        var vWindow = new Window(objChosen);
        var vDone = await Saver(vWindow).SaveAsync(objFilm, "The Last Tram");

        Assert.Equal((FileSaveState.Saved, objChosen), (vDone.State, vDone.Path));
        Assert.Contains(objChosen, vDone.Message, StringComparison.Ordinal);
        Assert.Equal(aReplaces, vDone.Message.Contains("replaced", StringComparison.Ordinal));
        Assert.Equal("The Last Tram.mp4", vWindow.Name);
        Untouched(objBytes);
    }

    [Theory(DisplayName = "REQ-UI-222 closing the window changes nothing and is said plainly")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancelled(bool aWasThere)
    {
        if (aWasThere)
        {
            File.WriteAllBytes(objChosen, objOld);
        }

        var vDone = await Saver(new Window(null)).SaveAsync(objFilm, "The Last Tram");

        Assert.Equal((FileSaveState.Cancelled, null), (vDone.State, vDone.Path));
        Assert.Contains("Not saved", vDone.Message, StringComparison.Ordinal);
        Untouched(aWasThere ? objOld : null);
    }

    [Theory(DisplayName = "REQ-UI-222 a copy that is not whole never takes the place of the file that was there, and its rest is taken away")]
    [InlineData("short")]
    [InlineData("other bytes")]
    [InlineData("disk full")]
    [InlineData("stopped")]
    [InlineData("swap refused")]
    public async Task NotWhole(string aFault)
    {
        File.WriteAllBytes(objChosen, objOld);
        using var vStop = new CancellationTokenSource();

        var vDone = await new Broken(new Window(objChosen) { RefusesSwap = aFault == "swap refused" }, () => [], aFault, vStop).SaveAsync(objFilm, "The Last Tram", vStop.Token);

        Assert.Equal((FileSaveState.Failed, null), (vDone.State, vDone.Path));
        Assert.StartsWith("Not saved", vDone.Message, StringComparison.Ordinal);
        Assert.Contains(aFault switch { "disk full" => "not enough room", "stopped" => "stopped", "swap refused" => "does not let TrStudio", _ => "not whole" }, vDone.Message, StringComparison.Ordinal);
        Assert.Contains("is as it was", vDone.Message, StringComparison.Ordinal);
        Untouched(objOld);
    }

    [Fact(DisplayName = "REQ-UI-222 a file that came to the chosen name after the window closed is not written over, because nobody was asked about it")]
    public async Task ComesInBetween()
    {
        var vWindow = new Window(objChosen) { Before = () => File.WriteAllBytes(objChosen, objOld) };

        var vDone = await Saver(vWindow).SaveAsync(objFilm, "The Last Tram");

        Assert.Equal(FileSaveState.Failed, vDone.State);
        Assert.Contains("came to that name in the meantime", vDone.Message, StringComparison.Ordinal);
        Untouched(objOld);
    }

    [Fact(DisplayName = "REQ-UI-222 a film whose file is gone says so and opens no window")]
    public async Task Gone()
    {
        File.Delete(objFilm);
        var vWindow = new Window(objChosen);

        var vDone = await Saver(vWindow).SaveAsync(objFilm, "The Last Tram");

        Assert.Equal(FileSaveState.Failed, vDone.State);
        Assert.Contains("no longer in the library", vDone.Message, StringComparison.Ordinal);
        Assert.Null(vWindow.Name);
        Assert.False(File.Exists(objChosen));
    }

    [Theory(DisplayName = "REQ-UI-215 TrStudio's own library and the folders with models are never saved into, also by another way to the same folder")]
    [InlineData("library/assets/film.mp4")]
    [InlineData("library/assets/new name.mp4")]
    [InlineData("LIBRARY/assets/film.mp4")]
    [InlineData("models/hub/film.mp4")]
    [InlineData("way-to-models/film.mp4")]
    public async Task KeptFolders(string aPlace)
    {
        Directory.CreateDirectory(Path.Combine(objRoot, "models", "hub"));
        File.CreateSymbolicLink(Path.Combine(objRoot, "way-to-models"), Path.Combine(objRoot, "models", "hub"));
        File.WriteAllBytes(Path.Combine(objRoot, "models", "hub", "weights.bin"), objOld);
        var vBefore = Files();

        var vDone = await Saver(new Window(Path.Combine(objRoot, aPlace)), Path.Combine(objRoot, "library"), Path.Combine(objRoot, "models") + "/").SaveAsync(objFilm, "The Last Tram");

        Assert.Equal(FileSaveState.Failed, vDone.State);
        Assert.Contains("Choose another folder", vDone.Message, StringComparison.Ordinal);
        Assert.Equal(vBefore, Files());
        Assert.Equal(objBytes, File.ReadAllBytes(objFilm));
    }

    [Fact(DisplayName = "REQ-UI-222 a neighbour whose name only begins like a kept folder can be saved into")]
    public async Task Neighbour()
    {
        Directory.CreateDirectory(Path.Combine(objRoot, "library films"));
        var vPlace = Path.Combine(objRoot, "library films", "film.mp4");

        Assert.Equal(FileSaveState.Saved, (await Saver(new Window(vPlace), Path.Combine(objRoot, "library")).SaveAsync(objFilm, "x")).State);
        Assert.Equal(objBytes, File.ReadAllBytes(vPlace));
    }

    [Fact(DisplayName = "REQ-UI-222 the film's own file is never its own copy")]
    public async Task OntoItself()
    {
        var vDone = await Saver(new Window(objFilm)).SaveAsync(objFilm, "The Last Tram");

        Assert.Equal(FileSaveState.Failed, vDone.State);
        Assert.Contains("the film itself", vDone.Message, StringComparison.Ordinal);
        Untouched(null);
    }

    [Fact(DisplayName = "REQ-UI-222 a window that cannot open is said in plain words")]
    public async Task NoWindow()
    {
        var vDone = await Saver(new Window(objChosen) { Opens = false }).SaveAsync(objFilm, "The Last Tram");

        Assert.Equal(FileSaveState.Failed, vDone.State);
        Assert.Equal("Not saved: the save window could not open. Press Save the film again.", vDone.Message);
        Untouched(null);
    }

    [Theory(DisplayName = "REQ-UI-222 the suggested name is the title, without what a file name cannot hold")]
    [InlineData("The Last Tram", "The Last Tram.mp4")]
    [InlineData("  Tea / Coffee: part 2. ", "Tea - Coffee- part 2.mp4")]
    [InlineData("..hidden", "hidden.mp4")]
    [InlineData("Two\nlines\tand a tab", "Two lines and a tab.mp4")]
    [InlineData("Our picnic.MP4", "Our picnic.mp4")]
    [InlineData("आख़िरी ट्राम", "आख़िरी ट्राम.mp4")]
    [InlineData("", "Film.mp4")]
    [InlineData(null, "Film.mp4")]
    [InlineData(" ./. ", "-.mp4")]
    public void Names(string? aTitle, string aName) => Assert.Equal(aName, FileSaveName.Build(aTitle));

    [Fact(DisplayName = "REQ-UI-222 a very long title gives a name the disk takes, cut between letters")]
    public async Task LongName()
    {
        var vName = FileSaveName.Build(string.Concat(Enumerable.Repeat("ट्राम ", 80)));

        Assert.InRange(Encoding.UTF8.GetByteCount(vName), 100, 255);
        Assert.Equal(FileSaveState.Saved, (await Saver(new Window(Path.Combine(objRoot, "chosen", vName))).SaveAsync(objFilm, "x")).State);
    }

    [Fact(DisplayName = "REQ-UI-222 a browser says it cannot, and does nothing")]
    public async Task Browser() => Assert.Equal(FileSaveState.NotHere, (await new NoFileSaver().SaveAsync(objFilm, "The Last Tram")).State);

    private static WindowFileSaver Saver(ISaveWindow aWindow, params string[] aKept) => new(aWindow, () => aKept);

    /// <summary>The film in the library is whole, and the chosen folder holds this and nothing of a copy that was begun.</summary>
    private void Untouched(byte[]? aThere)
    {
        Assert.Equal(objBytes, File.ReadAllBytes(objFilm));
        Assert.Equal(aThere is null ? [] : [objChosen], Directory.GetFileSystemEntries(Path.GetDirectoryName(objChosen)!));
        if (aThere is not null)
        {
            Assert.Equal(aThere, File.ReadAllBytes(objChosen));
        }
    }

    private List<(string, string)> Files() => [.. Directory.GetFiles(objRoot, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(aFile => (aFile, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(aFile)))))];

    /// <summary>The stand-in for the Mac's window.</summary>
    private sealed class Window(string? aAnswer) : ISaveWindow
    {
        public bool RefusesSwap { get; init; }

        public bool Opens { get; init; } = true;

        public Action Before { get; init; } = () => { };

        public string? Name { get; private set; }

        public Task<ISavePlace?> AskAsync(string aName)
        {
            if (!Opens)
            {
                throw new InvalidOperationException("no window");
            }

            Name = aName;
            return Task.FromResult<ISavePlace?>(aAnswer is null ? null : new Place(new FolderSavePlace(aAnswer), this));
        }

        private sealed class Place(FolderSavePlace aPlace, Window aWindow) : ISavePlace
        {
            public string Path => aPlace.Path;

            public bool Replaces => aPlace.Replaces;

            public string Temporary => aPlace.Temporary;

            public void Swap()
            {
                aWindow.Before();
                if (aWindow.RefusesSwap)
                {
                    throw new UnauthorizedAccessException("Operation not permitted");
                }

                aPlace.Swap();
            }

            public void Dispose() => aPlace.Dispose();
        }
    }

    /// <summary>A copy that goes wrong on its way.</summary>
    private sealed class Broken(ISaveWindow aWindow, Func<IEnumerable<string>> aKept, string aFault, CancellationTokenSource aStop) : WindowFileSaver(aWindow, aKept)
    {
        protected override async Task WriteAsync(Stream aFrom, Stream aTo, CancellationToken aStopped)
        {
            var vBytes = new byte[aFrom.Length];
            await aFrom.ReadExactlyAsync(vBytes, CancellationToken.None);
            switch (aFault)
            {
                case "short":
                    await aTo.WriteAsync(vBytes.AsMemory(0, vBytes.Length - 10), CancellationToken.None);
                    return;
                case "other bytes":
                    vBytes[1000] ^= 1;
                    break;
                case "disk full":
                    await aTo.WriteAsync(vBytes.AsMemory(0, 1000), CancellationToken.None);
                    throw new IOException("No space left on device : '/somewhere'", 28);
                case "stopped":
                    await aTo.WriteAsync(vBytes.AsMemory(0, 1000), CancellationToken.None);
                    await aStop.CancelAsync();
                    aStopped.ThrowIfCancellationRequested();
                    break;
            }

            await aTo.WriteAsync(vBytes, CancellationToken.None);
        }
    }
}
