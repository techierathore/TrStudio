using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;

namespace TrStudio.Engine.Providers.LocalVoice;

/// <summary>One piece of work for a helper.</summary>
/// <param name="Role">The helper.</param>
/// <param name="VersionId">The exact model, or null for the chosen one.</param>
/// <param name="UserId">Whose work it is; empty for a film's own work.</param>
/// <param name="Label">What the queue shows its owner.</param>
/// <param name="Head">What is asked; made again for a second try.</param>
internal sealed record VoiceJob(string Role, string? VersionId, string UserId, string Label, Func<JsonObject> Head)
{
    /// <summary>The bytes that go with it.</summary>
    public ReadOnlyMemory<byte> Data { get; init; }

    /// <summary>Asked again in the turn, just before the bytes go: another answer than null refuses.</summary>
    public Func<CancellationToken, Task<ReadOnlyMemory<byte>>>? DataInTurn { get; init; }

    /// <summary>Sound that arrives while the work runs.</summary>
    public ChannelReader<ReadOnlyMemory<byte>>? Feed { get; init; }

    /// <summary>Called when the weights are loaded and the work begins.</summary>
    public Action? Begun { get; init; }
}

/// <summary>
/// Puts voice work through the one queue for heavy models (BRD-378): the turn is taken, the weights are loaded in it when they are not, the work is
/// done, and the turn is given back only when the helper has finished or is gone. Between two pieces of work the helper keeps its weights, and gives
/// them up when the queue asks. A helper that ends before it gave anything is started once more; after that the failure is reported.
/// </summary>
public sealed class LocalVoiceEngine : IAsyncDisposable
{
    private readonly LocalVoiceRuntime objRuntime;
    private readonly IVoiceModelSource objModels;
    private readonly Func<IHeavyModelQueue?> objQueue;
    private readonly LocalVoiceOptions objOptions;
    private readonly ILogger<LocalVoiceEngine> objLogger;
    private readonly ConcurrentDictionary<Task, CancellationTokenSource> objWork = new();
    private readonly object objLock = new();
    private List<IDisposable>? objHolders;

    /// <summary>Creates the engine.</summary>
    /// <param name="aRuntime">The helpers.</param>
    /// <param name="aModels">The models.</param>
    /// <param name="aQueue">Gives the app's one queue; null while the app has none, and then nothing is loaded.</param>
    /// <param name="aOptions">The limits.</param>
    /// <param name="aLogger">Logger.</param>
    public LocalVoiceEngine(LocalVoiceRuntime aRuntime, IVoiceModelSource aModels, Func<IHeavyModelQueue?> aQueue, LocalVoiceOptions aOptions, ILogger<LocalVoiceEngine> aLogger)
        => (objRuntime, objModels, objQueue, objOptions, objLogger) = (aRuntime, aModels, aQueue, aOptions, aLogger);

    /// <summary>The helpers.</summary>
    public LocalVoiceRuntime Runtime => objRuntime;

    /// <summary>Whether a role could work now, without starting or loading anything.</summary>
    /// <param name="aRole">One of <see cref="VoiceRoles"/>.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>What is missing, or null.</returns>
    public async Task<StudioError?> MissingAsync(string aRole, CancellationToken aCancellationToken = default)
    {
        try
        {
            objRuntime.OpenComponent();
            await objModels.ResolveAsync(aRole, null, aCancellationToken).ConfigureAwait(false);
            _ = Queue();
            return null;
        }
        catch (VoiceFaultException vException)
        {
            return vException.Error;
        }
    }

    /// <summary>Lets the weights of a role go, so another program has the memory.</summary>
    /// <param name="aRole">One of <see cref="VoiceRoles"/>.</param>
    /// <returns>A task.</returns>
    public Task FreeAsync(string aRole) => objRuntime.LetGoAsync(aRole);

