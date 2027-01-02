using System.Runtime.CompilerServices;
using Dapper;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using TrStudio.Engine.Domain.Compare;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.StudioContracts;
using TrStudioDb;

namespace TrStudio.Tests.Unit.Compare;

/// <summary>REQ-UI-217 (BRD-383): two exact versions on this Mac, the same frozen inputs, one at a time, measured, kept per user.</summary>
public class LocalComparisonTests
{
    private const string Owner = "user-a";
    private const string Stranger = "user-b";

    /// <summary>The tables as they are proposed for the app's migrations; the file stands beside this one until integration takes it.</summary>
    internal static string ProposedTables() => File.ReadAllText(Path.Combine(Venice.RepoPaths.Root, "src", "TrStudioDb", "SqliteScripts", "1930_LocalComparison.sql"));

    /// <summary>A library as it was before these tables: they are made by the app's own scripts, so a test takes them away.</summary>
    internal const string WithoutTables = "DROP TABLE \"LocalComparisonRun\"; DROP TABLE \"LocalComparison\";";

    /// <summary>A disposable library with fixture versions; a new service over it is what a restarted app sees.</summary>
    private sealed class Rig
    {
        public Rig(params StudioModelVersion[] aVersions)
        {
            Folder = Path.Combine(TestTemp.Root, "trstudio-compare-" + Guid.NewGuid().ToString("N"));
            var vPath = Path.Combine(Folder, "TrStudio.db");
            SqliteDatabaseMigrator.MigrateDatabase(vPath);
            Factory = new DbConnectionFactory(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [LocalStoreOptions.DatabasePathKey] = vPath }).Build());
            Library = new StandInModelLibrary(aVersions);
            Generation = new FixtureGeneration(Library, Queue);
            Assets.GetAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(aCall => Rows.FirstOrDefault(aRow => aRow.AssetId == aCall.Arg<Guid>() && aRow.UserId == aCall.Arg<string>()));
            Log.ListByJobsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(aCall => Logged.Where(aEntry => aCall.Arg<IReadOnlyCollection<Guid>>().Contains(aEntry.JobId)).ToList());
            Generation.Make = (aRequest, aUser, _) => Task.FromResult<StudioResultAsset?>(Result(aRequest, aUser));
        }

        public string Folder { get; }

        public DbConnectionFactory Factory { get; }

        public StandInModelLibrary Library { get; }

        public StandInHeavyModelQueue Queue { get; } = new();

        public FixtureGeneration Generation { get; }

        public IAssetRepository Assets { get; } = Substitute.For<IAssetRepository>();

        public IGenerationLogRepository Log { get; } = Substitute.For<IGenerationLogRepository>();

        public List<GeneratedAsset> Rows { get; } = [];

        public List<GenerationLogEntry> Logged { get; } = [];

        public ComparisonStore Store => new(Factory);

        public async Task<Rig> WithTablesAsync()
        {
            using var vConnection = await Factory.CreateOpenConnectionAsync();
            await vConnection.ExecuteAsync(ProposedTables());
            return this;
        }

        public LocalComparisonService Service() => new(Store, Assets, Log, Library, Generation, Queue);

        /// <summary>Puts a file in the library, as an earlier run would have.</summary>
        public GeneratedAsset Keep(string aUser, string aText, string aKind = "image", string aParams = "{}", long? aSeed = null)
        {
            var vAsset = new GeneratedAsset { AssetId = Guid.NewGuid(), JobId = Guid.NewGuid(), UserId = aUser, Kind = aKind, Width = 64, Height = 48, ModelId = "older-model", ParamsJson = aParams, SeedUsed = aSeed, CreatedUtc = DateTime.UtcNow };
            vAsset.StoragePath = Path.Combine(Folder, vAsset.AssetId + ".bin");
            File.WriteAllText(vAsset.StoragePath, aText);
            Rows.Add(vAsset);
            return vAsset;
        }

        private StudioResultAsset Result(StudioGenerationRequest aRequest, string aUser)
        {
            var vAsset = Keep(aUser, aRequest.ModelVersionId + Guid.NewGuid(), aRequest.Task == GenerationTaskType.TextToVideo ? "video" : "image");
            return new StudioResultAsset { AssetId = vAsset.AssetId, Kind = vAsset.Kind, Width = 64, Height = 48 };
        }
    }

    private static readonly StudioModelVersion First = FixtureVersions.Picture("fixture-one", "Fixture One");
    private static readonly StudioModelVersion Second = FixtureVersions.Picture("fixture-two", "Fixture Two");

    private static Task<Rig> BuildAsync(params StudioModelVersion[] aVersions) => new Rig(aVersions.Length == 0 ? [First, Second] : aVersions).WithTablesAsync();

    private static LocalComparisonRequest Ask(int aRepeats = 1, StudioModelVersion? aA = null, StudioModelVersion? aB = null) => new()
    {
        Task = GenerationTaskType.TextToImage, Prompt = "a red apple", VersionA = (aA ?? First).VersionId, VersionB = (aB ?? Second).VersionId, Repeats = aRepeats,
        Settings = new StudioGenerationSettings { Width = 512, Height = 384, Steps = 8 },
    };

    private static async Task<LocalComparisonView> StartAsync(LocalComparisonService aService, LocalComparisonRequest aRequest, string aUser = Owner)
    {
        var vPlan = await aService.CheckAsync(aRequest, aUser);
        return await aService.StartAsync(vPlan.Frozen, aUser);
    }

    private static async Task<LocalComparisonView> UntilAsync(LocalComparisonService aService, Guid aId, Func<LocalComparisonView, bool> aReady, string aUser = Owner)
    {
        for (var vTry = 0; vTry < 400; vTry++)
        {
            var vView = await aService.GetAsync(aId, aUser);
            if (aReady(vView))
            {
                return vView;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("The comparison did not get there.");
    }

    private static async Task<LocalComparisonView> RunAsync(LocalComparisonService aService, LocalComparisonRequest aRequest, string aUser = Owner)
        => await UntilAsync(aService, (await StartAsync(aService, aRequest, aUser)).ComparisonId, aView => !aView.Running, aUser);

    private static LocalSideView Side(LocalComparisonView aView, string aSide) => aView.Sides.Single(aItem => aItem.Side == aSide);

    [Fact(DisplayName = "REQ-UI-217 both versions get the same words, picture bytes, seed and settings")]
    public async Task BothSidesGetTheSameInputs()
    {
        var vRig = await BuildAsync();
        var vPicture = vRig.Keep(Owner, "picture bytes");
        var vAsk = Ask() with { Task = GenerationTaskType.ImageToImage, References = [new StudioAssetReference { AssetId = vPicture.AssetId, Role = StudioReferenceRole.SourcePicture }] };

        await RunAsync(vRig.Service(), vAsk);

        Assert.Equal([First.VersionId, Second.VersionId], vRig.Generation.Started.Select(aRequest => aRequest.ModelVersionId));
        var vOne = vRig.Generation.Started[0];
        var vTwo = vRig.Generation.Started[1];
        Assert.NotNull(vOne.Seed);
        Assert.Equal(vOne.Seed, vTwo.Seed);
        Assert.Equal(vOne.Prompt, vTwo.Prompt);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("picture bytes"u8)), vOne.References.Single().Sha256);
        Assert.Equal(vOne.References.Single(), vTwo.References.Single());
        Assert.Equal((512, 384, 8), (vTwo.Settings.Width, vTwo.Settings.Height, vTwo.Settings.Steps));
        Assert.Equal(vOne.Settings.Width, vTwo.Settings.Width);
    }

    [Fact(DisplayName = "REQ-UI-217 a setting one version would change is shown before anything runs")]
    public async Task DifferentSettingsShowFirst()
    {
        var vRig = await BuildAsync();
        vRig.Generation.Uses = aRequest => aRequest.ModelVersionId == Second.VersionId
            ? (aRequest.Settings with { Width = 768 }, [new StudioSettingDifference("Width", "512", "768", "Fixture Two only makes 768 wide.")]) : null;

        var vPlan = await vRig.Service().CheckAsync(Ask(), Owner);

        var vWidth = vPlan.Settings.Single(aRow => aRow.Key == "Width");
        Assert.Equal(("512", "512", "768", true), (vWidth.Asked, vWidth.A, vWidth.B, vWidth.Differs));
        Assert.Contains("only makes 768 wide", vWidth.Line);
        Assert.False(vPlan.Settings.Single(aRow => aRow.Key == "Height").Differs);
        Assert.True(vPlan.CanRun);
        Assert.Empty(vRig.Generation.Started);
        Assert.Empty(await vRig.Service().ListAsync(ComparisonKinds.Pictures, Owner));
    }

    [Fact(DisplayName = "REQ-UI-217 a start needs the plan the user saw, and a changed one is refused")]
    public async Task StartNeedsTheShownPlan()
    {
        var vRig = await BuildAsync();
        var vService = vRig.Service();
        var vPlan = await vService.CheckAsync(Ask(), Owner);

        var vUnseen = await Assert.ThrowsAsync<StudioContractException>(() => vService.StartAsync(vPlan.Frozen with { PlanId = null }, Owner));
        vRig.Generation.Uses = aRequest => (aRequest.Settings with { Steps = 4 }, []);
        var vStale = await Assert.ThrowsAsync<StudioContractException>(() => vService.StartAsync(vPlan.Frozen, Owner));

        Assert.Equal(StudioErrorCode.PreviewExpired, vUnseen.Error.Code);
        Assert.Equal(StudioErrorCode.PreviewExpired, vStale.Error.Code);
        Assert.Empty(vRig.Generation.Started);
    }

    [Fact(DisplayName = "REQ-UI-217 a version that does not take the input stops the comparison; no other version is used")]
    public async Task MismatchedInputIsRefused()
    {
        var vWordsOnly = FixtureVersions.Picture("fixture-words", "Fixture Words", aTakesPicture: false);
        var vRig = await BuildAsync(First, Second, vWordsOnly);
        var vPicture = vRig.Keep(Owner, "picture bytes");
        var vAsk = Ask(1, First, vWordsOnly) with { Task = GenerationTaskType.ImageToImage, References = [new StudioAssetReference { AssetId = vPicture.AssetId, Role = StudioReferenceRole.SourcePicture }] };

        var vPlan = await vRig.Service().CheckAsync(vAsk, Owner);
        var vRefused = await Assert.ThrowsAsync<StudioContractException>(() => vRig.Service().StartAsync(vPlan.Frozen, Owner));

        Assert.False(vPlan.CanRun);
        Assert.True(vPlan.Sides[0].CanRun);
        Assert.Equal(StudioErrorCode.InputNotSupported, vPlan.Sides[1].Problems[0].Code);
        Assert.Equal(StudioErrorCode.InputNotSupported, vRefused.Error.Code);
        Assert.Empty(vRig.Generation.Started);
    }

    [Fact(DisplayName = "REQ-UI-217 a version that is not here is said to be missing and is not downloaded")]
    public async Task MissingVersionIsNotDownloaded()
    {
        var vMissing = FixtureVersions.Picture("fixture-missing", "Fixture Missing", aReadiness: StudioModelReadiness.Available);
        var vRig = await BuildAsync(First, vMissing);

        var vPlan = await vRig.Service().CheckAsync(Ask(1, First, vMissing), Owner);

        Assert.False(vPlan.CanRun);
        Assert.Equal(StudioErrorCode.ModelNotReady, vPlan.Sides[1].Problems[0].Code);
        Assert.Empty(await vRig.Library.GetTransfersAsync());
    }

    [Theory(DisplayName = "REQ-UI-217 a request that is wrong in itself says so")]
    [InlineData("", 1, false)]
    [InlineData("a red apple", 0, false)]
    [InlineData("a red apple", 6, false)]
    [InlineData("a red apple", 1, true)]
    public async Task WrongRequestIsRefused(string aPrompt, int aRepeats, bool aSameVersion)
    {
        var vRig = await BuildAsync();

        var vPlan = await vRig.Service().CheckAsync(Ask(aRepeats, First, aSameVersion ? First : Second) with { Prompt = aPrompt }, Owner);

        Assert.False(vPlan.CanRun);
        Assert.Equal(StudioErrorCode.InvalidRequest, vPlan.Problems[0].Code);
    }

    [Fact(DisplayName = "REQ-UI-217 the second job fails: the first result stays, and a retry makes only the second again")]
    public async Task SecondFailureKeepsTheFirst()
    {
        var vRig = await BuildAsync();
        var vMake = vRig.Generation.Make;
        vRig.Generation.Make = (aRequest, aUser, aNumber) => aRequest.ModelVersionId == Second.VersionId && aNumber == 1 ? Task.FromResult<StudioResultAsset?>(null) : vMake(aRequest, aUser, aNumber);
        var vService = vRig.Service();

        var vFailed = await RunAsync(vService, Ask());
        var vKept = Side(vFailed, LocalSides.A).Runs.Single();
        await vService.RetryAsync(vFailed.ComparisonId, LocalSides.B, Owner);
        var vDone = await UntilAsync(vService, vFailed.ComparisonId, aView => !aView.Running);

        Assert.Equal(LocalRunStates.Failed, Side(vFailed, LocalSides.B).Runs.Single().State);
        Assert.Equal("The engine stopped with an error.", Side(vFailed, LocalSides.B).Runs.Single().Message);
        Assert.True(Side(vFailed, LocalSides.B).CanRetry);
        Assert.False(Side(vFailed, LocalSides.A).CanRetry);
        Assert.Equal(vKept.Job!.Results[0].AssetId, Side(vDone, LocalSides.A).Runs.Single().Job!.Results[0].AssetId);
        Assert.Equal([LocalRunStates.Failed, LocalRunStates.Succeeded], Side(vDone, LocalSides.B).Runs.Select(aRun => aRun.State));
        Assert.Equal([First.VersionId, Second.VersionId, Second.VersionId], vRig.Generation.Started.Select(aRequest => aRequest.ModelVersionId));
        Assert.Equal(vRig.Generation.Started[1].Seed, vRig.Generation.Started[2].Seed);
        Assert.NotEqual(vRig.Generation.Started[1].RequestId, vRig.Generation.Started[2].RequestId);
    }

    [Fact(DisplayName = "REQ-UI-217 a side that has all its results is not made again")]
    public async Task FinishedSideIsNotRetried()
    {
        var vRig = await BuildAsync();
        var vView = await RunAsync(vRig.Service(), Ask());

        var vRefused = await Assert.ThrowsAsync<StudioContractException>(() => vRig.Service().RetryAsync(vView.ComparisonId, LocalSides.A, Owner));

        Assert.Equal(StudioErrorCode.InvalidRequest, vRefused.Error.Code);
        Assert.Equal(2, vRig.Generation.Started.Count);
    }

    [Fact(DisplayName = "REQ-UI-217 stop ends the running one and the waiting ones, and keeps what is made")]
    public async Task StopKeepsWhatIsMade()
    {
        var vRig = await BuildAsync();
        var vHold = vRig.Generation.Holds[Second.VersionId] = new TaskCompletionSource();
        var vService = vRig.Service();
        var vId = (await StartAsync(vService, Ask(2))).ComparisonId;
        await UntilAsync(vService, vId, aView => Side(aView, LocalSides.B).Runs[0].State == LocalRunStates.Running);

        await vService.StopAsync(vId, Owner);
        var vStopped = await UntilAsync(vService, vId, aView => !aView.Running);
        vRig.Generation.Holds.Remove(Second.VersionId);
        await vService.RetryAsync(vId, LocalSides.B, Owner);
        var vDone = await UntilAsync(vService, vId, aView => !aView.Running);

        Assert.All(Side(vStopped, LocalSides.A).Runs, aRun => Assert.Equal(LocalRunStates.Succeeded, aRun.State));
        Assert.All(Side(vStopped, LocalSides.B).Runs, aRun => Assert.Equal(LocalRunStates.Cancelled, aRun.State));
        Assert.Empty(vRig.Queue.GetEntries(Owner));
        Assert.Equal(2, Side(vDone, LocalSides.B).Runs.Count(aRun => aRun.State == LocalRunStates.Succeeded));
        Assert.Equal(2, vRig.Generation.Started.Count(aRequest => aRequest.ModelVersionId == First.VersionId));
        Assert.False(vHold.Task.IsCompleted);
    }

    [Fact(DisplayName = "REQ-UI-217 two comparisons and another heavy job never run at once")]
    public async Task HeavyJobsNeverOverlap()
    {
        var vRig = await BuildAsync();
        var vService = vRig.Service();
        var vOther = vRig.Generation.StartAsync(new StudioGenerationRequest { Task = GenerationTaskType.TextToImage, ModelVersionId = First.VersionId, Prompt = "other work" }, Stranger);

        var vOne = await StartAsync(vService, Ask(2));
        var vTwo = await StartAsync(vService, Ask(2), Stranger);
        await vOther;
        await UntilAsync(vService, vOne.ComparisonId, aView => !aView.Running);
        await UntilAsync(vService, vTwo.ComparisonId, aView => !aView.Running, Stranger);

        Assert.Equal(9, vRig.Generation.Started.Count);
        Assert.Equal(1, vRig.Generation.MostAtOnce);
    }

    [Fact(DisplayName = "REQ-UI-217 warm and cold stay apart, every time is kept, and a time that is missing is not zero")]
    public async Task WarmAndColdStayApart()
    {
        var vRig = await BuildAsync();
        vRig.Generation.Measure = (aVersion, aNumber) => aVersion == Second.VersionId ? new StudioMeasurements()
            : new StudioMeasurements { WasWarm = aNumber > 1, LoadSeconds = aNumber > 1 ? 0 : 9, MakeSeconds = new double[] { 20, 4, 8, 5 }[aNumber - 1], PeakMemoryBytes = 1000 * aNumber };

        var vView = await RunAsync(vRig.Service(), Ask(4));

        var vTimes = Side(vView, LocalSides.A).Times;
        Assert.Equal(["Cold", "Warm"], vTimes.Select(aTime => aTime.Start));
        Assert.Equal((1, 20d, 9d), (vTimes[0].Runs, vTimes[0].MedianMakeSeconds, vTimes[0].MedianLoadSeconds));
        Assert.Equal((3, 5d, 0d, 4000L), (vTimes[1].Runs, vTimes[1].MedianMakeSeconds, vTimes[1].MedianLoadSeconds, vTimes[1].PeakMemoryBytes));
        Assert.Equal([20d, 4d, 8d, 5d], Side(vView, LocalSides.A).Runs.Select(aRun => aRun.Job!.Measurements.MakeSeconds!.Value));
        var vNone = Assert.Single(Side(vView, LocalSides.B).Times);
        Assert.Equal(("NotKnown", 4, 0), (vNone.Start, vNone.Runs, vNone.Measured));
        Assert.Null(vNone.MedianMakeSeconds);
        Assert.Null(vNone.PeakMemoryBytes);
    }

    [Fact(DisplayName = "REQ-UI-217 after a restart a comparison opens with its versions, results and measurements")]
    public async Task ReopensIntact()
    {
        var vRig = await BuildAsync();
        vRig.Generation.Measure = (_, _) => new StudioMeasurements { MakeSeconds = 3.5, LoadSeconds = 1.25, PeakMemoryBytes = 7_000_000_000, WasWarm = false };
        var vMade = await RunAsync(vRig.Service(), Ask(2));
        vRig.Generation.Forget();
        vRig.Library.Change(First with { VersionName = "Renamed later" });

        var vOpened = await vRig.Service().GetAsync(vMade.ComparisonId, Owner);

        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(vMade), System.Text.Json.JsonSerializer.Serialize(vOpened));
        Assert.Equal((First.VersionId, "Fixture, Q8", "fixture-r1"), (Side(vOpened, LocalSides.A).Version.VersionId, Side(vOpened, LocalSides.A).Version.VersionName, Side(vOpened, LocalSides.A).Version.SourceRevision));
        Assert.Equal(7_000_000_000, Side(vOpened, LocalSides.B).Runs[1].Job!.Measurements.PeakMemoryBytes);
        Assert.Single(await vRig.Service().ListAsync(ComparisonKinds.Pictures, Owner));
    }

    [Fact(DisplayName = "REQ-UI-217 the app closed in the middle: the finished side is there and the other can be tried again")]
    public async Task ClosedInTheMiddle()
    {
        var vRig = await BuildAsync();
        vRig.Generation.Holds[Second.VersionId] = new TaskCompletionSource();
        var vService = vRig.Service();
        var vId = (await StartAsync(vService, Ask())).ComparisonId;
        await UntilAsync(vService, vId, aView => Side(aView, LocalSides.B).Runs[0].State == LocalRunStates.Running);

        // The closed app's queue and jobs are gone with it, so the restarted one has its own.
        var vQueue = new StandInHeavyModelQueue();
        var vFresh = new FixtureGeneration(vRig.Library, vQueue) { Make = vRig.Generation.Make };
        var vRestarted = new LocalComparisonService(vRig.Store, vRig.Assets, vRig.Log, vRig.Library, vFresh, vQueue);
        var vOpened = await vRestarted.GetAsync(vId, Owner);
        await vRestarted.RetryAsync(vId, LocalSides.B, Owner);
        var vDone = await UntilAsync(vRestarted, vId, aView => !aView.Running);

        Assert.False(vOpened.Running);
        Assert.Equal(LocalRunStates.Succeeded, Side(vOpened, LocalSides.A).Runs.Single().State);
        Assert.Equal(LocalRunStates.Interrupted, Side(vOpened, LocalSides.B).Runs.Single().State);
        Assert.True(Side(vOpened, LocalSides.B).CanRetry);
        Assert.Equal([LocalRunStates.Interrupted, LocalRunStates.Succeeded], Side(vDone, LocalSides.B).Runs.Select(aRun => aRun.State));
        Assert.Equal(Second.VersionId, Assert.Single(vFresh.Started).ModelVersionId);
    }

    [Fact(DisplayName = "REQ-UI-217 REQ-FN-121 another user cannot see, stop, retry, judge or build on a comparison")]
    public async Task AnotherUserIsRefused()
    {
        var vRig = await BuildAsync();
        var vService = vRig.Service();
        var vMine = await RunAsync(vService, Ask());
        var vPicture = vRig.Keep(Owner, "private picture");
        var vTheirs = vRig.Keep(Stranger, "their picture");

        foreach (var vCall in new Func<Task>[]
        {
            () => vService.GetAsync(vMine.ComparisonId, Stranger),
            () => vService.StopAsync(vMine.ComparisonId, Stranger),
            () => vService.RetryAsync(vMine.ComparisonId, LocalSides.A, Stranger),
            () => vService.SetOpinionAsync(vMine.ComparisonId, new LocalOpinion { Choice = LocalSides.A }, Stranger),
            () => vService.KeepSavedAsync(new LocalSavedRequest { AssetA = vPicture.AssetId, AssetB = vTheirs.AssetId }, Stranger),
        })
        {
            Assert.Equal(StudioErrorCode.NotFound, (await Assert.ThrowsAsync<StudioContractException>(vCall)).Error.Code);
        }

        var vPlan = await vService.CheckAsync(Ask() with { Task = GenerationTaskType.ImageToImage, References = [new StudioAssetReference { AssetId = vPicture.AssetId, Role = StudioReferenceRole.SourcePicture }] }, Stranger);
        Assert.Equal(StudioErrorCode.NotFound, vPlan.Problems[0].Code);
        Assert.Empty(await vService.ListAsync(ComparisonKinds.Pictures, Stranger));
        Assert.Null((await vService.GetAsync(vMine.ComparisonId, Owner)).Choice);
    }

    [Fact(DisplayName = "REQ-UI-217 what the user likes better is kept and does not touch the times")]
    public async Task OpinionIsApartFromSpeed()
    {
        var vRig = await BuildAsync();
        vRig.Generation.Measure = (aVersion, _) => new StudioMeasurements { MakeSeconds = aVersion == First.VersionId ? 2 : 90, WasWarm = false };
        var vMade = await RunAsync(vRig.Service(), Ask());

        await vRig.Service().SetOpinionAsync(vMade.ComparisonId, new LocalOpinion { Choice = LocalSides.B, NoteA = "Hands are wrong.", NoteB = " " }, Owner);
        var vOpened = await vRig.Service().GetAsync(vMade.ComparisonId, Owner);

        Assert.Equal((LocalSides.B, "Hands are wrong.", null), (vOpened.Choice, Side(vOpened, LocalSides.A).Note, Side(vOpened, LocalSides.B).Note));
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(vMade.Sides.Select(aSide => aSide.Times)), System.Text.Json.JsonSerializer.Serialize(vOpened.Sides.Select(aSide => aSide.Times)));
        await Assert.ThrowsAsync<StudioContractException>(() => vRig.Service().SetOpinionAsync(vMade.ComparisonId, new LocalOpinion { Choice = "C" }, Owner));
    }

    [Fact(DisplayName = "REQ-UI-217 two saved results: what differs is named, nothing is measured or made, and the files stay as they are")]
    public async Task SavedResultsNameWhatDiffers()
    {
        var vRig = await BuildAsync();
        var vOne = vRig.Keep(Owner, "bytes one", aParams: """{"prompt":"a red apple","steps":8}""", aSeed: 5);
        var vTwo = vRig.Keep(Owner, "bytes two", aParams: """{"prompt":"a green pear","steps":8}""", aSeed: 5);
        vRig.Logged.Add(new GenerationLogEntry { JobId = vOne.JobId, DurationMs = 12_000 });

        var vView = await vRig.Service().KeepSavedAsync(new LocalSavedRequest { AssetA = vOne.AssetId, AssetB = vTwo.AssetId }, Owner);

        Assert.Equal(LocalComparisonSources.SavedResults, vView.Source);
        Assert.Equal(["Words"], vView.Mismatches);
        Assert.Equal((12d, null), (Side(vView, LocalSides.A).Runs.Single().LoggedSeconds, Side(vView, LocalSides.B).Runs.Single().LoggedSeconds));
        Assert.Null(Side(vView, LocalSides.A).Runs.Single().Job!.Measurements.MakeSeconds);
        Assert.False(Side(vView, LocalSides.A).CanRetry);
        Assert.Empty(vRig.Generation.Started);
        Assert.Equal(("bytes one", "bytes two"), (File.ReadAllText(vOne.StoragePath), File.ReadAllText(vTwo.StoragePath)));
    }

    [Fact(DisplayName = "REQ-UI-217 a result of a measured comparison brings its version and measurements along")]
    public async Task SavedResultBringsItsMeasurements()
    {
        var vRig = await BuildAsync();
        vRig.Generation.Measure = (_, _) => new StudioMeasurements { MakeSeconds = 6, WasWarm = true };
        var vMade = await RunAsync(vRig.Service(), Ask());
        vRig.Generation.Forget();
        var vIds = vMade.Sides.Select(aSide => aSide.Runs[0].Job!.Results[0].AssetId).ToArray();

        var vView = await vRig.Service().KeepSavedAsync(new LocalSavedRequest { AssetA = vIds[1], AssetB = vIds[0] }, Owner);

        Assert.Equal((Second.VersionId, First.VersionId), (Side(vView, LocalSides.A).Version.VersionId, Side(vView, LocalSides.B).Version.VersionId));
        Assert.Equal(6, Side(vView, LocalSides.A).Runs.Single().Job!.Measurements.MakeSeconds);
        Assert.Empty(vView.Mismatches);
    }

    [Fact(DisplayName = "REQ-UI-217 a picture is not compared with a clip")]
    public async Task PictureWithClipIsRefused()
    {
        var vRig = await BuildAsync();
        var vPicture = vRig.Keep(Owner, "picture");
        var vClip = vRig.Keep(Owner, "clip", "video");

        var vRefused = await Assert.ThrowsAsync<StudioContractException>(() => vRig.Service().KeepSavedAsync(new LocalSavedRequest { AssetA = vPicture.AssetId, AssetB = vClip.AssetId }, Owner));

        Assert.Equal(StudioErrorCode.InvalidRequest, vRefused.Error.Code);
    }

    [Fact(DisplayName = "REQ-UI-217 the same click twice makes one comparison")]
    public async Task SameClickIsOneComparison()
    {
        var vRig = await BuildAsync();
        var vService = vRig.Service();
        var vPlan = await vService.CheckAsync(Ask(), Owner);

        var vOne = await vService.StartAsync(vPlan.Frozen, Owner);
        var vTwo = await vService.StartAsync(vPlan.Frozen, Owner);
        await UntilAsync(vService, vOne.ComparisonId, aView => !aView.Running);

        Assert.Equal(vOne.ComparisonId, vTwo.ComparisonId);
        Assert.Equal(2, vRig.Generation.Started.Count);
    }

    [Fact(DisplayName = "REQ-UI-217 a result of another version than the one asked is not taken")]
    public async Task OtherVersionIsNotTaken()
    {
        var vRig = await BuildAsync();
        vRig.Generation.AnswersWith = "somebody-else--000000000000";

        var vView = await RunAsync(vRig.Service(), Ask());

        Assert.All(vView.Sides, aSide => Assert.Equal(LocalRunStates.Failed, aSide.Runs.Single().State));
        Assert.Contains("another version", Side(vView, LocalSides.A).Runs.Single().Message);
    }

    [Fact(DisplayName = "REQ-UI-217 the settings that were really used are shown, also when they are not the ones shown before")]
    public async Task UsedSettingsComeFromTheJob()
    {
        var vRig = await BuildAsync();
        var vService = vRig.Service();
        var vPlan = await vService.CheckAsync(Ask(), Owner);
        var vMade = await vService.StartAsync(vPlan.Frozen, Owner);
        var vView = await UntilAsync(vService, vMade.ComparisonId, aView => !aView.Running);
        var vJob = Side(vView, LocalSides.B).Runs[0].Job!;

        var vRows = AssetComparer.Used(vView.Inputs, vView.Settings, Side(vView, LocalSides.A).Runs[0].Job, vJob with { EffectiveSettings = vJob.EffectiveSettings with { Steps = 4 } });

        Assert.Equal(vView.Settings.Select(aRow => (aRow.Key, aRow.A, aRow.B)), vView.Used.Select(aRow => (aRow.Key, aRow.A, aRow.B)));
        var vSteps = vRows.Single(aRow => aRow.Key == "Steps");
        Assert.Equal(("8", "8", "4", true, "B did not use what was shown before the start."), (vSteps.Asked, vSteps.A, vSteps.B, vSteps.Differs, vSteps.Line));
    }

    [Fact(DisplayName = "REQ-UI-217 trouble nobody foresaw on one side does not stop the other side")]
    public async Task UnforeseenTroubleStaysOnItsSide()
    {
        var vRig = await BuildAsync();
        var vService = vRig.Service();
        var vPlan = await vService.CheckAsync(Ask(), Owner);
        var vChecks = 0;
        vRig.Generation.Uses = aRequest => aRequest.ModelVersionId == First.VersionId && ++vChecks > 1 ? throw new InvalidOperationException("broken") : null;
        var vMade = await vService.StartAsync(vPlan.Frozen, Owner);
        var vView = await UntilAsync(vService, vMade.ComparisonId, aView => !aView.Running);

        Assert.Equal((LocalRunStates.Failed, "TrStudio could not make this one."), (Side(vView, LocalSides.A).Runs[0].State, Side(vView, LocalSides.A).Runs[0].Message));
        Assert.Equal(LocalRunStates.Succeeded, Side(vView, LocalSides.B).Runs[0].State);
    }

    [Fact(DisplayName = "REQ-UI-217 a version without a seed is asked without one, and the table says so")]
    public async Task SeedIsLeftOutWhereItIsNotTaken()
    {
        var vNoSeed = FixtureVersions.Picture("fixture-noseed", "Fixture No Seed", aTakesSeed: false);
        var vRig = await BuildAsync(First, vNoSeed);
        var vAsk = Ask(1, First, vNoSeed) with { Seed = 7 };

        var vPlan = await vRig.Service().CheckAsync(vAsk, Owner);
        await RunAsync(vRig.Service(), vAsk);

        var vSeed = vPlan.Settings.Single(aRow => aRow.Key == "Seed");
        Assert.Equal(("7", "7", null, true), (vSeed.Asked, vSeed.A, vSeed.B, vSeed.Differs));
        Assert.Equal([7L, null], vRig.Generation.Started.Select(aRequest => aRequest.Seed));
    }

    [Fact(DisplayName = "REQ-UI-217 REQ-FN-136 a result deleted from the Gallery is said to be gone and its measurements stay")]
    public async Task DeletedResultIsSaid()
    {
        var vRig = await BuildAsync();
        vRig.Generation.Measure = (_, _) => new StudioMeasurements { MakeSeconds = 6 };
        var vMade = await RunAsync(vRig.Service(), Ask());
        var vAsset = Side(vMade, LocalSides.A).Runs[0].Job!.Results[0].AssetId;

        Assert.Equal(1, await vRig.Store.CountSlotsUsingAssetAsync(vAsset, Owner, null));
        Assert.Equal(0, await vRig.Store.CountSlotsUsingAssetAsync(vAsset, Stranger, null));
        vRig.Rows.RemoveAll(aRow => aRow.AssetId == vAsset);
        var vOpened = await vRig.Service().GetAsync(vMade.ComparisonId, Owner);

        Assert.False(Side(vOpened, LocalSides.A).Runs[0].ResultIsHere);
        Assert.True(Side(vOpened, LocalSides.B).Runs[0].ResultIsHere);
        Assert.Equal(6, Side(vOpened, LocalSides.A).Runs[0].Job!.Measurements.MakeSeconds);
    }

    [Fact(DisplayName = "REQ-UI-217 without its tables or without the local studio's services it says so and the older comparisons work")]
    public async Task SaysWhenItIsNotThere()
    {
        var vRig = new Rig(First, Second);
        using (var vConnection = await vRig.Factory.CreateOpenConnectionAsync())
        {
            await vConnection.ExecuteAsync(WithoutTables);
        }

        var vNoTables = await Assert.ThrowsAsync<StudioContractException>(() => vRig.Service().ListAsync(ComparisonKinds.Pictures, Owner));
        var vNoServices = await Assert.ThrowsAsync<StudioContractException>(() => new LocalComparisonService(vRig.Store, vRig.Assets, vRig.Log, null, null, null).VersionsAsync(ComparisonKinds.Pictures));

        Assert.Equal(StudioErrorCode.NotAvailable, vNoTables.Error.Code);
        Assert.Equal(StudioErrorCode.NotAvailable, vNoServices.Error.Code);
        Assert.Equal(0, await vRig.Store.CountSlotsUsingAssetAsync(Guid.NewGuid(), Owner, null));
    }
}
