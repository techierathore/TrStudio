using System.Globalization;
using System.Text.Json;
using TrStudio.Models.Contracts;

namespace TrStudioUI.Services;

/// <summary>
/// A library clip's length and shape, as Video studio's timeline shows them (Codex review of 30 Dec 2026, finding 4). The length is the
/// clip's measured one when the library has it; otherwise the length it was asked for, under either name a maker writes ("durationSeconds"
/// for ComfyUI and paid models, "seconds" for TechieRag). The shape is the clip's own size, made small (480 by 864 is 5:9); a clip with no
/// size keeps the shape its maker wrote.
/// </summary>
public static class ClipFacts
{
    /// <summary>Seconds as the timeline writes them: whole seconds, or one decimal for a half second.</summary>
    /// <param name="aSeconds">The seconds.</param>
    /// <returns>The text.</returns>
    public static string Text(double aSeconds) =>
        Math.Abs(aSeconds - Math.Round(aSeconds)) < 0.1
            ? Math.Round(aSeconds).ToString("0", CultureInfo.InvariantCulture)
            : aSeconds.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>A size as its smallest shape, such as 5:9 for 480 by 864.</summary>
    /// <param name="aWidth">The width.</param>
    /// <param name="aHeight">The height.</param>
    /// <returns>The shape.</returns>
    public static string Aspect(int aWidth, int aHeight)
    {
        static int Gcd(int aA, int aB) => aB == 0 ? aA : Gcd(aB, aA % aB);
        var vGcd = Gcd(aWidth, aHeight);
        return vGcd > 0 ? $"{aWidth / vGcd}:{aHeight / vGcd}" : "16:9";
    }

    /// <summary>The clip's seconds and shape.</summary>
    /// <param name="aAsset">The library clip.</param>
    /// <returns>The seconds (at least one) and the shape.</returns>
    public static (double Seconds, string Aspect) Read(AssetResponse aAsset)
    {
        using var vDoc = JsonDocument.Parse(string.IsNullOrWhiteSpace(aAsset.ParamsJson) ? "{}" : aAsset.ParamsJson);
        var vRoot = vDoc.RootElement;
        double? Number(string aName) =>
            vRoot.ValueKind == JsonValueKind.Object && vRoot.TryGetProperty(aName, out var vValue) && vValue.ValueKind == JsonValueKind.Number
                && vValue.TryGetDouble(out var vNumber) && vNumber > 0
                ? vNumber
                : null;
        var vSeconds = aAsset.DurationSeconds is > 0 ? aAsset.DurationSeconds.Value : Number("durationSeconds") ?? Number("seconds") ?? 1;
        var vWidth = aAsset.Width is > 0 ? aAsset.Width : (int?)Number("width");
        var vHeight = aAsset.Height is > 0 ? aAsset.Height : (int?)Number("height");
        string vAspect;
        if (vWidth is { } vW && vHeight is { } vH)
        {
            vAspect = Aspect(vW, vH);
        }
        else
        {
            vAspect = vRoot.ValueKind == JsonValueKind.Object && vRoot.TryGetProperty("aspectRatio", out var vAsp) && vAsp.ValueKind == JsonValueKind.String
                ? vAsp.GetString() ?? "16:9"
                : "16:9";
        }

        return (Math.Max(1, vSeconds), vAspect);
    }
}
