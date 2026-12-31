using System.Net;
using System.Net.Http.Headers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Infrastructure.Install;

/// <summary>
/// The owner's Hugging Face key (owner, 23 Dec 2026): typed on RunPod &amp; Ops beside the RunPod key and kept the same way, sealed in the
/// key store of the app's own library, never shown again and never logged. With it, the rented computer downloads the video models
/// signed in; without it, it downloads them as before.
/// </summary>
public sealed class HuggingFaceKey
{
    /// <summary>The key store's name for it.</summary>
    public const string StoreName = "HuggingFace";

    /// <summary>Hugging Face's own "who am I" address, which answers 401 to a key it does not know.</summary>
    public const string CheckAddress = "https://huggingface.co/api/whoami-v2";

    /// <summary>The named HTTP client for the check.</summary>
    public const string HttpClientName = "HuggingFaceKey";

    private readonly IKeyStore objKeys;
    private readonly IHttpClientFactory objHttp;

    /// <summary>Creates it.</summary>
    /// <param name="aKeys">The sealed key store (the same one as the RunPod key).</param>
    /// <param name="aHttp">Factory of HTTP clients, for the one check with Hugging Face.</param>
    public HuggingFaceKey(IKeyStore aKeys, IHttpClientFactory aHttp)
    {
        objKeys = aKeys;
        objHttp = aHttp;
    }

    /// <summary>The key for a download address on huggingface.co, else null: it never goes to any other address.</summary>
    /// <param name="aUrl">The download address.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The key, or null. Callers never log it.</returns>
    public async Task<string?> ForAsync(string aUrl, CancellationToken aCancellationToken = default)
    {
        var vHost = Uri.TryCreate(aUrl, UriKind.Absolute, out var vUri) && vUri.Scheme == Uri.UriSchemeHttps ? vUri.Host : string.Empty;
        if (!string.Equals(vHost, "huggingface.co", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var vKey = await objKeys.RetrieveAsync(StoreName, aCancellationToken).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(vKey) ? null : vKey;
    }

    /// <summary>Whether a key is saved (the screen says so; it never shows the key).</summary>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>True when saved.</returns>
    public async Task<bool> IsSavedAsync(CancellationToken aCancellationToken = default)
        => !string.IsNullOrWhiteSpace(await objKeys.RetrieveAsync(StoreName, aCancellationToken).ConfigureAwait(false));

    /// <summary>Asks Hugging Face whether it knows the key, and keeps it only when it does.</summary>
    /// <param name="aKey">The key typed.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>Saved or not, with one plain sentence that never holds the key.</returns>
    public async Task<ProviderConnectResponse> SaveAsync(string? aKey, CancellationToken aCancellationToken = default)
    {
        var vKey = aKey?.Trim() ?? string.Empty;
        if (vKey.Length == 0)
        {
            return Answer(false, "Paste a Hugging Face key first. Nothing was changed.");
        }

        try
        {
            using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
            vLimit.CancelAfter(TimeSpan.FromSeconds(20));
            using var vRequest = new HttpRequestMessage(HttpMethod.Get, CheckAddress);
            vRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", vKey);
            using var vResponse = await objHttp.CreateClient(HttpClientName).SendAsync(vRequest, vLimit.Token).ConfigureAwait(false);
            if (vResponse.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return Answer(false, "Hugging Face does not know this key. Nothing was saved.");
            }

            if (!vResponse.IsSuccessStatusCode)
            {
                return Answer(false, $"Hugging Face answered {(int)vResponse.StatusCode}, so the key was not saved. Try again in a minute.");
            }
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException)
        {
            if (aCancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return Answer(false, "Hugging Face did not answer, so the key was not saved. Try again in a minute.");
        }

        await objKeys.StoreAsync(StoreName, vKey, aCancellationToken).ConfigureAwait(false);
        return Answer(true, "Hugging Face key saved. The rented computer now downloads the video models signed in.");
    }

    private static ProviderConnectResponse Answer(bool aSaved, string aMessage) => new() { Key = "huggingface", Connected = aSaved, Message = aMessage };
}
