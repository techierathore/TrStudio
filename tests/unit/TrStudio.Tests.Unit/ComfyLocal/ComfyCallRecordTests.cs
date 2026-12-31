using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.ComfyLocal;

/// <summary>The peak memory of a local ComfyUI call reaches the call record in the local database and the episode's table of calls.</summary>
public class ComfyCallRecordTests
{
    [Fact]
    public async Task PeakMemory_IsKeptInTheCallRecord_AndReadBack()
    {
        await using var vEngine = await DesktopEngine.StartAsync();
        var vLog = vEngine.Host.Services.GetRequiredService<IGenerationLogRepository>();
        var vJobId = Guid.NewGuid();
        var vSent = new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc);

        await vLog.InsertAsync(new GenerationLogEntry
        {
            LogId = Guid.NewGuid(),
            JobId = vJobId,
            UserId = "user-a",
            ModelId = "wan-local",
            Tier = GenerationTier.Fast,
            Outcome = "succeeded",
            ActualCost = 0m,
            RequestSentUtc = vSent,
            AnswerReceivedUtc = vSent.AddMinutes(25),
            DurationMs = 25 * 60 * 1000,
            PeakMemoryGb = 52.84m,
            PeakVramGb = 31.2m,
            CreatedUtc = vSent.AddMinutes(25)
        });

        var vRecord = Assert.Single(await vLog.ListByJobsAsync(new[] { vJobId }, "user-a"));
        Assert.Equal(52.84m, vRecord.PeakMemoryGb);
        Assert.Equal(31.2m, vRecord.PeakVramGb);
        Assert.Equal(0m, vRecord.ActualCost);
    }

    [Fact]
    public void TheTableOfCalls_ShowsThePeakMemory_InTheRowAndInTheCsv()
    {
        var vJobId = Guid.NewGuid();
        var vCalls = new[] { new EpisodeCall { CallIndex = 1, JobId = vJobId, Kind = "take", Label = "take 1", Attempt = 1 } };
        var vRecords = new[]
        {
            new GenerationLogEntry { JobId = vJobId, ModelId = "wan-local", Outcome = "succeeded", ActualCost = 0m, PeakMemoryGb = 52.84m, CreatedUtc = DateTime.UtcNow }
        };

        var vRows = EpisodeCallTable.Rows(vCalls, vRecords);
        var vCsv = EpisodeCallTable.ToCsv(new EpisodeRun { Title = "Pilot", PartNumber = 1, Resolution = "720p" }, vRows, EpisodeCallTable.Totals(vRows, null), "Venice");

        Assert.Equal(52.84m, vRows[0].PeakMemoryGb);
        var vLines = vCsv.Split('\n');
        Assert.EndsWith("Peak memory GB", vLines[0].TrimEnd());
        Assert.EndsWith(",52.8", vLines[1].TrimEnd());
    }
}
