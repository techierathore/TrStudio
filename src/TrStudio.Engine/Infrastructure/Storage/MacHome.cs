namespace TrStudio.Engine.Infrastructure.Storage;

/// <summary>The owner's home folder on the Mac, inside or outside the app's sandbox.</summary>
public static class MacHome
{
    private const string ContainerMarker = "/Library/Containers/";

    /// <summary>Whether the app runs inside the Mac App Sandbox: its profile folder is then its container under ~/Library/Containers/.</summary>
    /// <returns>True when sandboxed.</returns>
    public static bool IsSandboxed() =>
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).Contains(ContainerMarker, StringComparison.Ordinal);

    /// <summary>The owner's real home folder; inside the sandbox the profile folder is the app's container, so the real one is read from it.</summary>
    /// <returns>The real home folder.</returns>
    public static string RealHome()
    {
        var vProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var vAt = vProfile.IndexOf(ContainerMarker, StringComparison.Ordinal);
        return vAt > 0 ? vProfile[..vAt] : vProfile;
    }
}
