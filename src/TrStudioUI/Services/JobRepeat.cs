using System.Text.Json;
using TrStudio.Models;

namespace TrStudioUI.Services;

/// <summary>Repeats an earlier job with its own settings (REQ-FN-018), and says why when it was not taken.</summary>
public static class JobRepeat
{
    /// <summary>Sends it.</summary>
    /// <param name="aClient">The client of the app's own service.</param>
    /// <param name="aId">The job, or its line in the log.</param>
    /// <returns>Null when it was taken, otherwise the reason.</returns>
    public static async Task<string?> SendAsync(HttpClient aClient, Guid aId)
    {
        try
        {
            using var vAnswer = await aClient.PostAsync($"{ApiRoutes.GenerationLog}/{aId}/reproduce", null);
            if (vAnswer.IsSuccessStatusCode)
            {
                return null;
            }

            using var vDocument = JsonDocument.Parse(await vAnswer.Content.ReadAsStringAsync());
            foreach (var vName in new[] { "detail", "error" })
            {
                if (vDocument.RootElement.ValueKind == JsonValueKind.Object && vDocument.RootElement.TryGetProperty(vName, out var vText) && vText.ValueKind == JsonValueKind.String)
                {
                    return vText.GetString();
                }
            }
        }
        catch (Exception vException) when (vException is HttpRequestException or JsonException)
        {
            // No answer, or one without words.
        }

        return "It was not started.";
    }
}
