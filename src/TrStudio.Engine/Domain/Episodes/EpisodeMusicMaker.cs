using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Entities;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>Whether the ACE-Step model is in the ComfyUI TrStudio talks to (REQ-UI-188).</summary>
/// <param name="Present">True when ComfyUI has the nodes and the model file.</param>
/// <param name="Checkpoint">The model file's name, or empty.</param>
/// <param name="Note">A plain sentence for the screen.</param>
public sealed record MusicModelState(bool Present, string Checkpoint, string Note);

/// <summary>
/// Makes the one instrumental tune that plays under a whole episode (REQ-UI-188, BRD-307): the ACE-Step 1.5 model in ComfyUI,
/// on the ComfyUI TrStudio is connected to (the address the transport resolves; nothing is written here). One tune of the
/// episode's length, kept as a step of the run (<see cref="StepKey"/>) so a stopped run that carries on keeps it.
/// </summary>
public sealed class EpisodeMusicMaker
{
    /// <summary>The step key of the tune in a run's calls.</summary>
    public const string StepKey = "music";

    /// <summary>The words that steer the tune: quiet, slow and instrumental, so speech stays clear.</summary>
    public const string Tags = "gentle warm instrumental background music for a short family story, soft piano and light strings, slow and calm, no vocals, no drums";

    /// <summary>The longest tune ACE-Step is asked for, in seconds.</summary>
    public const double MaxSeconds = 600;

    private const string EncodeNode = "TextEncodeAceStepAudio1.5";
    private const string LatentNode = "EmptyAceStep1.5LatentAudio";

    private readonly ComfyApiClient objComfy;
    private readonly IAssetRepository objAssets;
    private readonly IAssetStorage objStorage;
    private readonly IEpisodeRepository objRepository;
    private readonly ILogger<EpisodeMusicMaker> objLogger;

    /// <summary>Initialises the maker.</summary>
    /// <param name="aComfy">The ComfyUI client (its address is the chosen server's).</param>
    /// <param name="aAssets">The library of made files.</param>
    /// <param name="aStorage">Where made files are written.</param>
    /// <param name="aRepository">The episode store (the tune is a call of the run).</param>
    /// <param name="aLogger">The logger.</param>
    public EpisodeMusicMaker(ComfyApiClient aComfy, IAssetRepository aAssets, IAssetStorage aStorage, IEpisodeRepository aRepository, ILogger<EpisodeMusicMaker> aLogger)
    {
        objComfy = aComfy;
        objAssets = aAssets;
        objStorage = aStorage;
        objRepository = aRepository;
        objLogger = aLogger;
    }

