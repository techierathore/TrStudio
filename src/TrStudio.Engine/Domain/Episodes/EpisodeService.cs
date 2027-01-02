using TrStudio.Engine.Domain.Comfy;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Setup;
using TrStudio.Engine.Providers;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Providers;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// Make episode (BRD-259 to BRD-268): reads Lekhak files, offers the models and looks, states the price
/// before anything is sent, and starts or carries on a run. A run is found again by its key (the part, the
/// model, the look and the orientation), so pressing Make episode after a stop, an error or the money limit
/// carries on from the first unfinished call and never sends a finished one again (BRD-266). The making
/// itself is <see cref="EpisodeRunner"/>'s.
/// </summary>
public sealed partial class EpisodeService
{
    /// <summary>The model id the screen sends for "Local" (the ComfyUI on this Mac).</summary>
    public const string LocalModelId = "local";

    /// <summary>The setting that remembers the picture model used last.</summary>
    public const string LastPictureModelKey = "Episodes:LastPictureModel";

    /// <summary>The setting that remembers the Local character-picture model used last.</summary>
    public const string LastLocalPictureModelKey = "Episodes:LastLocalPictureModel";

    /// <summary>The voice choice that makes each spoken line with the local voice.</summary>
    public const string LocalVoice = "local";

    /// <summary>The voice choice that makes no voice.</summary>
    public const string NoVoice = "none";

    /// <summary>The resolution asked of the video model; the joined video is scaled to 1920 by 1080.</summary>
    public const string DefaultResolution = "720p";

    /// <summary>The Venice reference-to-video row (keeps every character the same from their pictures).</summary>
    public const string ReferenceModelId = "venice-wan3-r2v";

    private static readonly JsonSerializerOptions cJson = new(JsonSerializerDefaults.Web);

    private readonly IEpisodeRepository objRepository;
    private readonly IProviderConnectionService? objConnections;
    private readonly IModelCatalogService objCatalog;
    private readonly IEnumerable<IGenerationProvider> objProviders;
    private readonly IPresetRepository objPresets;
    private readonly IAppSettingStore objSettings;
    private readonly IAssetRepository objAssets;
    private readonly ComfyUiConnector? objComfy;
    private readonly IConfiguration objConfiguration;
    private readonly EpisodeRunner objRunner;
    private readonly TrStudio.Engine.Domain.Cost.IProviderBalanceReader? objBalanceReader;
    private readonly LocalVoiceClient? objVoice;
    private readonly TrStudio.Engine.Domain.Film.Clips.FilmClips? objClips;
    private readonly TrStudio.Engine.Domain.Characters.PhotoCharacterGuard? objPhotoGuard;
    private readonly EpisodeMusicMaker? objMusic;
    private readonly TrStudio.Engine.Domain.Media.TechieRag.ITechieRagMedia? objTechieRag;
    private readonly TrStudio.Engine.Domain.Film.Local.LocalFilmStudio? objLocalFilm;
    private readonly TrStudio.Engine.Domain.Cartoons.CartoonCast? objCast;
    private readonly TrStudio.Engine.Domain.Film.FilmPlanner? objPlanner;

    /// <summary>Initialises the service.</summary>
    public EpisodeService(
        IEpisodeRepository aRepository,
        IModelCatalogService aCatalog,
        IEnumerable<IGenerationProvider> aProviders,
        IPresetRepository aPresets,
        IAppSettingStore aSettings,
        IAssetRepository aAssets,
        IConfiguration aConfiguration,
        EpisodeRunner aRunner,
        ComfyUiConnector? aComfy = null,
        TrStudio.Engine.Domain.Cost.IProviderBalanceReader? aBalanceReader = null,
        LocalVoiceClient? aVoice = null,
        TrStudio.Engine.Domain.Film.Clips.FilmClips? aFilm = null,
        TrStudio.Engine.Domain.Characters.PhotoCharacterGuard? aPhotoGuard = null,
        EpisodeMusicMaker? aMusic = null,
        IProviderConnectionService? aConnections = null,
        TrStudio.Engine.Domain.Media.TechieRag.ITechieRagMedia? aTechieRag = null,
        TrStudio.Engine.Domain.Film.Local.LocalFilmStudio? aLocalFilm = null,
        TrStudio.Engine.Domain.Cartoons.CartoonCast? aCast = null,
        TrStudio.Engine.Domain.Film.FilmPlanner? aPlanner = null)
    {
        (objLocalFilm, objCast, objPlanner) = (aLocalFilm, aCast, aPlanner);
        objTechieRag = aTechieRag;
        objConnections = aConnections;
        objMusic = aMusic;
        objPhotoGuard = aPhotoGuard;
        objVoice = aVoice;
        objClips = aFilm;
        objBalanceReader = aBalanceReader;
        objRepository = aRepository;
        objCatalog = aCatalog;
        objProviders = aProviders;
        objPresets = aPresets;
        objSettings = aSettings;
        objAssets = aAssets;
        objConfiguration = aConfiguration;
        objRunner = aRunner;
        objComfy = aComfy;
    }

    /// <summary>Where finished episodes are written: the app's Movies/TrStudio, or a test library's Exports folder.</summary>
    public string OutputFolder => EpisodeOutput.Folder(objConfiguration);

    /// <summary>Reads the picked files (BRD-259).</summary>
    /// <param name="aFiles">The files.</param>
    /// <returns>The series as read, with every fault in plain words.</returns>
    public (EpisodeScriptFile? File, EpisodeReadView View) Read(IReadOnlyList<EpisodeFileText> aFiles)
    {
        var vView = new EpisodeReadView();
        if (aFiles.Count == 0)
        {
            vView.Faults.Add("Pick a Lekhak episode file (.json or .txt), or the files of a folder of parts.");
            return (null, vView);
        }

        var vRead = new List<EpisodeScriptFile>();
        foreach (var vFile in aFiles)
        {
            var vResult = EpisodeScriptReader.Read(vFile.Text, vFile.Name);
            vView.Faults.AddRange(vResult.Faults);
            if (vResult.File is not null)
            {
                vRead.Add(vResult.File);
            }
        }

        if (vRead.Count == 0)
        {
            return (null, vView);
        }

        var vMerged = EpisodeScriptReader.Merge(vRead);
        vView.Languages = vMerged.Languages.ToList();
        vView.NoStaging = EpisodeLanguages.ShotsWithoutStaging(vMerged).ToList();
        vView.Title = vMerged.Title;
        vView.Characters = vMerged.Characters.Select(aCharacter => aCharacter.Name).ToList();
        foreach (var vPart in vMerged.Parts)
        {
            var vTakes = EpisodePlanner.Plan(vMerged, vPart, null, null);
            vView.Parts.Add(new EpisodePartView(vPart.PartNumber, vPart.Shots.Count, vPart.TotalSeconds, vTakes.Count, vTakes.Sum(aTake => aTake.ModelSeconds), vPart.Hook,
                vPart.Shots.Count(aShot => aShot.Spoken.Length > 0)));
        }

        return (vMerged, vView);
    }

