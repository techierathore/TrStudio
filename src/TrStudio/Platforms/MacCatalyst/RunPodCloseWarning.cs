using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.InProcess;
using UserNotifications;

namespace TrStudio;

/// <summary>
/// The warning when TrStudio closes with a RunPod computer running (BRD-323, owner of 10 Dec 2026). While a computer runs, macOS is asked
/// once for leave to show notifications; when the window closes, a notification says the computer still runs, what it costs and when
/// RunPod stops it by itself.
/// </summary>
internal static class RunPodCloseWarning
{
    private static bool cAsked;

    /// <summary>Watches a window.</summary>
    /// <param name="aWindow">The window.</param>
    /// <param name="aServices">The app's services, or null.</param>
    public static void Watch(Window aWindow, IServiceProvider? aServices)
    {
        var vTimer = new System.Threading.Timer(_ => _ = AskWhenRunningAsync(aServices), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60));
        aWindow.Destroying += (_, _) =>
        {
            vTimer.Dispose();
            try
            {
                var vWarning = Service(aServices)?.RunningWarningAsync().GetAwaiter().GetResult();
                if (vWarning is not null)
                {
                    var vContent = new UNMutableNotificationContent { Title = "TrStudio: RunPod computer still running", Body = vWarning };
                    var vRequest = UNNotificationRequest.FromIdentifier("trstudio-runpod-running", vContent, null);
                    UNUserNotificationCenter.Current.AddNotificationRequest(vRequest, null);
                }
            }
            catch (Exception)
            {
                // Closing: nothing more can be done; RunPod still stops it at the idle time.
            }
        };
    }

    private static RunPodComputerService? Service(IServiceProvider? aServices)
        => aServices?.GetService(typeof(LibraryRouter)) is LibraryRouter vRouter ? vRouter.Root.Services.GetService(typeof(RunPodComputerService)) as RunPodComputerService : null;

    private static async Task AskWhenRunningAsync(IServiceProvider? aServices)
    {
        if (cAsked || Service(aServices) is not { } vService || await vService.RunningWarningAsync().ConfigureAwait(false) is null)
        {
            return;
        }

        cAsked = true;
        await UNUserNotificationCenter.Current.RequestAuthorizationAsync(UNAuthorizationOptions.Alert | UNAuthorizationOptions.Sound).ConfigureAwait(false);
    }
}
