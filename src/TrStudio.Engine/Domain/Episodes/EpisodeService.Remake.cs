using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TrStudio.Engine.Domain.Film.Clips;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>One shot of a run as the run card lists it (Make this shot again, BRD-298).</summary>
/// <param name="ShotNumber">The shot's number.</param>
/// <param name="Name">The shot in words, e.g. "Shot 2 · Sunil".</param>
/// <param name="State">The state of the shot's take.</param>
public sealed record EpisodeShotView(int ShotNumber, string Name, string State);

public sealed partial class EpisodeService
{
    /// <summary>The longest note about what was wrong in a shot.</summary>
    public const int MaxRemakeNote = 500;

    /// <summary>The mark that sets a remake note apart from the script's own words in a shot's description.</summary>
    internal const string CorrectionMark = " Correction to make: ";

    private const string RetiredPrefix = "old|";

    /// <summary>Whether the run is made on this Mac (Local or film shots), the only runs a single shot is made again on.</summary>
    /// <param name="aRun">The run.</param>
    /// <returns>True for Local.</returns>
    public static bool IsLocalRun(EpisodeRun aRun) => aRun.Voice is not null || LocalEpisodeMaker.IsFilm(aRun);

    /// <summary>The shots of a Local run, in order, for the run card.</summary>
    /// <param name="aRun">The run.</param>
    /// <returns>The shots; empty for a paid run.</returns>
    public static IReadOnlyList<EpisodeShotView> ShotsOf(EpisodeRun aRun)
    {
        if (!IsLocalRun(aRun))
        {
            return Array.Empty<EpisodeShotView>();
        }

        var vScript = JsonSerializer.Deserialize<EpisodeScriptFile>(aRun.ScriptJson, cJson);
        var vShots = vScript?.Parts.FirstOrDefault()?.Shots.ToDictionary(aShot => aShot.ShotNumber);
        var vViews = new List<EpisodeShotView>();
        foreach (var vTake in aRun.Takes.OrderBy(aTake => aTake.TakeIndex))
        {
            var vNumber = (JsonSerializer.Deserialize<List<int>>(vTake.ShotsJson) ?? new List<int>()).FirstOrDefault();
            var vShot = vShots?.GetValueOrDefault(vNumber);
            var vWho = vShot is null ? null : vShot.SpokenBy ?? vShot.Characters.FirstOrDefault();
            vViews.Add(new EpisodeShotView(vNumber, string.IsNullOrWhiteSpace(vWho) ? $"Shot {vNumber}" : $"Shot {vNumber} · {vWho}", vTake.State));
        }

        return vViews;
    }

    /// <summary>
    /// Makes one shot again (BRD-298): the note goes into that shot's description, only that shot's clip is made again (its picture
    /// and voice line are kept), and the episode file is put together again from the kept clips.
    /// </summary>
    /// <param name="aRunId">The run.</param>
    /// <param name="aShotNumber">The shot to make again.</param>
    /// <param name="aNote">What was wrong, in the creator's words.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <exception cref="ArgumentException">The note is empty or too long, or the run or shot is not found.</exception>
    /// <exception cref="InvalidOperationException">An episode is being made.</exception>
    public async Task RemakeShotAsync(Guid aRunId, int aShotNumber, string? aNote, string aUserId, CancellationToken aCancellationToken = default)
    {
        var vNote = (aNote ?? string.Empty).Trim();
        if (vNote.Length == 0)
        {
            throw new ArgumentException($"Write what was wrong in shot {aShotNumber} first, so the new one can put it right.");
        }

        if (vNote.Length > MaxRemakeNote)
        {
            throw new ArgumentException($"The note is too long; keep it under {MaxRemakeNote} characters.");
        }

        if (objRunner.IsBusy(aUserId))
        {
            throw new InvalidOperationException("An episode is being made. Stop it first, or wait for it to finish.");
        }

        var vRun = await objRepository.GetAsync(aRunId, aUserId, aCancellationToken).ConfigureAwait(false)
            ?? throw new ArgumentException("That episode was not found.");
        if (!IsLocalRun(vRun))
        {
            throw new ArgumentException("A single shot can be made again on Local episodes and episodes with talking shots.");
        }

        var vTake = vRun.Takes.FirstOrDefault(aTake => (JsonSerializer.Deserialize<List<int>>(aTake.ShotsJson) ?? new List<int>()).Contains(aShotNumber))
            ?? throw new ArgumentException($"Shot {aShotNumber} is not in this episode.");
        if (vRun.State is not (EpisodeStates.Succeeded or EpisodeStates.Stopped or EpisodeStates.Failed))
        {
            throw new InvalidOperationException("This episode is still being made. Wait for it to finish or stop it first.");
        }

        vRun.ScriptJson = WithNote(vRun.ScriptJson, aShotNumber, vNote);
        await RetireClipsAsync(vRun, aShotNumber, aCancellationToken).ConfigureAwait(false);
        Reset(vTake);
        await objRepository.UpdateTakeAsync(vTake, aCancellationToken).ConfigureAwait(false);
        Reopen(vRun, $"Making shot {aShotNumber} again; the other shots are kept.");
        await objRepository.UpdateRunAsync(vRun, aCancellationToken).ConfigureAwait(false);
        objRunner.Enqueue(vRun.EpisodeRunId, aUserId, new EpisodeRunPlan(aShotNumber));
    }

