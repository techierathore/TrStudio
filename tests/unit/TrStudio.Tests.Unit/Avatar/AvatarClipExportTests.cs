using TrStudio.Models.Contracts;
using TrStudioUI.Pages.Avatar;
using TrStudioUI.Services;

namespace TrStudio.Tests.Unit.Avatar;

/// <summary>Avatar studio's finished clip (REQ-UI-152) and Export MP4 (REQ-UI-153).</summary>
public class AvatarClipExportTests
{
    private static AssetResponse Asset(string aKind, int aMinutes = 0) =>
        new() { AssetId = Guid.NewGuid(), Kind = aKind, CreatedUtc = new DateTime(2026, 11, 30, 10, aMinutes, 0, DateTimeKind.Utc) };

    [Fact(DisplayName = "REQ-UI-152 a finished job with no video asset finds no clip, so no success is shown")]
    public void Req_UI_152_NoVideoNoClip()
    {
        Assert.Null(AvatarClipRules.PickVideo(null));
        Assert.Null(AvatarClipRules.PickVideo(new List<AssetResponse>()));
        Assert.Null(AvatarClipRules.PickVideo(new[] { Asset("image"), Asset("audio") }));
        Assert.Contains("no video file was found", AvatarClipRules.NoClipMessage);
    }

    [Fact(DisplayName = "REQ-UI-152 a finished job with a video asset gives that video to the player")]
    public void Req_UI_152_VideoIsPlayed()
    {
        var vOld = Asset("video", 1);
        var vNew = Asset("video", 5);
        var vPicked = AvatarClipRules.PickVideo(new[] { Asset("image", 9), vOld, vNew });
        Assert.Equal(vNew.AssetId, vPicked!.AssetId);
        Assert.Equal("Talking-head clip rendered on Wan.", AvatarClipRules.RenderedMessage("Wan"));
    }

    [Fact(DisplayName = "REQ-UI-153 the exported file name is character-yyyyMMdd-HHmm.mp4")]
    public void Req_UI_153_FileName()
    {
        var vNow = new DateTime(2026, 11, 30, 9, 5, 0);
        Assert.Equal("Asha-20261130-0905.mp4", ClipExportName.Build("Asha", vNow));
        Assert.Equal("Asha-Rao-20261130-0905.mp4", ClipExportName.Build("Asha / Rao", vNow));
        Assert.Equal("clip-20261130-0905.mp4", ClipExportName.Build("  ", vNow));
    }

    [Fact(DisplayName = "REQ-UI-153 Export MP4 writes the clip file into the folder and names it")]
    public async Task Req_UI_153_ExportWritesFile()
    {
        var vFolder = Path.Combine(Path.GetTempPath(), "trstudio-clip-export-" + Guid.NewGuid().ToString("N"));
        try
        {
            IClipExport vExport = new FolderClipExport(vFolder);
            var vNow = new DateTime(2026, 11, 30, 9, 5, 0);
            var vResult = await vExport.SaveAsync(new byte[] { 1, 2, 3 }, "Asha", vNow);
            Assert.True(vResult.Ok);
            Assert.Equal(Path.Combine(vFolder, "Asha-20261130-0905.mp4"), vResult.Path);
            Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(vResult.Path!));
            Assert.Contains("Asha-20261130-0905.mp4", vResult.Message);

            // The same minute never overwrites the first file.
            var vSecond = await vExport.SaveAsync(new byte[] { 9 }, "Asha", vNow);
            Assert.EndsWith("Asha-20261130-0905-2.mp4", vSecond.Path);
            Assert.Equal(2, Directory.GetFiles(vFolder).Length);
        }
        finally
        {
            if (Directory.Exists(vFolder))
            {
                Directory.Delete(vFolder, true);
            }
        }
    }

    [Fact(DisplayName = "REQ-UI-153 the browser stand-in saves nothing and says so")]
    public async Task Req_UI_153_NoExportSavesNothing()
    {
        var vResult = await new NoClipExport().SaveAsync(new byte[] { 1 }, "Asha", DateTime.Now);
        Assert.False(vResult.Ok);
        Assert.Null(vResult.Path);
    }

    [Fact(DisplayName = "REQ-UI-153 a test library exports inside its own Exports folder, the owner's library to Movies")]
    public void Req_UI_153_ExportFolderChoice()
    {
        Assert.Equal("/lib/test-a/Exports", ExportFolder.For("/lib/test-a", "test-a", "/Users/o/Movies"));
        Assert.Equal("/Users/o/Movies/TrStudio", ExportFolder.For("/data/TrStudio", null, "/Users/o/Movies"));
        Assert.Equal("/Users/o/Movies/TrStudio", ExportFolder.For("/data/TrStudio", "", "/Users/o/Movies"));
        Assert.True(ExportFolder.IsTestLibrary("test-x"));
        Assert.False(ExportFolder.IsTestLibrary("mine"));
    }
}
