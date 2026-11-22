using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.Engine.Domain.Media;
using TrStudio.Engine.Domain.Video;
using TrStudio.Tests.Unit.Video;

namespace TrStudio.Tests.Unit.Media;

/// <summary>The preview / poster-frame service (REQ-UI-120): caching, kinds, missing files and the fallback.</summary>
public sealed class AssetThumbnailTests
{
    private static string NewFolder() => Path.Combine(TestTemp.Root, "thumbs-" + Guid.NewGuid().ToString("N"));

    private static AssetThumbnailService Service(IMediaThumbnailer aThumbnailer) =>
        new(aThumbnailer, NullLogger<AssetThumbnailService>.Instance);

    [Fact]
    public async Task Missing_file_and_audio_give_no_preview()
    {
        var vFolder = NewFolder();
        Directory.CreateDirectory(vFolder);
        var vService = Service(new StubThumbnailer(true));
        Assert.Null(await vService.GetAsync(Path.Combine(vFolder, "nope.png"), "image"));
        var vAudio = Path.Combine(vFolder, "a.wav");
        await File.WriteAllBytesAsync(vAudio, new byte[] { 1, 2, 3 });
        Assert.Null(await vService.GetAsync(vAudio, "audio"));
    }

    [Fact]
    public async Task A_clip_gets_a_poster_cached_beside_it_and_made_once()
    {
        var vFolder = NewFolder();
        Directory.CreateDirectory(vFolder);
        var vClip = Path.Combine(vFolder, "c.mp4");
        await File.WriteAllBytesAsync(vClip, new byte[] { 1, 2, 3 });
        var vStub = new StubThumbnailer(true);
        var vService = Service(vStub);

        var vFirst = await vService.GetAsync(vClip, "video");
        var vSecond = await vService.GetAsync(vClip, "video");

        Assert.NotNull(vFirst);
        Assert.Equal(vClip + ".thumb.jpg", vFirst!.Path);
        Assert.Equal("image/jpeg", vFirst.ContentType);
        Assert.Equal(vFirst.Path, vSecond!.Path);
        Assert.Equal(1, vStub.Calls);
    }

    [Fact]
    public async Task A_clip_whose_frame_cannot_be_taken_has_no_poster_but_a_picture_falls_back_to_itself()
    {
        var vFolder = NewFolder();
        Directory.CreateDirectory(vFolder);
        var vClip = Path.Combine(vFolder, "c.mp4");
        var vPicture = Path.Combine(vFolder, "p.png");
        await File.WriteAllBytesAsync(vClip, new byte[] { 1 });
        await File.WriteAllBytesAsync(vPicture, new byte[] { 1 });
        var vService = Service(new StubThumbnailer(false));

        Assert.Null(await vService.GetAsync(vClip, "video"));
        var vBack = await vService.GetAsync(vPicture, "image");
        Assert.Equal(vPicture, vBack!.Path);
        Assert.Equal("image/png", vBack.ContentType);
    }

    [FfmpegFact]
    public async Task Real_ffmpeg_makes_a_small_poster_from_a_real_clip_and_a_small_copy_of_a_picture()
    {
        var vFolder = NewFolder();
        var vClip = FfmpegCli.MakeClip(vFolder, "real", 2);
        var vService = Service(new FfmpegMediaThumbnailer(new FfmpegRunner(NullLogger<FfmpegRunner>.Instance)));

        var vPoster = await vService.GetAsync(vClip, "video");
        Assert.NotNull(vPoster);
        var vBytes = await File.ReadAllBytesAsync(vPoster!.Path);
        Assert.True(vBytes.Length > 100);
        Assert.Equal(0xFF, vBytes[0]);
        Assert.Equal(0xD8, vBytes[1]);

        // A picture: the poster itself is a JPEG; scale it again as a picture.
        var vPicture = Path.Combine(vFolder, "pic.jpg");
        File.Copy(vPoster.Path, vPicture);
        var vCopy = await vService.GetAsync(vPicture, "image");
        Assert.Equal(vPicture + ".thumb.jpg", vCopy!.Path);
        Assert.True(File.Exists(vCopy.Path));
    }

    private sealed class StubThumbnailer : IMediaThumbnailer
    {
        private readonly bool objWorks;

        public StubThumbnailer(bool aWorks) => objWorks = aWorks;

        public int Calls { get; private set; }

        public string Name => "stub";

        public bool IsAvailable => true;

        public async Task<bool> WriteThumbnailAsync(string aSourcePath, bool aIsVideo, string aOutputPath, int aMaxEdge, CancellationToken aCancellationToken = default)
        {
            Calls++;
            if (!objWorks)
            {
                return false;
            }

            await File.WriteAllBytesAsync(aOutputPath, new byte[] { 0xFF, 0xD8, 1, 2 }, aCancellationToken);
            return true;
        }
    }
}