    /// <summary>The models, looks and Local's state for the screen.</summary>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <param name="aOnlyThisMac">Only this Mac's own engines are asked about, where the build has them; no other program is looked for.</param>
    /// <returns>The options.</returns>
    public async Task<EpisodeOptionsView> OptionsAsync(string aUserId, CancellationToken aCancellationToken = default, bool aOnlyThisMac = false)
    {
        var vView = new EpisodeOptionsView { OutputFolder = OutputFolder };
        var vVisible = OnCurrentServer(await objCatalog.ListVisibleAsync(aCancellationToken).ConfigureAwait(false));
        var vKnown = await objCatalog.ListKnownAsync(aCancellationToken).ConfigureAwait(false);
        // TechieRag is offered under Talking shots (BRD-369), not as a video model of its own.
        var vVideo = vVisible.Where(aModel => aModel.IsEnabled && aModel.Task is GenerationTaskType.TextToVideo or GenerationTaskType.ImageToVideo && aModel.ProviderKind is not (ProviderKind.ComfyUi or ProviderKind.TechieRag)).ToList();
        var vReference = vKnown.FirstOrDefault(aModel => aModel.Id == ReferenceModelId && aModel.IsEnabled);
        // Only with Venice connected: a new library must not open on a paid model it cannot use.
        var vSnapshot = objConnections is null ? null : await objConnections.SnapshotAsync(aCancellationToken).ConfigureAwait(false);
        if (vReference is not null && (vSnapshot is null || vSnapshot.IsConnected(vReference)) && vVideo.All(aModel => aModel.Id != ReferenceModelId))
        {
            // The app's own Venice reference-to-video row keeps every character the same; it is offered whenever Venice is connected.
            vVideo.Insert(0, vReference);
        }

        vView.VideoModels = vVideo
            .OrderByDescending(aModel => aModel.TakesReferencePicture)
            .ThenBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(aModel => new EpisodeModelOption(aModel.Id, aModel.DisplayName, aModel.TakesReferencePicture || aModel.Task == GenerationTaskType.ImageToVideo))
            .ToList();

        var vLast = await objSettings.GetAsync(LastPictureModelKey, aCancellationToken).ConfigureAwait(false);
        vView.PictureModels = vVisible
            .Where(aModel => aModel.IsEnabled && aModel.Task == GenerationTaskType.TextToImage && aModel.ProviderKind == ProviderKind.Venice)
            .OrderByDescending(aModel => string.Equals(aModel.Id, vLast, StringComparison.OrdinalIgnoreCase))
            .ThenBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(aModel => new EpisodeModelOption(aModel.Id, aModel.DisplayName, true))
            .ToList();

        vView.Styles = (await objPresets.ListAsync(aUserId, "style-preset", aCancellationToken).ConfigureAwait(false))
            .OrderBy(aPreset => aPreset.Name, StringComparer.OrdinalIgnoreCase)
            .Select(aPreset => new EpisodeStyleOption(aPreset.PresetId, aPreset.Name))
            .ToList();

        // REQ-UI-191: the limits talking shots are planned with.
        var vLimits = TrStudio.Engine.Domain.Film.Clips.TalkingPrograms.FilmShots;
        vView.TalkingProgramName = vLimits.Name;
        vView.TalkingLimits = vLimits.Text;
        vView.ClipSizes = ClipPlan.Sizes.Select(aSize => new EpisodeClipSizeOption(aSize.Key, aSize.Label, aSize.Use, aSize == ClipPlan.DefaultSize)).ToList();
        // REQ-FN-195: this Mac's own engines need no other program, so the choice stands also where ComfyUI is missing. What a script lacks is named by its plan.
        vView.ThisMacReady = objLocalFilm is { IsInBuild: true };
        if (aOnlyThisMac && vView.ThisMacReady)
        {
            // REQ-NFR-039: ComfyUI and the voice server are not looked for until the creator asks for another way.
            (vView.LocalAvailable, vView.OthersAsked) = (true, false);
            return vView;
        }

        var (vLocal, vNote) = await LocalStateAsync(vVisible, aCancellationToken).ConfigureAwait(false);
        vView.LocalAvailable = vLocal is not null;
        vView.LocalNote = vNote;
        var vLastLocal = await objSettings.GetAsync(LastLocalPictureModelKey, aCancellationToken).ConfigureAwait(false);
        vView.LocalPictureModels = LocalPictureModels(vVisible)
            .OrderByDescending(aModel => string.Equals(aModel.Id, vLastLocal, StringComparison.OrdinalIgnoreCase))
            .ThenBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(aModel => new EpisodeModelOption(aModel.Id, aModel.DisplayName, true))
            .ToList();
        vView.LocalKeepFaceName = LocalKeepFaceModel(vVisible)?.DisplayName;
        vView.LocalVideoName = vLocal?.DisplayName;
        var (vVoiceReady, vVoiceNote) = await VoiceStateAsync(aCancellationToken).ConfigureAwait(false);
        vView.LocalVoiceReady = vVoiceReady;
        vView.LocalVoiceNote = vVoiceNote;
        var vClipsProblem = objClips is null ? "Talking shots are not available in this build." : await objClips.ReadyProblemAsync(aCancellationToken).ConfigureAwait(false);
        vView.ClipsReady = vClipsProblem is null;
        // Codex check F1: TechieRag's talking shots need its own model and ComfyUI's first-picture files only, never the talking node.
        vView.TechieRagReady = objTechieRag?.CheckOnDisk(TrStudio.Engine.Domain.Media.TechieRag.TechieRagModel.TalkingShot) is null && objTechieRag is not null
            && objClips is not null && await objClips.ReadyProblemAsync(false, aCancellationToken).ConfigureAwait(false) is null;
        vView.ClipsNote = vClipsProblem ?? $"ComfyUI makes each talking shot from the character's picture and the shot's voice line, one shot at a time: {vLimits.Text}";
        if (vLocal is null && (vView.ClipsReady || vView.TechieRagReady))
        {
            // Local runs with film shots even when no ComfyUI video model is picked.
            vView.LocalAvailable = true;
            vView.LocalNote = "Talking shots and the characters' pictures are made in ComfyUI on this Mac.";
        }
        else if (vClipsProblem is not null && !vView.TechieRagReady)
        {
            // REQ-FN-185: the missing file or node is named here; "install a video model" would send the creator to the wrong place.
            vView.LocalNote = vLocal is null ? vClipsProblem : $"{vNote} {vClipsProblem}";
        }

        vView.LocalVideoAvailable = vLocal is not null;
        if (vView.ThisMacReady && !vView.LocalAvailable)
        {
            vView.LocalAvailable = true;
            vView.LocalNote = string.Empty;
        }

        vView.ServerVideoModels = ServerVideoModels(vVisible, vView.ClipsReady);
        // REQ-UI-188: whether ComfyUI has the ACE-Step model that makes the music.
        var vMusic = objMusic is null ? new MusicModelState(false, string.Empty, "Music is not available in this build.") : await objMusic.ProbeAsync(aCancellationToken).ConfigureAwait(false);
        vView.MusicReady = vMusic.Present;
        vView.MusicNote = vMusic.Note;
        return vView;
    }

