using System.Text.Json;
using TrStudio.Engine.Domain.Image;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Entities;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>
/// Reads the creator's own pictures to send to ComfyUI and stores what ComfyUI made as generated assets, the way the Venice
/// provider does: through <see cref="IAssetStorage"/> and an asset row. Every read is owner-scoped (BRD-81).
/// </summary>
public class ComfyAssetIo
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".webm", ".mov", ".mkv", ".avi", ".m4v" };
    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase) { ".wav", ".mp3", ".flac", ".ogg", ".m4a", ".opus" };

    private readonly IAssetRepository objAssetRepository;
    private readonly IAssetStorage objAssetStorage;
    private readonly IImageProcessor objImageProcessor;

    /// <summary>Creates the reader and writer.</summary>
    /// <param name="aAssetRepository">Asset metadata (owner-scoped).</param>
    /// <param name="aAssetStorage">The local object store.</param>
    /// <param name="aImageProcessor">Reads a stored picture's size.</param>
    public ComfyAssetIo(IAssetRepository aAssetRepository, IAssetStorage aAssetStorage, IImageProcessor aImageProcessor)
    {
        objAssetRepository = aAssetRepository;
        objAssetStorage = aAssetStorage;
        objImageProcessor = aImageProcessor;
    }

    /// <summary>The kind of an output file: <c>video</c>, <c>audio</c> or <c>image</c>, by its extension (an animated output of an unknown extension counts as video).</summary>
    /// <param name="aFile">The output file.</param>
    /// <returns>The kind.</returns>
    public static string KindOf(ComfyOutputFile aFile)
    {
        var vExtension = Path.GetExtension(aFile.FileName);
        if (VideoExtensions.Contains(vExtension) || aFile.Section == "videos")
        {
            return "video";
        }

        if (AudioExtensions.Contains(vExtension) || aFile.Section == "audio")
        {
            return "audio";
        }

        return aFile.Animated && string.IsNullOrEmpty(vExtension) ? "video" : "image";
    }

    /// <summary>Loads one of the creator's own pictures.</summary>
    /// <param name="aAssetId">The asset id.</param>
    /// <param name="aUserId">The owner.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The bytes and the name to upload them under.</returns>
    public async Task<(byte[] Bytes, string FileName)> LoadInputAsync(Guid aAssetId, string aUserId, CancellationToken aCancellationToken)
    {
        var vAsset = await objAssetRepository.GetAsync(aAssetId, aUserId, aCancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"The input picture '{aAssetId}' was not found for this user.");
        if (!File.Exists(vAsset.StoragePath))
        {
            throw new InvalidOperationException("An input picture's file is missing from storage.");
        }

        var vExtension = Path.GetExtension(vAsset.StoragePath);
        return (await File.ReadAllBytesAsync(vAsset.StoragePath, aCancellationToken).ConfigureAwait(false), $"trstudio-{aAssetId:N}{(string.IsNullOrEmpty(vExtension) ? ".png" : vExtension)}");
    }

    /// <summary>Stores one output and inserts its asset row.</summary>
    /// <param name="aJob">The job.</param>
    /// <param name="aBytes">The file's bytes.</param>
    /// <param name="aFile">The output as ComfyUI named it.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The asset reference (kind <c>image</c>, <c>video</c> or <c>audio</c>).</returns>
    public async Task<AssetReference> SaveAsync(GenerationJob aJob, byte[] aBytes, ComfyOutputFile aFile, CancellationToken aCancellationToken)
    {
        var vKind = KindOf(aFile);
        var vExtension = Path.GetExtension(aFile.FileName).ToLowerInvariant();
        if (string.IsNullOrEmpty(vExtension))
        {
            vExtension = vKind == "video" ? ".mp4" : vKind == "audio" ? ".wav" : ".png";
        }

        var vAssetId = Guid.NewGuid();
        var vFolder = SanitizeForPath(aJob.UserId);
        var vPath = await objAssetStorage.SaveAsync(Path.Combine(vFolder, "comfyui", $"{aJob.JobId}-{vAssetId:N}{vExtension}"), aBytes, aCancellationToken).ConfigureAwait(false);

        int? vWidth = null;
        int? vHeight = null;
        if (vKind == "image")
        {
            try
            {
                (vWidth, vHeight) = objImageProcessor.Probe(aBytes);
            }
            catch (Exception)
            {
                // A picture ImageSharp cannot read still gets stored; only its size is unknown.
            }
        }

        var vAsset = new GeneratedAsset
        {
            AssetId = vAssetId,
            JobId = aJob.JobId,
            UserId = aJob.UserId,
            ProjectId = aJob.ProjectId,
            Kind = vKind,
            StoragePath = vPath,
            ThumbnailPath = vKind == "image" ? vPath : null,
            Width = vWidth,
            Height = vHeight,
            SeedUsed = aJob.SeedUsed,
            ParamsJson = aJob.ParamsJson,
            ModelId = aJob.ModelId,
            ProvenanceJson = JsonSerializer.Serialize(new { Generator = "TrStudio ComfyUiProvider", Provider = "ComfyUI", aJob.ModelId, aJob.JobId, CreatedUtc = DateTime.UtcNow }),
            CreatedUtc = DateTime.UtcNow
        };
        await objAssetRepository.InsertAsync(vAsset, aCancellationToken).ConfigureAwait(false);
        return new AssetReference(vAsset.AssetId, vAsset.StoragePath, vAsset.Kind);
    }

    private static string SanitizeForPath(string aUserId)
    {
        var vInvalid = Path.GetInvalidFileNameChars();
        var vClean = new string(aUserId.Select(aChar => vInvalid.Contains(aChar) ? '_' : aChar).ToArray());
        return string.IsNullOrWhiteSpace(vClean) ? "unknown" : vClean;
    }
}
