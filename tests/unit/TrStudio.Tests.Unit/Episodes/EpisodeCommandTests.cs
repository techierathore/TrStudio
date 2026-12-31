using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Models.Repositories;

namespace TrStudio.Tests.Unit.Episodes;

/// <summary>REQ-UI-190 (the episode made without the screen) and REQ-FN-164 (its files and its clean-up), BRD-310 and BRD-298.</summary>
public sealed class EpisodeCommandTests : IDisposable
{
    private const string UserId = "user-a";

    private readonly string objFolder = Path.Combine(Path.GetTempPath(), "trstudio-command-tests", Guid.NewGuid().ToString("N"));

    public EpisodeCommandTests() => Directory.CreateDirectory(objFolder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(objFolder, true);
        }
        catch (IOException)
        {
            // Left for the system's clean-up.
        }
    }

    private EpisodeCommandOptions Options(string? aFolder = null) => new()
    {
        Folder = aFolder ?? objFolder,
        Model = "local",
        Talking = "comfy",
        PictureModel = "local-pic-a",
        Orientation = "horizontal",
        Voice = "local"
    };

    private static string Script(string aTitle) => LocalEpisodeRunTests.Kit.Script().Replace("The Tea Stall", aTitle, StringComparison.Ordinal).Replace("\"seriesId\":77", $"\"seriesId\":{7000 + aTitle.Length}", StringComparison.Ordinal);

    private void Write(string aName, string aText) => File.WriteAllText(Path.Combine(objFolder, aName), aText);

    private static EpisodeCommand CommandOf(LocalEpisodeRunTests.Kit aKit)
    {
        var vServices = aKit.Engine.Host.Services;
        return new EpisodeCommand(
            vServices.GetRequiredService<EpisodeService>(),
            vServices.GetRequiredService<EpisodeRunner>(),
            vServices.GetRequiredService<IEpisodeRepository>(),
            new EpisodeWorkFiles(vServices.GetRequiredService<IEpisodeRepository>(), vServices.GetRequiredService<IAssetRepository>()));
    }

    /// <summary>REQ-UI-190: the argument and its choices are read from the launch arguments.</summary>
    [Fact(DisplayName = "REQ-UI-190 TheLaunchArgumentNamesTheFolderAndTheChoices")]
    public void TheLaunchArgumentNamesTheFolderAndTheChoices()
    {
        Assert.False(EpisodeCommandOptions.IsRequested(new[] { "TrStudio" }));
        Assert.True(EpisodeCommandOptions.IsRequested(new[] { "TrStudio", "--make-episode", "/scripts" }));
        Assert.Null(EpisodeCommandOptions.Parse(new[] { "TrStudio", "--make-episode" }));
        Assert.Null(EpisodeCommandOptions.Parse(new[] { "TrStudio", "--make-episode", "--captions" }));

        var vOptions = EpisodeCommandOptions.Parse(new[] { "TrStudio", "--make-episode", "/scripts", "--size", "480x864", "--voice", "none", "--captions" })!;
        Assert.Equal("/scripts", vOptions.Folder);
        Assert.Equal("local", vOptions.Model);
        Assert.Equal("h3", vOptions.Talking);
        Assert.Equal("480x864", vOptions.Size);
        Assert.Equal("none", vOptions.Voice);
        Assert.True(vOptions.Captions);
    }

    /// <summary>REQ-UI-190: the scripts are taken in name order; other files and hidden files are not scripts.</summary>
    [Fact(DisplayName = "REQ-UI-190 ScriptsAreTakenInNameOrder")]
    public void ScriptsAreTakenInNameOrder()
    {
        foreach (var vName in new[] { "b-two.json", "A-one.json", "c-three.txt", "notes.md", ".hidden.json", "d.pdf" })
        {
            Write(vName, "x");
        }

        Assert.Equal(new[] { "A-one.json", "b-two.json", "c-three.txt" }, EpisodeCommand.ScriptsIn(objFolder).Select(Path.GetFileName));
        Assert.Empty(EpisodeCommand.ScriptsIn(Path.Combine(objFolder, "missing")));
    }

    /// <summary>REQ-UI-190, REQ-FN-164: each night makes the next script not yet made; its MP4 and text file are in the output folder; the line is one line and the exit code says what happened.</summary>
    [Fact(DisplayName = "REQ-UI-190 EachRunMakesTheNextScriptNotYetMade")]
    public async Task EachRunMakesTheNextScriptNotYetMade()
    {
        Write("02-second.json", Script("Beta"));
        Write("01-first.json", Script("Alpha"));
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync();
        var vCommand = CommandOf(vKit);
        var vService = vKit.Engine.Host.Services.GetRequiredService<EpisodeService>();

        var vFirst = await vCommand.RunAsync(Options(), UserId);
        Assert.True(vFirst.ExitCode == EpisodeCommandExit.Made, vFirst.Line);
        Assert.DoesNotContain('\n', vFirst.Line);
        Assert.Contains("made 01-first.json", vFirst.Line);
        Assert.Contains("exit=0", vFirst.Line);
        var vOut = vService.OutputFolder;
        Assert.Single(Directory.GetFiles(vOut, "Alpha - Part 1*.mp4"));
        Assert.Single(Directory.GetFiles(vOut, "Alpha - Part 1*.txt"));
        Assert.Empty(Directory.GetFiles(vOut, "Beta - Part 1*.mp4"));

        var vSecond = await vCommand.RunAsync(Options(), UserId);
        Assert.True(vSecond.ExitCode == EpisodeCommandExit.Made, vSecond.Line);
        Assert.Contains("made 02-second.json", vSecond.Line);
        Assert.Single(Directory.GetFiles(vOut, "Beta - Part 1*.mp4"));

        var vThird = await vCommand.RunAsync(Options(), UserId);
        Assert.Equal(EpisodeCommandExit.NothingToMake, vThird.ExitCode);
        Assert.Contains("already made", vThird.Line);

        // Its runs show on Episodes like any other.
        var vRuns = await vService.ListAsync(UserId);
        Assert.Equal(new[] { "Alpha", "Beta" }, vRuns.Select(aRun => aRun.Title).OrderBy(aTitle => aTitle));
        Assert.All(vRuns, aRun => Assert.Equal(EpisodeStates.Succeeded, aRun.State));
    }

    /// <summary>REQ-UI-190: a script that cannot be read is named and passed over; with nothing else to make the command says it could not start.</summary>
    [Fact(DisplayName = "REQ-UI-190 AScriptThatCannotBeReadIsPassedOver")]
    public async Task AScriptThatCannotBeReadIsPassedOver()
    {
        Write("01-broken.json", "this is not a script");
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync();
        var vCommand = CommandOf(vKit);

        var vAlone = await vCommand.RunAsync(Options(), UserId);
        Assert.Equal(EpisodeCommandExit.CouldNotStart, vAlone.ExitCode);
        Assert.Contains("01-broken.json", vAlone.Line);

        Write("02-good.json", Script("Gamma"));
        var vNext = await vCommand.RunAsync(Options(), UserId);
        Assert.True(vNext.ExitCode == EpisodeCommandExit.Made, vNext.Line);
        Assert.Contains("made 02-good.json", vNext.Line);

        Assert.Equal(EpisodeCommandExit.CouldNotStart, (await vCommand.RunAsync(Options(Path.Combine(objFolder, "missing")), UserId)).ExitCode);
    }

    /// <summary>REQ-UI-190: it refuses to start while another episode is being made, and nothing is started.</summary>
    [Fact(DisplayName = "REQ-UI-190 RefusesWhileAnotherEpisodeIsBeingMade")]
    public async Task RefusesWhileAnotherEpisodeIsBeingMade()
    {
        Write("01-first.json", Script("Alpha"));
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync();
        var vService = vKit.Engine.Host.Services.GetRequiredService<EpisodeService>();
        vKit.Orchestrator.HoldClip = 1;
        await vKit.MakeAsync(vKit.Body());
        await vKit.Orchestrator.Polled.Task.WaitAsync(TimeSpan.FromSeconds(20));
        var vSentBefore = vKit.Orchestrator.Sent.Count;

        var vResult = await CommandOf(vKit).RunAsync(Options(), UserId);

        Assert.Equal(EpisodeCommandExit.Refused, vResult.ExitCode);
        Assert.Contains("another episode is being made", vResult.Line);
        Assert.Equal(vSentBefore, vKit.Orchestrator.Sent.Count);
        vService.Stop(UserId);
        await vKit.WaitAsync();
    }

    /// <summary>REQ-UI-190: two commands never run together, and an open app that is making an episode is not disturbed.</summary>
    [Fact(DisplayName = "REQ-UI-190 TheGuardRefusesASecondCommandAndAnOpenAppThatIsMaking")]
    public async Task TheGuardRefusesASecondCommandAndAnOpenAppThatIsMaking()
    {
        using (var vFirst = EpisodeCommandGuard.TryLock(objFolder))
        {
            Assert.NotNull(vFirst);
            Assert.Null(EpisodeCommandGuard.TryLock(objFolder));
        }

        using (EpisodeCommandGuard.TryLock(objFolder))
        {
        }

        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync();
        var vDatabase = vKit.Engine.Host.DatabasePath;
        Assert.False(EpisodeCommandGuard.HasUnfinishedRun(vDatabase));
        Assert.False(EpisodeCommandGuard.HasUnfinishedRun(Path.Combine(objFolder, "none.db")));
        await vKit.Engine.Host.Services.GetRequiredService<IEpisodeRepository>().InsertAsync(new EpisodeRun
        {
            EpisodeRunId = Guid.NewGuid(), UserId = UserId, RunKey = "k", SeriesKey = "s", Title = "T", PartNumber = 1, State = EpisodeStates.Running, CreatedUtc = DateTime.UtcNow
        });

        Assert.True(EpisodeCommandGuard.HasUnfinishedRun(vDatabase));
        Assert.Contains("Another episode is being made", EpisodeCommandGuard.Refusal(vDatabase, () => true));
        Assert.Null(EpisodeCommandGuard.Refusal(vDatabase, () => false));
    }

    /// <summary>REQ-UI-190: a stopped run carries on the next time; finished clips are not sent again.</summary>
    [Fact(DisplayName = "REQ-UI-190 AStoppedRunCarriesOnAndKeepsFinishedClips")]
    public async Task AStoppedRunCarriesOnAndKeepsFinishedClips()
    {
        Write("01-first.json", Script("Alpha"));
        Write("02-second.json", Script("Beta"));
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync();
        var vCommand = CommandOf(vKit);
        vKit.Orchestrator.HoldClip = 2;
        using var vStop = new CancellationTokenSource();

        var vFirstNight = vCommand.RunAsync(Options(), UserId, vStop.Token);
        await vKit.Orchestrator.Polled.Task.WaitAsync(TimeSpan.FromSeconds(20));
        vStop.Cancel();
        var vStopped = await vFirstNight;
        Assert.Equal(EpisodeCommandExit.Failed, vStopped.ExitCode);
        Assert.Contains("stopped", vStopped.Line);

        vKit.Orchestrator.Release();
        var vSecondNight = await vCommand.RunAsync(Options(), UserId);

        Assert.True(vSecondNight.ExitCode == EpisodeCommandExit.Made, vSecondNight.Line);
        Assert.Contains("made 01-first.json", vSecondNight.Line);
        await using var vFresh = await LocalEpisodeRunTests.Kit.StartAsync();
        Assert.True((await CommandOf(vFresh).RunAsync(Options(), UserId)).ExitCode == EpisodeCommandExit.Made);
        var vUninterrupted = vFresh.Orchestrator.Sent.Count(aSent => aSent.ModelId == "local-video");
        Assert.True(vUninterrupted > 0);
        Assert.Equal(vUninterrupted, vKit.Orchestrator.Sent.Count(aSent => aSent.ModelId == "local-video"));
        Assert.Single(await vKit.Engine.Host.Services.GetRequiredService<EpisodeService>().ListAsync(UserId));
    }

    /// <summary>REQ-FN-164: after success the voice pieces are removed and the final cut's clips and the characters' pictures stay, so Make this shot again still works.</summary>
    [Fact(DisplayName = "REQ-FN-164 WorkingFilesAreRemovedAndTheFinalCutsClipsStay")]
    public async Task WorkingFilesAreRemovedAndTheFinalCutsClipsStay()
    {
        Write("01-first.json", Script("Alpha"));
        await using var vKit = await LocalEpisodeRunTests.Kit.StartAsync();
        var vServices = vKit.Engine.Host.Services;
        var vAssets = vServices.GetRequiredService<IAssetRepository>();

        var vResult = await CommandOf(vKit).RunAsync(Options(), UserId);
        Assert.True(vResult.ExitCode == EpisodeCommandExit.Made, vResult.Line);

        var vRun = (await vServices.GetRequiredService<EpisodeService>().ListAsync(UserId)).Single();
        var vCalls = await vServices.GetRequiredService<IEpisodeRepository>().ListCallsAsync(vRun.EpisodeRunId, UserId);
        var vClips = vCalls.Where(aCall => aCall.StepKey?.StartsWith("clip:", StringComparison.Ordinal) == true && aCall.AssetId is not null).ToList();
        var vPictures = vCalls.Where(aCall => aCall.StepKey?.StartsWith("char:", StringComparison.Ordinal) == true && aCall.AssetId is not null).ToList();
        Assert.NotEmpty(vClips);
        Assert.NotEmpty(vPictures);

        // Working files a MiniMax H3 run leaves (a voice piece and the file made from it, a replaced try) are removed by the clean-up.
        var vRepository = vServices.GetRequiredService<IEpisodeRepository>();
        var vWorkFolder = Path.Combine(objFolder, "work");
        Directory.CreateDirectory(vWorkFolder);
        var vGone = new List<string>();
        foreach (var (vKey, vKind, vName) in new[] { ("voice:1:1", "audio", "piece.wav"), ("old|clip:1:1", "video", "try.mp4") })
        {
            var vPath = Path.Combine(vWorkFolder, vName);
            File.WriteAllText(vPath, "x");
            vGone.Add(vPath);
            if (vName.EndsWith(".wav", StringComparison.Ordinal))
            {
                File.WriteAllText(Path.ChangeExtension(vPath, ".h3.wav"), "x");
                vGone.Add(Path.ChangeExtension(vPath, ".h3.wav"));
            }

            var vAssetId = Guid.NewGuid();
            await vAssets.InsertAsync(new TrStudio.Models.Entities.GeneratedAsset { AssetId = vAssetId, JobId = Guid.Empty, UserId = UserId, Kind = vKind, StoragePath = vPath, ModelId = "x", ParamsJson = "{}", CreatedUtc = DateTime.UtcNow });
            await vRepository.AddCallAsync(new EpisodeCall { EpisodeRunId = vRun.EpisodeRunId, UserId = UserId, JobId = Guid.Empty, Kind = vKind == "audio" ? "voice" : "video", StepKey = vKey, Label = vKey, AssetId = vAssetId, CreatedUtc = DateTime.UtcNow });
        }

        Assert.Equal(2, await new EpisodeWorkFiles(vRepository, vAssets).RemoveAsync(vRun));
        Assert.All(vGone, aPath => Assert.False(File.Exists(aPath), aPath));
        Assert.Equal(0L, vKit.Engine.Scalar("SELECT COUNT(*) FROM \"GeneratedAsset\" WHERE \"Kind\" = 'audio'"));

        foreach (var vKept in vClips.Concat(vPictures))
        {
            var vAsset = await vAssets.GetAsync(vKept.AssetId!.Value, UserId);
            Assert.NotNull(vAsset);
            Assert.True(File.Exists(vAsset!.StoragePath));
        }

        Assert.True(File.Exists(vRun.OutputPath));
        Assert.True(File.Exists(Path.ChangeExtension(vRun.OutputPath!, ".txt")));
        Assert.NotNull(await vAssets.GetAsync(vRun.ResultAssetId!.Value, UserId));

        // Make this shot again still works: only that shot's clip is made again; its voice line is made again where it is missing.
        var vSentBefore = vKit.Orchestrator.Sent.Count(aSent => aSent.ModelId == "local-video");
        await vServices.GetRequiredService<EpisodeService>().RemakeShotAsync(vRun.EpisodeRunId, 1, "Show her face more.", UserId);
        await vServices.GetRequiredService<EpisodeRunner>().IdleAsync();
        var vAfter = (await vServices.GetRequiredService<EpisodeService>().ListAsync(UserId)).Single();
        Assert.Equal(EpisodeStates.Succeeded, vAfter.State);
        Assert.Equal(vSentBefore + 1, vKit.Orchestrator.Sent.Count(aSent => aSent.ModelId == "local-video"));
    }

    /// <summary>REQ-FN-164: which calls are working files: replaced and earlier tries, voice pieces and shot pictures; the last clip of each step, the characters' pictures and a paid call are kept.</summary>
    [Fact(DisplayName = "REQ-FN-164 WorkingCallsAreTriesVoicePiecesAndShotPictures")]
    public void WorkingCallsAreTriesVoicePiecesAndShotPictures()
    {
        var vIds = Enumerable.Range(0, 9).Select(_ => Guid.NewGuid()).ToArray();
        EpisodeCall Call(int aIndex, string? aKey, Guid? aAsset, string aKind = "video") => new() { CallIndex = aIndex, StepKey = aKey, AssetId = aAsset, Kind = aKind };
        var vCalls = new[]
        {
            Call(1, "char:Meera", vIds[0], "picture"),
            Call(2, "voice:1:1", vIds[1], "voice"),
            Call(3, "shotpic:1", vIds[2], "picture"),
            Call(4, "clip:1:1", vIds[3]),
            Call(5, "clip:1:1", vIds[4]),
            Call(6, "old|clip:2:1", vIds[5]),
            Call(7, "clip:2:1", vIds[6]),
            Call(8, null, vIds[7]),
            Call(9, "voice:2:1", null, "voice")
        };

        var vWorking = EpisodeWorkFiles.WorkingCalls(vCalls).Select(aCall => aCall.CallIndex).ToList();

        Assert.Equal(new[] { 2, 3, 4, 6 }, vWorking);
    }
}