    /// <summary>The price before anything is sent: pictures still to make plus every call still to make (BRD-264, BRD-266).</summary>
    /// <param name="aRequest">The request.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The price.</returns>
    /// <exception cref="ArgumentException">The files or the choices cannot be made.</exception>
    public async Task<EpisodeQuoteView> QuoteAsync(EpisodeRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vPlans = await PrepareAsync(aRequest, aUserId, aCancellationToken).ConfigureAwait(false);
        var vQuote = new EpisodeQuoteView();
        var vVenice = objProviders.OfType<VeniceProvider>().FirstOrDefault();
        var vModel = vPlans[0].VideoModel;
        if (vModel.ProviderKind == ProviderKind.ComfyUi || LocalEpisodeMaker.IsFilm(vPlans[0].Run))
        {
            return await LocalQuoteAsync(vPlans.Select(aPlan => aPlan.Run).ToList(), aUserId, aCancellationToken).ConfigureAwait(false);
        }

        var vPrices = new Dictionary<(int Seconds, string Resolution), decimal>();
        var vNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var vToMake = new List<(EpisodeTake Take, EpisodeRun Run)>();
        vQuote.Resolution = vPlans[0].Run.Resolution;
        foreach (var vPlan in vPlans)
        {
            var vExisting = await objRepository.FindByKeyAsync(vPlan.Run.RunKey, aUserId, aCancellationToken).ConfigureAwait(false);
            var vDone = vExisting?.Takes.Where(aTake => aTake.State is EpisodeStates.Succeeded).Select(aTake => aTake.TakeIndex).ToHashSet() ?? new HashSet<int>();
            if (vExisting?.State == EpisodeStates.Succeeded)
            {
                vQuote.CallsKept += vExisting.Takes.Count;
                continue;
            }

            foreach (var vTake in vPlan.Run.Takes)
            {
                if (vDone.Contains(vTake.TakeIndex))
                {
                    vQuote.CallsKept++;
                    continue;
                }

                vQuote.CallsToMake++;
                vToMake.Add((vTake, vPlan.Run));
            }

            if (vModel.TakesReferencePicture)
            {
                foreach (var vName in vPlan.Run.Takes.SelectMany(aTake => JsonSerializer.Deserialize<List<string>>(aTake.CharactersJson) ?? new List<string>()))
                {
                    if (vNames.Add(vName) && (await objRepository.GetCharacterAsync(vPlan.Run.SeriesKey, vName, aUserId, aCancellationToken).ConfigureAwait(false))?.PictureAssetId is null)
                    {
                        vQuote.NewCharacters++;
                    }
                }
            }
        }

        // BRD-276: the price of the calls at each resolution; the chosen one is the price shown.
        // Each resolution is its own run (its own key), so clips already made at 480p do not make 720p free.
        async Task<decimal> CallsAt(string aResolution)
        {
            var vList = vToMake;
            if (!string.Equals(aResolution, vQuote.Resolution, StringComparison.OrdinalIgnoreCase))
            {
                vList = new List<(EpisodeTake Take, EpisodeRun Run)>();
                foreach (var vPlan in vPlans)
                {
                    var vOther = await objRepository.FindByKeyAsync(vPlan.KeyAt(aResolution), aUserId, aCancellationToken).ConfigureAwait(false);
                    if (vOther?.State == EpisodeStates.Succeeded)
                    {
                        continue;
                    }

                    var vOtherDone = vOther?.Takes.Where(aTake => aTake.State is EpisodeStates.Succeeded).Select(aTake => aTake.TakeIndex).ToHashSet() ?? new HashSet<int>();
                    vList.AddRange(vPlan.Run.Takes.Where(aTake => !vOtherDone.Contains(aTake.TakeIndex)).Select(aTake => (aTake, vPlan.Run)));
                }
            }

            decimal vSum = 0m;
            foreach (var (vTake, vRun) in vList)
            {
                if (!vPrices.TryGetValue((vTake.ModelSeconds, aResolution), out var vPrice))
                {
                    var vAt = new EpisodeRun { Resolution = aResolution, Orientation = vRun.Orientation };
                    vPrice = vVenice is null || vModel.ProviderKind != ProviderKind.Venice
                        ? 0m
                        : await vVenice.EstimateCostAsync(Job(vModel, aUserId, Params(vTake, vAt, Array.Empty<Guid>(), null)), aCancellationToken).ConfigureAwait(false);
                    vPrices[(vTake.ModelSeconds, aResolution)] = vPrice;
                }

                vSum += vPrice;
            }

            return vSum;
        }

        vQuote.TotalUsd += await CallsAt(vQuote.Resolution).ConfigureAwait(false);
        var vCallsByResolution = new Dictionary<string, decimal>();
        if (vModel.ProviderKind == ProviderKind.Venice && vVenice is not null)
        {
            foreach (var vResolution in EpisodeResolutions.All)
            {
                vCallsByResolution[vResolution] = await CallsAt(vResolution).ConfigureAwait(false);
            }
        }

        decimal vPicturesUsd = 0m;
        if (vQuote.NewCharacters > 0 && vVenice is not null && vPlans[0].PictureModel is { } vPicture)
        {
            var vPicturePrice = await vVenice.EstimateCostAsync(new GenerationJob
            {
                JobId = Guid.NewGuid(),
                UserId = aUserId,
                ModelId = vPicture.Id,
                Task = GenerationTaskType.TextToImage,
                Tier = vPicture.Tier,
                ParamsJson = "{}",
                State = JobState.Pending,
                CreatedUtc = DateTime.UtcNow
            }, aCancellationToken).ConfigureAwait(false);
            vPicturesUsd = vPicturePrice * vQuote.NewCharacters;
            vQuote.TotalUsd += vPicturesUsd;
        }

        vQuote.Resolutions = vCallsByResolution.Select(aPair => new EpisodeResolutionPrice(aPair.Key, aPair.Value + vPicturesUsd)).ToList();

        // BRD-274/275: the balance beside the price, and how much is missing when it does not cover the whole episode.
        if (objBalanceReader is not null)
        {
            vQuote.Balance = await objBalanceReader.ReadForModelAsync(vModel, false, aCancellationToken).ConfigureAwait(false);
            if (vQuote.Balance.Given && vQuote.Balance.AmountUsd is { } vAmount && vQuote.TotalUsd > vAmount)
            {
                vQuote.MissingUsd = vQuote.TotalUsd - vAmount;
            }
        }

        if (vQuote.CallsKept > 0)
        {
            vQuote.Note = $"{vQuote.CallsKept} finished call(s) are kept and not paid for again.";
        }

        return vQuote;
    }