    /// <summary>
    /// Make final (BRD-299): every shot of a film-shot draft is made again at 768 x 1344 from the same pictures, voice lines and
    /// descriptions, then joined into the same 1080 x 1920 file (named with the new size, beside the draft). Pressed again after a
    /// stop, it carries on from the first shot not yet made at the large size.
    /// </summary>
    /// <param name="aRunId">The run.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <exception cref="ArgumentException">The run is not a film-shot episode, or is already final.</exception>
    /// <exception cref="InvalidOperationException">An episode is being made.</exception>
    public async Task MakeFinalAsync(Guid aRunId, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (objRunner.IsBusy(aUserId))
        {
            throw new InvalidOperationException("An episode is being made. Stop it first, or wait for it to finish.");
        }

        var vRun = await objRepository.GetAsync(aRunId, aUserId, aCancellationToken).ConfigureAwait(false)
            ?? throw new ArgumentException("That episode was not found.");
        if (!LocalEpisodeMaker.IsFilm(vRun))
        {
            throw new ArgumentException("Make final is for episodes made with talking shots.");
        }

        if (vRun.State is not (EpisodeStates.Succeeded or EpisodeStates.Stopped or EpisodeStates.Failed))
        {
            throw new InvalidOperationException("This episode is still being made. Wait for it to finish or stop it first.");
        }

        var vFinalKey = ClipPlan.LargestSize.Key;
        var vStarted = string.Equals(vRun.TalkingSize, vFinalKey, StringComparison.OrdinalIgnoreCase) && vRun.BigShot is null;
        if (vStarted && vRun.State == EpisodeStates.Succeeded)
        {
            throw new ArgumentException("This episode is already final (768 × 1344).");
        }

        if (!vStarted)
        {
            // From draft to final: every clip is made again at the large size; pictures, voice lines and descriptions are kept.
            vRun.TalkingSize = vFinalKey;
            vRun.BigShot = null;
            vRun.Resolution = vFinalKey;
            vRun.Orientation = ClipPlan.LargestSize.Orientation;
            vRun.RunKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(vRun.RunKey + "|final")), 0, 16).ToLowerInvariant();
            await RetireClipsAsync(vRun, null, aCancellationToken).ConfigureAwait(false);
            foreach (var vTake in vRun.Takes)
            {
                Reset(vTake);
                await objRepository.UpdateTakeAsync(vTake, aCancellationToken).ConfigureAwait(false);
            }
        }

        Reopen(vRun, "Making the final at 768 × 1344.");
        await objRepository.UpdateRunAsync(vRun, aCancellationToken).ConfigureAwait(false);
        objRunner.Enqueue(vRun.EpisodeRunId, aUserId, new EpisodeRunPlan(null));
    }

    /// <summary>The time Make final will take, from the measured rate at 768 x 1344, for the run card; null when the run is not a finished or stopped film-shot run.</summary>
    /// <param name="aRun">The run.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>The sentence, e.g. "About 3 h 50 min: 8 shot(s), 62 s of video at 768 × 1344, 13.2 min a second (measured).".</returns>
    public async Task<string?> FinalEstimateAsync(EpisodeRun aRun, CancellationToken aCancellationToken = default)
    {
        if (!LocalEpisodeMaker.IsFilm(aRun) || aRun.State is not (EpisodeStates.Succeeded or EpisodeStates.Stopped or EpisodeStates.Failed))
        {
            return null;
        }

        var vFinal = ClipPlan.LargestSize;
        var vStarted = string.Equals(aRun.TalkingSize, vFinal.Key, StringComparison.OrdinalIgnoreCase) && aRun.BigShot is null;
        if (vStarted && aRun.State == EpisodeStates.Succeeded)
        {
            return null;
        }

        if (LocalEpisodeMaker.OnThisMac(aRun))
        {
            // No time is told: the engines of this Mac were not measured yet.
            return "Every shot is made again at the largest size; the voices and the sheets are kept.";
        }

        var vScript = JsonSerializer.Deserialize<EpisodeScriptFile>(aRun.ScriptJson, cJson);
        if (vScript is null || vScript.Parts.Count == 0)
        {
            return null;
        }

        var vDoneShots = vStarted
            ? aRun.Takes.Where(aTake => aTake.State == EpisodeStates.Succeeded).SelectMany(aTake => JsonSerializer.Deserialize<List<int>>(aTake.ShotsJson) ?? new List<int>()).ToHashSet()
            : new HashSet<int>();
        var vMeasured = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        if (decimal.TryParse(await objSettings.GetAsync(ClipPlan.RateKey(vFinal.Key), aCancellationToken).ConfigureAwait(false), NumberStyles.Number, CultureInfo.InvariantCulture, out var vRate))
        {
            vMeasured[vFinal.Key] = vRate;
        }

        var vShots = vScript.Parts[0].Shots
            .Where(aShot => aShot.Seconds > 0 && !vDoneShots.Contains(aShot.ShotNumber))
            .Select(aShot => (aShot.ShotNumber, ClipPlan.Seconds(ClipPlan.ShotFrames(aShot.Seconds, null)), vFinal))
            .ToList();
        return ClipPlan.Estimate(vShots, vMeasured).Text;
    }

    private static void Reset(EpisodeTake aTake)
    {
        aTake.State = EpisodeStates.Pending;
        aTake.AssetId = null;
        aTake.JobId = null;
        aTake.Attempts = 0;
        aTake.CostUsd = 0m;
        aTake.Note = null;
        aTake.StartedUtc = null;
        aTake.FinishedUtc = null;
    }

    /// <summary>Puts a finished or stopped run back to be made, without a file shown meanwhile (the old file stays where it was written).</summary>
    /// <summary>The orders behind the shots a paid episode left out, by the shot's place in the run.</summary>
    /// <param name="aRun">The run.</param>
    /// <param name="aStop">Token to cancel.</param>
    public async Task<IReadOnlyDictionary<int, TrStudio.Models.Contracts.JobStatusResponse>> LeftOutOrdersAsync(EpisodeRun aRun, CancellationToken aStop = default)
    {
        var vOrders = new Dictionary<int, TrStudio.Models.Contracts.JobStatusResponse>();
        foreach (var vTake in IsLocalRun(aRun) ? [] : aRun.Takes.Where(aTake => aTake.State == EpisodeStates.Skipped))
        {
            if (await objRunner.OrderOfAsync(vTake, aStop).ConfigureAwait(false) is { } vOrder)
            {
                vOrders[vTake.TakeIndex] = vOrder;
            }
        }

        return vOrders;
    }

    /// <summary>
    /// The user's click on a shot a paid episode left out (REQ-NFR-007): 'Fetch the same order' or 'Place a new paid order'. The episode then goes on with that
    /// shot and is put together again; no other shot is ordered.
    /// </summary>
    /// <param name="aRunId">The run.</param>
    /// <param name="aTakeIndex">The shot's place in the run.</param>
    /// <param name="aNewOrder">Whether a new paid order is placed.</param>
    /// <param name="aUserId">The signed-in user.</param>
    /// <param name="aStop">Token to cancel.</param>
    /// <exception cref="ArgumentException">The run or its order is not found.</exception>
    /// <exception cref="InvalidOperationException">An episode is being made.</exception>
    public async Task OrderShotAsync(Guid aRunId, int aTakeIndex, bool aNewOrder, string aUserId, CancellationToken aStop = default)
    {
        if (objRunner.IsBusy(aUserId))
        {
            throw new InvalidOperationException("An episode is being made. Stop it first, or wait for it to finish.");
        }

        var vRun = await objRepository.GetAsync(aRunId, aUserId, aStop).ConfigureAwait(false) ?? throw new ArgumentException("That episode was not found.");
        if (vRun.Takes.FirstOrDefault(aTake => aTake.TakeIndex == aTakeIndex) is not { } vShot || IsLocalRun(vRun) || !await objRunner.OrderAgainAsync(vShot, aNewOrder, aStop).ConfigureAwait(false))
        {
            throw new ArgumentException(aNewOrder ? "There is no paid order to place again for this shot." : "There is no order to fetch for this shot.");
        }

        vShot.State = EpisodeStates.Pending;
        vShot.Note = null;
        await objRepository.UpdateTakeAsync(vShot, CancellationToken.None).ConfigureAwait(false);
        Reopen(vRun, aNewOrder ? "A new order was placed for the shot that was left out." : "The order of the shot that was left out is fetched again.");
        await objRepository.UpdateRunAsync(vRun, CancellationToken.None).ConfigureAwait(false);
        objRunner.Enqueue([vRun.EpisodeRunId], aUserId);
    }

    private static void Reopen(EpisodeRun aRun, string aMessage)
    {
        aRun.State = EpisodeStates.Pending;
        aRun.Message = aMessage;
        aRun.ResultAssetId = null;
        aRun.OutputPath = null;
        aRun.Width = null;
        aRun.Height = null;
        aRun.DurationSeconds = null;
        aRun.FileBytes = null;
    }

    /// <summary>
    /// Sets aside the clip calls of one shot (or of every shot) so a new clip is made: the call keeps its row in the table (marked
    /// as replaced) but no longer counts as the step's finished file.
    /// </summary>
    private async Task RetireClipsAsync(EpisodeRun aRun, int? aShot, CancellationToken aCancellationToken)
    {
        var vPrefix = aShot is { } vShot ? string.Create(CultureInfo.InvariantCulture, $"clip:{vShot}:") : "clip:";
        foreach (var vCall in await objRepository.ListCallsAsync(aRun.EpisodeRunId, aRun.UserId, aCancellationToken).ConfigureAwait(false))
        {
            if (vCall.StepKey?.StartsWith(vPrefix, StringComparison.Ordinal) != true)
            {
                continue;
            }

            vCall.StepKey = RetiredPrefix + vCall.StepKey;
            vCall.Label += " (replaced)";
            await objRepository.UpdateCallAsync(vCall, aCancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The script with the note written after the shot's description (an earlier note of the same shot is replaced).</summary>
    private static string WithNote(string aScriptJson, int aShotNumber, string aNote)
    {
        var vRoot = JsonNode.Parse(aScriptJson) ?? throw new InvalidOperationException("The stored script could not be read.");
        var vShots = vRoot["parts"]?[0]?["shots"]?.AsArray() ?? throw new InvalidOperationException("The stored script has no shots.");
        var vNode = vShots.FirstOrDefault(aShot => aShot?["shotNumber"]?.GetValue<int>() == aShotNumber)
            ?? throw new ArgumentException($"Shot {aShotNumber} is not in this episode.");
        var vSeen = vNode["seen"]?.GetValue<string>() ?? string.Empty;
        var vAt = vSeen.IndexOf(CorrectionMark, StringComparison.Ordinal);
        var vBase = (vAt < 0 ? vSeen : vSeen[..vAt]).TrimEnd();
        if (vBase.Length > 0 && !vBase.EndsWith('.'))
        {
            vBase += ".";
        }

        vNode["seen"] = vBase + CorrectionMark + aNote.TrimEnd('.', ' ') + ".";
        return vRoot.ToJsonString();
    }
}
