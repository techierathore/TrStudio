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
}
