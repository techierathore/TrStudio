using Microsoft.Extensions.DependencyInjection;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Tests.Unit.Cartoons;

/// <summary>
/// TEST ONLY: engines for a whole film on this Mac without any model. Each job makes a tiny real file from what it was handed; each spoken line is a
/// tone of its own and the listener writes down the words of the tones it hears, so a wrong, missing or doubled line is really found.
/// </summary>
internal static class LocalFakes
{
    public const int Rate = 24000;

    /// <summary>One version, whole and checked unless the test says otherwise.</summary>
    public static StudioModelVersion Version(string aId, string aName, StudioModelKind aKind, params StudioModelTask[] aTasks) => new()
    {
        VersionId = aId, ModelId = aId, ModelName = aName, VersionName = "Test", Kind = aKind, Engine = "test", Format = "gguf", SourceRevision = "r1",
        Readiness = StudioModelReadiness.Verified, Keeper = StudioModelKeeper.TrStudio, Tasks = aTasks,
    };

    public static StudioModelVersion Picture { get; } = Version("test-picture", "Test Pictures", StudioModelKind.Picture,
        new StudioModelTask { Task = GenerationTaskType.TextToImage, TakesPrompt = true, TakesSeed = true, Settings = [Number("Width", 16, 4096), Number("Height", 16, 4096)] },
        new StudioModelTask { Task = GenerationTaskType.ImageToImage, TakesPrompt = true, TakesSeed = true, Inputs = [new(StudioReferenceRole.Reference, 0, 4)], Settings = [Number("Width", 16, 4096), Number("Height", 16, 4096)] });

    public static StudioModelVersion Talking { get; } = Version("test-talking", "Test Talking", StudioModelKind.Video,
        new StudioModelTask
        {
            Task = GenerationTaskType.LipSync, TakesPrompt = true, TakesSeed = true, MakesSound = true,
            Inputs = [new(StudioReferenceRole.Reference, 1, 4), new(StudioReferenceRole.Soundtrack, 1, 1)], Settings = [Number("Seconds", 1, 14)],
        });

    public static StudioModelVersion Moving { get; } = Version("test-moving", "Test Moving", StudioModelKind.Video,
        new StudioModelTask { Task = GenerationTaskType.ImageToVideo, TakesPrompt = true, TakesSeed = true, Inputs = [new(StudioReferenceRole.FirstFrame, 1, 1)], Settings = [Number("Seconds", 1, 14)] });

    /// <summary>A version that makes at most five seconds at a time.</summary>
    public static StudioModelVersion ShortMoving { get; } = Version("test-short-moving", "Test Short Moving", StudioModelKind.Video,
        new StudioModelTask { Task = GenerationTaskType.ImageToVideo, TakesPrompt = true, TakesSeed = true, Inputs = [new(StudioReferenceRole.FirstFrame, 1, 1)], Settings = [Number("Seconds", 1, 5)] });

    public static ModelParamSpec Number(string aKey, double aMin, double aMax) => new() { Key = aKey, Type = "number", Min = aMin, Max = aMax };

    /// <summary>What the real service asks after the queue: everyone the request names and everyone its pictures say they show, by the one rule (BRD-379).</summary>
    public static async Task<string?> RefusalAsync(IServiceProvider aServices, StudioGenerationRequest aRequest, string aUserId)
    {
        var vPeople = aRequest.References.Select(aReference => aReference.CharacterId).OfType<Guid>().ToHashSet();
        foreach (var vReference in aRequest.References)
        {
            vPeople.UnionWith(TrStudio.Engine.Domain.Characters.DepictedPeople.Of(await aServices.GetRequiredService<IAssetRepository>().GetAsync(vReference.AssetId, aUserId)).Select(aOne => aOne.CharacterId));
        }

        foreach (var vId in vPeople)
        {
            if (await aServices.GetRequiredService<ICharacterRepository>().GetAsync(vId, aUserId) is { Realism: CharacterRealism.Photoreal } vPerson
                && await aServices.GetRequiredService<TrStudio.Engine.Domain.Characters.CharacterLikenessRule>().RefusalAsync(vPerson, aUserId) is { } vNo)
            {
                return vNo;
            }
        }

        return null;
    }

    public static string HashOf(byte[] aBytes) => Convert.ToHexString(SHA256.HashData(aBytes)).ToLowerInvariant();
}

/// <summary>A list of versions that a test can change.</summary>
internal sealed class FakeLocalLibrary : IStudioModelLibrary
{
    public List<StudioModelVersion> Versions { get; } = [LocalFakes.Picture, LocalFakes.Talking, LocalFakes.Moving];

