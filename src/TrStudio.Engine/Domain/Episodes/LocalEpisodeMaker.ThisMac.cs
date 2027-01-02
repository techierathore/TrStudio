using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Film;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Engine.Domain.Film.Local;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// An episode made by this Mac's own engines (REQ-FN-195), the same way as a film in Films: the lines are spoken and checked, the sheets are drawn, then each
/// shot's first picture and its clip. ComfyUI, LM Studio and the other ways are not asked for anything here.
/// </summary>
public sealed partial class LocalEpisodeMaker
{
    private const string cMaker = "TrStudio on this Mac";

    /// <summary>A shot, or the part of it that fits one clip, with its approved sounds.</summary>
    private sealed record LocalPiece(int Shot, int Piece, CartoonScene Scene, IReadOnlyList<CartoonLineVoice> Voices)
    {
        public string? Problem { get; init; }
    }

    /// <summary>Whether a run is made by this Mac's own engines.</summary>
    /// <param name="aRun">The run.</param>
    /// <returns>True when it is.</returns>
    public static bool OnThisMac(EpisodeRun aRun) => string.Equals(aRun.Talking, ClipPlan.ThisMacChoice, StringComparison.OrdinalIgnoreCase);

    /// <summary>The script's own number of the shot a take makes.</summary>
    private static int NumberOf(EpisodeTake aTake) => (JsonSerializer.Deserialize<List<int>>(aTake.ShotsJson) ?? []).FirstOrDefault(aTake.TakeIndex);

    /// <summary>The story of a run as the film planner reads it: its shots in order, each with its people and its one directed action.</summary>
    internal static CartoonStory FilmStory(EpisodeScriptFile aScript)
    {
        var vStory = CartoonStoryReader.FromScript(aScript);
        var vShots = aScript.Parts.SelectMany(aPart => aPart.Shots).Where(aShot => aShot.Seconds > 0).ToArray();
        vStory.Scenes.RemoveAll(aScene => aScene.Seconds <= 0);
        for (var vIndex = 0; vIndex < vShots.Length; vIndex++)
        {
            var vScene = vStory.Scenes[vIndex];
            vScene.Number = vIndex + 1;
            vScene.People = ShotDirection.PictureOrder(vShots[vIndex]).ToList();
            // The per-take correction is applied to the actual clip below. It must never recast the production.
            vScene.Action = vScene.Action.Split(EpisodeService.CorrectionMark, 2, StringSplitOptions.None)[0];
            if (vShots[vIndex].Spoken.Trim().Length > 0)
            {
                // The speaker close, one hard action and the things the line speaks of (BRD-293 to BRD-296) are planned before anything is drawn.
                var vShot = vShots[vIndex];
                vScene.Action = ShotDirection.Direct(new EpisodeShotInfo
                {
                    ShotNumber = vShot.ShotNumber, Seen = vScene.Action, Characters = vShot.Characters, Spoken = vShot.Spoken, SpokenBy = vShot.SpokenBy,
                    SpokenLines = vShot.SpokenLines, OnScreenText = vShot.OnScreenText, Seconds = vShot.Seconds
                }).Description;
            }
        }

        return vStory;
    }

