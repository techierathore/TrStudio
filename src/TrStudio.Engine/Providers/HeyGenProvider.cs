using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Avatar;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Infrastructure.Jobs;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Providers;

/// <summary>
/// HeyGen avatar <see cref="IGenerationProvider"/> (FN-037/BRD-28, REQ-FN-131), gated to
/// <see cref="ProviderKind.HeyGen"/> so it backs the Premium avatar tier. It uses the HeyGen key saved on
/// Registry and Providers (read into <see cref="AvatarOptions"/>): creates a video
/// (<c>POST /v2/video/generate</c>), follows it (<c>GET /v1/video_status.get</c>) until it is completed or
/// failed, then downloads the file into the library. With no key the job fails with a plain message naming
/// what to connect; it never returns a stand-in clip.
/// </summary>
public class HeyGenProvider : IGenerationProvider, IResumableGenerationProvider, IResultKeeper
{
    /// <summary>The name of the HTTP client used for HeyGen.</summary>
    public const string HttpClientName = "HeyGen";

    private const string DefaultAddress = "https://api.heygen.com";

    private readonly AvatarOptions objOptions;
    private readonly IAssetStorage objAssetStorage;
    private readonly IAssetRepository objAssetRepository;
    private readonly ILogger<HeyGenProvider> objLogger;
    private readonly IHttpClientFactory? objHttpClientFactory;
    private readonly ProviderAddresses? objAddresses;
    private readonly JobQueueStore? objQueueStore;
    private readonly ConcurrentDictionary<Guid, HeyGenExecution> objExecutions = new();

    /// <summary>
    /// Initialises the provider.
    /// </summary>
    /// <param name="aOptions">Avatar options carrying the HeyGen API key (empty by default).</param>
    /// <param name="aAssetStorage">Local object store receiving the output binary.</param>
    /// <param name="aAssetRepository">Asset metadata persistence.</param>
    /// <param name="aLogger">Structured logger (never logs the API key).</param>
    /// <param name="aHttpClientFactory">Factory of the HTTP client for HeyGen (a plain client when null).</param>
    /// <param name="aAddresses">The provider addresses (HeyGen's public address when null).</param>
    /// <param name="aQueueStore">Where the video's number is kept as soon as HeyGen gives it.</param>
    public HeyGenProvider(
        AvatarOptions aOptions,
        IAssetStorage aAssetStorage,
        IAssetRepository aAssetRepository,
        ILogger<HeyGenProvider> aLogger,
        IHttpClientFactory? aHttpClientFactory = null,
        ProviderAddresses? aAddresses = null,
        JobQueueStore? aQueueStore = null)
    {
        objQueueStore = aQueueStore;
        objHttpClientFactory = aHttpClientFactory;
        objAddresses = aAddresses;
        objOptions = aOptions;
        objAssetStorage = aAssetStorage;
        objAssetRepository = aAssetRepository;
        objLogger = aLogger;
    }

    /// <inheritdoc />
    public bool Supports(GenerationTaskType aTask, RegistryModel aModel)
        => aModel.ProviderKind == ProviderKind.HeyGen;

    /// <inheritdoc />
    public Task<Guid> SubmitAsync(GenerationJob aJob, CancellationToken aCancellationToken)
    {
        var vExecution = new HeyGenExecution(aJob);
        objExecutions[aJob.JobId] = vExecution;

        if (!objOptions.HeyGenConfigured)
        {
            // Graceful degrade: no crash — the job fails with an actionable remediation (FN-037).
            vExecution.Status = new JobStatus(
                JobState.Failed, 0, null,
                AvatarOptions.HeyGenNotConfiguredMessage,
                "Connect HeyGen on Registry and Providers with your HeyGen key.") { NothingOrdered = true };
            objLogger.LogWarning("HeyGen job {JobId} rejected: provider not configured", aJob.JobId);
            return Task.FromResult(aJob.JobId);
        }

        _ = Task.Run(() => RunAsync(vExecution), CancellationToken.None);
        return Task.FromResult(aJob.JobId);
    }

    /// <inheritdoc />
    public string? GetProviderRef(Guid aJobId) => objExecutions.TryGetValue(aJobId, out var vExecution) ? vExecution.VideoId : null;

