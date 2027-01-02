using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Domain.Video;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Film.Local;

/// <summary>
/// One film's work on this Mac's own engines, with the exact versions its check picked. A failed job keeps its own reason; nothing here asks another
/// version, program or computer instead. The generation service checks consent, age and the bytes of every picture itself, so each one is handed over
/// with its hash and with whose likeness it is.
/// </summary>
internal sealed partial class LocalFilmRun : IFilmPictures
{
    private const int cHearRate = 16000;

    // An engine makes whole groups of pictures, so a clip may end up to this many seconds early.
    private const double cRounding = 0.4;

    // The voice takes no seed. Another speed is another reading of the same words.
    private static readonly double[] cSpeeds = [1, 0.95, 1.05, 0.9];

    private readonly Guid objRun;
    private readonly string objUser;
    private readonly string objTitle;
    private readonly IReadOnlyDictionary<string, CartoonPerson> objCast;
    private readonly IAssetRepository objAssets;
    private readonly IAssetStorage objStorage;
    private readonly ICartoonMedia objMedia;
    private readonly IStudioGenerationService objGeneration;
    private readonly IStudioVoiceService? objVoice;
    private readonly IClipJoiner objJoiner;
    private readonly ILogger objLogger;
    private readonly Dictionary<string, string> objVoices = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Guid> objMade = [];
    private Dictionary<string, CartoonPerson> objSheets = [];

    internal LocalFilmRun(Guid aRun, string aUserId, string aTitle, LocalFilmModels aModels, IReadOnlyDictionary<string, CartoonPerson> aCast, string aLanguage,
        IAssetRepository aAssets, IAssetStorage aStorage, ICartoonMedia aMedia, IClipJoiner aJoiner, IStudioGenerationService aGeneration, IStudioVoiceService? aVoice, IPresetVoiceCatalog? aPresets, ILogger aLogger)
    {
        (objRun, objUser, objTitle, Models, objCast) = (aRun, aUserId, aTitle, aModels, aCast);
        (objAssets, objStorage, objMedia, objJoiner, objGeneration, objVoice, objLogger) = (aAssets, aStorage, aMedia, aJoiner, aGeneration, aVoice, aLogger);
        GiveVoices(aPresets, aLanguage);
    }

    /// <summary>The versions this film is made with.</summary>
    internal LocalFilmModels Models { get; }

    /// <summary>Told each new line of the running job, for the screen.</summary>
    internal Func<string, Task>? Told { get; set; }

    /// <summary>
    /// Asked right before every job of a scene: why its people may not be shown any more, or null. A long shot is several jobs, and an agreement can
    /// be taken back between two of them.
    /// </summary>
    internal Func<CancellationToken, Task<string?>>? Refuses { get; set; }

    /// <summary>The voice each invented person speaks with: chosen by the story's order, so a film that goes on keeps them.</summary>
    internal IReadOnlyDictionary<string, string> Voices => objVoices;

    /// <summary>Says which person each character sheet shows, so its pictures are never handed over as an invented face.</summary>
    internal void Sheets(IReadOnlyDictionary<string, string> aNames)
        => objSheets = aNames.Where(aName => objCast.ContainsKey(aName.Key)).ToDictionary(aName => aName.Value, aName => objCast[aName.Key]);

    /// <summary>How long one shot with these words can be; null when there is no limit. A shot whose speaker is only heard is a silent one, made in as many parts as it needs.</summary>
    /// <param name="aTalks">A speaker is seen.</param>
    internal double? MostSeconds(bool aTalks) => aTalks && Models.Talk is { } vTalk ? LocalFilmStudio.TalkingTask(vTalk)?.MostSeconds() : null;

    /// <inheritdoc />
    public Task<byte[]> MakeAsync(FilmSubject aSubject, FilmView aView, byte[]? aReference, CancellationToken aStop) => FollowAsync(aSubject, aView, aReference is null ? [] : [aReference], aStop);

    /// <inheritdoc />
    public async Task<byte[]> FollowAsync(FilmSubject aSubject, FilmView aView, IReadOnlyList<byte[]> aFollowed, CancellationToken aStop)
    {
        var vPerson = objSheets.GetValueOrDefault(aSubject.Name);
        var vFollowed = new List<LocalPicture>();
        var vWhich = string.Empty;
        foreach (var vPicture in aFollowed)
        {
            var (vFile, vIsWhole) = await OwnAsync(vPerson, vPicture, aStop).ConfigureAwait(false);
            vFollowed.Add(vFile);
            vWhich += $"Image {vFollowed.Count} is this person{(vIsWhole ? " from head to shoes, for the build and the height" : ", for the face")}. ";
        }

        var vMade = await DrawAsync((aFollowed.Count > 1 ? vWhich : string.Empty) + FilmPictures.Prompt(aSubject, aView, aFollowed.Count > 0), vFollowed, aView.Width, aView.Height, Random.Shared.NextInt64(1, int.MaxValue),
            $"{objTitle}: {aSubject.Name}, {aView.Label}", aStop).ConfigureAwait(false);
        return await File.ReadAllBytesAsync(vMade.Path, aStop).ConfigureAwait(false);
    }

