namespace TrStudio.Models.Contracts;

/// <summary>What a comparison is made of (REQ-FN-132 pictures, REQ-FN-133 video).</summary>
public static class ComparisonKinds
{
    /// <summary>Pictures from a description (text to image).</summary>
    public const string Pictures = "pictures";

    /// <summary>Clips from a description (text to video).</summary>
    public const string Video = "video";

    /// <summary>True for a kind the app knows.</summary>
    /// <param name="aKind">The kind.</param>
    public static bool IsKnown(string? aKind) => aKind is Pictures or Video;
}

/// <summary>A connected model a creator may tick on a compare screen.</summary>
public class ComparisonModelOption
{
    /// <summary>The registry id.</summary>
    public string ModelId { get; set; } = string.Empty;

    /// <summary>The name shown while choosing.</summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary>The prompt and the models a creator chose (used to ask the price and to start).</summary>
public class ComparisonRequest
{
    /// <summary>pictures or video.</summary>
    public string Kind { get; set; } = ComparisonKinds.Pictures;

    /// <summary>The one prompt.</summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>Two to four registry ids.</summary>
    public List<string> ModelIds { get; set; } = new();

    /// <summary>
    /// The total the creator saw and confirmed. Start sends nothing unless it equals the current total (REQ-FN-133).
    /// </summary>
    public decimal? ConfirmedTotalUsd { get; set; }
}

/// <summary>The price of a comparison, asked before anything is sent.</summary>
public class ComparisonQuote
{
    /// <summary>True when the comparison can be made.</summary>
    public bool Available { get; set; }

    /// <summary>The plain reason when it cannot.</summary>
    public string? Message { get; set; }

    /// <summary>The total price in US dollars.</summary>
    public decimal TotalUsd { get; set; }

    /// <summary>The price of each model.</summary>
    public List<ComparisonQuoteLine> Lines { get; set; } = new();
}

/// <summary>One model's price.</summary>
public class ComparisonQuoteLine
{
    /// <summary>The registry id.</summary>
    public string ModelId { get; set; } = string.Empty;

    /// <summary>The name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The price in US dollars.</summary>
    public decimal PriceUsd { get; set; }
}

/// <summary>One result of a comparison. Model, price and time are null until the comparison is revealed.</summary>
public class ComparisonSlotView
{
    /// <summary>The letter, A to D.</summary>
    public string Slot { get; set; } = string.Empty;

    /// <summary>Making, Done or Failed.</summary>
    public string State { get; set; } = "Making";

    /// <summary>The finished picture or clip, when there is one.</summary>
    public Guid? AssetId { get; set; }

    /// <summary>The job that made it.</summary>
    public Guid? JobId { get; set; }

    /// <summary>The provider's reason when it failed.</summary>
    public string? FailureMessage { get; set; }

    /// <summary>The rating 1 to 5, when given.</summary>
    public int? Rating { get; set; }

    /// <summary>Hidden (null) until revealed.</summary>
    public string? ModelId { get; set; }

    /// <summary>Hidden (null) until revealed.</summary>
    public string? ModelName { get; set; }

    /// <summary>Hidden (null) until revealed.</summary>
    public decimal? PriceUsd { get; set; }

    /// <summary>Hidden (null) until revealed: job start to finish, in milliseconds.</summary>
    public long? DurationMs { get; set; }
}

/// <summary>A comparison with its results.</summary>
public class ComparisonView
{
    /// <summary>The comparison.</summary>
    public Guid ComparisonId { get; set; }

    /// <summary>pictures or video.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The prompt.</summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>When it was made.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>The total quoted and confirmed.</summary>
    public decimal TotalUsd { get; set; }

    /// <summary>True once every result is rated: names, prices and times show.</summary>
    public bool Revealed { get; set; }

    /// <summary>True while any result is still being made.</summary>
    public bool Making { get; set; }

    /// <summary>The results, in the order A, B, C, D.</summary>
    public List<ComparisonSlotView> Slots { get; set; } = new();
}

/// <summary>A row of the Saved comparisons table.</summary>
public class ComparisonListItem
{
    /// <summary>The comparison.</summary>
    public Guid ComparisonId { get; set; }

    /// <summary>When it was made.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>The prompt.</summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>How many models.</summary>
    public int ModelCount { get; set; }

    /// <summary>The best-rated model, e.g. "Flux 2 Max (5)"; null until revealed.</summary>
    public string? Best { get; set; }
}

/// <summary>A rating for one result.</summary>
public class ComparisonRatingRequest
{
    /// <summary>1 to 5.</summary>
    public int Rating { get; set; }
}
