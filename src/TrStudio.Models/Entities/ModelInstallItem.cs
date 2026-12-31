namespace TrStudio.Models.Entities;

/// <summary>
/// A model download/install tracked by the model install service, including
/// progress, destination and licence information for the admin install screen.
/// </summary>
public class ModelInstallItem
{
    /// <summary>Unique install identifier.</summary>
    public Guid InstallId { get; set; }

    /// <summary>The model name/reference being installed.</summary>
    public string ModelName { get; set; } = string.Empty;

    /// <summary>The model source the install downloads from.</summary>
    public Guid SourceId { get; set; }

    /// <summary>Total download size in bytes, if known.</summary>
    public long? TotalBytes { get; set; }

    /// <summary>Bytes downloaded so far.</summary>
    public long DownloadedBytes { get; set; }

    /// <summary>Install state label (e.g. "queued", "downloading", "paused", "completed", "failed").</summary>
    public string State { get; set; } = string.Empty;

    /// <summary>Destination path or volume the model is installed to.</summary>
    public string Destination { get; set; } = string.Empty;

    /// <summary>Current download speed in bytes per second, if downloading.</summary>
    public double? SpeedBytesPerSec { get; set; }

    /// <summary>The model licence name shown before install (ADR-006), if known.</summary>
    public string? LicenseName { get; set; }

    /// <summary>Minimum GPU VRAM in gigabytes the model needs, if known.</summary>
    public int? MinVramGb { get; set; }

    /// <summary>The resolved download URL the install fetches from (needed to resume across restarts).</summary>
    public string DownloadUrl { get; set; } = string.Empty;

    /// <summary>Actionable error message when the install failed, if any.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>The ComfyUI server whose helper downloads the file (REQ-FN-166), or null for a download on this machine.</summary>
    public Guid? ServerId { get; set; }

    /// <summary>The server's name, shown in the queue.</summary>
    public string? ServerName { get; set; }

    /// <summary>The ComfyUI models folder the file goes into.</summary>
    public string? Folder { get; set; }

    /// <summary>The file name kept.</summary>
    public string? FileName { get; set; }

    /// <summary>The helper's own id for the download, to poll it.</summary>
    public string? HelperJobId { get; set; }

    /// <summary>UTC timestamp when the install was queued.</summary>
    public DateTime CreatedUtc { get; set; }
}