    /// <summary>A picture a sheet's view follows. The saved ones go along as the person's own, each with its own photo; a view made before goes along as the person's likeness too.</summary>
    private async Task<(LocalPicture File, bool IsWhole)> OwnAsync(CartoonPerson? aPerson, byte[] aPicture, CancellationToken aStop)
    {
        async Task<bool> IsAsync(string? aPath) => aPath is not null && File.Exists(aPath) && (await File.ReadAllBytesAsync(aPath, aStop).ConfigureAwait(false)).AsSpan().SequenceEqual(aPicture);
        if (aPerson is not null && await IsAsync(aPerson.PicturePath).ConfigureAwait(false))
        {
            return (Of(aPerson with { MorePictures = [] }), false);
        }

        foreach (var vMore in aPerson?.MorePictures ?? [])
        {
            if (await IsAsync(vMore.Path).ConfigureAwait(false))
            {
                return (new(vMore.Path, aPerson!.CharacterId, RealName(aPerson), People: vMore.Shows is { } vShows ? [vShows] : On(aPerson)), vMore.Kind == "full-length");
            }
        }

        return (new(await KeepAsync(aPicture, ".png", aStop).ConfigureAwait(false), aPerson?.CharacterId, RealName(aPerson), People: On(aPerson)), false);
    }

    /// <inheritdoc />
    public string Maker(bool aFollows) => (aFollows ? Models.Follow : Models.Draw) is { } vVersion ? $"{vVersion.ModelName} {vVersion.VersionName}".Trim() : string.Empty;

    /// <summary>A shot's first picture, which follows the sheets of the people, the place and the things in it.</summary>
    /// <param name="aWords">What it shows; "Image 1" is the first picture handed over.</param>
    /// <param name="aFollowed">The sheets, people first.</param>
    /// <param name="aWidth">The width.</param>
    /// <param name="aHeight">The height.</param>
    /// <param name="aSeed">The seed.</param>
    /// <param name="aLabel">What the queue shows.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>The picture in the library.</returns>
    internal Task<LocalPicture> FirstAsync(string aWords, IReadOnlyList<LocalPicture> aFollowed, int aWidth, int aHeight, long aSeed, string aLabel, CancellationToken aStop)
        => DrawAsync(aWords, aFollowed, aWidth, aHeight, aSeed, aLabel, aStop);

    private async Task<LocalPicture> DrawAsync(string aWords, IReadOnlyList<LocalPicture> aFollowed, int aWidth, int aHeight, long aSeed, string aLabel, CancellationToken aStop)
    {
        var vVersion = aFollowed.Count == 0 ? Models.Draw! : Models.Follow!;
        var vTask = vVersion.Of(aFollowed.Count == 0 ? GenerationTaskType.TextToImage : GenerationTaskType.ImageToImage)!;
        var vRoles = Roles(vTask, aFollowed.Count, StudioReferenceRole.SourcePicture, StudioReferenceRole.Reference);
        var vReferences = new List<StudioAssetReference>();
        for (var vIndex = 0; vIndex < vRoles.Count; vIndex++)
        {
            vReferences.Add(await ReferenceAsync(aFollowed[vIndex], vRoles[vIndex], aStop).ConfigureAwait(false));
        }

        // The words name the pictures by number, so one that cannot go along is not named either.
        var vWords = vRoles.Count == aFollowed.Count ? aWords
            : Numbered().Replace(aWords, aMatch => int.Parse(aMatch.Groups[1].Value, CultureInfo.InvariantCulture) <= vRoles.Count ? aMatch.Value : string.Empty);
        var vMade = await MakeAsync(vVersion, vTask, vWords, vReferences, new StudioGenerationSettings { Width = aWidth, Height = aHeight, Change = aFollowed.Count == 0 ? null : 0.9 },
            aSeed, "image", aLabel, aStop).ConfigureAwait(false);
        var vShown = aFollowed.Take(vRoles.Count).FirstOrDefault(aOne => aOne.RealName is not null) ?? aFollowed.Take(vRoles.Count).FirstOrDefault(aOne => aOne.CharacterId is not null);
        return new(vMade.StoragePath, vShown?.CharacterId, vShown?.RealName, vMade.AssetId, [.. aFollowed.Take(vRoles.Count).SelectMany(aOne => aOne.People ?? []).Distinct()]);
    }

