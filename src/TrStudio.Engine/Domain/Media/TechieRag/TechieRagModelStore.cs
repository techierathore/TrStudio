#if TECHIERAG_MODEL_STORE
using System.Globalization;
using TechieRag.Media;
using TrStudio.Engine.Domain.ModelSources;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>
/// TechieRag.Media's own list, downloads and removals, shown and used through the library's seam (BRD-377, BRD-385, REQ-FN-196). It is compiled only when the
/// project sets TECHIERAG_MODEL_STORE, together with the first TechieRag version that has MediaModelStore; the published version builds without it.
/// </summary>
/// <param name="aModelRoot">The model folder; the package keeps its versions below its media folder.</param>
/// <param name="aHuggingFace">The address the app's own list is made with; only used to know which of its rows these take the place of.</param>
/// <param name="aKeyFor">The saved Hugging Face key for an address, or null.</param>
public sealed class TechieRagModelStore(string aModelRoot, string aHuggingFace, Func<string, CancellationToken, Task<string?>>? aKeyFor = null) : ILocalModelStore
{
    /// <summary>The start of the engines' names, so they are not taken for the engines of the published version.</summary>
    public const string EnginePrefix = "techierag-media-";

    private const string KeyAddress = "https://huggingface.co/";

    private static readonly Dictionary<string, (string Model, string Start)> cTakesPlaceOf = new()
    {
        ["sd-turbo"] = ("sd-turbo", string.Empty), ["minimax-h3-ref2va-bf16"] = ("minimax-h3", "Ref2VA/"), ["minimax-h3-fl2va-bf16"] = ("minimax-h3", LocalModelFile.WholeList),
    };

    private readonly Lock objLock = new();
    private readonly Dictionary<string, MediaModelStore> objPreviews = [];
    private readonly Lazy<IReadOnlyList<LocalModelDefinition>> objDefinitions = new(() => Definitions(aHuggingFace));
    private string strKey = string.Empty;
    private MediaModelStore? objStore;

    /// <summary>The store as it was last asked for. It looks in the model folder and nowhere else.</summary>
    internal MediaModelStore Current => Store(null);

    /// <summary>The model folder.</summary>
    internal string ModelRoot => aModelRoot;

    /// <summary>The package's version with exactly these files; null when it has none.</summary>
    /// <param name="aVersion">The version as the library shows it.</param>
    /// <returns>The version of the package.</returns>
    internal static MediaModelManifest? ManifestOf(StudioModelVersion aVersion) => MediaModelCatalogue.Manifests.FirstOrDefault(aManifest =>
        aManifest.ModelId == aVersion.ModelId && EngineOf(aManifest) == aVersion.Engine && aManifest.Parts.Count == aVersion.Parts.Count
        && aManifest.Parts.Zip(aVersion.Parts).All(aPair => aPair.First.Path == aPair.Second.FileName && aPair.First.Sha256 == aPair.Second.Sha256));

    /// <inheritdoc/>
    public IReadOnlyList<LocalModelDefinition> GetDefinitions() => objDefinitions.Value;

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<LocalStoreFile>>> ReadAsync(CancellationToken aCancellationToken)
    {
        var vHere = await Said(() => Current.GetInventoryAsync(aCancellationToken)).ConfigureAwait(false);
        return vHere.ToDictionary(aStatus => aStatus.Manifest.Id, aStatus => (IReadOnlyList<LocalStoreFile>)[.. aStatus.Parts.Select(aPart => new LocalStoreFile(
            aPart.Part.Path, aPart.LocalPath, aPart.BytesHere, aPart.State is MediaPartState.PresentUnchecked or MediaPartState.Verified or MediaPartState.WrongContent,
            aPart.State == MediaPartState.Verified, aPart.State is MediaPartState.WrongContent or MediaPartState.WrongSize, aPart.IsManaged))]);
    }

