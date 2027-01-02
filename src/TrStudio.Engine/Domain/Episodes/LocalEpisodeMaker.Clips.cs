using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Video;
using TrStudio.Engine.Infrastructure.Data;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;

using TrStudio.Engine.Domain.Cartoons;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// Talking shots made in ComfyUI by <see cref="FilmClips"/> (owner brief of 4 Dec 2026, BRD-287 to BRD-290): each shot is one clip
/// with every character of the shot as a picture (Picture 1, Picture 2, ...), for each speaker that shot's own line spoken by the Local voice in that
/// character's voice as a sound of their own (Audio 1, Audio 2, ...; a listener has a picture and no sound) and the shot's prompt, one at a time. A line too long for one shot is voiced in pieces at its sentence breaks, and each piece is a shot of its own. The clip keeps
/// its own sound (it carries the voice line's words, ADR-041), so no separate voice track is laid under it.
/// </summary>
public sealed partial class LocalEpisodeMaker
{
    /// <summary>The key of one piece of a shot's spoken line when the line is split (BRD-289).</summary>
    /// <param name="aShot">The shot number.</param>
    /// <param name="aPiece">The piece, from 1.</param>
    /// <returns>The key.</returns>
    public static string VoicePieceStep(int aShot, int aPiece) => string.Create(CultureInfo.InvariantCulture, $"voice:{aShot}:{aPiece}");

    /// <summary>Whether the run makes its talking shots as film shots.</summary>
    /// <param name="aRun">The run.</param>
    /// <returns>True for film shots.</returns>
    public static bool IsFilm(EpisodeRun aRun) => string.Equals(aRun.Talking, ClipPlan.TalkingChoice, StringComparison.OrdinalIgnoreCase) || OnTechieRag(aRun) || OnThisMac(aRun);

    /// <summary>Whether the run's talking shots are made by TechieRag on this Mac (BRD-369); its silent shots stay on ComfyUI.</summary>
    /// <param name="aRun">The run.</param>
    /// <returns>True for TechieRag.</returns>
    public static bool OnTechieRag(EpisodeRun aRun) => string.Equals(aRun.Talking, ClipPlan.TechieRagChoice, StringComparison.OrdinalIgnoreCase);

    /// <summary>The size a shot is made at: the one shot picked for 768 x 1344, else the run's size.</summary>
    /// <param name="aRun">The run.</param>
    /// <param name="aShotNumber">The shot.</param>
    /// <returns>The size.</returns>
    public static ClipSize ShotSize(EpisodeRun aRun, int aShotNumber)
        => aRun.BigShot == aShotNumber ? ClipPlan.LargestSize : ClipPlan.Size(aRun.TalkingSize);

    /// <summary>One film shot: its voice pieces, then one clip per piece, each kept as a step so a stop loses nothing.</summary>
    private async Task MakeFilmShotAsync(Context aContext, EpisodeTake aTake, EpisodeShotInfo aShot, int aShotCount)
    {
        var vRun = aContext.Run;
        var vFilmShot = objServices.GetRequiredService<FilmClips>();
        aTake.State = EpisodeStates.Running;
        aTake.StartedUtc ??= DateTime.UtcNow;
        aTake.Note = null;
        await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);

        // The pieces of the shot's lines: for each speaker, that shot's own line spoken by the Local voice in that speaker's voice (one clip each);
        // a single speaker's line too long for one shot is voiced in pieces at its sentence breaks, each piece a shot of its own.
        var vPieces = await VoicePiecesAsync(aContext, aTake, aShot).ConfigureAwait(false);
        if (vPieces.Count == 1 && vPieces[0].Clips.Where(aClip => aClip.Seconds is not null).Sum(aClip => aClip.Seconds!.Value) > ClipPlan.MaxSpeechSeconds)
        {
            await LeaveOutAsync(aContext, aTake, string.Create(CultureInfo.InvariantCulture, $"the lines of shot {aShot.ShotNumber} together are {vPieces[0].Clips.Sum(aClip => aClip.Seconds ?? 0):0.#} seconds of speech; one shot is at most {ClipPlan.MaxShotSeconds:0} seconds in one shot, so split the shot in the script")).ConfigureAwait(false);
            return;
        }

