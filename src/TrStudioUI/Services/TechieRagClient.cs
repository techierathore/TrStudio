using System.Net.Http.Json;
using TrStudio.Models;
using TrStudio.Models.Contracts;

namespace TrStudioUI.Services;

/// <summary>
/// How a screen makes a picture or a shot through TechieRag (BRD-364 to BRD-368) and follows it: start, then look once
/// a second until it is done, failed or cancelled. There is no time limit: a talking shot takes about a quarter of an
/// hour, and a shot that waits for the one before starts by itself when that one finishes (BRD-371).
/// </summary>
public static class TechieRagClient
{
    /// <summary>Starts a picture.</summary>
    /// <returns>Where it stands; a refused request comes back failed with its plain line.</returns>
    public static Task<TechieRagJobView> PictureAsync(HttpClient aClient, TechieRagPictureRequest aRequest, CancellationToken aCancellationToken) =>
        PostAsync(aClient, $"{ApiRoutes.TechieRag}/picture", aRequest, aCancellationToken);

    /// <summary>Starts a shot.</summary>
    /// <returns>Where it stands; a refused request comes back failed with its plain line.</returns>
    public static Task<TechieRagJobView> ShotAsync(HttpClient aClient, TechieRagShotRequest aRequest, CancellationToken aCancellationToken) =>
        PostAsync(aClient, $"{ApiRoutes.TechieRag}/shot", aRequest, aCancellationToken);

    /// <summary>Follows a job to its end.</summary>
    /// <param name="aClient">The API client.</param>
    /// <param name="aStarted">The job as it started.</param>
    /// <param name="aOnChange">Called on every look.</param>
    /// <param name="aCancellationToken">Cancelled when the page closes (the job itself goes on).</param>
    /// <returns>The job's end.</returns>
    public static async Task<TechieRagJobView> FollowAsync(HttpClient aClient, TechieRagJobView aStarted, Func<TechieRagJobView, Task> aOnChange, CancellationToken aCancellationToken)
    {
        var vView = aStarted;
        await aOnChange(vView);
        while (!vView.IsOver && vView.JobId.Length > 0)
        {
            await Task.Delay(1000, aCancellationToken);
            try
            {
                vView = await aClient.GetFromJsonAsync<TechieRagJobView>($"{ApiRoutes.TechieRag}/jobs/{vView.JobId}", aCancellationToken) ?? vView;
            }
            catch (HttpRequestException)
            {
                continue;
            }

            await aOnChange(vView);
        }

        return vView;
    }

    /// <summary>Cancels a job.</summary>
    public static async Task CancelAsync(HttpClient aClient, string aJobId)
    {
        if (aJobId.Length > 0)
        {
            await aClient.PostAsync($"{ApiRoutes.TechieRag}/jobs/{aJobId}/cancel", null);
        }
    }

    /// <summary>A kept clip or picture from the library, or null when it cannot be read (finding 4: its measured length and size).</summary>
    public static async Task<AssetResponse?> AssetAsync(HttpClient aClient, Guid aAssetId, CancellationToken aCancellationToken)
    {
        try
        {
            return await aClient.GetFromJsonAsync<AssetResponse>($"{ApiRoutes.Assets}/{aAssetId}", aCancellationToken).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is HttpRequestException or System.Text.Json.JsonException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The progress bar's value for a job, 0 to 99 until it is done.</summary>
    /// <param name="aView">The job.</param>
    public static int Percent(TechieRagJobView aView) =>
        aView.State == "done" ? 100 : aView.Total > 0 ? (int)Math.Clamp(aView.Completed * 99 / aView.Total, 1, 99) : 1;

    private static async Task<TechieRagJobView> PostAsync<T>(HttpClient aClient, string aRoute, T aRequest, CancellationToken aCancellationToken)
    {
        var vResponse = await aClient.PostAsJsonAsync(aRoute, aRequest, aCancellationToken);
        if (!vResponse.IsSuccessStatusCode)
        {
            return new TechieRagJobView { State = "failed", Line = $"TechieRag could not start ({(int)vResponse.StatusCode})." };
        }

        return await vResponse.Content.ReadFromJsonAsync<TechieRagJobView>(aCancellationToken)
            ?? new TechieRagJobView { State = "failed", Line = "TechieRag gave no answer." };
    }
}
