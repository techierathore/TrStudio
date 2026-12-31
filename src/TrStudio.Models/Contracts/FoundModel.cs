namespace TrStudio.Models.Contracts;

/// <summary>One model a source's search found (REQ-UI-199, BRD-333).</summary>
public class FoundModel
{
    /// <summary>The source's own id for the model: <c>owner/name</c> on Hugging Face, a number on Civitai.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>The name shown.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>A short line about it (kind, downloads); may be empty.</summary>
    public string Detail { get; set; } = string.Empty;
}