        var vSize = ShotSize(vRun, aShot.ShotNumber);
        // Every character the shot names goes in as its own picture, the speakers first in the order they speak (BRD-295, BRD-303): Picture 1, Picture 2, ...
        var vPictured = new List<string>();
        var vPicturePaths = new List<string>();
        var vFilm = aContext.FilmShots.GetValueOrDefault(aShot.ShotNumber);
        if (vFilm is not null)
        {
            vPictured.AddRange(ShotDirection.PictureOrder(aShot));
            vPicturePaths.AddRange(vFilm.Pictures);
        }
        else foreach (var vName in ShotDirection.PictureOrder(aShot))
        {
            if (aContext.Pictures.TryGetValue(vName, out var vFace)
                && await objAssets.GetAsync(vFace, vRun.UserId, aContext.Stop).ConfigureAwait(false) is { } vFaceAsset && File.Exists(vFaceAsset.StoragePath))
            {
                vPictured.Add(vName);
                vPicturePaths.Add(vFaceAsset.StoragePath);
            }
        }

        var vLooks = aShot.Characters
            .Select(aName => (Name: aName, Look: aContext.Looks.TryGetValue(aName, out var vLook) ? vLook : string.Empty))
            .Where(aPair => aPair.Look.Length > 0)
            .ToList();
        // The shot's words carry the script's short look after each name ("Ravi, a 60-year-old Indian man with ..."); the full look
        // (BRD-292) is written once beside it, so the short one is taken out and the two never disagree.
        var vSeen = aShot.Seen;
        foreach (var vInfo in aContext.Script.Characters.Where(aCharacter => aCharacter.Look.Length > 0 && aContext.Looks.ContainsKey(aCharacter.Name)))
        {
            vSeen = vSeen.Replace(vInfo.Look.Trim().TrimEnd('.'), vInfo.Name, StringComparison.Ordinal);
        }

        // The planner's direction: the speakers close with faces large, one hard action, the things the lines speak of (BRD-293 to BRD-296).
        var vDirected = ShotDirection.Direct(new EpisodeShotInfo
        {
            ShotNumber = aShot.ShotNumber,
            Seen = vSeen,
            Characters = aShot.Characters,
            Spoken = aShot.Spoken,
            SpokenBy = aShot.SpokenBy,
            SpokenLines = aShot.SpokenLines,
            OpensPlace = aShot.OpensPlace,
            OnScreenText = aShot.OnScreenText,
            Seconds = aShot.Seconds
        });

