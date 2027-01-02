using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// The speech check on Make episode (BRD-297, REQ-UI-180): each voice line is heard by speech-to-text and compared with the script's
/// words before video is made from it; a wrong line is made again with a new seed, three tries in all, then the step fails with what
/// was heard. The same check runs on each finished film shot's sound, and its verdict is kept on the shot's call record (Note).
/// When the speech check does not answer, the run says so once and carries on unchecked.
/// </summary>
public sealed partial class LocalEpisodeMaker
{
    /// <summary>How many times in all a voice line is made before it fails the step.</summary>
    public const int SpeechTries = 3;

    /// <summary>
    /// The first seed of a voice call (REQ-UI-180): the voice's own seed moved on by the tries already used by the step's earlier calls,
    /// so no try of any call repeats a seed of an earlier one.
    /// </summary>
    /// <param name="aBaseSeed">The voice's own seed.</param>
    /// <param name="aPriorCalls">How many calls the step has made before this one.</param>
    /// <returns>The seed of this call's first try; its later tries add 1 and 2.</returns>
    public static long VoiceSeed(long aBaseSeed, int aPriorCalls) => aBaseSeed + ((long)aPriorCalls * SpeechTries);

    /// <summary>How long the run waits for the speech check's model to load before it carries on unchecked.</summary>
    private static readonly TimeSpan SpeechLoadWait = TimeSpan.FromMinutes(3);

    private static readonly ConditionalWeakTable<Context, SpeechRun> SpeechRuns = new();

    /// <summary>What one run knows about the speech check: whether it answered, and that the run has said so.</summary>
    private sealed class SpeechRun
    {
        public bool Asked { get; set; }

        public bool Down { get; set; }
    }

    /// <summary>The run's message about voice lines: those left without voice, and that the speech check did not answer.</summary>
    /// <param name="aProblems">The problems the maker returned.</param>
    /// <returns>The sentence for the run card.</returns>
    public static string ProblemsText(IReadOnlyList<string> aProblems)
    {
        var vSpeech = aProblems.Where(aProblem => aProblem.StartsWith(SpeechDownPrefix, StringComparison.Ordinal)).ToList();
        var vMovement = aProblems.Where(aProblem => aProblem.StartsWith(MovementPrefix, StringComparison.Ordinal)).ToList();
        var vVoice = aProblems.Except(vSpeech).Except(vMovement).ToList();
        return string.Join(" ", new[]
        {
            vVoice.Count == 0 ? null : "Without voice: " + string.Join("; ", vVoice),
            vSpeech.Count == 0 ? null : string.Join(" ", vSpeech),
            vMovement.Count == 0 ? null : string.Join(" ", vMovement)
        }.Where(aPart => aPart is not null));
    }

    private const string MovementPrefix = "Look at ";

    private const string SpeechDownPrefix = "The speech check does not answer";

    /// <summary>
    /// Hears a voice line and compares it with its words. A wrong line is made again with a new seed (three tries in all); the right
    /// one is returned. After the last wrong try the call is closed as failed and the step fails with what was heard.
    /// </summary>
    /// <param name="aContext">The run.</param>
    /// <param name="aCall">The voice line's call record.</param>
    /// <param name="aSpeech">The line as first spoken.</param>
    /// <param name="aWords">The words it should say.</param>
    /// <param name="aLanguage">Language code.</param>
    /// <param name="aVoiceKey">The character's voice key.</param>
    /// <param name="aSeed">The voice's own seed; a new try uses the next ones.</param>
    /// <param name="aShotNumber">The shot, for the message.</param>
    /// <param name="aVoice">The Local voice, to speak the line again.</param>
    /// <returns>The speech to keep: the first one that was right, or the first one when the speech check did not answer.</returns>
    /// <exception cref="InvalidOperationException">Every try was wrong: the message says what was heard.</exception>
    private async Task<LocalVoiceSpeech> CheckVoiceLineAsync(Context aContext, EpisodeCall aCall, LocalVoiceSpeech aSpeech, string aWords, string aLanguage, string aVoiceKey, long aSeed, int aShotNumber, LocalVoiceClient aVoice)
    {
        var vChecker = objServices.GetService<SpeechCheckClient>();
        if (vChecker is null || string.IsNullOrWhiteSpace(aWords) || !await SpeechAnswersAsync(aContext, vChecker).ConfigureAwait(false))
        {
            aCall.Note = SpeechRuns.TryGetValue(aContext, out var vState) && vState.Down ? new SpeechCheckNote(SpeechCheckNote.NotChecked, 0, string.Empty).ToText() : aCall.Note;
            return aSpeech;
        }

        var vSpeech = aSpeech;
        var vTries = new List<string>();
        SpeechCheckResult? vResult = null;
        for (var vTry = 1; vTry <= SpeechTries; vTry++)
        {
            aContext.Stop.ThrowIfCancellationRequested();
            try
            {
                vResult = await vChecker.CheckSoundAsync(vSpeech.Wav, aWords, aLanguage, aContext.Stop).ConfigureAwait(false);
            }
            catch (SpeechCheckException vException)
            {
                await SpeechWentDownAsync(aContext, vChecker, vException).ConfigureAwait(false);
                aCall.Note = new SpeechCheckNote(SpeechCheckNote.NotChecked, 0, string.Empty).ToText();
                return vSpeech;
            }

            var vHeard = Clean(vResult.Heard);
            if (vResult.Passes(EpisodeLanguages.NearestChecked(aContext.Script.Language) is not null))
            {
                aCall.Note = new SpeechCheckNote(SpeechCheckNote.Right, vResult.Match, vHeard).ToText()
                    + (vTries.Count == 0 ? string.Empty : "\n" + string.Join("\n", vTries) + $"\nTry {vTry} was right.");
                return vSpeech;
            }

            vTries.Add(string.Create(CultureInfo.InvariantCulture, $"Try {vTry}: heard \"{vHeard}\" ({vResult.Match}%)"));
            if (vTry < SpeechTries)
            {
                // A new seed makes a new reading of the same words.
                vSpeech = await SpeakLineAsync(aContext, aVoice, aWords, aLanguage, aVoiceKey, aSeed + vTry);
            }
        }

        var vLast = vResult!;
        var vFailed = new SpeechCheckNote(SpeechCheckNote.Failed, vLast.Match, Clean(vLast.Heard), SpeechTries);
        aCall.ReceivedUtc = DateTime.UtcNow;
        aCall.DurationMs = (long)(aCall.ReceivedUtc.Value - aCall.SentUtc!.Value).TotalMilliseconds;
        aCall.Outcome = "failed";
        aCall.Note = vFailed.ToText() + "\n" + string.Join("\n", vTries);
        await objRepository.UpdateCallAsync(aCall, CancellationToken.None).ConfigureAwait(false);
        throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Shot {aShotNumber} voice: heard '{vFailed.Heard}' ({vFailed.Percent}%) after {SpeechTries} tries"));
    }

