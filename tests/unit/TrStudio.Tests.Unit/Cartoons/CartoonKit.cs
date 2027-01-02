using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TechieRag.Abstractions;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Rag;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Tests.Unit.Desktop;

namespace TrStudio.Tests.Unit.Cartoons;

internal sealed class CartoonTestWriter : IFilmWriter
{
    public Task<FilmDraft> WriteAsync(string aStory, List<FilmSubject>? aSubjects, string aCamera, FilmSequence? aRedo,
        CancellationToken aStop, FilmSettings? aSettings = null)
    {
        var vStory = CartoonStoryReader.Read(aStory, null).Story!;
        var vSubjects = FilmPlanner.CharacterNames(vStory).Select(aName =>
            new FilmSubject { Name = aName.Value, Description = aName.Key }).ToList();
        vSubjects.Add(new() { Name = "location_set", Description = "The set" });
        if (vStory.Scenes.Any(aScene => aScene.Props.Length > 0))
            vSubjects.Add(new() { Name = "prop_object", Description = "The object" });
        var vShots = vStory.Scenes.Select(_ => new FilmShot(4, "50 mm", "Locked off", "Eye level", "Turn.", "")).ToArray();
        var vSequence = new FilmSequence(vSubjects.Select(aItem => aItem.Name).ToArray(), "Room", "Hands", "Still",
            "Saved", "Match", vShots, "Wind", "Mirror", "Keep left");
        var vDraft = FilmLook.Apply(new("ARRI Alexa", vSubjects, [vSequence]), aSettings!);
        FilmPrompt.Validate(vDraft, vStory);
        return Task.FromResult(vDraft);
    }
}

/// <summary>Stand-ins for the voice, the speech check, the video program and the tune. A spoken line's WAV and a clip carry their words as text, so what is "heard" is what was asked for unless a test says otherwise.</summary>
internal sealed class FakeCartoonStudio : ICartoonStudio
{
    public List<string> Log { get; } = new();

    public List<(string Words, byte[] Sample, long Seed)> Spoken { get; } = new();

    /// <summary>Where the pretended programs say they are.</summary>
    public IReadOnlyList<string> Addresses { get; set; } = ["http://127.0.0.1:8188"];

    /// <summary>How long a spoken line lasts (2.5 seconds at first).</summary>
    public Func<string, double> SpeakSeconds { get; set; } = _ => 2.5;

    public List<ClipRequest> Clips { get; } = new();

    public List<byte[][]> ClipSounds { get; } = new();

    /// <summary>What a clip says instead of its words: the clip's count from 0, its words, and the words heard.</summary>
    public Func<int, string, string> ClipSays { get; set; } = (_, aWords) => aWords;

    /// <summary>What a spoken line says instead of its words.</summary>
    public Func<int, string, string> VoiceSays { get; set; } = (_, aWords) => aWords;

    public List<ClipRequest> FirstPictures { get; } = new();

    public Task<byte[]> FirstPictureAsync(ClipRequest aRequest, CancellationToken aStop)
    {
        FirstPictures.Add(aRequest);
        return Task.FromResult("picture"u8.ToArray());
    }

    public string? Problem { get; set; }

    public string? TuneProblem { get; set; }

    /// <summary>Called before each clip; a test may wait or throw here.</summary>
    public Func<int, CancellationToken, Task> BeforeClip { get; set; } = (_, _) => Task.CompletedTask;

    public Task<string?> ProblemAsync(bool aSpeaks, CancellationToken aCancellationToken) => Task.FromResult(Problem);

    public Task<byte[]> SpeakAsync(string aWords, string aLanguage, byte[] aSample, long aSeed, CancellationToken aCancellationToken, Func<CancellationToken, Task<string?>>? aRefuses = null)
        => SpeakInTurnAsync(aWords, aSample, aSeed, aRefuses, aCancellationToken);

    /// <summary>Called while a line waits for its turn, before the last question about its recording; a test may change something here.</summary>
    public Func<int, Task> BeforeSpeak { get; set; } = _ => Task.CompletedTask;