        // REQ-UI-187: the place, where the things and hands are and what each person does before speaking go into the request as the script says them.
        var vDescription = (vDirected.Description + " " + EpisodeLanguages.StagingText(aShot)).Trim();
        if (vFilm is not null)
            vDescription = FilmLook.Visual(vSeen + " " + EpisodeLanguages.StagingText(aShot), aContext.Script.Cartoon == true);
        // REQ-UI-181: what the creator said is wrong leads the pictures, not only the movement.
        var vWrongNote = aShot.Seen.Split(EpisodeService.CorrectionMark, 2, StringSplitOptions.None) is [_, var vNote] ? " Most important, get this right: " + vNote.Trim() : string.Empty;
        var vSeed = LocalEpisodePlan.StableSeed($"shot-{aShot.ShotNumber}");
        Guid? vFirstClip = null;
        double vTotalSeconds = 0;
        for (var vIndex = 1; vIndex <= vPieces.Count; vIndex++)
        {
            aContext.Stop.ThrowIfCancellationRequested();
            var vPiece = vPieces[vIndex - 1];
            var vSpeech = vPiece.Clips.Any(aClip => aClip.Seconds is not null) ? vPiece.Clips.Sum(aClip => aClip.Seconds ?? 0) : (double?)null;
            var vFrames = ClipPlan.ShotFrames((double)aShot.Seconds / vPieces.Count, vSpeech);
            var vKey = LocalEpisodePlan.ClipStep(aShot.ShotNumber, vIndex);
            var vVoices = vPiece.Clips.Select(aClip => new ClipPlan.ShotVoice(aClip.Name, aClip.Words, aClip.OnScreen, aClip.AudioPath is not null)).ToList();
            var vPrompt = ClipPlan.ShotPrompt(vDescription, vLooks, vPictured, vVoices, vPiece.Lines, aContext.Script.Language, vRun.StyleText, vDirected.Camera, vDirected.Wide, vFilm?.Direction);
            var vAudio = vPiece.Clips.Where(aClip => aClip.AudioPath is not null).Select(aClip => aClip.AudioPath!).ToList();
            var vLabel = vPieces.Count == 1 ? $"Shot {aShot.ShotNumber} clip (ComfyUI, {vSize.Label})" : $"Shot {aShot.ShotNumber} clip, part {vIndex} of {vPieces.Count} (ComfyUI, {vSize.Label})";
            var vWords = string.Join(" ", vPiece.Lines.Select(aLine => aLine.Words));

            // REQ-UI-186: the clip is played to the speech check; wrong words make it once more with another seed, wrong again leaves the shot out.
            Guid? vClip = null;
            SpeechCheckNote? vVerdict = null;
            for (var vRound = 0; vRound < ClipTries; vRound++)
            {
                var vRequest = new ClipRequest(vPrompt, vPicturePaths, vAudio, vSize.Width, vSize.Height, vFrames, vSeed + vIndex - 1 + (vRound * ClipSeedStep), string.Empty)
                {
                    // Each line in its speaker's own picture; a voice from outside the picture is laid under it.
                    Turns = vPiece.Clips.Where(aClip => aClip.AudioPath is not null).Select(aClip => new ClipTurn(aClip.Name,
                        aClip.OnScreen && vPictured.FindIndex(aName => aName.Equals(aClip.Name, StringComparison.OrdinalIgnoreCase)) is >= 0 and var vAt
                            ? vPicturePaths.ElementAtOrDefault(vAt) : null, aClip.AudioPath!)).ToList(),
                    People = Math.Max(1, aShot.Characters.Count),
                    Cartoon = aContext.Script.Cartoon == true,
                    Place = vFilm?.Place,
                    Opening = vFilm is null ? string.Empty : vFilm.Moment.Opening + vWrongNote,
                    Alone = vFilm is null ? string.Empty : vFilm.Alone + vWrongNote,
                    Closing = vFilm is { Moment.Closing.Length: > 0 } ? vFilm.Moment.Closing + vWrongNote : string.Empty,
                    Settling = vFilm?.Moment.Settling ?? string.Empty,
                    Motion = vFilm?.Moment.Motion ?? string.Empty
                };
                vClip = await ClipStepAsync(aContext, aTake, vFilmShot, vKey, vLabel, vRequest, aShot.ShotNumber, aShotCount, vSize).ConfigureAwait(false);
                if (vClip is null)
                {
                    await LeaveOutAsync(aContext, aTake, $"The clip could not be made: {aContext.LastFailure}").ConfigureAwait(false);
                    return;
                }

                vVerdict = await CheckClipSoundAsync(aContext, aShot.ShotNumber, vIndex, vWords).ConfigureAwait(false);
                if (vVerdict?.State != SpeechCheckNote.Differs)
                {
                    break;
                }

                if (vRound == 0)
                {
                    // Wrong words: this clip is set aside (its verdict stays on its call record) and the shot is made once more with another seed.
                    var vWrong = DoneCall(aContext.Calls, vKey)!;
                    vWrong.AssetId = null;
                    await objRepository.UpdateCallAsync(vWrong, CancellationToken.None).ConfigureAwait(false);
                }
            }

            if (vVerdict?.State == SpeechCheckNote.Differs)
            {
                await LeaveOutAsync(aContext, aTake, string.Create(CultureInfo.InvariantCulture,
                    $"the clip said \"{vVerdict.Heard}\" ({vVerdict.Percent}% of the script's words) twice, so the shot was left out")).ConfigureAwait(false);
                return;
            }

            vFirstClip ??= vClip;
            vTotalSeconds += ClipPlan.Seconds(vFrames);
        }

        aTake.AssetId = vFirstClip;
        aTake.Seconds = (int)Math.Ceiling(vTotalSeconds);
        aTake.ModelSeconds = aTake.Seconds;
        aTake.State = EpisodeStates.Succeeded;
        aTake.Note = null;
        aTake.FinishedUtc = DateTime.UtcNow;
        await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>How far the seed moves for the clip made once more after wrong words.</summary>
    private const long ClipSeedStep = 1000;

    /// <summary>How many times in all a clip with a line is made before its shot is left out (REQ-UI-186: once, then once more with another seed).</summary>
    public const int ClipTries = 2;

    /// <summary>One voice clip of a shot: whose it is, its words, the file sent as an Audio (padded to 2 seconds) and its seconds.</summary>
    private sealed record VoiceClip(string Name, string Words, bool OnScreen, string? AudioPath, double? Seconds);

    /// <summary>One clip of a shot: the voice clips (one for each speaker, in order) and the lines it carries with who says each.</summary>
    private sealed record VoicePiece(IReadOnlyList<VoiceClip> Clips, IReadOnlyList<(string By, string Words)> Lines);

