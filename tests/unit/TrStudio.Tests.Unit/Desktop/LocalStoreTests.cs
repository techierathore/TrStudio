using System.Net;
using System.Reflection;
using DbUp.Engine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.Sqlite;
using TrStudio.InProcess;
using TrStudioDb;

namespace TrStudio.Tests.Unit.Desktop;

/// <summary>Phase 3 local store: REQ-FN-089, REQ-FN-090, REQ-UI-102.</summary>
public class SqliteMigrationTests
{
    private static int EmbeddedScriptCount() => typeof(SqliteDatabaseMigrator).Assembly.GetManifestResourceNames()
        .Count(aName => aName.StartsWith(SqliteDatabaseMigrator.ScriptPrefix, StringComparison.Ordinal) && aName.EndsWith(".sql", StringComparison.Ordinal));

    /// <summary>REQ-FN-089: a first start creates TrStudio.db in the data folder and applies every script.</summary>
    [Fact(DisplayName = "REQ-FN-089 FirstStartCreatesDatabaseAndAppliesEveryScript")]
    public async Task FirstStartCreatesDatabaseAndAppliesEveryScript()
    {
        var vFolder = DesktopEngine.NewFolder();
        Assert.False(Directory.Exists(vFolder));

        await using var vEngine = await DesktopEngine.StartAsync(vFolder);

        Assert.Null(vEngine.Host.StartupProblem);
        Assert.True(File.Exists(Path.Combine(vFolder, "TrStudio.db")));
        Assert.Equal(EmbeddedScriptCount(), vEngine.Host.AppliedScripts.Count);
        // 24 translated scripts, 1600_DesktopJobsAndKeys, 0621_PromptChatTokens (the chat's running token count)
        // 1700_VeniceWan3Rows (the Wan 3.0 rows), 1710_DigitalTwin and 1720_ClipSequence (17 Nov 2026), 1730_AppSetting (19 Nov 2026)
        // 1740_ProviderOffWithoutKey (22 Nov 2026) 1750_AddedByUser (23 Nov 2026) and 1760_LlmUsage (27 Nov 2026, the month's chat tokens),
        // 1770_ModelComparison (27 Nov 2026, Compare pictures and Compare video), 1780_Episodes (29 Nov 2026, Make episode).
        // 30 Nov 2026 (ADR-036): 1790_CallRecord adds the record of every call and the episode's list of calls.
        // 2 Dec 2026: 1800_PeakMemory adds the peak memory of a local ComfyUI call to the record.
        // 2 Dec 2026: 1810_LocalEpisode adds the steps of a local episode (carry-on) and the record of a spoken line.
        // 4 Dec 2026: 1820_H3Talking adds the talking-shot choice, size and the one big shot of an episode (MiniMax H3).
        Assert.Equal(24 + 23, EmbeddedScriptCount()); // 9 Dec 2026: + ComfyUI servers, photo characters and voice samples, languages and music;
        // 10 Dec 2026: 1900_RunPodComputer (the RunPod computer, and the RunPod server's password and stopped note).
        // 16 Dec 2026: 1910_CartoonReel (Cartoon reels, phase 5).
        // 31 Dec 2026: 1920_CharacterAge (Adult, Under 18 or not chosen yet).
        // 1 Jan 2027: 1930_LocalComparison (two versions on this Mac side by side), 1940_JobCall (the number of the call a job is in).
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM pragma_table_info('GenerationJob') WHERE name = 'CallId'"));
        Assert.Equal(2L, vEngine.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('LocalComparison', 'LocalComparisonRun')"));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'CartoonReel'"));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'RunPodComputer'"));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM pragma_table_info('ComfyServer') WHERE name = 'RunPodPodId'"));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM pragma_table_info('GenerationLog') WHERE name = 'PeakMemoryGb'"));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM pragma_table_info('GenerationLog') WHERE name = 'BalanceAfterUsd'"));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'EpisodeCall'"));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM pragma_table_info('PromptChatSession') WHERE name = 'Tokens'"));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM pragma_table_info('GenerationJob') WHERE name = 'ProviderRef'"));
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM \"RegistryModel\" WHERE \"RegistryModelId\" = 'stub-echo'"));
    }

    /// <summary>Review of 31 Dec 2026, point 1: the choice Adult or Under 18 comes with a new script; characters and consents from before stay readable.</summary>
    [Fact(DisplayName = "REQ-UI-212 a library from before the choice opens with its characters and consents: no mark is Not chosen yet, the mark for a child is Under 18")]
    public async Task AnOlderLibraryGetsTheChoice()
    {
        var vFolder = DesktopEngine.NewFolder();
        var vPath = Path.Combine(vFolder, "TrStudio.db");
        SqliteDatabaseMigrator.MigrateDatabase(vPath);
        using (var vConnection = new SqliteConnection($"Data Source={vPath}"))
        {
            vConnection.Open();
            using var vOld = vConnection.CreateCommand();
            // Back to the library as it was before the script, when this build has it.
            vOld.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Character') WHERE name = 'AgeChoice'";
            if (Convert.ToInt64(vOld.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) == 1)
            {
                vOld.CommandText = "ALTER TABLE \"Character\" DROP COLUMN \"AgeChoice\"; ALTER TABLE \"Character\" DROP COLUMN \"AgeChosenUtc\"; DELETE FROM \"SchemaVersions\" WHERE \"ScriptName\" LIKE '%CharacterAge%'";
                vOld.ExecuteNonQuery();
            }

            vOld.CommandText = """
                INSERT INTO "Character" ("CharacterId", "UserId", "Name", "Realism", "SafetyClass", "Seed", "DepictsMinor", "IsAdult", "CreatedUtc", "UpdatedUtc")
                VALUES ('11111111-1111-1111-1111-111111111111', 'user-a', 'Test Tara', 'Stylized', 'SyntheticDefault', 1, 0, 0, '2026-12-01 10:00:00', '2026-12-01 10:00:00'),
                       ('22222222-2222-2222-2222-222222222222', 'user-a', 'Test Chintu', 'Stylized', 'SyntheticDefault', 2, 1, 0, '2026-12-01 10:00:00', '2026-12-01 10:00:00');
                INSERT INTO "ConsentEvidence" ("EvidenceId", "UserId", "SubjectReference", "Modality", "EvidenceType", "EvidenceDetail", "ConsentGranted", "CreatedUtc")
                VALUES ('33333333-3333-3333-3333-333333333333', 'user-a', 'Test Tara', 'Voice', 'ticked', '', 1, '2026-12-02 10:00:00');
                """;
            vOld.ExecuteNonQuery();
        }

        await using var vEngine = await DesktopEngine.StartAsync(vFolder);

        Assert.Null(vEngine.Host.StartupProblem);
        Assert.Equal(1L, vEngine.Scalar("SELECT COUNT(*) FROM pragma_table_info('Character') WHERE name = 'AgeChoice'"));
        Assert.Equal("NotChosen", vEngine.Scalar("SELECT \"AgeChoice\" FROM \"Character\" WHERE \"Name\" = 'Test Tara'"));
        Assert.Equal("Under18", vEngine.Scalar("SELECT \"AgeChoice\" FROM \"Character\" WHERE \"Name\" = 'Test Chintu'"));
        Assert.Equal(2, (await vEngine.Host.Services.GetRequiredService<TrStudio.Models.Repositories.ICharacterRepository>().ListAsync("user-a")).Count);
        Assert.True(await vEngine.Host.Services.GetRequiredService<TrStudio.Models.Repositories.IConsentRepository>().HasGrantedConsentAsync("user-a", "Test Tara", TrStudio.Models.Enums.ConsentModality.Voice));
    }

    /// <summary>REQ-FN-090: a later start applies only the new script and keeps the rows.</summary>
    [Fact(DisplayName = "REQ-FN-090 LaterStartAppliesOnlyNewScriptsAndKeepsRows")]
    public async Task LaterStartAppliesOnlyNewScriptsAndKeepsRows()
    {
        var vFolder = DesktopEngine.NewFolder();
        var vPath = Path.Combine(vFolder, "TrStudio.db");
        var vFirst = SqliteDatabaseMigrator.MigrateDatabase(vPath);
        Assert.Equal(EmbeddedScriptCount(), vFirst.Count);

        using (var vConnection = new SqliteConnection($"Data Source={vPath}"))
        {
            vConnection.Open();
            using var vInsert = vConnection.CreateCommand();
            vInsert.CommandText = "INSERT INTO \"Project\" (\"ProjectId\", \"UserId\", \"Name\") VALUES ('11111111-1111-1111-1111-111111111111', 'user-a', 'Kept')";
            vInsert.ExecuteNonQuery();
        }

        var vSecond = SqliteDatabaseMigrator.MigrateDatabase(vPath, null,
            new[] { new SqlScript("9999_TestOnly.sql", "CREATE TABLE \"TestOnly\" (\"Id\" INTEGER);") });

        Assert.Equal(new[] { "9999_TestOnly.sql" }, vSecond);
        using var vCheck = new SqliteConnection($"Data Source={vPath}");
        vCheck.Open();
        using var vCount = vCheck.CreateCommand();
        vCount.CommandText = "SELECT COUNT(*) FROM \"Project\" WHERE \"Name\" = 'Kept'";
        Assert.Equal(1L, vCount.ExecuteScalar());
    }
}

