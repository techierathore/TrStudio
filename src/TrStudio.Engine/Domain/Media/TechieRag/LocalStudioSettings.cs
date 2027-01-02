using System.Globalization;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>
/// Compares the settings of a request with the list a version gives for its task. A setting the version does not take is a problem, not something
/// that is quietly left out; one that was not given gets the version's own default (REQ-FN-191).
/// </summary>
internal static class LocalStudioSettings
{
    private sealed record Known(string Key, string Name, Func<StudioGenerationSettings, object?> Read, Action<StudioGenerationSettings, string> Write);

    private static readonly Known[] cKnown =
    [
        new(nameof(StudioGenerationSettings.Width), "width", static aSettings => aSettings.Width, static (aSettings, aText) => aSettings.Width = (int)Number(aText)),
        new(nameof(StudioGenerationSettings.Height), "height", static aSettings => aSettings.Height, static (aSettings, aText) => aSettings.Height = (int)Number(aText)),
        new(nameof(StudioGenerationSettings.Seconds), "length", static aSettings => aSettings.Seconds, static (aSettings, aText) => aSettings.Seconds = Number(aText)),
        new(nameof(StudioGenerationSettings.FramesPerSecond), "frames per second", static aSettings => aSettings.FramesPerSecond, static (aSettings, aText) => aSettings.FramesPerSecond = Number(aText)),
        new(nameof(StudioGenerationSettings.Steps), "steps", static aSettings => aSettings.Steps, static (aSettings, aText) => aSettings.Steps = (int)Number(aText)),
        new(nameof(StudioGenerationSettings.Guidance), "guidance", static aSettings => aSettings.Guidance, static (aSettings, aText) => aSettings.Guidance = Number(aText)),
        new(nameof(StudioGenerationSettings.Change), "amount of change", static aSettings => aSettings.Change, static (aSettings, aText) => aSettings.Change = Number(aText)),
        new(nameof(StudioGenerationSettings.NegativePrompt), "words for what must not be there", static aSettings => string.IsNullOrWhiteSpace(aSettings.NegativePrompt) ? null : aSettings.NegativePrompt, static (aSettings, aText) => aSettings.NegativePrompt = aText),
        new(nameof(StudioGenerationSettings.WithSound), "sound", static aSettings => aSettings.WithSound, static (aSettings, aText) => aSettings.WithSound = bool.Parse(aText)),
    ];

    /// <summary>Fills in the defaults and names every setting that does not fit.</summary>
    /// <param name="aSettings">The settings, changed in place.</param>
    /// <param name="aTask">What the version takes.</param>
    /// <param name="aName">The version's name.</param>
    /// <returns>The problems.</returns>
    public static IReadOnlyList<StudioError> Fill(StudioGenerationSettings aSettings, StudioModelTask aTask, string aName)
    {
        var vProblems = new List<StudioError>();
        foreach (var vKnown in cKnown)
        {
            var vSpec = Spec(aTask, vKnown.Key);
            if (vKnown.Read(aSettings) is { } vAsked)
            {
                // A silent result needs no setting when the version makes no sound at all.
                if (vSpec is null && !(vAsked is false && !aTask.MakesSound))
                {
                    vProblems.Add(NotTaken(aName, vKnown.Name));
                }
                else if (vSpec is not null && Outside(vSpec, vKnown.Name, vAsked) is { } vWrong)
                {
                    vProblems.Add(vWrong);
                }
            }
            else if (vSpec?.DefaultValue is { Length: > 0 } vDefault)
            {
                vKnown.Write(aSettings, vDefault);
            }
        }

        if (aSettings.Adapters.Count > 0)
        {
            var vSpec = Spec(aTask, nameof(StudioGenerationSettings.Adapters));
            if (vSpec is null)
            {
                vProblems.Add(NotTaken(aName, "adapters"));
            }
            else if (vSpec.Max is { } vMost && aSettings.Adapters.Count > vMost)
            {
                vProblems.Add(new StudioError(StudioErrorCode.InvalidRequest, $"{aName} takes at most {Text(vMost)} adapters at once."));
            }
        }

        foreach (var (vKey, vValue) in aSettings.Extra)
        {
            if (Spec(aTask, vKey) is not { } vSpec || Array.Exists(cKnown, aKnown => aKnown.Key.Equals(vKey, StringComparison.OrdinalIgnoreCase)))
            {
                vProblems.Add(NotTaken(aName, vKey));
            }
            else if (Outside(vSpec, vSpec.Label ?? vKey, vValue) is { } vWrong)
            {
                vProblems.Add(vWrong);
            }
        }

        foreach (var vSpec in aTask.Settings.Where(aSpec => aSpec.DefaultValue is { Length: > 0 } && !Array.Exists(cKnown, aKnown => aKnown.Key.Equals(aSpec.Key, StringComparison.OrdinalIgnoreCase))))
        {
            aSettings.Extra.TryAdd(vSpec.Key, vSpec.DefaultValue!);
        }

        return vProblems;
    }

    private static ModelParamSpec? Spec(StudioModelTask aTask, string aKey) => aTask.Settings.FirstOrDefault(aSpec => aSpec.Key.Equals(aKey, StringComparison.OrdinalIgnoreCase));

    private static StudioError NotTaken(string aName, string aSetting) => new(StudioErrorCode.InputNotSupported, $"{aName} does not take this setting: {aSetting}. Nothing was started.");

    private static StudioError? Outside(ModelParamSpec aSpec, string aName, object aValue)
    {
        var vText = Convert.ToString(aValue, CultureInfo.InvariantCulture) ?? string.Empty;
        if (aSpec.Values is { Length: > 0 } vValues && !vValues.Contains(vText, StringComparer.OrdinalIgnoreCase))
        {
            return new StudioError(StudioErrorCode.InvalidRequest, $"The {aName} must be one of these: {string.Join(", ", vValues)}.");
        }

        if (aSpec.Min is null && aSpec.Max is null)
        {
            return null;
        }

        if (!double.TryParse(vText, NumberStyles.Float, CultureInfo.InvariantCulture, out var vNumber) || !double.IsFinite(vNumber))
        {
            return new StudioError(StudioErrorCode.InvalidRequest, $"The {aName} must be a number.");
        }

        return vNumber < aSpec.Min ? new StudioError(StudioErrorCode.InvalidRequest, $"The {aName} must be at least {Text(aSpec.Min.Value)}.")
            : vNumber > aSpec.Max ? new StudioError(StudioErrorCode.InvalidRequest, $"The {aName} must be at most {Text(aSpec.Max.Value)}.") : null;
    }

    private static double Number(string aText) => double.Parse(aText, CultureInfo.InvariantCulture);

    private static string Text(double aNumber) => aNumber.ToString("0.##", CultureInfo.InvariantCulture);
}