    /// <summary>Starts, or carries on, every part of the picked files, one after another (BRD-266, BRD-267).</summary>
    /// <param name="aRequest">The request.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The runs, in the order they will be made.</returns>
    /// <exception cref="ArgumentException">The files or the choices cannot be made.</exception>
    /// <exception cref="InvalidOperationException">An episode is already being made.</exception>
    public async Task<IReadOnlyList<Guid>> StartAsync(EpisodeRequest aRequest, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (objRunner.IsBusy(aUserId))
        {
            throw new InvalidOperationException("An episode is being made. Stop it first, or wait for it to finish.");
        }

        var vPlans = await PrepareAsync(aRequest, aUserId, aCancellationToken, true).ConfigureAwait(false);
        if (LocalEpisodeMaker.OnThisMac(vPlans[0].Run))
        {
            // The check above found the versions; no picture model of ComfyUI is remembered or asked for.
        }
        else if (vPlans[0].VideoModel.ProviderKind == ProviderKind.ComfyUi)
        {
            if (vPlans[0].PictureModel is { } vLocalPicture)
            {
                await objSettings.SetAsync(LastLocalPictureModelKey, vLocalPicture.Id, aCancellationToken).ConfigureAwait(false);
            }
            else if (aRequest.Cartoon is null)
            {
                foreach (var vName in vPlans.SelectMany(aPlan => aPlan.Run.Takes).SelectMany(aTake => JsonSerializer.Deserialize<List<string>>(aTake.CharactersJson) ?? new List<string>()).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if ((await objRepository.GetCharacterAsync(vPlans[0].Run.SeriesKey, vName, aUserId, aCancellationToken).ConfigureAwait(false))?.PictureAssetId is null)
                    {
                        throw new ArgumentException("No character-picture model is saved for Local. Open ComfyUI models and save a workflow with the purpose \"character picture\".");
                    }
                }
            }
        }
        else if (vPlans[0].PictureModel is { } vPicture)
        {
            await objSettings.SetAsync(LastPictureModelKey, vPicture.Id, aCancellationToken).ConfigureAwait(false);
        }
        else if (vPlans[0].VideoModel.TakesReferencePicture || vPlans[0].VideoModel.Task == GenerationTaskType.ImageToVideo)
        {
            // Every character needs its one picture; without a picture model only characters already made can be used.
            foreach (var vName in vPlans.SelectMany(aPlan => aPlan.Run.Takes).SelectMany(aTake => JsonSerializer.Deserialize<List<string>>(aTake.CharactersJson) ?? new List<string>()).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if ((await objRepository.GetCharacterAsync(vPlans[0].Run.SeriesKey, vName, aUserId, aCancellationToken).ConfigureAwait(false))?.PictureAssetId is null)
                {
                    throw new ArgumentException("No picture model is connected for the characters' pictures. Open Registry and Providers and add a Venice picture model.");
                }
            }
        }

        var vIds = new List<Guid>();
        foreach (var vPlan in vPlans)
        {
            var vExisting = await objRepository.FindByKeyAsync(vPlan.Run.RunKey, aUserId, aCancellationToken).ConfigureAwait(false);
            if (vExisting is not null && vExisting.State == EpisodeStates.Succeeded && vExisting.ResultAssetId is { } vAssetId
                && !(vPlan.VideoModel.ProviderKind == ProviderKind.ComfyUi && vExisting.Takes.Any(aTake => aTake.State == EpisodeStates.Skipped))
                && await objAssets.GetAsync(vAssetId, aUserId, aCancellationToken).ConfigureAwait(false) is not null)
            {
                // Already made with the same choices: nothing is sent again.
                continue;
            }

            if (vExisting is not null)
            {
                // Carry on: keep every finished call; only the look of the captions may change.
                vExisting.Captions = vPlan.Run.Captions;
                vExisting.State = EpisodeStates.Pending;
                vExisting.Message = null;
                // The finished video of an earlier press is gone or is made again: the screen shows none meanwhile.
                vExisting.ResultAssetId = null;
                vExisting.OutputPath = null;
                vExisting.Width = null;
                vExisting.Height = null;
                vExisting.DurationSeconds = null;
                vExisting.FileBytes = null;
                await objRepository.UpdateRunAsync(vExisting, aCancellationToken).ConfigureAwait(false);
                vIds.Add(vExisting.EpisodeRunId);
                continue;
            }

            await objRepository.InsertAsync(vPlan.Run, aCancellationToken).ConfigureAwait(false);
            vIds.Add(vPlan.Run.EpisodeRunId);
        }

        if (vIds.Count == 0)
        {
            throw new ArgumentException("Every part is already made with these choices. It is in Gallery and in " + OutputFolder + ".");
        }

        objRunner.Enqueue(vIds, aUserId);
        return vIds;
    }

    /// <summary>Stops the episode being made; the call in flight is kept if it finishes (BRD-264).</summary>
    /// <param name="aUserId">The signed-in user.</param>
    /// <returns>Whether something was running.</returns>
    public bool Stop(string aUserId) => objRunner.Stop(aUserId);

    /// <summary>The newest runs.</summary>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The runs, newest first.</returns>
    public Task<IReadOnlyList<EpisodeRun>> ListAsync(string aUserId, CancellationToken aCancellationToken = default)
        => objRepository.ListAsync(aUserId, 20, aCancellationToken);

    /// <summary>A run's calls with their records and totals (BRD-271); the finished file's moment is the run's end.</summary>
    /// <param name="aRun">The run.</param>
    /// <returns>The rows and totals.</returns>
    public Task<(List<EpisodeCallRow> Rows, EpisodeCallTotals Totals)> CallTableAsync(EpisodeRun aRun)
        => objRunner.CallTableAsync(aRun, aRun.State == EpisodeStates.Succeeded ? aRun.FinishedUtc : null);

    /// <summary>Whether an episode is being made for this user.</summary>
    /// <param name="aUserId">The signed-in user.</param>
    /// <returns>True while one is being made.</returns>
    public bool IsBusy(string aUserId) => objRunner.IsBusy(aUserId);

    /// <summary>The key of a run: the same part with the same model, look, resolution and orientation.</summary>
    /// <param name="aSeriesKey">The series.</param>
    /// <param name="aPartJson">The part as JSON.</param>
    /// <param name="aModelId">The video model.</param>
    /// <param name="aStyle">The look's words.</param>
    /// <param name="aResolution">The resolution.</param>
    /// <param name="aOrientation">The orientation.</param>
    /// <returns>A short hex key.</returns>
    public static string RunKey(string aSeriesKey, string aPartJson, string aModelId, string? aStyle, string aResolution, string aOrientation)
    {
        var vBytes = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001f', aSeriesKey, aPartJson, aModelId, aStyle ?? string.Empty, aResolution, aOrientation)));
        return Convert.ToHexString(vBytes, 0, 16).ToLowerInvariant();
    }

    /// <summary>The job params of one call (shared by the price and the run).</summary>
    internal static string Params(EpisodeTake aTake, EpisodeRun aRun, IReadOnlyList<Guid> aReferences, Guid? aStartPicture)
    {
        var vParams = new Dictionary<string, object?>
        {
            ["prompt"] = aTake.Prompt,
            ["duration"] = aTake.ModelSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture) + "s",
            ["resolution"] = aRun.Resolution,
            ["aspectRatio"] = EpisodeOrientation.Aspect(aRun.Orientation),
            ["audio"] = true
        };
        if (aReferences.Count > 0)
        {
            vParams["referenceImageAssetIds"] = aReferences;
        }

        if (aStartPicture is { } vStart)
        {
            vParams["sourceAssetId"] = vStart;
        }