    /// <summary>How often the job is looked at while ACE-Step works.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>How long ACE-Step may take before it is given up.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Reads what ComfyUI says it has (<c>/object_info</c>): the two ACE-Step 1.5 nodes and a model file named ace_step.</summary>
    /// <param name="aObjectInfoJson">The text of <c>/object_info</c>.</param>
    /// <returns>The state.</returns>
    public static MusicModelState ReadState(string aObjectInfoJson)
    {
        try
        {
            var vRoot = JsonNode.Parse(aObjectInfoJson) as JsonObject;
            var vNodes = vRoot?[EncodeNode] is not null && vRoot[LatentNode] is not null;
            var vFiles = vRoot?["CheckpointLoaderSimple"]?["input"]?["required"]?["ckpt_name"]?[0] as JsonArray;
            var vCheckpoint = vFiles?.Select(aFile => aFile?.ToString() ?? string.Empty)
                .FirstOrDefault(aFile => aFile.Contains("ace_step", StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
            if (vNodes && vCheckpoint.Length > 0)
            {
                return new MusicModelState(true, vCheckpoint, $"Music for episodes: ACE-Step is in ComfyUI ({vCheckpoint}).");
            }

            return new MusicModelState(false, string.Empty, vNodes
                ? "Music for episodes: the ACE-Step model file is not in ComfyUI's checkpoints folder. Install ace_step_1.5_turbo_aio.safetensors, or leave Music off."
                : "Music for episodes: this ComfyUI does not have the ACE-Step 1.5 nodes. Update ComfyUI, or leave Music off.");
        }
        catch (JsonException)
        {
            return new MusicModelState(false, string.Empty, "Music for episodes: ComfyUI's list of what it has could not be read.");
        }
    }

    /// <summary>Asks ComfyUI whether the ACE-Step model is there; never throws for a ComfyUI that is down.</summary>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The state, in plain words.</returns>
    public async Task<MusicModelState> ProbeAsync(CancellationToken aCancellationToken)
    {
        if (!objComfy.IsConfigured)
        {
            return new MusicModelState(false, string.Empty, "Music for episodes: connect ComfyUI first (it makes the music).");
        }

        try
        {
            return ReadState(await objComfy.GetObjectInfoAsync(aCancellationToken).ConfigureAwait(false));
        }
        catch (ComfyApiException vException)
        {
            return new MusicModelState(false, string.Empty, "Music for episodes: " + vException.Message);
        }
    }

    /// <summary>The ACE-Step 1.5 graph in ComfyUI's API form: one instrumental tune of the given length.</summary>
    /// <param name="aCheckpoint">The model file.</param>
    /// <param name="aSeconds">The tune's length.</param>
    /// <param name="aSeed">The seed.</param>
    /// <returns>The graph as JSON.</returns>
    public static string Graph(string aCheckpoint, double aSeconds, long aSeed)
    {
        var vSeconds = Math.Round(Math.Clamp(aSeconds, 5, MaxSeconds), 1);
        var vGraph = new JsonObject
        {
            ["1"] = Node("CheckpointLoaderSimple", new JsonObject { ["ckpt_name"] = aCheckpoint }),
            ["2"] = Node("ModelSamplingAuraFlow", new JsonObject { ["model"] = Link("1", 0), ["shift"] = 3 }),
            ["3"] = Node(EncodeNode, new JsonObject
            {
                ["clip"] = Link("1", 1), ["tags"] = Tags, ["lyrics"] = "[Instrumental]", ["seed"] = aSeed, ["bpm"] = 80, ["duration"] = vSeconds,
                ["timesignature"] = "4", ["language"] = "en", ["keyscale"] = "C major", ["generate_audio_codes"] = true, ["cfg_scale"] = 2,
                ["temperature"] = 0.85, ["top_p"] = 0.9, ["top_k"] = 0, ["min_p"] = 0
            }),
            ["4"] = Node("ConditioningZeroOut", new JsonObject { ["conditioning"] = Link("3", 0) }),
            ["5"] = Node(LatentNode, new JsonObject { ["seconds"] = vSeconds, ["batch_size"] = 1 }),
            ["6"] = Node("KSampler", new JsonObject
            {
                ["model"] = Link("2", 0), ["seed"] = aSeed, ["steps"] = 8, ["cfg"] = 1, ["sampler_name"] = "euler", ["scheduler"] = "simple",
                ["positive"] = Link("3", 0), ["negative"] = Link("4", 0), ["latent_image"] = Link("5", 0), ["denoise"] = 1
            }),
            ["7"] = Node("VAEDecodeAudio", new JsonObject { ["samples"] = Link("6", 0), ["vae"] = Link("1", 2) }),
            ["8"] = Node("SaveAudioMP3", new JsonObject { ["audio"] = Link("7", 0), ["filename_prefix"] = "audio/trstudio-music", ["quality"] = "V0" })
        };
        return vGraph.ToJsonString();
    }

    /// <summary>Gives the run's tune: the one kept from an earlier press when it is long enough, else makes a new one.</summary>
    /// <param name="aRun">The run.</param>
    /// <param name="aCalls">The run's calls so far (the new call is added to it).</param>
    /// <param name="aSeconds">The length the episode needs.</param>
    /// <param name="aCancellationToken">Token to stop.</param>
    /// <returns>The tune's file and a plain note (null when all went well); the file is null when no tune could be made.</returns>
    public async Task<(string? Path, string? Note)> EnsureAsync(EpisodeRun aRun, List<EpisodeCall> aCalls, double aSeconds, CancellationToken aCancellationToken)
    {
        var vKept = aCalls.Where(aCall => aCall.StepKey == StepKey && aCall.AssetId is not null).OrderBy(aCall => aCall.CallIndex).LastOrDefault();
        if (vKept?.AssetId is { } vKeptId && (double)(vKept.AudioSeconds ?? 0m) >= aSeconds - 0.5
            && await objAssets.GetAsync(vKeptId, aRun.UserId, aCancellationToken).ConfigureAwait(false) is { } vAsset && File.Exists(vAsset.StoragePath))
        {
            return (vAsset.StoragePath, null);
        }

        var vState = await ProbeAsync(aCancellationToken).ConfigureAwait(false);
        if (!vState.Present)
        {
            return (null, "no music: " + vState.Note);
        }

        var vWanted = Math.Min(Math.Ceiling(aSeconds) + 2, MaxSeconds);
        var vCall = new EpisodeCall
        {
            EpisodeRunId = aRun.EpisodeRunId,
            UserId = aRun.UserId,
            JobId = Guid.Empty,
            Kind = "music",
            Attempt = aCalls.Count(aCall => aCall.StepKey == StepKey) + 1,
            Label = string.Create(CultureInfo.InvariantCulture, $"Music, {vWanted:0} seconds"),
            StepKey = StepKey,
            ModelId = "ACE-Step 1.5 (ComfyUI)",
            SentUtc = DateTime.UtcNow,
            Outcome = "working",
            CreatedUtc = DateTime.UtcNow
        };
        await objRepository.AddCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
        aCalls.Add(vCall);
        try
        {
            var vBytes = await RunAsync(vState.Checkpoint, vWanted, Domain.Episodes.LocalEpisodePlan.StableSeed(aRun.SeriesKey + "|music"), aCancellationToken).ConfigureAwait(false);
            var vAssetId = Guid.NewGuid();
            var vPath = await objStorage.SaveAsync(System.IO.Path.Combine(SafeFolder(aRun.UserId), "episodes", $"{vAssetId:N}.mp3"), vBytes, aCancellationToken).ConfigureAwait(false);
            await objAssets.InsertAsync(new GeneratedAsset
            {
                AssetId = vAssetId,
                JobId = Guid.Empty,
                UserId = aRun.UserId,
                Kind = "audio",
                StoragePath = vPath,
                SeedUsed = 0,
                ParamsJson = JsonSerializer.Serialize(new { tags = Tags, seconds = vWanted, model = vState.Checkpoint }),
                ModelId = vCall.ModelId ?? string.Empty,
                ProvenanceJson = JsonSerializer.Serialize(new { Generator = "TrStudio Make episode", Source = "ACE-Step in ComfyUI", AudioSeconds = vWanted, CreatedUtc = DateTime.UtcNow }),
                CreatedUtc = DateTime.UtcNow
            }, CancellationToken.None).ConfigureAwait(false);
            vCall.AssetId = vAssetId;
            vCall.AudioSeconds = (decimal)vWanted;
            vCall.ReceivedUtc = DateTime.UtcNow;
            vCall.DurationMs = (long)(vCall.ReceivedUtc.Value - vCall.SentUtc!.Value).TotalMilliseconds;
            vCall.Outcome = "succeeded";
            await objRepository.UpdateCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
            return (vPath, null);
        }
        catch (OperationCanceledException)
        {
            vCall.ReceivedUtc = DateTime.UtcNow;
            vCall.Outcome = "cancelled";
            await objRepository.UpdateCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        catch (Exception vException) when (vException is ComfyApiException or InvalidOperationException or TimeoutException)
        {
            objLogger.LogWarning(vException, "The music could not be made");
            vCall.ReceivedUtc = DateTime.UtcNow;
            vCall.DurationMs = (long)(vCall.ReceivedUtc.Value - vCall.SentUtc!.Value).TotalMilliseconds;
            vCall.Outcome = "failed";
            vCall.Note = vException.Message;
            await objRepository.UpdateCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
            return (null, "no music: " + vException.Message);
        }
    }

    /// <summary>The same maker on another ComfyUI.</summary>
    internal EpisodeMusicMaker On(ComfyApiClient aComfy) => new(aComfy, objAssets, objStorage, objRepository, objLogger);

    /// <summary>Makes one tune and gives its file back, outside an episode's calls (Cartoon reels, BRD-342).</summary>
    /// <param name="aSeconds">The seconds wanted.</param>
    /// <param name="aSeed">The seed.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The sound file's bytes, or null with the reason in plain words.</returns>
    public async Task<(byte[]? Tune, string? Problem)> MakeAsync(double aSeconds, long aSeed, CancellationToken aCancellationToken)
    {
        var vState = await ProbeAsync(aCancellationToken).ConfigureAwait(false);
        if (!vState.Present)
        {
            return (null, vState.Note.Replace("Music for episodes: ", string.Empty, StringComparison.Ordinal).Replace(", or leave Music off", string.Empty, StringComparison.Ordinal));
        }

        try
        {
            return (await RunAsync(vState.Checkpoint, Math.Min(Math.Ceiling(aSeconds) + 2, MaxSeconds), aSeed, aCancellationToken).ConfigureAwait(false), null);
        }
        catch (Exception vException) when (vException is ComfyApiException or InvalidOperationException or TimeoutException)
        {
            objLogger.LogWarning(vException, "The tune could not be made");
            return (null, vException.Message);
        }
    }

    private async Task<byte[]> RunAsync(string aCheckpoint, double aSeconds, long aSeed, CancellationToken aCancellationToken)
    {
        var vId = await objComfy.PostPromptAsync(Graph(aCheckpoint, aSeconds, aSeed), Guid.NewGuid().ToString("N"), aCancellationToken).ConfigureAwait(false);
        var vUntil = DateTime.UtcNow + Timeout;
        while (true)
        {
            aCancellationToken.ThrowIfCancellationRequested();
            var vResult = await objComfy.GetHistoryAsync(vId, aCancellationToken).ConfigureAwait(false);
            if (vResult is not null)
            {
                if (!vResult.Success)
                {
                    throw new InvalidOperationException(vResult.Error ?? "ComfyUI ended the music job without a result.");
                }

                var vFile = vResult.Files.FirstOrDefault(aFile => aFile.Section == "audio") ?? throw new InvalidOperationException("ComfyUI finished the music job but gave no sound file.");
                return await objComfy.DownloadAsync(vFile, aCancellationToken).ConfigureAwait(false);
            }

            if (DateTime.UtcNow > vUntil)
            {
                throw new TimeoutException("ComfyUI took too long to make the music.");
            }

            await Task.Delay(PollInterval, aCancellationToken).ConfigureAwait(false);
        }
    }

    private static JsonObject Node(string aClass, JsonObject aInputs) => new() { ["class_type"] = aClass, ["inputs"] = aInputs };

    private static JsonArray Link(string aNode, int aOutput) => new(aNode, aOutput);

    private static string SafeFolder(string aUserId)
    {
        var vInvalid = System.IO.Path.GetInvalidFileNameChars();
        var vClean = new string(aUserId.Select(aChar => vInvalid.Contains(aChar) ? '_' : aChar).ToArray());
        return string.IsNullOrWhiteSpace(vClean) ? "unknown" : vClean;
    }
}
