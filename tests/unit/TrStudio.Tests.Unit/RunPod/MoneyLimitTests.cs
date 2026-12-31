using System.Text.Json.Nodes;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Models.Contracts;
using TrStudio.Tests.Unit.Venice;

namespace TrStudio.Tests.Unit.RunPod;

/// <summary>
/// Jarvis, 23 Dec 2026: a paid run pressed Install 6½ minutes late and passed its money stop by $0.05, because its waits read words the
/// screens do not use and a watcher had to press Stop. Now the app stops the rented computer itself at the settings file's money limit,
/// and the screens show three fixed lines (ready to install, all files in, money limit reached), each with its own data-testid.
/// </summary>
public class MoneyLimitTests
{
    private static MoneyLimitStop Limit(IRunPodPodApi aApi, string? aDollars, out RunPodComputerService aComputers, double aHoursAgo = 0)
    {
        var (vComputers, vPath) = RentedVideoEngineTests.Computers(aApi);
        using (var vConnection = new SqliteConnection($"Data Source={vPath}"))
        {
            // $1 an hour, started some hours ago: its cost so far is those hours in dollars.
            vConnection.Execute("""INSERT INTO "RunPodComputer" ("PodId", "CardId", "CardName", "PricePerHour", "PasswordEnc", "StartedUtc", "LastUsedUtc") VALUES ('pod1', 'c', 'C', 1, '', @aStart, @aNow)""",
                new { aStart = DateTime.UtcNow.AddHours(-aHoursAgo), aNow = DateTime.UtcNow });
        }

        aComputers = vComputers;
        var vSettings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [MoneyLimitStop.LimitKey] = aDollars }).Build();
        return new MoneyLimitStop(vComputers, vSettings);
    }

    private static IRunPodPodApi Api()
    {
        var vApi = Substitute.For<IRunPodPodApi>();
        vApi.TerminateAsync("pod1", Arg.Any<CancellationToken>()).Returns(true);
        return vApi;
    }

    private static RunPodComputerView Running(decimal aCost) => new() { PodId = "pod1", State = "Running", ComfyAnswers = true, PricePerHour = 2.69m, CostSoFar = aCost };

    [Fact(DisplayName = "REQ-UI-209 The app presses Stop itself when the rented computer's cost reaches the money limit, with the fixed line")]
    public async Task StopsAtTheLimit()
    {
        var vApi = Api();
        var vLimit = Limit(vApi, "3.00", out var vComputers, aHoursAgo: 3.1);
        var vComputer = (await vComputers.GetOverviewAsync()).Computer;
        Assert.True(vComputer!.CostSoFar >= 3.00m);

        Assert.True(await vLimit.CheckAsync(vComputer));

        await vApi.Received(1).TerminateAsync("pod1", Arg.Any<CancellationToken>());
        var vAfter = (await vComputers.GetOverviewAsync()).Computer!;
        Assert.Equal("Stopped", vAfter.State);
        Assert.Equal("Money limit reached ($3.00): the rented computer was stopped.", vAfter.Note);
        Assert.True(RentedLines.IsMoneyLimit(vAfter.Note));
    }

    [Fact(DisplayName = "REQ-UI-209 Below the money limit nothing is stopped")]
    public async Task NotBeforeTheLimit()
    {
        var vApi = Api();
        var vLimit = Limit(vApi, "0.85", out _);

        Assert.False(await vLimit.CheckAsync(Running(0.849m)));
        Assert.False(await vLimit.CheckAsync(null));
        Assert.False(await vLimit.CheckAsync(new RunPodComputerView { PodId = "pod1", State = "Stopped", CostSoFar = 5m }));

        await vApi.DidNotReceive().TerminateAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        Assert.True(vLimit.Reached(0.85m));
        Assert.False(vLimit.Reached(0.8499m));
    }

    [Fact(DisplayName = "REQ-UI-209 A money limit of 0 is off: the app never stops the computer for money")]
    public async Task ZeroIsOff()
    {
        var vApi = Api();
        var vLimit = Limit(vApi, "0", out _);

        Assert.Equal(0m, vLimit.Limit);
        Assert.False(await vLimit.CheckAsync(Running(1000m)));
        await vApi.DidNotReceive().TerminateAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact(DisplayName = "REQ-UI-209 The money limit stops each computer once, however often it is asked")]
    public async Task StopsOnce()
    {
        var vApi = Api();
        var vLimit = Limit(vApi, "1", out _);

        Assert.True(await vLimit.CheckAsync(Running(1.2m)));
        Assert.False(await vLimit.CheckAsync(Running(1.3m)));

        await vApi.Received(1).TerminateAsync("pod1", Arg.Any<CancellationToken>());
    }

    [Fact(DisplayName = "REQ-UI-209 The money limit is $3.00 unless the settings file's one line sets it")]
    public void LimitFromSettings()
    {
        var vApi = Api();
        Assert.Equal(3.00m, Limit(vApi, null, out _).Limit);
        Assert.Equal(3.00m, Limit(vApi, "", out _).Limit);
        Assert.Equal(0.85m, Limit(vApi, "0.85", out _).Limit);
        Assert.Equal(0m, Limit(vApi, "none", out _).Limit);
        var vTemplate = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.Root, "src", "TrStudio", "appsettings.template.json")))!;
        Assert.Equal("3.00", (string?)vTemplate["RunPod"]!["MoneyLimitDollars"]);
    }

    [Fact(DisplayName = "REQ-UI-209 The three fixed lines have fixed words")]
    public void FixedWords()
    {
        Assert.Equal("Ready to install: the rented computer's ComfyUI answers.", RentedLines.ReadyToInstall);
        Assert.Equal("All files are in: 11 of 11.", RentedLines.AllFilesIn(11));
        Assert.Equal("Money limit reached ($0.85): the rented computer was stopped.", RentedLines.MoneyLimit(0.85m));
        Assert.False(RentedLines.IsMoneyLimit("Stopped from RunPod & Ops."));
        Assert.False(RentedLines.IsMoneyLimit(null));
    }

    [Fact(DisplayName = "REQ-UI-209 Ready to install shows only while the computer runs, its ComfyUI answers, nothing comes, and files are missing")]
    public void ReadyToInstallOnlyWhenTrue()
    {
        var vRunning = Running(0.1m);
        Assert.True(RentedLines.ShowsReadyToInstall(vRunning, 0, 11, false));
        Assert.True(RentedLines.ShowsReadyToInstall(vRunning, 4, 11, false));
        Assert.False(RentedLines.ShowsReadyToInstall(vRunning, 11, 11, false));
        Assert.False(RentedLines.ShowsReadyToInstall(vRunning, 0, 11, true));
        Assert.False(RentedLines.ShowsReadyToInstall(new RunPodComputerView { State = "Starting" }, 0, 11, false));
        Assert.False(RentedLines.ShowsReadyToInstall(new RunPodComputerView { State = "Running", ComfyAnswers = false }, 0, 11, false));
        Assert.False(RentedLines.ShowsReadyToInstall(new RunPodComputerView { State = "Stopped" }, 0, 11, false));
        Assert.False(RentedLines.ShowsReadyToInstall(null, 0, 11, false));
    }

    [Fact(DisplayName = "REQ-UI-209 All files in shows only when every file of the install is completed")]
    public void AllFilesInOnlyWhenTrue()
    {
        Assert.True(RentedLines.ShowsAllFilesIn(11, 11));
        Assert.False(RentedLines.ShowsAllFilesIn(11, 10));
        Assert.False(RentedLines.ShowsAllFilesIn(0, 0));
    }

    [Fact(DisplayName = "REQ-UI-209 The video model files on the computer are counted from its ComfyUI's list")]
    public void CountsFilesOnTheComputer()
    {
        Assert.Equal(11, RentedVideoModels.CountOn(RentedVideoEngineTests.View(RentedVideoModels.Files)));
        Assert.Equal(10, RentedVideoModels.CountOn(RentedVideoEngineTests.View(RentedVideoModels.Files.Skip(1))));
        Assert.Equal(0, RentedVideoModels.CountOn(RentedVideoEngineTests.View([])));
    }
}
