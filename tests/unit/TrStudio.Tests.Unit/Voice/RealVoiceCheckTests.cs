using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.Engine.DependencyInjection;
using TrStudio.Engine.Domain.Voice;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.InProcess.Routes;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Desktop;
using TrStudio.Tests.Unit.LocalVoice;
using TrStudio.Tests.Unit.StudioContracts;

namespace TrStudio.Tests.Unit.Voice;

/// <summary>Runs only when somebody wrote the settings of the one real voice check (tests/.artifacts/voice-real/settings.json); otherwise skipped with that reason, never passed.</summary>
public sealed class RealVoiceFactAttribute : FactAttribute
{
    public RealVoiceFactAttribute()
    {
        if (!File.Exists(RealVoiceCheckTests.SettingsPath))
        {
            Skip = "There are no settings for the real voice check, so no real voice model is loaded.";
        }
    }
}

/// <summary>
/// One pass over the app's own voice from cold (REQ-FN-193, REQ-FN-194): a Hindi line is spoken and heard again, a second one in a copied voice from an
/// invented adult's sample, a third is interrupted, and nothing is left at the end. The same steps run on made-up engines with every suite, and on the
/// real models only when they were asked for. No microphone, no loudspeaker, a library of its own.
/// </summary>
public sealed class RealVoiceCheckTests
{
    private const string UserId = "user-a";
    private const string Line = "नमस्ते, आज मौसम बहुत अच्छा है।";
    private const string CopiedLine = "कल हम सब मिलकर बाज़ार जाएँगे।";

    internal static string SettingsPath => Path.Combine(FakeVoice.Repository(), "tests", ".artifacts", "voice-real", "settings.json");

    [Fact(DisplayName = "REQ-FN-193 the steps of the real voice check hold on made-up engines: speak, hear, copy, interrupt, shut down, no helper left")]
    public async Task TheStepsOnMadeUpEngines()
    {
        await using var vVoice = new FakeVoice();
        var vOut = Path.Combine(vVoice.Folder, "out");

        var vSaid = await StepsAsync(vVoice.Runtime, vVoice.Engine, vOut, "one slow two");

        Assert.Empty(await vVoice.SurvivorsAsync());
        Assert.Equal(2, Directory.GetFiles(vOut, "*.wav").Length);
        Assert.Contains(vSaid, aLine => aLine.StartsWith("heard in the ready voice: namaste", StringComparison.Ordinal));
    }

