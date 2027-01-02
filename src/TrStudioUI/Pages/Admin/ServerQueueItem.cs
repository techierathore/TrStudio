namespace TrStudioUI.Pages.Admin;

/// <summary>One file of the queue to a ComfyUI server, as the page shows it.</summary>
public sealed class ServerQueueItem
{
    /// <summary>The download.</summary>
    public Guid InstallId { get; set; }

    /// <summary>The server.</summary>
    public Guid? ServerId { get; set; }

    /// <summary>Whether it is one of the public video files.</summary>
    public bool IsVideoFile { get; set; }

    /// <summary>Why it failed or is slow.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Whether its size is known.</summary>
    public bool HasTotal { get; set; }

    /// <summary>Its name at the source.</summary>
    public string ModelName { get; set; } = string.Empty;

    /// <summary>Its name on the screen.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>downloading, queued, paused, failed or completed.</summary>
    public string State { get; set; } = string.Empty;

    /// <summary>The state in words.</summary>
    public string StateLabel { get; set; } = string.Empty;

    /// <summary>The colour of the state.</summary>
    public string StateTone { get; set; } = string.Empty;

    /// <summary>0 to 100.</summary>
    public double Progress { get; set; }

    /// <summary>Whether a bar is drawn.</summary>
    public bool ShowProgress { get; set; }

    /// <summary>The size and the speed.</summary>
    public string SizeLabel { get; set; } = string.Empty;

    /// <summary>Where it goes.</summary>
    public string Destination { get; set; } = string.Empty;

    /// <summary>Whether the item is still downloading/queued/paused (counts toward the active badge).</summary>
    public bool IsActive => State is "downloading" or "queued" or "paused";
}
