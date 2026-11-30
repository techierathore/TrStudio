namespace TrStudio.Models.Contracts;

/// <summary>How much room the signed-in user's library takes on this Mac (<c>GET /api/v1/account/library-size</c>, REQ-UI-157).</summary>
public class LibrarySizeResponse
{
    /// <summary>The sum of the files under the user's library folder, in bytes.</summary>
    public long Bytes { get; set; }
}