    [RealVoiceFact(DisplayName = "REQ-FN-193 the one real voice check on this Mac")]
    [Trait("Category", "Live")]
    public async Task TheRealVoice()
    {
        var vSettings = JsonSerializer.Deserialize<Settings>(await File.ReadAllTextAsync(SettingsPath), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var vOptions = new LocalVoiceOptions { ComponentFolder = vSettings.Component, WorkFolder = Path.Combine(vSettings.Out, "work") };
        await using var vRuntime = new LocalVoiceRuntime(vOptions, NullLogger<LocalVoiceRuntime>.Instance);
        var vQueue = new StandInHeavyModelQueue();
        await using var vEngine = new LocalVoiceEngine(vRuntime, new FolderModels(vSettings), () => vQueue, vOptions, NullLogger<LocalVoiceEngine>.Instance);

        var vSaid = await StepsAsync(vRuntime, vEngine, vSettings.Out, "यह एक लंबी कहानी है। एक गाँव में एक बूढ़ा किसान रहता था। उसके पास एक पुराना कुआँ था। हर सुबह वह कुएँ से पानी निकालता था। एक दिन कुएँ में एक सोने का घड़ा मिला।");

        // The recogniser must have found most of each line again; the exact words are in the report.
        Assert.All(vSaid.Where(aLine => aLine.StartsWith("words found again", StringComparison.Ordinal)), aLine => Assert.True(int.Parse(aLine.Split(' ')[^2], CultureInfo.InvariantCulture) >= 60, string.Join('\n', vSaid)));
    }

    private static async Task<List<string>> StepsAsync(LocalVoiceRuntime aRuntime, LocalVoiceEngine aEngine, string aOut, string aLongText)
    {
        Directory.CreateDirectory(aOut);
        var vReport = new List<string>();
        void Say(string aLine)
        {
            vReport.Add(aLine);
            File.WriteAllLines(Path.Combine(aOut, "report.txt"), vReport);
        }

        int[] vHelpers;
        using var vEnd = new CancellationTokenSource();
        await using (var vApp = await DesktopEngine.StartAsync(aStartWorkers: false, aConfigure: aServices =>
        {
            aServices.AddStudioVoiceModule();
            aServices.AddSingleton(aRuntime);
            aServices.AddSingleton(aEngine);
        }))
        {
            vApp.Host.Routes.MapStudioVoiceEndpoints();
            var vVoice = vApp.Host.Services.GetRequiredService<IStudioVoiceService>();
            Assert.Null(aRuntime.Current(VoiceRoles.Speak));
            var vMemory = PeakAsync(vEnd.Token);

            // 1. From cold: one line in a ready voice, kept as a file.
            var vLine = await SpeakAsync(vApp, vVoice, "hi-meera", Line, "the ready voice from cold", Path.Combine(aOut, "1-ready-voice-hindi.wav"), Say);
            await HearAsync(vVoice, vLine, Line, "the ready voice", Say);

            // 2. A copied voice: the sample is an invented adult's, spoken by another ready voice, with the consent the app asks for.
            var vSample = await SpeakAsync(vApp, vVoice, "hi-arjun", "मेरा नाम अरुण है। मैं एक बनाया हुआ पात्र हूँ और यह मेरी आवाज़ का नमूना है।", "the invented adult's sample", null, Say);
            var vCopied = await SpeakAsync(vApp, vVoice, await CopyAsync(vApp, vSample), CopiedLine, "the copied voice", Path.Combine(aOut, "2-copied-voice-hindi.wav"), Say);
            await HearAsync(vVoice, vCopied, CopiedLine, "the copied voice", Say);

            // 3. An interrupt after the first sound.
            var (vSession, vClock, vLast) = (Guid.NewGuid(), new Stopwatch(), StudioSpeakEventKind.Starting);
            await foreach (var vEvent in vVoice.SpeakAsync(new StudioSpeakRequest { SessionId = vSession, Text = aLongText, VoiceId = "hi-meera", Language = "hi" }, UserId))
            {
                vLast = vEvent.Kind;
                if (vEvent.Kind == StudioSpeakEventKind.Audio && !vClock.IsRunning)
                {
                    vClock.Start();
                    Assert.True(await vVoice.InterruptAsync(vSession, UserId));
                }
            }

            Assert.Equal(StudioSpeakEventKind.Interrupted, vLast);
            Say($"interrupt to silence: {Seconds(vClock)} s");
            // This check's own helpers only: other voice tests run at the same time in this process.
            vHelpers = [.. new[] { VoiceRoles.Speak, VoiceRoles.Copy, VoiceRoles.Listen }.Select(aRuntime.Current).OfType<VoiceChild>().Where(aChild => aChild.IsAlive).Select(aChild => aChild.ProcessId)];
            Assert.NotEmpty(vHelpers);
            await vEnd.CancelAsync();
            Say($"most memory of the helpers together: {await vMemory} MB (resident; memory on the graphics side is in the footprint lines)");
            foreach (var vFootprint in vHelpers.Select(Footprint).Where(aLine => aLine.Length > 0))
            {
                Say("footprint at the end: " + vFootprint);
            }
        }

        // 4. The app is gone: so is every helper.
        await aEngine.DisposeAsync();
        await aRuntime.DisposeAsync();
        var vUntil = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < vUntil && Array.Exists(vHelpers, FakeVoice.IsAlive))
        {
            await Task.Delay(50);
        }

        var vLeft = vHelpers.Count(FakeVoice.IsAlive);
        Say($"helpers left after closing: {vLeft}");
        Assert.Equal(0, vLeft);
        return vReport;
    }

    private static async Task<byte[]> SpeakAsync(DesktopEngine aApp, IStudioVoiceService aVoice, string aVoiceId, string aText, string aName, string? aKeepAs, Action<string> aSay)
    {
        var (vClock, vFirst, vLast) = (Stopwatch.StartNew(), string.Empty, (StudioSpeakEvent?)null);
        await foreach (var vEvent in aVoice.SpeakAsync(new StudioSpeakRequest { SessionId = Guid.NewGuid(), Text = aText, VoiceId = aVoiceId, Language = "hi", KeepInLibrary = true }, UserId))
        {
            vFirst = vEvent.Kind == StudioSpeakEventKind.Audio && vFirst.Length == 0 ? Seconds(vClock) : vFirst;
            vLast = vEvent;
        }

        aSay($"{aName}: {vLast?.Kind}, first sound after {vFirst} s, whole after {Seconds(vClock)} s, {vLast?.Seconds:0.0} s of sound {vLast?.Error?.Message}".TrimEnd());
        Assert.Equal(StudioSpeakEventKind.Completed, vLast?.Kind);
        var vAsset = await aApp.Host.Services.GetRequiredService<IAssetRepository>().GetAsync(vLast!.AssetId!.Value, UserId);
        var vWave = await File.ReadAllBytesAsync(vAsset!.StoragePath);
        if (aKeepAs is not null)
        {
            await File.WriteAllBytesAsync(aKeepAs, vWave);
        }

        return vWave;
    }

