using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.InProcess;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.Venice;
using Xunit.Abstractions;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>
/// LIVE checks for integration, with real models and the real engines (REQ-FN-191, REQ-FN-197, REQ-NFR-039): a first picture, a silent action and speech.
/// They never run by default (Category Live) and say nothing about anything until they ran. They need tests/.artifacts/live-studio/settings.json:
/// <c>{ "modelRoot": "...", "folders": ["..."], "pictureVersion": null, "actionVersion": null, "speechVersion": null, "face": "a.png", "voice": "a.wav" }</c>.
/// The face and the voice must be made by a model, never a real person's: the check marks them as made here, so no consent is asked for.
/// Without a version the first one that is whole and can do the work is taken, and its id is printed. Nothing is downloaded: the network fails the check.
/// The library, notes and results are disposable copies; the model folders are only read. Results stay in tests/.artifacts/live-studio/results/ to look at and hear.
/// </summary>
/// <param name="aOutput">Gets the facts of each result.</param>
[Trait("Category", "Live")]
public sealed class StudioLiveTests(ITestOutputHelper aOutput) : IAsyncLifetime
{
    private const string User = "user-a";
    private static readonly string cFolder = Path.Combine(RepoPaths.Root, "tests", ".artifacts", "live-studio");
    private readonly string strFolder = DesktopEngine.NewFolder();
    private EngineHost objHost = null!;
    private Settings objSettings = new();

