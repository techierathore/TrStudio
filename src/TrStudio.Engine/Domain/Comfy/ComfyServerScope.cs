using TrStudio.Engine.Infrastructure.ComfyServers;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>
/// One ComfyUI server as a call needs it (REQ-FN-165, ADR-054): its name, the ComfyUI address the owner typed and, when it has
/// one, the TrStudio helper's address and key. Nothing here is written in the code; every value comes from the saved list.
/// </summary>
/// <param name="ServerId">The server's id.</param>
/// <param name="Name">The name shown in pickers and on run cards.</param>
/// <param name="Address">The ComfyUI address.</param>
/// <param name="HelperAddress">The helper's address, or empty.</param>
/// <param name="HelperKey">The helper's key (plain, only in memory), or empty.</param>
/// <param name="Password">The password its ComfyUI asks for (a RunPod computer, BRD-326), plain and only in memory, or empty.</param>
/// <param name="RunPodPodId">The RunPod computer it is (BRD-322), or empty.</param>
public sealed record ComfyServerContext(Guid ServerId, string Name, string Address, string HelperAddress, string HelperKey, string Password = "", string RunPodPodId = "")
{
    /// <summary>True when the server is a RunPod computer.</summary>
    public bool IsRunPod => RunPodPodId.Length > 0;

    /// <summary>True when the server and its helper are machines of the user: this Mac or the home network. One on the internet is not, rented or not.</summary>
    public bool IsOwn => !IsRunPod && HomeNetworkBlock.IsOwnMachine(Address) && (!HasHelper || HomeNetworkBlock.IsOwnMachine(HelperAddress));

    /// <summary>True when the server has a helper address and a key.</summary>
    public bool HasHelper => HelperAddress.Length > 0 && HelperKey.Length > 0;
}

/// <summary>
/// The server a call goes to, carried along the call (an ambient value, not a global): a studio job, an import or an episode run
/// enters the scope of its server, and every ComfyUI call, the film shots, the Local voice and the speech check made inside it use
/// that server. With no scope, calls use the single address in <see cref="ComfyUiOptions"/> (the default server, loaded at start).
/// </summary>
public static class ComfyServerScope
{
    private static readonly AsyncLocal<ComfyServerContext?> cCurrent = new();

    /// <summary>The server of the call in progress, or null.</summary>
    public static ComfyServerContext? Current => cCurrent.Value;

    /// <summary>Enters a server's scope until the returned value is disposed.</summary>
    /// <param name="aServer">The server, or null to leave the scope empty.</param>
    /// <returns>The value that restores the earlier scope.</returns>
    public static IDisposable Enter(ComfyServerContext? aServer)
    {
        var vBefore = cCurrent.Value;
        cCurrent.Value = aServer;
        return new Restore(vBefore);
    }

    private sealed class Restore : IDisposable
    {
        private readonly ComfyServerContext? objBefore;

        public Restore(ComfyServerContext? aBefore) => objBefore = aBefore;

        public void Dispose() => cCurrent.Value = objBefore;
    }
}

/// <summary>Finds a server by id for a call, and makes the call's scope (REQ-FN-165).</summary>
public interface IComfyServerResolver
{
    /// <summary>The server with that id; the default server when the id is null; null when there is none.</summary>
    /// <param name="aServerId">The id, or null for the default.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The server as a call needs it, or null.</returns>
    Task<ComfyServerContext?> ResolveAsync(Guid? aServerId, CancellationToken aCancellationToken = default);
}
