using System.Globalization;

namespace TrStudio.Engine.Domain.Film.Clips;

/// <summary>
/// What one film shot can take (REQ-UI-191, BRD-312): its seconds, its frame counts, its sizes and how many pictures and voices go
/// into one clip. Episodes plans shots from these limits.
/// </summary>
/// <param name="Id">The value a run keeps for its talking shots.</param>
/// <param name="Name">The name of the way the shots are made.</param>
/// <param name="MinSeconds">The shortest clip it is meant for.</param>
/// <param name="MaxSeconds">The longest clip it takes.</param>
/// <param name="FramesPerSecond">Frames in one second.</param>
/// <param name="FrameBase">The frame counts are <c>FrameBase + FrameStep × n</c>.</param>
/// <param name="FrameStep">The step of the frame counts.</param>
/// <param name="MinFrames">The fewest frames a shot is made with.</param>
/// <param name="MaxFrames">The most frames a shot is made with.</param>
/// <param name="SizeStep">Width and height are multiples of this.</param>
/// <param name="MaxWidth">The widest picture.</param>
/// <param name="MaxHeight">The tallest picture.</param>
/// <param name="MaxPictures">The most pictures one clip takes.</param>
/// <param name="MaxVoices">The most voice clips one clip takes.</param>
/// <param name="MinVoiceSeconds">The shortest voice clip.</param>
/// <param name="MaxVoiceSeconds">The longest voice clip.</param>
/// <param name="Sizes">The sizes Episodes offers.</param>
public sealed record TalkingProgramLimits(
    string Id,
    string Name,
    double MinSeconds,
    double MaxSeconds,
    int FramesPerSecond,
    int FrameBase,
    int FrameStep,
    int MinFrames,
    int MaxFrames,
    int SizeStep,
    int MaxWidth,
    int MaxHeight,
    int MaxPictures,
    int MaxVoices,
    double MinVoiceSeconds,
    double MaxVoiceSeconds,
    IReadOnlyList<ClipSize> Sizes)
{
    /// <summary>The limits in one plain line.</summary>
    public string Text => string.Create(CultureInfo.InvariantCulture,
        $"{MinSeconds:0.#} to {MaxSeconds:0.#} seconds a clip · frames {FrameBase} + {FrameStep}n at {FramesPerSecond} a second · sizes in steps of {SizeStep} up to {MaxWidth} × {MaxHeight} · up to {MaxPictures} pictures and {MaxVoices} voices.");

    /// <summary>The longest shot in seconds (its most frames).</summary>
    public double MaxShotSeconds => (double)MaxFrames / FramesPerSecond;
}

/// <summary>The limits Episodes plans talking shots with.</summary>
public static class TalkingPrograms
{
    /// <summary>The most pictures and voices one clip takes.</summary>
    public const int MaxPeople = 4;

    /// <summary>Film shots in ComfyUI: the limits are the ones <see cref="ClipPlan"/> plans with, so the screen and the planner never disagree.</summary>
    public static readonly TalkingProgramLimits FilmShots = new(
        ClipPlan.TalkingChoice,
        "Film shots in ComfyUI",
        4.0,
        15.0,
        ClipPlan.FramesPerSecond,
        5,
        17,
        ClipPlan.MinFrames,
        ClipPlan.MaxFrames,
        32,
        768,
        1344,
        MaxPeople,
        MaxPeople,
        ClipPlan.MinVoiceSeconds,
        ClipPlan.MaxVoiceSeconds,
        ClipPlan.Sizes);
}
