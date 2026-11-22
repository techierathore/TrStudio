using TrStudio.Models.Enums;

namespace TrStudio.Models.Contracts;

/// <summary>
/// Response body for a successful login, carrying the AppManager session and routing hints.
/// </summary>
public class LoginResponse
{
    /// <summary>The JWT bearer token for the user session.</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>The refresh token used to renew the session.</summary>
    public string RefreshToken { get; set; } = string.Empty;

    /// <summary>The AppManager user id; TrStudio's ownership reference (never the app DB).</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>The application role resolved for this user.</summary>
    public UserRole Role { get; set; }

    /// <summary>The user's first name as AppManager holds it; empty when AppManager has none (owner run of
    /// 21 Nov 2026: the top bar shows the first name).</summary>
    public string FirstName { get; set; } = string.Empty;

    /// <summary>The path the UI should land on after login (setup gate aware).</summary>
    public string DefaultLandingPath { get; set; } = "/";

    /// <summary>Whether first-run setup has been completed on this instance.</summary>
    public bool SetupComplete { get; set; }

    /// <summary>
    /// Set when "Remember me" was ticked but this computer could not keep the sign-in (its key
    /// protection refused, as the Keychain refuses an unsigned Mac build): the person is signed in for
    /// this session only, and the screen says why.
    /// </summary>
    public string? NotKeptReason { get; set; }
}