    /// <summary>Hears a finished film shot's sound and keeps the verdict on the clip's call record (Note); a shot already checked keeps its verdict.</summary>
    /// <param name="aContext">The run.</param>
    /// <param name="aShotNumber">The shot.</param>
    /// <param name="aPiece">The piece of the shot, from 1.</param>
    /// <param name="aWords">The words the piece should say: every line of the shot in order.</param>
    /// <returns>The verdict, or null when there was nothing to check.</returns>
    private async Task<SpeechCheckNote?> CheckClipSoundAsync(Context aContext, int aShotNumber, int aPiece, string aWords)
    {
        var vCall = DoneCall(aContext.Calls, LocalEpisodePlan.ClipStep(aShotNumber, aPiece));
        var vChecker = objServices.GetService<SpeechCheckClient>();
        if (vCall?.AssetId is not { } vAssetId || vChecker is null || string.IsNullOrWhiteSpace(aWords))
        {
            return null;
        }

        if (SpeechCheckNote.Parse(vCall.Note) is { } vKept)
        {
            return vKept;
        }

        var vAsset = await objAssets.GetAsync(vAssetId, aContext.Run.UserId, aContext.Stop).ConfigureAwait(false);
        if (vAsset is null || !File.Exists(vAsset.StoragePath))
        {
            return null;
        }

        SpeechCheckNote vNote;
        if (!await SpeechAnswersAsync(aContext, vChecker).ConfigureAwait(false))
        {
            vNote = new SpeechCheckNote(SpeechCheckNote.NotChecked, 0, string.Empty);
        }
        else
        {
            try
            {
                var vResult = await vChecker.CheckFileAsync(vAsset.StoragePath, aWords, LocalEpisodePlan.LanguageCode(aContext.Script.Language), aContext.Stop).ConfigureAwait(false);
                vNote = new SpeechCheckNote(vResult.Passes(EpisodeLanguages.NearestChecked(aContext.Script.Language) is not null) ? SpeechCheckNote.Right : SpeechCheckNote.Differs, vResult.Match, Clean(vResult.Heard));
            }
            catch (SpeechCheckException vException)
            {
                await SpeechWentDownAsync(aContext, vChecker, vException).ConfigureAwait(false);
                vNote = new SpeechCheckNote(SpeechCheckNote.NotChecked, 0, string.Empty);
            }
        }

        vCall.Note = vNote.ToText();
        await objRepository.UpdateCallAsync(vCall, CancellationToken.None).ConfigureAwait(false);
        return vNote;
    }

    /// <summary>Asks once per run whether the speech check answers (waiting for its model to load); says so once when it does not.</summary>
    private async Task<bool> SpeechAnswersAsync(Context aContext, SpeechCheckClient aChecker)
    {
        var vState = SpeechRuns.GetOrCreateValue(aContext);
        if (vState.Asked)
        {
            return !vState.Down;
        }

        vState.Asked = true;
        await aChecker.LoadSavedAsync(aContext.Stop).ConfigureAwait(false);
        var vHealth = await aChecker.CheckAsync(aContext.Stop).ConfigureAwait(false);
        var vUntil = DateTime.UtcNow + SpeechLoadWait;
        while (vHealth.Reachable && !vHealth.Ready && DateTime.UtcNow < vUntil)
        {
            await Task.Delay(TimeSpan.FromSeconds(3), aContext.Stop).ConfigureAwait(false);
            vHealth = await aChecker.CheckAsync(aContext.Stop).ConfigureAwait(false);
        }

        if (!vHealth.Ready)
        {
            vState.Down = true;
            SaySpeechIsDown(aContext, aChecker, vHealth.Message);
        }

        return vHealth.Ready;
    }

    private Task SpeechWentDownAsync(Context aContext, SpeechCheckClient aChecker, SpeechCheckException aException)
    {
        var vState = SpeechRuns.GetOrCreateValue(aContext);
        if (!vState.Down)
        {
            vState.Down = true;
            SaySpeechIsDown(aContext, aChecker, aException.Message);
        }

        return Task.CompletedTask;
    }

    private void SaySpeechIsDown(Context aContext, SpeechCheckClient aChecker, string aReason)
    {
        objLogger.LogWarning("The speech check did not answer: {Reason}", aReason);
        aContext.VoiceProblems.Add($"{SpeechDownPrefix} at {aChecker.BaseUrl}, so voice lines and shots were not checked this time. Its address is on Hardware and Setup.");
    }

    private static string Clean(string aHeard) => aHeard.Replace('\r', ' ').Replace('\n', ' ').Trim();
}
