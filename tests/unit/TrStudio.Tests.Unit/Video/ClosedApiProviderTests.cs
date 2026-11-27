using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Video;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Providers;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;

namespace TrStudio.Tests.Unit.Video;

/// <summary>
/// Unit tests for the closed-API aggregator provider (FN-051/BRD-42): with no ClosedApi:ApiKey it
/// degrades gracefully to a Failed status carrying an actionable remediation instead of crashing or
/// producing an asset.
/// </summary>
public class ClosedApiProviderTests
{
    /// <summary>Without an aggregator key the job fails cleanly with the "not configured" remediation.</summary>
    [Fact]
    public async Task DegradesGracefullyWithoutApiKey()
    {
        var vAssets = Substitute.For<IAssetRepository>();
        var vProvider = new ClosedApiProvider(
            new ClosedApiOptions(),
            Substitute.For<IAssetStorage>(),
            vAssets,
            NullLogger<ClosedApiProvider>.Instance);

        var vJob = new GenerationJob
        {
            JobId = Guid.NewGuid(),
            UserId = "user-1",
            ModelId = "video-t2v-premium",
            Task = GenerationTaskType.TextToVideo
        };

        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        var vStatus = await vProvider.GetStatusAsync(vJob.JobId, CancellationToken.None);

        Assert.Equal(JobState.Failed, vStatus.State);
        Assert.Contains("Connect Venice", vStatus.FailureMessage, StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrWhiteSpace(vStatus.RemediationHint));
        await vAssets.DidNotReceiveWithAnyArgs().InsertAsync(default!, default);
    }

    /// <summary>REQ-FN-131: even with a key, no stand-in clip is made; the job fails with a plain message.</summary>
    [Fact(DisplayName = "REQ-FN-131 A configured closed-API key still returns no stand-in clip")]
    public async Task ConfiguredKeyStillReturnsNoClip()
    {
        var vAssets = Substitute.For<IAssetRepository>();
        var vProvider = new ClosedApiProvider(
            new ClosedApiOptions { ApiKey = "test-key", Vendor = "fal" },
            Substitute.For<IAssetStorage>(),
            vAssets,
            NullLogger<ClosedApiProvider>.Instance);

        var vJob = new GenerationJob
        {
            JobId = Guid.NewGuid(),
            UserId = "user-1",
            ModelId = "video-t2v-premium",
            Task = GenerationTaskType.TextToVideo
        };

        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        var vStatus = await vProvider.GetStatusAsync(vJob.JobId, CancellationToken.None);

        Assert.Equal(JobState.Failed, vStatus.State);
        Assert.False(string.IsNullOrWhiteSpace(vStatus.FailureMessage));
        await Assert.ThrowsAsync<InvalidOperationException>(() => vProvider.GetResultAsync(vJob.JobId, CancellationToken.None));
        await vAssets.DidNotReceiveWithAnyArgs().InsertAsync(default!, default);
    }
}
