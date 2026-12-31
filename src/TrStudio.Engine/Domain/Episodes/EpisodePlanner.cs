using System.Globalization;
using System.Text;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>Horizontal (1920 by 1080, the default) or vertical (1080 by 1920) (BRD-262).</summary>
public static class EpisodeOrientation
{
    /// <summary>1920 by 1080, for a long video on the channel.</summary>
    public const string Horizontal = "horizontal";

    /// <summary>1080 by 1920, for phones.</summary>
    public const string Vertical = "vertical";

    /// <summary>1080 by 1080: a square episode (640 x 640 film shots, owner brief of 4 Dec 2026).</summary>
    public const string Square = "square";

    /// <summary>The finished video's width and height.</summary>
    /// <param name="aOrientation">horizontal or vertical.</param>
    /// <returns>The size in pixels.</returns>
    public static (int Width, int Height) Size(string? aOrientation) => Normalise(aOrientation) switch
    {
        Vertical => (1080, 1920),
        Square => (1080, 1080),
        _ => (1920, 1080)
    };

    /// <summary>The aspect the video model is asked for.</summary>
    /// <param name="aOrientation">horizontal or vertical.</param>
    /// <returns>16:9 or 9:16.</returns>
    public static string Aspect(string? aOrientation)
        => Normalise(aOrientation) switch { Vertical => "9:16", Square => "1:1", _ => "16:9" };

    /// <summary>The value kept: horizontal unless vertical is asked for.</summary>
    /// <param name="aOrientation">What was asked.</param>
    /// <returns>horizontal, vertical or square.</returns>
    public static string Normalise(string? aOrientation)
        => string.Equals(aOrientation, Vertical, StringComparison.OrdinalIgnoreCase) ? Vertical
            : string.Equals(aOrientation, Square, StringComparison.OrdinalIgnoreCase) ? Square
            : Horizontal;
}

/// <summary>One call to the video model: one or more shots in a row, each a timed section of one prompt.</summary>
public sealed class EpisodeTakePlan
{
    /// <summary>The take's place in the part, from 1.</summary>
    public int TakeIndex { get; init; }

    /// <summary>The shots in this take, in order.</summary>
    public IReadOnlyList<int> ShotNumbers { get; init; } = Array.Empty<int>();

    /// <summary>The seconds the shots add up to (the clip is cut to this length).</summary>
    public int Seconds { get; init; }

    /// <summary>The clip length asked of the model (one of the lengths it offers, at least <see cref="Seconds"/>).</summary>
    public int ModelSeconds { get; init; }

    /// <summary>The prompt in the multi-shot form: timed sections, each with its speech.</summary>
    public string Prompt { get; init; } = string.Empty;

    /// <summary>The characters in the take, in the order of their reference pictures (@Image1, @Image2…).</summary>
    public IReadOnlyList<string> Characters { get; init; } = Array.Empty<string>();
}

/// <summary>A line of text drawn over the picture for a stretch of the finished video.</summary>
/// <param name="StartSeconds">When it appears, from the start of the finished video.</param>
/// <param name="EndSeconds">When it goes.</param>
/// <param name="Text">The words.</param>
/// <param name="Kind">caption (a spoken line), onscreen (the script's on-screen text), or card (hook or closing line on black).</param>
public sealed record EpisodeOverlay(double StartSeconds, double EndSeconds, string Text, string Kind)
{
    /// <summary>
    /// Whether the text is on the picture of this moment. The picture at the end no longer has it, so at a change of scene, where one text
    /// ends as the next one starts, no picture carries both. Every joiner follows this rule.
    /// </summary>
    /// <param name="aSeconds">The picture's moment, from the start of the finished video.</param>
    /// <returns>True while the text shows.</returns>
    public bool ShowsAt(double aSeconds) => aSeconds >= StartSeconds && aSeconds < EndSeconds;
}

