namespace TrStudio.Models.Contracts;

/// <summary>A pasted model address to look at (<c>POST /api/v1/admin/sources/look</c>, REQ-UI-199).</summary>
public class ModelAddressRequest
{
    /// <summary>A model file's address, or a Hugging Face or Civitai model page.</summary>
    public string Address { get; set; } = string.Empty;

    /// <summary>The source picked on the screen; used when no saved source matches the address.</summary>
    public Guid? SourceId { get; set; }
}
