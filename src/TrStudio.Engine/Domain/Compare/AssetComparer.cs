using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;

namespace TrStudio.Engine.Domain.Compare;

/// <summary>
/// Pure comparison logic for the side-by-side asset comparison feature (REQ-FN-065/BRD-49): given a
/// set of assets and their generation-parameters JSON, it flattens each params blob to string
/// values and computes which parameter keys differ across the set. Kept dependency-free so the diff
/// invariant is unit-tested without a database.
/// </summary>
public static class AssetComparer
{
    /// <summary>
    /// Builds the comparison result for the supplied assets, flagging the parameter keys whose
    /// values are not identical across every asset.
    /// </summary>
    /// <param name="aAssets">The assets to compare, each paired with its raw parameters JSON.</param>
    /// <returns>The comparison response with per-asset params and the differing-key breakdown.</returns>
    public static CompareResponse Compare(IReadOnlyList<(AssetResponse Asset, string? ParamsJson)> aAssets)
    {
        var vResponse = new CompareResponse();
        var vParsed = new List<(AssetResponse Asset, Dictionary<string, string> Params)>();

        foreach (var (vAsset, vParamsJson) in aAssets)
        {
            var vParams = Flatten(vParamsJson);
            vParsed.Add((vAsset, vParams));
            vResponse.Assets.Add(new CompareAssetEntry { Asset = vAsset, Params = vParams });
        }

        // The union of every asset's parameter keys — any key present on at least one asset.
        var vAllKeys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (_, vParams) in vParsed)
        {
            foreach (var vKey in vParams.Keys)
            {
                vAllKeys.Add(vKey);
            }
        }

        foreach (var vKey in vAllKeys)
        {
            var vByAsset = new Dictionary<string, string>();
            string? vFirst = null;
            var vDiffers = false;
            var vSeenFirst = false;

            foreach (var (vAsset, vParams) in vParsed)
            {
                var vValue = vParams.TryGetValue(vKey, out var vRaw) ? vRaw : string.Empty;
                vByAsset[vAsset.AssetId.ToString()] = vValue;

                if (!vSeenFirst)
                {
                    vFirst = vValue;
                    vSeenFirst = true;
                }
                else if (!string.Equals(vFirst, vValue, StringComparison.Ordinal))
                {
                    vDiffers = true;
                }
            }

            if (vDiffers)
            {
                vResponse.DifferingKeys.Add(vKey);
                vResponse.DiffByKey[vKey] = vByAsset;
            }
        }

