using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Jobs;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Domain.Video;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Engine.Providers;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>Reads how much memory the Mac is using right now, in gigabytes (for the worst-moment column of a spoken line).</summary>
public interface ILocalMemoryProbe
{
    /// <summary>Reads the memory in use.</summary>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The gigabytes in use, or null when it cannot be read now.</returns>
    Task<decimal?> ReadUsedGbAsync(CancellationToken aCancellationToken);
}

/// <summary>
/// Reads the Mac's memory in use from ComfyUI's own <c>/system_stats</c> (a read-only look; total minus free), the same
/// measure the ComfyUI calls record, so the memory column of a spoken line is comparable with a picture's or a clip's.
/// </summary>
public sealed class ComfyMemoryProbe : ILocalMemoryProbe
{
    private readonly ComfyApiClient objClient;

    /// <summary>Initialises the probe.</summary>
    /// <param name="aHttpClientFactory">Factory of the ComfyUI HTTP client.</param>
    /// <param name="aOptions">The ComfyUI options (its address).</param>
    public ComfyMemoryProbe(IHttpClientFactory aHttpClientFactory, ComfyUiOptions aOptions)
    {
        objClient = new ComfyApiClient(aHttpClientFactory, aOptions);
    }

    /// <inheritdoc />
    public async Task<decimal?> ReadUsedGbAsync(CancellationToken aCancellationToken)
    {
        try
        {
            return (await objClient.GetMemoryAsync(aCancellationToken).ConfigureAwait(false))?.RamUsedGb;
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            return null;
        }
    }
}

/// <summary>What the finished file is made of on Local, in order (see <see cref="LocalEpisodeMaker.BuildJoinAsync"/>).</summary>
/// <param name="Segments">One stretch per clip call, in order (the hook and closing cards are the runner's).</param>
/// <param name="Voices">Each shot's spoken line and where it starts in the finished file.</param>
/// <param name="MadeShots">The shot numbers that are in the video.</param>
/// <param name="ShotSeconds">Each made shot's seconds (the script's, or the speech's when that is longer).</param>
public sealed record LocalJoin(IReadOnlyList<EpisodeSegment> Segments, IReadOnlyList<EpisodeVoice> Voices, IReadOnlySet<int> MadeShots, IReadOnlyDictionary<int, double> ShotSeconds);

/// <summary>
/// Makes an episode on Local (owner brief of 2 Dec 2026, BRD-279 to BRD-284). In order: each character's picture once (on the
/// chosen character-picture model, kept for the series); each shot's spoken line as speech from the local voice (one voice per
/// character, a fixed seed each); then for every shot a picture from the keep-the-face model at 1280 by 704 starting from the
/// speaking character's picture, and its clip from the Local video model (24 frames a second, at most 121 frames, about 5
/// seconds, per call; a longer shot is several calls, each starting from the last frame of the one before). Every call is one
/// after another, never two at once; each is a row of the run's call table (price 0, sent, received, time taken, memory). Each
/// step's file is kept on its row, so a stop, an error or closing the app loses nothing: pressing Make episode again makes only
/// the steps that have no file, and a ComfyUI job already sent is looked at before anything is sent again.
/// </summary>
public sealed partial class LocalEpisodeMaker
{
    private static readonly JsonSerializerOptions cJson = new(JsonSerializerDefaults.Web);

    private readonly IServiceProvider objServices;
    private readonly IEpisodeRepository objRepository;
    private readonly IJobOrchestrator objOrchestrator;
    private readonly IAssetRepository objAssets;
    private readonly IAssetStorage objStorage;
    private readonly ILogger<LocalEpisodeMaker> objLogger;

    /// <summary>Initialises the maker.</summary>
    /// <param name="aServices">The services (the voice, the frame reader and the memory probe are looked up when needed).</param>
    /// <param name="aRepository">The episode store.</param>
    /// <param name="aOrchestrator">The job pipeline.</param>
    /// <param name="aAssets">The library of made files.</param>
    /// <param name="aStorage">Where made files are written.</param>
    /// <param name="aLogger">The logger.</param>
    public LocalEpisodeMaker(
        IServiceProvider aServices,
        IEpisodeRepository aRepository,
        IJobOrchestrator aOrchestrator,
        IAssetRepository aAssets,
        IAssetStorage aStorage,
        ILogger<LocalEpisodeMaker> aLogger)
    {
        objServices = aServices;
        objRepository = aRepository;
        objOrchestrator = aOrchestrator;
        objAssets = aAssets;
        objStorage = aStorage;
        objLogger = aLogger;
    }

    /// <summary>How often a call's job is looked at while it runs.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>How often the Mac's memory is read while a spoken line is made.</summary>
    public TimeSpan MemorySampleInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>The state of one press of Make episode.</summary>
    private sealed class Context
    {
        public required EpisodeRun Run { get; init; }

        public required EpisodeScriptFile Script { get; init; }

        public required EpisodePartInfo Part { get; init; }

        public required List<EpisodeCall> Calls { get; init; }

        public required CancellationToken Stop { get; init; }

        public RegistryModel? PictureModel { get; set; }

        public RegistryModel? KeepFaceModel { get; set; }

        public RegistryModel? VideoModel { get; init; }