    private async Task<IReadOnlyList<string>> MakeOnThisMacAsync(EpisodeRun aRun, EpisodeScriptFile aScript, int? aOnlyShot, CancellationToken aStop)
    {
        var vContext = new Context
        {
            Run = aRun, Script = aScript, Part = aScript.Parts[0], Stop = aStop,
            Calls = (await objRepository.ListCallsAsync(aRun.EpisodeRunId, aRun.UserId, CancellationToken.None).ConfigureAwait(false)).ToList(),
        };
        var vCartoon = aScript.Cartoon == true;
        var vStory = FilmStory(aScript);
        var vCastFinder = objServices.GetRequiredService<CartoonCast>();
        // BRD-379: asked again as the work begins; the check before the press may be long ago.
        var (vCast, vNoCast) = await CastAsync(vCastFinder, vStory, vCartoon, aRun.UserId, aStop).ConfigureAwait(false);
        if (vNoCast.Length > 0)
        {
            throw new InvalidOperationException(vNoCast);
        }

        var vStudio = objServices.GetRequiredService<LocalFilmStudio>();
        var vCheck = await vStudio.CheckAsync(FilmSteps.Needs(vStory), aRun.UserId, true, aStop).ConfigureAwait(false);
        if (!vCheck.Ready)
        {
            throw new InvalidOperationException(vCheck.Missing);
        }

        foreach (var vLeftOut in aRun.Takes.Where(aTake => aTake.State == EpisodeStates.Skipped && IsWanted(aTake, aOnlyShot)))
        {
            (vLeftOut.State, vLeftOut.Attempts, vLeftOut.Note) = (EpisodeStates.Pending, 0, null);
            await objRepository.UpdateTakeAsync(vLeftOut, CancellationToken.None).ConfigureAwait(false);
        }

        aRun.State = EpisodeStates.Characters;
        await objRepository.UpdateRunAsync(aRun, CancellationToken.None).ConfigureAwait(false);
        var vLocal = vStudio.Open(aRun.EpisodeRunId, aRun.UserId, aRun.Title, vCheck.Models, vCast, LocalEpisodePlan.LanguageCode(aScript.Language));

        // Every line is spoken and right before anything is drawn, as in Films. A shot whose line stays wrong keeps its place in the plan and is left out.
        var vPieces = new List<LocalPiece>();
        var vTakes = aRun.Takes.OrderBy(aTake => aTake.TakeIndex).ToList();
        for (var vIndex = 0; vIndex < vStory.Scenes.Count; vIndex++)
        {
            vPieces.AddRange(await SpeakShotAsync(vContext, vTakes[vIndex], vStory.Scenes[vIndex], vLocal, vCast).ConfigureAwait(false));
        }

        vStory.Scenes = vPieces.Select(aPiece => aPiece.Scene).ToList();
        for (var vIndex = 0; vIndex < vStory.Scenes.Count; vIndex++)
        {
            vStory.Scenes[vIndex].Number = vIndex + 1;
        }

        var vFilm = await objServices.GetRequiredService<FilmPlanner>().PrepareAsync(aRun.UserId, aRun.EpisodeRunId, vStory, vCartoon, vCast, aStop, vLocal).ConfigureAwait(false);
        aRun.State = EpisodeStates.Running;
        await objRepository.UpdateRunAsync(aRun, CancellationToken.None).ConfigureAwait(false);
        foreach (var vTake in vTakes.Where(aTake => IsWanted(aTake, aOnlyShot) && aTake.State != EpisodeStates.Succeeded))
        {
            aStop.ThrowIfCancellationRequested();
            var vMine = vPieces.Where(aPiece => aPiece.Shot == NumberOf(vTake)).ToList();
            // An agreement taken back in the middle of an episode stops it here, before this shot is begun.
            if (!vCartoon && await vCastFinder.StillAllowedAsync(vMine.SelectMany(aPiece => aPiece.Scene.Names).Distinct(StringComparer.OrdinalIgnoreCase).Select(aName => vCast[aName]), aRun.UserId, aStop).ConfigureAwait(false) is { } vNoLonger)
            {
                throw new InvalidOperationException(vNoLonger);
            }

            await MakeShotOnThisMacAsync(vContext, vTake, vMine, vStory, vFilm, vLocal, vCartoon).ConfigureAwait(false);
        }

        return vContext.VoiceProblems;
    }

    /// <summary>The people of an episode in its look, or the one plain line that keeps it from starting.</summary>
    internal static Task<(IReadOnlyDictionary<string, CartoonPerson> People, string Problem)> CastAsync(CartoonCast aCast, CartoonStory aStory, bool aCartoon, string aUserId, CancellationToken aStop)
        => aCartoon ? aCast.FindAsync(aStory, aUserId, aStop, false) : aCast.FindRealisticAsync(aStory, aUserId, aStop);

