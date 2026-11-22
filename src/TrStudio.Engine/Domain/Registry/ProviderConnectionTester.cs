using TrStudio.Models.Contracts;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Registry;

/// <summary>
/// The connection test for the key providers other than Venice (which has its own, REQ-UI-083):
/// HeyGen (its remaining-quota read) and RunPod (the endpoint's health read). The closed-API
/// aggregator has no free authenticated read, so its test says so plainly instead of pretending.
/// A provider is switched on only after its key is saved and this test has passed (REQ-FN-118).
/// The key is sent to the provider only and is never logged or returned.
/// </summary>
public class ProviderConnectionTester
{
    private readonly IKeyStore objKeyStore;
    private readonly IProviderKeyRepository objKeys;
    private readonly IHttpClientFactory objHttp;

    /// <summary>Creates the tester.</summary>
    public ProviderConnectionTester(IKeyStore aKeyStore, IProviderKeyRepository aKeys, IHttpClientFactory aHttp)
    {
        objKeyStore = aKeyStore;
        objKeys = aKeys;
        objHttp = aHttp;
    }

    /// <summary>Tests the stored key of one provider.</summary>
    /// <param name="aProviderName">HeyGen, RunPod or ClosedApi.</param>
    /// <param name="aCancellationToken">Token to cancel the operation.</param>
    /// <returns>The result; never contains the key.</returns>
    public async Task<ProviderTestConnectionResponse> TestAsync(string aProviderName, CancellationToken aCancellationToken = default)
    {
        var vResponse = new ProviderTestConnectionResponse { ProviderName = aProviderName };
        var vInfo = await objKeys.GetInfoAsync(aProviderName, aCancellationToken).ConfigureAwait(false);
        var vKey = vInfo is { HasKey: true } ? await objKeyStore.RetrieveAsync(aProviderName, aCancellationToken).ConfigureAwait(false) : null;
        if (string.IsNullOrEmpty(vKey))
        {
            vResponse.Message = "No key is saved for this provider yet.";
            return vResponse;
        }

        try
        {
            var vClient = objHttp.CreateClient();
            vClient.Timeout = TimeSpan.FromSeconds(15);
            HttpRequestMessage vRequest;
            if (string.Equals(aProviderName, "HeyGen", StringComparison.OrdinalIgnoreCase))
            {
                var vBase = string.IsNullOrWhiteSpace(vInfo!.BaseUrl) ? "https://api.heygen.com" : vInfo.BaseUrl!.TrimEnd('/');
                vRequest = new HttpRequestMessage(HttpMethod.Get, vBase + "/v2/user/remaining_quota");
                vRequest.Headers.Add("X-Api-Key", vKey);
            }
            else if (string.Equals(aProviderName, "RunPod", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(vInfo!.Account))
                {
                    vResponse.Message = "Enter the RunPod endpoint id, save, then test again.";
                    return vResponse;
                }

                var vBase = string.IsNullOrWhiteSpace(vInfo.BaseUrl) ? "https://api.runpod.ai/v2" : vInfo.BaseUrl!.TrimEnd('/');
                vRequest = new HttpRequestMessage(HttpMethod.Get, $"{vBase}/{Uri.EscapeDataString(vInfo.Account!)}/health");
                vRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", vKey);
            }
            else
            {
                vResponse.Connected = true;
                vResponse.Message = "No connection check is available for this provider. The key is saved and is tried on the first job.";
                return vResponse;
            }

            using (vRequest)
            using (var vResult = await vClient.SendAsync(vRequest, aCancellationToken).ConfigureAwait(false))
            {
                vResponse.HttpStatus = (int)vResult.StatusCode;
                vResponse.Connected = vResult.IsSuccessStatusCode;
                vResponse.Message = vResult.IsSuccessStatusCode
                    ? "Connected"
                    : vResult.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden
                        ? "The provider refused this key."
                        : $"The provider answered HTTP {(int)vResult.StatusCode}.";
            }
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            vResponse.Message = "Could not reach the provider. Check the connection and try again.";
        }

        return vResponse;
    }
}
