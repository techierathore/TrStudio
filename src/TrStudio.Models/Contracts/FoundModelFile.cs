namespace TrStudio.Models.Contracts;

/// <summary>One model file that can be installed (REQ-UI-199, BRD-333).</summary>
public class FoundModelFile
{
    /// <summary>The name the file is kept as.</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>The name shown: the file's path inside the model when it sits in a folder.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>The size in bytes, or null when the source does not say.</summary>
    public long? SizeBytes { get; set; }

    /// <summary>The address the file is downloaded from.</summary>
    public string DownloadUrl { get; set; } = string.Empty;

    /// <summary>The ComfyUI models folder suggested for this kind of file.</summary>
    public string Folder { get; set; } = "checkpoints";
}
