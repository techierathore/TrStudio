using System.Buffers.Binary;
using System.Text;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>TEST ONLY: tiny real files: a PNG, and an MP4 that is only its head, with a size, a length and a sound track or none.</summary>
internal static class TinyMedia
{
    public static byte[] Png(int aWidth, int aHeight, byte aShade = 90)
    {
        using var vPicture = new Image<Rgba32>(aWidth, aHeight, new Rgba32(aShade, 120, 200, 255));
        using var vStream = new MemoryStream();
        vPicture.SaveAsPng(vStream);
        return vStream.ToArray();
    }

    public static byte[] Mp4(int aWidth, int aHeight, double aSeconds, bool aWithSound)
    {
        var vHead = new byte[100];
        BinaryPrimitives.WriteUInt32BigEndian(vHead.AsSpan(12), 1000);
        BinaryPrimitives.WriteUInt32BigEndian(vHead.AsSpan(16), (uint)(aSeconds * 1000));
        var vTrack = new byte[84];
        BinaryPrimitives.WriteUInt32BigEndian(vTrack.AsSpan(76), (uint)aWidth << 16);
        BinaryPrimitives.WriteUInt32BigEndian(vTrack.AsSpan(80), (uint)aHeight << 16);
        var vPicture = Box("trak", [.. Box("tkhd", vTrack), .. Box("mdia", Handler("vide"))]);
        var vSound = aWithSound ? Box("trak", [.. Box("tkhd", new byte[84]), .. Box("mdia", Handler("soun"))]) : [];
        return [.. Box("ftyp", "isom0000isom"u8.ToArray()), .. Box("moov", [.. Box("mvhd", vHead), .. vPicture, .. vSound]), .. Box("mdat", new byte[64])];
    }

    /// <summary>One second of quiet as a WAV.</summary>
    public static byte[] Wav(double aSeconds)
    {
        var vData = (int)(aSeconds * 16000) * 2;
        using var vStream = new MemoryStream();
        using var vWriter = new BinaryWriter(vStream);
        vWriter.Write("RIFF"u8);
        vWriter.Write(36 + vData);
        vWriter.Write("WAVEfmt "u8);
        vWriter.Write(16);
        vWriter.Write((short)1);
        vWriter.Write((short)1);
        vWriter.Write(16000);
        vWriter.Write(32000);
        vWriter.Write((short)2);
        vWriter.Write((short)16);
        vWriter.Write("data"u8);
        vWriter.Write(vData);
        vWriter.Write(new byte[vData]);
        return vStream.ToArray();
    }

    private static byte[] Handler(string aKind) => Box("hdlr", [.. new byte[8], .. Encoding.ASCII.GetBytes(aKind), .. new byte[13]]);

    private static byte[] Box(string aType, byte[] aBody)
    {
        var vBox = new byte[8 + aBody.Length];
        BinaryPrimitives.WriteUInt32BigEndian(vBox, (uint)vBox.Length);
        Encoding.ASCII.GetBytes(aType).CopyTo(vBox, 4);
        aBody.CopyTo(vBox, 8);
        return vBox;
    }
}

/// <summary>TEST ONLY: an engine that loads nothing and writes a tiny real file. It counts how many of its pieces of work run at once.</summary>
internal sealed class TinyEngine : ILocalStudioEngine
{
    private int intRunning;

    public string Engine => "tiny-engine";

    public List<LocalStudioWork> Works { get; } = [];

    public int MostAtOnce { get; private set; }

    public TaskCompletionSource? Hold { get; set; }

    /// <summary>When true the engine does not stop when asked, as a native picture engine.</summary>
    public bool FinishesAnyway { get; set; }

    public string? Fails { get; set; }

    public bool ForgetsSilence { get; set; }

    public bool MakesNothing { get; set; }

    public Dictionary<string, StudioModelTask[]> Tasks { get; } = [];

    public IReadOnlyList<StudioModelTask> TasksFor(StudioModelVersion aVersion, string? aLinkSource) => Tasks.GetValueOrDefault(aVersion.ModelId, []);

    public Func<StudioModelVersion, StudioModelVersion, bool> Takes { get; set; } = static (_, _) => false;

    public bool TakesAdapter(StudioModelVersion aVersion, StudioModelVersion aAdapter) => Takes(aVersion, aAdapter);

    public (StudioGenerationSettings Settings, IReadOnlyList<StudioSettingDifference> Differences) Settle(GenerationTaskType aTask, StudioGenerationSettings aSettings) =>
        aSettings.Seconds is 5 ? (aSettings with { Seconds = 5.04 }, [new("Seconds", "5", "5.04", "The engine makes whole steps of frames.")]) : (aSettings, []);