    /// <summary>Makes one shot and writes it where it was asked.</summary>
    /// <param name="aShot">The shot.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>One plain line when the best silent clip still slides or jumps, else empty.</returns>
    /// <exception cref="ClipException">The engine's own reason.</exception>
    internal async Task<string> ShotAsync(LocalShot aShot, CancellationToken aStop)
    {
        var vTalks = aShot.Sound is not null;
        var vVersion = vTalks ? Models.Talk! : Models.Move!;
        var vTask = vTalks ? LocalFilmStudio.TalkingTask(vVersion)! : vVersion.Of(GenerationTaskType.ImageToVideo)!;
        var vStart = LocalCapability.Starts.Cast<StudioReferenceRole?>().FirstOrDefault(aRole => vTask.Most(aRole!.Value) > 0) ?? StudioReferenceRole.Reference;
        var vReferences = new List<StudioAssetReference> { await ReferenceAsync(aShot.First, vStart, aStop).ConfigureAwait(false) };
        // An engine that only follows pictures does not begin on the first one by itself, and it does not know who is on the others: the words say both.
        var vIsStart = vStart == StudioReferenceRole.Reference;
        var vSays = vTalks && vIsStart ? "Picture 1 is how the shot looks at its very start. " : string.Empty;
        foreach (var vPerson in vTalks ? aShot.People.Take(vTask.Most(StudioReferenceRole.Reference) - (vIsStart ? 1 : 0)) : [])
        {
            vReferences.Add(await ReferenceAsync(vPerson, StudioReferenceRole.Reference, aStop).ConfigureAwait(false));
            vSays += vIsStart && aShot.Names?.ElementAtOrDefault(vReferences.Count - 2) is { } vName ? $"Picture {vReferences.Count} is {vName}. " : string.Empty;
        }

        if (vTalks && vTask.Most(StudioReferenceRole.Soundtrack) > 0)
        {
            // All lines are one sound here, so the person of the reference is the speaker only when there is one.
            var vOne = aShot.Speakers.Count == 1 ? aShot.Speakers[0] : null;
            vReferences.Add(await ReferenceAsync(new(aShot.Sound!, vOne?.CharacterId, vOne?.RealName), StudioReferenceRole.Soundtrack, aStop).ConfigureAwait(false));
        }
        else if (vTalks)
        {
            foreach (var vSpeaker in aShot.Speakers)
            {
                vReferences.Add(await ReferenceAsync(vSpeaker, StudioReferenceRole.VoiceSample, aStop).ConfigureAwait(false));
            }
        }

        if (!vTalks)
        {
            return await MoveAsync(aShot, vVersion, vTask, vStart, aStop).ConfigureAwait(false);
        }

        if (vTask.MostSeconds() is { } vMost && vMost < aShot.Seconds - 0.05)
        {
            throw new ClipException(string.Create(CultureInfo.InvariantCulture, $"its words take {aShot.Seconds:0.#} seconds and {vVersion.ModelName} makes at most {vMost:0.#}"), true);
        }

        var vMade = await MakeAsync(vVersion, vTask, vSays + aShot.Prompt, vReferences, new StudioGenerationSettings { Width = aShot.Width, Height = aShot.Height, Seconds = aShot.Seconds, WithSound = true },
            aShot.Seed, "video", aShot.Label, aStop).ConfigureAwait(false);
        await SayWhoAsync(vMade.AssetId, aShot.First.People, aStop).ConfigureAwait(false);
        File.Copy(vMade.StoragePath, aShot.Output, true);
        return string.Empty;
    }