    private async Task<byte[]> SpeakInTurnAsync(string aWords, byte[] aSample, long aSeed, Func<CancellationToken, Task<string?>>? aRefuses, CancellationToken aStop)
    {
        await BeforeSpeak(Spoken.Count);
        if (aRefuses is not null && await aRefuses(aStop) is { } vNo)
        {
            throw new TrStudio.Engine.Providers.LocalVoice.LocalVoiceException(vNo);
        }

        Log.Add("speak " + aWords);
        Spoken.Add((aWords, aSample, aSeed));
        return CartoonKit.Wav(SpeakSeconds(aWords), Spoken.Count);
    }

    public Task<CartoonHeard> HearAsync(byte[] aSound, string aWords, string aLanguage, CancellationToken aCancellationToken)
    {
        var vIsClip = aSound.AsSpan().StartsWith("clip"u8);
        var vSays = vIsClip ? ClipSays(Clips.Count - 1, aWords) : VoiceSays(Spoken.Count - 1, aWords);
        var vWords = vSays.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select((aWord, aIndex) => new HeardWord(aWord, aIndex * 0.4, (aIndex * 0.4) + 0.3)).ToList();
        return Task.FromResult(new CartoonHeard(vWords, vWords));
    }

    public Task FreeMemoryAsync(CancellationToken aCancellationToken)
    {
        Log.Add("free");
        return Task.CompletedTask;
    }

    public async Task<ClipResult> MakeClipAsync(ClipRequest aRequest, CancellationToken aCancellationToken)
    {
        await BeforeClip(Clips.Count, aCancellationToken);
        Log.Add("clip");
        Clips.Add(aRequest);
        ClipSounds.Add(aRequest.ReferenceAudio.Select(File.ReadAllBytes).ToArray());
        await File.WriteAllTextAsync(aRequest.OutputPath, $"clip {Clips.Count}", aCancellationToken);
        return new ClipResult(aRequest.OutputPath, TimeSpan.FromSeconds(1), null);
    }

    public Task<(byte[]? Tune, string? Problem)> MakeTuneAsync(double aSeconds, long aSeed, CancellationToken aCancellationToken)
        => Task.FromResult<(byte[]?, string?)>(TuneProblem is null ? ("tune"u8.ToArray(), null) : (null, TuneProblem));
}

/// <summary>Opens the stand-in files: a clip lasts five seconds, a joined film what the joiner was asked for.</summary>
internal sealed class FakeCartoonMedia : ICartoonMedia
{
    private readonly FakeCartoonComposer objComposer;

    public FakeCartoonMedia(FakeCartoonComposer aComposer) => objComposer = aComposer;

    public double FilmIsShortBy { get; set; }

    public Task<CartoonFileFacts> MeasureAsync(string aPath, CancellationToken aCancellationToken = default)
        => Task.FromResult(aPath.EndsWith("film.mp4", StringComparison.Ordinal)
            ? new CartoonFileFacts(true, objComposer.Calls[^1].Segments.Sum(aSegment => aSegment.Seconds) - FilmIsShortBy, 1080, 1920, true)
            : new CartoonFileFacts(File.Exists(aPath), 5, 480, 864, true));

    public Task<CartoonTrack?> ReadSoundAsync(string aPath, CancellationToken aCancellationToken = default)
        => Task.FromResult<CartoonTrack?>(new CartoonTrack(new float[CartoonTrack.Rate]));

    public Task<CartoonFrames?> FramesAsync(string aPath, int aWidth, int aHeight, CancellationToken aCancellationToken = default) => throw new NotSupportedException();
}

/// <summary>Joins nothing; keeps what it was asked to join.</summary>
internal sealed class FakeCartoonComposer : IEpisodeComposer
{
    public string Name => "fake joiner";

    public bool IsAvailable => true;

    public List<EpisodeComposition> Calls { get; } = new();

    /// <summary>The sound each film was joined with; its file is gone afterwards.</summary>
    public List<byte[]> Sounds { get; } = new();

    public async Task<EpisodeComposeResult> ComposeAsync(EpisodeComposition aComposition, CancellationToken aCancellationToken = default)
    {
        Calls.Add(aComposition);
        if (aComposition.Voices is [{ } vSound, ..] && File.Exists(vSound.AudioPath))
        {
            Sounds.Add(await File.ReadAllBytesAsync(vSound.AudioPath, aCancellationToken));
        }

        await File.WriteAllTextAsync(aComposition.OutputPath, $"film {Calls.Count}", aCancellationToken);
        return new EpisodeComposeResult(true, 0, 1080, 1920, null);
    }
}