/// <summary>Phase 3: REQ-UI-102 — a store that cannot be prepared is reported with its folder and reason.</summary>
public class LocalStoreStartupTests
{
    /// <summary>REQ-UI-102: an unusable data folder gives the folder and the reason; every route answers 503.</summary>
    [Fact(DisplayName = "REQ-UI-102 UnusableFolderReportsFolderAndReason")]
    public async Task UnusableFolderReportsFolderAndReason()
    {
        var vRoot = DesktopEngine.NewFolder();
        Directory.CreateDirectory(vRoot);
        var vBlocker = Path.Combine(vRoot, "not-a-folder");
        await File.WriteAllTextAsync(vBlocker, "a file where the data folder should be");
        var vDataFolder = Path.Combine(vBlocker, "TrStudio");

        await using var vEngine = await DesktopEngine.StartAsync(vDataFolder);

        Assert.NotNull(vEngine.Host.StartupProblem);
        Assert.Contains(vDataFolder, vEngine.Host.StartupProblem);
        using var vClient = vEngine.Client();
        var vResponse = await vClient.GetAsync("/api/v1/local-store");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, vResponse.StatusCode);
        var vBody = await vResponse.Content.ReadAsStringAsync();
        Assert.Contains("LOCAL_STORE_UNAVAILABLE", vBody);
        Assert.Contains("could not prepare its library", vBody);
    }
}