        return JsonSerializer.Serialize(vParams);
    }

    /// <summary>A job of one call, for the price.</summary>
    internal static GenerationJob Job(RegistryModel aModel, string aUserId, string aParams) => new()
    {
        JobId = Guid.NewGuid(),
        UserId = aUserId,
        ModelId = aModel.Id,
        Task = aModel.Task,
        Tier = aModel.Tier,
        ParamsJson = aParams,
        State = JobState.Pending,
        CreatedUtc = DateTime.UtcNow
    };

    /// <summary>
    /// The local part of an episode's run key: a different picture model, keep-the-face model, voice, size or maker makes a different
    /// episode, so it has its own key and a finished one of another choice is never shown for it.
    /// </summary>
    public static string LocalKey(string? aPicture, string? aKeepFace, string? aVoice, string aSize, bool aFilmShot, bool aOnTechieRag, int? aBigShot,
        string? aSecondLanguage, bool aMusic, bool? aCartoon) =>
        $"local|{aPicture}|{aKeepFace}|{aVoice}|{aSize}" + (aFilmShot ? $"|h3|{aBigShot}" + (aOnTechieRag ? "|techierag" : string.Empty) : string.Empty)
            + (aSecondLanguage is null ? string.Empty : $"|lang:{aSecondLanguage.ToLowerInvariant()}") + (aMusic ? "|music" : string.Empty)
            + (aCartoon is { } vCartoon ? vCartoon ? "|cartoon" : "|live" : string.Empty);

    private sealed record PreparedRun(EpisodeRun Run, RegistryModel VideoModel, RegistryModel? PictureModel, Func<string, string> KeyAt);

    private async Task<IReadOnlyList<PreparedRun>> PrepareAsync(EpisodeRequest aRequest, string aUserId, CancellationToken aCancellationToken, bool aStart = false)
    {
        var (vFile, vView) = Read(aRequest.Files);
        if (vFile is null || vView.Faults.Count > 0)
        {
            throw new ArgumentException(vView.Faults.Count > 0 ? string.Join(" ", vView.Faults.Take(5)) : "The files could not be read.");
        }

        // REQ-FN-163: a second language of the same script; the characters, pictures and staging stay, the lines change.
        var vOwnLanguage = vFile.Language;
        var vLocalized = EpisodeLanguages.Localize(vFile, aRequest.Language);
        if (vLocalized.Missing.Count > 0)
        {
            throw new ArgumentException(EpisodeLanguages.MissingMessage(aRequest.Language!.Trim(), vLocalized.Missing));
        }

        vFile = vLocalized.File;
        var vSecondLanguage = string.Equals(vFile.Language, vOwnLanguage, StringComparison.OrdinalIgnoreCase) ? null : vFile.Language;
        var vVisible = OnCurrentServer(await objCatalog.ListVisibleAsync(aCancellationToken).ConfigureAwait(false));
        var vKnown = await objCatalog.ListKnownAsync(aCancellationToken).ConfigureAwait(false);
        RegistryModel vVideo;
        var vOnThisMac = IsOnThisMac(aRequest);
        var vFilmShot = vOnThisMac || string.Equals(aRequest.VideoModelId, LocalModelId, StringComparison.OrdinalIgnoreCase)
            && (string.Equals(aRequest.Talking, ClipPlan.TalkingChoice, StringComparison.OrdinalIgnoreCase) || string.Equals(aRequest.Talking, ClipPlan.TechieRagChoice, StringComparison.OrdinalIgnoreCase));
        var vOnRag = vFilmShot && string.Equals(aRequest.Talking, ClipPlan.TechieRagChoice, StringComparison.OrdinalIgnoreCase);
        if (vOnRag && (objTechieRag is null ? "TechieRag cannot be used in this build." : objTechieRag.CheckOnDisk(TrStudio.Engine.Domain.Media.TechieRag.TechieRagModel.TalkingShot) is { } vMissing ? $"TechieRag's talking-shot model is not ready: {vMissing} Press Download on it in Model Library first." : null) is { } vNoRag)
        {
            throw new ArgumentException(vNoRag);
        }

        if (vOnThisMac)
        {
            if (await ThisMacProblemAsync(LocalEpisodeMaker.FilmStory(vFile), aRequest.Cartoon == true, aUserId, aStart, aCancellationToken).ConfigureAwait(false) is { } vNotNow)
            {
                throw new ArgumentException(vNotNow);
            }

            vVideo = new RegistryModel { Id = ClipPlan.ThisMacModelId, DisplayName = "This Mac", Task = GenerationTaskType.ImageToVideo, ProviderKind = ProviderKind.ComfyUi, IsEnabled = true, IsReady = true };
        }
        else if (vFilmShot)
        {
            // Film shots in ComfyUI make the talking shots (BRD-287); on TechieRag only the first picture's files are needed (Codex check F1).
            var vClipsProblem = objClips is null ? "Talking shots are not available in this build."
                : await objClips.ReadyProblemAsync(!vOnRag, aCancellationToken).ConfigureAwait(false);
            if (vClipsProblem is not null)
            {
                throw new ArgumentException(vClipsProblem);
            }

            vVideo = new RegistryModel
            {
                Id = ClipPlan.ModelId,
                DisplayName = ClipPlan.ProviderName,
                Task = GenerationTaskType.ImageToVideo,
                ProviderKind = ProviderKind.ComfyUi,
                IsEnabled = true,
                IsReady = true,
                TakesReferencePicture = true,
                KeepsFixedCharacter = true
            };
        }
        else if (string.Equals(aRequest.VideoModelId, LocalModelId, StringComparison.OrdinalIgnoreCase))
        {
            var (vLocal, vNote) = await LocalStateAsync(vVisible, aCancellationToken).ConfigureAwait(false);
            vVideo = vLocal ?? throw new ArgumentException(vNote);
        }
        else
        {
            vVideo = vKnown.FirstOrDefault(aModel => string.Equals(aModel.Id, aRequest.VideoModelId, StringComparison.OrdinalIgnoreCase) && aModel.IsEnabled
                    && aModel.Task is GenerationTaskType.TextToVideo or GenerationTaskType.ImageToVideo && aModel.ProviderKind != ProviderKind.TechieRag)
                ?? throw new ArgumentException("Pick a video model. Connect Venice on Registry and Providers if none is listed.");
        }

        // REQ-NFR-029: a character made from a real person's photo stays on Local; a paid model is refused for the episode, nothing is sent.
        if (objPhotoGuard is not null
            && await objPhotoGuard.RefusalForNamesAsync(vVideo, vFile.Characters.Select(aCharacter => aCharacter.Name), vFile.Title, aUserId, aCancellationToken).ConfigureAwait(false) is { } vPhotoRefusal)
        {
            throw new ArgumentException(vPhotoRefusal);
        }

        RegistryModel? vPicture = null;
        RegistryModel? vKeepFace = null;
        var vIsLocal = vVideo.ProviderKind == ProviderKind.ComfyUi;
        string? vVoiceChoice = null;
        if (vOnThisMac)
        {
            // Every part comes from the engines the check found; no ComfyUI model and no helper's voice is asked for.
            vVoiceChoice = LocalVoice;
        }
        else if (vIsLocal)
        {
            // Local (BRD-279 to BRD-284): the character-picture model is the creator's pick (the one used last by default); the keep-the-face
            // model and the video model are the ones saved on ComfyUI models; the voice is the local voice or none.
            var vLocalPictures = LocalPictureModels(vVisible);
            var vLastLocal = await objSettings.GetAsync(LastLocalPictureModelKey, aCancellationToken).ConfigureAwait(false);
            vPicture = vLocalPictures.FirstOrDefault(aModel => string.Equals(aModel.Id, aRequest.PictureModelId, StringComparison.OrdinalIgnoreCase))
                ?? vLocalPictures.FirstOrDefault(aModel => string.Equals(aModel.Id, vLastLocal, StringComparison.OrdinalIgnoreCase))
                ?? vLocalPictures.OrderBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            vKeepFace = vFilmShot ? null : LocalKeepFaceModel(vVisible);
            vVoiceChoice = string.Equals(aRequest.Voice, LocalVoice, StringComparison.OrdinalIgnoreCase) ? LocalVoice : NoVoice;
            if (vVoiceChoice == LocalVoice)
            {
                var (vReady, vVoiceNote) = await VoiceStateAsync(aCancellationToken).ConfigureAwait(false);
                if (!vReady)
                {
                    throw new ArgumentException(vVoiceNote);
                }
            }
        }
        else if (vVideo.TakesReferencePicture || vVideo.Task == GenerationTaskType.ImageToVideo)
        {
            var vPictures = vVisible.Where(aModel => aModel.IsEnabled && aModel.Task == GenerationTaskType.TextToImage && aModel.ProviderKind == ProviderKind.Venice).ToList();
            var vLast = await objSettings.GetAsync(LastPictureModelKey, aCancellationToken).ConfigureAwait(false);
            vPicture = vPictures.FirstOrDefault(aModel => string.Equals(aModel.Id, aRequest.PictureModelId, StringComparison.OrdinalIgnoreCase))
                ?? vPictures.FirstOrDefault(aModel => string.Equals(aModel.Id, vLast, StringComparison.OrdinalIgnoreCase))
                ?? vPictures.OrderBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        }

        string? vStyleName = null;
        string? vStyleText = null;
        if ((!vIsLocal || aRequest.Cartoon is null) && aRequest.StylePresetId is { } vStyleId)
        {
            var vPreset = await objPresets.GetAsync(vStyleId, aUserId, aCancellationToken).ConfigureAwait(false)
                ?? throw new ArgumentException("That look was not found. Pick another one.");
            vStyleName = vPreset.Name;
            vStyleText = StyleWords(vPreset.Content);
        }

        var vClipSize = vFilmShot ? ClipPlan.Size(aRequest.TalkingSize) : null;
        var vOrientation = vClipSize is not null ? vClipSize.Orientation : EpisodeOrientation.Normalise(aRequest.Orientation);
        var vBigShot = vFilmShot && aRequest.BigShot is { } vBig && vBig > 0 && vClipSize != ClipPlan.LargestSize ? vBig : (int?)null;
        // BRD-276: 480p, 720p or 1080p, chosen on the screen (720p when none is sent).
        var vResolution = vVideo.ProviderKind == ProviderKind.Venice ? EpisodeResolutions.Normalise(aRequest.Resolution) : "720p";
        // Local asks clips at 1280 by 704 (704 by 1280 for vertical); the finished file is still 1920 by 1080.
        var vLocalSize = vClipSize?.Key ?? LocalEpisodePlan.ClipSizeText(vOrientation);
        var vRunResolution = vIsLocal ? vLocalSize : vResolution;
        // A different picture model, keep-the-face model or voice makes a different episode, so it has its own run key.
        var vLocalKey = vIsLocal
            ? LocalKey(vPicture?.Id, vKeepFace?.Id, vVoiceChoice, vLocalSize, vFilmShot, vOnRag, vBigShot, vSecondLanguage, aRequest.Music, aRequest.Cartoon) + (vOnThisMac ? "|this-mac" : string.Empty)
            : vResolution;
        var vRuns = new List<PreparedRun>();
        foreach (var vSourcePart in vFile.Parts)
        {
            // REQ-FN-158: with film shots each place opens silent and wide, and a talk between people is one shot with them all in it.
            var vPart = vFilmShot && !vOnThisMac && aRequest.Cartoon is null ? ClipShotPlan.Plan(vSourcePart) : vSourcePart;
            var vSingle = new EpisodeScriptFile
            {
                Cartoon = vOnThisMac ? aRequest.Cartoon == true : vIsLocal ? aRequest.Cartoon : null,
                Title = vFile.Title,
                SeriesId = vFile.SeriesId,
                Language = vFile.Language,
                Premise = vFile.Premise,
                Characters = vFile.Characters,
                Parts = new[] { vPart }
            };
            var vScriptJson = JsonSerializer.Serialize(vSingle, cJson);
            var vPartJson = JsonSerializer.Serialize(vPart, cJson);
            var vRun = new EpisodeRun
            {
                EpisodeRunId = Guid.NewGuid(),
                UserId = aUserId,
                RunKey = RunKey(vFile.SeriesKey, vPartJson, vVideo.Id, vStyleText, vLocalKey, vOrientation),
                SeriesKey = vFile.SeriesKey,
                Title = vFile.Title,
                PartNumber = vPart.PartNumber,
                ScriptJson = vScriptJson,
                Orientation = vOrientation,
                VideoModelId = vVideo.Id,
                PictureModelId = vPicture?.Id,
                KeepFaceModelId = vKeepFace?.Id,
                Voice = vVoiceChoice,
                Talking = vOnThisMac ? ClipPlan.ThisMacChoice : vOnRag ? ClipPlan.TechieRagChoice : vFilmShot ? ClipPlan.TalkingChoice : null,
                TalkingSize = vClipSize?.Key,
                BigShot = vBigShot,
                Language = vSecondLanguage,
                Music = vIsLocal && aRequest.Music,
                Resolution = vRunResolution,
                StyleName = vStyleName,
                StyleText = vStyleText,
                Captions = aRequest.Captions,
                State = EpisodeStates.Pending,
                CreatedUtc = DateTime.UtcNow
            };
            if (vIsLocal)
            {
                // One take per shot: its picture, its clip calls and its voice are the steps of that take.
                var vIndex = 0;
                foreach (var vShot in vPart.Shots.Where(aShot => aShot.Seconds > 0))
                {
                    vRun.Takes.Add(new EpisodeTake
                    {
                        EpisodeRunId = vRun.EpisodeRunId,
                        TakeIndex = ++vIndex,
                        UserId = aUserId,
                        ShotsJson = JsonSerializer.Serialize(new[] { vShot.ShotNumber }),
                        Prompt = ShotDirection.Direct(vShot).Description,
                        Seconds = vShot.Seconds,
                        ModelSeconds = vShot.Seconds,
                        CharactersJson = JsonSerializer.Serialize(vShot.Characters),
                        State = EpisodeStates.Pending
                    });
                }
            }
            else
            {
                foreach (var vPlan in EpisodePlanner.Plan(vSingle, vPart, vStyleText, vOrientation))
                {
                    vRun.Takes.Add(new EpisodeTake
                    {
                        EpisodeRunId = vRun.EpisodeRunId,
                        TakeIndex = vPlan.TakeIndex,
                        UserId = aUserId,
                        ShotsJson = JsonSerializer.Serialize(vPlan.ShotNumbers),
                        Prompt = vPlan.Prompt,
                        Seconds = vPlan.Seconds,
                        ModelSeconds = vPlan.ModelSeconds,
                        CharactersJson = JsonSerializer.Serialize(vPlan.Characters),
                        State = EpisodeStates.Pending
                    });
                }
            }

            var vKeyPartJson = vPartJson;
            vRuns.Add(new PreparedRun(vRun, vVideo, vPicture, aAt => RunKey(vFile.SeriesKey, vKeyPartJson, vVideo.Id, vStyleText, vIsLocal ? vLocalKey : aAt, vOrientation)));
        }

        if (vRuns.Count == 0)
        {
            throw new ArgumentException("The files have no parts to make.");
        }

        return vRuns;
    }

    /// <summary>The style words of a style preset (its content is the words, or JSON with a prompt or style field).</summary>
    private static string StyleWords(string aContent)
    {
        var vContent = (aContent ?? string.Empty).Trim();
        if (vContent.StartsWith('{'))
        {
            try
            {
                using var vDocument = JsonDocument.Parse(vContent);
                foreach (var vName in new[] { "style", "prompt", "text", "content" })
                {
                    if (vDocument.RootElement.TryGetProperty(vName, out var vValue) && vValue.ValueKind == JsonValueKind.String)
                    {
                        return vValue.GetString()!.Trim();
                    }
                }
            }
            catch (JsonException)
            {
                // Plain words after all.
            }
        }

        return vContent;
    }

    /// <summary>Local: a ComfyUI that answers on this Mac and a video model on it; otherwise the plain reason.</summary>
    private async Task<(RegistryModel? Model, string Note)> LocalStateAsync(IReadOnlyList<RegistryModel> aVisible, CancellationToken aCancellationToken)
    {
        if (objComfy is null)
        {
            return (null, "Local is not available in this build.");
        }

        ComfyUiConnectResultView vState;
        try
        {
            var vResult = await objComfy.CheckSavedAsync(aCancellationToken).ConfigureAwait(false);
            vState = new ComfyUiConnectResultView(vResult.Connected, vResult.Address);
        }
        catch (Exception vException) when (vException is not OperationCanceledException)
        {
            vState = new ComfyUiConnectResultView(false, string.Empty);
        }

        if (!vState.Connected)
        {
            return (null, "No ComfyUI answers on this Mac, so Local cannot make the episode. Start ComfyUI and connect it on Hardware and Setup, or pick a paid model.");
        }

        var vModel = aVisible.Where(aModel => aModel.IsEnabled && aModel.ProviderKind == ProviderKind.ComfyUi && aModel.Task == GenerationTaskType.ImageToVideo)
            .OrderBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        if (vModel is null)
        {
            return (null, $"{ComfyServerScope.Current?.Name ?? "This ComfyUI"} answers, and no video model is installed in it. Install a video model for it in the Model Library, or pick a paid model.");
        }

        var vPictures = LocalPictureModels(aVisible);
        var vFace = LocalKeepFaceModel(aVisible);
        var vParts = new List<string>
        {
            vPictures.Count == 0 ? "no character-picture model yet (add one on ComfyUI models)" : $"{string.Join(" or ", vPictures.Select(aModel => aModel.DisplayName))} for the characters' pictures",
            vFace is null ? "no keep-the-face model yet, so each shot starts from the character's own picture" : $"{vFace.DisplayName} to keep each face in the shots' pictures",
            $"{vModel.DisplayName} for the clips"
        };
        return (vModel, $"Local uses {string.Join(", ", vParts)}, on the ComfyUI at {vState.Address}. Local costs $0.00.");
    }

    /// <summary>A model read from a ComfyUI server counts only when the server the call is for holds it (REQ-UI-193).</summary>
    private static IReadOnlyList<RegistryModel> OnCurrentServer(IReadOnlyList<RegistryModel> aModels)
        => ComfyServerScope.Current is { } vServer
            ? aModels.Where(aModel => aModel.ServerIds.Count == 0 || aModel.ServerIds.Contains(vServer.ServerId)).ToList()
            : aModels;

    /// <summary>The line that lists the video models the picked server brings (REQ-UI-193).</summary>
    private static string ServerVideoModels(IReadOnlyList<RegistryModel> aVisible, bool aClipsReady)
    {
        var vName = ComfyServerScope.Current?.Name ?? "this Mac";
        var vNames = aVisible.Where(aModel => aModel.IsEnabled && aModel.ProviderKind == ProviderKind.ComfyUi && aModel.Task == GenerationTaskType.ImageToVideo)
            .Select(aModel => aModel.DisplayName).ToList();
        if (aClipsReady)
        {
            // Film shots are always made on this Mac, whichever server is picked.
            vNames.Insert(0, ComfyServerScope.Current is null ? "ComfyUI film shots (talking shots)" : "ComfyUI film shots (talking shots, made on this Mac)");
        }

        return vNames.Count > 0
            ? $"Video models on {vName}: {string.Join(", ", vNames)}."
            : $"Video models on {vName}: none.";
    }

    /// <summary>The ComfyUI models that make a character's picture (the purpose "character picture").</summary>
    private static List<RegistryModel> LocalPictureModels(IReadOnlyList<RegistryModel> aVisible)
        => aVisible.Where(aModel => aModel.IsEnabled && aModel.ProviderKind == ProviderKind.ComfyUi && aModel.Task == GenerationTaskType.TextToImage).ToList();

    /// <summary>The ComfyUI model that makes a shot's picture from a character's picture (the purpose "keep the face"), or null.</summary>
    private static RegistryModel? LocalKeepFaceModel(IReadOnlyList<RegistryModel> aVisible)
        => aVisible.Where(aModel => aModel.IsEnabled && aModel.ProviderKind == ProviderKind.ComfyUi && aModel.Task == GenerationTaskType.ImageToImage)
            .OrderBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

    /// <summary>Whether the local voice server answers and is ready, and what to say about it.</summary>
    private async Task<(bool Ready, string Note)> VoiceStateAsync(CancellationToken aCancellationToken)
    {
        if (objVoice is null)
        {
            return (false, "The local voice is not available in this build.");
        }

        var vHealth = await objVoice.CheckAsync(aCancellationToken).ConfigureAwait(false);
        return vHealth.Ready
            ? (true, $"The local voice answers ({(string.IsNullOrEmpty(vHealth.Model) ? "ready" : vHealth.Model)}). One voice per character, the same through the story.")
            : (false, LocalEpisodePlan.VoiceProblem(vHealth));
    }

    /// <summary>The price and the calls of a Local episode: nothing to pay; the steps still to make and the ones kept.</summary>
    private async Task<EpisodeQuoteView> LocalQuoteAsync(IReadOnlyList<EpisodeRun> aRuns, string aUserId, CancellationToken aCancellationToken)
    {
        var vQuote = new EpisodeQuoteView { TotalUsd = 0m, Resolution = LocalEpisodePlan.ClipSizeText(aRuns[0].Orientation) };
        foreach (var vRun in aRuns)
        {
            var vScript = JsonSerializer.Deserialize<EpisodeScriptFile>(vRun.ScriptJson, cJson)!;
            var vExisting = await objRepository.FindByKeyAsync(vRun.RunKey, aUserId, aCancellationToken).ConfigureAwait(false);
            var vCalls = vExisting is null ? new List<EpisodeCall>() : (await objRepository.ListCallsAsync(vExisting.EpisodeRunId, aUserId, aCancellationToken).ConfigureAwait(false)).ToList();
            var vDone = new HashSet<string>();
            foreach (var vCall in vCalls.Where(aCall => aCall.AssetId is not null && aCall.StepKey is not null))
            {
                // A step is kept only while its file is still in the library.
                if (await objAssets.GetAsync(vCall.AssetId!.Value, aUserId, aCancellationToken).ConfigureAwait(false) is not null)
                {
                    vDone.Add(vCall.StepKey!);
                }
            }

            var vKept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var vInfo in vScript.Characters)
            {
                if ((await objRepository.GetCharacterAsync(vRun.SeriesKey, vInfo.Name, aUserId, aCancellationToken).ConfigureAwait(false))?.PictureAssetId is { } vPicture
                    && await objAssets.GetAsync(vPicture, aUserId, aCancellationToken).ConfigureAwait(false) is not null)
                {
                    vKept.Add(vInfo.Name);
                }
            }

            var vVoice = string.Equals(vRun.Voice, LocalVoice, StringComparison.OrdinalIgnoreCase);
            var vIsFilm = LocalEpisodeMaker.IsFilm(vRun);
            var vAll = LocalEpisodePlan.Steps(vScript, vScript.Parts[0], vVoice, new HashSet<string>(StringComparer.OrdinalIgnoreCase), new HashSet<string>(), vIsFilm);
            var vToMake = LocalEpisodePlan.Steps(vScript, vScript.Parts[0], vVoice, vKept, vDone, vIsFilm);
            if (LocalEpisodeMaker.OnThisMac(vRun))
            {
                // No time is told: this Mac's own engines were not measured yet. The steps bar tells what will be made.
                vQuote.Resolution = vRun.Resolution;
                var vShots = vScript.Parts[0].Shots.Where(aShot => aShot.Seconds > 0).Select(aShot => LocalEpisodePlan.ClipStep(aShot.ShotNumber, 1)).ToList();
                vQuote.CallsKept += vShots.Count(vDone.Contains);
                vQuote.CallsToMake += vShots.Count(aKey => !vDone.Contains(aKey));
                continue;
            }

            if (vIsFilm)
            {
                // BRD-290: the time the shots still to make will take, from the measured rate of each size.
                var vMeasured = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
                foreach (var vSize in ClipPlan.Sizes)
                {
                    if (decimal.TryParse(await objSettings.GetAsync(ClipPlan.RateKey(vSize.Key), aCancellationToken).ConfigureAwait(false), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var vRate))
                    {
                        vMeasured[vSize.Key] = vRate;
                    }
                }

                var vShotsLeft = vScript.Parts[0].Shots
                    .Where(aShot => aShot.Seconds > 0 && !vDone.Contains(LocalEpisodePlan.ClipStep(aShot.ShotNumber, 1)))
                    .Select(aShot => (aShot.ShotNumber, ClipPlan.Seconds(ClipPlan.ShotFrames(aShot.Seconds, null)), LocalEpisodeMaker.ShotSize(vRun, aShot.ShotNumber)))
                    .ToList();
                var (vMinutes, vText) = ClipPlan.Estimate(vShotsLeft, vMeasured);
                vQuote.EstimateMinutes = (vQuote.EstimateMinutes ?? 0m) + vMinutes;
                vQuote.EstimateText = vText;
                vQuote.Resolution = vRun.Resolution;
            }
            vQuote.CallsToMake += vToMake.Count;
            vQuote.CallsKept += vAll.Count - vToMake.Count;
            vQuote.NewCharacters += vToMake.Count(aStep => aStep.Key.StartsWith("char:", StringComparison.Ordinal));
        }

        vQuote.Note = vQuote.CallsKept > 0
            ? $"Local costs nothing. {vQuote.CallsKept} finished call(s) are kept and not made again."
            : "Local costs nothing; it runs on this Mac, one call after another.";
        return vQuote;
    }

    private sealed record ComfyUiConnectResultView(bool Connected, string Address);
}