/// <summary>The text model setting: none chosen, or a stand-in model.</summary>
internal sealed class FakeTextModel : ITextModelSource
{
    public ILlmProvider? Model { get; set; }

    public Task<(ILlmProvider Provider, string ModelId)?> GetAsync(CancellationToken aCancellationToken = default) => Task.FromResult<(ILlmProvider, string)?>(null);

    public Task<(ILlmProvider? Provider, string Problem)> GetChosenLocalAsync(CancellationToken aCancellationToken = default)
        => Task.FromResult((Model, Model is null ? RegistryTextModelSource.NoneChosen : string.Empty));
}

/// <summary>An engine with the stand-ins and made-up characters.</summary>
internal sealed class CartoonKit : IAsyncDisposable
{
    public const string UserId = "cartoon-user";

    private CartoonKit(DesktopEngine aEngine, FakeCartoonStudio aStudio, FakeCartoonComposer aComposer, FakeCartoonMedia aMedia, FakeTextModel aText)
    {
        Engine = aEngine;
        Studio = aStudio;
        Composer = aComposer;
        Media = aMedia;
        Text = aText;
    }

    public DesktopEngine Engine { get; }

    public FakeCartoonStudio Studio { get; }

    public FakeCartoonComposer Composer { get; }

    public FakeCartoonMedia Media { get; }

    public FakeTextModel Text { get; }

    public CartoonMaker Maker => Engine.Host.Services.GetRequiredService<CartoonMaker>();

    public static async Task<CartoonKit> StartAsync(string? aFolder = null, FakeCartoonStudio? aStudio = null, Action<IServiceCollection>? aConfigure = null)
    {
        var vStudio = aStudio ?? new FakeCartoonStudio();
        var vComposer = new FakeCartoonComposer();
        var vMedia = new FakeCartoonMedia(vComposer);
        var vText = new FakeTextModel();
        var vEngine = await DesktopEngine.StartAsync(aFolder, aConfigure: aServices =>
        {
            aServices.Replace(ServiceDescriptor.Singleton<ICartoonStudio>(vStudio));
            aServices.Replace(ServiceDescriptor.Singleton<IFilmWriter>(new CartoonTestWriter()));
            aServices.Replace(ServiceDescriptor.Singleton<IFilmPictures>(new FilmPlanTests.Studio()));
            aServices.Replace(ServiceDescriptor.Singleton<IEpisodeComposer>(vComposer));
            aServices.Replace(ServiceDescriptor.Singleton<ICartoonMedia>(vMedia));
            aServices.Replace(ServiceDescriptor.Singleton<ITextModelSource>(vText));
            aConfigure?.Invoke(aServices);
        });
        return new CartoonKit(vEngine, vStudio, vComposer, vMedia, vText);
    }

    /// <summary>
    /// Keeps a made-up character with a picture and a voice sample whose bytes carry the name. The voice is one TrStudio's Local voice
    /// spoke, unless a test names another origin (an uploaded recording is a real person's voice, check of 31 Dec 2026).
    /// </summary>
    public async Task AddAsync(string aName, string aLook, bool aPicture = true, bool aVoice = true, bool aReal = false, string aVoiceModel = TrStudio.Engine.Domain.Characters.CharacterVoiceOrigin.SpokenModelId)
    {
        var vServices = Engine.Host.Services;
        await vServices.GetRequiredService<ICharacterRepository>().InsertAsync(new Character
        {
            CharacterId = Guid.NewGuid(),
            UserId = UserId,
            Name = aName,
            Description = aLook,
            Realism = CharacterRealism.Stylized,
            IsRealPerson = aReal,
            ReferenceAssetsJson = aPicture ? JsonSerializer.Serialize(new[] { await KeepAsync("image", "picture of " + aName, ".png") }) : "[]",
            VoiceSampleAssetId = aVoice ? await KeepAsync("audio", "voice of " + aName, ".wav", aVoiceModel) : null,
            CreatedUtc = DateTime.UtcNow,
            UpdatedUtc = DateTime.UtcNow
        });
    }

