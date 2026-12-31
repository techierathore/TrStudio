#if MACCATALYST && (DEBUG || TRSTUDIO_TEST_LIBRARIES)
using System.Globalization;
using AVKit;
using Foundation;
using UIKit;
using WebKit;

namespace TrStudio.Dev;

/// <summary>
/// For the checks on the real Mac app, in a Debug or test-library build only (never compiled into the installed app): with a test library
/// open, the file <c>drive/in.js</c> in that library is run in the app's own web view and its answer is written to <c>drive/out.txt</c>, so
/// a check can press a button while the Mac's screen is locked and no mouse or keyboard tool works. A file that begins with
/// <c>player:</c> asks about, seeks or closes the app's own clip player instead. Any other library: nothing happens.
/// </summary>
public static class MacTestDriver
{
    private static NSTimer? objTimer;

    /// <summary>The open test library's folder; null when the app's own library is open.</summary>
    public static string? Folder { get; set; }

    /// <summary>Starts looking for the file.</summary>
    /// <param name="aWebView">The app's web view.</param>
    public static void Attach(WKWebView aWebView)
    {
        if (Folder is null)
        {
            return;
        }

        var vFolder = Path.Combine(Folder, "drive");
        Directory.CreateDirectory(vFolder);
        objTimer?.Invalidate();
        objTimer = NSTimer.CreateRepeatingScheduledTimer(0.25, _ => Look(aWebView, vFolder));
    }

    private static void Look(WKWebView aWebView, string aFolder)
    {
        var vIn = Path.Combine(aFolder, "in.js");
        if (!File.Exists(vIn))
        {
            return;
        }

        var vText = File.ReadAllText(vIn).Trim();
        File.Delete(vIn);
        if (vText.StartsWith("player:", StringComparison.Ordinal))
        {
            Answer(aFolder, Player(vText["player:".Length..].Trim()));
            return;
        }

        aWebView.EvaluateJavaScript(new NSString(vText), (aResult, aError) => Answer(aFolder, aError is null ? aResult?.ToString() ?? "null" : "ERROR " + aError.LocalizedDescription + " " + aError.UserInfo));
    }

    private static void Answer(string aFolder, string aText)
    {
        var vOut = Path.Combine(aFolder, "out.txt");
        File.WriteAllText(vOut + ".new", aText);
        File.Move(vOut + ".new", vOut, true);
    }

    private static string Player(string aWhat)
    {
        var vRoot = UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>().SelectMany(aScene => aScene.Windows).Select(aWindow => aWindow.RootViewController);
        var vTop = vRoot.Select(aRoot => aRoot?.PresentedViewController).FirstOrDefault(aShown => aShown is not null);
        var vView = vTop?.ChildViewControllers.OfType<AVPlayerViewController>().FirstOrDefault() ?? vTop as AVPlayerViewController;
        if (vTop is null || vView?.Player is not { } vPlayer)
        {
            return "no player is open";
        }

        if (aWhat.StartsWith("seek ", StringComparison.Ordinal))
        {
            vPlayer.Seek(CoreMedia.CMTime.FromSeconds(double.Parse(aWhat[5..], CultureInfo.InvariantCulture), 600));
        }
        else if (aWhat.StartsWith("press ", StringComparison.Ordinal))
        {
            var vButton = Buttons(vTop.View!).FirstOrDefault(aButton => aButton.CurrentTitle == aWhat[6..] || aButton.AccessibilityIdentifier == aWhat[6..]);
            vButton?.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            return vButton is null ? "no such button" : "pressed " + aWhat[6..];
        }

        else if (aWhat == "views")
        {
            return string.Join("\n", Tree(vView.View!, 0));
        }

        var vItem = vPlayer.CurrentItem;
        return string.Create(CultureInfo.InvariantCulture,
            $"time={vPlayer.CurrentTime.Seconds:0.00} of={vItem?.Duration.Seconds:0.00} rate={vPlayer.Rate} status={vItem?.Status} muted={vPlayer.Muted} volume={vPlayer.Volume} sound-tracks={vItem?.Tracks.Count(aTrack => aTrack.AssetTrack?.MediaType == "soun")} controls={vView.ShowsPlaybackControls} film={vItem?.PresentationSize} drawn={vView.VideoBounds} in={vView.View!.Bounds.Size} sheet={vTop.View!.Bounds.Size} window={vTop.View.Window?.Bounds.Size} error={vItem?.Error?.LocalizedDescription ?? "none"}");
    }

    private static IEnumerable<string> Tree(UIView aView, int aDepth)
        => new[] { $"{new string(' ', aDepth)}{aView.Class.Name} {aView.AccessibilityIdentifier} {aView.AccessibilityLabel} hidden={aView.Hidden} alpha={aView.Alpha} {aView.Frame}" }.Concat(aView.Subviews.SelectMany(aChild => Tree(aChild, aDepth + 1)));

    private static IEnumerable<UIButton> Buttons(UIView aView) => aView.Subviews.SelectMany(aChild => aChild is UIButton vButton ? [vButton] : Buttons(aChild));
}
#endif
