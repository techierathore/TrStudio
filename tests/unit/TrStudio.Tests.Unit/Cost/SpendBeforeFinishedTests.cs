using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Progress;
using TrStudio.Engine.Domain.Providers;
using TrStudio.Engine.Infrastructure.Jobs;
using TrStudio.InProcess;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.Cost;

/// <summary>
/// REQ-NFR-007: what a job cost is written before the job counts as finished, and once for each paid call. Real library, made-up provider: nobody is asked and
/// nothing is paid.
/// </summary>
public sealed class SpendBeforeFinishedTests : IAsyncLifetime
{
    private const string User = "user-1";
    private readonly string strFolder = DesktopEngine.NewFolder();
    private readonly Provider objProvider = new();
    private EngineHost objHost = null!;
    private GenerationJob objJob = null!;
    private RegistryModel objModel = null!;

    public async Task InitializeAsync()
    {
        objHost = EngineHost.Create(new EngineHostOptions { DataFolder = strFolder, KeyProtector = new CountingKeyProtector(), StartWorkers = false });
        Assert.True(await objHost.StartAsync());
        objModel = new RegistryModel { Id = "paid-pic", Task = GenerationTaskType.TextToImage, ProviderKind = ProviderKind.Venice };
        objJob = new GenerationJob
        {
            JobId = Guid.NewGuid(), UserId = User, ModelId = objModel.Id, Task = GenerationTaskType.TextToImage, ParamsJson = "{\"prompt\":\"p\"}", State = JobState.Queued, CostEstimate = 0.05m, CreatedUtc = DateTime.UtcNow,
        };
        await Jobs.InsertAsync(objJob);
    }

    public async Task DisposeAsync()
    {
        await objHost.DisposeAsync();
        Directory.Delete(strFolder, true);
    }

    [Fact(DisplayName = "REQ-NFR-007 when the app ends between the two, the amount is there and the job goes on without being counted twice")]
    public async Task EndsBetween()
    {
        var vBreaking = new Breaking(Jobs);
        await Assert.ThrowsAsync<IOException>(() => Worker(vBreaking).ExecuteAsync(objJob.JobId, User, CancellationToken.None));
        Assert.Equal(0.05m, await SpentAsync());
        Assert.Equal(JobState.Running, (await Jobs.GetAsync(objJob.JobId, User))!.State);

        // The next start finds the job running, asks its provider again under the same number, and finishes it.
        await Worker(Jobs).ExecuteAsync(objJob.JobId, User, new JobTurn { Resume = true }, CancellationToken.None);
        Assert.Equal((1, 1), (objProvider.Sent, objProvider.Resumed));
        Assert.Equal(JobState.Succeeded, (await Jobs.GetAsync(objJob.JobId, User))!.State);
        Assert.Equal(0.05m, await SpentAsync());
    }

    [Fact(DisplayName = "REQ-NFR-007 a job whose end could not be written is not sent once more by the next try either, and its amount counts once")]
    public async Task TriedAgain()
    {
        await Assert.ThrowsAsync<IOException>(() => Worker(new Breaking(Jobs)).ExecuteAsync(objJob.JobId, User, CancellationToken.None));
        await Task.Delay(1100);
        await Worker(Jobs).ExecuteAsync(objJob.JobId, User, CancellationToken.None);
        Assert.Equal((1, 1), (objProvider.Sent, objProvider.Resumed));
        Assert.Equal(JobState.Succeeded, (await Jobs.GetAsync(objJob.JobId, User))!.State);
        Assert.Equal(0.05m, await SpentAsync());
    }

    [Fact(DisplayName = "REQ-NFR-007 a job whose result is there is finished when the app closes at that moment")]
    public async Task ClosesAtTheEnd()
    {
        using var vClosing = new CancellationTokenSource();
        await Worker(Jobs, new Closing(objHost.Services.GetRequiredService<ISpendLedger>(), vClosing)).ExecuteAsync(objJob.JobId, User, vClosing.Token);
        Assert.Equal(JobState.Succeeded, (await Jobs.GetAsync(objJob.JobId, User))!.State);
        Assert.Equal(0.05m, await SpentAsync());
    }

    private IJobRepository Jobs => objHost.Services.GetRequiredService<IJobRepository>();

    private async Task<decimal> SpentAsync() => (await objHost.Services.GetRequiredService<ISpendLedger>().GetSummaryAsync()).SpentToDateUsd;