/// <summary>Where finished episodes are written (BRD-263).</summary>
public static class EpisodeOutput
{
    /// <summary>The setting the Mac app fills with its Movies/TrStudio folder (or a test library's Exports folder).</summary>
    public const string FolderKey = "Episodes:OutputFolder";

    /// <summary>The folder: the setting, or the library's own Exports folder when none is set (the test host).</summary>
    /// <param name="aConfiguration">The engine's settings.</param>
    /// <returns>The folder.</returns>
    public static string Folder(IConfiguration aConfiguration)
    {
        var vSet = aConfiguration[FolderKey];
        if (!string.IsNullOrWhiteSpace(vSet))
        {
            return vSet;
        }

        var vData = aConfiguration[LocalStoreOptions.DataFolderKey];
        return Path.Combine(string.IsNullOrWhiteSpace(vData) ? Path.GetTempPath() : vData, "Exports");
    }

    /// <summary>A file name safe on the Mac: "Title - Part N - 720p" (owner brief of 30 Nov 2026: the resolution in the name).</summary>
    /// <param name="aTitle">The series title.</param>
    /// <param name="aPart">The part.</param>
    /// <param name="aResolution">The resolution, or null for none.</param>
    /// <returns>The name without extension.</returns>
    public static string FileName(string aTitle, int aPart, string? aResolution = null, string? aLanguage = null)
    {
        var vInvalid = Path.GetInvalidFileNameChars().Concat(new[] { ':', '/' }).ToHashSet();
        var vClean = new string((aTitle ?? "Episode").Select(aChar => vInvalid.Contains(aChar) ? '-' : aChar).ToArray()).Trim();
        if (vClean.Length > 80)
        {
            vClean = vClean[..80].Trim();
        }

        var vName = $"{(vClean.Length == 0 ? "Episode" : vClean)} - Part {aPart}";
        if (!string.IsNullOrWhiteSpace(aLanguage))
        {
            // REQ-FN-163: a second language has its own MP4 and text file, with the language in the name.
            vName += " - " + new string(aLanguage.Trim().Select(aChar => vInvalid.Contains(aChar) ? '-' : aChar).ToArray());
        }

        return string.IsNullOrWhiteSpace(aResolution) ? vName : $"{vName} - {aResolution}";
    }

