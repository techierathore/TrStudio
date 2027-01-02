using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Models.Entities;
using TrStudio.Models.Enums;

namespace TrStudio.Engine.Domain.Jobs;

/// <summary>
/// Jobs that go to somebody who costs money (REQ-NFR-007). Once such an order has gone out, TrStudio never sends a second one by itself: it asks for the same
/// order again, or the job ends and the user decides. Models on this Mac keep their automatic tries.
/// </summary>
public static class PaidOrder
{
    /// <summary>Who is paid for a job of this model.</summary>
    /// <param name="aModel">The model.</param>
    /// <param name="aParamsJson">The job's parameters; they name the ComfyUI computer.</param>
    /// <param name="aServers">Tells a rented computer from one's own.</param>
    /// <param name="aStop">Cancels the call.</param>
    /// <returns>The name, such as Venice; null when the job costs nothing.</returns>
    public static async Task<string?> PayeeAsync(RegistryModel aModel, string? aParamsJson, IComfyServerResolver? aServers, CancellationToken aStop = default)
    {
        var (_, vKind) = aModel.ProviderKind == ProviderKind.ComfyUi ? await PhotoCharacterGuard.WhereAsync(aModel, aParamsJson, aServers, aStop).ConfigureAwait(false) : (false, aModel.ProviderKind);
        return vKind switch
        {
            ProviderKind.Venice => "Venice",
            ProviderKind.RunPod => "RunPod",
            ProviderKind.HeyGen => "HeyGen",
            ProviderKind.ClosedApi => "The online service",
            _ => null,
        };
    }

    /// <summary>The sentence for an order whose end is not known, or that ended without a result.</summary>
    /// <param name="aPayee">Who was asked.</param>
    public static string MayBeCharged(string aPayee) => $"{aPayee} may already have charged for this order.";

    /// <summary>A reason with that sentence behind it, once.</summary>
    /// <param name="aReason">Why the job ended.</param>
    /// <param name="aPayee">Who was asked.</param>
    public static string With(string aReason, string aPayee) =>
        aReason.Contains(MayBeCharged(aPayee), StringComparison.Ordinal) ? aReason : $"{aReason.TrimEnd().TrimEnd('.')}. {MayBeCharged(aPayee)}";

    /// <summary>Whether a request surely placed no order: it never reached the provider, or the provider refused it.</summary>
    /// <param name="aError">How the connection failed, if it did.</param>
    /// <param name="aStatus">The HTTP status of the answer, if there was one.</param>
    public static bool IsNotTaken(HttpRequestError? aError, int? aStatus) =>
        aError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError
        || aStatus is >= 400 and < 500 and not 408;
}

/// <summary>One look of the runner at a job.</summary>
public sealed class JobTurn
{
    /// <summary>The job was under way when the app closed, or its order is to be fetched: go on with it.</summary>
    public bool Resume { get; init; }

    /// <summary>The first look: a job that has ended meanwhile, at another copy of TrStudio, stays ended.</summary>
    public bool IsFirst { get; init; }

    /// <summary>No further try follows by itself.</summary>
    public bool IsLast { get; init; } = true;

    /// <summary>Another open copy of TrStudio works on the job; this one did nothing.</summary>
    public bool IsElsewhere { get; set; }
}

/// <summary>The job has ended and its failure is written; it is not tried again by itself.</summary>
/// <param name="aReason">Why.</param>
public sealed class JobEndedException(string aReason) : InvalidOperationException(aReason);

/// <summary>The order stands at the provider, or its result is here and not saved yet. The job goes on with that; nothing new is ordered.</summary>
/// <param name="aReason">What did not work this time.</param>
public sealed class NotHomeYetException(string aReason) : InvalidOperationException(aReason);

/// <summary>A provider that holds a result in memory until it is saved.</summary>
public interface IResultKeeper
{
    /// <summary>Whether the result of the job's present call has arrived and could not be saved yet. Each look at the status tries it again.</summary>
    /// <param name="aJobId">The job.</param>
    bool HasUnsaved(Guid aJobId);

    /// <summary>Whether the result of the job's present call has arrived at all, saved or not.</summary>
    /// <param name="aJobId">The job.</param>
    bool HasArrived(Guid aJobId);

    /// <summary>The job has ended: what is held in memory for it is let go.</summary>
    /// <param name="aJobId">The job.</param>
    void LetGo(Guid aJobId);
}
