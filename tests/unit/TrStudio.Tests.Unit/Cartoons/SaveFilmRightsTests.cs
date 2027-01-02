using System.Xml.Linq;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>What the sandbox gives for Save the film, and what stays closed although the app may now write where the person points (REQ-UI-222, REQ-FN-205).</summary>
public sealed class SaveFilmRightsTests
{
    [Theory(DisplayName = "REQ-UI-222 the Mac shows a save window only to an app that may write what the person picks, in the installed app and in the test build")]
    [InlineData("Entitlements.plist")]
    [InlineData("Entitlements.Debug.plist")]
    public void MayWriteWhatIsPicked(string aFile)
    {
        var vKeys = XDocument.Parse(Source("Platforms/MacCatalyst/" + aFile)).Root!.Element("dict")!.Elements("key").Select(aKey => aKey.Value).ToList();

        Assert.Single(vKeys, "com.apple.security.files.user-selected.read-write");
        Assert.DoesNotContain("com.apple.security.files.user-selected.read-only", vKeys);
        Assert.Contains("com.apple.security.app-sandbox", vKeys);
        // No other folder was opened for it.
        Assert.Single(vKeys, aKey => aKey.EndsWith("home-relative-path.read-write", StringComparison.Ordinal));
        Assert.DoesNotContain(vKeys, aKey => aKey.EndsWith("absolute-path.read-write", StringComparison.Ordinal) || aKey.Contains("downloads", StringComparison.Ordinal));
    }

    [Theory(DisplayName = "REQ-FN-205 no right to keep a folder is left, as no folder is linked any more")]
    [InlineData("Entitlements.plist")]
    [InlineData("Entitlements.Debug.plist")]
    public void KeepsNoFolder(string aFile)
        => Assert.DoesNotContain(XDocument.Parse(Source("Platforms/MacCatalyst/" + aFile)).Root!.Element("dict")!.Elements("key"), aKey => aKey.Value.Contains("bookmarks", StringComparison.Ordinal));

    [Fact(DisplayName = "REQ-UI-222 the Mac app saves with its own window, keeps clear of the library and of the shared folder with models, and a host without one says so")]
    public void TheAppUsesThem()
    {
        var vStart = Source("MauiProgram.cs");

        Assert.Contains("new TrStudioUI.Services.WindowFileSaver(new TrStudio.Platforms.MacCatalyst.MacSaveWindow(), () => [vLibrary.DataFolder,", vStart, StringComparison.Ordinal);
        Assert.Contains("LocalModelOptions>().ModelRoot]", vStart, StringComparison.Ordinal);
        Assert.Contains("IFileSaver, TrStudioUI.Services.NoFileSaver", vStart, StringComparison.Ordinal);
    }

    private static string Source(string aFile) => File.ReadAllText(Path.Combine(Venice.RepoPaths.Root, "src", "TrStudio", aFile));
}
