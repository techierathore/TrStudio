using System.Collections.Concurrent;
using System.Net.Http.Headers;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>
/// The passwords of ComfyUI servers that ask for one (BRD-326): a RunPod computer's ComfyUI answers only with the password TrStudio
/// made for it. Kept in memory by address (scheme, host and port), filled from the sealed server list, and put on every call TrStudio
/// makes to that address and to no other. Never logged, never shown.
/// </summary>
public static class ComfyServerPasswords
{
    private static readonly ConcurrentDictionary<string, string> cByAuthority = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Keeps a server's password for its address; an empty password forgets it.</summary>
    /// <param name="aAddress">The server's ComfyUI address.</param>
    /// <param name="aPassword">The password, or empty.</param>
    public static void Remember(string aAddress, string? aPassword)
    {
        if (!TryAuthority(aAddress, out var vAuthority))
        {
            return;
        }

        if (string.IsNullOrEmpty(aPassword))
        {
            cByAuthority.TryRemove(vAuthority, out _);
        }
        else
        {
            cByAuthority[vAuthority] = aPassword;
        }
    }

    /// <summary>The password kept for an address, or null.</summary>
    /// <param name="aUri">The address a call goes to.</param>
    /// <returns>The password, or null.</returns>
    public static string? For(Uri? aUri)
        => aUri is not null && aUri.IsAbsoluteUri && cByAuthority.TryGetValue(aUri.GetLeftPart(UriPartial.Authority), out var vPassword) ? vPassword : null;

    private static bool TryAuthority(string aAddress, out string aAuthority)
    {
        aAuthority = string.Empty;
        if (!Uri.TryCreate((aAddress ?? string.Empty).Trim(), UriKind.Absolute, out var vUri))
        {
            return false;
        }

        aAuthority = vUri.GetLeftPart(UriPartial.Authority);
        return true;
    }
}

/// <summary>
/// Puts a ComfyUI server's password on a call to that server's address (BRD-326), on every HTTP client of the app, so a picture job,
/// a Test, an import or a model list reach a RunPod computer's ComfyUI the same way they reach one on the network. A call to any other
/// address is left as it is.
/// </summary>
public sealed class ComfyPasswordHandler : DelegatingHandler
{
    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
    {
        if (aRequest.Headers.Authorization is null && ComfyServerPasswords.For(aRequest.RequestUri) is { } vPassword)
        {
            aRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", vPassword);
        }

        return base.SendAsync(aRequest, aCancellationToken);
    }
}