    /// <summary>The footer line of the .csv that names the run that wrote the file (REQ-FN-144).</summary>
    public const string RunIdLabel = "Run id,";

    /// <summary>
    /// The name to write under: the wanted name when it is free or is this run's own file, otherwise "name (2)", "name (3)" and so on,
    /// so a different run's earlier episode is never overwritten (REQ-FN-144).
    /// </summary>
    /// <param name="aFolder">The output folder.</param>
    /// <param name="aName">The wanted name, without extension.</param>
    /// <param name="aRunId">The run about to write.</param>
    /// <param name="aOwnPath">The run's own earlier file, when it still knows it.</param>
    /// <returns>The name without extension.</returns>
    public static string UniqueName(string aFolder, string aName, Guid aRunId, string? aOwnPath = null)
    {
        for (var vTry = 1; ; vTry++)
        {
            var vName = vTry == 1 ? aName : $"{aName} ({vTry})";
            var vMp4 = Path.Combine(aFolder, vName + ".mp4");
            var vCsv = Path.Combine(aFolder, vName + ".csv");
            var vTaken = File.Exists(vMp4) || File.Exists(vCsv) || File.Exists(Path.Combine(aFolder, vName + ".txt"));
            if (!vTaken || (aOwnPath is not null && string.Equals(Path.GetFullPath(aOwnPath), Path.GetFullPath(vMp4), StringComparison.Ordinal)) || OwnedBy(vCsv, aRunId))
            {
                return vName;
            }
        }
    }

    private static bool OwnedBy(string aCsv, Guid aRunId)
    {
        try
        {
            return File.Exists(aCsv) && File.ReadLines(aCsv).Any(aLine => aLine.StartsWith(RunIdLabel, StringComparison.Ordinal) && aLine.AsSpan(RunIdLabel.Length).Trim().SequenceEqual(aRunId.ToString("D")));
        }
        catch (IOException)
        {
            return false;
        }
    }
}

/// <summary>The resolutions Make episode offers (BRD-276).</summary>
public static class EpisodeResolutions
{
    /// <summary>The three, lowest first.</summary>
    public static readonly IReadOnlyList<string> All = new[] { "480p", "720p", "1080p" };

    /// <summary>One of the three; anything else is 720p.</summary>
    /// <param name="aValue">The value sent.</param>
    /// <returns>The resolution.</returns>
    public static string Normalise(string? aValue)
    {
        var vValue = (aValue ?? string.Empty).Trim().ToLowerInvariant();
        return All.Contains(vValue) ? vValue : EpisodeService.DefaultResolution;
    }
}
