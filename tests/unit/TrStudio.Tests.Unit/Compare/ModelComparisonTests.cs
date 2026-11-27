using Microsoft.Extensions.Configuration;
using NSubstitute;
using TrStudio.Engine.Domain.Compare;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudioDb;

namespace TrStudio.Tests.Unit.Compare;

/// <summary>REQ-FN-132 (Compare pictures) and REQ-FN-133 (Compare video): blind, rated, revealed, kept, per user.</summary>
public class ModelComparisonTests
{
    private sealed class Rig
    {
        public required string DatabasePath { get; init; }
        public required IModelCatalogService Catalog { get; init; }
        public required IJobOrchestrator Orchestrator { get; init; }
        public required IComparisonPriceSource Prices { get; init; }
        public required IGenerationLogRepository Log { get; init; }
        public List<Guid> Submitted { get; } = new();
        public Dictionary<Guid, JobStatusResponse> Statuses { get; } = new();

        public ModelComparisonService Service() => new(Catalog, Prices, Orchestrator, Log,
            new ComparisonStore(new DbConnectionFactory(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { [LocalStoreOptions.DatabasePathKey] = DatabasePath }).Build())));
    }

    private static RegistryModel Model(string aId, string aName, GenerationTaskType aTask) => new()
    {
        Id = aId, DisplayName = aName, Task = aTask, ProviderKind = ProviderKind.Venice, Tier = GenerationTier.Fast, IsEnabled = true, IsReady = true
    };

    private static Rig Build(GenerationTaskType aTask, params (string Id, string Name, decimal Price)[] aModels)
    {
        var vPath = Path.Combine(TestTemp.Root, "trstudio-unit-" + Guid.NewGuid().ToString("N"), "TrStudio.db");
        SqliteDatabaseMigrator.MigrateDatabase(vPath);

        var vCatalog = Substitute.For<IModelCatalogService>();
        // A model that is not connected is not in the visible list (REQ-UI-116), nor is a model of another kind.
        var vRows = aModels.Select(aModel => Model(aModel.Id, aModel.Name, aTask)).ToList();
        vRows.Add(Model("other-kind", "Other kind", aTask == GenerationTaskType.TextToImage ? GenerationTaskType.TextToVideo : GenerationTaskType.TextToImage));
        vCatalog.ListVisibleAsync(Arg.Any<CancellationToken>()).Returns(vRows);

        var vPrices = Substitute.For<IComparisonPriceSource>();
        vPrices.PriceAsync(Arg.Any<RegistryModel>(), Arg.Any<GenerationTaskType>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(aCall => aModels.First(aModel => aModel.Id == aCall.Arg<RegistryModel>().Id).Price);

        var vLog = Substitute.For<IGenerationLogRepository>();
        vLog.ListByJobsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(aCall => aCall.Arg<IReadOnlyCollection<Guid>>().Select(aId => new GenerationLogEntry { JobId = aId, DurationMs = 6000, ActualCost = null }).ToList());

        var vOrchestrator = Substitute.For<IJobOrchestrator>();
        var vRig = new Rig { DatabasePath = vPath, Catalog = vCatalog, Orchestrator = vOrchestrator, Prices = vPrices, Log = vLog };
        vOrchestrator.SubmitAsync(Arg.Any<JobSubmitRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            var vId = Guid.NewGuid();
            vRig.Submitted.Add(vId);
            vRig.Statuses[vId] = new JobStatusResponse { JobId = vId, State = JobState.Succeeded };
            return new JobSubmitResponse { JobId = vId };
        });
        vOrchestrator.GetStatusAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(aCall => vRig.Statuses.GetValueOrDefault(aCall.Arg<Guid>()));
        vOrchestrator.GetResultAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(aCall => (IReadOnlyList<GeneratedAsset>?)new List<GeneratedAsset> { new() { AssetId = Guid.NewGuid(), JobId = aCall.Arg<Guid>(), Kind = "image" } });
        return vRig;
    }

    private static ComparisonRequest Request(string aKind, decimal? aConfirmed, params string[] aIds) => new()
    {
        Kind = aKind, Prompt = "a red apple", ModelIds = aIds.ToList(), ConfirmedTotalUsd = aConfirmed
    };

    [Fact(DisplayName = "REQ-FN-132 names stay hidden until every result is rated, then name, price and time show")]
    public async Task NamesStayHiddenUntilEveryResultIsRated()
    {
        var vRig = Build(GenerationTaskType.TextToImage, ("m1", "Venice SD35", 0.01m), ("m2", "Flux 2 Max", 0.12m), ("m3", "GPT Image 2", 0.34m));
        var vService = vRig.Service();

        var vView = await vService.StartAsync(Request(ComparisonKinds.Pictures, 0.47m, "m1", "m2", "m3"), "user-a");

        Assert.Equal(new[] { "A", "B", "C" }, vView.Slots.Select(aSlot => aSlot.Slot));
        Assert.All(vView.Slots, aSlot => Assert.Null(aSlot.ModelName));
        Assert.Equal(3, vRig.Submitted.Count);

        await vService.RateAsync(vView.ComparisonId, "A", 4, "user-a");
        await vService.RateAsync(vView.ComparisonId, "B", 5, "user-a");
        var vMid = await vService.GetAsync(vView.ComparisonId, "user-a");
        Assert.False(vMid!.Revealed);
        Assert.All(vMid.Slots, aSlot => { Assert.Null(aSlot.ModelName); Assert.Null(aSlot.PriceUsd); Assert.Null(aSlot.DurationMs); });

        var vDone = await vService.RateAsync(vView.ComparisonId, "C", 2, "user-a");
        Assert.True(vDone.Revealed);
        Assert.Equal(new[] { "Venice SD35", "Flux 2 Max", "GPT Image 2" }.OrderBy(aName => aName), vDone.Slots.Select(aSlot => aSlot.ModelName!).OrderBy(aName => aName));
        Assert.All(vDone.Slots, aSlot => Assert.Equal(6000, aSlot.DurationMs));
        Assert.Equal(0.47m, vDone.Slots.Sum(aSlot => aSlot.PriceUsd!.Value));
    }

    [Fact(DisplayName = "REQ-FN-132 the comparison and its ratings are kept and a fresh service opens it again, already revealed")]
    public async Task ComparisonIsKeptAndReopened()
    {
        var vRig = Build(GenerationTaskType.TextToImage, ("m1", "Venice SD35", 0.01m), ("m2", "Flux 2 Max", 0.12m));
        var vView = await vRig.Service().StartAsync(Request(ComparisonKinds.Pictures, 0.13m, "m1", "m2"), "user-a");
        await vRig.Service().RateAsync(vView.ComparisonId, "A", 3, "user-a");
        await vRig.Service().RateAsync(vView.ComparisonId, "B", 5, "user-a");

        var vFresh = vRig.Service();
        var vOpened = await vFresh.GetAsync(vView.ComparisonId, "user-a");
        var vList = await vFresh.ListAsync(ComparisonKinds.Pictures, "user-a");

        Assert.True(vOpened!.Revealed);
        Assert.Equal("a red apple", vOpened.Prompt);
        Assert.Equal(new[] { 3, 5 }, vOpened.Slots.Select(aSlot => aSlot.Rating!.Value).ToArray());
        Assert.All(vOpened.Slots, aSlot => Assert.NotNull(aSlot.ModelName));
        var vRow = Assert.Single(vList);
        Assert.Equal(2, vRow.ModelCount);
        Assert.EndsWith("(5)", vRow.Best);
    }

    [Fact(DisplayName = "REQ-FN-132 a failed result shows the provider's reason and is rated like the others")]
    public async Task FailedSlotShowsTheReason()
    {
        var vFresh = Build(GenerationTaskType.TextToImage, ("m1", "Venice SD35", 0.01m), ("m2", "Flux 2 Max", 0.12m));
        vFresh.Orchestrator.SubmitAsync(Arg.Any<JobSubmitRequest>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(aCall =>
        {
            var vJob = Guid.NewGuid();
            vFresh.Statuses[vJob] = new JobStatusResponse { JobId = vJob, State = JobState.Failed, FailureMessage = "Venice refused the request." };
            return new JobSubmitResponse { JobId = vJob };
        });
        var vFailing = await vFresh.Service().StartAsync(Request(ComparisonKinds.Pictures, 0.13m, "m1", "m2"), "user-a");

        Assert.All(vFailing.Slots, aSlot => { Assert.Equal("Failed", aSlot.State); Assert.Equal("Venice refused the request.", aSlot.FailureMessage); });

        // a failed result is rated like the others; rating them all reveals the comparison
        var vService = vFresh.Service();
        await vService.RateAsync(vFailing.ComparisonId, "A", 1, "user-a");
        Assert.True((await vService.RateAsync(vFailing.ComparisonId, "B", 1, "user-a")).Revealed);
    }

    [Fact(DisplayName = "REQ-FN-132 only connected picture models are offered and only they can be chosen")]
    public async Task OnlyConnectedModelsAreOffered()
    {
        var vRig = Build(GenerationTaskType.TextToImage, ("m1", "Venice SD35", 0.01m), ("m2", "Flux 2 Max", 0.12m));
        var vService = vRig.Service();

        var vOffered = await vService.ModelsAsync(ComparisonKinds.Pictures);
        Assert.Equal(new[] { "m1", "m2" }, vOffered.Select(aModel => aModel.ModelId));
        Assert.DoesNotContain(vOffered, aModel => aModel.ModelId == "other-kind");

        // a model that is not in the connected list, or of the other kind, is refused and nothing is sent
        var vQuote = await vService.QuoteAsync(Request(ComparisonKinds.Pictures, null, "m1", "not-connected"), "user-a");
        Assert.False(vQuote.Available);
        await Assert.ThrowsAsync<ArgumentException>(() => vService.StartAsync(Request(ComparisonKinds.Pictures, 0.01m, "m1", "other-kind"), "user-a"));
        // two to four
        Assert.False((await vService.QuoteAsync(Request(ComparisonKinds.Pictures, null, "m1"), "user-a")).Available);
        Assert.Empty(vRig.Submitted);
    }

    [Fact(DisplayName = "REQ-FN-133 video sends nothing before the total is confirmed and shows the total")]
    public async Task VideoSendsNothingBeforeConfirm()
    {
        var vRig = Build(GenerationTaskType.TextToVideo, ("v1", "Wan 3.0", 0.30m), ("v2", "Kling 2.5", 0.60m));
        var vService = vRig.Service();

        var vQuote = await vService.QuoteAsync(Request(ComparisonKinds.Video, null, "v1", "v2"), "user-a");
        Assert.True(vQuote.Available);
        Assert.Equal(0.90m, vQuote.TotalUsd);
        Assert.Empty(vRig.Submitted);

        // no confirmed total, or a different one: refused, nothing queued
        await Assert.ThrowsAsync<ComparisonPriceNotConfirmedException>(() => vService.StartAsync(Request(ComparisonKinds.Video, null, "v1", "v2"), "user-a"));
        await Assert.ThrowsAsync<ComparisonPriceNotConfirmedException>(() => vService.StartAsync(Request(ComparisonKinds.Video, 0.30m, "v1", "v2"), "user-a"));
        Assert.Empty(vRig.Submitted);

        var vView = await vService.StartAsync(Request(ComparisonKinds.Video, 0.90m, "v1", "v2"), "user-a");
        Assert.Equal(2, vRig.Submitted.Count);
        Assert.Equal(0.90m, vView.TotalUsd);
        Assert.All(vView.Slots, aSlot => Assert.Null(aSlot.ModelName));
    }

    [Fact(DisplayName = "REQ-FN-132 REQ-FN-121 a comparison is private to the user who made it")]
    public async Task ComparisonIsPerUser()
    {
        var vRig = Build(GenerationTaskType.TextToImage, ("m1", "Venice SD35", 0.01m), ("m2", "Flux 2 Max", 0.12m));
        var vService = vRig.Service();
        var vView = await vService.StartAsync(Request(ComparisonKinds.Pictures, 0.13m, "m1", "m2"), "user-a");

        Assert.Null(await vService.GetAsync(vView.ComparisonId, "user-b"));
        Assert.Empty(await vService.ListAsync(ComparisonKinds.Pictures, "user-b"));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => vService.RateAsync(vView.ComparisonId, "A", 5, "user-b"));
        Assert.Single(await vService.ListAsync(ComparisonKinds.Pictures, "user-a"));
        // video comparisons are listed apart from picture ones
        Assert.Empty(await vService.ListAsync(ComparisonKinds.Video, "user-a"));
    }
}