    public async Task<LocalStudioMade> MakeAsync(LocalStudioWork aWork, IProgress<LocalStudioStep> aProgress, CancellationToken aCancellationToken)
    {
        lock (Works)
        {
            Works.Add(aWork);
            MostAtOnce = Math.Max(MostAtOnce, ++intRunning);
        }

        try
        {
            aProgress.Report(new LocalStudioStep("Making it: step 1 of 2.", 50));
            var vHalf = aWork.OutputBase + Ending(aWork);
            await File.WriteAllTextAsync(vHalf, "half", CancellationToken.None);
            if (Hold is { } vHold)
            {
                await (FinishesAnyway ? vHold.Task : vHold.Task.WaitAsync(aCancellationToken));
            }

            if (Fails is { } vWhy)
            {
                throw new InvalidOperationException(vWhy);
            }

            if (MakesNothing)
            {
                File.Delete(vHalf);
                return new LocalStudioMade(vHalf);
            }

            var vSettings = aWork.Settings;
            await File.WriteAllBytesAsync(vHalf, Ending(aWork) switch
            {
                ".png" => TinyMedia.Png(vSettings.Width ?? 64, vSettings.Height ?? 64),
                ".mp4" => TinyMedia.Mp4(vSettings.Width ?? 64, vSettings.Height ?? 96, vSettings.Seconds ?? 2, ForgetsSilence || vSettings.WithSound != false),
                ".wav" => TinyMedia.Wav(vSettings.Seconds ?? 2),
                ".safetensors" => LocalModelLibraryTests.Safetensors(300 + Works.Count),
                _ => [.. "glTF"u8, 2, 0, 0, 0, 12, 0, 0, 0],
            }, CancellationToken.None);
            return new LocalStudioMade(vHalf)
            {
                Adapter = aWork.Task != GenerationTaskType.AdapterTraining ? null : new LocalModelDefinition
                {
                    ModelId = "my-adapter", ModelName = "My adapter", VersionName = "Made here", Kind = StudioModelKind.Adapter, Format = "safetensors",
                    Files = [new LocalModelFile { Role = "adapter", FileName = "adapter.safetensors" }],
                },
            };
        }
        finally
        {
            lock (Works)
            {
                intRunning--;
            }
        }
    }

    private static string Ending(LocalStudioWork aWork) => aWork.Task switch
    {
        GenerationTaskType.ImageToVideo or GenerationTaskType.TextToVideo or GenerationTaskType.LipSync => ".mp4",
        GenerationTaskType.Upscale when aWork.Inputs.Any(aInput => aInput.Role == StudioReferenceRole.SourceClip) => ".mp4",
        GenerationTaskType.TextToMusic => ".wav",
        GenerationTaskType.ImageToThreeD => ".glb",
        GenerationTaskType.AdapterTraining => ".safetensors",
        _ => ".png",
    };
}

/// <summary>TEST ONLY: the library's assets in memory.</summary>
internal sealed class MemoryAssets : IAssetRepository
{
    public Dictionary<Guid, GeneratedAsset> All { get; } = [];

    public Guid Add(string aUserId, string aFolder, string aName, byte[] aBytes, string aKind = "image", string aModelId = "made-here")
    {
        Directory.CreateDirectory(aFolder);
        var vPath = Path.Combine(aFolder, aName);
        File.WriteAllBytes(vPath, aBytes);
        var vAsset = new GeneratedAsset { AssetId = Guid.NewGuid(), UserId = aUserId, Kind = aKind, StoragePath = vPath, ModelId = aModelId };
        All[vAsset.AssetId] = vAsset;
        return vAsset.AssetId;
    }

    public Task InsertAsync(GeneratedAsset aAsset, CancellationToken aCancellationToken = default)
    {
        All.Add(aAsset.AssetId, aAsset);
        return Task.CompletedTask;
    }

    public Task<GeneratedAsset?> GetAsync(Guid aAssetId, string aUserId, CancellationToken aCancellationToken = default) =>
        Task.FromResult(All.TryGetValue(aAssetId, out var vAsset) && vAsset.UserId == aUserId ? vAsset : null);

    public Task<PagedResult<GeneratedAsset>> ListAsync(AssetFilterRequest aFilter, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<GeneratedAsset>> ListByJobAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default) =>
        Task.FromResult<IReadOnlyList<GeneratedAsset>>([.. All.Values.Where(aAsset => aAsset.JobId == aJobId && aAsset.UserId == aUserId)]);

    public Task DeleteAsync(Guid aAssetId, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

    public Task UpdateProvenanceAsync(Guid aAssetId, string aUserId, string aProvenanceJson, CancellationToken aCancellationToken = default) => throw new NotSupportedException();
}