    /// <summary>What the owner does on each card: chooses Adult and gives the consent for the recording that is on it.</summary>
    public async Task ConsentAsync()
    {
        var vCharacters = Engine.Host.Services.GetRequiredService<ICharacterRepository>();
        foreach (var vPerson in (await vCharacters.ListAsync(UserId)).Where(aPerson => aPerson.VoiceSampleAssetId is not null))
        {
            (vPerson.AgeChoice, vPerson.AgeChosenUtc) = (CharacterAge.Adult, DateTime.UtcNow.AddMinutes(-1));
            await vCharacters.UpdateAsync(vPerson, UserId);
            await Engine.Host.Services.GetRequiredService<TrStudio.Engine.Domain.Characters.CharacterVoiceConsentService>().GiveAsync(vPerson.CharacterId, vPerson.VoiceSampleAssetId!.Value, UserId);
        }
    }

    private async Task<Guid> KeepAsync(string aKind, string aContent, string aExtension, string? aModel = null)
    {
        var vId = Guid.NewGuid();
        var vPath = Path.Combine(Engine.Folder, vId.ToString("N") + aExtension);
        await File.WriteAllTextAsync(vPath, aContent);
        await Engine.Host.Services.GetRequiredService<IAssetRepository>().InsertAsync(new GeneratedAsset { AssetId = vId, UserId = UserId, Kind = aKind, StoragePath = vPath, ModelId = aModel ?? string.Empty, CreatedUtc = DateTime.UtcNow });
        return vId;
    }

    /// <summary>Presses Make cartoon and waits until the work has ended.</summary>
    public async Task<CartoonAnswer> MakeAsync(string aText, string? aFile = null)
    {
        var vAnswer = await Maker.MakeAsync(new CartoonMakeRequest(null, aText, aFile, Cartoon: true), UserId);
        await Maker.IdleAsync();
        return vAnswer;
    }

    public async Task<CartoonReelView> OnlyAsync() => Assert.Single(await Maker.ListAsync(UserId));

    /// <summary>Two people, two scenes: one alone, then the second walks in and each speaks once.</summary>
    public static string TwoScenes() => JsonSerializer.Serialize(new
    {
        title = "The Lost Kite",
        language = "Hindi",
        look = new Dictionary<string, string> { ["tara"] = "a green frock" },
        scenes = new object[]
        {
            new { people = new[] { "Gopi" }, place = "A sunny rooftop.", staging = "Gopi stands at the wall, both hands empty.", props = "a string on the floor", action = "Gopi looks for his kite and says in {lang}: {0}", lines = new[] { new[] { "Gopi", "मेरी पतंग कहाँ गई" } } },
            new { people = new[] { "Gopi", "Tara" }, place = "The same rooftop.", staging = "Tara holds a red kite in her right hand.", action = "Tara walks in from the left.", lines = new[] { new[] { "Tara", "यह लो तुम्हारी पतंग" }, new[] { "Gopi", "धन्यवाद तारा दीदी" } } }
        }
    });

    /// <summary>A quiet 16 bit WAV, different for each number.</summary>
    public static byte[] Wav(double aSeconds, int aNumber) => CartoonSound.Write(Enumerable.Repeat(aNumber / 1000f, (int)(aSeconds * 24000)).ToArray(), 1, 24000);

    public async ValueTask DisposeAsync() => await Engine.DisposeAsync();
}

/// <summary>A stand-in text model: every chat gets the same answer.</summary>
public class StubTextModel : System.Reflection.DispatchProxy
{
    private string objAnswer = string.Empty;

    public static ILlmProvider Create(string aAnswer)
    {
        var vModel = Create<ILlmProvider, StubTextModel>();
        ((StubTextModel)(object)vModel).objAnswer = aAnswer;
        return vModel;
    }

    protected override object? Invoke(System.Reflection.MethodInfo? aMethod, object?[]? aArguments)
        => aMethod?.Name == "ChatAsync" ? Task.FromResult(new TechieRag.Models.LlmResponse { Content = objAnswer, Usage = null! }) : null;
}