    /// <inheritdoc/>
    public async Task FetchAsync(string aStoreId, IProgress<StudioModelTransfer> aProgress, CancellationToken aCancellationToken)
    {
        var vKey = aKeyFor is null ? null : await aKeyFor(KeyAddress, aCancellationToken).ConfigureAwait(false);
        var vStore = Store(vKey ?? string.Empty);
        try
        {
            // The package ends this call only when its files are closed, so a stop is a real stop. The bytes stay for the next call.
            var vNow = await Said(() => vStore.DownloadAsync(aStoreId, new Told<MediaTransfer>(aTransfer => aProgress.Report(new StudioModelTransfer
            {
                State = aTransfer.State == MediaTransferState.Checking ? StudioTransferState.Checking : aTransfer.State == MediaTransferState.Waiting ? StudioTransferState.Waiting : StudioTransferState.Downloading,
                BytesHere = aTransfer.BytesHere, BytesLeft = aTransfer.BytesLeft, BytesFetched = aTransfer.BytesFetched, Line = aTransfer.Line,
            })), aCancellationToken)).ConfigureAwait(false);
            if (vNow.State != MediaVersionState.Verified)
            {
                throw new StudioContractException(new StudioError(StudioErrorCode.BytesChanged, "The files changed while they were checked. Get it again.", true, vNow.Line));
            }
        }
        catch (OperationCanceledException vStopped) when (!aCancellationToken.IsCancellationRequested)
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.InUse, "Another part of the app stopped this download. What is here is kept; Resume goes on from there.", true), vStopped);
        }
    }

    /// <inheritdoc/>
    public async Task CheckAsync(string aStoreId, CancellationToken aCancellationToken)
    {
        // The package reads every byte again and uses no network for it.
        var vNow = await Said(() => Current.GetStatusAsync(aStoreId, MediaCheck.Full, aCancellationToken)).ConfigureAwait(false);
        if (vNow.State != MediaVersionState.Verified)
        {
            throw new StudioContractException(new StudioError(vNow.State == MediaVersionState.Damaged ? StudioErrorCode.BytesChanged : StudioErrorCode.ModelNotReady, vNow.Line));
        }
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<LocalStoreRemoved>> RemovalsAsync(CancellationToken aCancellationToken) =>
        [.. (await Said(() => Current.GetRemovalsAsync(aCancellationToken)).ConfigureAwait(false)).Select(aRemoval => new LocalStoreRemoved(aRemoval.RemovalId, aRemoval.UndoUntilUtc.UtcDateTime, aRemoval.VersionId, aRemoval.RemovedUtc.UtcDateTime))];

    /// <inheritdoc/>
    public async Task<LocalStorePreview> PreviewAsync(string aStoreId, CancellationToken aCancellationToken)
    {
        var vStore = Current;
        var vSeen = await Said(() => vStore.PreviewRemovalAsync(aStoreId, aCancellationToken)).ConfigureAwait(false);
        lock (objLock)
        {
            objPreviews[vSeen.PreviewId] = vStore;
        }

        // The package names whole paths; the library shows the version's own names.
        var vGoes = vSeen.Removes.Select(aFile => aFile.Path).ToHashSet();
        var vStatus = await Said(() => vStore.GetStatusAsync(aStoreId, MediaCheck.Quick, aCancellationToken)).ConfigureAwait(false);
        return new LocalStorePreview(vSeen.PreviewId, [.. vStatus.Parts.Where(aPart => Paths(aPart).Any(vGoes.Contains)).Select(aPart => aPart.Part.Path)], vSeen.BytesFreed,
            vSeen.Refusal is { } vWhy ? new StudioError(StudioErrorCode.InUse, vWhy) : null,
            [.. vSeen.Keeps.Where(aFile => !vStatus.Parts.Any(aPart => Paths(aPart).Contains(aFile.Path))).Select(aFile => (aFile.Path, aFile.SizeBytes))]);

        IEnumerable<string> Paths(MediaPartStatus aPart)
        {
            var vPath = Path.Combine(aModelRoot, "media", vStatus.Manifest.Folder, Path.Combine(aPart.Part.Path.Split('/')));
            return [vPath, vPath + ".part", aPart.LocalPath ?? vPath];
        }
    }

    /// <inheritdoc/>
    public async Task<LocalStoreRemoved> RemoveAsync(string aPreviewId, CancellationToken aCancellationToken)
    {
        MediaModelStore? vStore;
        lock (objLock)
        {
            // A preview belongs to the store that made it, and works once.
            objPreviews.Remove(aPreviewId, out vStore);
        }

        if (vStore is null)
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.PreviewExpired, "Look at what would be removed again.", true));
        }

        var vRemoved = await Said(() => vStore.RemoveAsync(aPreviewId, aCancellationToken)).ConfigureAwait(false);
        return new LocalStoreRemoved(vRemoved.RemovalId, vRemoved.UndoUntilUtc.UtcDateTime);
    }

    /// <inheritdoc/>
    public Task UndoAsync(string aRemovalId, CancellationToken aCancellationToken) => Said(() => Current.UndoRemovalAsync(aRemovalId, aCancellationToken));

    /// <inheritdoc/>
    public Task PurgeAsync(CancellationToken aCancellationToken) => Said(() => Current.PurgeRemovalsAsync(aCancellationToken));

    /// <summary>Runs a call of the package and says its failure in the app's own words.</summary>
    internal static async Task<T> Said<T>(Func<Task<T>> aCall)
    {
        try
        {
            return await aCall().ConfigureAwait(false);
        }
        catch (MediaModelException vNo)
        {
            throw new StudioContractException(ErrorOf(vNo), vNo);
        }
    }

    /// <summary>A failure of the package as the contract names it.</summary>
    internal static StudioError ErrorOf(MediaModelException aFailure) => aFailure.Code switch
    {
        MediaModelError.Unknown => new(StudioErrorCode.NotFound, aFailure.Message),
        MediaModelError.NotRunnable => new(StudioErrorCode.ModelIncompatible, aFailure.Message),
        MediaModelError.NotInstalled => new(StudioErrorCode.ModelNotReady, "This version is not whole on this Mac. Get it in Model Library first; nothing was downloaded.", false, aFailure.Message),
        MediaModelError.DigestMismatch => new(StudioErrorCode.BytesChanged, aFailure.Message, true),
        MediaModelError.NotEnoughDisk => new(StudioErrorCode.NotEnoughDisk, aFailure.Message, true),
        MediaModelError.PreviewExpired or MediaModelError.PreviewStale or MediaModelError.RecoveryExpired => new(StudioErrorCode.PreviewExpired, aFailure.Message, true),
        MediaModelError.TransferFailed => new(StudioErrorCode.NetworkFailed, aFailure.Message, true),
        MediaModelError.PathNotAllowed or MediaModelError.NotManaged => new(StudioErrorCode.PermissionDenied, aFailure.Message),
        MediaModelError.InUse or MediaModelError.RemovalRefused or MediaModelError.RecoveryCollision => new(StudioErrorCode.InUse, aFailure.Message, true),
        _ => new(StudioErrorCode.Unknown, aFailure.Message),
    };

    /// <summary>The engine's name in this app.</summary>
    internal static string EngineOf(MediaModelManifest aManifest) => EnginePrefix + (aManifest.EngineId == MediaModelManifest.H3EngineId ? "h3" : "sd");

    /// <summary>Stores on one folder share their downloads and holds, so a new one for another key loses nothing.</summary>
    private MediaModelStore Store(string? aKey)
    {
        lock (objLock)
        {
            if (objStore is null || (aKey is not null && aKey != strKey))
            {
                strKey = aKey ?? strKey;
                objStore = new MediaModelStore(new MediaModelStoreOptions { ModelRoot = aModelRoot, ExternalRoots = [], HuggingFaceToken = strKey.Length > 0 ? strKey : null });
            }

            return objStore;
        }
    }

    private static IReadOnlyList<LocalModelDefinition> Definitions(string aHuggingFace)
    {
        var vOwn = LocalModelCatalogue.GetDefinitions(aHuggingFace);
        return [.. MediaModelCatalogue.Manifests.Select(aManifest => new LocalModelDefinition
        {
            StoreId = aManifest.Id, ModelId = aManifest.ModelId, ModelName = aManifest.ModelName, VersionName = aManifest.VersionName, Engine = EngineOf(aManifest), Format = aManifest.Format,
            Kind = aManifest.Parts.Any(aPart => aPart.Role == MediaPartRole.VideoVae) || aManifest.Tasks.Any(aTask => aTask.Outputs.HasFlag(MediaOutputs.Video)) ? StudioModelKind.Video : StudioModelKind.Picture,
            SourceRevision = (aManifest.Parts.FirstOrDefault(aPart => aPart.Role is MediaPartRole.Transformer or MediaPartRole.WholeModel) ?? aManifest.Parts[0]).Revision,
            Folder = $"media/{aManifest.Folder}", NeededBytes = aManifest.NeededMemoryBytes,
            Completes = cTakesPlaceOf.TryGetValue(aManifest.Id, out var vRow) ? vOwn.FirstOrDefault(aOne => aOne.ModelId == vRow.Model && aOne.Files.Any(aFile => aFile.FileName.StartsWith(vRow.Start, StringComparison.Ordinal)))?.VersionId : null,
            Files = [.. aManifest.Parts.Select(aPart => new LocalModelFile
            {
                Role = RoleOf(aPart.Role), FileName = aPart.Path, SizeBytes = aPart.SizeBytes, Sha256 = aPart.Sha256, SourceRevision = aPart.Revision, SourceAddress = aPart.SourceAddress.AbsoluteUri,
            })],
        })];
    }

    private static string RoleOf(MediaPartRole aRole) => aRole switch
    {
        MediaPartRole.Transformer => "transformer",
        MediaPartRole.TextEncoder => "text-encoder",
        MediaPartRole.PictureVae or MediaPartRole.VideoVae => "picture-decoder",
        MediaPartRole.SoundVae => "sound-decoder",
        MediaPartRole.Adapter => "adapter",
        MediaPartRole.Tokenizer => "tokenizer",
        MediaPartRole.Configuration => "configuration",
        _ => "weights",
    };

    /// <summary>Tells each step at once and in order.</summary>
    /// <param name="aTell">Told.</param>
    internal sealed class Told<T>(Action<T> aTell) : IProgress<T>
    {
        /// <inheritdoc/>
        public void Report(T aValue) => aTell(aValue);
    }
}

