using TrStudio.Models.Enums;

namespace TrStudio.Models.Contracts;

/// <summary>A paid order that ended without a result here (REQ-NFR-007): it may have been charged, and only the user's click fetches it or places a new one.</summary>
public sealed record PaidOrderView
{
    /// <summary>The job.</summary>
    public Guid JobId { get; init; }

    /// <summary>What was to be made.</summary>
    public GenerationTaskType Task { get; init; }

    /// <summary>The model's name.</summary>
    public string Model { get; init; } = string.Empty;

    /// <summary>Who was asked, such as Venice.</summary>
    public string PaidTo { get; init; } = string.Empty;

    /// <summary>Whether the provider gave the order a number, so that the same order can be fetched.</summary>
    public bool CanFetchOrder { get; init; }

    /// <summary>The price it was ordered at, in US dollars.</summary>
    public decimal? PriceUsd { get; init; }

    /// <summary>The first words of the description, so that the user knows which one it is.</summary>
    public string Words { get; init; } = string.Empty;

    /// <summary>When it ended.</summary>
    public DateTime? EndedUtc { get; init; }
}