/// <summary>
/// Turns a part into calls to the video model (BRD-261): shots in a row are packed into one call of at
/// most <see cref="MaxTakeSeconds"/> seconds, written in the multi-shot form Venice's Wan 3.0 guide gives
/// (<c>0-4s: …</c>, <c>4-9s: …</c>), with each shot's Spoken line as that shot's speech
/// (<c>Meera says only: "…"</c>) so the clip comes back with voice. The packing picks the split whose
/// asked lengths add up to the fewest paid seconds. The plan is pure, so the same file always gives the
/// same calls, which is what lets a stopped run carry on without making a finished call twice (BRD-266).
/// </summary>
public static class EpisodePlanner
{
    /// <summary>The longest call: long enough to save calls, short enough to keep each shot sharp.</summary>
    public const int MaxTakeSeconds = 15;

    /// <summary>The clip lengths Wan 3.0 offers (Venice, Oct 2026).</summary>
    public static readonly IReadOnlyList<int> ModelLengths = new[] { 2, 5, 10, 15, 20, 25, 30 };

    /// <summary>How long the hook card shows at the start.</summary>
    public const double HookSeconds = 2.5;

    /// <summary>How long the closing card shows at the end.</summary>
    public const double ClosingSeconds = 3.5;

    /// <summary>How long at least the picture has no title between the hook and the closing line (owner findings of 31 Dec 2026, point 4).</summary>
    public const double TitleGapSeconds = 0.2;

    /// <summary>
    /// When the hook goes and when the closing line comes. A video too short for both in full gives each its share of the time, so the hook
    /// is gone before the closing line comes; a five-second video had both on the picture for a second.
    /// </summary>
    /// <param name="aTotal">The seconds of the finished video.</param>
    /// <param name="aHook">Whether there is a hook.</param>
    /// <param name="aClosing">Whether there is a closing line.</param>
    /// <returns>The hook's end and the closing line's start.</returns>
    public static (double HookEnd, double ClosingStart) TitleTimes(double aTotal, bool aHook, bool aClosing)
    {
        if (!aHook || !aClosing || aTotal >= HookSeconds + TitleGapSeconds + ClosingSeconds)
        {
            return (Math.Min(HookSeconds, aTotal), Math.Max(0, aTotal - ClosingSeconds));
        }

        var vGap = Math.Min(TitleGapSeconds, aTotal / 10);
        var vHookEnd = (aTotal - vGap) * HookSeconds / (HookSeconds + ClosingSeconds);
        return (vHookEnd, vHookEnd + vGap);
    }

    /// <summary>The shortest model length at least as long as the seconds asked (the longest when none is).</summary>
    /// <param name="aSeconds">The seconds needed.</param>
    /// <param name="aLengths">The lengths the model offers; Wan 3.0's when null.</param>
    /// <returns>The length to ask for.</returns>
    public static int ModelLengthFor(int aSeconds, IReadOnlyList<int>? aLengths = null)
    {
        var vLengths = aLengths is { Count: > 0 } ? aLengths : ModelLengths;
        foreach (var vLength in vLengths.OrderBy(aLength => aLength))
        {
            if (vLength >= aSeconds)
            {
                return vLength;
            }
        }

        return vLengths.Max();
    }

    /// <summary>Packs a part's shots into calls.</summary>
    /// <param name="aFile">The series (for the characters' order).</param>
    /// <param name="aPart">The part.</param>
    /// <param name="aStyle">Style words from the chosen look, or empty.</param>
    /// <param name="aOrientation">horizontal or vertical.</param>
    /// <param name="aMaxTakeSeconds">The longest call; <see cref="MaxTakeSeconds"/> by default.</param>
    /// <returns>The calls, in order.</returns>
    public static IReadOnlyList<EpisodeTakePlan> Plan(EpisodeScriptFile aFile, EpisodePartInfo aPart, string? aStyle, string? aOrientation, int aMaxTakeSeconds = MaxTakeSeconds)
    {
        var vShots = aPart.Shots.Where(aShot => aShot.Seconds > 0).ToList();
        var vGroups = Split(vShots.Select(aShot => aShot.Seconds).ToList(), aMaxTakeSeconds);
        var vTakes = new List<EpisodeTakePlan>();
        var vStart = 0;
        foreach (var vCount in vGroups)
        {
            var vGroup = vShots.Skip(vStart).Take(vCount).ToList();
            vStart += vCount;
            var vCharacters = vGroup.SelectMany(aShot => aShot.Characters)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(10)
                .ToList();
            var vSeconds = vGroup.Sum(aShot => aShot.Seconds);
            vTakes.Add(new EpisodeTakePlan
            {
                TakeIndex = vTakes.Count + 1,
                ShotNumbers = vGroup.Select(aShot => aShot.ShotNumber).ToList(),
                Seconds = vSeconds,
                ModelSeconds = ModelLengthFor(vSeconds),
                Characters = vCharacters,
                Prompt = Prompt(vGroup, vCharacters, aStyle, aOrientation)
            });
        }

        return vTakes;
    }