/// <summary>
/// Makes pictures and clips with exactly the version that was chosen, by the package's own generators (REQ-FN-191, REQ-FN-197). They never download, they check
/// every file before they load it, and they hold the files while they run.
/// </summary>
/// <param name="aEngine">The name, one of the two the store gives.</param>
/// <param name="aStore">The store.</param>
/// <param name="aFreer">Lets a text model outside this app go first, as before every shot (BRD-349).</param>
/// <param name="aCreate">Makes a generator; the package's own when null. Tests give a tiny one.</param>
public sealed class TechieRagVersionEngine(string aEngine, TechieRagModelStore aStore, ITechieRagMemoryFreer? aFreer = null, Func<string, IMediaGenerator>? aCreate = null) : ILocalStudioEngine
{
    /// <summary>The names of the package's two engines.</summary>
    public static IReadOnlyList<string> Engines { get; } = [TechieRagModelStore.EnginePrefix + "sd", TechieRagModelStore.EnginePrefix + "h3"];

    /// <inheritdoc/>
    public string Engine => aEngine;

    /// <inheritdoc/>
    public IReadOnlyList<StudioModelTask> TasksFor(StudioModelVersion aVersion, string? aLinkSource) =>
        aVersion.Engine != aEngine || TechieRagModelStore.ManifestOf(aVersion) is not { } vManifest ? [] : [.. vManifest.Tasks.SelectMany(aTask => Shown(aTask, vManifest))];

