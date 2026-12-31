using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Install;
using TrStudio.Engine.Infrastructure.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Tests.Unit.Venice;
using TrStudioDb;

namespace TrStudio.Tests.Unit.RunPod;

/// <summary>
/// Jarvis, 24 Dec 2026, the fourth paid try: a new rented computer showed the 23 Dec computer's "All files are in: 11 of 11" (REQ-UI-209),
/// Install queued all 11 files (117 GB) for one H3 shot (REQ-UI-208), and the plan counted 900 MB/s when 120 MB/s came.
/// </summary>
public class InstallFaultsTests
{
    private sealed class FixedKey : TrStudio.Engine.Infrastructure.Security.IKeyProtector
    {
        public string Description => "test";

        public byte[] GetOrCreateDataKey() => Enumerable.Range(1, 32).Select(aN => (byte)aN).ToArray();
    }

    [Fact(DisplayName = "REQ-UI-209 A new rented computer starts with none of the last computer's file rows; the same computer keeps its own")]
    public async Task NewComputerHasNoOldRows()
    {
        var vPath = Path.Combine(TestTemp.Root, "trstudio-unit-" + Guid.NewGuid().ToString("N"), "TrStudio.db");
        SqliteDatabaseMigrator.MigrateDatabase(vPath);
        var vFactory = new DbConnectionFactory(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [LocalStoreOptions.DatabasePathKey] = vPath }).Build());
        var vStore = new ComfyServerStore(vFactory, new FixedKey(), new AppSettingStore(vFactory));
        await new ModelSourceRepository(vFactory, Substitute.For<TrStudio.Engine.Domain.Setup.ISetupSecretProtector>())
            .UpsertAsync(new ModelSource { SourceId = Guid.Empty, Name = "video", Kind = ModelSourceKind.CustomUrl, BaseUrl = "https://huggingface.co", IsEnabled = false });
        var vRows = new ModelInstallRepository(vFactory);

        // The 23 Dec computer: every file in.
        var vServerId = await vStore.SaveRunPodAsync("RunPod · Card", "https://old-8188.test", "pw", "pod-23dec");
        foreach (var vFile in RentedVideoModels.Files)
        {
            await vRows.InsertAsync(new ModelInstallItem { InstallId = Guid.NewGuid(), ModelName = vFile.FileName, SourceId = Guid.Empty, DownloadUrl = vFile.DownloadUrl,
                Folder = vFile.Folder, FileName = vFile.FileName, ServerId = vServerId, State = "completed", Destination = "d" });
        }

        // The same computer read again keeps its rows.
        Assert.Equal(vServerId, await vStore.SaveRunPodAsync("RunPod · Card", "https://old-8188.test", "pw", "pod-23dec"));
        Assert.Equal(11, (await vRows.ListAsync()).Count(aRow => aRow.ServerId == vServerId));

        // A new computer reuses the saved entry, and the old rows are gone: nothing can say the files are in.
        Assert.Equal(vServerId, await vStore.SaveRunPodAsync("RunPod · Card", "https://new-8188.test", "pw", "pod-24dec"));
        var vLeft = (await vRows.ListAsync()).Where(aRow => aRow.ServerId == vServerId).ToList();
        Assert.Empty(vLeft);
        Assert.False(RentedLines.ShowsAllFilesIn(vLeft.Count, vLeft.Count(aRow => aRow.State == "completed")));
        var vServer = (await vStore.ListAsync()).Single(aOne => aOne.ServerId == vServerId);
        Assert.Equal(0, RentedVideoModels.CountOn(vServer));
        Assert.True(RentedLines.ShowsReadyToInstall(new RunPodComputerView { State = "Running", ComfyAnswers = true }, 0, RentedVideoModels.For("h3").Count, false));
    }

    [Fact(DisplayName = "REQ-UI-208 One H3 shot needs the 4 H3 files, 61.7 GB, biggest first; the Wan files come only for a Wan shot")]
    public void OnlyTheChosenModelsFiles()
    {
        var vH3 = RentedVideoModels.For("h3");
        Assert.Equal(["minimax_h3_fl2va_pruned_bf16.safetensors", "qwen3vl_32b_minimax_h3_nvfp4_awq.safetensors", "minimax_h3_video_vae_fp16.safetensors", "minimax_h3_audio_vae_fp32.safetensors"],
            vH3.Select(aFile => aFile.FileName));
        Assert.Equal(61.7, RentedVideoModels.GbOf(vH3));
        Assert.Equal(vH3, RentedVideoModels.For(null));
        var vWan = RentedVideoModels.For("wan");
        Assert.Equal(7, vWan.Count);
        Assert.DoesNotContain(vWan, aFile => aFile.FileName.StartsWith("minimax_h3", StringComparison.Ordinal));
        Assert.Contains(RentedVideoModels.Picture, vWan);
        Assert.Equal(vWan.OrderByDescending(aFile => aFile.Gb), vWan);
        Assert.Equal(RentedVideoModels.Files.Count, vH3.Count + vWan.Count);
    }

    [Fact(DisplayName = "REQ-UI-209 Before Start: 61.7 GB at 120 MB/s is 8.6 minutes of files, 17.5 minutes and $0.79 in all at $2.69 an hour")]
    public void PlanCountsTheSlowestSpeed()
    {
        Assert.Equal(8.57, Math.Round(RentedPlan.DownloadMinutes(61.7, 120), 2));
        var vMinutes = RentedPlan.Minutes(61.7, 120);
        Assert.Equal(17.5, vMinutes);
        Assert.Equal(0.79m, RentedPlan.Cost(vMinutes, 2.69m));
        Assert.Equal("One shot, counted with the slowest download seen (120 MB/s): Start 2.0 min + Install 0.2 min + 61.7 GB of files 8.6 min + the shot up to 6.5 min + Stop 0.2 min = about 17.5 minutes, about $0.79 at $2.69 an hour.",
            RentedPlan.Line(61.7, 120, 2.69m));
        // At 900 MB/s (the fourth try's hope) the same try would look far cheaper; the plan never counts that.
        Assert.True(RentedPlan.Minutes(61.7, 900) < 11);
    }

    [Fact(DisplayName = "REQ-UI-209 A money limit smaller than the expected cost is said plainly before Start; a limit of 0 is off")]
    public void OverTheLimitBeforeStart()
    {
        Assert.True(RentedPlan.OverLimit(0.55m, 0.79m));
        Assert.False(RentedPlan.OverLimit(0.79m, 0.79m));
        Assert.False(RentedPlan.OverLimit(0.90m, 0.79m));
        Assert.False(RentedPlan.OverLimit(0m, 0.79m));
        Assert.Equal("The money limit ($0.55) is smaller than this try's cost ($0.79): the computer would be stopped before the clip is made. Start stays off until RunPod:MoneyLimitDollars in the settings file is at least $0.79.",
            RentedPlan.OverLimitLine(0.55m, 0.79m));
    }

    [Fact(DisplayName = "REQ-UI-209 The slowest download speed is 120 MB/s unless the settings file's RunPod line sets it, and a slower one seen lowers it")]
    public void SlowestSpeedFromSettings()
    {
        static DownloadSpeedFloor Floor(string? aText) => new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [DownloadSpeedFloor.Key] = aText }).Build());

        Assert.Equal(120, Floor(null).Mbps);
        Assert.Equal(120, Floor("fast").Mbps);
        Assert.Equal(80, Floor("80").Mbps);
        var vFloor = Floor("120");
        vFloor.Seen(900);
        vFloor.Seen(0);
        Assert.Equal(120, vFloor.Mbps);
        vFloor.Seen(95.5);
        Assert.Equal(95.5, vFloor.Mbps);
        var vTemplate = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "TrStudio", "appsettings.template.json")))!;
        Assert.Equal("120", (string?)vTemplate["RunPod"]!["SlowestDownloadMBps"]);
    }
}
