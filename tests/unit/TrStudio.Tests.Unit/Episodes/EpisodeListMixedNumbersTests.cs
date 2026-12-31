using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Infrastructure.Data;
using TrStudioDb;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>REQ-UI-175: the Episodes list reads runs whose number columns hold whole numbers (INTEGER) beside fractions (REAL).</summary>
public class EpisodeListMixedNumbersTests
{
    private const string UserId = "user-a";

    private static EpisodeRun Run(string aKey, double? aSeconds, decimal aCost, DateTime aCreated) => new()
    {
        EpisodeRunId = Guid.NewGuid(),
        UserId = UserId,
        RunKey = aKey,
        SeriesKey = "series",
        Title = aKey,
        PartNumber = 1,
        State = EpisodeStates.Succeeded,
        DurationSeconds = aSeconds,
        CostUsd = aCost,
        CreatedUtc = aCreated
    };

    /// <summary>REQ-UI-175 ListShowsRunsWithWholeAndFractionalSeconds: 15.29 s beside 22 s, and 0 beside 0.31 dollars.</summary>
    [Fact(DisplayName = "REQ-UI-175 ListShowsRunsWithWholeAndFractionalSeconds")]
    public async Task ListShowsRunsWithWholeAndFractionalSeconds()
    {
        var vPath = Path.Combine(TestTemp.Root, "episode-mixed-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            SqliteDatabaseMigrator.MigrateDatabase(vPath);
            var vConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [LocalStoreOptions.DatabasePathKey] = vPath }).Build();
            var vRepository = new EpisodeRepository(new DbConnectionFactory(vConfiguration));
            var vNow = DateTime.UtcNow;
            await vRepository.InsertAsync(Run("whole", 22d, 0m, vNow.AddMinutes(-2)));
            await vRepository.InsertAsync(Run("fraction", 15.29d, 0.31m, vNow.AddMinutes(-1)));
            await vRepository.InsertAsync(Run("none", null, 0m, vNow));

            var vRuns = await vRepository.ListAsync(UserId, 50);

            Assert.Equal(3, vRuns.Count);
            Assert.Equal(22d, vRuns.Single(aRun => aRun.RunKey == "whole").DurationSeconds);
            Assert.Equal(15.29d, vRuns.Single(aRun => aRun.RunKey == "fraction").DurationSeconds);
            Assert.Null(vRuns.Single(aRun => aRun.RunKey == "none").DurationSeconds);
            Assert.Equal(0.31m, vRuns.Single(aRun => aRun.RunKey == "fraction").CostUsd);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var vFile in Directory.GetFiles(TestTemp.Root, Path.GetFileName(vPath) + "*"))
            {
                File.Delete(vFile);
            }
        }
    }
}