    /// <summary>
    /// The multi-shot prompt of one call: the look, who each reference picture is, then one timed section
    /// per shot with what is seen and the words said, and a closing line that keeps music and text out.
    /// </summary>
    /// <param name="aShots">The shots of the call.</param>
    /// <param name="aCharacters">The characters, in reference-picture order.</param>
    /// <param name="aStyle">Style words, or empty.</param>
    /// <param name="aOrientation">horizontal or vertical.</param>
    /// <returns>The prompt.</returns>
    public static string Prompt(IReadOnlyList<EpisodeShotInfo> aShots, IReadOnlyList<string> aCharacters, string? aStyle, string? aOrientation)
    {
        var vText = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(aStyle))
        {
            vText.Append("Look: ").Append(aStyle.Trim().TrimEnd('.')).Append(". ");
        }

        vText.Append(EpisodeOrientation.Normalise(aOrientation) == EpisodeOrientation.Vertical ? "Vertical 9:16 frame. " : "Wide 16:9 cinematic frame. ");
        if (aCharacters.Count > 0)
        {
            vText.Append(string.Join("; ", aCharacters.Select((aName, aIndex) => $"{aName} is the person in @Image{aIndex + 1}"))).Append('.');
        }

        vText.AppendLine();
        var vAt = 0;
        foreach (var vShot in aShots)
        {
            var vEnd = vAt + vShot.Seconds;
            vText.Append(vAt.ToString(CultureInfo.InvariantCulture)).Append('-').Append(vEnd.ToString(CultureInfo.InvariantCulture)).Append("s: ");
            vText.Append(ShotDirection.Direct(vShot).Description.TrimEnd('.')).Append(". ");
            vText.AppendLine(Speech(vShot));
            vAt = vEnd;
        }

