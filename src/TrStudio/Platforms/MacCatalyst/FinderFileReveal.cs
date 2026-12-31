using AVFoundation;
using AVKit;
using Foundation;
using TrStudioUI.Services;
using UIKit;

namespace TrStudio.Platforms.MacCatalyst;

/// <summary>
/// The Mac app's <see cref="IFileReveal"/> (REQ-UI-146): opens Finder at the folder that holds the saved
/// file. The folder is opened (not the file) so no other app starts.
/// </summary>
public sealed class FinderFileReveal : IFileReveal
{
    /// <inheritdoc />
    public Task<bool> RevealAsync(string aPath)
    {
        var vFolder = Directory.Exists(aPath) ? aPath : Path.GetDirectoryName(aPath);
        if (string.IsNullOrEmpty(vFolder) || !Directory.Exists(vFolder))
        {
            return Task.FromResult(false);
        }

        var vOpened = new TaskCompletionSource<bool>();
        Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                var vUrl = NSUrl.FromFilename(vFolder);
                UIApplication.SharedApplication.OpenUrl(vUrl, new UIApplicationOpenUrlOptions(), aOk => vOpened.TrySetResult(aOk));
            }
            catch (Exception)
            {
                vOpened.TrySetResult(false);
            }
        });
        return vOpened.Task;
    }

    /// <inheritdoc />
    public Task<bool> PlayAsync(string aPath, string? aTitle = null)
    {
        if (!File.Exists(aPath))
        {
            return Task.FromResult(false);
        }

        var vShown = new TaskCompletionSource<bool>();
        Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
        {
            try
            {
                var vWindows = UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>().SelectMany(aScene => aScene.Windows).ToList();
                var vTop = (vWindows.FirstOrDefault(aWindow => aWindow.IsKeyWindow) ?? vWindows.FirstOrDefault())?.RootViewController;
                while (vTop?.PresentedViewController is { } vPresented)
                {
                    vTop = vPresented;
                }

                if (vTop is ClipPlayerController)
                {
                    // A second press while the player opens: one player is enough.
                    vShown.TrySetResult(true);
                    return;
                }

                if (vTop is null)
                {
                    vShown.TrySetResult(false);
                    return;
                }

                // AVPlayer reads the file as it plays, so a film of any size opens at once and can be seeked.
                var vPlayer = new AVPlayer(NSUrl.FromFilename(aPath));
                var vView = new ClipPlayerController(vPlayer, string.IsNullOrWhiteSpace(aTitle) ? Path.GetFileNameWithoutExtension(aPath) : aTitle);
                vTop.PresentViewController(vView, true, () =>
                {
                    vPlayer.Play();
                    vShown.TrySetResult(true);
                });
            }
            catch (Exception)
            {
                vShown.TrySetResult(false);
            }
        });
        return vShown.Task;
    }
}

/// <summary>
/// The app's own clip player: the clip whole (16:9, never cropped) with the play bar, its name, and a Close button;
/// Escape closes it too. The clip stops when it closes.
/// </summary>
internal sealed class ClipPlayerController : UIViewController
{
    private readonly AVPlayer objPlayer;
    private readonly string objTitle;

    public ClipPlayerController(AVPlayer aPlayer, string aTitle)
    {
        objPlayer = aPlayer;
        objTitle = aTitle;
        ModalPresentationStyle = UIModalPresentationStyle.FormSheet;
        PreferredContentSize = new CoreGraphics.CGSize(1280, 776);
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.Black;

        var vClose = UIButton.FromType(UIButtonType.System);
        vClose.SetTitle("Close", UIControlState.Normal);
        vClose.AccessibilityLabel = "Close the player";
        vClose.TranslatesAutoresizingMaskIntoConstraints = false;
        vClose.TouchUpInside += (aSender, aArgs) => CloseClip();

        var vName = new UILabel { Text = objTitle, TextColor = UIColor.White, TranslatesAutoresizingMaskIntoConstraints = false };

        var vPlayerView = new AVPlayerViewController
        {
            Player = objPlayer,
            ShowsPlaybackControls = true,
            VideoGravity = AVLayerVideoGravity.ResizeAspect
        };
        AddChildViewController(vPlayerView);
        vPlayerView.View!.TranslatesAutoresizingMaskIntoConstraints = false;
        View.AddSubviews(vName, vClose, vPlayerView.View);
        vPlayerView.DidMoveToParentViewController(this);

        NSLayoutConstraint.ActivateConstraints(new[]
        {
            vName.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor, 16),
            vName.CenterYAnchor.ConstraintEqualTo(vClose.CenterYAnchor),
            vClose.TopAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.TopAnchor, 8),
            vClose.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor, -16),
            vPlayerView.View.TopAnchor.ConstraintEqualTo(vClose.BottomAnchor, 8),
            vPlayerView.View.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            vPlayerView.View.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
            vPlayerView.View.BottomAnchor.ConstraintEqualTo(View.BottomAnchor)
        });
    }

    public override UIKeyCommand[] KeyCommands => new[]
    {
        UIKeyCommand.Create(UIKeyCommand.Escape, 0, new ObjCRuntime.Selector("closeClip"))
    };

    public override bool CanBecomeFirstResponder => true;

    public override void ViewDidAppear(bool aAnimated)
    {
        base.ViewDidAppear(aAnimated);
        BecomeFirstResponder();
    }

    /// <inheritdoc />
    public override void ViewDidDisappear(bool aAnimated)
    {
        base.ViewDidDisappear(aAnimated);
        if (IsBeingDismissed)
        {
            // However it was closed, nothing plays on unseen; full screen only covers this view and plays on.
            objPlayer.Pause();
        }
    }

    [Export("closeClip")]
    private void CloseClip()
    {
        objPlayer.Pause();
        DismissViewController(true, null);
    }
}