    /// <summary>Ends all work and every helper.</summary>
    /// <param name="aCancellationToken">Stops waiting.</param>
    /// <returns>A task.</returns>
    public async Task StopAsync(CancellationToken aCancellationToken = default)
    {
        var vWork = objWork.ToArray();
        foreach (var vOne in vWork)
        {
            Cancel(vOne.Value);
        }

        await objRuntime.StopAsync(aCancellationToken).ConfigureAwait(false);
        await Task.WhenAll(vWork.Select(aOne => aOne.Key)).WaitAsync(aCancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        List<IDisposable>? vHolders;
        lock (objLock)
        {
            (vHolders, objHolders) = (objHolders, null);
        }

        vHolders?.ForEach(aHolder => aHolder.Dispose());
    }

    /// <summary>
    /// Does a piece of work and gives the helper's answers as they come. A caller that leaves is free at once; the helper's own end is waited for in
    /// the background, and the turn is kept until then.
    /// </summary>
    internal async IAsyncEnumerable<VoiceReply> RunAsync(VoiceJob aJob, [EnumeratorCancellation] CancellationToken aCancellationToken)
    {
        var vAnswers = Channel.CreateUnbounded<VoiceReply>();
        var vStop = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
        var vWork = Task.Run(() => WorkAsync(aJob, vAnswers.Writer, vStop.Token), CancellationToken.None);
        objWork[vWork] = vStop;
        _ = vWork.ContinueWith(aTask =>
        {
            objWork.TryRemove(aTask, out _);
            vStop.Dispose();
        }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        try
        {
            await foreach (var vReply in vAnswers.Reader.ReadAllAsync(aCancellationToken).ConfigureAwait(false))
            {
                yield return vReply;
            }
        }
        finally
        {
            Cancel(vStop);
        }
    }

    /// <summary>Does the work; it never throws, a failure ends the answers.</summary>
    private async Task WorkAsync(VoiceJob aJob, ChannelWriter<VoiceReply> aAnswers, CancellationToken aStop)
    {
        try
        {
            var vRoot = objRuntime.OpenComponent().Root;
            var vModel = await objModels.ResolveAsync(aJob.Role, aJob.VersionId, aStop).ConfigureAwait(false) with { ComponentRoot = vRoot };
            var vQueue = Queue();
            await objRuntime.EnsureAsync(aJob.Role, aStop).ConfigureAwait(false);
            await using var vTurn = await EnterAsync(vQueue, aJob, vModel, aStop).ConfigureAwait(false);
            var vGiven = false;
            for (var vAttempt = 1; ; vAttempt++)
            {
                try
                {
                    var vHelper = await objRuntime.EnsureAsync(aJob.Role, aStop).ConfigureAwait(false);
                    await vHelper.LoadAsync(vModel, objOptions.LoadWait, objOptions.StopWait, aStop).ConfigureAwait(false);
                    var vData = aJob.DataInTurn is null ? aJob.Data : await aJob.DataInTurn(aStop).ConfigureAwait(false);
                    aJob.Begun?.Invoke();
                    vGiven |= aJob.Feed is not null;
                    await foreach (var vReply in vHelper.RunAsync(aJob.Head(), vData, aJob.Feed, objOptions.StopWait, aStop).ConfigureAwait(false))
                    {
                        vGiven = true;
                        aAnswers.TryWrite(vReply);
                    }

                    break;
                }
                catch (VoiceHelperGoneException) when (!vGiven && vAttempt < objOptions.StartAttempts && !aStop.IsCancellationRequested)
                {
                    // Nothing was given yet, so doing it once more cannot give anything twice.
                    objLogger.LogWarning("The {Role} helper ended before it gave anything; it is started once more", aJob.Role);
                }
            }

            aAnswers.TryComplete();
        }
        catch (Exception vException)
        {
            aAnswers.TryComplete(aStop.IsCancellationRequested ? new OperationCanceledException(aStop) : vException);
        }
    }

    private async Task<IHeavyModelTurn> EnterAsync(IHeavyModelQueue aQueue, VoiceJob aJob, VoiceModel aModel, CancellationToken aStop)
    {
        using var vWait = CancellationTokenSource.CreateLinkedTokenSource(aStop);
        vWait.CancelAfter(objOptions.TurnWait);
        try
        {
            return await aQueue.EnterAsync(new HeavyModelWork
            {
                WorkId = Guid.NewGuid(), UserId = aJob.UserId, ModelVersionId = aModel.VersionId, NeededBytes = aModel.NeededBytes, Label = aJob.Label,
            }, null, vWait.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!aStop.IsCancellationRequested)
        {
            throw VoiceFaultException.Of(StudioErrorCode.InUse, "This Mac is still busy with other work. Try again when it is done.", true);
        }
    }

    private IHeavyModelQueue Queue()
    {
        var vQueue = objQueue() ?? throw VoiceFaultException.Of(StudioErrorCode.NotAvailable, "The queue for heavy models is not in this build yet, so no voice model is loaded.");
        lock (objLock)
        {
            objHolders ??= VoiceRoles.All.Select(aRole => vQueue.AddHolder(new Holder(objRuntime, aRole))).ToList();
        }

        return vQueue;
    }

    private static void Cancel(CancellationTokenSource aSource)
    {
        try
        {
            aSource.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The work is over.
        }
    }

    /// <summary>A helper that keeps its weights between two pieces of work; ending it frees all of its memory.</summary>
    private sealed class Holder(LocalVoiceRuntime aRuntime, string aRole) : IHeavyModelHolder
    {
        public string? LoadedVersionId => aRuntime.Current(aRole)?.LoadedVersionId;

        public long? LoadedBytes => aRuntime.Current(aRole)?.LoadedBytes;

        public Task LetGoAsync(CancellationToken aCancellationToken = default) => aRuntime.LetGoAsync(aRole).WaitAsync(aCancellationToken);
    }
}