    /// <summary>
    /// A silent shot, as long as the story says. A movement longer than one clip is made in parts: each starts from the very last picture of the one
    /// before and has the next piece of the action as its words (<see cref="SilentParts"/>), and they are joined. Every part is looked over like the silent shots of ComfyUI (<see cref="ClipWatch"/>): one that slides away or jumps
    /// is made again up to twice, and the best is kept. A shot that still came out too short is an error, never a quiet change.
    /// </summary>
    private async Task<string> MoveAsync(LocalShot aShot, StudioModelVersion aVersion, StudioModelTask aTask, StudioReferenceRole aStart, CancellationToken aStop)
    {
        var vWords = aShot.Movement ?? [aShot.Prompt];
        var vParts = vWords.Count;
        var vClips = new List<string>();
        var (vFrom, vDone, vUnsteady) = (aShot.First, 0.0, false);
        for (var vPart = 0; vPart < vParts; vPart++)
        {
            var vReference = await ReferenceAsync(vFrom, aStart, aStop).ConfigureAwait(false);
            // An engine rounds a length to whole pictures, so each part takes its share of what is really still missing.
            var vSeconds = (aShot.Seconds - vDone) / (vParts - vPart);
            var vOf = vParts == 1 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $", part {vPart + 1} of {vParts}");
            (string Path, double Score, byte[] Last)? vBest = null;
            for (var vAgain = 0; vAgain <= FilmClips.Again && vBest is not { Score: <= ClipWatch.Limit }; vAgain++)
            {
                if (Told is not null && vOf.Length + vAgain > 0)
                {
                    await Told(vAgain == 0 ? vOf[2..] : $"the picture slid or jumped, so it is made again ({vAgain} of {FilmClips.Again}){vOf}").ConfigureAwait(false);
                }

                var vMade = await MakeAsync(aVersion, aTask, vWords[vPart], [vReference], new StudioGenerationSettings { Width = aShot.Width, Height = aShot.Height, Seconds = vSeconds, WithSound = false },
                    aShot.Seed + (vPart * 10) + (vAgain * 1000), "video", aShot.Label + vOf, aStop).ConfigureAwait(false);
                await SayWhoAsync(vMade.AssetId, aShot.First.People, aStop).ConfigureAwait(false);
                var vSeen = await objMedia.FramesAsync(vMade.StoragePath, ClipWatch.Width, ClipWatch.Height, aStop).ConfigureAwait(false)
                    ?? throw new ClipException("the engine gave a clip that cannot be opened");
                var vScore = ClipWatch.Score(vSeen.Small, [vSeen.Small.Count - 1]);
                vBest = vBest is { } vKept && vKept.Score <= vScore ? vKept : (vMade.StoragePath, vScore, vSeen.Last);
            }

            vUnsteady |= vBest!.Value.Score > ClipWatch.Limit;
            vClips.Add(vBest.Value.Path);
            vDone += (await objMedia.MeasureAsync(vBest.Value.Path, aStop).ConfigureAwait(false)).Seconds;
            vFrom = vPart == vParts - 1 ? vFrom : new(await KeepAsync(vBest.Value.Last, ".png", aStop).ConfigureAwait(false), aShot.First.CharacterId, aShot.First.RealName, People: aShot.First.People);
        }

        if (vDone < aShot.Seconds - cRounding)
        {
            throw new ClipException(string.Create(CultureInfo.InvariantCulture, $"{aVersion.ModelName} made {vDone:0.#} seconds and the story gives it {aShot.Seconds:0.#}"), true);
        }

        if (vClips.Count == 1)
        {
            File.Copy(vClips[0], aShot.Output, true);
        }
        else if (await objJoiner.JoinAsync(vClips, aShot.Output, aStop).ConfigureAwait(false) is { Ok: false } vNot)
        {
            throw new ClipException($"its {vParts} parts could not be joined: {(vNot.Problem ?? "no reason was given").TrimEnd('.')}");
        }

