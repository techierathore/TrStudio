namespace TrStudio.Models.Contracts;

/// <summary>The files of one model, from a search result or a pasted address (REQ-UI-199, BRD-333).</summary>
public class ModelFilesResponse
{
    /// <summary>The model source the install is made from.</summary>
    public Guid SourceId { get; set; }

    /// <summary>The model's name.</summary>
    public string ModelName { get; set; } = string.Empty;

    /// <summary>Its model files; empty when it holds none.</summary>
    public List<FoundModelFile> Files { get; set; } = new();
}
