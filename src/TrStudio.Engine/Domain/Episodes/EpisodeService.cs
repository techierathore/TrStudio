using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using TrStudio.Engine.Domain.Registry;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Infrastructure.Setup;
using TrStudio.Engine.Providers;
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
public sealed class EpisodeService
{
    /// <summary>The model id the screen sends for "Local" (the ComfyUI on this Mac).</summary>
    public const string LocalModelId = "local";

    /// <summary>The setting that remembers the picture model used last.</summary>
    public const string LastPictureModelKey = "Episodes:LastPictureModel";

    /// <summary>The resolution asked of the video model; the joined video is scaled to 1920 by 1080.</summary>
    public const string DefaultResolution = "720p";

    /// <summary>The Venice reference-to-video row (keeps every character the same from their pictures).</summary>
    public const string ReferenceModelId = "venice-wan3-r2v";

    private static readonly JsonSerializerOptions cJson = new(JsonSerializerDefaults.Web);

    private readonly IEpisodeRepository objRepository;
    private readonly IModelCatalogService objCatalog;
    private readonly IEnumerable<IGenerationProvider> objProviders;
    private readonly IPresetRepository objPresets;
    private readonly IAppSettingStore objSettings;
    private readonly IAssetRepository objAssets;
    private readonly ComfyUiConnector? objComfy;
    private readonly IConfiguration objConfiguration;
    private readonly EpisodeRunner objRunner;
    private readonly TrStudio.Engine.Domain.Cost.IProviderBalanceReader? objBalanceReader;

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
        TrStudio.Engine.Domain.Cost.IProviderBalanceReader? aBalanceReader = null)
    {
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
    /// <returns>The options.</returns>
    public async Task<EpisodeOptionsView> OptionsAsync(string aUserId, CancellationToken aCancellationToken = default)
    {
        var vView = new EpisodeOptionsView { OutputFolder = OutputFolder };
        var vVisible = await objCatalog.ListVisibleAsync(aCancellationToken).ConfigureAwait(false);
        var vKnown = await objCatalog.ListKnownAsync(aCancellationToken).ConfigureAwait(false);
        var vVideo = vVisible.Where(aModel => aModel.IsEnabled && aModel.Task is GenerationTaskType.TextToVideo or GenerationTaskType.ImageToVideo && aModel.ProviderKind != ProviderKind.ComfyUi).ToList();
        var vReference = vKnown.FirstOrDefault(aModel => aModel.Id == ReferenceModelId && aModel.IsEnabled);
        if (vReference is not null && vVideo.All(aModel => aModel.Id != ReferenceModelId))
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

        var (vLocal, vNote) = await LocalStateAsync(vVisible, aCancellationToken).ConfigureAwait(false);
        vView.LocalAvailable = vLocal is not null;
        vView.LocalNote = vNote;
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

        var vPlans = await PrepareAsync(aRequest, aUserId, aCancellationToken).ConfigureAwait(false);
        if (vPlans[0].PictureModel is { } vPicture)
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

    private sealed record PreparedRun(EpisodeRun Run, RegistryModel VideoModel, RegistryModel? PictureModel, Func<string, string> KeyAt);

    private async Task<IReadOnlyList<PreparedRun>> PrepareAsync(EpisodeRequest aRequest, string aUserId, CancellationToken aCancellationToken)
    {
        var (vFile, vView) = Read(aRequest.Files);
        if (vFile is null || vView.Faults.Count > 0)
        {
            throw new ArgumentException(vView.Faults.Count > 0 ? string.Join(" ", vView.Faults.Take(5)) : "The files could not be read.");
        }

        var vVisible = await objCatalog.ListVisibleAsync(aCancellationToken).ConfigureAwait(false);
        var vKnown = await objCatalog.ListKnownAsync(aCancellationToken).ConfigureAwait(false);
        RegistryModel vVideo;
        if (string.Equals(aRequest.VideoModelId, LocalModelId, StringComparison.OrdinalIgnoreCase))
        {
            var (vLocal, vNote) = await LocalStateAsync(vVisible, aCancellationToken).ConfigureAwait(false);
            vVideo = vLocal ?? throw new ArgumentException(vNote);
        }
        else
        {
            vVideo = vKnown.FirstOrDefault(aModel => string.Equals(aModel.Id, aRequest.VideoModelId, StringComparison.OrdinalIgnoreCase) && aModel.IsEnabled
                    && aModel.Task is GenerationTaskType.TextToVideo or GenerationTaskType.ImageToVideo)
                ?? throw new ArgumentException("Pick a video model. Connect Venice on Registry and Providers if none is listed.");
        }

        RegistryModel? vPicture = null;
        if (vVideo.TakesReferencePicture || vVideo.Task == GenerationTaskType.ImageToVideo)
        {
            var vPictures = vVisible.Where(aModel => aModel.IsEnabled && aModel.Task == GenerationTaskType.TextToImage && aModel.ProviderKind == ProviderKind.Venice).ToList();
            var vLast = await objSettings.GetAsync(LastPictureModelKey, aCancellationToken).ConfigureAwait(false);
            vPicture = vPictures.FirstOrDefault(aModel => string.Equals(aModel.Id, aRequest.PictureModelId, StringComparison.OrdinalIgnoreCase))
                ?? vPictures.FirstOrDefault(aModel => string.Equals(aModel.Id, vLast, StringComparison.OrdinalIgnoreCase))
                ?? vPictures.OrderBy(aModel => aModel.DisplayName, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        }

        string? vStyleName = null;
        string? vStyleText = null;
        if (aRequest.StylePresetId is { } vStyleId)
        {
            var vPreset = await objPresets.GetAsync(vStyleId, aUserId, aCancellationToken).ConfigureAwait(false)
                ?? throw new ArgumentException("That look was not found. Pick another one.");
            vStyleName = vPreset.Name;
            vStyleText = StyleWords(vPreset.Content);
        }

        var vOrientation = EpisodeOrientation.Normalise(aRequest.Orientation);
        // BRD-276: 480p, 720p or 1080p, chosen on the screen (720p when none is sent).
        var vResolution = vVideo.ProviderKind == ProviderKind.Venice ? EpisodeResolutions.Normalise(aRequest.Resolution) : "720p";
        var vRuns = new List<PreparedRun>();
        foreach (var vPart in vFile.Parts)
        {
            var vSingle = new EpisodeScriptFile
            {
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
                RunKey = RunKey(vFile.SeriesKey, vPartJson, vVideo.Id, vStyleText, vResolution, vOrientation),
                SeriesKey = vFile.SeriesKey,
                Title = vFile.Title,
                PartNumber = vPart.PartNumber,
                ScriptJson = vScriptJson,
                Orientation = vOrientation,
                VideoModelId = vVideo.Id,
                PictureModelId = vPicture?.Id,
                Resolution = vResolution,
                StyleName = vStyleName,
                StyleText = vStyleText,
                Captions = aRequest.Captions,
                State = EpisodeStates.Pending,
                CreatedUtc = DateTime.UtcNow
            };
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

            var vKeyPartJson = vPartJson;
            vRuns.Add(new PreparedRun(vRun, vVideo, vPicture, aAt => RunKey(vFile.SeriesKey, vKeyPartJson, vVideo.Id, vStyleText, aAt, vOrientation)));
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

        var vModel = aVisible.FirstOrDefault(aModel => aModel.IsEnabled && aModel.ProviderKind == ProviderKind.ComfyUi
            && aModel.Task is GenerationTaskType.TextToVideo or GenerationTaskType.ImageToVideo);
        return vModel is null
            ? (null, $"ComfyUI answers at {vState.Address}, but it has no video model in TrStudio yet. Add one on ComfyUI models, or pick a paid model.")
            : (vModel, $"Local uses {vModel.DisplayName} on the ComfyUI at {vState.Address}. It makes no sound, so the episode has captions instead of voice.");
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
    public static string FileName(string aTitle, int aPart, string? aResolution = null)
    {
        var vInvalid = Path.GetInvalidFileNameChars().Concat(new[] { ':', '/' }).ToHashSet();
        var vClean = new string((aTitle ?? "Episode").Select(aChar => vInvalid.Contains(aChar) ? '-' : aChar).ToArray()).Trim();
        if (vClean.Length > 80)
        {
            vClean = vClean[..80].Trim();
        }

        var vName = $"{(vClean.Length == 0 ? "Episode" : vClean)} - Part {aPart}";
        return string.IsNullOrWhiteSpace(aResolution) ? vName : $"{vName} - {aResolution}";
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