    public Task<StudioModelCatalogue> GetCatalogueAsync(StudioModelKind? aKind = null, CancellationToken aCancellationToken = default)
        => Task.FromResult(new StudioModelCatalogue { Versions = Versions.Where(aVersion => aKind is null || aVersion.Kind == aKind).ToArray(), ReadUtc = DateTime.UtcNow });

    public Task<StudioModelVersion> GetVersionAsync(string aVersionId, CancellationToken aCancellationToken = default) => Task.FromResult(Versions.Single(aVersion => aVersion.VersionId == aVersionId));

    public Task<StudioModelInspection> InspectAsync(StudioModelInspectRequest aRequest, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

    public Task<StudioModelTransfer> StartGetAsync(string aVersionId, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

    public Task<StudioModelTransfer> ResumeGetAsync(Guid aTransferId, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

    public Task<StudioModelTransfer> CancelGetAsync(Guid aTransferId, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<StudioModelTransfer>> GetTransfersAsync(CancellationToken aCancellationToken = default) => Task.FromResult<IReadOnlyList<StudioModelTransfer>>([]);

    public Task<StudioModelRemovalPreview> PreviewRemovalAsync(string aVersionId, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

    public Task<StudioModelRemoval> ConfirmRemovalAsync(Guid aPreviewId, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

    public Task<StudioModelVersion> UndoRemovalAsync(Guid aRemovalId, string aUserId, CancellationToken aCancellationToken = default) => throw new NotSupportedException();
}

/// <summary>Jobs that really end with a file in the library. References are checked as the contract says: the asset is there and its bytes are the ones named.</summary>
internal sealed class FakeLocalGeneration(Func<IAssetRepository> aAssets, Func<string> aFolder) : IStudioGenerationService
{
    private readonly ConcurrentDictionary<Guid, StudioGenerationJob> objJobs = new();
    private int objCount;

    /// <summary>Everything that was asked, in order.</summary>
    public List<StudioGenerationRequest> Asked { get; } = [];

    /// <summary>What reached the engine, in order: a job refused after its wait is not here.</summary>
    public List<StudioGenerationRequest> Made { get; } = [];

    /// <summary>The consent question asked when the queue lets a job in, as the real service does; null lets everything go.</summary>
    public Func<StudioGenerationRequest, string, Task<string?>>? Refusal { get; set; }

    /// <summary>The jobs that were cancelled.</summary>
    public List<Guid> Cancelled { get; } = [];

    /// <summary>Why a request fails, or null.</summary>
    public Func<StudioGenerationRequest, StudioError?> Fails { get; set; } = _ => null;

    /// <summary>Called before each job is made; a test may wait here.</summary>
    public Func<StudioGenerationRequest, CancellationToken, Task> Before { get; set; } = (_, _) => Task.CompletedTask;

    /// <summary>Makes the file: the request, the bytes of its references and where the file goes, without its ending. Gives back the path.</summary>
    public Func<StudioGenerationRequest, IReadOnlyList<byte[]>, string, Task<string>> Make { get => objMake ?? WriteAsync; set => objMake = value; }

    private Func<StudioGenerationRequest, IReadOnlyList<byte[]>, string, Task<string>>? objMake;

    public List<StudioGenerationRequest> Of(GenerationTaskType aTask) { lock (Asked) { return Asked.Where(aRequest => aRequest.Task == aTask).ToList(); } }

    public Task<StudioGenerationCheck> CheckAsync(StudioGenerationRequest aRequest, string aUserId, CancellationToken aCancellationToken = default) => Task.FromResult(new StudioGenerationCheck { CanRun = true, Problems = [], EffectiveSettings = aRequest.Settings });

    public Task<StudioGenerationJob> StartAsync(StudioGenerationRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        lock (Asked)
        {
            Asked.Add(aRequest);
        }

        var vJob = new StudioGenerationJob
        {
            JobId = Guid.NewGuid(), RequestId = aRequest.RequestId, Task = aRequest.Task, ModelVersionId = aRequest.ModelVersionId, Label = aRequest.Label, State = JobState.Queued,
            SeedUsed = aRequest.Seed, EffectiveSettings = aRequest.Settings, CreatedUtc = DateTime.UtcNow,
        };
        objJobs[vJob.JobId] = vJob;
        return Task.FromResult(vJob);
    }

    public Task<StudioGenerationJob> GetAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default) => Task.FromResult(objJobs[aJobId]);

    public async IAsyncEnumerable<StudioGenerationEvent> WatchAsync(Guid aJobId, string aUserId, long aAfter = 0, [EnumeratorCancellation] CancellationToken aCancellationToken = default)
    {
        var vJob = objJobs[aJobId];
        StudioGenerationRequest vRequest;
        lock (Asked)
        {
            vRequest = Asked.Single(aRequest => aRequest.RequestId == vJob.RequestId);
        }

        yield return new StudioGenerationEvent(1, objJobs[aJobId] = vJob = vJob with { State = JobState.Running, Line = "Working" });
        await Before(vRequest, aCancellationToken);
        yield return new StudioGenerationEvent(2, objJobs[aJobId] = await EndAsync(vJob, vRequest, aUserId));
    }

    public Task<StudioGenerationJob> CancelAsync(Guid aJobId, string aUserId, CancellationToken aCancellationToken = default)
    {
        lock (Cancelled)
        {
            Cancelled.Add(aJobId);
        }

        return Task.FromResult(objJobs[aJobId] = objJobs[aJobId] with { State = JobState.Cancelled, EndedUtc = DateTime.UtcNow });
    }

    private async Task<StudioGenerationJob> EndAsync(StudioGenerationJob aJob, StudioGenerationRequest aRequest, string aUserId)
    {
        StudioGenerationJob Failed(StudioError aError) => aJob with { State = JobState.Failed, Error = aError, EndedUtc = DateTime.UtcNow };
        if (Fails(aRequest) is { } vError)
        {
            return Failed(vError);
        }

        var vFiles = new List<byte[]>();
        foreach (var vReference in aRequest.References)
        {
            if (await aAssets().GetAsync(vReference.AssetId, aUserId, CancellationToken.None) is not { } vAsset || !File.Exists(vAsset.StoragePath))
            {
                return Failed(new(StudioErrorCode.NotFound, $"The {vReference.Role} is not in the library."));
            }

            vFiles.Add(await File.ReadAllBytesAsync(vAsset.StoragePath));
            if (LocalFakes.HashOf(vFiles[^1]) != vReference.Sha256)
            {
                return Failed(new(StudioErrorCode.InputNotSupported, $"The {vReference.Role} is not the file that was named."));
            }
        }

        if (Refusal is not null && await Refusal(aRequest, aUserId) is { } vNo)
        {
            return aJob with { State = JobState.Blocked, Error = new(StudioErrorCode.ConsentMissing, vNo), EndedUtc = DateTime.UtcNow };
        }

        lock (Made)
        {
            Made.Add(aRequest);
        }

        var vPath = await Make(aRequest, vFiles, Path.Combine(aFolder(), $"job-{Interlocked.Increment(ref objCount):0000}"));
        var vMade = new GeneratedAsset
        {
            AssetId = Guid.NewGuid(), JobId = aJob.JobId, UserId = aUserId, Kind = Path.GetExtension(vPath) switch { ".png" => "image", ".wav" => "audio", _ => "video" }, StoragePath = vPath,
            ModelId = aRequest.ModelVersionId, CreatedUtc = DateTime.UtcNow,
        };
        await aAssets().InsertAsync(vMade, CancellationToken.None);
        return aJob with
        {
            State = JobState.Succeeded, EndedUtc = DateTime.UtcNow,
            Results = [new StudioResultAsset { AssetId = vMade.AssetId, Kind = vMade.Kind, Seconds = aRequest.Settings.Seconds, HasSound = aRequest.Settings.WithSound == true, Sha256 = LocalFakes.HashOf(await File.ReadAllBytesAsync(vPath)) }],
        };
    }

    private int objSilent;

    /// <summary>A picture is a tiny one of its own colour; a clip is the sound it was handed, or a hum as loud as its number among the silent ones.</summary>
    private async Task<string> WriteAsync(StudioGenerationRequest aRequest, IReadOnlyList<byte[]> aFiles, string aPath)
    {
        if (aRequest.Task is GenerationTaskType.TextToImage or GenerationTaskType.ImageToImage)
        {
            using var vImage = new Image<Rgb24>(32, 32, new Rgb24((byte)Random.Shared.Next(256), (byte)Random.Shared.Next(256), (byte)Random.Shared.Next(256)));
            await vImage.SaveAsPngAsync(aPath + ".png");
            return aPath + ".png";
        }

        var vSound = aRequest.References.ToList().FindIndex(aReference => aReference.Role == StudioReferenceRole.Soundtrack);
        await File.WriteAllBytesAsync(aPath + ".mp4", vSound >= 0 ? aFiles[vSound] : CartoonSound.Write(Enumerable.Repeat(++objSilent / 1000f, (int)((aRequest.Settings.Seconds ?? 5) * LocalFakes.Rate)).ToArray(), 1, LocalFakes.Rate));
        return aPath + ".mp4";
    }
}

/// <summary>A voice whose every line is a tone of its own, and a listener that writes down the words of the tones it hears.</summary>
internal sealed class FakeLocalVoice : IStudioVoiceService
{
    private const int cStep = 40;
    private const int cFirst = 240;
    private readonly List<string> objWords = [];

    public List<StudioSpeakRequest> Spoken { get; } = [];

    /// <summary>How many sounds were listened to.</summary>
    public int Heard { get; private set; }

    /// <summary>What a line says instead of its words, from its count.</summary>
    public Func<int, string, string> Says { get; set; } = (_, aWords) => aWords;

    public Func<string, double> Seconds { get; set; } = aWords => Math.Max(1.2, aWords.Split(' ').Length / 2.5);

    public StudioVoiceStatus Status { get; set; } = new(StudioVoiceState.Stopped, "The voice is off.");

    /// <summary>What a start ends with.</summary>
    public StudioVoiceStatus AfterStart { get; set; } = new(StudioVoiceState.Ready, "Ready.");

    public Task<StudioVoiceStatus> GetStatusAsync(CancellationToken aCancellationToken = default) => Task.FromResult(Status);

    public Task<StudioVoiceStatus> StartAsync(CancellationToken aCancellationToken = default) => Task.FromResult(Status = AfterStart);

    public Task<StudioVoiceStatus> StopAsync(CancellationToken aCancellationToken = default) => Task.FromResult(Status = new(StudioVoiceState.Stopped, "The voice is off."));

    public Task<bool> InterruptAsync(Guid aSessionId, string aUserId, CancellationToken aCancellationToken = default) => Task.FromResult(false);

    public async IAsyncEnumerable<StudioSpeakEvent> SpeakAsync(StudioSpeakRequest aRequest, string aUserId, [EnumeratorCancellation] CancellationToken aCancellationToken = default)
    {
        await Task.Yield();
        int vTone;
        lock (objWords)
        {
            Spoken.Add(aRequest);
            var vSays = Says(Spoken.Count - 1, aRequest.Text);
            vTone = objWords.IndexOf(vSays);
            if (vTone < 0)
            {
                objWords.Add(vSays);
                vTone = objWords.Count - 1;
            }
        }

        yield return new StudioSpeakEvent { Sequence = 1, Kind = StudioSpeakEventKind.Starting };
        var vSamples = (int)(Seconds(aRequest.Text) / aRequest.Speed * LocalFakes.Rate);
        var vBytes = new byte[vSamples * 2];
        for (var vIndex = 0; vIndex < vSamples; vIndex++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(vBytes.AsSpan(vIndex * 2), (short)(9000 * Math.Sin(2 * Math.PI * (cFirst + (vTone * cStep)) * vIndex / LocalFakes.Rate)));
        }

        yield return new StudioSpeakEvent { Sequence = 2, Kind = StudioSpeakEventKind.Audio, Audio = vBytes, SampleRate = LocalFakes.Rate };
        yield return new StudioSpeakEvent { Sequence = 3, Kind = StudioSpeakEventKind.Completed, Seconds = vSamples / (double)LocalFakes.Rate };
    }

    public async IAsyncEnumerable<StudioListenEvent> ListenAsync(StudioListenRequest aRequest, IAsyncEnumerable<ReadOnlyMemory<byte>> aAudio, string aUserId, [EnumeratorCancellation] CancellationToken aCancellationToken = default)
    {
        Heard++;
        var vSamples = new List<short>();
        await foreach (var vPiece in aAudio.WithCancellation(aCancellationToken))
        {
            for (var vIndex = 0; vIndex + 1 < vPiece.Length; vIndex += 2)
            {
                vSamples.Add(BinaryPrimitives.ReadInt16LittleEndian(vPiece.Span[vIndex..]));
            }
        }

        var vText = Words(vSamples, aRequest.SampleRate);
        yield return new StudioListenEvent { Sequence = 1, Kind = StudioListenEventKind.Final, Text = vText };
        yield return new StudioListenEvent { Sequence = 2, Kind = StudioListenEventKind.Completed, Text = vText };
    }

    private string Words(List<short> aSamples, int aRate)
    {
        // Two tenths of a second hold enough waves to tell two tones apart; a tone must last through three such pieces.
        var vSize = aRate / 5;
        var (vLast, vRun, vTold) = (-1, 0, false);
        var vHeard = new List<string>();
        for (var vStart = 0; vStart + vSize <= aSamples.Count; vStart += vSize / 2)
        {
            var (vCrossings, vLoud) = (0, 0.0);
            for (var vIndex = vStart; vIndex < vStart + vSize; vIndex++)
            {
                vLoud += Math.Abs((double)aSamples[vIndex]);
                vCrossings += vIndex > vStart && aSamples[vIndex - 1] < 0 != aSamples[vIndex] < 0 ? 1 : 0;
            }

            var vTone = vLoud / vSize < 300 ? -1 : (int)Math.Round(((vCrossings * 2.5) - cFirst) / cStep);
            (vRun, vTold) = vTone == vLast ? (vRun + 1, vTold) : (1, false);
            vLast = vTone;
            if (vRun >= 3 && !vTold && vTone >= 0 && vTone < objWords.Count)
            {
                vHeard.Add(objWords[vTone]);
                vTold = true;
            }
        }

        return string.Join(' ', vHeard);
    }
}

/// <summary>Joins the stand-in clips, which are sounds, end to end.</summary>
internal sealed class FakeLocalJoiner : TrStudio.Engine.Domain.Video.IClipJoiner
{
    public string Name => "fake joiner";

    public bool IsAvailable => true;

    public List<IReadOnlyList<string>> Joined { get; } = [];

    public Task<TrStudio.Engine.Domain.Video.ClipJoinResult> JoinAsync(IReadOnlyList<string> aInputPaths, string aOutputPath, CancellationToken aCancellationToken = default)
    {
        Joined.Add(aInputPaths);
        var vAll = aInputPaths.SelectMany(aPath => CartoonSound.ReadMono(File.ReadAllBytes(aPath)).Samples).ToArray();
        File.WriteAllBytes(aOutputPath, CartoonSound.Write(vAll, 1, LocalFakes.Rate));
        return Task.FromResult(new TrStudio.Engine.Domain.Video.ClipJoinResult(true, vAll.Length / (double)LocalFakes.Rate, 480, 864, null));
    }

    public Task<byte[]> LastFrameAsync(string aVideoPath, CancellationToken aCancellationToken = default) => throw new NotSupportedException();

    public Task<double> DurationSecondsAsync(string aVideoPath, CancellationToken aCancellationToken = default) => throw new NotSupportedException();
}

/// <summary>Opens the stand-in clips, which are sounds; a joined film is as long as the joiner was asked for.</summary>
internal sealed class FakeLocalMedia(FakeCartoonComposer aComposer) : ICartoonMedia
{
    /// <summary>How far the picture of a clip jumps, from the count of clips looked over: up to 15 is a good movement, more is a broken one.</summary>
    public Func<int, int> Jumps { get; set; } = _ => 0;

    /// <summary>The clips that were looked over.</summary>
    public List<string> Looked { get; } = [];

    /// <summary>The last picture handed out for each of them.</summary>
    public List<byte[]> Lasts { get; } = [];

    public Task<CartoonFrames?> FramesAsync(string aPath, int aWidth, int aHeight, CancellationToken aCancellationToken = default)
    {
        Looked.Add(aPath);
        byte[] Picture(int aGrey)
        {
            using var vImage = new Image<L8>(aWidth, aHeight, new L8((byte)aGrey));
            using var vBytes = new MemoryStream();
            vImage.SaveAsPng(vBytes);
            return vBytes.ToArray();
        }

        // One picture in the middle is off by the jump; the last picture is told apart by the clip's number.
        Lasts.Add(Picture(100 + Looked.Count));
        return Task.FromResult<CartoonFrames?>(new CartoonFrames([Picture(100), Picture(100), Picture(100 + Jumps(Looked.Count)), Picture(100), Picture(100)], Lasts[^1]));
    }

    public Task<CartoonFileFacts> MeasureAsync(string aPath, CancellationToken aCancellationToken = default)
    {
        if (aPath.EndsWith("film.mp4", StringComparison.Ordinal))
        {
            return Task.FromResult(new CartoonFileFacts(true, aComposer.Calls[^1].Segments.Sum(aSegment => aSegment.Seconds), 1080, 1920, true));
        }

        var (vSamples, vRate) = CartoonSound.ReadMono(File.ReadAllBytes(aPath));
        return Task.FromResult(new CartoonFileFacts(true, vSamples.Length / (double)vRate, 480, 864, true));
    }

    public Task<CartoonTrack?> ReadSoundAsync(string aPath, CancellationToken aCancellationToken = default)
    {
        var (vMono, vRate) = CartoonSound.ReadMono(File.ReadAllBytes(aPath));
        var vWide = CartoonSound.Resample(vMono, vRate, CartoonTrack.Rate);
        return Task.FromResult<CartoonTrack?>(new CartoonTrack(vWide.SelectMany(aSample => new[] { aSample, aSample }).ToArray()));
    }
}
