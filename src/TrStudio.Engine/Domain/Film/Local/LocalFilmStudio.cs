using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Video;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Film.Local;

/// <summary>
/// Films made by TrStudio itself on this Mac (BRD-384): the sheets, the first pictures, the talking and the silent shots, the speech and its check
/// go through the app's own model library, generation service and voice service. No ComfyUI, no LM Studio, no rented or paid computer is asked on
/// this way, and none takes the place of a missing engine: what is missing is named and nothing starts.
/// </summary>
public sealed class LocalFilmStudio(IAssetRepository aAssets, IAssetStorage aStorage, ICartoonMedia aMedia, IEpisodeComposer aComposer, IClipJoiner aJoiner, ILogger<LocalFilmStudio> aLogger,
    IStudioModelLibrary? aLibrary = null, IStudioGenerationService? aGeneration = null, IStudioVoiceService? aVoice = null, IPresetVoiceCatalog? aVoices = null)
{
    private const string cGet = "Get one in Model Library; nothing was started.";
    private const string cGetAll = "Get them in Model Library; nothing was started.";
    private static readonly string[] cSpoken = ["en", "hi"];
    private static readonly StudioReferenceRole[] cSounds = [StudioReferenceRole.Soundtrack, StudioReferenceRole.VoiceSample];

    /// <summary>Whether this build has engines of its own; which versions are on the Mac is another question.</summary>
    public bool IsInBuild => aLibrary is not null && aGeneration is not null;

    /// <summary>How long the voice may take to start.</summary>
    internal TimeSpan VoiceWait { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>Looks at every engine the film needs, before anything is made. Every missing part is named, not only the first.</summary>
    /// <param name="aNeeds">What the story asks for.</param>
    /// <param name="aUserId">The user.</param>
    /// <param name="aStart">Whether the voice is also started, as the film is about to begin; a look at the plan starts nothing.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>The versions, what is missing and what is good to know.</returns>
    public async Task<LocalFilmCheck> CheckAsync(LocalFilmNeeds aNeeds, string aUserId, bool aStart, CancellationToken aStop)
    {
        var vNothing = new LocalFilmModels(null, null, null, null, null);
        if (aLibrary is null || aGeneration is null)
        {
            return new(vNothing, "TrStudio's own film engines are not in this build. Choose another computer under Made on; nothing was started.", string.Empty);
        }

        IReadOnlyList<StudioModelVersion> vAll;
        try
        {
            vAll = (await aLibrary.GetCatalogueAsync(null, aStop).ConfigureAwait(false)).Versions;
        }
        catch (StudioContractException vException)
        {
            return new(vNothing, $"The models on this Mac could not be read: {CartoonStoryReader.Sentence(vException.Error.Message)} Nothing was started.", string.Empty);
        }

        var vModels = Pick(vAll, aNeeds);
        var vModelGaps = new List<string>();
        var vWaiting = new List<string>();
        void Need(StudioModelVersion? aFound, string aWhat, string aNeed, Func<StudioModelVersion, bool> aCan)
        {
            if (aFound is null && vAll.FirstOrDefault(aVersion => Waits(aVersion) && aCan(aVersion)) is { } vWaits)
            {
                vWaiting.Add(Waiting(vWaits, aWhat.ToLowerInvariant()));
            }
            else if (aFound is null)
            {
                vModelGaps.Add($"{aWhat} need {aNeed}{(vAll.Any(aVersion => aVersion.Readiness == StudioModelReadiness.Verified && aCan(aVersion)) ? " that fits this Mac's memory" : string.Empty)}.");
            }
        }

        Need(vModels.Draw, "Sheets", "a picture version that draws from words", Draws);
        Need(vModels.Follow, "First pictures", "a picture version that follows other pictures", Follows);
        if (aNeeds.Talking)
        {
            Need(vModels.Talk, "Talking shots", aNeeds.MostSpeakers > 1 ? "a video version that makes a face speak a given sound with several voices" : "a video version that makes a face speak a given sound", aVersion => Talks(aVersion, aNeeds.MostSpeakers));
        }

        if (aNeeds.Silent)
        {
            Need(vModels.Move, "Silent shots", "a video version that starts from a picture", Moves);
        }

        var vOther = new List<string>();
        if (aNeeds.Speaks && await VoiceProblemAsync(vAll, aNeeds.Language, vModelGaps, vWaiting, aStop).ConfigureAwait(false) is { } vNoVoice)
        {
            vOther.Add(vNoVoice);
        }

        if (!aComposer.IsAvailable)
        {
            vOther.Add("The scenes cannot be joined into a video on this computer.");
        }

        vOther.InsertRange(0, vWaiting.Distinct());
        if (vModelGaps.Count == 0 && vOther.Count == 0 && vModels.Draw is { } vDraw)
        {
            // The engine itself is asked too: it knows the memory and the disk of this moment, the list does not.
            var vAsked = await aGeneration.CheckAsync(new StudioGenerationRequest { Task = GenerationTaskType.TextToImage, ModelVersionId = vDraw.VersionId, Prompt = "A plain grey wall.", Label = "Film check" }, aUserId, aStop).ConfigureAwait(false);
            vOther.AddRange(vAsked.Problems.Select(aProblem => CartoonStoryReader.Sentence(aProblem.Message)));
            if (vOther.Count == 0 && aNeeds.Speaks && aStart && await StartVoiceAsync(aStop).ConfigureAwait(false) is { } vNotStarted)
            {
                vOther.Add(vNotStarted);
            }
        }

        var vMissing = string.Join(" ", vModelGaps.Concat(vOther));
        vMissing += vMissing.Length == 0 ? string.Empty : " " + (vModelGaps.Count == 0 ? "Nothing was started." : vModelGaps.Count == 1 ? cGet : cGetAll);
        var vUnproven = new[] { vModels.Draw, vModels.Follow, aNeeds.Talking ? vModels.Talk : null, aNeeds.Silent ? vModels.Move : null }.OfType<StudioModelVersion>()
            .Where(aVersion => aVersion.Tasks.All(aTask => !aTask.Proven)).DistinctBy(aVersion => aVersion.VersionId).Select(aVersion => $"{aVersion.ModelName} {aVersion.VersionName}".Trim()).ToList();
        return new(vModels, vMissing, string.Join(" ", new[]
        {
            vModels.Tune is null ? "No music version is here, so the film has no tune." : string.Empty,
            vUnproven.Count == 0 ? string.Empty : $"Not tried on this Mac yet: {string.Join(", ", vUnproven)}.",
        }.Where(aText => aText.Length > 0)));
    }

    /// <summary>The film's own way to the engines, with the versions its check picked.</summary>
    internal LocalFilmRun Open(Guid aRun, string aUserId, string aTitle, LocalFilmModels aModels, IReadOnlyDictionary<string, CartoonPerson> aCast, string aLanguage)
        => new(aRun, aUserId, aTitle, aModels, aCast, aLanguage, aAssets, aStorage, aMedia, aJoiner, aGeneration!, aVoice, aVoices, aLogger);

    private static LocalFilmModels Pick(IReadOnlyList<StudioModelVersion> aAll, LocalFilmNeeds aNeeds)
    {
        // Only whole, checked files that fit; among them one that made a real result here before, then the roomier fit, then the name, so the choice is steady.
        var vUsable = aAll.Where(aVersion => aVersion.Readiness == StudioModelReadiness.Verified && aVersion.MemoryFit?.Fit != StudioFit.TooLarge).ToList();
        StudioModelVersion? Best(Func<StudioModelVersion, bool> aCan, Func<StudioModelVersion, int> aHowGood, params GenerationTaskType[] aTasks) => vUsable.Where(aCan)
            .OrderByDescending(aVersion => aVersion.Tasks.Any(aTask => aTask.Proven && aTasks.Contains(aTask.Task)))
            .ThenByDescending(aHowGood)
            .ThenBy(aVersion => aVersion.MemoryFit?.Fit switch { StudioFit.Fits => 0, StudioFit.Tight => 1, _ => 2 })
            .ThenBy(aVersion => aVersion.ModelName + aVersion.VersionName, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        return new(
            Best(Draws, aVersion => Follows(aVersion) ? 1 : 0, GenerationTaskType.TextToImage),
            Best(Follows, aVersion => Math.Min(9, aVersion.Of(GenerationTaskType.ImageToImage)!.Most(StudioReferenceRole.Reference)), GenerationTaskType.ImageToImage),
            Best(aVersion => Talks(aVersion, aNeeds.MostSpeakers), aVersion => TalkingTask(aVersion)!.Most(StudioReferenceRole.FirstFrame) > 0 ? 1 : 0, GenerationTaskType.LipSync, GenerationTaskType.ImageToVideo),
            Best(Moves, aVersion => aVersion.Of(GenerationTaskType.ImageToVideo)!.Most(StudioReferenceRole.FirstFrame) > 0 ? 1 : 0, GenerationTaskType.ImageToVideo),
            Best(aVersion => aVersion.Of(GenerationTaskType.TextToMusic) is { } vTask && vTask.NeedsOnly(), _ => 0, GenerationTaskType.TextToMusic));
    }

    private static bool Draws(StudioModelVersion aVersion) => aVersion.Of(GenerationTaskType.TextToImage) is { TakesPrompt: true } vTask && vTask.NeedsOnly();

    private static bool Follows(StudioModelVersion aVersion) => aVersion.Of(GenerationTaskType.ImageToImage) is { TakesPrompt: true } vTask
        && vTask.NeedsOnly(StudioReferenceRole.Reference, StudioReferenceRole.SourcePicture) && vTask.Most(StudioReferenceRole.Reference) + vTask.Most(StudioReferenceRole.SourcePicture) > 0;

    /// <summary>The task that makes a face speak: LipSync, or a picture-to-video task that takes the sound.</summary>
    internal static StudioModelTask? TalkingTask(StudioModelVersion aVersion) => aVersion.Tasks
        .Where(aTask => aTask.Task is GenerationTaskType.LipSync or GenerationTaskType.ImageToVideo && aTask.MakesSound && cSounds.Any(aRole => aTask.Most(aRole) > 0)
            && aTask.NeedsOnly([StudioReferenceRole.Reference, .. LocalCapability.Starts, .. cSounds]) && (aTask.Most(StudioReferenceRole.Reference) > 0 || LocalCapability.Starts.Any(aRole => aTask.Most(aRole) > 0)))
        .OrderByDescending(aTask => aTask.Task == GenerationTaskType.LipSync).FirstOrDefault();

    private static bool Talks(StudioModelVersion aVersion, int aSpeakers) => TalkingTask(aVersion) is { } vTask
        && (vTask.Most(StudioReferenceRole.Soundtrack) > 0 || (vTask.TakesPrompt && vTask.Most(StudioReferenceRole.VoiceSample) >= aSpeakers));

    // A Reference is only a look to follow; the shot must start from its very first picture.
    private static bool Moves(StudioModelVersion aVersion) => aVersion.Of(GenerationTaskType.ImageToVideo) is { } vTask
        && vTask.NeedsOnly(LocalCapability.Starts) && LocalCapability.Starts.Any(aRole => vTask.Most(aRole) > 0);

    /// <summary>Every file is here, but nobody read them through yet, so only Check files is missing and no download.</summary>
    private static bool Waits(StudioModelVersion aVersion) => aVersion.Readiness == StudioModelReadiness.Unknown && aVersion.MemoryFit?.Fit != StudioFit.TooLarge
        && aVersion.Parts.Count > 0 && aVersion.Parts.All(aPart => aPart.LocalPath is not null && aPart.Sha256 is not null);

    private static string Waiting(StudioModelVersion aVersion, string aFor)
        => $"{$"{aVersion.ModelName} {aVersion.VersionName}".Trim()} is here for {aFor}, but its files were not read through yet: press Check files beside it in Model Library.";

    private async Task<string?> VoiceProblemAsync(IReadOnlyList<StudioModelVersion> aAll, string aLanguage, List<string> aGaps, List<string> aWaiting, CancellationToken aStop)
    {
        if (aVoice is null)
        {
            return "TrStudio's own voice is not in this build.";
        }

        if (!cSpoken.Contains(aLanguage))
        {
            return "TrStudio's own voice speaks English, Hindi and Hinglish, and this story is in another language.";
        }

        foreach (var (vKind, vFor, vText) in new[]
        {
            (StudioModelKind.SpeechOut, "the voices", "Speech needs a voice version."),
            (StudioModelKind.SpeechIn, "the check of the spoken words", "The check of the spoken words needs a listening version."),
        })
        {
            // A voice that is not in the list at all belongs to the voice's own setup, which its state below tells about.
            var vListed = aAll.Where(aVersion => aVersion.Kind == vKind).ToList();
            if (vListed.Count == 0 || vListed.Any(aVersion => aVersion.Readiness == StudioModelReadiness.Verified))
            {
                continue;
            }

            if (vListed.FirstOrDefault(Waits) is { } vWaits)
            {
                aWaiting.Add(Waiting(vWaits, vFor));
            }
            else
            {
                aGaps.Add(vText);
            }
        }

        var vStatus = await aVoice.GetStatusAsync(aStop).ConfigureAwait(false);
        return vStatus.State == StudioVoiceState.Failed ? $"The voice on this Mac does not work: {CartoonStoryReader.Sentence(vStatus.Error?.Message ?? vStatus.Line)}" : null;
    }

    private async Task<string?> StartVoiceAsync(CancellationToken aStop)
    {
        try
        {
            var vStatus = await aVoice!.GetStatusAsync(aStop).ConfigureAwait(false);
            vStatus = vStatus.State is StudioVoiceState.Stopped or StudioVoiceState.Failed ? await aVoice.StartAsync(aStop).ConfigureAwait(false) : vStatus;
            for (var vUntil = DateTime.UtcNow + VoiceWait; vStatus.State == StudioVoiceState.Starting && DateTime.UtcNow < vUntil; vStatus = await aVoice.GetStatusAsync(aStop).ConfigureAwait(false))
            {
                await Task.Delay(250, aStop).ConfigureAwait(false);
            }

            return vStatus.State == StudioVoiceState.Ready ? null : $"The voice on this Mac did not start: {CartoonStoryReader.Sentence(vStatus.Error?.Message ?? vStatus.Line)}";
        }
        catch (StudioContractException vException)
        {
            return $"The voice on this Mac did not start: {CartoonStoryReader.Sentence(vException.Error.Message)}";
        }
    }
}