    private GenerationJobWorker Worker(IJobRepository aJobs, ISpendLedger? aLedger = null)
    {
        var vRegistry = Substitute.For<IRegistryRepository>();
        vRegistry.GetAsync(objModel.Id, Arg.Any<CancellationToken>()).Returns(objModel);
        var vResolver = Substitute.For<IProviderResolver>();
        vResolver.Resolve(objModel).Returns(objProvider);
        var vSafety = Substitute.For<ISafetyPipeline>();
        vSafety.PostCheckAsync(Arg.Any<SafetyEvaluationContext>(), Arg.Any<SafetyContentSample>(), Arg.Any<CancellationToken>()).Returns(SafetyDecision.Allow());
        return new GenerationJobWorker(aJobs, vRegistry, Substitute.For<IGenerationLogRepository>(), objHost.Services.GetRequiredService<IAssetRepository>(), vResolver, Substitute.For<IProgressNotifier>(),
            aLedger ?? objHost.Services.GetRequiredService<ISpendLedger>(), vSafety, Substitute.For<IProvenanceStamper>(), NullLogger<GenerationJobWorker>.Instance, objHost.Services.GetRequiredService<JobQueueStore>());
    }

    /// <summary>TEST ONLY: a provider that is always done and counts what it is asked.</summary>
    private sealed class Provider : IGenerationProvider, IResumableGenerationProvider
    {
        public int Sent { get; private set; }

        public int Resumed { get; private set; }

        public bool Supports(GenerationTaskType aTask, RegistryModel aModel) => true;

        public Task<Guid> SubmitAsync(GenerationJob aJob, CancellationToken aCancellationToken)
        {
            Sent++;
            return Task.FromResult(aJob.JobId);
        }

        public string? GetProviderRef(Guid aJobId) => "number-1";

        public Task<bool> ResumeAsync(GenerationJob aJob, string aProviderRef, CancellationToken aCancellationToken)
        {
            Resumed++;
            return Task.FromResult(aProviderRef == "number-1");
        }

        public Task<JobStatus> GetStatusAsync(Guid aJobId, CancellationToken aCancellationToken) => Task.FromResult(new JobStatus(JobState.Succeeded, 100, null, null, null));

        public Task<AssetReference> GetResultAsync(Guid aJobId, CancellationToken aCancellationToken) => Task.FromResult(new AssetReference(Guid.NewGuid(), "x.png", "image"));

        public Task<decimal> EstimateCostAsync(GenerationJob aJob, CancellationToken aCancellationToken) => Task.FromResult(0.05m);
    }

    /// <summary>TEST ONLY: the real store of jobs, which is gone at the moment a job is to be written down as finished.</summary>
    private sealed class Breaking(IJobRepository aJobs) : IJobRepository
    {
        public Task InsertAsync(GenerationJob aJob, CancellationToken aCancellationToken = default) => aJobs.InsertAsync(aJob, aCancellationToken);

        public Task<GenerationJob?> GetAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default) => aJobs.GetAsync(aJobId, aUserId, aCancellationToken);

        public Task<PagedResult<GenerationJob>> ListAsync(string aUserId, int aPage, int aPageSize, CancellationToken aCancellationToken = default) => aJobs.ListAsync(aUserId, aPage, aPageSize, aCancellationToken);

        public Task UpdateAsync(GenerationJob aJob, string aUserId, CancellationToken aCancellationToken = default) =>
            aJob.State == JobState.Succeeded ? throw new IOException("The app ended here.") : aJobs.UpdateAsync(aJob, aUserId, aCancellationToken);

        public Task UpdateStateAsync(Guid aJobId, string aUserId, JobState aState, int aProgress, string? aFailureMessage, CancellationToken aCancellationToken = default) =>
            aJobs.UpdateStateAsync(aJobId, aUserId, aState, aProgress, aFailureMessage, aCancellationToken);
    }

    /// <summary>TEST ONLY: the app begins to close while the amount is written.</summary>
    private sealed class Closing(ISpendLedger aLedger, CancellationTokenSource aClosing) : ISpendLedger
    {
        public Task RecordAsync(string aUserId, Guid aJobId, string aModelId, SpendChannel aChannel, decimal aAmountUsd, CancellationToken aCancellationToken = default) =>
            aLedger.RecordAsync(aUserId, aJobId, aModelId, aChannel, aAmountUsd, aCancellationToken);

        public async Task RecordCallAsync(Guid aCallId, string aUserId, Guid aJobId, string aModelId, SpendChannel aChannel, decimal aAmountUsd, CancellationToken aCancellationToken = default)
        {
            await aClosing.CancelAsync();
            await aLedger.RecordCallAsync(aCallId, aUserId, aJobId, aModelId, aChannel, aAmountUsd, aCancellationToken);
        }

        public Task<SpendSummaryResponse> GetSummaryAsync(CancellationToken aCancellationToken = default) => aLedger.GetSummaryAsync(aCancellationToken);

        public Task<SpendGuardResult> EvaluateAsync(decimal aPendingEstimate, CancellationToken aCancellationToken = default) => aLedger.EvaluateAsync(aPendingEstimate, aCancellationToken);
    }
}
