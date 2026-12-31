namespace TrStudio.Models.Contracts;

/// <summary>
/// Response body describing a generated asset for gallery/history listings.
/// </summary>
public class AssetResponse
{
    /// <summary>The asset identifier.</summary>
    public Guid AssetId { get; set; }

    /// <summary>The job that produced the asset.</summary>
    public Guid JobId { get; set; }

    /// <summary>The media kind: <c>image</c>, <c>video</c> or <c>audio</c>.</summary>
    public string Kind { get; set; } = "image";

    /// <summary>Storage path/key of the asset binary.</summary>
    public string StoragePath { get; set; } = string.Empty;

    /// <summary>Storage path/key of the thumbnail rendition, if generated.</summary>
    public string? ThumbnailPath { get; set; }

    /// <summary>Pixel width for visual assets, if known.</summary>
    public int? Width { get; set; }

    /// <summary>Pixel height for visual assets, if known.</summary>
    public int? Height { get; set; }

    /// <summary>The registry model id that generated the asset.</summary>
    public string ModelId { get; set; } = string.Empty;

    /// <summary>The project the asset belongs to, if any.</summary>
    public Guid? ProjectId { get; set; }

    /// <summary>The random seed used, for reproducibility.</summary>
    public long? SeedUsed { get; set; }

    /// <summary>UTC timestamp when the asset was persisted.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>The settings the asset was made with (prompt and params, as JSON), so a studio can reopen the run.</summary>
    public string ParamsJson { get; set; } = "{}";

    /// <summary>The provider kind that produced the asset (e.g. "Venice"), from the generation log; null when unknown.</summary>
    public string? ProviderKind { get; set; }

    /// <summary>The run's recorded price in US dollars, from the generation log; null for free or unknown runs.</summary>
    public decimal? ActualCost { get; set; }

    /// <summary>Where the price came from ("venice-quote" / "venice-list"); null for estimate-priced or free runs.</summary>
    public string? PriceSource { get; set; }

    /// <summary>The price shown before sending, from the generation log (BRD-269); null when none was shown.</summary>
    public decimal? PriceShownUsd { get; set; }

    /// <summary>When the request was sent (UTC), from the generation log (BRD-269).</summary>
    public DateTime? RequestSentUtc { get; set; }

    /// <summary>When the answer came (UTC), from the generation log (BRD-269).</summary>
    public DateTime? AnswerReceivedUtc { get; set; }

    /// <summary>The most memory the Mac used while a local ComfyUI call ran, in gigabytes; null for any other call.</summary>
    public decimal? PeakMemoryGb { get; set; }

    /// <summary>The time taken in milliseconds, from the generation log (BRD-269).</summary>
    public long? TimeTakenMs { get; set; }

    /// <summary>The provider's balance before the call in US dollars; null when the provider gives none (BRD-272).</summary>
    public decimal? BalanceBeforeUsd { get; set; }

    /// <summary>The provider's balance after the call in US dollars; null when the provider gives none (BRD-272).</summary>
    public decimal? BalanceAfterUsd { get; set; }

    /// <summary>The provider's own failure text for the run, when it failed (e.g. "Venice: ..."); null on success.</summary>
    public string? FailureMessage { get; set; }

    /// <summary>
    /// True when the asset carries a signed provenance manifest (the C2PA-style claim plus its
    /// signature, SAFE-04 / BRD-63) — shown as "C2PA signed" beside the run's parameters.
    /// </summary>
    public bool ProvenanceSigned { get; set; }

    /// <summary>The length in seconds of a clip, when the maker stored it (the multi-shot joiner does); null otherwise (REQ-UI-154).</summary>
    public double? DurationSeconds { get; set; }

    /// <summary>The stored file's size in bytes, when the file is on this computer; null otherwise (REQ-UI-154).</summary>
    public long? FileSizeBytes { get; set; }

    /// <summary>Reads the clip length a maker stored in the provenance JSON (<c>DurationSeconds</c>).</summary>
    /// <param name="aProvenanceJson">The asset's stored provenance JSON, or null.</param>
    /// <returns>The length in seconds, or null when absent, not positive or unreadable.</returns>
    public static double? ReadDurationSeconds(string? aProvenanceJson)
    {
        if (string.IsNullOrWhiteSpace(aProvenanceJson))
        {
            return null;
        }

        try
        {
            using var vDocument = System.Text.Json.JsonDocument.Parse(aProvenanceJson);
            var vRoot = vDocument.RootElement;
            return vRoot.ValueKind == System.Text.Json.JsonValueKind.Object
                && vRoot.TryGetProperty("DurationSeconds", out var vValue)
                && vValue.ValueKind == System.Text.Json.JsonValueKind.Number
                && vValue.TryGetDouble(out var vSeconds)
                && vSeconds > 0
                    ? vSeconds
                    : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>Whether a stored provenance manifest JSON carries a claim and a non-empty signature value.</summary>
    /// <param name="aProvenanceJson">The asset's stored provenance manifest JSON, or null.</param>
    /// <returns>True for a signed manifest; false when absent, unsigned or unreadable.</returns>
    public static bool IsSignedManifest(string? aProvenanceJson)
    {
        if (string.IsNullOrWhiteSpace(aProvenanceJson))
        {
            return false;
        }

        try
        {
            using var vDocument = System.Text.Json.JsonDocument.Parse(aProvenanceJson);
            var vRoot = vDocument.RootElement;
            return vRoot.ValueKind == System.Text.Json.JsonValueKind.Object
                && vRoot.TryGetProperty("claim", out _)
                && vRoot.TryGetProperty("signature", out var vSignature)
                && vSignature.ValueKind == System.Text.Json.JsonValueKind.Object
                && vSignature.TryGetProperty("value", out var vValue)
                && vValue.ValueKind == System.Text.Json.JsonValueKind.String
                && !string.IsNullOrWhiteSpace(vValue.GetString());
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }
}