        return vResponse;
    }

    /// <summary>The words of a request or a result, as a row of the side-by-side table.</summary>
    public const string WordsKey = "Prompt";

    private static readonly (string Key, string Label, string[] OldKeys)[] Known =
    [
        (WordsKey, "Words", ["prompt", "text", "script"]),
        ("References", "Pictures and clips given", ["references", "referenceAssetIds", "sourceImage", "sourceAssetId"]),
        ("Seed", "Seed", ["seed"]),
        ("Width", "Width", ["width"]),
        ("Height", "Height", ["height"]),
        ("Seconds", "Length in seconds", ["seconds", "durationSeconds", "duration"]),
        ("FramesPerSecond", "Frames in a second", ["framesPerSecond", "fps", "frameRate"]),
        ("WithSound", "Sound", ["withSound", "sound", "audio"]),
        ("Steps", "Steps", ["steps"]),
        ("Guidance", "Guidance", ["guidance", "cfg", "cfgScale", "guidanceScale"]),
        ("Change", "How much may change", ["change", "strength", "denoise"]),
        ("NegativePrompt", "Must not be in it", ["negativePrompt"]),
        ("Adapters", "Adapters", ["adapters", "loras"]),
    ];

    /// <summary>
    /// Puts the frozen inputs and the settings two versions would use side by side (BRD-383). A row that nobody asked for or uses is left out.
    /// </summary>
    /// <param name="aAsked">The frozen request.</param>
    /// <param name="aA">What side A takes and uses, and why it differs from what was asked.</param>
    /// <param name="aB">The same of side B.</param>
    /// <returns>The rows, inputs first.</returns>
    public static IReadOnlyList<ComparedSetting> SideBySide(LocalComparisonRequest aAsked, (LocalSidePlan Plan, IReadOnlyList<StudioSettingDifference> Why) aA, (LocalSidePlan Plan, IReadOnlyList<StudioSettingDifference> Why) aB)
    {
        var vAsked = Values(aAsked, aAsked.Settings, true);
        var vA = Values(aAsked, aA.Plan.EffectiveSettings, aA.Plan.TakesSeed);
        var vB = Values(aAsked, aB.Plan.EffectiveSettings, aB.Plan.TakesSeed);
        return Rows(vAsked, vA, vB, aKey =>
        {
            var vLines = new[] { (LocalSides.A, aA), (LocalSides.B, aB) }
                .Select(aSide => (Side: aSide.Item1, Line: aSide.Item2.Why.FirstOrDefault(aWhy => string.Equals(aWhy.Key, aKey, StringComparison.OrdinalIgnoreCase))?.Line
                    ?? (aKey == "Seed" && aAsked.Seed is not null && !aSide.Item2.Plan.TakesSeed ? "This version takes no seed." : null)))
                .Where(aSide => aSide.Line is not null).Select(aSide => $"{aSide.Side}: {aSide.Line}").ToArray();
            return vLines.Length == 0 ? null : string.Join(" ", vLines);
        });
    }

    /// <summary>
    /// Puts the settings that were really used side by side, from what the finished jobs say. A row says so when a side did not use what was shown
    /// before the start.
    /// </summary>
    /// <param name="aAsked">The frozen request.</param>
    /// <param name="aShown">The rows that were shown before the start.</param>
    /// <param name="aA">The finished job of side A; null when it has no result.</param>
    /// <param name="aB">The finished job of side B; null when it has no result.</param>
    /// <returns>The rows; empty when neither side has a result.</returns>
    public static IReadOnlyList<ComparedSetting> Used(LocalComparisonRequest aAsked, IReadOnlyList<ComparedSetting> aShown, StudioGenerationJob? aA, StudioGenerationJob? aB)
    {
        Dictionary<string, string> Of(StudioGenerationJob? aJob) => aJob is null ? [] : Values(aAsked with { Seed = aJob.SeedUsed }, aJob.EffectiveSettings, aJob.SeedUsed is not null);
        if (aA is null && aB is null)
        {
            return [];
        }

        return Rows(Values(aAsked, aAsked.Settings, true), Of(aA), Of(aB), _ => null).Select(aRow =>
        {
            var vShown = aShown.FirstOrDefault(aOld => aOld.Key == aRow.Key);
            var vChanged = new[] { aA is not null && aRow.A != vShown?.A ? LocalSides.A : null, aB is not null && aRow.B != vShown?.B ? LocalSides.B : null }.OfType<string>().ToArray();
            return aRow with
            {
                Differs = aA is not null && aB is not null && aRow.Differs,
                Line = vChanged.Length == 0 ? vShown?.Line : $"{string.Join(" and ", vChanged)} did not use what was shown before the start.",
            };
        }).ToArray();
    }

    /// <summary>Puts what is kept with two saved results side by side. A value that was not kept is null.</summary>
    /// <param name="aA">What is kept with the result of side A.</param>
    /// <param name="aB">What is kept with the result of side B.</param>
    /// <returns>The rows, inputs first.</returns>
    public static IReadOnlyList<ComparedSetting> SideBySide(Dictionary<string, string> aA, Dictionary<string, string> aB) => Rows([], aA, aB, _ => null);

    /// <summary>The inputs that two saved results do not share. Words that were not kept count, because nobody can say that they are the same.</summary>
    /// <param name="aRows">The rows of the two results.</param>
    /// <returns>Their names on the screen.</returns>
    public static IReadOnlyList<string> Mismatches(IReadOnlyList<ComparedSetting> aRows) =>
        Known.Where(aInput => aRows.FirstOrDefault(aRow => aRow.Key == aInput.Key) is { } vRow
                ? vRow.Differs || (aInput.Key == WordsKey && vRow.A is null)
                : aInput.Key == WordsKey)
            .Select(aInput => aInput.Label).ToArray();

    private static IReadOnlyList<ComparedSetting> Rows(Dictionary<string, string> aAsked, Dictionary<string, string> aA, Dictionary<string, string> aB, Func<string, string?> aLine)
    {
        var vOther = aAsked.Keys.Concat(aA.Keys).Concat(aB.Keys).Except(Known.Select(aRow => aRow.Key)).Distinct().Order(StringComparer.OrdinalIgnoreCase).Select(aKey => (Key: aKey, Label: Humanize(aKey)));
        return Known.Select(aRow => (aRow.Key, aRow.Label)).Concat(vOther)
            .Select(aRow => new ComparedSetting(aRow.Key, aRow.Label, aAsked.GetValueOrDefault(aRow.Key), aA.GetValueOrDefault(aRow.Key), aB.GetValueOrDefault(aRow.Key),
                !string.Equals(aA.GetValueOrDefault(aRow.Key), aB.GetValueOrDefault(aRow.Key), StringComparison.Ordinal), aLine(aRow.Key)))
            .Where(aRow => aRow.Asked is not null || aRow.A is not null || aRow.B is not null).ToArray();
    }

    /// <summary>The inputs and settings of a side by the key of their row; what is not used is not in it.</summary>
    /// <param name="aInputs">The frozen inputs.</param>
    /// <param name="aSettings">The settings that are used.</param>
    /// <param name="aTakesSeed">Whether the seed is used.</param>
    public static Dictionary<string, string> Values(LocalComparisonRequest aInputs, StudioGenerationSettings aSettings, bool aTakesSeed)
    {
        var vValues = new Dictionary<string, string>(StringComparer.Ordinal);
        void Set(string aKey, string? aValue)
        {
            if (!string.IsNullOrEmpty(aValue))
            {
                vValues[aKey] = aValue;
            }
        }

        Set(WordsKey, aInputs.Prompt);
        Set("References", string.Join(", ", aInputs.References.Select(aReference => $"{Humanize(aReference.Role.ToString())} {aReference.AssetId.ToString()[..8]}")));
        Set("Seed", aTakesSeed ? Text(aInputs.Seed) : null);
        Set("Width", Text(aSettings.Width));
        Set("Height", Text(aSettings.Height));
        Set("Seconds", Text(aSettings.Seconds));
        Set("FramesPerSecond", Text(aSettings.FramesPerSecond));
        Set("WithSound", aSettings.WithSound switch { true => "On", false => "Off", null => null });
        Set("Steps", Text(aSettings.Steps));
        Set("Guidance", Text(aSettings.Guidance));
        Set("Change", Text(aSettings.Change));
        Set("NegativePrompt", aSettings.NegativePrompt);
        Set("Adapters", string.Join(", ", aSettings.Adapters.Select(aAdapter => $"{aAdapter.VersionId} at {Text(aAdapter.Strength)}")));
        foreach (var (vKey, vValue) in aSettings.Extra)
        {
            Set(vKey, vValue);
        }

        return vValues;
    }

    /// <summary>What a saved result says about how it was made, by the key of its row.</summary>
    /// <param name="aAsset">The result.</param>
    public static Dictionary<string, string> Values(GeneratedAsset aAsset)
    {
        var vValues = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (vKey, vValue) in Flatten(aAsset.ParamsJson).Where(aPair => aPair.Value.Length > 0 && !string.Equals(aPair.Key, "title", StringComparison.OrdinalIgnoreCase)))
        {
            var vKnown = Known.FirstOrDefault(aRow => aRow.OldKeys.Contains(vKey, StringComparer.OrdinalIgnoreCase)).Key;
            vValues.TryAdd(vKnown ?? vKey, vValue);
        }

        if (aAsset.SeedUsed is not null)
        {
            vValues["Seed"] = Text(aAsset.SeedUsed)!;
        }

        return vValues;
    }

    private static string? Text(IFormattable? aValue) => aValue?.ToString(null, CultureInfo.InvariantCulture);

    /// <summary>A stored key as a row label: "durationSeconds" becomes "Duration seconds".</summary>
    private static string Humanize(string aKey)
    {
        var vWords = Regex.Replace(aKey, "(?<=[a-z0-9])(?=[A-Z])", " ").Replace('_', ' ').ToLowerInvariant();
        return vWords.Length == 0 ? aKey : $"{char.ToUpperInvariant(vWords[0])}{vWords[1..]}";
    }

    /// <summary>
    /// Flattens a top-level JSON object into string values (arrays/objects rendered as their raw
    /// JSON) so heterogeneous parameter blobs can be diffed uniformly. Non-object or invalid JSON
    /// yields an empty map.
    /// </summary>
    private static Dictionary<string, string> Flatten(string? aParamsJson)
    {
        var vResult = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(aParamsJson))
        {
            return vResult;
        }

        JsonDocument vDocument;
        try
        {
            vDocument = JsonDocument.Parse(aParamsJson);
        }
        catch (JsonException)
        {
            return vResult;
        }

        using (vDocument)
        {
            if (vDocument.RootElement.ValueKind != JsonValueKind.Object)
            {
                return vResult;
            }

            foreach (var vProperty in vDocument.RootElement.EnumerateObject())
            {
                vResult[vProperty.Name] = vProperty.Value.ValueKind switch
                {
                    JsonValueKind.String => vProperty.Value.GetString() ?? string.Empty,
                    JsonValueKind.Null => string.Empty,
                    _ => vProperty.Value.GetRawText()
                };
            }
        }

        return vResult;
    }
}