    /// <inheritdoc />
    public Task<bool> ResumeAsync(GenerationJob aJob, string aProviderRef, CancellationToken aCancellationToken)
    {
        if (!objOptions.HeyGenConfigured || string.IsNullOrWhiteSpace(aProviderRef))
        {
            return Task.FromResult(false);
        }

        var vExecution = new HeyGenExecution(aJob) { VideoId = aProviderRef, Status = new JobStatus(JobState.Running, 25, null, null, null) };
        objExecutions[aJob.JobId] = vExecution;
        _ = Task.Run(() => RunAsync(vExecution), CancellationToken.None);
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public bool HasUnsaved(Guid aJobId) => objExecutions.TryGetValue(aJobId, out var vExecution) && vExecution is { Held: not null, Result: null, Status.State: JobState.Failed };

    /// <inheritdoc />
    public bool HasArrived(Guid aJobId) => objExecutions.TryGetValue(aJobId, out var vExecution) && vExecution.IsDone;

    /// <inheritdoc />
    public void LetGo(Guid aJobId)
    {
        if (objExecutions.TryGetValue(aJobId, out var vExecution))
        {
            vExecution.Held = null;
        }
    }

    /// <summary>Stores the clip that has arrived. Until that works the bytes stay in memory, and each look tries it again.</summary>
    private async Task SaveHeldAsync(HeyGenExecution aExecution)
    {
        try
        {
            aExecution.Result = await PersistAssetAsync(aExecution.Job, aExecution.Held!).ConfigureAwait(false);
            aExecution.Held = null;
            aExecution.Status = new JobStatus(JobState.Succeeded, 100, TimeSpan.Zero, null, null);
        }
        catch (Exception vException)
        {
            Fail(aExecution, $"The result is here but could not be saved: {vException.Message}", "TrStudio keeps the result and tries to save it again while it is open. Check the free space on the disk.");
        }
    }

    /// <inheritdoc />
    public async Task<JobStatus> GetStatusAsync(Guid aJobId, CancellationToken aCancellationToken)
    {
        if (!objExecutions.TryGetValue(aJobId, out var vExecution))
        {
            throw new InvalidOperationException($"Job '{aJobId}' was not submitted to this provider instance.");
        }

        if (HasUnsaved(aJobId))
        {
            await SaveHeldAsync(vExecution).ConfigureAwait(false);
        }

        return vExecution.Status;
    }

    /// <inheritdoc />
    public Task<AssetReference> GetResultAsync(Guid aJobId, CancellationToken aCancellationToken)
    {
        if (!objExecutions.TryGetValue(aJobId, out var vExecution) || vExecution.Result is null)
        {
            throw new InvalidOperationException($"Job '{aJobId}' has not completed successfully.");
        }

        return Task.FromResult(vExecution.Result);
    }

    /// <inheritdoc />
    public Task<decimal> EstimateCostAsync(GenerationJob aJob, CancellationToken aCancellationToken)
        => Task.FromResult(0m); // The orchestrator prices HeyGen jobs through the registry cost block.

    private async Task RunAsync(HeyGenExecution aExecution)
    {
        try
        {
            using var vClient = objHttpClientFactory?.CreateClient(HttpClientName) ?? new HttpClient();
            var vBase = (objAddresses?.For("heygen") ?? DefaultAddress).TrimEnd('/');
            if (aExecution.VideoId is null && !await OrderAsync(vClient, vBase, aExecution).ConfigureAwait(false))
            {
                return;
            }

            aExecution.Status = new JobStatus(JobState.Running, 25, null, null, null);
            var (vUrl, vError) = await WaitForVideoAsync(vClient, vBase, aExecution.VideoId!, aExecution).ConfigureAwait(false);
            if (vUrl is null)
            {
                Fail(aExecution, vError ?? "HeyGen did not finish the video.", null);
                return;
            }

            // The file is on HeyGen's storage, so it is fetched without the key.
            aExecution.IsDone = true;
            using var vDownload = objHttpClientFactory?.CreateClient(HttpClientName + "Download") ?? new HttpClient();
            var vBytes = await vDownload.GetByteArrayAsync(vUrl).ConfigureAwait(false);
            if (vBytes.Length == 0)
            {
                Fail(aExecution, "HeyGen gave back an empty video file.", null);
                return;
            }

            aExecution.Held = vBytes;
            await SaveHeldAsync(aExecution).ConfigureAwait(false);
        }
        catch (Exception vException)
        {
            objLogger.LogError("HeyGenProvider execution failed for job {JobId}: {Type}", aExecution.Job.JobId, vException.GetType().Name);
            Fail(aExecution, "HeyGen could not be reached or did not answer as expected. Check your connection and the HeyGen key, then render again.", null);
        }
    }

    /// <summary>Places the order: the one request that costs money. Afterwards the clip has its number.</summary>
    /// <returns>Whether HeyGen took it; otherwise the reason is written.</returns>
    private async Task<bool> OrderAsync(HttpClient aClient, string aBase, HeyGenExecution aExecution)
    {
        var vSpec = ReadSpec(aExecution.Job.ParamsJson);
        if (string.IsNullOrWhiteSpace(vSpec.Script))
        {
            Fail(aExecution, "There is no script to send to HeyGen. Write the narration, then render again.", "Write a script on Avatar studio.");
            return false;
        }

        var vAvatarId = string.IsNullOrWhiteSpace(objOptions.HeyGenAvatarId)
            ? await FirstIdAsync(aClient, aBase + "/v2/avatars", "avatars", "avatar_id").ConfigureAwait(false)
            : objOptions.HeyGenAvatarId;
        var vVoiceId = string.IsNullOrWhiteSpace(objOptions.HeyGenVoiceId)
            ? await FirstIdAsync(aClient, aBase + "/v2/voices", "voices", "voice_id").ConfigureAwait(false)
            : objOptions.HeyGenVoiceId;
        if (string.IsNullOrWhiteSpace(vAvatarId) || string.IsNullOrWhiteSpace(vVoiceId))
        {
            Fail(aExecution, "HeyGen did not give back an avatar or a voice to use. Check the HeyGen key on Registry and Providers, then render again.", null);
            return false;
        }

        aExecution.Status = new JobStatus(JobState.Running, 10, null, null, null);
        aExecution.IsSent = true;
        (aExecution.VideoId, var vIsRefused) = await CreateVideoAsync(aClient, aBase, vAvatarId!, vVoiceId!, vSpec).ConfigureAwait(false);
        if (aExecution.VideoId is null)
        {
            aExecution.IsSent = !vIsRefused;
            Fail(aExecution, "HeyGen did not accept the video. Check the HeyGen key and your HeyGen balance, then render again.", null);
            return false;
        }

        try
        {
            // Before anything else: when the app is closed now, this number is the only way to the video that was ordered.
            await (objQueueStore?.KeepProviderRefAsync(aExecution.Job, aExecution.VideoId) ?? Task.CompletedTask).ConfigureAwait(false);
        }
        catch (Exception vException)
        {
            objLogger.LogWarning("HeyGen's number for job {JobId} could not be kept just now: {Type}", aExecution.Job.JobId, vException.GetType().Name);
        }

        return true;
    }

    private static void Fail(HeyGenExecution aExecution, string aMessage, string? aHint)
        => aExecution.Status = new JobStatus(JobState.Failed, aExecution.Status.Progress, null, aMessage, aHint) { NothingOrdered = aExecution.VideoId is null && !aExecution.IsSent, IsMade = aExecution.IsDone };

    private HttpRequestMessage Request(HttpMethod aMethod, string aUrl)
    {
        var vRequest = new HttpRequestMessage(aMethod, aUrl);
        vRequest.Headers.Add("X-Api-Key", objOptions.HeyGenApiKey);
        vRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return vRequest;
    }

    /// <summary>The first id of a HeyGen list answer (<c>data.{aListName}[0].{aIdName}</c>), or null.</summary>
    private async Task<string?> FirstIdAsync(HttpClient aClient, string aUrl, string aListName, string aIdName)
    {
        using var vResponse = await aClient.SendAsync(Request(HttpMethod.Get, aUrl)).ConfigureAwait(false);
        if (!vResponse.IsSuccessStatusCode)
        {
            return null;
        }

        using var vDocument = JsonDocument.Parse(await vResponse.Content.ReadAsStringAsync().ConfigureAwait(false));
        if (vDocument.RootElement.TryGetProperty("data", out var vData)
            && vData.ValueKind == JsonValueKind.Object
            && vData.TryGetProperty(aListName, out var vList)
            && vList.ValueKind == JsonValueKind.Array)
        {
            foreach (var vItem in vList.EnumerateArray())
            {
                if (vItem.TryGetProperty(aIdName, out var vId) && vId.ValueKind == JsonValueKind.String)
                {
                    return vId.GetString();
                }
            }
        }

        return null;
    }

    /// <summary>Creates the video (<c>POST /v2/video/generate</c>); returns <c>data.video_id</c> or null, and whether HeyGen surely took no order.</summary>
    private async Task<(string? VideoId, bool IsRefused)> CreateVideoAsync(HttpClient aClient, string aBase, string aAvatarId, string aVoiceId, HeyGenSpec aSpec)
    {
        var vBody = JsonSerializer.Serialize(new
        {
            video_inputs = new[]
            {
                new
                {
                    character = new { type = "avatar", avatar_id = aAvatarId, avatar_style = "normal" },
                    voice = new { type = "text", input_text = aSpec.Script, voice_id = aVoiceId }
                }
            },
            dimension = new { width = aSpec.Width, height = aSpec.Height }
        });
        using var vRequest = Request(HttpMethod.Post, aBase + "/v2/video/generate");
        vRequest.Content = new StringContent(vBody, Encoding.UTF8, "application/json");
        HttpResponseMessage vResponse;
        try
        {
            vResponse = await aClient.SendAsync(vRequest).ConfigureAwait(false);
        }
        catch (HttpRequestException vException) when (PaidOrder.IsNotTaken(vException.HttpRequestError, null))
        {
            return (null, true);
        }

        using (vResponse)
        {
            if (!vResponse.IsSuccessStatusCode)
            {
                return (null, PaidOrder.IsNotTaken(null, (int)vResponse.StatusCode));
            }

            using var vDocument = JsonDocument.Parse(await vResponse.Content.ReadAsStringAsync().ConfigureAwait(false));
            return (vDocument.RootElement.TryGetProperty("data", out var vData)
                && vData.ValueKind == JsonValueKind.Object
                && vData.TryGetProperty("video_id", out var vId)
                && vId.ValueKind == JsonValueKind.String
                    ? vId.GetString()
                    : null, false);
        }
    }

    /// <summary>Follows <c>GET /v1/video_status.get</c> until completed (video_url) or failed (error).</summary>
    private async Task<(string? Url, string? Error)> WaitForVideoAsync(HttpClient aClient, string aBase, string aVideoId, HeyGenExecution aExecution)
    {
        var vUntil = DateTime.UtcNow + objOptions.HeyGenMaxWait;
        var vLook = 0;
        while (DateTime.UtcNow < vUntil)
        {
            using var vResponse = await aClient.SendAsync(
                Request(HttpMethod.Get, $"{aBase}/v1/video_status.get?video_id={Uri.EscapeDataString(aVideoId)}")).ConfigureAwait(false);
            if (!vResponse.IsSuccessStatusCode)
            {
                return (null, "HeyGen did not answer when asked how the video was going.");
            }

            using var vDocument = JsonDocument.Parse(await vResponse.Content.ReadAsStringAsync().ConfigureAwait(false));
            if (vDocument.RootElement.TryGetProperty("data", out var vData) && vData.ValueKind == JsonValueKind.Object)
            {
                var vStatus = vData.TryGetProperty("status", out var vStatusElement) && vStatusElement.ValueKind == JsonValueKind.String
                    ? vStatusElement.GetString()
                    : null;
                if (string.Equals(vStatus, "completed", StringComparison.OrdinalIgnoreCase))
                {
                    var vUrl = vData.TryGetProperty("video_url", out var vUrlElement) && vUrlElement.ValueKind == JsonValueKind.String
                        ? vUrlElement.GetString()
                        : null;
                    return string.IsNullOrWhiteSpace(vUrl) ? (null, "HeyGen finished but gave no video address.") : (vUrl, null);
                }

                if (string.Equals(vStatus, "failed", StringComparison.OrdinalIgnoreCase))
                {
                    var vError = vData.TryGetProperty("error", out var vErrorElement) && vErrorElement.ValueKind != JsonValueKind.Null
                        ? (vErrorElement.ValueKind == JsonValueKind.String ? vErrorElement.GetString() : vErrorElement.ToString())
                        : null;
                    return (null, string.IsNullOrWhiteSpace(vError) ? "HeyGen could not make the video." : "HeyGen could not make the video: " + vError);
                }
            }

            vLook++;
            aExecution.Status = new JobStatus(JobState.Running, Math.Min(90, 25 + (vLook * 5)), null, null, null);
            await Task.Delay(objOptions.HeyGenPollInterval).ConfigureAwait(false);
        }

        return (null, "HeyGen took too long to make the video.");
    }

    private static HeyGenSpec ReadSpec(string aParamsJson)
    {
        var vScript = string.Empty;
        var vAspect = "9:16";
        try
        {
            using var vDocument = JsonDocument.Parse(string.IsNullOrWhiteSpace(aParamsJson) ? "{}" : aParamsJson);
            if (vDocument.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var vProperty in vDocument.RootElement.EnumerateObject())
                {
                    if (vProperty.NameEquals("script") && vProperty.Value.ValueKind == JsonValueKind.String)
                    {
                        vScript = vProperty.Value.GetString() ?? string.Empty;
                    }
                    else if (vProperty.NameEquals("aspect") && vProperty.Value.ValueKind == JsonValueKind.String)
                    {
                        vAspect = vProperty.Value.GetString() ?? vAspect;
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Unreadable settings: the missing-script message is shown.
        }

        return vAspect switch
        {
            "16:9" => new HeyGenSpec(vScript, 1280, 720),
            "1:1" => new HeyGenSpec(vScript, 720, 720),
            _ => new HeyGenSpec(vScript, 720, 1280)
        };
    }

    private sealed record HeyGenSpec(string Script, int Width, int Height);

    private async Task<AssetReference> PersistAssetAsync(GenerationJob aJob, byte[] aBytes)
    {
        var vUserFolder = SanitizeForPath(aJob.UserId);
        var vStoragePath = await JobOutput.SaveAsync(objAssetStorage, Path.Combine(vUserFolder, "avatar", JobOutput.FileName(aJob, ".mp4")), () => Task.FromResult(aBytes), CancellationToken.None).ConfigureAwait(false);

        var vAsset = new GeneratedAsset
        {
            AssetId = JobOutput.AssetId(vStoragePath),
            JobId = aJob.JobId,
            UserId = aJob.UserId,
            ProjectId = aJob.ProjectId,
            Kind = "video",
            StoragePath = vStoragePath,
            ThumbnailPath = null,
            Width = null,
            Height = null,
            SeedUsed = aJob.SeedUsed,
            ParamsJson = aJob.ParamsJson,
            ModelId = aJob.ModelId,
            ProvenanceJson = JsonSerializer.Serialize(new
            {
                Generator = "HeyGen",
                ModelId = aJob.ModelId,
                JobId = aJob.JobId,
                CreatedUtc = DateTime.UtcNow
            }),
            CreatedUtc = DateTime.UtcNow
        };

        await objAssetRepository.InsertAsync(vAsset).ConfigureAwait(false);
        return new AssetReference(vAsset.AssetId, vAsset.StoragePath, vAsset.Kind);
    }

    private static string SanitizeForPath(string aUserId)
    {
        var vInvalid = Path.GetInvalidFileNameChars();
        var vClean = new string(aUserId.Select(aChar => vInvalid.Contains(aChar) ? '_' : aChar).ToArray());
        return string.IsNullOrWhiteSpace(vClean) ? "unknown" : vClean;
    }

    /// <summary>Mutable in-memory execution record for one submitted HeyGen job.</summary>
    private sealed class HeyGenExecution(GenerationJob aJob)
    {
        public GenerationJob Job { get; } = aJob;
        public string? VideoId { get; set; }
        public bool IsSent { get; set; }
        public bool IsDone { get; set; }
        public byte[]? Held { get; set; }
        public JobStatus Status { get; set; } = new(JobState.Running, 0, null, null, null);
        public AssetReference? Result { get; set; }
    }
}