    /// <summary>The step key of a speaker's line in a shot: the first speaker's is the shot's own voice step, the others add the speaker's place.</summary>
    /// <param name="aShot">The shot number.</param>
    /// <param name="aSpeaker">The speaker's place in the shot, from 1.</param>
    /// <returns>The key.</returns>
    public static string SpeakerVoiceStep(int aShot, int aSpeaker)
        => aSpeaker <= 1 ? LocalEpisodePlan.VoiceStep(aShot) : string.Create(CultureInfo.InvariantCulture, $"voice:{aShot}:s{aSpeaker}");

    /// <summary>
    /// Makes each speaker's voice clip for a film shot (before any clip): that shot's own line spoken by the Local voice in that speaker's
    /// voice. Nothing is made on a run without the Local voice, and a listener has no clip (REQ-FN-155, BRD-303).
    /// </summary>
    private async Task VoiceShotAsync(Context aContext, EpisodeTake aTake, EpisodeShotInfo aShot)
    {
        var vSpeakers = ShotDirection.Speakers(aShot);
        for (var vIndex = 0; vIndex < vSpeakers.Count; vIndex++)
        {
            await VoiceLineAsync(aContext, aTake, aShot, vSpeakers[vIndex].Words, SpeakerVoiceStep(aShot.ShotNumber, vIndex + 1), vSpeakers[vIndex].VoiceKey).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The clips of a shot's lines (BRD-289, BRD-303). Two or more speakers are one call with a clip for each; one speaker's whole line
    /// is used when it fits one shot, else it is split at its sentence breaks and each piece is voiced on its own (kept as voice:n:i).
    /// A voice under 2 seconds is padded with quiet, since a shot takes 2 to 15 seconds.
    /// </summary>
    private async Task<IReadOnlyList<VoicePiece>> VoicePiecesAsync(Context aContext, EpisodeTake aTake, EpisodeShotInfo aShot)
    {
        var vSpeakers = ShotDirection.Speakers(aShot);
        var vLines = aShot.Lines.Select(aLine => (aLine.By, aLine.Words)).ToList();
        if (vSpeakers.Count == 0)
        {
            return new[] { new VoicePiece(Array.Empty<VoiceClip>(), vLines) };
        }

        if (vSpeakers.Count > 1)
        {
            // The lines are played one after the other, each with half of the gap before it and half after it.
            var vVoiced = new List<(ShotSpeaker Speaker, Guid? Audio, double Seconds)>();
            for (var vIndex = 0; vIndex < vSpeakers.Count; vIndex++)
            {
                var vDone = DoneCall(aContext.Calls, SpeakerVoiceStep(aShot.ShotNumber, vIndex + 1));
                vVoiced.Add((vSpeakers[vIndex], vDone?.AssetId, (double)(vDone?.AudioSeconds ?? 0m)));
            }

            var vClips = new List<VoiceClip>();
            foreach (var (vSpeaker, vAudio, vSeconds) in vVoiced)
            {
                string? vPath = null;
                if (vAudio is { } vId)
                {
                    vPath = await PlacedAudioAsync(aContext, vId, SpeakerGapSeconds / 2, vSeconds + SpeakerGapSeconds).ConfigureAwait(false);
                }

                vClips.Add(new VoiceClip(vSpeaker.Name, vSpeaker.Words, vSpeaker.OnScreen, vPath, vPath is null ? null : vSeconds + SpeakerGapSeconds));
            }

            return new[] { new VoicePiece(vClips, vLines) };
        }

        var vOnly = vSpeakers[0];
        var vWhole = DoneCall(aContext.Calls, LocalEpisodePlan.VoiceStep(aShot.ShotNumber));
        if (vWhole is null)
        {
            // No voice (the Local voice was not chosen, or the line failed twice): the shot is made from the prompt alone.
            return new[] { new VoicePiece(new[] { new VoiceClip(vOnly.Name, vOnly.Words, vOnly.OnScreen, null, null) }, vLines) };
        }

        var vWholeSeconds = (double)(vWhole.AudioSeconds ?? 0m);
        if (vWholeSeconds <= ClipPlan.MaxSpeechSeconds)
        {
            var vWholePath = await ReferenceAudioAsync(aContext, vWhole.AssetId!.Value).ConfigureAwait(false);
            return new[] { new VoicePiece(new[] { new VoiceClip(vOnly.Name, vOnly.Words, vOnly.OnScreen, vWholePath, vWholeSeconds) }, vLines) };
        }

        for (var vCount = ClipPlan.PiecesFor(vWholeSeconds); vCount <= ClipPlan.PiecesFor(vWholeSeconds) + 3; vCount++)
        {
            var vTexts = ClipPlan.SplitLine(vOnly.Words, vCount);
            var vPieces = new List<VoicePiece>();
            var vFits = true;
            for (var vIndex = 1; vIndex <= vTexts.Count; vIndex++)
            {
                var vKey = VoicePieceStep(aShot.ShotNumber, vIndex) + "/" + vTexts.Count.ToString(CultureInfo.InvariantCulture);
                await VoiceLineAsync(aContext, aTake, aShot, vTexts[vIndex - 1], vKey, vOnly.VoiceKey).ConfigureAwait(false);
                var vDone = DoneCall(aContext.Calls, vKey);
                if (vDone?.AssetId is not { } vAudio)
                {
                    return vPieces.Count > 0 ? vPieces : new[] { new VoicePiece(new[] { new VoiceClip(vOnly.Name, vOnly.Words, vOnly.OnScreen, null, null) }, vLines) };
                }

                var vSeconds = (double)(vDone.AudioSeconds ?? 0m);
                vFits &= vSeconds <= ClipPlan.MaxSpeechSeconds;
                var vClip = new VoiceClip(vOnly.Name, vTexts[vIndex - 1], vOnly.OnScreen, await ReferenceAudioAsync(aContext, vAudio).ConfigureAwait(false), vSeconds);
                vPieces.Add(new VoicePiece(new[] { vClip }, new[] { (aShot.Lines[0].By, vTexts[vIndex - 1]) }));
            }

            if (vFits || vTexts.Count < vCount)
            {
                return vPieces;
            }
        }

        throw new InvalidOperationException($"shot {aShot.ShotNumber}'s line could not be split into pieces short enough for one shot");
    }

    /// <summary>The quiet left between one speaker's line and the next in a shot with several speakers.</summary>
    public const double SpeakerGapSeconds = 0.3;

    /// <summary>A speaker's voice with quiet before it and after it, so the lines of a shot do not run into each other (a WAV beside the original).</summary>
    private async Task<string?> PlacedAudioAsync(Context aContext, Guid aAudioAssetId, double aLeadSeconds, double aTotalSeconds)
    {
        var vAsset = await objAssets.GetAsync(aAudioAssetId, aContext.Run.UserId, aContext.Stop).ConfigureAwait(false);
        if (vAsset is null || !File.Exists(vAsset.StoragePath))
        {
            return null;
        }

        var vOut = Path.ChangeExtension(vAsset.StoragePath, string.Create(CultureInfo.InvariantCulture, $".turn-{(int)(aLeadSeconds * 1000)}-{(int)(aTotalSeconds * 1000)}.wav"));
        if (!File.Exists(vOut))
        {
            var vBytes = await File.ReadAllBytesAsync(vAsset.StoragePath, aContext.Stop).ConfigureAwait(false);
            var vPlaced = ClipAudio.Place(vBytes, aLeadSeconds, Math.Min(aTotalSeconds, ClipPlan.MaxVoiceSeconds - 0.1));
            if (vPlaced is null)
            {
                return vAsset.StoragePath;
            }

            await File.WriteAllBytesAsync(vOut, vPlaced, aContext.Stop).ConfigureAwait(false);
        }

        return vOut;
    }

    /// <summary>The voice file as a shot takes it: at least 2 seconds (quiet added at the end, in C#), at most 15; a WAV beside the original.</summary>
    private async Task<string?> ReferenceAudioAsync(Context aContext, Guid aAudioAssetId)
    {
        var vAsset = await objAssets.GetAsync(aAudioAssetId, aContext.Run.UserId, aContext.Stop).ConfigureAwait(false);
        if (vAsset is null || !File.Exists(vAsset.StoragePath))
        {
            return null;
        }

        // Padding to 2.1 seconds is done on the WAV bytes in C# (ClipAudio): ffmpeg is not needed on this path, and the sandboxed Mac app cannot run it.
        var vOut = Path.ChangeExtension(vAsset.StoragePath, ".shot.wav");
        if (!File.Exists(vOut))
        {
            var vBytes = await File.ReadAllBytesAsync(vAsset.StoragePath, aContext.Stop).ConfigureAwait(false);
            var vFitted = ClipAudio.Fit(vBytes, ClipPlan.MinVoiceSeconds + 0.1, ClipPlan.MaxVoiceSeconds - 0.1);
            if (vFitted is null)
            {
                return vAsset.StoragePath;
            }

            await File.WriteAllBytesAsync(vOut, vFitted, aContext.Stop).ConfigureAwait(false);
        }

        return vOut;
    }

    /// <summary>
    /// One clip as a kept step: the clip when already made; else it is made (ComfyUI is asked to free its memory first) and
    /// tried once more when it fails. The call keeps its own record (model and size, sent, received, time taken, memory, outcome), and
    /// the measured minutes per second of video are kept for the next estimate (BRD-290).
    /// </summary>
    private async Task<Guid?> ClipStepAsync(Context aContext, EpisodeTake aTake, FilmClips aFilm, string aKey, string aLabel, ClipRequest aRequest, int aShotNumber, int aShotCount, ClipSize aSize)
    {
        var vRun = aContext.Run;
        var vPrior = aContext.Calls.Where(aCall => aCall.StepKey == aKey).OrderBy(aCall => aCall.CallIndex).ToList();
        if (vPrior.LastOrDefault(aCall => aCall.AssetId is not null) is { AssetId: { } vKept }
            && await objAssets.GetAsync(vKept, vRun.UserId, aContext.Stop).ConfigureAwait(false) is { } vKeptAsset && File.Exists(vKeptAsset.StoragePath))
        {
            return vKept;
        }

        var vSettings = objServices.GetService<IAppSettingStore>();
        var vMeasured = vSettings is null ? null : await vSettings.GetAsync(ClipPlan.RateKey(aSize.Key), CancellationToken.None).ConfigureAwait(false);
        var (vRate, _) = ClipPlan.MinutesPerSecond(aSize, decimal.TryParse(vMeasured, NumberStyles.Number, CultureInfo.InvariantCulture, out var vKeptRate) ? vKeptRate : null);
        var vExpected = ClipPlan.Duration(vRate * (decimal)ClipPlan.Seconds(aRequest.Frames));
        var vAttempt = vPrior.Count;
        for (var vTry = 0; vTry < TriesHere; vTry++)
        {
            aContext.Stop.ThrowIfCancellationRequested();
            var vAssetId = Guid.NewGuid();
            // The storage names the place; the empty file is removed so only the new clip can stand there.
            var vPath = await objStorage.SaveAsync(Path.Combine(SafeFolder(vRun.UserId), "episodes", $"{vAssetId:N}.mp4"), Array.Empty<byte>(), aContext.Stop).ConfigureAwait(false);
            File.Delete(vPath);
            var vCall = new EpisodeCall
            {
                EpisodeRunId = vRun.EpisodeRunId,
                UserId = vRun.UserId,
                JobId = Guid.Empty,
                Kind = "video",
                TakeIndex = aTake.TakeIndex,
                Attempt = ++vAttempt,
                Label = aLabel,
                StepKey = aKey,
                ModelId = $"{ClipPlan.ProviderName} {aSize.Key}",
                SentUtc = DateTime.UtcNow,
                Outcome = "working",
                CreatedUtc = DateTime.UtcNow
            };
            await objRepository.AddCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
            aContext.Calls.Add(vCall);
            aTake.Attempts = vAttempt;
            // BRD-369: a talking shot of a TechieRag run is made by TechieRag on this Mac; a silent one stays on ComfyUI (TR-RAG-010).
            var vByRag = OnTechieRag(vRun) && aRequest.ReferenceAudio.Count > 0 && objServices.GetService<ITechieRagMedia>() is not null;
            aTake.Note = vByRag
                ? $"Shot {aShotNumber} of {aShotCount} · This Mac (TechieRag), {aRequest.Frames} frames · started {DateTime.Now:HH:mm}"
                : $"Shot {aShotNumber} of {aShotCount} · ComfyUI, {aSize.Label}, {aRequest.Frames} frames · started {DateTime.Now:HH:mm}, about {vExpected}";
            await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
            try
            {
                var vResult = vByRag
                    ? await TechieRagClipAsync(aContext, aTake, aRequest with { OutputPath = vPath }, aShotNumber).ConfigureAwait(false)
                    : await aFilm.MakeAsync(aRequest with { OutputPath = vPath }, aContext.Stop).ConfigureAwait(false);
                await objAssets.InsertAsync(new GeneratedAsset
                {
                    AssetId = vAssetId,
                    JobId = Guid.Empty,
                    UserId = vRun.UserId,
                    Kind = "video",
                    StoragePath = vResult.OutputPath,
                    Width = aRequest.Width,
                    Height = aRequest.Height,
                    SeedUsed = aRequest.Seed,
                    ParamsJson = JsonSerializer.Serialize(new { prompt = aRequest.Prompt, width = aRequest.Width, height = aRequest.Height, frames = aRequest.Frames, seconds = ClipPlan.Seconds(aRequest.Frames), steps = ClipPlan.Steps, seed = aRequest.Seed, referenceImages = aRequest.ReferenceImages, referenceAudio = aRequest.ReferenceAudio }),
                    ModelId = ClipPlan.ModelId,
                    ProvenanceJson = JsonSerializer.Serialize(new { Generator = "TrStudio Make episode", Source = ClipPlan.ProviderName, Minutes = Math.Round(vResult.Elapsed.TotalMinutes, 1), CreatedUtc = DateTime.UtcNow }),
                    CreatedUtc = DateTime.UtcNow
                }, CancellationToken.None).ConfigureAwait(false);
                vCall.AssetId = vAssetId;
                vCall.ReceivedUtc = DateTime.UtcNow;
                vCall.DurationMs = (long)vResult.Elapsed.TotalMilliseconds;
                vCall.PeakMemoryGb = vResult.PeakMemoryGb;
                vCall.Outcome = "succeeded";
                await objRepository.UpdateCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
                if (vSettings is not null)
                {
                    var vPerSecond = Math.Round((decimal)vResult.Elapsed.TotalMinutes / (decimal)ClipPlan.Seconds(aRequest.Frames), 2);
                    await vSettings.SetAsync(ClipPlan.RateKey(aSize.Key), vPerSecond.ToString(CultureInfo.InvariantCulture), CancellationToken.None).ConfigureAwait(false);
                }

                return vAssetId;
            }
            catch (OperationCanceledException)
            {
                vCall.ReceivedUtc = DateTime.UtcNow;
                vCall.Outcome = "cancelled";
                await objRepository.UpdateCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
                throw;
            }
            catch (ClipException vException)
            {
                aContext.LastFailure = vException.Message;
                vCall.ReceivedUtc = DateTime.UtcNow;
                vCall.DurationMs = (long)(vCall.ReceivedUtc.Value - vCall.SentUtc!.Value).TotalMilliseconds;
                vCall.Outcome = "failed";
                vCall.Note = vException.Message;
                await objRepository.UpdateCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
                objLogger.LogWarning("A film shot failed on {Key}: {Message}", aKey, vException.Message);
            }
        }

        return null;
    }

    /// <summary>
    /// One talking clip made by TechieRag (BRD-369): the shot's pictures and its speakers' voice lines as voice samples (all together at most
    /// 15 seconds), the shot's direction, at TechieRag's size; it waits behind any other TechieRag job (BRD-371).
    /// </summary>
    private async Task<ClipResult> TechieRagClipAsync(Context aContext, EpisodeTake aTake, ClipRequest aRequest, int aShotNumber)
    {
        var vRag = objServices.GetRequiredService<ITechieRagMedia>();
        // Codex review of 30 Dec 2026, finding 1: the shot's people seen and heard pass the safety check before TechieRag makes anything.
        var vInfo = aContext.Part.Shots.FirstOrDefault(aShot => aShot.ShotNumber == aShotNumber);
        var vSafety = objServices.GetService<TechieRagSafety>();
        // Astra check of 31 Dec 2026: a name the episode made from a library card is judged by that card ("Papa (Title)"), never by
        // another character of the same name; only names with no card are found by name.
        var vSeen = vInfo?.Characters ?? [];
        var vHeard = vInfo?.Lines.Select(aLine => aLine.By).Where(aBy => !string.IsNullOrWhiteSpace(aBy)).ToList() ?? [];
        var vAsk = new TechieRagAsk(aContext.Run.UserId, TechieRagModels.ShotId, TrStudio.Models.Enums.GenerationTaskType.ImageToVideo, aRequest.Prompt)
            {
                Characters = vSeen.Where(aContext.CharacterIds.ContainsKey).Select(aName => aContext.CharacterIds[aName]).ToList(),
                Faces = vSeen.Where(aName => !aContext.CharacterIds.ContainsKey(aName)).ToList(),
                SpeakerCharacters = vHeard.Where(aContext.CharacterIds.ContainsKey).Select(aName => aContext.CharacterIds[aName]).ToList(),
                Speakers = vHeard.Where(aName => !aContext.CharacterIds.ContainsKey(aName)).ToList(),
                Title = aContext.Script.Title,
            };
        async Task<string?> RefusesAsync(CancellationToken aNow) => vSafety is null ? "The safety check is not available, so nothing was made."
            : await vSafety.RefusalAsync(vAsk, aNow).ConfigureAwait(false)
                ?? await objServices.GetRequiredService<CartoonCast>().VoicesStillAllowedAsync(vHeard.Where(aContext.Samples.ContainsKey).Select(aName => aContext.Samples[aName]), aContext.Run.UserId, aNow).ConfigureAwait(false);
        var vUnsafe = await RefusesAsync(aContext.Stop).ConfigureAwait(false);
        if (vUnsafe is not null)
        {
            throw new ClipException(vUnsafe);
        }

        var vWork = Directory.CreateTempSubdirectory("trstudio-episode-rag-").FullName;
        try
        {
            var vShare = TechieRagParts.ShareOf(aRequest.ReferenceAudio.Count);
            var vVoices = aRequest.ReferenceAudio.Take(3).Select(aPath => TechieRagParts.Fit(aPath, vShare, vWork)).ToList();
            var vSquare = aRequest.Width == aRequest.Height;
            var vShot = new TechieRagShot(aRequest.Prompt, aRequest.ReferenceImages.Take(9).ToList(), vVoices, aRequest.OutputPath,
                Math.Min(TechieRagParts.MostSeconds, ClipPlan.Seconds(aRequest.Frames)), vSquare ? 640 : 480, vSquare ? 640 : 864, Seed: aRequest.Seed) { Refuses = RefusesAsync };
            var vNote = aTake.Note;
            var vProgress = new Progress<TechieRagStatus>(aStatus => aTake.Note = $"{vNote} · {aStatus.Line}");
            var vStarted = DateTime.UtcNow;
            var vEnd = await vRag.MakeShotAsync(vShot, $"Episode shot {aShotNumber}", vProgress, aContext.Stop).ConfigureAwait(false);
            if (vEnd.State == "cancelled")
            {
                throw new OperationCanceledException(vEnd.Line);
            }

            if (vEnd.State != "done" || vEnd.FilePath is null || !File.Exists(vEnd.FilePath))
            {
                throw new ClipException(vEnd.Line.Length > 0 ? vEnd.Line : "TechieRag gave no clip.");
            }

            if (!vEnd.FilePath.Equals(aRequest.OutputPath, StringComparison.Ordinal))
            {
                File.Copy(vEnd.FilePath, aRequest.OutputPath, true);
            }

            return new ClipResult(aRequest.OutputPath, DateTime.UtcNow - vStarted, 0);
        }
        finally
        {
            Directory.Delete(vWork, true);
        }
    }

    /// <summary>The clips of a film shot in order with their seconds (from the frames each was made with).</summary>
    private async Task<List<EpisodeSegment>> FilmSegmentsAsync(EpisodeRun aRun, IReadOnlyList<EpisodeCall> aCalls, int aShotNumber, CancellationToken aStop)
    {
        var vSegments = new List<EpisodeSegment>();
        var vPrefix = $"clip:{aShotNumber}:";
        var vKeys = aCalls.Where(aCall => aCall.StepKey?.StartsWith(vPrefix, StringComparison.Ordinal) == true && aCall.AssetId is not null)
            .Select(aCall => aCall.StepKey!)
            .Distinct()
            .OrderBy(aKey => int.TryParse(aKey[vPrefix.Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var vPart) ? vPart : 0);
        foreach (var vKey in vKeys)
        {
            var vCall = DoneCall(aCalls, vKey)!;
            var vClip = await objAssets.GetAsync(vCall.AssetId!.Value, aRun.UserId, aStop).ConfigureAwait(false);
            if (vClip is null || !File.Exists(vClip.StoragePath))
            {
                vCall.AssetId = null;
                await objRepository.UpdateCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
                throw new InvalidOperationException($"the clip of shot {aShotNumber} is no longer in the library; it will be made again");
            }

            var vSeconds = 0d;
            try
            {
                using var vParams = JsonDocument.Parse(vClip.ParamsJson);
                if (vParams.RootElement.TryGetProperty("seconds", out var vValue))
                {
                    vSeconds = vValue.GetDouble();
                }
            }
            catch (JsonException)
            {
                // Seconds unknown: the composer uses the clip's own length.
            }

            vSegments.Add(EpisodeSegment.Clip(vClip.StoragePath, vSeconds > 0 ? vSeconds : 15));
        }

        return vSegments;
    }
}