    public async Task InitializeAsync()
    {
        var vFile = Path.Combine(cFolder, "settings.json");
        Assert.True(File.Exists(vFile), $"This check needs {vFile}; see the notes of this class.");
        objSettings = JsonSerializer.Deserialize<Settings>(await File.ReadAllTextAsync(vFile), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        objHost = EngineHost.Create(new EngineHostOptions
        {
            DataFolder = strFolder, KeyProtector = new CountingKeyProtector(), WorkerCount = 1, StartWorkers = false,
            ConfigureServices = aServices =>
            {
                aServices.AddSingleton(new LocalModelOptions
                {
                    ModelRoot = objSettings.ModelRoot, StateFolder = Path.Combine(strFolder, "notes"),
                    UsableBytes = () => (long)(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes * 0.8),
                });
                aServices.AddSingleton(new HeavyModelQueue(new ComfyRunGate()));
                aServices.AddStudioModelsModule();
                aServices.AddHttpClient(StudioModelsModule.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => new NoNetwork());
            },
        });
        await objHost.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (objHost is not null)
        {
            await objHost.DisposeAsync();
        }

        Directory.Delete(strFolder, true);
    }

    [Fact(DisplayName = "REQ-FN-191 LIVE AFirstPictureFromWords")]
    public async Task FirstPicture()
    {
        var (vVersion, vTask) = await FindAsync(objSettings.PictureVersion, static aTask => aTask.Task == GenerationTaskType.TextToImage);
        var (vFile, vResult) = await MakeAsync("first-picture", vVersion, vTask, "a red paper kite over a green hill, clear blue sky", null, []);
        using var vPicture = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgb24>(vFile);
        Assert.Equal((vResult.Width, vResult.Height), (vPicture.Width, vPicture.Height));
        var vShades = new HashSet<int>();
        for (var vRow = 0; vRow < vPicture.Height; vRow += 8)
        {
            for (var vColumn = 0; vColumn < vPicture.Width; vColumn += 8)
            {
                var vDot = vPicture[vColumn, vRow];
                vShades.Add(((vDot.R >> 4) << 8) | ((vDot.G >> 4) << 4) | (vDot.B >> 4));
            }
        }

        Assert.True(vShades.Count > 40, $"The picture has only {vShades.Count} colours, so it is flat or empty.");
    }

    [Fact(DisplayName = "REQ-FN-197 LIVE ASilentActionHasNoSoundTrackAndMoves")]
    public async Task SilentAction()
    {
        var (vVersion, vTask) = await FindAsync(objSettings.ActionVersion, static aTask => aTask.Settings.Any(aSetting => aSetting.Key == nameof(StudioGenerationSettings.WithSound))
            && aTask.Inputs.All(aInput => aInput.Minimum == 0 || aInput.Role is StudioReferenceRole.FirstFrame or StudioReferenceRole.Reference));
        var (vFile, vResult) = await MakeAsync("silent-action", vVersion, vTask, "the person turns their head, raises one hand and waves", false,
            [.. vTask.Inputs.Where(aInput => aInput.Role is StudioReferenceRole.FirstFrame or StudioReferenceRole.Reference).Take(1).Select(aInput => (aInput.Role, objSettings.Face, "image"))]);
        Assert.False(vResult.HasSound);
        Assert.Equal(string.Empty, (await RunAsync("ffprobe", "-v", "error", "-select_streams", "a", "-show_entries", "stream=index", "-of", "csv=p=0", vFile)).Trim());

        // Movement: small grey pictures of the start and of the end must differ.
        var vStart = await GreyAsync(vFile, 0);
        var vEnd = await GreyAsync(vFile, Math.Max(0, (vResult.Seconds ?? 1) - 0.3));
        var vChange = vStart.Zip(vEnd).Average(aPair => Math.Abs(aPair.First - aPair.Second));
        aOutput.WriteLine($"mean change from start to end: {vChange:0.0} of 255");
        Assert.True(vChange > 2, "Nothing moves between the start and the end.");
    }

    [Fact(DisplayName = "REQ-FN-197 LIVE SpeechHasSoundThatIsNotSilence")]
    public async Task Speech()
    {
        var (vVersion, vTask) = await FindAsync(objSettings.SpeechVersion, static aTask => aTask.Task == GenerationTaskType.LipSync);
        var (vFile, vResult) = await MakeAsync("speech", vVersion, vTask, "Close-up, looking at the camera, calm. The person says: \"The kite is in the tree again.\"", null,
            [.. vTask.Inputs.Where(aInput => aInput.Minimum > 0).Select(aInput => (aInput.Role, aInput.Role is StudioReferenceRole.VoiceSample or StudioReferenceRole.Soundtrack ? objSettings.Voice : objSettings.Face,
                aInput.Role is StudioReferenceRole.VoiceSample or StudioReferenceRole.Soundtrack ? "audio" : "image"))]);
        Assert.True(vResult.HasSound);
        var vHeard = await RunAsync("ffmpeg", "-hide_banner", "-nostdin", "-i", vFile, "-map", "0:a:0", "-af", "volumedetect", "-f", "null", "-");
        var vMean = System.Text.RegularExpressions.Regex.Match(vHeard, @"mean_volume: (-?[0-9.]+) dB");
        Assert.True(vMean.Success, vHeard);
        aOutput.WriteLine($"mean volume {vMean.Groups[1].Value} dB. Whether the words and the lips are right is for a person to hear and see.");
        Assert.True(double.Parse(vMean.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) > -45, "The sound track is silence.");
    }

    private async Task<(StudioModelVersion Version, StudioModelTask Task)> FindAsync(string? aVersionId, Func<StudioModelTask, bool> aIsIt)
    {
        var vAll = (await objHost.Services.GetRequiredService<IStudioModelLibrary>().GetCatalogueAsync()).Versions;
        var vVersion = vAll.FirstOrDefault(aVersion => aVersionId is { Length: > 0 } ? aVersion.VersionId == aVersionId : aVersion.BytesLeft == 0 && aVersion.Tasks.Any(aIsIt)
            && aVersion.Readiness is StudioModelReadiness.Verified or StudioModelReadiness.Unknown);
        Assert.True(vVersion is not null, "No whole version on this Mac can do this. Here: " + string.Join("; ", vAll.Where(aVersion => aVersion.Keeper != StudioModelKeeper.None).Select(aVersion => $"{aVersion.VersionId} {aVersion.Readiness}").DefaultIfEmpty("none")));
        aOutput.WriteLine($"{vVersion.ModelName}, {vVersion.VersionName}, {vVersion.VersionId}, {vVersion.Readiness}, engine {vVersion.Engine}");
        return (vVersion, vVersion.Tasks.First(aIsIt));
    }

    private async Task<(string File, StudioResultAsset Result)> MakeAsync(string aName, StudioModelVersion aVersion, StudioModelTask aTask, string aPrompt, bool? aWithSound, (StudioReferenceRole Role, string File, string Kind)[] aGiven)
    {
        var vRequest = new StudioGenerationRequest { Task = aTask.Task, ModelVersionId = aVersion.VersionId, Prompt = aPrompt, Seed = 7, Label = aName };
        vRequest.Settings.WithSound = aWithSound;
        var vAssets = objHost.Services.GetRequiredService<IAssetRepository>();
        foreach (var (vRole, vPath, vKind) in aGiven)
        {
            // Only something made by a model may be given here: the check does not record anyone's consent.
            var vAsset = new GeneratedAsset { AssetId = Guid.NewGuid(), JobId = Guid.NewGuid(), UserId = User, Kind = vKind, StoragePath = Path.GetFullPath(vPath), ModelId = vKind == "audio" ? "kokoro" : "made-here", ParamsJson = "{}", CreatedUtc = DateTime.UtcNow };
            await vAssets.InsertAsync(vAsset);
            vRequest.References.Add(new StudioAssetReference { AssetId = vAsset.AssetId, Role = vRole });
        }

        var vService = objHost.Services.GetRequiredService<IStudioGenerationService>();
        var vCheck = await vService.CheckAsync(vRequest, User);
        Assert.True(vCheck.CanRun, string.Join(" ", vCheck.Problems.Select(aProblem => aProblem.Message)));
        StudioGenerationJob vJob = await vService.StartAsync(vRequest, User);
        await foreach (var vEvent in vService.WatchAsync(vJob.JobId, User, 0, CancellationToken.None))
        {
            vJob = vEvent.Job;
        }

        Assert.True(vJob.State == JobState.Succeeded, $"{vJob.Line} {vJob.Error?.Message} {vJob.Error?.Detail}");
        Assert.Equal((aVersion.VersionId, 7L), (vJob.ModelVersionId, vJob.SeedUsed));
        var vResult = Assert.Single(vJob.Results);
        var vKept = (await vAssets.GetAsync(vResult.AssetId, User))!.StoragePath;
        var vCopy = Path.Combine(Directory.CreateDirectory(Path.Combine(cFolder, "results")).FullName, $"{aName}-{DateTime.UtcNow:yyyyMMdd-HHmmss}{Path.GetExtension(vKept)}");
        File.Copy(vKept, vCopy);
        aOutput.WriteLine($"{vCopy}\n{vResult.Width}x{vResult.Height}, {vResult.Seconds} s, sound {vResult.HasSound}, load {vJob.Measurements.LoadSeconds} s, make {vJob.Measurements.MakeSeconds} s, peak {vJob.Measurements.PeakMemoryBytes} bytes");
        return (vCopy, vResult);
    }

    private async Task<byte[]> GreyAsync(string aFile, double aSecond)
    {
        var vRaw = Path.Combine(strFolder, Guid.NewGuid().ToString("N") + ".raw");
        await RunAsync("ffmpeg", "-v", "error", "-nostdin", "-ss", aSecond.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "-i", aFile, "-frames:v", "1", "-vf", "scale=48:48,format=gray", "-f", "rawvideo", vRaw);
        var vBytes = await File.ReadAllBytesAsync(vRaw);
        Assert.Equal(48 * 48, vBytes.Length);
        return vBytes;
    }

    private static async Task<string> RunAsync(string aProgram, params string[] aArguments)
    {
        var vStart = new ProcessStartInfo(TechieRagMedia.ProgramPath(aProgram)) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var vArgument in aArguments)
        {
            vStart.ArgumentList.Add(vArgument);
        }

        using var vProcess = Process.Start(vStart)!;
        var vSays = vProcess.StandardError.ReadToEndAsync();
        var vOut = await vProcess.StandardOutput.ReadToEndAsync();
        await vProcess.WaitForExitAsync();
        Assert.True(vProcess.ExitCode == 0, await vSays);
        return vOut + await vSays;
    }

    private sealed record Settings
    {
        public string ModelRoot { get; init; } = string.Empty;

        public string[] Folders { get; init; } = [];

        public string? PictureVersion { get; init; }

        public string? ActionVersion { get; init; }

        public string? SpeechVersion { get; init; }

        public string Face { get; init; } = string.Empty;

        public string Voice { get; init; } = string.Empty;
    }

    private sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage aRequest, CancellationToken aCancellationToken) => throw new InvalidOperationException("The network was used.");
    }
}