        return vUnsteady ? $"the picture slid or jumped on all {FilmClips.Again + 1} tries; the best one is kept" : string.Empty;
    }

    /// <summary>Speaks one line with the person's own kept voice, or with the made-up voice given to an invented person.</summary>
    /// <param name="aWords">The line.</param>
    /// <param name="aLanguage">The language code.</param>
    /// <param name="aPerson">Who says it.</param>
    /// <param name="aTry">Which reading, from 0.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>A WAV.</returns>
    internal async Task<byte[]> SayAsync(string aWords, string aLanguage, CartoonPerson aPerson, int aTry, CancellationToken aStop)
    {
        var vKept = aPerson.Voice is { Length: > 0 } && aPerson.CharacterId is not null;
        var vSound = new MemoryStream();
        var vRate = 0;
        var vAsked = new StudioSpeakRequest
        {
            SessionId = Guid.NewGuid(), Text = aWords, Language = aLanguage, Speed = cSpeeds[aTry % cSpeeds.Length],
            CharacterId = vKept ? aPerson.CharacterId : null, VoiceId = vKept ? $"character:{aPerson.CharacterId:D}" : objVoices.GetValueOrDefault(aPerson.Name, string.Empty),
        };
        try
        {
            await foreach (var vEvent in objVoice!.SpeakAsync(vAsked, objUser, aStop).ConfigureAwait(false))
            {
                switch (vEvent.Kind)
                {
                    case StudioSpeakEventKind.Audio when vEvent.Audio is { } vPiece:
                        vRate = vEvent.SampleRate ?? vRate;
                        vSound.Write(vPiece);
                        break;
                    case StudioSpeakEventKind.Failed:
                        throw Refused(vEvent.Error, "the voice gave no reason");
                    case StudioSpeakEventKind.Interrupted:
                        throw new ClipException("the voice was interrupted");
                }
            }
        }
        catch (StudioContractException vException)
        {
            throw Refused(vException.Error, vException.Message);
        }

        if (vSound.Length < 2 || vRate <= 0)
        {
            throw new ClipException("the voice gave no sound");
        }

        var vBytes = vSound.ToArray();
        var vSamples = new float[vBytes.Length / 2];
        for (var vIndex = 0; vIndex < vSamples.Length; vIndex++)
        {
            vSamples[vIndex] = BinaryPrimitives.ReadInt16LittleEndian(vBytes.AsSpan(vIndex * 2)) / 32768f;
        }

        return CartoonSound.Write(vSamples, 1, vRate);
    }

    /// <summary>
    /// What is heard in a WAV or a clip. The listener gives words without their times, so the times here are only spread over the length: nobody may
    /// cut a sound by them.
    /// </summary>
    internal async Task<CartoonHeard> HearAsync(byte[] aSound, string aLanguage, CancellationToken aStop)
    {
        var vSamples = await SamplesAsync(aSound, aStop).ConfigureAwait(false);
        if (vSamples.Length == 0)
        {
            return new CartoonHeard([], []);
        }

        var vPieces = new List<string>();
        var vWhole = string.Empty;
        try
        {
            await foreach (var vEvent in objVoice!.ListenAsync(new StudioListenRequest { SessionId = Guid.NewGuid(), Language = aLanguage, SampleRate = cHearRate }, Pieces(vSamples, aStop), objUser, aStop).ConfigureAwait(false))
            {
                switch (vEvent.Kind)
                {
                    case StudioListenEventKind.Final when vEvent.Text is { Length: > 0 } vText:
                        vPieces.Add(vText);
                        break;
                    case StudioListenEventKind.Completed:
                        vWhole = vEvent.Text ?? string.Join(' ', vPieces);
                        break;
                    case StudioListenEventKind.Failed:
                        throw Refused(vEvent.Error, "the listener gave no reason");
                    case StudioListenEventKind.Interrupted:
                        throw new ClipException("the check of the words was interrupted");
                }
            }
        }
        catch (StudioContractException vException)
        {
            throw Refused(vException.Error, vException.Message);
        }

        var vSeconds = vSamples.Length / (double)cHearRate;
        return new CartoonHeard(Spread(vWhole.Length > 0 ? vWhole : string.Join(' ', vPieces), vSeconds), Spread(string.Join(' ', vPieces), vSeconds));
    }

    /// <summary>The film's tune, or why there is none.</summary>
    internal async Task<(byte[]? Tune, string? Problem)> TuneAsync(double aSeconds, long aSeed, CancellationToken aStop)
    {
        if (Models.Tune is not { } vVersion)
        {
            return (null, "no music version is on this Mac");
        }

        var vTask = vVersion.Of(GenerationTaskType.TextToMusic)!;
        try
        {
            var vMade = await MakeAsync(vVersion, vTask, "Soft instrumental film music, gentle and warm, no voice.", [], new StudioGenerationSettings { Seconds = Math.Min(aSeconds, vTask.MostSeconds() ?? aSeconds) },
                aSeed, "audio", $"{objTitle}: the tune", aStop).ConfigureAwait(false);
            return (await File.ReadAllBytesAsync(vMade.StoragePath, aStop).ConfigureAwait(false), null);
        }
        catch (ClipException vException)
        {
            return (null, vException.Message);
        }
    }

    /// <summary>One job from its start to its checked file.</summary>
    private async Task<GeneratedAsset> MakeAsync(StudioModelVersion aVersion, StudioModelTask aTask, string aPrompt, List<StudioAssetReference> aReferences, StudioGenerationSettings aSettings,
        long aSeed, string aKind, string aLabel, CancellationToken aStop)
    {
        if (Refuses is not null && await Refuses(aStop).ConfigureAwait(false) is { } vNo)
        {
            throw new ClipException(vNo, true);
        }

        var vRequest = new StudioGenerationRequest
        {
            Task = aTask.Task, ModelVersionId = aVersion.VersionId, Prompt = aTask.TakesPrompt ? aPrompt : string.Empty, References = aReferences,
            Seed = aTask.TakesSeed ? aSeed : null, Settings = Fit(aTask, aSettings), Label = aLabel,
        };
        StudioGenerationJob vJob;
        try
        {
            vJob = await objGeneration.StartAsync(vRequest, objUser, aStop).ConfigureAwait(false);
            try
            {
                var vShown = string.Empty;
                await foreach (var vEvent in objGeneration.WatchAsync(vJob.JobId, objUser, 0, aStop).ConfigureAwait(false))
                {
                    vJob = vEvent.Job;
                    if (Told is not null && !vJob.IsOver && vJob.Line.Length > 0 && vJob.Line != vShown)
                    {
                        vShown = vJob.Line;
                        await Told(vShown).ConfigureAwait(false);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Watching less does not end a job, and a closed film must not leave the Mac working.
                await objGeneration.CancelAsync(vJob.JobId, objUser, CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }
        catch (StudioContractException vException)
        {
            throw Refused(vException.Error, vException.Message);
        }

        if (vJob.State != JobState.Succeeded || vJob.Results.FirstOrDefault() is not { } vResult)
        {
            throw Refused(vJob.Error, vJob.State == JobState.Cancelled ? "it was cancelled in the queue" : "the engine gave no file and no reason");
        }

        var vAsset = await objAssets.GetAsync(vResult.AssetId, objUser, aStop).ConfigureAwait(false);
        if (vAsset is null || !File.Exists(vAsset.StoragePath))
        {
            throw new ClipException($"{aVersion.ModelName} said it was ready, and its file is not in the library");
        }

        var vHash = await HashAsync(vAsset.StoragePath, aStop).ConfigureAwait(false);
        if (vResult.Sha256 is { Length: > 0 } vSaid && !vSaid.Equals(vHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new ClipException($"the file {aVersion.ModelName} made was changed on its way to the library");
        }

        // Everyone on the picture was asked for when the queue let the job in. What was made while somebody took their agreement back later is not used.
        if (Refuses is not null && await Refuses(aStop).ConfigureAwait(false) is { } vNoLonger)
        {
            throw new ClipException(vNoLonger, true);
        }

        objMade[vHash] = vAsset.AssetId;
        objLogger.LogInformation("Film {Run}: {Kind} made by {Version}", objRun, aKind, aVersion.VersionId);
        return vAsset;
    }

    private static ClipException Refused(StudioError? aError, string aElse)
    {
        var vText = (aError?.Message ?? aElse).Trim().TrimEnd('.');
        return new ClipException(vText.Length == 0 ? aElse : vText, aError is { CanRetry: false, Code: not (StudioErrorCode.Unknown or StudioErrorCode.EngineFailed) });
    }

    /// <summary>Only what the version takes, inside its limits: a setting it does not name is left to its own default.</summary>
    private static StudioGenerationSettings Fit(StudioModelTask aTask, StudioGenerationSettings aAsked)
    {
        double? Limit(string aKey, double? aValue)
        {
            if (aValue is not { } vValue || aTask.Setting(aKey) is not { } vSetting)
            {
                return null;
            }

            var vListed = (vSetting.Values ?? []).Select(aText => double.TryParse(aText, NumberStyles.Float, CultureInfo.InvariantCulture, out var vNumber) ? vNumber : (double?)null).OfType<double>().ToList();
            return vListed.Count > 0 ? vListed.MinBy(aNumber => Math.Abs(aNumber - vValue)) : Math.Clamp(vValue, vSetting.Min ?? double.MinValue, Math.Max(vSetting.Min ?? double.MinValue, vSetting.Max ?? double.MaxValue));
        }

        return new StudioGenerationSettings
        {
            Width = (int?)Limit(nameof(aAsked.Width), aAsked.Width), Height = (int?)Limit(nameof(aAsked.Height), aAsked.Height),
            Seconds = Limit(nameof(aAsked.Seconds), aAsked.Seconds), Change = Limit(nameof(aAsked.Change), aAsked.Change),
            WithSound = aTask.Setting(nameof(aAsked.WithSound)) is null ? null : aAsked.WithSound,
        };
    }

    /// <summary>The roles of the pictures that can go along, in their order: the ones the task must have first, then as many as it takes.</summary>
    private static List<StudioReferenceRole> Roles(StudioModelTask aTask, int aCount, StudioReferenceRole aFirst, StudioReferenceRole aRest)
    {
        var vRoles = new List<StudioReferenceRole>();
        var vMostRest = aTask.Most(aRest);
        var vFirst = aTask.Inputs.Any(aInput => aInput.Role == aFirst && aInput.Minimum > 0) || vMostRest == 0 ? Math.Min(aCount, Math.Min(1, aTask.Most(aFirst))) : 0;
        vRoles.AddRange(Enumerable.Repeat(aFirst, vFirst));
        vRoles.AddRange(Enumerable.Repeat(aRest, Math.Clamp(aCount - vFirst, 0, vMostRest)));
        return vRoles;
    }

    private async Task<StudioAssetReference> ReferenceAsync(LocalPicture aFile, StudioReferenceRole aRole, CancellationToken aStop)
    {
        var vHash = await HashAsync(aFile.Path, aStop).ConfigureAwait(false);
        var vAsset = aFile.AssetId ?? await AssetAsync(aFile.Path, vHash, aStop).ConfigureAwait(false);
        await SayWhoAsync(vAsset, aFile.People, aStop).ConfigureAwait(false);
        return new StudioAssetReference { AssetId = vAsset, Role = aRole, Sha256 = vHash, CharacterId = aFile.CharacterId, PersonName = aFile.RealName };
    }

    /// <summary>Writes into the library record of a picture or clip whom it shows, so the safety check asks for each of them, also after a wait and on later use.</summary>
    private async Task SayWhoAsync(Guid aAssetId, IReadOnlyList<Characters.DepictedPerson>? aPeople, CancellationToken aStop)
    {
        if (aPeople is { Count: > 0 } && await objAssets.GetAsync(aAssetId, objUser, aStop).ConfigureAwait(false) is { } vAsset
            && Characters.DepictedPeople.With(vAsset.ProvenanceJson, aPeople) is { } vRecord)
        {
            await objAssets.UpdateProvenanceAsync(aAssetId, objUser, vRecord, aStop).ConfigureAwait(false);
        }
    }

    /// <summary>The library asset of a file of this film; the same bytes are one asset, also after the app was closed.</summary>
    private async Task<Guid> AssetAsync(string aPath, string aHash, CancellationToken aStop)
    {
        if (objMade.TryGetValue(aHash, out var vMade))
        {
            return vMade;
        }

        var vId = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"{objRun:N}|{aHash}")).AsSpan(0, 16));
        if (await objAssets.GetAsync(vId, objUser, aStop).ConfigureAwait(false) is not { } vKept || !File.Exists(vKept.StoragePath))
        {
            var vSound = Path.GetExtension(aPath).Equals(".wav", StringComparison.OrdinalIgnoreCase);
            var vPath = await objStorage.SaveAsync(CartoonMaker.Relative(objUser, objRun, $"part-{aHash[..16]}{Path.GetExtension(aPath)}"), await File.ReadAllBytesAsync(aPath, aStop).ConfigureAwait(false), aStop).ConfigureAwait(false);
            await objAssets.InsertAsync(new GeneratedAsset
            {
                AssetId = vId, JobId = Guid.Empty, UserId = objUser, Kind = vSound ? "audio" : "image", StoragePath = vPath, ModelId = "trstudio-film-part",
                ParamsJson = JsonSerializer.Serialize(new { cartoonReelId = objRun, part = vSound ? "sound" : "sheet" }),
                ProvenanceJson = JsonSerializer.Serialize(new { Generator = "TrStudio Films", Source = "A part of this film", CreatedUtc = DateTime.UtcNow }), CreatedUtc = DateTime.UtcNow,
            }, aStop).ConfigureAwait(false);
        }

        return objMade[aHash] = vId;
    }

    private async Task<string> KeepAsync(byte[] aBytes, string aEnding, CancellationToken aStop)
    {
        var vHash = Convert.ToHexString(SHA256.HashData(aBytes)).ToLowerInvariant();
        return objMade.TryGetValue(vHash, out var vId) && await objAssets.GetAsync(vId, objUser, aStop).ConfigureAwait(false) is { } vAsset && File.Exists(vAsset.StoragePath)
            ? vAsset.StoragePath
            : await objStorage.SaveAsync(CartoonMaker.Relative(objUser, objRun, $"part-{vHash[..16]}{aEnding}"), aBytes, aStop).ConfigureAwait(false);
    }

    /// <summary>A person's saved picture as a reference.</summary>
    internal static LocalPicture Of(CartoonPerson aPerson) => new(aPerson.PicturePath!, aPerson.CharacterId, RealName(aPerson), aPerson.PictureAssetId, aPerson.PictureAssetId is null ? On(aPerson) : null);

    // The picture on a person's own card is left as it is; what is drawn from it says whom it shows and from which photos.
    private static IReadOnlyList<Characters.DepictedPerson>? On(CartoonPerson? aPerson) => aPerson?.AllShown is { Count: > 0 } vShown ? vShown : null;

    private static string? RealName(CartoonPerson? aPerson) => aPerson is { IsRealPerson: true } ? aPerson.Name : null;

    private void GiveVoices(IPresetVoiceCatalog? aPresets, string aLanguage)
    {
        var vAll = aPresets?.GetAll() ?? [];
        var vOwn = vAll.Where(aVoice => aVoice.Language.Equals(aLanguage, StringComparison.OrdinalIgnoreCase) || (aLanguage == "hi" && aVoice.Language.Equals("hinglish", StringComparison.OrdinalIgnoreCase))).ToList();
        foreach (var vPerson in objCast.Values)
        {
            var vSex = Sex(vPerson.Look);
            var vFitting = vOwn.Where(aVoice => vSex is null || aVoice.Gender.Equals(vSex, StringComparison.OrdinalIgnoreCase)).ToList();
            var vChoice = (vFitting.Count > 0 ? vFitting : vOwn).OrderBy(aVoice => objVoices.Values.Count(aTaken => aTaken == aVoice.VoiceId)).FirstOrDefault();
            if (vChoice is not null)
            {
                objVoices[vPerson.Name] = vChoice.VoiceId;
            }
        }
    }

    private static string? Sex(string aLook) => Woman().IsMatch(aLook) ? "female" : Man().IsMatch(aLook) ? "male" : null;

    private async Task<float[]> SamplesAsync(byte[] aSound, CancellationToken aStop)
    {
        if (aSound.AsSpan().StartsWith("RIFF"u8))
        {
            var (vMono, vRate) = CartoonSound.ReadMono(aSound);
            return CartoonSound.Resample(vMono, vRate, cHearRate);
        }

        var vPath = Path.Combine(Path.GetTempPath(), $"trstudio-hear-{Guid.NewGuid():N}.mp4");
        try
        {
            await File.WriteAllBytesAsync(vPath, aSound, aStop).ConfigureAwait(false);
            if (await objMedia.ReadSoundAsync(vPath, aStop).ConfigureAwait(false) is not { Samples.Length: > 0 } vTrack)
            {
                return [];
            }

            var vMono = new float[vTrack.Samples.Length / 2];
            for (var vIndex = 0; vIndex < vMono.Length; vIndex++)
            {
                vMono[vIndex] = (vTrack.Samples[vIndex * 2] + vTrack.Samples[(vIndex * 2) + 1]) / 2;
            }

            return CartoonSound.Resample(vMono, CartoonTrack.Rate, cHearRate);
        }
        finally
        {
            File.Delete(vPath);
        }
    }

    private static async IAsyncEnumerable<ReadOnlyMemory<byte>> Pieces(float[] aSamples, [EnumeratorCancellation] CancellationToken aStop)
    {
        for (var vStart = 0; vStart < aSamples.Length; vStart += cHearRate / 2)
        {
            aStop.ThrowIfCancellationRequested();
            var vPart = aSamples.AsSpan(vStart, Math.Min(cHearRate / 2, aSamples.Length - vStart));
            var vBytes = new byte[vPart.Length * 2];
            for (var vIndex = 0; vIndex < vPart.Length; vIndex++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(vBytes.AsSpan(vIndex * 2), (short)Math.Round(Math.Clamp(vPart[vIndex], -1f, 1f) * 32767));
            }

            yield return vBytes;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    private static List<HeardWord> Spread(string aText, double aSeconds)
    {
        var vWords = aText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return vWords.Select((aWord, aIndex) => new HeardWord(aWord, aSeconds * aIndex / vWords.Length, aSeconds * (aIndex + 1) / vWords.Length)).ToList();
    }

    private static async Task<string> HashAsync(string aPath, CancellationToken aStop)
    {
        await using var vFile = File.OpenRead(aPath);
        return Convert.ToHexString(await SHA256.HashDataAsync(vFile, aStop).ConfigureAwait(false)).ToLowerInvariant();
    }

    [GeneratedRegex(@"Image (\d+) is [^.]*\.\s?")]
    private static partial Regex Numbered();

    [GeneratedRegex(@"\b(?:woman|girl|female|lady|mother|grandmother|sister|wife|daughter|aunt|she|her)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Woman();

    [GeneratedRegex(@"\b(?:man|boy|male|gentleman|father|grandfather|brother|husband|son|uncle|he|his)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Man();
}
