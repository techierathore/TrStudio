namespace TrStudio.Models.Contracts;

/// <summary>One graphics card RunPod offers for a computer (BRD-321): every value is read from RunPod's own list, none is written in the app.</summary>
public class RunPodCardView
{
    /// <summary>RunPod's id for the card, sent back on Start.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>The card's short name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The card's memory in GB.</summary>
    public int MemoryGb { get; set; }

    /// <summary>RunPod's price in US dollars an hour for one card on its secure cloud.</summary>
    public decimal PricePerHour { get; set; }

    /// <summary>How available RunPod says it is (HIGH, MEDIUM, LOW, NONE), or empty.</summary>
    public string Availability { get; set; } = string.Empty;

    /// <summary>The line shown in the pick: name, memory, price an hour and availability.</summary>
    public string Label { get; set; } = string.Empty;
}

/// <summary>The RunPod computer TrStudio started, as the card on RunPod &amp; Ops shows it (BRD-321).</summary>
public class RunPodComputerView
{
    /// <summary>RunPod's id for the computer.</summary>
    public string PodId { get; set; } = string.Empty;

    /// <summary>The card's name.</summary>
    public string CardName { get; set; } = string.Empty;

    /// <summary>Starting, Running, Stopping or Stopped.</summary>
    public string State { get; set; } = string.Empty;

    /// <summary>True once its ComfyUI answers TrStudio.</summary>
    public bool ComfyAnswers { get; set; }

    /// <summary>The price an hour RunPod charges for it (its <c>cost</c>).</summary>
    public decimal PricePerHour { get; set; }

    /// <summary>Seconds since it was started.</summary>
    public long RanSeconds { get; set; }

    /// <summary>What it has cost so far, in US dollars.</summary>
    public decimal CostSoFar { get; set; }

    /// <summary>The ComfyUI server row it appears as, once it answers.</summary>
    public Guid? ServerId { get; set; }

    /// <summary>When RunPod itself stops it if TrStudio does not first (idle minutes after the last use).</summary>
    public DateTime? StopsAtUtc { get; set; }

    /// <summary>Why it stopped, or what it is doing now, in plain words.</summary>
    public string Note { get; set; } = string.Empty;
}

/// <summary>Everything the RunPod computer card shows (BRD-321, BRD-323).</summary>
public class RunPodComputerOverview
{
    /// <summary>True when RunPod is connected: a key is saved and RunPod accepted it (BRD-329).</summary>
    public bool Configured { get; set; }

    /// <summary>A plain message: what is missing, or what RunPod answered.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>The account's balance in US dollars, as RunPod reports it.</summary>
    public decimal? Balance { get; set; }

    /// <summary>PREPAID or POSTPAID.</summary>
    public string BillingMode { get; set; } = string.Empty;

    /// <summary>What the account spends an hour right now, as RunPod reports it.</summary>
    public decimal? SpendRatePerHour { get; set; }

    /// <summary>The cards RunPod offers, cheapest first.</summary>
    public List<RunPodCardView> Cards { get; set; } = new();

    /// <summary>The minutes without use after which the computer is stopped.</summary>
    public int IdleMinutes { get; set; }

    /// <summary>The address form of a port on a RunPod computer, with {pod} and {port} in it, kept in settings.</summary>
    public string PortAddress { get; set; } = string.Empty;

    /// <summary>True when the key may not read RunPod's card list, so the cards come from the settings and the price shows once started.</summary>
    public bool CardsFromSettings { get; set; }

    /// <summary>The cards to try kept in settings (used only when RunPod's list cannot be read).</summary>
    public string FallbackCards { get; set; } = string.Empty;

    /// <summary>The ComfyUI image kept in settings (used only when RunPod's template list cannot be read).</summary>
    public string FallbackImage { get; set; } = string.Empty;

    /// <summary>The month's spend so far, in US dollars (the monthly cap counts the computer's time).</summary>
    public decimal MonthSpent { get; set; }

    /// <summary>The monthly cap in US dollars.</summary>
    public decimal MonthCap { get; set; }

    /// <summary>The computer, or null when none was started.</summary>
    public RunPodComputerView? Computer { get; set; }

    /// <summary>When every video model file failed: the time the computer stops by itself, or null when no stop waits.</summary>
    public DateTime? AllFailedStopAtUtc { get; set; }

    /// <summary>True when the owner pressed Keep running after every video model file failed.</summary>
    public bool AllFailedKept { get; set; }

    /// <summary>The money limit from the settings file (RunPod:MoneyLimitDollars) in US dollars; 0 when it is off.</summary>
    public decimal MoneyLimit { get; set; }

    /// <summary>How many video model files the running computer's ComfyUI holds.</summary>
    public int VideoFilesIn { get; set; }

    /// <summary>How many video model files there are in all.</summary>
    public int VideoFilesTotal { get; set; }

    /// <summary>True while a video model file waits or comes onto the running computer.</summary>
    public bool VideoFilesComing { get; set; }

    /// <summary>GB of the files the waiting shots' model needs that are not on the running computer yet (REQ-UI-208); all of them before Start.</summary>
    public double VideoGbToCome { get; set; }

    /// <summary>The slowest download speed seen so far, MB a second (settings file RunPod:SlowestDownloadMBps, lowered by what the app sees).</summary>
    public double SlowestMbps { get; set; }
}

/// <summary>Start a RunPod computer on a card.</summary>
public class RunPodStartRequest
{
    /// <summary>RunPod's id for the card.</summary>
    public string CardId { get; set; } = string.Empty;
}

/// <summary>The RunPod computer's settings kept by TrStudio.</summary>
public class RunPodComputerSettingsRequest
{
    /// <summary>Minutes without use after which the computer is stopped (1 to 240).</summary>
    public int IdleMinutes { get; set; }

    /// <summary>The address form of a port on a RunPod computer, with {pod} and {port} in it; null keeps what is saved.</summary>
    public string? PortAddress { get; set; }

    /// <summary>
    /// The cards to try, by RunPod's id, comma-separated, used only when the key may not read RunPod's card list (catalog:read); null keeps
    /// what is saved.
    /// </summary>
    public string? FallbackCards { get; set; }

    /// <summary>The ComfyUI image used only when the key may not read RunPod's template list; null keeps what is saved.</summary>
    public string? FallbackImage { get; set; }
}

/// <summary>The result of an action on the RunPod computer.</summary>
public class RunPodComputerActionResult
{
    /// <summary>True when the action was done.</summary>
    public bool Done { get; set; }

    /// <summary>A plain message.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>The computer after the action, or null.</summary>
    public RunPodComputerView? Computer { get; set; }
}

/// <summary>What RunPod says about the whole account (BRD-326): the proof after a test run that nothing runs or bills.</summary>
public class RunPodAccountCheck
{
    /// <summary>True when RunPod answered.</summary>
    public bool Read { get; set; }

    /// <summary>The balance in US dollars.</summary>
    public decimal? Balance { get; set; }

    /// <summary>What the account spends an hour now; 0 when nothing runs or bills.</summary>
    public decimal? SpendRatePerHour { get; set; }

    /// <summary>How many storage volumes the account keeps (they bill while kept), or null when the key may not read them.</summary>
    public int? Volumes { get; set; }

    /// <summary>Every pod in the account, by id and state.</summary>
    public List<string> Pods { get; set; } = new();

    /// <summary>When RunPod was read.</summary>
    public DateTime CheckedUtc { get; set; }

    /// <summary>A plain message.</summary>
    public string Message { get; set; } = string.Empty;
}