    /// <summary>Speaks a shot's lines and gives back the parts it is made in: one, or more when its words do not fit one clip.</summary>
    private async Task<IReadOnlyList<LocalPiece>> SpeakShotAsync(Context aContext, EpisodeTake aTake, CartoonScene aScene, LocalFilmRun aLocal, IReadOnlyDictionary<string, CartoonPerson> aCast)
    {
        while (true)
        {
            var vVoices = new List<CartoonLineVoice>();
            foreach (var vLine in aScene.Lines)
            {
                try
                {
                    var (vVoice, vWhy) = await LineOnThisMacAsync(aContext, aTake, vLine, aLocal, aCast).ConfigureAwait(false);
                    if (vVoice is null)
                    {
                        return [new(NumberOf(aTake), 1, aScene, []) { Problem = vWhy }];
                    }

                    vVoices.Add(vVoice);
                }
                catch (ClipException vException)
                {
                    return [new(NumberOf(aTake), 1, aScene, []) { Problem = $"{vLine.By}'s line could not be spoken: {vException.Message}" }];
                }
            }

            var vSeconds = vVoices.Select(aVoice => aVoice.Seconds).ToList();
            var vLongest = Math.Min(Math.Min(ClipPlan.MaxShotSeconds, ClipPlan.MaxVoiceSeconds), aLocal.MostSeconds(FilmSteps.IsTalking(aScene)) ?? double.MaxValue);
            if (aScene.Lines.Count == 0 || CartoonPrompt.Needed(aScene, vSeconds) <= vLongest)
            {
                return [new(NumberOf(aTake), 1, aScene, vVoices)];
            }

            if (CartoonParts.Groups(vSeconds, vLongest) is { } vGroups)
            {
                return vGroups.Select((aGroup, aIndex) => new LocalPiece(NumberOf(aTake), aIndex + 1, CartoonParts.Part(aScene, aGroup.Select(aLine => aScene.Lines[aLine])), aGroup.Select(aLine => vVoices[aLine]).ToList())).ToList();
            }

            // A line too long by itself is cut at its sentences and spoken again; the kept sounds are found by their words.
            var vLong = Enumerable.Range(0, aScene.Lines.Count).First(aIndex => CartoonParts.Groups([vSeconds[aIndex]], vLongest) is null);
            var vSentences = CartoonParts.Sentences(aScene.Lines[vLong].Words);
            if (vSentences.Count < 2)
            {
                return [new(NumberOf(aTake), 1, aScene, []) { Problem = string.Create(CultureInfo.InvariantCulture,
                    $"{aScene.Lines[vLong].By}'s sentence \"{aScene.Lines[vLong].Words}\" takes {vSeconds[vLong]:0} seconds by itself and one shot can last {vLongest:0}; write it shorter") }];
            }

            aScene.Lines = [.. aScene.Lines.Take(vLong), .. vSentences.Select(aSentence => new CartoonLine(aScene.Lines[vLong].By, aSentence)), .. aScene.Lines.Skip(vLong + 1)];
        }
    }