        public Dictionary<string, Guid> Pictures { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The Character library card each story name is made from, so the safety check judges that same character.</summary>
        public Dictionary<string, Guid> CharacterIds { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<int, FilmTake> FilmShots { get; } = new();
        public Dictionary<string, CartoonPerson> Samples { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Each character's full look (BRD-292), as kept on Character library.</summary>
        public Dictionary<string, string> Looks { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string? LastFailure { get; set; }

        public List<string> VoiceProblems { get; } = new();
    }

    /// <summary>Makes every step of the run that has no file yet; returns the notes about voice lines left out (empty when all spoke).</summary>
    /// <param name="aRun">The run (its takes are one per shot).</param>
    /// <param name="aScript">The script with the one part.</param>
    /// <param name="aStop">Stops after the call in flight is let go.</param>
    /// <param name="aOnlyShot">When set (Make this shot again, BRD-298), only this shot is made; the others are left as they are.</param>
    /// <returns>Plain notes about lines left without voice.</returns>
    public async Task<IReadOnlyList<string>> MakeAsync(EpisodeRun aRun, EpisodeScriptFile aScript, CancellationToken aStop, int? aOnlyShot = null)
    {
        if (OnThisMac(aRun))
        {
            return await MakeOnThisMacAsync(aRun, aScript, aOnlyShot, aStop).ConfigureAwait(false);
        }

        var vCatalog = objServices.GetRequiredService<IModelCatalogService>();
        var vModels = await vCatalog.ListKnownAsync(aStop).ConfigureAwait(false);
        var vFilmShot = IsFilm(aRun);
        var vVideo = vModels.FirstOrDefault(aModel => aModel.Id == aRun.VideoModelId);
        if (vVideo is null && !vFilmShot)
        {
            throw new InvalidOperationException("The video model is no longer in TrStudio. Pick another one.");
        }

        // Owner run of 31 Dec 2026: on TechieRag only the first pictures come from ComfyUI, so its talking node is not asked for.
        if (vFilmShot && await objServices.GetRequiredService<FilmClips>().ReadyProblemAsync(!OnTechieRag(aRun), aStop).ConfigureAwait(false) is { } vClipsProblem)
        {
            throw new InvalidOperationException(vClipsProblem);
        }
        var vContext = new Context
        {
            Run = aRun,
            Script = aScript,
            Part = aScript.Parts[0],
            Calls = (await objRepository.ListCallsAsync(aRun.EpisodeRunId, aRun.UserId, CancellationToken.None).ConfigureAwait(false)).ToList(),
            Stop = aStop,
            VideoModel = vVideo,
            PictureModel = vModels.FirstOrDefault(aModel => aModel.Id == aRun.PictureModelId),
            KeepFaceModel = vModels.FirstOrDefault(aModel => aModel.Id == aRun.KeepFaceModelId)
        };

        // A shot left out earlier (ComfyUI was down, say) is tried again; finished steps are kept.
        foreach (var vLeftOut in aRun.Takes.Where(aTake => aTake.State == EpisodeStates.Skipped && IsWanted(aTake, aOnlyShot)))
        {
            vLeftOut.State = EpisodeStates.Pending;
            vLeftOut.Attempts = 0;
            vLeftOut.Note = null;
            await objRepository.UpdateTakeAsync(vLeftOut, CancellationToken.None).ConfigureAwait(false);
        }

        // REQ-FN-162: a recorded line is never laid over a clip, so the Local voice is used only to make the voice clips a film shot is given.
        var vVoice = string.Equals(aRun.Voice, "local", StringComparison.OrdinalIgnoreCase) && vFilmShot;
        if (vVoice)
        {
            var vClient = objServices.GetService<LocalVoiceClient>() ?? throw new InvalidOperationException("The local voice is not available in this build.");
            var vHealth = await vClient.CheckAsync(aStop).ConfigureAwait(false);
            if (!vHealth.Ready)
            {
                throw new InvalidOperationException(LocalEpisodePlan.VoiceProblem(vHealth));
            }

            // REQ-UI-189: a language with its own speech model needs that model to answer before anything is made.
            if (objServices.GetService<LanguageVoiceSettings>() is { } vLanguageVoices && await vLanguageVoices.AddressAsync(aScript.Language, aStop).ConfigureAwait(false) is not null)
            {
                var vOwn = await (await vLanguageVoices.ClientForAsync(aScript.Language, aStop).ConfigureAwait(false)).CheckAsync(aStop).ConfigureAwait(false);
                if (!vOwn.Ready)
                {
                    throw new InvalidOperationException($"The {aScript.Language} speech model is not ready: {vOwn.Message}");
                }
            }
        }

        aRun.State = EpisodeStates.Characters;
        await objRepository.UpdateRunAsync(aRun, CancellationToken.None).ConfigureAwait(false);
        if (aScript.Cartoon is { } vCartoon)
            await FilmPicturesAsync(vContext, vCartoon);
        else
            await CharacterPicturesAsync(vContext).ConfigureAwait(false);

        aRun.State = EpisodeStates.Running;
        await objRepository.UpdateRunAsync(aRun, CancellationToken.None).ConfigureAwait(false);
        var vShots = vContext.Part.Shots.Where(aShot => aShot.Seconds > 0).ToDictionary(aShot => aShot.ShotNumber);
        if (vVoice)
        {
            foreach (var vTake in aRun.Takes.OrderBy(aTake => aTake.TakeIndex).Where(aTake => IsWanted(aTake, aOnlyShot)))
            {
                aStop.ThrowIfCancellationRequested();
                var vShot = ShotOf(vShots, vTake);
                if (vShot is { Spoken.Length: > 0 })
                {
                    await VoiceShotAsync(vContext, vTake, vShot).ConfigureAwait(false);
                }
            }
        }

        foreach (var vTake in aRun.Takes.OrderBy(aTake => aTake.TakeIndex).Where(aTake => IsWanted(aTake, aOnlyShot)))
        {
            aStop.ThrowIfCancellationRequested();
            if (vTake.State == EpisodeStates.Succeeded)
            {
                continue;
            }

            var vShot = ShotOf(vShots, vTake) ?? throw new InvalidOperationException($"Shot {vTake.TakeIndex} is no longer in the script.");
            if (vFilmShot)
            {
                await MakeFilmShotAsync(vContext, vTake, vShot, aRun.Takes.Count).ConfigureAwait(false);
            }
            else if (vShot.Spoken.Trim().Length > 0)
            {
                // REQ-FN-162: a Local video model that cannot speak (ComfyUI video) makes only shots without lines.
                await LeaveOutAsync(vContext, vTake, "this video model cannot speak, so a shot with a spoken line is not made on it; choose film shots for talking shots").ConfigureAwait(false);
            }
            else
            {
                await MakeShotAsync(vContext, vTake, vShot).ConfigureAwait(false);
            }
        }

        return vContext.VoiceProblems;
    }

    /// <summary>Gathers what the finished file is made of: each made shot's clip calls in order and its spoken line at the shot's start.</summary>
    /// <param name="aRun">The run.</param>
    /// <param name="aStartSeconds">Where the first shot starts in the finished file (after the hook card).</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>The segments, voices, made shots and each shot's seconds.</returns>
    /// <exception cref="InvalidOperationException">A kept clip is no longer in the library; it is made again next time.</exception>
    public async Task<LocalJoin> BuildJoinAsync(EpisodeRun aRun, double aStartSeconds, CancellationToken aStop)
    {
        var vCalls = await objRepository.ListCallsAsync(aRun.EpisodeRunId, aRun.UserId, CancellationToken.None).ConfigureAwait(false);
        var vSegments = new List<EpisodeSegment>();
        var vVoices = new List<EpisodeVoice>();
        var vMade = new HashSet<int>();
        var vSeconds = new Dictionary<int, double>();
        var vAt = aStartSeconds;
        foreach (var vTake in aRun.Takes.OrderBy(aTake => aTake.TakeIndex).Where(aTake => aTake.State == EpisodeStates.Succeeded))
        {
            var vShotNumber = (JsonSerializer.Deserialize<List<int>>(vTake.ShotsJson) ?? new List<int>()).FirstOrDefault();
            if (IsFilm(aRun))
            {
                // Film shots: each clip carries its own sound (the voice line's words), so no voice track is laid under it.
                List<EpisodeSegment> vFilmSegments;
                try
                {
                    vFilmSegments = await FilmSegmentsAsync(aRun, vCalls, vShotNumber, aStop).ConfigureAwait(false);
                }
                catch (InvalidOperationException)
                {
                    vTake.State = EpisodeStates.Pending;
                    vTake.AssetId = null;
                    await objRepository.UpdateTakeAsync(vTake, CancellationToken.None).ConfigureAwait(false);
                    throw;
                }

                if (OnThisMac(aRun))
                {
                    vVoices.AddRange(await UnderAsync(aRun, vCalls.ToList(), vShotNumber, vFilmSegments, vAt, aStop).ConfigureAwait(false));
                }

                vSegments.AddRange(vFilmSegments);
                var vFilmSeconds = vFilmSegments.Sum(aSegment => aSegment.Seconds);
                vMade.Add(vShotNumber);
                vSeconds[vShotNumber] = vFilmSeconds;
                vAt += vFilmSeconds;
                continue;
            }

            var vParts = LocalEpisodePlan.Parts(vTake.Seconds);
            var vShotSegments = new List<EpisodeSegment>();
            for (var vIndex = 1; vIndex <= vParts.Count; vIndex++)
            {
                var vCall = DoneCall(vCalls, LocalEpisodePlan.ClipStep(vShotNumber, vIndex));
                var vClip = vCall?.AssetId is { } vId ? await objAssets.GetAsync(vId, aRun.UserId, aStop).ConfigureAwait(false) : null;
                if (vClip is null || !File.Exists(vClip.StoragePath))
                {
                    // Deleted from Gallery: make the shot's clip again next time.
                    if (vCall is not null)
                    {
                        vCall.AssetId = null;
                        await objRepository.UpdateCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
                    }

                    vTake.State = EpisodeStates.Pending;
                    vTake.AssetId = null;
                    await objRepository.UpdateTakeAsync(vTake, CancellationToken.None).ConfigureAwait(false);
                    throw new InvalidOperationException($"the clip of shot {vShotNumber} is no longer in the library; it will be made again");
                }

                vShotSegments.Add(EpisodeSegment.Clip(vClip.StoragePath, vParts[vIndex - 1].Seconds));
            }

            // REQ-FN-162: no separate voice track is mixed under a ComfyUI clip (it makes only shots without lines).
            vSegments.AddRange(vShotSegments);
            vMade.Add(vShotNumber);
            vSeconds[vShotNumber] = vTake.Seconds;
            vAt += vTake.Seconds;
        }

        return new LocalJoin(vSegments, vVoices, vMade, vSeconds);
    }

    private static EpisodeShotInfo? ShotOf(IReadOnlyDictionary<int, EpisodeShotInfo> aShots, EpisodeTake aTake)
        => (JsonSerializer.Deserialize<List<int>>(aTake.ShotsJson) ?? new List<int>()).Select(aNumber => aShots.GetValueOrDefault(aNumber)).FirstOrDefault(aShot => aShot is not null);

    private static EpisodeCall? DoneCall(IEnumerable<EpisodeCall> aCalls, string aKey)
        => aCalls.Where(aCall => aCall.StepKey == aKey && aCall.AssetId is not null).OrderBy(aCall => aCall.CallIndex).LastOrDefault();

    // ----- characters ------------------------------------------------------------------------------------------------

    /// <summary>
    /// One picture per character of the series, made once on the chosen character-picture model and kept for every part. The
    /// character's full look (BRD-292) is worked out from the story by <see cref="CharacterLook"/> the first time, kept as the
    /// character's description on Character library (where it can be changed; nothing waits for it), and every prompt carries it.
    /// A kept picture is made again when the look it was made from has changed.
    /// </summary>
    private async Task CharacterPicturesAsync(Context aContext)
    {
        var vRun = aContext.Run;
        var vCharacters = objServices.GetService<TrStudio.Models.Services.ICharacterService>();
        var vStory = CharacterLook.StoryText(aContext.Script);
        var vNames = aContext.Part.Shots.Where(aShot => aShot.Seconds > 0).SelectMany(aShot => aShot.Characters).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var vName in vNames)
        {
            aContext.Stop.ThrowIfCancellationRequested();
            var vInfo = aContext.Script.Characters.FirstOrDefault(aCharacter => string.Equals(aCharacter.Name, vName, StringComparison.OrdinalIgnoreCase));
            if (vInfo is null || vInfo.Look.Length == 0)
            {
                continue;
            }

            var vStored = await objRepository.GetCharacterAsync(vRun.SeriesKey, vInfo.Name, vRun.UserId, aContext.Stop).ConfigureAwait(false);

            // The full look: the one kept on Character library (the creator may have changed it), else worked out from the story.
            var vCharacterId = vStored?.CharacterId;
            var vLibrary = vCharacterId is { } vId && vCharacters is not null ? await vCharacters.GetAsync(vId, vRun.UserId, aContext.Stop).ConfigureAwait(false) : null;
            if (vLibrary is null && vCharacters is not null)
            {
                // A character already on Character library under this series' name (e.g. "Meera (The Tea Stall)") is used, look and all.
                var vLibraryName = $"{vInfo.Name} ({vRun.Title})";
                vLibrary = (await vCharacters.ListAsync(vRun.UserId, aContext.Stop).ConfigureAwait(false))
                    .FirstOrDefault(aCharacter => string.Equals(aCharacter.Name.Trim(), vLibraryName, StringComparison.OrdinalIgnoreCase));
                vCharacterId = vLibrary?.CharacterId;
            }

            // BRD-379: a real person's saved card is shown realistically only while the agreement for its photo stands.
            if (vLibrary is not null && objServices.GetService<CharacterLikenessRule>() is { } vLikeness && objServices.GetService<ICharacterRepository>() is { } vCards
                && await vCards.GetAsync(vLibrary.CharacterId, vRun.UserId, aContext.Stop).ConfigureAwait(false) is { Realism: CharacterRealism.Photoreal } vCard
                && await vLikeness.RefusalAsync(vCard, vRun.UserId, aContext.Stop).ConfigureAwait(false) is { } vNotAgreed)
            {
                throw new InvalidOperationException(vNotAgreed);
            }

            var vLook = !string.IsNullOrWhiteSpace(vLibrary?.Description) ? vLibrary!.Description!.Trim() : CharacterLook.Compose(vInfo.Name, vInfo.Look, vStory);
            if (vLibrary is null && vCharacters is not null)
            {
                var vCreated = await vCharacters.CreateAsync(new CharacterUpsertRequest
                {
                    Name = $"{vInfo.Name} ({vRun.Title})",
                    Description = vLook,
                    Realism = CharacterRealism.Photoreal,
                    IsAdult = true
                }, vRun.UserId, aContext.Stop).ConfigureAwait(false);
                vCharacterId = vCreated.CharacterId;
            }

            aContext.Looks[vInfo.Name] = vLook;
            if (vCharacterId is { } vUsed)
            {
                aContext.CharacterIds[vInfo.Name] = vUsed;
            }
            if (vStored?.PictureAssetId is { } vKept && string.Equals(vStored.Look, vLook, StringComparison.Ordinal)
                && await objAssets.GetAsync(vKept, vRun.UserId, aContext.Stop).ConfigureAwait(false) is not null)
            {
                aContext.Pictures[vInfo.Name] = vKept;
                continue;
            }

            var vModel = aContext.PictureModel ?? throw new InvalidOperationException(
                $"{vInfo.Name} has no picture yet and no character-picture model is chosen. Add one on ComfyUI models (purpose: character picture), then press Make episode.");
            var vStyle = string.IsNullOrWhiteSpace(vRun.StyleText) ? string.Empty : " " + vRun.StyleText.Trim().TrimEnd('.') + ".";
            var vPrompt = $"Photograph of {vLook.TrimEnd('.')}. Front-facing portrait, head and shoulders, face fully visible, looking at the camera. "
                + $"Realistic, well-lit, good-looking still from an Indian web series: soft key light, natural skin texture, sharp focus, softly blurred warm background.{vStyle}";
            // The step's key carries the look, so a changed look is a new picture and the old one stays in the library.
            var vKey = LocalEpisodePlan.CharacterKey(vInfo.Name) + ":" + LocalEpisodePlan.StableSeed(vLook).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var vAsset = await JobStepAsync(aContext, null, vKey, "picture", $"{vInfo.Name}'s picture", vModel, "image",
                () => Task.FromResult(Params(("prompt", vPrompt), ("seed", LocalEpisodePlan.StableSeed(vInfo.Name))))).ConfigureAwait(false);
            if (vAsset is null)
            {
                throw new InvalidOperationException($"{vInfo.Name}'s picture could not be made: {aContext.LastFailure}");
            }

            if (vCharacterId is { } vLibraryId && aContext.Calls.LastOrDefault(aCall => aCall.StepKey == vKey && aCall.AssetId == vAsset) is { JobId: var vJob } && vJob != Guid.Empty)
            {
                try
                {
                    await objServices.GetRequiredService<CharacterPictureService>().AttachAsync(vLibraryId, vJob, vRun.UserId, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception vException) when (vException is not OperationCanceledException)
                {
                    // Best effort: the episode keeps its own record of the picture; only the library card misses it.
                    objLogger.LogWarning("The picture of {Name} was not put on its Character library card: {Message}", vInfo.Name, vException.Message);
                }
            }

            await objRepository.SaveCharacterAsync(new EpisodeCharacter
            {
                UserId = vRun.UserId,
                SeriesKey = vRun.SeriesKey,
                Name = vInfo.Name,
                Look = vLook,
                CharacterId = vCharacterId,
                PictureAssetId = vAsset,
                CostUsd = 0m,
                CreatedUtc = DateTime.UtcNow
            }, CancellationToken.None).ConfigureAwait(false);
            aContext.Pictures[vInfo.Name] = vAsset.Value;
        }
    }

    // ----- one shot --------------------------------------------------------------------------------------------------

    private async Task MakeShotAsync(Context aContext, EpisodeTake aTake, EpisodeShotInfo aShot)
    {
        var vRun = aContext.Run;
        aTake.State = EpisodeStates.Running;
        aTake.StartedUtc = DateTime.UtcNow;
        aTake.Note = null;
        var vSpeech = DoneCall(aContext.Calls, LocalEpisodePlan.VoiceStep(aShot.ShotNumber))?.AudioSeconds;
        aTake.Seconds = LocalEpisodePlan.ShotSeconds(aShot.Seconds, vSpeech);
        await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);

        var (vWidth, vHeight) = LocalEpisodePlan.ClipSize(vRun.Orientation);
        var vStyle = string.IsNullOrWhiteSpace(vRun.StyleText) ? string.Empty : " " + vRun.StyleText.Trim().TrimEnd('.') + ".";
        var vSeen = aShot.Seen.Trim().TrimEnd('.') + "." + (EpisodeLanguages.StagingText(aShot) is { Length: > 0 } vStaging ? " " + vStaging : string.Empty) + vStyle;
        var vSeed = LocalEpisodePlan.StableSeed($"shot-{aShot.ShotNumber}");
        if (aContext.FilmShots.TryGetValue(aShot.ShotNumber, out var vFilm))
            vSeen = vFilm.Direction + " " + FilmLook.Visual(vSeen, aContext.Script.Cartoon == true);

        // The shot's picture: from the speaking character's picture (faces hold), or from the picture model when nobody is shown.
        Guid? vShotPicture;
        var vWho = LocalEpisodePlan.ReferenceCharacter(aShot);
        if (vWho is not null && aContext.Pictures.TryGetValue(vWho, out var vFace))
        {
            if (aContext.KeepFaceModel is { } vKeepFace)
            {
                vShotPicture = await JobStepAsync(aContext, aTake, LocalEpisodePlan.ShotPictureStep(aShot.ShotNumber), "picture", $"Shot {aShot.ShotNumber} picture ({vWho})", vKeepFace, "image",
                    () => Task.FromResult(Params(("prompt", $"{vSeen} {LocalEpisodePlan.KeepFaceSentence}"), ("referenceAssetId", vFace), ("width", vWidth), ("height", vHeight), ("seed", vSeed)))).ConfigureAwait(false);
            }
            else
            {
                // No keep-the-face model is saved: the character's own picture starts the clip, which still holds the face.
                vShotPicture = vFace;
            }
        }
        else if (aContext.PictureModel is { } vPictureModel)
        {
            vShotPicture = await JobStepAsync(aContext, aTake, LocalEpisodePlan.ShotPictureStep(aShot.ShotNumber), "picture", $"Shot {aShot.ShotNumber} picture", vPictureModel, "image",
                () => Task.FromResult(Params(("prompt", vSeen), ("width", vWidth), ("height", vHeight), ("seed", vSeed)))).ConfigureAwait(false);
        }
        else
        {
            await LeaveOutAsync(aContext, aTake, "no character-picture model is chosen for a shot with nobody in it").ConfigureAwait(false);
            return;
        }

        if (vShotPicture is null)
        {
            await LeaveOutAsync(aContext, aTake, $"the picture could not be made: {aContext.LastFailure}").ConfigureAwait(false);
            return;
        }

        // The clip: one call per 5 seconds; each next call starts from the last frame of the one before.
        var vParts = LocalEpisodePlan.Parts(aTake.Seconds);
        Guid? vFirstClip = null;
        Guid? vPrevious = null;
        for (var vIndex = 1; vIndex <= vParts.Count; vIndex++)
        {
            var vPart = vParts[vIndex - 1];
            var vStart = vPrevious;
            var vLabel = vParts.Count == 1 ? $"Shot {aShot.ShotNumber} clip" : $"Shot {aShot.ShotNumber} clip, part {vIndex} of {vParts.Count}";
            var vClip = await JobStepAsync(aContext, aTake, LocalEpisodePlan.ClipStep(aShot.ShotNumber, vIndex), "video", vLabel, aContext.VideoModel!, "video", async () =>
            {
                var vFrom = vStart is { } vPreviousClip ? await LastFrameAsync(aContext, vPreviousClip).ConfigureAwait(false) : vShotPicture.Value;
                return Params(("prompt", vSeen), ("sourceAssetId", vFrom), ("width", vWidth), ("height", vHeight), ("length", vPart.Frames), ("seed", vSeed));
            }).ConfigureAwait(false);
            if (vClip is null)
            {
                await LeaveOutAsync(aContext, aTake, $"the clip could not be made: {aContext.LastFailure}").ConfigureAwait(false);
                return;
            }

            vFirstClip ??= vClip;
            vPrevious = vClip;
        }

        aTake.AssetId = vFirstClip;
        aTake.JobId = aContext.Calls.LastOrDefault(aCall => aCall.StepKey?.StartsWith($"clip:{aShot.ShotNumber}:", StringComparison.Ordinal) == true && aCall.JobId != Guid.Empty)?.JobId;
        aTake.State = EpisodeStates.Succeeded;
        aTake.Note = null;
        aTake.FinishedUtc = DateTime.UtcNow;
        await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task LeaveOutAsync(Context aContext, EpisodeTake aTake, string aWhy)
    {
        aTake.State = EpisodeStates.Skipped;
        aTake.Note = aWhy;
        aTake.Attempts = EpisodeRunner.MaxAttempts;
        aTake.FinishedUtc = DateTime.UtcNow;
        await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
        objLogger.LogWarning("Episode {RunId} shot {Shot} left out: {Why}", aContext.Run.EpisodeRunId, aTake.TakeIndex, aWhy);
    }

    /// <summary>Stores a clip's last frame as a picture in the library, to start the next call of a long shot.</summary>
    private async Task<Guid> LastFrameAsync(Context aContext, Guid aClipAssetId)
    {
        var vRun = aContext.Run;
        var vClip = await objAssets.GetAsync(aClipAssetId, vRun.UserId, aContext.Stop).ConfigureAwait(false)
            ?? throw new InvalidOperationException("the clip a long shot continues from is no longer in the library");
        var vJoiner = objServices.GetService<IClipJoiner>();
        if (vJoiner is null || !vJoiner.IsAvailable)
        {
            throw new InvalidOperationException("This computer cannot take the last frame of a clip yet, so a shot longer than 5 seconds cannot be made.");
        }

        var vBytes = await vJoiner.LastFrameAsync(vClip.StoragePath, aContext.Stop).ConfigureAwait(false);
        var vAssetId = Guid.NewGuid();
        var vPath = await objStorage.SaveAsync(Path.Combine(SafeFolder(vRun.UserId), "episodes", $"{vAssetId:N}.png"), vBytes, aContext.Stop).ConfigureAwait(false);
        await objAssets.InsertAsync(new GeneratedAsset
        {
            AssetId = vAssetId,
            JobId = vClip.JobId,
            UserId = vRun.UserId,
            Kind = "image",
            StoragePath = vPath,
            ThumbnailPath = vPath,
            ParamsJson = "{}",
            ModelId = vClip.ModelId,
            ProvenanceJson = JsonSerializer.Serialize(new { Generator = "TrStudio Make episode", Source = "last frame", FromAsset = aClipAssetId, CreatedUtc = DateTime.UtcNow }),
            CreatedUtc = DateTime.UtcNow
        }, CancellationToken.None).ConfigureAwait(false);
        return vAssetId;
    }

    // ----- one ComfyUI call -----------------------------------------------------------------------------------------

    /// <summary>A failed step is made once more on one's own computer; on a rented one only when the user presses again (REQ-NFR-007).</summary>
    private static int TriesHere => ComfyServerScope.Current is { IsRunPod: true } ? 1 : EpisodeRunner.MaxAttempts;

    private static string Params(params (string Key, object Value)[] aValues)
        => JsonSerializer.Serialize(aValues.ToDictionary(aPair => aPair.Key, aPair => aPair.Value), cJson);

    /// <summary>
    /// One step through a ComfyUI model: its file when it is already made; else a job sent earlier is waited for (not sent again);
    /// else the job is sent and waited for, and once more when it fails. Returns the made file, or null (see LastFailure).
    /// </summary>
    private async Task<Guid?> JobStepAsync(Context aContext, EpisodeTake? aTake, string aKey, string aKind, string aLabel, RegistryModel aModel, string aAssetKind, Func<Task<string>> aParams)
    {
        var vRun = aContext.Run;
        var vPrior = aContext.Calls.Where(aCall => aCall.StepKey == aKey).OrderBy(aCall => aCall.CallIndex).ToList();
        if (vPrior.LastOrDefault(aCall => aCall.AssetId is not null) is { AssetId: { } vKept } && await objAssets.GetAsync(vKept, vRun.UserId, aContext.Stop).ConfigureAwait(false) is not null)
        {
            return vKept;
        }

        // A job sent before the stop is looked at first: while ComfyUI still has it, it is waited for, not sent again.
        var vOpen = vPrior.LastOrDefault(aCall => aCall.AssetId is null && aCall.JobId != Guid.Empty);
        if (vOpen is not null)
        {
            var vEarlier = await objOrchestrator.GetStatusAsync(vOpen.JobId, vRun.UserId, aContext.Stop).ConfigureAwait(false);
            if (vEarlier is not null && vEarlier.State is JobState.Running or JobState.Pending or JobState.Queued or JobState.Succeeded)
            {
                await SetNoteAsync(aTake, null).ConfigureAwait(false);
                if (await FinishJobAsync(aContext, aTake, vOpen, aAssetKind).ConfigureAwait(false) is { } vResumed)
                {
                    return vResumed;
                }
            }
        }

        var vAttempt = vPrior.Count;
        for (var vTry = 0; vTry < TriesHere; vTry++)
        {
            aContext.Stop.ThrowIfCancellationRequested();
            // REQ-FN-165: the job goes to the ComfyUI server this run was started on.
            var vParams = ComfyServerParams.With(await aParams().ConfigureAwait(false), ComfyServerScope.Current);
            var vSubmit = await objOrchestrator.SubmitAsync(new JobSubmitRequest { ModelId = aModel.Id, Task = aModel.Task, Tier = aModel.Tier, ParamsJson = vParams }, vRun.UserId, aContext.Stop).ConfigureAwait(false);
            var vCall = new EpisodeCall
            {
                EpisodeRunId = vRun.EpisodeRunId,
                UserId = vRun.UserId,
                JobId = vSubmit.JobId,
                Kind = aKind,
                TakeIndex = aTake?.TakeIndex,
                Attempt = ++vAttempt,
                Label = aLabel,
                StepKey = aKey,
                ModelId = aModel.Id,
                CreatedUtc = DateTime.UtcNow
            };
            await objRepository.AddCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
            aContext.Calls.Add(vCall);
            if (aTake is not null)
            {
                aTake.JobId = vSubmit.JobId;
                aTake.Attempts = vAttempt;
                await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
            }

            if (await FinishJobAsync(aContext, aTake, vCall, aAssetKind).ConfigureAwait(false) is { } vMade)
            {
                return vMade;
            }
        }

        return null;
    }

    /// <summary>Waits for a call's job (showing "Waiting for ComfyUI" while another job uses it); returns the made file or null.</summary>
    private async Task<Guid?> FinishJobAsync(Context aContext, EpisodeTake? aTake, EpisodeCall aCall, string aAssetKind)
    {
        var vRun = aContext.Run;
        var vComfy = objServices.GetServices<IGenerationProvider>().OfType<ComfyUiProvider>().FirstOrDefault();
        JobStatusResponse vStatus;
        while (true)
        {
            vStatus = await objOrchestrator.GetStatusAsync(aCall.JobId, vRun.UserId, aContext.Stop).ConfigureAwait(false)
                ?? throw new InvalidOperationException("the job could not be found");
            if (vStatus.State is JobState.Succeeded or JobState.Failed or JobState.Blocked or JobState.Cancelled)
            {
                break;
            }

            await SetNoteAsync(aTake, vComfy?.GetNote(aCall.JobId) == ComfyUiProvider.BusyNote ? LocalEpisodePlan.WaitingNote : null).ConfigureAwait(false);
            await Task.Delay(PollInterval, aContext.Stop).ConfigureAwait(false);
        }

        await SetNoteAsync(aTake, null).ConfigureAwait(false);
        if (vStatus.State == JobState.Succeeded)
        {
            var vAsset = (await objAssets.ListByJobAsync(aCall.JobId, vRun.UserId, aContext.Stop).ConfigureAwait(false)).FirstOrDefault(aAsset => aAsset.Kind == aAssetKind);
            if (vAsset is not null)
            {
                aCall.AssetId = vAsset.AssetId;
                await objRepository.UpdateCallAsync(aCall, CancellationToken.None).ConfigureAwait(false);
                return vAsset.AssetId;
            }

            aContext.LastFailure = "the job finished but nothing was stored";
            return null;
        }

        aContext.LastFailure = vStatus.FailureMessage ?? $"the job ended {vStatus.State}";
        return null;
    }

    private async Task SetNoteAsync(EpisodeTake? aTake, string? aNote)
    {
        if (aTake is null || aTake.Note == aNote || (aNote is null && aTake.Note != LocalEpisodePlan.WaitingNote))
        {
            return;
        }

        aTake.Note = aNote;
        await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
    }

    // ----- one spoken line ------------------------------------------------------------------------------------------

    /// <summary>
    /// A shot's spoken line as speech from the local voice: the speaker's voice key, the script's language and a fixed seed per voice,
    /// so a character sounds the same all through the story. The WAV is kept in the library; its length makes the shot at least that
    /// long. The row keeps its own record (model, sent, received, time taken, the Mac's memory at its worst, outcome).
    /// </summary>
    private async Task VoiceLineAsync(Context aContext, EpisodeTake aTake, EpisodeShotInfo aShot, string? aWords = null, string? aKey = null, string? aVoiceKey = null)
    {
        var vRun = aContext.Run;
        var vKey = aKey ?? LocalEpisodePlan.VoiceStep(aShot.ShotNumber);
        var vWords = aWords ?? aShot.Spoken;
        var vPrior = aContext.Calls.Where(aCall => aCall.StepKey == vKey).ToList();
        if (vPrior.LastOrDefault(aCall => aCall.AssetId is not null) is { AssetId: { } vKept } && await objAssets.GetAsync(vKept, vRun.UserId, aContext.Stop).ConfigureAwait(false) is not null)
        {
            return;
        }

        // REQ-UI-189: the speech model saved for this language speaks its lines; else the Local voice, in each character's voice.
        var vLanguages = objServices.GetService<LanguageVoiceSettings>();
        var vClient = vLanguages is null ? objServices.GetRequiredService<LocalVoiceClient>() : await vLanguages.ClientForAsync(aContext.Script.Language, aContext.Stop).ConfigureAwait(false);
        var vOwnModel = vLanguages is not null && await vLanguages.AddressAsync(aContext.Script.Language, aContext.Stop).ConfigureAwait(false) is not null;
        var vProbe = objServices.GetService<ILocalMemoryProbe>();
        var vVoiceKey = aVoiceKey ?? LocalEpisodePlan.VoiceKey(aShot);
        var vLanguage = LocalEpisodePlan.LanguageCode(aContext.Script.Language);
        var vBaseSeed = LocalEpisodePlan.StableSeed(vVoiceKey);
        var vAttempt = vPrior.Count;
        string? vFailure = null;
        for (var vTry = 0; vTry < EpisodeRunner.MaxAttempts; vTry++)
        {
            aContext.Stop.ThrowIfCancellationRequested();
            // REQ-UI-180: seeds count on from the step's earlier calls, so a carried-on step never hears the same wrong audio again.
            var vSeed = VoiceSeed(vBaseSeed, vAttempt);
            var vCall = new EpisodeCall
            {
                EpisodeRunId = vRun.EpisodeRunId,
                UserId = vRun.UserId,
                JobId = Guid.Empty,
                Kind = "voice",
                TakeIndex = aTake.TakeIndex,
                Attempt = ++vAttempt,
                Label = aKey is null ? $"Shot {aShot.ShotNumber} voice ({vVoiceKey})" : $"Shot {aShot.ShotNumber} voice, {aKey} ({vVoiceKey})",
                StepKey = vKey,
                ModelId = vOwnModel ? $"{aContext.Script.Language} speech model" : "local-voice (Indic Parler-TTS)",
                SentUtc = DateTime.UtcNow,
                Outcome = "working",
                CreatedUtc = DateTime.UtcNow
            };
            await objRepository.AddCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
            aContext.Calls.Add(vCall);

            using var vSampling = CancellationTokenSource.CreateLinkedTokenSource(aContext.Stop);
            // One look at the start and one at the end, so even a quick line has its worst moment; a look every 2 seconds between them.
            decimal? vPeak = vProbe is null ? null : await vProbe.ReadUsedGbAsync(CancellationToken.None).ConfigureAwait(false);
            var vSampler = vProbe is null ? Task.CompletedTask : Task.Run(async () =>
            {
                while (!vSampling.IsCancellationRequested)
                {
                    var vUsed = await vProbe.ReadUsedGbAsync(CancellationToken.None).ConfigureAwait(false);
                    if (vUsed is { } vGb)
                    {
                        vPeak = Math.Max(vPeak ?? 0m, vGb);
                    }

                    try
                    {
                        await Task.Delay(MemorySampleInterval, vSampling.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                }
            }, CancellationToken.None);
            try
            {
                var vSpeech = await SpeakLineAsync(aContext, vClient, vWords, vLanguage, vVoiceKey, vSeed);
                await vSampling.CancelAsync().ConfigureAwait(false);
                await vSampler.ConfigureAwait(false);
                if (vProbe is not null && await vProbe.ReadUsedGbAsync(CancellationToken.None).ConfigureAwait(false) is { } vLast)
                {
                    vPeak = Math.Max(vPeak ?? 0m, vLast);
                }

                vSpeech = await CheckVoiceLineAsync(aContext, vCall, vSpeech, vWords, vLanguage, vVoiceKey, vSeed, aShot.ShotNumber, vClient).ConfigureAwait(false);
                var vSeconds = vSpeech.AudioSeconds > 0 ? vSpeech.AudioSeconds : LocalEpisodePlan.WavSeconds(vSpeech.Wav);
                var vAssetId = Guid.NewGuid();
                var vPath = await objStorage.SaveAsync(Path.Combine(SafeFolder(vRun.UserId), "episodes", $"{vAssetId:N}.wav"), vSpeech.Wav, aContext.Stop).ConfigureAwait(false);
                await objAssets.InsertAsync(new GeneratedAsset
                {
                    AssetId = vAssetId,
                    JobId = Guid.Empty,
                    UserId = vRun.UserId,
                    Kind = "audio",
                    StoragePath = vPath,
                    SeedUsed = vSpeech.Seed,
                    ParamsJson = JsonSerializer.Serialize(new { text = vWords, language = vLanguage, voice = vVoiceKey, seed = vSeed }),
                    ModelId = vCall.ModelId ?? string.Empty,
                    ProvenanceJson = JsonSerializer.Serialize(new { Generator = "TrStudio Make episode", Source = "local voice", Speaker = vSpeech.Speaker, AudioSeconds = vSeconds, CreatedUtc = DateTime.UtcNow }),
                    CreatedUtc = DateTime.UtcNow
                }, CancellationToken.None).ConfigureAwait(false);
                vCall.AssetId = vAssetId;
                vCall.AudioSeconds = (decimal)vSeconds;
                vCall.ReceivedUtc = DateTime.UtcNow;
                vCall.DurationMs = (long)(vCall.ReceivedUtc.Value - vCall.SentUtc!.Value).TotalMilliseconds;
                vCall.PeakMemoryGb = vPeak;
                vCall.Outcome = "succeeded";
                await objRepository.UpdateCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException)
            {
                await vSampling.CancelAsync().ConfigureAwait(false);
                vCall.ReceivedUtc = DateTime.UtcNow;
                vCall.Outcome = "cancelled";
                await objRepository.UpdateCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
                throw;
            }
            catch (LocalVoiceException vException)
            {
                await vSampling.CancelAsync().ConfigureAwait(false);
                vFailure = vException.Message;
                vCall.ReceivedUtc = DateTime.UtcNow;
                vCall.DurationMs = (long)(vCall.ReceivedUtc.Value - vCall.SentUtc!.Value).TotalMilliseconds;
                vCall.PeakMemoryGb = vPeak;
                vCall.Outcome = "failed";
                vCall.Note = vException.Message;
                await objRepository.UpdateCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
            }
        }

        aContext.VoiceProblems.Add($"shot {aShot.ShotNumber} has no voice: {vFailure}");
    }

    private static string SafeFolder(string aUserId)
    {
        var vInvalid = Path.GetInvalidFileNameChars();
        var vClean = new string(aUserId.Select(aChar => vInvalid.Contains(aChar) ? '_' : aChar).ToArray());
        return string.IsNullOrWhiteSpace(vClean) ? "unknown" : vClean;
    }
}
