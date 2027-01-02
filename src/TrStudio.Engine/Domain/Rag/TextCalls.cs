using TechieRag;

namespace TrStudio.Engine.Domain.Rag;

/// <summary>How often a text model is asked (REQ-FN-203).</summary>
internal static class TextCalls
{
    /// <summary>
    /// A provider on the internet is asked once for one click: TechieRag's client would ask up to three times more when a call fails, and each may cost
    /// money. A model on the user's own machines keeps those tries.
    /// </summary>
    /// <param name="aBuilder">The client that is being built.</param>
    /// <param name="aEndpoint">The model's address.</param>
    public static void AskOnceOnline(TechieRagBuilder aBuilder, string aEndpoint)
    {
        var vIsOwn = Uri.TryCreate(aEndpoint, UriKind.Absolute, out var vAddress) && (vAddress.IsLoopback || TrStudio.Engine.Infrastructure.ComfyServers.HomeNetworkBlock.IsOnHomeNetwork(aEndpoint));
        if (!vIsOwn)
        {
            aBuilder.WithResilience(aTries => aTries.MaxRetries = 0);
        }
    }
}