    private async Task<(CartoonLineVoice? Voice, string Why)> LineOnThisMacAsync(Context aContext, EpisodeTake aTake, CartoonLine aLine, LocalFilmRun aLocal, IReadOnlyDictionary<string, CartoonPerson> aCast)
    {
        var vLanguage = LocalEpisodePlan.LanguageCode(aContext.Script.Language);
        var vKey = $"voice:{NumberOf(aTake)}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{aLine.By}|{aLine.Words}")), 0, 6).ToLowerInvariant()}";
        if (await KeptAsync(aContext, vKey).ConfigureAwait(false) is { } vKept)
        {
            var vNote = SpeechCheckNote.Parse(DoneCall(aContext.Calls, vKey)!.Note);
            return (new CartoonLineVoice { Path = vKept.StoragePath, Heard = vNote?.Heard ?? aLine.Words, Seconds = CartoonMaker.Length(await File.ReadAllBytesAsync(vKept.StoragePath, aContext.Stop).ConfigureAwait(false)) }, string.Empty);
        }

        var vHeard = string.Empty;
        var vCall = await BeginCallAsync(aContext, aTake, "voice", vKey, $"Shot {NumberOf(aTake)} voice ({aLine.By})", "this Mac's voice").ConfigureAwait(false);
        try
        {
            (var vSound, vHeard) = await CartoonMaker.SpeakRightAsync(aLine.Words, aCast.Keys, aTry => aLocal.SayAsync(aLine.Words, vLanguage, aCast[aLine.By], aTry, aContext.Stop),
                aSound => aLocal.HearAsync(aSound, vLanguage, aContext.Stop)).ConfigureAwait(false);
            if (vSound is null)
            {
                var vWhy = $"{aLine.By}'s line \"{aLine.Words}\" was spoken wrong {CartoonMaker.Tries} times (heard: \"{Clean(vHeard)}\")";
                await EndCallAsync(vCall, "failed", new SpeechCheckNote(SpeechCheckNote.Failed, 0, Clean(vHeard), CartoonMaker.Tries).ToText()).ConfigureAwait(false);
                return (null, vWhy);
            }

            var vSeconds = CartoonMaker.Length(vSound);
            var vAsset = await KeepAsync(aContext, "audio", ".wav", vSound, new { text = aLine.Words, voice = aLine.By, seconds = vSeconds }, aLocal).ConfigureAwait(false);
            (vCall.AssetId, vCall.AudioSeconds) = (vAsset.AssetId, (decimal)vSeconds);
            await EndCallAsync(vCall, "succeeded", new SpeechCheckNote(SpeechCheckNote.Right, 100, Clean(vHeard)).ToText()).ConfigureAwait(false);
            return (new CartoonLineVoice { Path = vAsset.StoragePath, Heard = vHeard, Seconds = vSeconds }, string.Empty);
        }
        catch (Exception vException) when (vException is ClipException or OperationCanceledException)
        {
            await EndCallAsync(vCall, vException is ClipException ? "failed" : "cancelled", vException is ClipException ? vException.Message : null).ConfigureAwait(false);
            throw;
        }
    }

    private async Task MakeShotOnThisMacAsync(Context aContext, EpisodeTake aTake, IReadOnlyList<LocalPiece> aPieces, CartoonStory aStory, IReadOnlyList<FilmTake> aFilm, LocalFilmRun aLocal, bool aCartoon)
    {
        if (aPieces.FirstOrDefault(aPiece => aPiece.Problem is not null) is { Problem: { } vUnsaid })
        {
            await LeaveOutAsync(aContext, aTake, vUnsaid).ConfigureAwait(false);
            return;
        }

        aTake.State = EpisodeStates.Running;
        aTake.StartedUtc ??= DateTime.UtcNow;
        aTake.Note = $"Shot {aTake.TakeIndex} of {aContext.Run.Takes.Count} · This Mac";
        await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
        Guid? vFirstClip = null;
        var vTotal = 0.0;
        foreach (var vPiece in aPieces)
        {
            var (vClip, vSeconds, vWhy) = await PieceAsync(aContext, aTake, vPiece, aPieces.Count, aStory, aFilm[vPiece.Scene.Number - 1], aLocal, aCartoon).ConfigureAwait(false);
            if (vClip is null)
            {
                await LeaveOutAsync(aContext, aTake, $"the clip could not be made: {vWhy}").ConfigureAwait(false);
                return;
            }

            vFirstClip ??= vClip;
            vTotal += vSeconds;
        }

        aTake.AssetId = vFirstClip;
        aTake.Seconds = aTake.ModelSeconds = (int)Math.Ceiling(vTotal);
        aTake.State = EpisodeStates.Succeeded;
        aTake.Note = null;
        aTake.FinishedUtc = DateTime.UtcNow;
        await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task<(Guid? Clip, double Seconds, string Why)> PieceAsync(Context aContext, EpisodeTake aTake, LocalPiece aPiece, int aPieces, CartoonStory aStory, FilmTake aFilm, LocalFilmRun aLocal, bool aCartoon)
    {
        var (vRun, vScene, vStop) = (aContext.Run, aPiece.Scene, aContext.Stop);
        var vMedia = objServices.GetRequiredService<ICartoonMedia>();
        var vKey = LocalEpisodePlan.ClipStep(NumberOf(aTake), aPiece.Piece);
        if (await KeptAsync(aContext, vKey).ConfigureAwait(false) is { } vDone)
        {
            return (vDone.AssetId, (await vMedia.MeasureAsync(vDone.StoragePath, vStop).ConfigureAwait(false)).Seconds, string.Empty);
        }

        // Making a shot again sets its clips aside under another name; their number tells a new first picture and new seeds from the old ones.
        var vRound = aContext.Calls.Count(aCall => aCall.AssetId is not null && aCall.StepKey?.EndsWith("|" + vKey, StringComparison.Ordinal) == true);
        var vFirstKey = string.Create(CultureInfo.InvariantCulture, $"first:{NumberOf(aTake)}:{aPiece.Piece}:r{vRound}");
        var vFirst = (await KeptAsync(aContext, vFirstKey).ConfigureAwait(false))?.AssetId;
        var vShot = aContext.Part.Shots.First(aShot => aShot.ShotNumber == NumberOf(aTake));
        var vWrong = vShot.Seen.Split(EpisodeService.CorrectionMark, 2, StringSplitOptions.None) is [_, var vNote] ? new List<string> { vNote.Trim() } : [];
        var vState = new CartoonSceneState { Number = vScene.Number, Voices = [.. aPiece.Voices], Wrong = vWrong };
        var vSize = ShotSize(vRun, vShot.ShotNumber);
        var vName = aPieces == 1 ? $"Shot {NumberOf(aTake)}" : $"Shot {NumberOf(aTake)}, part {aPiece.Piece} of {aPieces}";
        var vLine = aTake.Note;
        aLocal.Told = async aLine =>
        {
            aTake.Note = $"{vLine} · {aLine}";
            await objRepository.UpdateTakeAsync(aTake, CancellationToken.None).ConfigureAwait(false);
        };
        aLocal.Refuses = aCartoon ? null : aNow => objServices.GetRequiredService<CartoonCast>().StillAllowedAsync(vScene.Names.Select(aName => aFilm.Cast[aName]), vRun.UserId, aNow);
        var vWork = Directory.CreateTempSubdirectory("trstudio-episode-").FullName;
        var vWhy = string.Empty;
        try
        {
            var vRequest = await CartoonMaker.RequestAsync(vScene, vState, aFilm.Cast, aStory.Language, vWork, vStop, aFilm, aCartoon).ConfigureAwait(false);
            for (var vTry = 0; vTry < ClipTries; vTry++)
            {
                vStop.ThrowIfCancellationRequested();
                var vClip = vRequest with { Width = vSize.Width, Height = vSize.Height, Seed = LocalEpisodePlan.StableSeed(vKey) + vTry + (vRound * ClipSeedStep), OutputPath = Path.Combine(vWork, $"clip{vTry + 1}.mp4") };
                var vCall = await BeginCallAsync(aContext, aTake, "video", vKey, $"{vName} clip (this Mac, {vSize.Label})", aLocal.Models.Names).ConfigureAwait(false);
                aTake.Attempts = vCall.Attempt;
                try
                {
                    var vMade = await aLocal.SceneAsync(new LocalScene(vScene, vWrong, aPiece.Voices.Select(aVoice => aVoice.Seconds).ToList(), aFilm.Cast, aFilm.Shown, aCartoon, aStory.Language, vFirst, vClip, vWork, $"{vRun.Title}: {vName}"), async aPicture =>
                    {
                        vFirst = aPicture;
                        var vDrawn = await BeginCallAsync(aContext, aTake, "picture", vFirstKey, $"{vName} first picture (this Mac)", aLocal.Models.Names).ConfigureAwait(false);
                        vDrawn.AssetId = aPicture;
                        await EndCallAsync(vDrawn, "succeeded", null).ConfigureAwait(false);
                    }, vStop).ConfigureAwait(false);
                    var vFacts = await vMedia.MeasureAsync(vClip.OutputPath, vStop).ConfigureAwait(false);
                    if (!vFacts.Ok || vFacts.Width == 0 || vFacts.Seconds < 1)
                    {
                        throw new ClipException("the engine gave a clip that cannot be opened");
                    }

                    var vBytes = await File.ReadAllBytesAsync(vClip.OutputPath, vStop).ConfigureAwait(false);
                    string? vSaid = null;
                    if (FilmSteps.IsTalking(vScene))
                    {
                        var vVerdict = CartoonWords.Judge(vScene.Words, await aLocal.HearAsync(vBytes, LocalEpisodePlan.LanguageCode(aStory.Language), vStop).ConfigureAwait(false),
                            string.Join(" ", aPiece.Voices.Select(aVoice => aVoice.Heard)), aStory.Scenes.SelectMany(aOne => aOne.Names));
                        vSaid = new SpeechCheckNote(vVerdict.Kind == CartoonVerdictKind.Right ? SpeechCheckNote.Right : SpeechCheckNote.Differs, vVerdict.Score, Clean(vVerdict.Heard)).ToText();
                        if (vVerdict.Kind != CartoonVerdictKind.Right)
                        {
                            vWhy = $"{vVerdict.Why} (heard: \"{Clean(vVerdict.Heard)}\")";
                            await EndCallAsync(vCall, "failed", vSaid).ConfigureAwait(false);
                            continue;
                        }
                    }

                    if (vMade.Heard is not null)
                    {
                        // The speaker is only heard: the approved sound is laid under the silent clip when the episode is joined.
                        var vUnder = await BeginCallAsync(aContext, aTake, "voice", UnderStep(NumberOf(aTake), aPiece.Piece), $"{vName} voice, heard only", "this Mac's voice").ConfigureAwait(false);
                        vUnder.AssetId = (await KeepAsync(aContext, "audio", ".wav", await File.ReadAllBytesAsync(vMade.Heard, vStop).ConfigureAwait(false), new { part = "heard only" }, aLocal).ConfigureAwait(false)).AssetId;
                        await EndCallAsync(vUnder, "succeeded", null).ConfigureAwait(false);
                    }

                    var vAsset = await KeepAsync(aContext, "video", ".mp4", vBytes, new { width = vClip.Width, height = vClip.Height, seconds = vFacts.Seconds, seed = vClip.Seed }, aLocal,
                        CartoonPrompt.Seen(vScene, aFilm.Cast).SelectMany(aPerson => aPerson.AllShown)).ConfigureAwait(false);
                    vCall.AssetId = vAsset.AssetId;
                    await EndCallAsync(vCall, "succeeded", vSaid).ConfigureAwait(false);
                    if (vMade.Note.Length > 0)
                    {
                        aContext.VoiceProblems.Add($"{MovementPrefix}shot {NumberOf(aTake)}: {vMade.Note}.");
                    }

                    return (vAsset.AssetId, vFacts.Seconds, string.Empty);
                }
                catch (ClipException vException)
                {
                    vWhy = vException.Message;
                    await EndCallAsync(vCall, "failed", vWhy).ConfigureAwait(false);
                    if (vException.IsFinal)
                    {
                        break;
                    }
                }
                catch (OperationCanceledException)
                {
                    await EndCallAsync(vCall, "cancelled", null).ConfigureAwait(false);
                    throw;
                }
            }

            return (null, 0, vWhy);
        }
        finally
        {
            (aLocal.Told, aLocal.Refuses) = (null, null);
            Directory.Delete(vWork, true);
        }
    }

    private static string UnderStep(int aShot, int aPiece) => string.Create(CultureInfo.InvariantCulture, $"under:{aShot}:{aPiece}");

    /// <summary>The sounds of speakers who are only heard, each where its clip starts in the joined file.</summary>
    private async Task<IReadOnlyList<EpisodeVoice>> UnderAsync(EpisodeRun aRun, IReadOnlyList<EpisodeCall> aCalls, int aShotNumber, IReadOnlyList<EpisodeSegment> aSegments, double aAt, CancellationToken aStop)
    {
        var vVoices = new List<EpisodeVoice>();
        for (var vIndex = 0; vIndex < aSegments.Count; vIndex++)
        {
            if (DoneCall(aCalls, UnderStep(aShotNumber, vIndex + 1))?.AssetId is { } vId && await objAssets.GetAsync(vId, aRun.UserId, aStop).ConfigureAwait(false) is { } vSound && File.Exists(vSound.StoragePath))
            {
                vVoices.Add(new EpisodeVoice(vSound.StoragePath, aAt));
            }

            aAt += aSegments[vIndex].Seconds;
        }

        return vVoices;
    }

    /// <summary>The tune of an episode made here, kept as a step of the run, or the plain reason there is none.</summary>
    /// <param name="aRun">The run.</param>
    /// <param name="aSeconds">How long the episode is.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <returns>The tune's file, or a note.</returns>
    internal async Task<(string? Path, string? Note)> TuneOnThisMacAsync(EpisodeRun aRun, double aSeconds, CancellationToken aStop)
    {
        var vContext = new Context
        {
            Run = aRun, Script = new EpisodeScriptFile(), Part = new EpisodePartInfo(), Stop = aStop,
            Calls = (await objRepository.ListCallsAsync(aRun.EpisodeRunId, aRun.UserId, CancellationToken.None).ConfigureAwait(false)).ToList(),
        };
        if (await KeptAsync(vContext, EpisodeMusicMaker.StepKey).ConfigureAwait(false) is { } vKept)
        {
            return (vKept.StoragePath, null);
        }

        var vStudio = objServices.GetRequiredService<LocalFilmStudio>();
        var vCheck = await vStudio.CheckAsync(new LocalFilmNeeds(false, false, false, "en"), aRun.UserId, false, aStop).ConfigureAwait(false);
        var vLocal = vStudio.Open(aRun.EpisodeRunId, aRun.UserId, aRun.Title, vCheck.Models, new Dictionary<string, CartoonPerson>(), "en");
        var vCall = await BeginCallAsync(vContext, aRun.Takes[0], EpisodeMusicMaker.StepKey, EpisodeMusicMaker.StepKey, "Music (this Mac)", vCheck.Models.Tune?.ModelName ?? "none").ConfigureAwait(false);
        var (vTune, vProblem) = await vLocal.TuneAsync(aSeconds, LocalEpisodePlan.StableSeed(aRun.EpisodeRunId.ToString("D")), aStop).ConfigureAwait(false);
        if (vTune is null)
        {
            await EndCallAsync(vCall, "failed", vProblem).ConfigureAwait(false);
            return (null, $"no music: {vProblem}.");
        }

        var vAsset = await KeepAsync(vContext, "audio", ".mp3", vTune, new { seconds = aSeconds }, vLocal).ConfigureAwait(false);
        vCall.AssetId = vAsset.AssetId;
        await EndCallAsync(vCall, "succeeded", null).ConfigureAwait(false);
        return (vAsset.StoragePath, null);
    }

    private async Task<GeneratedAsset?> KeptAsync(Context aContext, string aKey)
        => DoneCall(aContext.Calls, aKey)?.AssetId is { } vId && await objAssets.GetAsync(vId, aContext.Run.UserId, aContext.Stop).ConfigureAwait(false) is { } vAsset && File.Exists(vAsset.StoragePath) ? vAsset : null;

    private async Task<EpisodeCall> BeginCallAsync(Context aContext, EpisodeTake aTake, string aKind, string aKey, string aLabel, string aModel)
    {
        var vCall = new EpisodeCall
        {
            EpisodeRunId = aContext.Run.EpisodeRunId, UserId = aContext.Run.UserId, JobId = Guid.Empty, Kind = aKind, TakeIndex = aTake.TakeIndex, Attempt = aContext.Calls.Count(aCall => aCall.StepKey == aKey) + 1,
            Label = aLabel, StepKey = aKey, ModelId = aModel.Length > 0 ? aModel : cMaker, SentUtc = DateTime.UtcNow, Outcome = "working", CreatedUtc = DateTime.UtcNow,
        };
        await objRepository.AddCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
        aContext.Calls.Add(vCall);
        return vCall;
    }

    private Task EndCallAsync(EpisodeCall aCall, string aOutcome, string? aNote)
    {
        aCall.ReceivedUtc = DateTime.UtcNow;
        aCall.DurationMs = (long)(aCall.ReceivedUtc.Value - aCall.SentUtc!.Value).TotalMilliseconds;
        (aCall.Outcome, aCall.Note) = (aOutcome, aNote);
        return objRepository.UpdateCallAsync(aCall, CancellationToken.None);
    }

    private async Task<GeneratedAsset> KeepAsync(Context aContext, string aKind, string aEnding, byte[] aBytes, object aParams, LocalFilmRun aLocal, IEnumerable<Characters.DepictedPerson?>? aShown = null)
    {
        var vProvenance = JsonSerializer.Serialize(new { Generator = "TrStudio Make episode", Source = $"{cMaker}: {aLocal.Models.Names}", CreatedUtc = DateTime.UtcNow });
        var vRun = aContext.Run;
        var vId = Guid.NewGuid();
        var vAsset = new GeneratedAsset
        {
            AssetId = vId, JobId = Guid.Empty, UserId = vRun.UserId, Kind = aKind, ModelId = ClipPlan.ThisMacModelId, ParamsJson = JsonSerializer.Serialize(aParams), CreatedUtc = DateTime.UtcNow,
            StoragePath = await objStorage.SaveAsync(Path.Combine(SafeFolder(vRun.UserId), "episodes", $"{vId:N}{aEnding}"), aBytes, aContext.Stop).ConfigureAwait(false),
            ProvenanceJson = Characters.DepictedPeople.With(vProvenance, (aShown ?? []).OfType<Characters.DepictedPerson>()) ?? vProvenance,
        };
        await objAssets.InsertAsync(vAsset, CancellationToken.None).ConfigureAwait(false);
        return vAsset;
    }
}
