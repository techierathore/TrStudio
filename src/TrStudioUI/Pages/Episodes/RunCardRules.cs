using System.Globalization;

namespace TrStudioUI.Pages.Episodes;

/// <summary>When the run card offers "Make this shot again" and "Make final" (BRD-298, BRD-299; REQ-UI-181, REQ-UI-182).</summary>
public static class RunCardRules
{
    /// <summary>REQ-UI-181: a shot can be made again only when it has a finished clip.</summary>
    /// <param name="aCalls">The run's calls: step key and outcome (set-aside calls carry a different step key).</param>
    /// <param name="aShotNumber">The shot.</param>
    /// <returns>True when the shot has a finished clip.</returns>
    public static bool ShotHasClip(IEnumerable<(string? StepKey, string? Outcome)> aCalls, int aShotNumber)
    {
        var vPrefix = string.Create(CultureInfo.InvariantCulture, $"clip:{aShotNumber}:");
        return aCalls.Any(aCall => aCall.StepKey?.StartsWith(vPrefix, StringComparison.Ordinal) == true && aCall.Outcome == "succeeded");
    }

    /// <summary>REQ-UI-182: Make final shows on a finished draft; a stopped final shows Carry on instead.</summary>
    /// <param name="aState">The run's state.</param>
    /// <param name="aSize">The size the shots were made at.</param>
    /// <param name="aFinalSize">The final size key.</param>
    /// <returns>True when the button shows.</returns>
    public static bool ShowMakeFinal(string? aState, string? aSize, string aFinalSize)
        => (aState == "Succeeded" && aSize != aFinalSize) || (aSize == aFinalSize && aState is "Stopped" or "Failed");
}