    /// <inheritdoc/>
    public StudioError? Refusal(LocalStudioWork aWork)
    {
        if (WorkOf(aWork) is not { } vWork)
        {
            return new StudioError(StudioErrorCode.ModelIncompatible, "This version does not do this work.");
        }

        foreach (var (vName, vValue) in new[] { ("Width", aWork.Settings.Width), ("Height", aWork.Settings.Height) })
        {
            if (vValue is { } vGiven && vWork.Settings.FirstOrDefault(aSetting => aSetting.Name == vName) is { Step: > 1 } vRule && vGiven % (int)vRule.Step != 0)
            {
                return new StudioError(StudioErrorCode.InvalidRequest, $"{vName} must be a multiple of {(int)vRule.Step}.");
            }
        }

        return string.IsNullOrWhiteSpace(aWork.Prompt) ? new StudioError(StudioErrorCode.InvalidRequest, "Write what it should show.")
            : vWork.Input == typeof(ClipFromFramesInput) && aWork.Inputs.Count == 0 ? new StudioError(StudioErrorCode.InvalidRequest, "Choose the first picture, the last one, or both.")
            : EnginePictures.Problem(aWork) ?? H3StudioEngine.VoiceProblem(aWork);
    }

    /// <inheritdoc/>
    public async Task<LocalStudioMade> MakeAsync(LocalStudioWork aWork, IProgress<LocalStudioStep> aProgress, CancellationToken aCancellationToken)
    {
        var vManifest = TechieRagModelStore.ManifestOf(aWork.Version);
        var vWork = vManifest is null ? null : WorkOf(aWork);
        if (vWork is null)
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.ModelIncompatible, "This version does not do this work."));
        }

        if (vWork.Outputs.HasFlag(MediaOutputs.Video) && aFreer is not null)
        {
            aProgress.Report(new LocalStudioStep("Letting the text model go first.", null));
            await aFreer.FreeAsync(aCancellationToken).ConfigureAwait(false);
        }

        try
        {
            if (aCreate is null && vWork.Outputs.HasFlag(MediaOutputs.Video))
            {
                // The same two programs as every clip of this app; the package looks for them where this names them.
                TechieRagNative.PrepareH3(TechieRagMedia.ProgramPath("ffmpeg"), TechieRagMedia.ProgramPath("ffprobe"));
            }

            var vMaker = aCreate?.Invoke(vManifest!.Id) ?? MediaGeneratorFactory.CreateForVersion(vManifest!.Id, new MediaGeneratorOptions { ModelRoot = aStore.ModelRoot }, aStore.Current);
            using var vPictures = await EnginePictures.PrepareAsync(aWork, aCancellationToken).ConfigureAwait(false);
            var vMade = await vMaker.GenerateAsync(InputOf(vPictures.Work, vWork), new TechieRagModelStore.Told<MediaProgress>(aStep => aProgress.Report(StepOf(aStep))), aCancellationToken).ConfigureAwait(false);
            return new LocalStudioMade(vMade.FilePath) { Load = vMade.LoadTime, PeakMemoryBytes = vMade.PeakMemoryBytes };
        }
        catch (MediaModelException vNo)
        {
            throw new StudioContractException(TechieRagModelStore.ErrorOf(vNo), vNo);
        }
        catch (TechieRagRefusal vNo)
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.EngineFailed, vNo.Message, true), vNo);
        }
        catch (PlatformNotSupportedException vNo)
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.ModelIncompatible, "This version needs a Mac with Apple Silicon.", false, vNo.Message), vNo);
        }
        catch (ArgumentException vNo)
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.InvalidRequest, "The engine does not take these settings or files.", false, vNo.Message), vNo);
        }
        catch (MediaGenerationException vNo)
        {
            throw new StudioContractException(new StudioError(StudioErrorCode.EngineFailed, "The engine stopped, so nothing was kept. Try again.", true, vNo.Message), vNo);
        }
    }

    /// <summary>One kind of work of the package as the contract shows it. A voice is optional for a clip and needed for talking, so that one is shown as two.</summary>
    private static IEnumerable<StudioModelTask> Shown(MediaModelTask aTask, MediaModelManifest aManifest)
    {
        if (TaskOf(aTask) is not { } vKind || (aTask.Input == typeof(ClipFromPictureInput) && aManifest.Tasks.Any(aOther => aOther.Input == typeof(TalkingClipInput))))
        {
            yield break;
        }

        var vSettings = aTask.Settings.Select(aSetting => new ModelParamSpec
        {
            Key = aSetting.Name, Label = aSetting.Name switch { "Seconds" => "Length in seconds", "FramesPerSecond" => "Pictures per second", _ => aSetting.Name },
            Type = aSetting.Name is nameof(StudioGenerationSettings.Seconds) or nameof(StudioGenerationSettings.Guidance) or nameof(StudioGenerationSettings.FramesPerSecond) ? "float" : "int",
            DefaultValue = aSetting.Default.ToString("0.##", CultureInfo.InvariantCulture), Min = aSetting.Minimum, Max = aSetting.Maximum,
        }).ToList();
        if (aTask.CanBeSilent)
        {
            vSettings.Add(new ModelParamSpec { Key = nameof(StudioGenerationSettings.WithSound), Type = "bool", Label = "With sound", DefaultValue = "true" });
        }

        var vShown = new StudioModelTask
        {
            Task = vKind, TakesPrompt = true, TakesSeed = true, MakesSound = aTask.Outputs.HasFlag(MediaOutputs.Sound), Settings = vSettings,
            Inputs = aTask.Input == typeof(PictureFromPicturesInput)
                ? [new StudioModelInput(StudioReferenceRole.SourcePicture, 1, 1), new StudioModelInput(StudioReferenceRole.Reference, 0, aTask.Slots[0].Maximum - 1)]
                : [.. aTask.Slots.Select(aSlot => new StudioModelInput(RoleOf(aSlot.Role), aSlot.Minimum, aSlot.Maximum))],
        };
        yield return vShown;
        if (aTask.Input == typeof(TalkingClipInput))
        {
            yield return vShown with { Task = GenerationTaskType.LipSync, Inputs = [.. vShown.Inputs.Select(aInput => aInput.Role == StudioReferenceRole.VoiceSample ? aInput with { Minimum = 1 } : aInput)] };
        }
    }

    private static GenerationTaskType? TaskOf(MediaModelTask aTask) => aTask.Input == typeof(PictureFromTextInput) ? GenerationTaskType.TextToImage
        : aTask.Input == typeof(PictureFromPicturesInput) ? GenerationTaskType.ImageToImage
        : aTask.Input == typeof(ClipFromTextInput) ? GenerationTaskType.TextToVideo
        : aTask.Input == typeof(ClipFromFramesInput) || aTask.Input == typeof(ClipFromPictureInput) || aTask.Input == typeof(TalkingClipInput) ? GenerationTaskType.ImageToVideo : null;

    private static StudioReferenceRole RoleOf(MediaInputRole aRole) => aRole switch
    {
        MediaInputRole.FirstFrame => StudioReferenceRole.FirstFrame,
        MediaInputRole.LastFrame => StudioReferenceRole.LastFrame,
        MediaInputRole.VoiceSample => StudioReferenceRole.VoiceSample,
        _ => StudioReferenceRole.Reference,
    };

    /// <summary>The package's kind of work for a request: the first that is this task and takes these files.</summary>
    private static MediaModelTask? WorkOf(LocalStudioWork aWork)
    {
        var vWanted = aWork.Task == GenerationTaskType.LipSync ? GenerationTaskType.ImageToVideo : aWork.Task;
        var vRoles = aWork.Inputs.Select(aInput => aInput.Role).ToHashSet();
        return TechieRagModelStore.ManifestOf(aWork.Version)?.Tasks.FirstOrDefault(aTask => TaskOf(aTask) == vWanted
            && (aTask.Input == typeof(PictureFromPicturesInput) || vRoles.IsSubsetOf(aTask.Slots.Select(aSlot => RoleOf(aSlot.Role)))));
    }

    private static MediaInput InputOf(LocalStudioWork aWork, MediaModelTask aTask)
    {
        var vSet = aWork.Settings;
        int Whole(string aName, int? aGiven) => aGiven ?? (int)(aTask.Settings.FirstOrDefault(aSetting => aSetting.Name == aName)?.Default ?? 0);
        var (vWidth, vHeight, vSteps) = (Whole("Width", vSet.Width), Whole("Height", vSet.Height), Whole("Steps", vSet.Steps));
        var vSeconds = vSet.Seconds ?? aTask.Settings.FirstOrDefault(aSetting => aSetting.Name == "Seconds")?.Default ?? 0;
        var vHasSound = vSet.WithSound != false;
        var vSeed = aWork.Seed ?? 1;
        var vPictures = aWork.Files(StudioReferenceRole.Reference);
        var (vPrompt, vPicture, vClip) = (aWork.Prompt, aWork.OutputBase + ".png", aWork.OutputBase + ".mp4");
        return aTask.Input == typeof(PictureFromTextInput) ? new PictureFromTextInput { Prompt = vPrompt, OutputPath = vPicture, Seed = vSeed, Width = vWidth, Height = vHeight, Steps = vSteps, GuidanceScale = (float)(vSet.Guidance ?? 1) }
            : aTask.Input == typeof(PictureFromPicturesInput) ? new PictureFromPicturesInput { Prompt = vPrompt, OutputPath = vPicture, Seed = vSeed, Width = vWidth, Height = vHeight, Steps = vSteps, Pictures = [.. aWork.Files(StudioReferenceRole.SourcePicture), .. vPictures] }
            : aTask.Input == typeof(ClipFromTextInput) ? new ClipFromTextInput { Prompt = vPrompt, OutputPath = vClip, Seed = vSeed, Width = vWidth, Height = vHeight, Steps = vSteps, Seconds = vSeconds, Sound = vHasSound }
            : aTask.Input == typeof(ClipFromFramesInput) ? new ClipFromFramesInput { Prompt = vPrompt, OutputPath = vClip, Seed = vSeed, Width = vWidth, Height = vHeight, Steps = vSteps, Seconds = vSeconds, Sound = vHasSound, FirstFrame = aWork.Files(StudioReferenceRole.FirstFrame).FirstOrDefault(), LastFrame = aWork.Files(StudioReferenceRole.LastFrame).FirstOrDefault() }
            : aTask.Input == typeof(TalkingClipInput) ? new TalkingClipInput { Prompt = vPrompt, OutputPath = vClip, Seed = vSeed, Width = vWidth, Height = vHeight, Steps = vSteps, Seconds = vSeconds, Pictures = vPictures, Voices = aWork.Files(StudioReferenceRole.VoiceSample) }
            : new ClipFromPictureInput { Prompt = vPrompt, OutputPath = vClip, Seed = vSeed, Width = vWidth, Height = vHeight, Steps = vSteps, Seconds = vSeconds, Picture = vPictures[0] };
    }

    private static LocalStudioStep StepOf(MediaProgress aStep)
    {
        var vPercent = aStep.Total > 0 ? (int?)Math.Clamp(100.0 * aStep.Completed / aStep.Total, 0, 100) : null;
        return aStep.Stage switch
        {
            "check" => new LocalStudioStep("Checking the model's files.", vPercent),
            "video decode" => new LocalStudioStep("Turning the result into pictures. Stop can take some minutes in this step.", null),
            "sound decode" => new LocalStudioStep("Turning the result into sound.", null),
            "finish" => new LocalStudioStep("Writing the file.", null),
            // The engine's own word for the long middle part says nothing to a reader.
            { } vStage when vStage.StartsWith("denoise", StringComparison.Ordinal) && aStep.Total > 0 => new LocalStudioStep($"Making it: step {aStep.Completed} of {aStep.Total}.", vPercent),
            _ => new LocalStudioStep(aStep.Total > 0 ? $"Making it: {aStep.Stage}, {aStep.Completed} of {aStep.Total}." : $"Making it: {aStep.Stage}.", vPercent),
        };
    }
}
#endif