    /// <summary>Gives the file to the recogniser the way the microphone's sound comes.</summary>
    private static async Task HearAsync(IStudioVoiceService aVoice, byte[] aWave, string aLine, string aName, Action<string> aSay)
    {
        async IAsyncEnumerable<ReadOnlyMemory<byte>> SoundAsync()
        {
            // The file is written by VoiceWave: 44 bytes of header, then the samples. Half a second of quiet ends the sentence.
            var vSamples = aWave[44..].Concat(new byte[BitConverter.ToInt32(aWave, 24)]).ToArray();
            foreach (var vPiece in vSamples.Chunk(BitConverter.ToInt32(aWave, 24) / 10 * 2))
            {
                await Task.Yield();
                yield return vPiece;
            }
        }

        var (vClock, vLast) = (Stopwatch.StartNew(), (StudioListenEvent?)null);
        await foreach (var vEvent in aVoice.ListenAsync(new StudioListenRequest { SessionId = Guid.NewGuid(), Language = "hi", SampleRate = BitConverter.ToInt32(aWave, 24) }, SoundAsync(), UserId))
        {
            vLast = vEvent;
        }

        aSay($"heard in {aName}: {vLast?.Text} {vLast?.Error?.Message}".TrimEnd() + $"   (asked for: {aLine}; {Seconds(vClock)} s)");
        Assert.Equal(StudioListenEventKind.Completed, vLast?.Kind);
        var vHeard = Words(vLast!.Text ?? string.Empty);
        aSay($"words found again in {aName}: {100 * Words(aLine).Count(vHeard.Contains) / Words(aLine).Length} %");
    }

    private static string[] Words(string aText) => new string(aText.Normalize(NormalizationForm.FormC).Replace("\u093c", string.Empty, StringComparison.Ordinal).Select(aOne => char.IsPunctuation(aOne) ? ' ' : aOne).ToArray())
        .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Keeps the sample, gives the consent for an invented adult and makes the clone, over the app's own routes.</summary>
    private static async Task<string> CopyAsync(DesktopEngine aApp, byte[] aSample)
    {
        var vArun = new Character
        {
            CharacterId = Guid.NewGuid(), UserId = UserId, Name = "Arun, invented", Realism = CharacterRealism.Stylized, AgeChoice = CharacterAge.Adult, ReferenceAssetsJson = "[]", CreatedUtc = DateTime.UtcNow, UpdatedUtc = DateTime.UtcNow,
        };
        await aApp.Host.Services.GetRequiredService<ICharacterRepository>().InsertAsync(vArun);
        using var vClient = aApp.Client(aApp.SignIn(UserRole.Creator, UserId));
        async Task<T> PostAsync<T>(string aRoute, object aBody) => (await (await vClient.PostAsJsonAsync("/api/v1/voice/" + aRoute, aBody)).Content.ReadFromJsonAsync<T>())!;
        var vKept = await PostAsync<VoiceSampleKept>("samples", new VoiceSampleUpload { Content = aSample });
        Assert.True((await PostAsync<VoiceConsentResponse>("consent", new VoiceConsentRequest { CharacterId = vArun.CharacterId, RecordingHash = vKept.RecordingHash, ConsentGranted = true })).Recorded);
        var vClone = await PostAsync<VoiceCloneResponse>("clone", new VoiceCloneRequest
        {
            VoiceName = "Arun", IsRealPerson = true, CharacterId = vArun.CharacterId, RecordingHash = vKept.RecordingHash, SampleReference = vKept.SampleReference,
        });
        Assert.False(vClone.Blocked, vClone.Message);
        return vClone.CloneId!.Value.ToString("D");
    }

    private static string Seconds(Stopwatch aClock) => aClock.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);

    /// <summary>The most resident memory of all helpers at one moment, looked at twice a second.</summary>
    private static async Task<long> PeakAsync(CancellationToken aEnd)
    {
        var vMost = 0L;
        while (!aEnd.IsCancellationRequested)
        {
            var vNow = LocalVoiceRuntime.OwnedProcessIds.Sum(aId => long.TryParse(Ask("/bin/ps", "-o", "rss=", "-p", aId.ToString(CultureInfo.InvariantCulture)).Trim(), out var vSize) ? vSize : 0) / 1024;
            vMost = Math.Max(vMost, vNow);
            await Task.Delay(500, CancellationToken.None);
        }

        return vMost;
    }

    private static string Footprint(int aId) => Ask("/usr/bin/footprint", aId.ToString(CultureInfo.InvariantCulture)).Split('\n').FirstOrDefault(aLine => aLine.Contains("Footprint:", StringComparison.Ordinal))?.Trim() ?? string.Empty;

    private static string Ask(string aProgram, params string[] aWords)
    {
        using var vAsk = Process.Start(new ProcessStartInfo(aProgram, aWords) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        return vAsk.StandardOutput.ReadToEnd();
    }

    private sealed record Settings(string Component, string Speak, string Copy, string Listen, string Out);

    /// <summary>The models as folders on this Mac; they are only read.</summary>
    private sealed class FolderModels(Settings aSettings) : IVoiceModelSource
    {
        public Task<VoiceModel> ResolveAsync(string aRole, string? aVersionId, CancellationToken aCancellationToken = default) => Task.FromResult(aRole switch
        {
            VoiceRoles.Speak => new VoiceModel("real-speak", LibraryVoiceModelSource.SpeakEngine, aSettings.Speak, new Dictionary<string, string>(), null),
            VoiceRoles.Copy => new VoiceModel("real-copy", LibraryVoiceModelSource.CopyEngine, aSettings.Copy, new Dictionary<string, string>(), null),
            _ => new VoiceModel("real-listen", LibraryVoiceModelSource.ListenEngine, aSettings.Listen, new Dictionary<string, string>(), null),
        });
    }
}
