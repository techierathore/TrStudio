using System.Net;
using System.Net.Sockets;

namespace TrStudio.Engine.Infrastructure.ComfyServers;

/// <summary>
/// REQ-UI-196 (BRD-330): macOS asks before an app may talk to other computers on the home network, and until the person
/// allows it every call fails as if there were no network. This tells that failure apart from "nothing is running there".
/// </summary>
public static class HomeNetworkBlock
{
    /// <summary>The page of System Settings that holds the switch.</summary>
    public const string SettingsLink = "x-apple.systempreferences:com.apple.preference.security?Privacy_LocalNetwork";

    private static readonly string[] BlockWords = { "local network prohibited", "appears to be offline", "no route to host", "network is unreachable" };

    /// <summary>What the person is told.</summary>
    /// <param name="aAddress">The server's address.</param>
    public static string Message(string aAddress)
        => $"This Mac is not letting TrStudio reach {aAddress} on your home network. Press \"Open Local Network settings\", switch TrStudio on, then press Test again.";

    /// <summary>Whether a failed call looks like macOS holding the app back.</summary>
    /// <param name="aAddress">The address called.</param>
    /// <param name="aException">The failure.</param>
    /// <param name="aIsMac">Whether the app runs on a Mac.</param>
    public static bool Looks(string aAddress, Exception aException, bool aIsMac)
    {
        if (!aIsMac || !IsOnHomeNetwork(aAddress))
        {
            return false;
        }

        for (var vException = aException; vException is not null; vException = vException.InnerException)
        {
            if (vException is SocketException { SocketErrorCode: SocketError.HostUnreachable or SocketError.NetworkUnreachable or SocketError.AccessDenied })
            {
                return true;
            }

            if (BlockWords.Any(aWord => vException.Message.Contains(aWord, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether an address is this Mac or a computer on the home network. One that cannot be read, or that only has a name on the internet, is not.</summary>
    /// <param name="aAddress">The address.</param>
    public static bool IsOwnMachine(string? aAddress)
        => Uri.TryCreate(aAddress, UriKind.Absolute, out var vUri) && (vUri.IsLoopback || IsOnHomeNetwork(aAddress!));

    /// <summary>Whether an address is another computer on the home network (not this one, not the internet).</summary>
    /// <param name="aAddress">The address.</param>
    public static bool IsOnHomeNetwork(string aAddress)
    {
        if (!Uri.TryCreate(aAddress, UriKind.Absolute, out var vUri))
        {
            return false;
        }

        if (vUri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!IPAddress.TryParse(vUri.Host, out var vAddress) || vAddress.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var vBytes = vAddress.GetAddressBytes();
        return vBytes[0] == 10 || (vBytes[0] == 192 && vBytes[1] == 168) || (vBytes[0] == 172 && vBytes[1] is >= 16 and <= 31) || (vBytes[0] == 169 && vBytes[1] == 254);
    }
}
