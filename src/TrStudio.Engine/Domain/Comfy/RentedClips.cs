using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Domain.Comfy;

/// <summary>
/// What only the engine may add to a rented clip: the first picture (an asset of the user's own, drawn on this Mac) and the clip's length
/// and shape. It is not part of <see cref="RentedVideoRequest"/>, so a client still cannot send a picture.
/// </summary>
public sealed record RentedShot(Guid FirstPictureAssetId, int Frames, int Width, int Height, bool Cartoon = true);

/// <summary>The one way a clip is made on the rented RunPod computer: Video Studio's and Cartoon reels' (BRD-356).</summary>
public class RentedClips(IComfyServerStore aStore, RunPodComputerService aComputers, IComfyTestRunService aRuns)
{
    /// <summary>Said when no rented computer runs (BRD-357).</summary>
    public const string NoComputer = "No rented computer is running. Open RunPod & Ops and press Start, then press Make cartoon again.";

    /// <summary>Said when the rented computer lacks MiniMax H3 (BRD-357).</summary>
    public const string NoModels = "The rented computer does not have MiniMax H3 yet. Open Model Library and press Install video models, then press Make cartoon again.";

    /// <summary>How often a run is asked whether it has ended.</summary>
    public TimeSpan Look { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Checks the computer and starts the clip; a refusal comes back as a failed run with a plain line.</summary>
    public virtual async Task<ComfyTestRunState> StartAsync(RentedVideoRequest aRequest, string aUserId, RentedShot? aShot, CancellationToken aStop)
    {
        var vView = (await aStore.ListAsync(aStop).ConfigureAwait(false)).FirstOrDefault(aServer => aServer.ServerId == aRequest.ServerId);
        // A shot brings its own first picture, so it needs the H3 files and not the start-picture model.
        if (vView is null || !(aShot is null ? RentedVideoModels.Available(vView).Contains(aRequest.Model) : aRequest.Model == "h3" && RentedVideoModels.HasH3(vView)))
        {
            return Failed("Install the complete video model and start-picture model on this computer in Model Library.");
        }

        var vServer = await aStore.ResolveAsync(aRequest.ServerId, aStop).ConfigureAwait(false);
        if (vServer is not { IsRunPod: true, Password.Length: > 0 } || vServer.RunPodPodId != vView.RunPodPodId
            || !await aComputers.IsRunningAsync(vServer.RunPodPodId, aStop).ConfigureAwait(false))
        {
            return Failed("This RunPod computer is no longer running. Check RunPod & Ops.");
        }

        ComfyTestRunRequest vWorkflow;
        try
        {
            vWorkflow = Workflow(aRequest, aShot, vServer);
        }
        catch (ArgumentException vProblem)
        {
            return Failed(vProblem.Message);
        }

        using var vScope = ComfyServerScope.Enter(vServer);
        return await aRuns.StartAsync(vWorkflow, aUserId, aStop).ConfigureAwait(false);

        static ComfyTestRunState Failed(string aReason) => new() { State = "failed", Error = aReason };
    }

    /// <summary>
    /// The run sent to the rented computer: the graph, and the job's values naming that computer, so a run the app re-attaches to after a
    /// restart is asked of the rented computer and not of this Mac (found 23 Dec 2026 while checking every field of an H3 shot).
    /// </summary>
    /// <param name="aRequest">The clip asked for.</param>
    /// <param name="aShot">A cartoon shot's first picture, length and shape, or null.</param>
    /// <param name="aServer">The rented computer, or null.</param>
    /// <returns>The run.</returns>
    public static ComfyTestRunRequest Workflow(RentedVideoRequest aRequest, RentedShot? aShot, ComfyServerContext? aServer)
    {
        var vWorkflow = RentedVideoGraph.Create(aRequest, aShot);
        vWorkflow.ResultParamsJson = ComfyServerParams.With(vWorkflow.ResultParamsJson ?? "{}", aServer);
        return vWorkflow;
    }

    /// <summary>The running rented computer a cartoon's shots can be made on, or one plain line with where to click.</summary>
    public virtual async Task<(ComfyServerView? Server, string? Problem)> FindForCartoonAsync(CancellationToken aStop)
    {
        foreach (var vServer in await aStore.ListAsync(aStop).ConfigureAwait(false))
        {
            if (!vServer.IsStopped && !string.IsNullOrEmpty(vServer.RunPodPodId)
                && await aComputers.IsRunningAsync(vServer.RunPodPodId, aStop).ConfigureAwait(false))
            {
                return RentedVideoModels.HasH3(vServer) ? (vServer, null) : (null, NoModels);
            }
        }

        return (null, NoComputer);
    }

    /// <summary>Waits until the run has ended.</summary>
    public virtual async Task<ComfyTestRunState> WaitAsync(Guid aRunId, string aUserId, CancellationToken aStop)
    {
        while (true)
        {
            var vState = aRuns.Get(aRunId, aUserId);
            if (vState is null)
            {
                return new ComfyTestRunState { RunId = aRunId, State = "failed", Error = "The rented computer's run was lost." };
            }

            if (vState.Finished)
            {
                return vState;
            }

            await Task.Delay(Look, aStop).ConfigureAwait(false);
        }
    }
}
