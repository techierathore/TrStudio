using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Video;
using TrStudio.InProcess;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Desktop;
using TrStudioUI.Components;
using TrStudioUI.Services;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>A film edited outside TrStudio joins Cartoon reels (BRD-347, BRD-348), and a clip of any size plays in the app's own player (BRD-343). Every film here is made up with ffmpeg.</summary>
public sealed class FinishedFilmTests : IDisposable
{
    private const long MegaByte = 1024 * 1024;

    private readonly string objFolder = DesktopEngine.NewFolder();

    public FinishedFilmTests() => Directory.CreateDirectory(objFolder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(objFolder, true);
        }
        catch (IOException)
        {
            // Left for the system's clean-up.
        }
    }

    /// <summary>A two-second film with sound; with a size, filled up to it with the kind of padding an MP4 may carry at its end.</summary>
    private async Task<string> FilmAsync(string aName, long aSize = 0)
    {
        var vPath = Path.Combine(objFolder, aName);
        var vFfmpeg = new FfmpegRunner(NullLogger<FfmpegRunner>.Instance);
        Assert.True(vFfmpeg.IsAvailable, "ffmpeg is needed on this computer for this test");
        await vFfmpeg.RunAsync($"-y -f lavfi -i testsrc=s=384x672:r=24:d=2 -f lavfi -i sine=f=300:d=2 -c:v libx264 -pix_fmt yuv420p -c:a aac \"{vPath}\"");
        var vLength = new FileInfo(vPath).Length;
        if (aSize > vLength)
        {
            var vPadding = (uint)(aSize - vLength);
            await using var vFile = new FileStream(vPath, FileMode.Append);
            await vFile.WriteAsync(new[] { (byte)(vPadding >> 24), (byte)(vPadding >> 16), (byte)(vPadding >> 8), (byte)vPadding, (byte)'f', (byte)'r', (byte)'e', (byte)'e' });
            vFile.SetLength(aSize);
        }

        return vPath;
    }

    private static string Hash(string aPath)
    {
        using var vFile = File.OpenRead(aPath);
        return Convert.ToHexString(SHA256.HashData(vFile));
    }

    private static async Task<CartoonAnswer> SendAsync(HttpClient aClient, string aTitle, string aFile)
    {
        // What the window does: the picked file waits in the app's temporary folder, and its name is sent.
        Directory.CreateDirectory(CartoonFilmRequest.Folder);
        var vHeld = Guid.NewGuid().ToString("N") + ".mp4";
        File.Copy(aFile, Path.Combine(CartoonFilmRequest.Folder, vHeld));
        try
        {
            var vResponse = await aClient.PostAsJsonAsync("/api/v1/cartoon-reels/films", new CartoonFilmRequest(aTitle, Path.GetFileName(aFile), vHeld));
            Assert.True(vResponse.IsSuccessStatusCode, await vResponse.Content.ReadAsStringAsync());
            return (await vResponse.Content.ReadFromJsonAsync<CartoonAnswer>())!;
        }
        finally
        {
            File.Delete(Path.Combine(CartoonFilmRequest.Folder, vHeld));
        }
    }

    [Fact(DisplayName = "REQ-UI-202 AFinishedFilmIsKeptByteForByteAndIsReadyWithoutScenes")]
    public async Task AFinishedFilmIsKeptByteForByte()
    {
        await using var vEngine = await DesktopEngine.StartAsync(objFolder + "-library");
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, CartoonKit.UserId));
        var vFilm = await FilmAsync("my film.mp4");

        var vAnswer = await SendAsync(vClient, " The Lost Kite ", vFilm);

        Assert.Equal(string.Empty, vAnswer.Problem);
        var vReel = Assert.Single((await vClient.GetFromJsonAsync<List<CartoonReelView>>("/api/v1/cartoon-reels"))!);
        Assert.Equal(("The Lost Kite", CartoonStates.Ready), (vReel.Title, vReel.State));
        Assert.Empty(vReel.Scenes);
        Assert.InRange(vReel.DurationSeconds!.Value, 1.9, 2.2);
        Assert.Equal(Hash(vFilm), Hash(vReel.OutputPath!));
        var vPoster = await vClient.GetAsync($"/api/v1/assets/{vReel.VideoAssetId}/thumbnail");
        Assert.Equal("image/jpeg", vPoster.Content.Headers.ContentType?.MediaType);

        // Make this scene again has nothing to work on, whoever asks; another user sees nothing of it.
        var vAgain = await vClient.PostAsJsonAsync($"/api/v1/cartoon-reels/{vReel.Id:D}/scenes/1/again", new CartoonAgainRequest("wrong"));
        Assert.Equal("That scene was not found.", (await vAgain.Content.ReadFromJsonAsync<CartoonAnswer>())!.Problem);
        using var vOther = vEngine.Client(vEngine.SignIn(UserRole.Creator, "another-user"));
        Assert.Empty((await vOther.GetFromJsonAsync<List<CartoonReelView>>("/api/v1/cartoon-reels"))!);
    }

    [Fact(DisplayName = "REQ-UI-202 ATitleThatIsThereAndAFileThatIsNoVideoChangeNothing")]
    public async Task ATitleThatIsThereAndAFileThatIsNoVideoChangeNothing()
    {
        await using var vEngine = await DesktopEngine.StartAsync(objFolder + "-library");
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, CartoonKit.UserId));
        var vFilm = await FilmAsync("film.mp4");
        var vFirst = (await SendAsync(vClient, "Rain Day", vFilm)).Reel!;
        var vFiles = Directory.GetFiles(vEngine.Folder, "*.mp4*", SearchOption.AllDirectories).Length;

        var vText = Path.Combine(objFolder, "no-film.mp4");
        await File.WriteAllTextAsync(vText, "not a film");
        var vWrongKind = Path.Combine(objFolder, "film.mov");
        File.Copy(vFilm, vWrongKind);
        foreach (var (vTitle, vFile, vWords) in new[]
        {
            (" rain DAY", vFilm, "A cartoon called rain DAY is already in Your cartoons. Nothing was changed."),
            ("Another", vText, "cannot be opened as a video"),
            ("Another", vWrongKind, "must be an MP4"),
            (" ", vFilm, "Type the video's title first."),
            (new string('x', 201), vFilm, "too long")
        })
        {
            var vAnswer = await SendAsync(vClient, vTitle, vFile);
            Assert.Null(vAnswer.Reel);
            Assert.Contains(vWords, vAnswer.Problem, StringComparison.Ordinal);
        }

        Assert.Equal(vFirst.Id, Assert.Single((await vClient.GetFromJsonAsync<List<CartoonReelView>>("/api/v1/cartoon-reels"))!).Id);
        Assert.Equal(vFiles, Directory.GetFiles(vEngine.Folder, "*.mp4*", SearchOption.AllDirectories).Length);

        // Only a name inside the waiting folder is opened, never a path.
        var vPath = await vClient.PostAsJsonAsync("/api/v1/cartoon-reels/films", new CartoonFilmRequest("Sly", "film.mp4", vFilm));
        Assert.Contains("did not arrive", (await vPath.Content.ReadFromJsonAsync<CartoonAnswer>())!.Problem, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-182 TheCommandAddsTheFilmOnceAndSaysSo")]
    public async Task TheCommandAddsTheFilmOnceAndSaysSo()
    {
        var vLibrary = Path.Combine(objFolder, "library");
        Directory.CreateDirectory(vLibrary);
        await File.WriteAllTextAsync(Path.Combine(vLibrary, LibraryRouter.OwnerFileName), JsonSerializer.Serialize(new { CartoonKit.UserId }));
        LibraryRouter Open() => LibraryRouter.Create(new EngineHostOptions { DataFolder = vLibrary, KeyProtector = new CountingKeyProtector(), StartWorkers = false });
        async Task<(int Exit, string Line)> RunAsync(bool aOpenApp, params string[] aArguments)
        {
            var vOut = new StringWriter();
            var vExit = await CartoonCommandHost.RunAsync(Open, aArguments, () => aOpenApp, vOut);
            return (vExit, Assert.Single(vOut.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)));
        }

        var vFilm = await FilmAsync("kite.mp4");
        Assert.Equal(CartoonCommandExit.Refused, (await RunAsync(true, "--add-cartoon", "Kite", vFilm)).Exit);
        foreach (var (vArguments, vWords) in new[]
        {
            (new[] { "--add-cartoon" }, "the title is missing"),
            (new[] { "--add-cartoon", "Kite" }, "the film's file is missing"),
            (new[] { "--add-cartoon", "Kite", "--library" }, "the film's file is missing"),
            (new[] { "--add-cartoon", "Kite", Path.Combine(objFolder, "none.mp4") }, "none.mp4 was not found"),
            (new[] { "--add-cartoon", "Kite", Path.Combine(objFolder, "kite.mov") }, "must be an MP4")
        })
        {
            var vRun = await RunAsync(false, vArguments);
            Assert.Equal(CartoonCommandExit.CouldNotStart, vRun.Exit);
            Assert.Contains(vWords, vRun.Line, StringComparison.Ordinal);
        }

        Assert.False(File.Exists(Path.Combine(vLibrary, "TrStudio.db")));

        var vFirst = await RunAsync(false, "TrStudio", "--add-cartoon", "Kite", vFilm);
        Assert.True(vFirst.Exit == CartoonCommandExit.Added, vFirst.Line);
        Assert.Contains($"exit=0 added Kite: film kept as it is ({new FileInfo(vFilm).Length} bytes, 2.0 s)", vFirst.Line, StringComparison.Ordinal);
        var vAgain = await RunAsync(false, "--add-cartoon", "kite", vFilm);
        Assert.Equal(CartoonCommandExit.AlreadyThere, vAgain.Exit);
        Assert.Contains("Nothing was changed", vAgain.Line, StringComparison.Ordinal);

        await using var vEngine = await DesktopEngine.StartAsync(vLibrary);
        var vReel = Assert.Single(await vEngine.Host.Services.GetRequiredService<CartoonMaker>().ListAsync(CartoonKit.UserId));
        Assert.Equal(Hash(vFilm), Hash(vReel.OutputPath!));
    }

    /// <summary>The app's own player, as the Mac app has one; it keeps what it was asked to play.</summary>
    private sealed class OwnPlayer(bool aHasOne) : IFileReveal
    {
        public List<string> Played { get; } = new();

        public Task<bool> RevealAsync(string aPath) => Task.FromResult(false);

        public Task<bool> PlayAsync(string aPath, string? aTitle = null)
        {
            Played.Add(aPath);
            return Task.FromResult(aHasOne);
        }
    }

    [Theory(DisplayName = "REQ-UI-201 AClipOfAnySizePlaysInTheAppsOwnPlayer")]
    [InlineData(true, 0)]
    [InlineData(true, 55)] // 50 to 64 MB: the size the Mac's web view refused without a word
    [InlineData(true, 70)]
    [InlineData(false, 0)]
    [InlineData(false, 70)]
    public async Task AClipOfAnySizePlaysInTheAppsOwnPlayer(bool aOwnPlayer, int aMegaBytes)
    {
        await using var vEngine = await DesktopEngine.StartAsync(objFolder + "-library");
        using var vClient = vEngine.Client(vEngine.SignIn(UserRole.Creator, CartoonKit.UserId));
        var vReel = (await SendAsync(vClient, "Film", await FilmAsync("film.mp4", aMegaBytes * MegaByte))).Reel!;
        var vPlayer = new OwnPlayer(aOwnPlayer);
        await using var vPage = new BunitContext();
        vPage.JSInterop.Mode = JSRuntimeMode.Loose;
        var vFactory = Substitute.For<IHttpClientFactory>();
        vFactory.CreateClient(Arg.Any<string>()).Returns(_ => vClient);
        vPage.Services.AddSingleton(vFactory);
        vPage.Services.AddSingleton<IFileReveal>(vPlayer);

        var vMedia = vPage.Render<AssetMedia>(aSet => aSet.Add(aItem => aItem.AssetId, vReel.VideoAssetId!.Value).Add(aItem => aItem.Kind, "video").Add(aItem => aItem.Playable, true).Add(aItem => aItem.Alt, "Film"));
        await vMedia.Find("[data-testid=btn-play-clip]").ClickAsync(new());

        Assert.Equal(new[] { vReel.OutputPath }, vPlayer.Played);
        if (aOwnPlayer)
        {
            // Nothing goes into the page, and the play button stays for the next time.
            Assert.Null(vMedia.Find("video").GetAttribute("src"));
            Assert.Single(vMedia.FindAll("[data-testid=btn-play-clip]"));
            Assert.Empty(vMedia.FindAll("[data-testid=asset-too-large]"));
        }
        else
        {
            vMedia.WaitForAssertion(() => Assert.Equal(aMegaBytes == 0 ? 1 : 0, vMedia.FindAll("video[src^='data:video/mp4']").Count), TimeSpan.FromSeconds(20));
            Assert.Equal(aMegaBytes == 0 ? 0 : 1, vMedia.FindAll("[data-testid=asset-too-large]").Count);
        }
    }
}
