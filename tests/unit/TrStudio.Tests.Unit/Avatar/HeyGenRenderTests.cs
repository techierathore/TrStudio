using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Avatar;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Setup;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Providers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;
using TrStudioUI.Navigation;

namespace TrStudio.Tests.Unit.Avatar;

/// <summary>
/// REQ-FN-131: Premium calls HeyGen with the saved key (recorded answers only, no real call) and no tier
/// returns a stand-in clip. Also REQ-FN-129 (one true ComfyUI state), REQ-UI-138 (no test row in the log) and
/// REQ-UI-139 (Switch to Management lands on Hardware and Setup).
/// </summary>
public class HeyGenRenderTests
{
    private const string VideoBytes = "REAL-MP4-BYTES";

    /// <summary>Answers like HeyGen's documented API and records every request.</summary>
    private sealed class RecordedHeyGen : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string? Key, string? Body)> Requests { get; } = new();

        public int StatusLooks { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vBody = aRequest.Content is null ? null : await aRequest.Content.ReadAsStringAsync(aCancellationToken);
            var vKey = aRequest.Headers.TryGetValues("X-Api-Key", out var vValues) ? vValues.First() : null;
            var vUrl = aRequest.RequestUri!.ToString();
            Requests.Add((aRequest.Method, vUrl, vKey, vBody));

            if (vUrl.EndsWith("/v2/avatars", StringComparison.Ordinal))
            {
                return Json("""{"error":null,"data":{"avatars":[{"avatar_id":"Daisy-inskirt-20220818","avatar_name":"Daisy"}]}}""");
            }

            if (vUrl.EndsWith("/v2/voices", StringComparison.Ordinal))
            {
                return Json("""{"error":null,"data":{"voices":[{"voice_id":"1bd001e7e50f421d891986aad5158bc8","name":"Sara"}]}}""");
            }

            if (vUrl.EndsWith("/v2/video/generate", StringComparison.Ordinal))
            {
                return Json("""{"error":null,"data":{"video_id":"vid-123"}}""");
            }

            if (vUrl.Contains("/v1/video_status.get?video_id=vid-123", StringComparison.Ordinal))
            {
                StatusLooks++;
                return StatusLooks < 3
                    ? Json("""{"code":100,"data":{"id":"vid-123","status":"processing","error":null},"message":"Success"}""")
                    : Json("""{"code":100,"data":{"id":"vid-123","status":"completed","video_url":"https://files.heygen.test/out/vid-123.mp4","error":null},"message":"Success"}""");
            }

            if (vUrl.StartsWith("https://files.heygen.test/out/vid-123.mp4", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(VideoBytes)) };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string aBody) => new(HttpStatusCode.OK) { Content = new StringContent(aBody, Encoding.UTF8, "application/json") };
    }

    private sealed class FakeFactory : IHttpClientFactory
    {
        private readonly HttpMessageHandler objHandler;

        public FakeFactory(HttpMessageHandler aHandler) => objHandler = aHandler;

        public HttpClient CreateClient(string aName) => new(objHandler, false);
    }

    private static GenerationJob Job(string aScript, GenerationTier aTier = GenerationTier.Premium) => new()
    {
        JobId = Guid.NewGuid(),
        UserId = "user-1",
        ModelId = "heygen-premium",
        Task = GenerationTaskType.LipSync,
        Tier = aTier,
        ParamsJson = JsonSerializer.Serialize(new { script = aScript, aspect = "16:9" }),
        CreatedUtc = DateTime.UtcNow
    };

    private static async Task<JobStatus> WaitAsync(IGenerationProvider aProvider, Guid aJobId)
    {
        var vDeadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < vDeadline)
        {
            var vStatus = await aProvider.GetStatusAsync(aJobId, CancellationToken.None);
            if (vStatus.State is JobState.Succeeded or JobState.Failed)
            {
                return vStatus;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException("The job did not end.");
    }

    [Fact(DisplayName = "REQ-FN-131 Premium creates, follows and downloads a HeyGen video with the saved key")]
    public async Task PremiumRunsTheWholeHeyGenFlow()
    {
        var vHandler = new RecordedHeyGen();
        var vStorage = Substitute.For<IAssetStorage>();
        byte[]? vSaved = null;
        vStorage.SaveAsync(Arg.Any<string>(), Arg.Any<byte[]>()).Returns(aCall =>
        {
            vSaved = aCall.Arg<byte[]>();
            return Task.FromResult("/library/" + aCall.Arg<string>());
        });
        var vAssets = Substitute.For<IAssetRepository>();
        var vOptions = new AvatarOptions { HeyGenApiKey = "hg-test-key", HeyGenPollInterval = TimeSpan.FromMilliseconds(5) };
        var vProvider = new HeyGenProvider(vOptions, vStorage, vAssets, NullLogger<HeyGenProvider>.Instance, new FakeFactory(vHandler));

        var vJob = Job("Welcome to the studio.");
        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        var vStatus = await WaitAsync(vProvider, vJob.JobId);

        Assert.Equal(JobState.Succeeded, vStatus.State);
        var vResult = await vProvider.GetResultAsync(vJob.JobId, CancellationToken.None);
        Assert.Equal("video", vResult.Kind);
        Assert.Equal(VideoBytes, Encoding.UTF8.GetString(vSaved!));
        await vAssets.Received(1).InsertAsync(Arg.Is<GeneratedAsset>(aAsset => aAsset.Kind == "video" && aAsset.UserId == "user-1"));

        // the create call: POST, the saved key in X-Api-Key, the documented body
        var vCreate = vHandler.Requests.Single(aRequest => aRequest.Url == "https://api.heygen.com/v2/video/generate");
        Assert.Equal(HttpMethod.Post, vCreate.Method);
        Assert.Equal("hg-test-key", vCreate.Key);
        using var vBody = JsonDocument.Parse(vCreate.Body!);
        var vInput = vBody.RootElement.GetProperty("video_inputs")[0];
        Assert.Equal("avatar", vInput.GetProperty("character").GetProperty("type").GetString());
        Assert.Equal("Daisy-inskirt-20220818", vInput.GetProperty("character").GetProperty("avatar_id").GetString());
        Assert.Equal("normal", vInput.GetProperty("character").GetProperty("avatar_style").GetString());
        Assert.Equal("text", vInput.GetProperty("voice").GetProperty("type").GetString());
        Assert.Equal("Welcome to the studio.", vInput.GetProperty("voice").GetProperty("input_text").GetString());
        Assert.Equal("1bd001e7e50f421d891986aad5158bc8", vInput.GetProperty("voice").GetProperty("voice_id").GetString());
        Assert.Equal(1280, vBody.RootElement.GetProperty("dimension").GetProperty("width").GetInt32());
        Assert.Equal(720, vBody.RootElement.GetProperty("dimension").GetProperty("height").GetInt32());

        // polled until completed, then downloaded without the key
        Assert.Equal(3, vHandler.StatusLooks);
        var vDownload = vHandler.Requests.Single(aRequest => aRequest.Url.StartsWith("https://files.heygen.test", StringComparison.Ordinal));
        Assert.Null(vDownload.Key);
    }

    [Fact(DisplayName = "REQ-FN-131 A HeyGen video that failed ends the job with HeyGen's reason and no clip")]
    public async Task FailedHeyGenVideoReturnsNoClip()
    {
        var vHandler = new FailingHeyGen();
        var vAssets = Substitute.For<IAssetRepository>();
        var vProvider = new HeyGenProvider(
            new AvatarOptions { HeyGenApiKey = "hg-test-key", HeyGenAvatarId = "a", HeyGenVoiceId = "v", HeyGenPollInterval = TimeSpan.FromMilliseconds(5) },
            Substitute.For<IAssetStorage>(), vAssets, NullLogger<HeyGenProvider>.Instance, new FakeFactory(vHandler));

        var vJob = Job("Hello");
        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        var vStatus = await WaitAsync(vProvider, vJob.JobId);

        Assert.Equal(JobState.Failed, vStatus.State);
        Assert.Contains("insufficient credit", vStatus.FailureMessage);
        await Assert.ThrowsAsync<InvalidOperationException>(() => vProvider.GetResultAsync(vJob.JobId, CancellationToken.None));
        await vAssets.DidNotReceive().InsertAsync(Arg.Any<GeneratedAsset>());
    }

    private sealed class FailingHeyGen : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken)
        {
            var vUrl = aRequest.RequestUri!.ToString();
            var vBody = vUrl.EndsWith("/v2/video/generate", StringComparison.Ordinal)
                ? """{"error":null,"data":{"video_id":"vid-9"}}"""
                : """{"code":100,"data":{"id":"vid-9","status":"failed","error":"insufficient credit"}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(vBody, Encoding.UTF8, "application/json") });
        }
    }

    [Fact(DisplayName = "REQ-FN-131 Each tier with nothing connected returns no clip and says what to connect")]
    public async Task EveryTierWithNothingConnectedReturnsNoClipAndAPlainMessage()
    {
        var vStorage = Substitute.For<IAssetStorage>();
        var vAssets = Substitute.For<IAssetRepository>();
        var vFast = new AvatarProvider(new AvatarOptions { SyntheticFallback = true }, vStorage, vAssets, NullLogger<AvatarProvider>.Instance);
        var vHigh = new RunPodProvider(Substitute.For<TrStudio.Engine.Domain.RunPod.IRunPodClient>(), new TrStudio.Engine.Domain.RunPod.RunPodOptions(), vStorage, vAssets, NullLogger<RunPodProvider>.Instance);
        var vPremium = new HeyGenProvider(new AvatarOptions(), vStorage, vAssets, NullLogger<HeyGenProvider>.Instance);

        var vCases = new (IGenerationProvider Provider, GenerationTier Tier, string Word)[]
        {
            (vFast, GenerationTier.Fast, "RunPod"),
            (vHigh, GenerationTier.High, "RunPod"),
            (vPremium, GenerationTier.Premium, "HeyGen"),
        };
        foreach (var (vProvider, vTier, vWord) in vCases)
        {
            var vJob = Job("Hello", vTier);
            await vProvider.SubmitAsync(vJob, CancellationToken.None);
            var vStatus = await vProvider.GetStatusAsync(vJob.JobId, CancellationToken.None);

            Assert.Equal(JobState.Failed, vStatus.State);
            Assert.Equal(AvatarTierMessages.NothingConnected(vTier), vStatus.FailureMessage);
            Assert.Contains(vWord, vStatus.FailureMessage);
            await Assert.ThrowsAsync<InvalidOperationException>(() => vProvider.GetResultAsync(vJob.JobId, CancellationToken.None));
        }

        await vAssets.DidNotReceive().InsertAsync(Arg.Any<GeneratedAsset>());
        Assert.Equal(AvatarTierMessages.Fast, AvatarOptions.LocalNotInstalledMessage);
    }

    [Fact(DisplayName = "REQ-FN-131 Premium with no script says so and sends nothing to HeyGen")]
    public async Task PremiumWithNoScriptSendsNothing()
    {
        var vHandler = new RecordedHeyGen();
        var vProvider = new HeyGenProvider(
            new AvatarOptions { HeyGenApiKey = "hg-test-key" }, Substitute.For<IAssetStorage>(), Substitute.For<IAssetRepository>(),
            NullLogger<HeyGenProvider>.Instance, new FakeFactory(vHandler));

        var vJob = Job("  ");
        await vProvider.SubmitAsync(vJob, CancellationToken.None);
        var vStatus = await WaitAsync(vProvider, vJob.JobId);

        Assert.Equal(JobState.Failed, vStatus.State);
        Assert.Empty(vHandler.Requests);
    }

    [Fact(DisplayName = "REQ-FN-129 ComfyUI is Not connected on Registry and Providers and on Hardware and Setup when nothing answers")]
    public async Task ComfyUiHasOneTrueState()
    {
        await using var vEngine = await Desktop.DesktopEngine.StartAsync(aStartWorkers: false);
        var vSettings = vEngine.Host.Services.GetRequiredService<IAppSettingStore>();
        await vSettings.SetAsync(AppSettingStore.ComfyUiBaseUrlKey, "http://127.0.0.1:1");

        var vProvider = await vEngine.Host.Services.GetRequiredService<ProviderSetupService>().GetAsync("comfyui");
        var vHardware = await vEngine.Host.Services.GetRequiredService<ComfyUiConnector>().CheckSavedAsync();

        Assert.NotNull(vProvider);
        Assert.True(vProvider!.Saved);
        Assert.False(vHardware.Connected);
        Assert.Equal(vHardware.Connected, vProvider.Connected);
    }

    [Fact(DisplayName = "REQ-UI-138 The two test models are left out of the ops counts and the log of the shipped app")]
    public async Task TestModelRowsAreLeftOutOfOps()
    {
        await using var vEngine = await Desktop.DesktopEngine.StartAsync(aStartWorkers: false);
        var vLog = vEngine.Host.Services.GetRequiredService<IGenerationLogRepository>();
        foreach (var vModel in new[] { "stub-echo", "venice-real-model" })
        {
            await vLog.InsertAsync(new GenerationLogEntry
            {
                LogId = Guid.NewGuid(), JobId = Guid.NewGuid(), UserId = "u1", ModelId = vModel, Tier = GenerationTier.Fast,
                ParamsJson = "{}", Outcome = "succeeded", CreatedUtc = DateTime.UtcNow
            });
        }

        var vAll = await vLog.GetOutcomeCountsSinceAsync(DateTime.UtcNow.AddHours(-1), false);
        var vReal = await vLog.GetOutcomeCountsSinceAsync(DateTime.UtcNow.AddHours(-1), true);

        Assert.Equal(2, vAll["succeeded"]);
        Assert.Equal(1, vReal["succeeded"]);
        Assert.True(ProviderConnectionSnapshot.IsTestModelId("stub-echo"));
        Assert.True(ProviderConnectionSnapshot.IsTestModelId("stub-voice"));
        Assert.False(ProviderConnectionSnapshot.IsTestModelId("venice-real-model"));
    }

    [Fact(DisplayName = "REQ-UI-139 Switch to Management lands on Hardware and Setup")]
    public void SwitchToManagementLandsOnHardwareAndSetup()
    {
        Assert.Equal("/admin/setup/hardware", TrStudioNavSets.ManagementLandingPath);
    }
}
