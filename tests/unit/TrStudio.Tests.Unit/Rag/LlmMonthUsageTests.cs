using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Models;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.Rag;

/// <summary>
/// REQ-UI-140: the top bar's "tokens this month" is the signed-in user's sum over the current month,
/// read from the local database, so it is still there after the app restarts. The real engine on a
/// SQLite file under tests/.artifacts, started twice on the same folder.
/// </summary>
public class LlmMonthUsageTests
{
    /// <summary>REQ-UI-140: usage written before a restart is still in the month total after it, per user.</summary>
    [Fact(DisplayName = "REQ-UI-140 MonthTokenTotalSurvivesRestart")]
    public async Task MonthTokenTotalSurvivesRestart()
    {
        var vFolder = DesktopEngine.NewFolder();
        try
        {
            await using (var vFirst = await DesktopEngine.StartAsync(vFolder, aStartWorkers: false))
            {
                vFirst.KeepFolder = true;
                var vTracker = vFirst.Host.Services.GetRequiredService<ILlmTokenTracker>();
                await vTracker.RecordUsageAsync("user-a", "chat-model", 100, 50, 0m, null);
                await vTracker.RecordUsageAsync("user-a", "chat-model", 30, 20, 0m, null);
                await vTracker.RecordUsageAsync("user-b", "chat-model", 7, 3, 0m, null);
            }

            await using var vSecond = await DesktopEngine.StartAsync(vFolder, aStartWorkers: false);
            var vFresh = vSecond.Host.Services.GetRequiredService<ILlmTokenTracker>();

            // A fresh instance has nothing in memory, yet the month total is there.
            Assert.Equal(0, vFresh.GetUsage("user-a").TotalTokens);
            Assert.Equal(200, (await vFresh.GetMonthUsageAsync("user-a")).TotalTokens);
            Assert.Equal(10, (await vFresh.GetMonthUsageAsync("user-b")).TotalTokens);
            Assert.Equal(0, (await vFresh.GetMonthUsageAsync("user-c")).TotalTokens);

            // The screen's own call returns the same total.
            var vToken = vSecond.SignIn(UserRole.Creator, "user-a");
            var vUsage = await vSecond.Client(vToken).GetFromJsonAsync<LlmUsageResponse>($"{ApiRoutes.Rag}/usage");
            Assert.Equal(200, vUsage!.TotalTokens);
        }
        finally
        {
            try
            {
                Directory.Delete(vFolder, recursive: true);
            }
            catch (Exception)
            {
                // A temporary folder left behind is harmless.
            }
        }
    }
}