        vText.Append("Natural voices and room sound only; no music, no subtitles, no text on screen.");
        return vText.ToString();
    }

    /// <summary>The speech of one shot: who says what, a narrator for a voice-over, or silence said plainly.</summary>
    /// <param name="aShot">The shot.</param>
    /// <returns>The sentence.</returns>
    public static string Speech(EpisodeShotInfo aShot)
    {
        var vWords = aShot.Spoken.Trim().Replace("\"", "'", StringComparison.Ordinal);
        if (vWords.Length == 0)
        {
            return "No one speaks.";
        }

        if (string.IsNullOrWhiteSpace(aShot.SpokenBy) || aShot.SpokenBy.Trim().Equals("voice-over", StringComparison.OrdinalIgnoreCase))
        {
            return $"A calm narrator's voice-over says only: \"{vWords}\"";
        }

        return $"{aShot.SpokenBy.Trim()} says only: \"{vWords}\"";
    }

    /// <summary>The overlay kind of the hook and the closing line: words drawn over the first and the last shot (BRD-291).</summary>
    public const string TitleKind = "title";

    /// <summary>
    /// What is drawn over the finished video: the hook over the start of the first shot and the closing line over the end of the
    /// last (BRD-291: never a black card, so the video starts and ends on a picture), each shot's on-screen text, and (when asked)
    /// each spoken line as a caption (BRD-263).
    /// </summary>
    /// <param name="aPart">The part.</param>
    /// <param name="aMadeShots">The shot numbers that are in the video (a skipped shot is not).</param>
    /// <param name="aCaptions">Whether spoken lines are drawn as captions.</param>
    /// <param name="aShotSeconds">Each shot's seconds when they differ from the script's (Local makes a shot as long as its speech); null for the script's.</param>
    /// <returns>The overlays, in time order.</returns>
    public static IReadOnlyList<EpisodeOverlay> Overlays(EpisodePartInfo aPart, IReadOnlySet<int> aMadeShots, bool aCaptions, IReadOnlyDictionary<int, double>? aShotSeconds = null)
    {
        var vOverlays = new List<EpisodeOverlay>();
        double vAt = 0;
        foreach (var vShot in aPart.Shots.Where(aShot => aShot.Seconds > 0 && aMadeShots.Contains(aShot.ShotNumber)))
        {
            var vEnd = vAt + (aShotSeconds is not null && aShotSeconds.TryGetValue(vShot.ShotNumber, out var vOwn) ? vOwn : vShot.Seconds);
            if (!string.IsNullOrWhiteSpace(vShot.OnScreenText))
            {
                vOverlays.Add(new EpisodeOverlay(vAt, vEnd, vShot.OnScreenText.Trim(), "onscreen"));
            }

            if (aCaptions && vShot.Spoken.Length > 0)
            {
                vOverlays.Add(new EpisodeOverlay(vAt, vEnd, vShot.Spoken.Trim(), "caption"));
            }

            vAt = vEnd;
        }

        if (vAt <= 0)
        {
            return vOverlays;
        }

        var (vHookEnd, vClosingStart) = TitleTimes(vAt, aPart.Hook.Length > 0, aPart.ClosingLine.Length > 0);
        if (aPart.Hook.Length > 0)
        {
            vOverlays.Insert(0, new EpisodeOverlay(0, vHookEnd, aPart.Hook, TitleKind));
        }

        if (aPart.ClosingLine.Length > 0)
        {
            vOverlays.Add(new EpisodeOverlay(vClosingStart, vAt, aPart.ClosingLine, TitleKind));
        }

        return vOverlays;
    }

    /// <summary>
    /// Splits shot lengths into groups in a row, each adding up to at most the longest call, so that the
    /// lengths asked of the model add up to the fewest seconds (fewest calls when equal). A shot longer than
    /// a call is a call of its own.
    /// </summary>
    /// <param name="aSeconds">Each shot's seconds, in order.</param>
    /// <param name="aMaxTakeSeconds">The longest call.</param>
    /// <returns>How many shots each call takes, in order.</returns>
    public static IReadOnlyList<int> Split(IReadOnlyList<int> aSeconds, int aMaxTakeSeconds = MaxTakeSeconds)
    {
        var vCount = aSeconds.Count;
        var vBest = new (int Paid, int Calls, int Previous)[vCount + 1];
        for (var vIndex = 1; vIndex <= vCount; vIndex++)
        {
            vBest[vIndex] = (int.MaxValue, int.MaxValue, -1);
            var vSum = 0;
            for (var vFrom = vIndex - 1; vFrom >= 0; vFrom--)
            {
                vSum += aSeconds[vFrom];
                if (vSum > aMaxTakeSeconds && vFrom < vIndex - 1)
                {
                    break;
                }

                var vBefore = vBest[vFrom];
                var vPaid = vBefore.Paid + ModelLengthFor(vSum);
                var vCalls = vBefore.Calls + 1;
                if (vPaid < vBest[vIndex].Paid || (vPaid == vBest[vIndex].Paid && vCalls < vBest[vIndex].Calls))
                {
                    vBest[vIndex] = (vPaid, vCalls, vFrom);
                }
            }
        }

        var vGroups = new List<int>();
        for (var vAt = vCount; vAt > 0; vAt = vBest[vAt].Previous)
        {
            vGroups.Add(vAt - vBest[vAt].Previous);
        }

        vGroups.Reverse();
        return vGroups;
    }
}
