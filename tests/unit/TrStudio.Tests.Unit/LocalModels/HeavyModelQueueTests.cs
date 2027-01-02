using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>The one queue for heavy models (REQ-FN-191, BRD-378). Nothing here loads a model.</summary>
public sealed class HeavyModelQueueTests
{
    private static readonly TimeSpan cLimit = TimeSpan.FromSeconds(10);

    [Fact(DisplayName = "REQ-FN-191 TwelvePiecesOfWorkRunOneAtATimeInTheOrderTheyCame")]
    public async Task OneAtATimeInOrder()
    {
        var vGate = new ComfyRunGate();
        var vQueue = new HeavyModelQueue(vGate);
        var vRunning = 0;
        var vMost = 0;
        var vOrder = new List<int>();
        var vAll = Enumerable.Range(0, 12).Select(aNumber =>
        {
            var vTurn = vQueue.EnterAsync(Work($"v{aNumber % 3}", "u", $"n{aNumber}"));
            return Task.Run(async () =>
            {
                await using var vMine = await vTurn;
                vMost = Math.Max(vMost, Interlocked.Increment(ref vRunning));
                Assert.True(vGate.IsHeld);
                lock (vOrder)
                {
                    vOrder.Add(aNumber);
                }

                await Task.Delay(5);
                Interlocked.Decrement(ref vRunning);
            });
        }).ToArray();
        await Task.WhenAll(vAll).WaitAsync(cLimit);
        Assert.Equal(1, vMost);
        Assert.Equal(Enumerable.Range(0, 12), vOrder);
        Assert.False(vGate.IsHeld);
        Assert.Empty(vQueue.GetEntries("u"));
    }

    [Fact(DisplayName = "REQ-FN-191 ACancelledWaitLeavesTheQueueAndTheOthersMoveUp")]
    public async Task ACancelledWaitLeaves()
    {
        var vQueue = new HeavyModelQueue(new ComfyRunGate());
        var vFirst = await vQueue.EnterAsync(Work("a", "u", "first"));
        using var vStop = new CancellationTokenSource();
        var vSecond = vQueue.EnterAsync(Work("a", "u", "second"), null, vStop.Token);
        var vPlaces = new Places();
        var vThird = vQueue.EnterAsync(Work("b", "other", "third"), vPlaces);
        Assert.Equal([2], vPlaces.Seen);
        Assert.Equal([("first", 0), ("second", 1), (null, 2)], vQueue.GetEntries("u").Select(aEntry => (aEntry.Label, aEntry.Place)));

        await vStop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => vSecond.WaitAsync(cLimit));
        Assert.Equal([2, 1], vPlaces.Seen);
        Assert.False(vThird.IsCompleted);
        await vFirst.DisposeAsync();
        await vFirst.DisposeAsync();
        await using var vTurn = await vThird.WaitAsync(cLimit);
        Assert.Equal([2, 1, 0], vPlaces.Seen);
        Assert.True(vTurn.Waited > TimeSpan.Zero);
        Assert.Single(vQueue.GetEntries("other"));
    }

    [Fact(DisplayName = "REQ-FN-191 TheQueueComfyUIAndTechieRagWaitForEachOther")]
    public async Task ItSharesTheGateOfTheOthers()
    {
        var vGate = new ComfyRunGate();
        var vQueue = new HeavyModelQueue(vGate);
        await vGate.WaitAsync(CancellationToken.None);
        var vPlaces = new Places();
        var vMine = vQueue.EnterAsync(Work("a", "u", "mine"), vPlaces);
        await Task.Delay(50);
        Assert.False(vMine.IsCompleted);
        Assert.Equal([1], vPlaces.Seen);
        vGate.Release();
        var vTurn = await vMine.WaitAsync(cLimit);

        // TechieRag's own route asked while the queue has the turn: it waits, and goes on when the turn is given back.
        var vFolder = Path.Combine(TestTemp.Root, "queue-" + Guid.NewGuid().ToString("N"));
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, aModelRoot: vFolder, aHeavy: vGate);
        var vJob = vMedia.StartPicture(new TechieRagPicture("a kite", Path.Combine(vFolder, "p.png")), "a picture");
        await UntilAsync(() => vMedia.Get(vJob)!.Line.StartsWith("Waiting for", StringComparison.Ordinal));
        vMedia.Cancel(vJob);
        await UntilAsync(() => vMedia.Get(vJob)!.State == "cancelled");
        Assert.True(vGate.IsHeld);
        await vTurn.DisposeAsync();
        Assert.False(vGate.IsHeld);
    }

    [Fact(DisplayName = "REQ-FN-191 ALoadedModelLetsGoFirstUnlessBothAreKnownToFitTogether")]
    public async Task AHolderLetsGo()
    {
        var vQueue = new HeavyModelQueue(new ComfyRunGate(), () => 100);
        var vChat = new Holder("chat", 60);
        using (vQueue.AddHolder(vChat))
        {
            await using (await vQueue.EnterAsync(Work("small", "u", "s", 40)))
            {
                Assert.Equal(0, vChat.LetGo);
            }

            await using (await vQueue.EnterAsync(Work("chat", "u", "same version", 60)))
            {
                Assert.Equal(0, vChat.LetGo);
            }

            await using (await vQueue.EnterAsync(Work("large", "u", "l", 41)))
            {
                Assert.Equal(1, vChat.LetGo);
            }

            vChat.LoadedVersionId = "chat";
            await using (await vQueue.EnterAsync(Work("unknown", "u", "no size")))
            {
                Assert.Equal(2, vChat.LetGo);
            }

            vChat.LoadedVersionId = "chat";
            vChat.LoadedBytes = null;
            var vRunning = await vQueue.EnterAsync(Work("chat", "u", "itself", 1));
            var vNext = vQueue.EnterAsync(Work("tiny", "u", "t", 1));
            await Task.Delay(30);
            Assert.Equal(2, vChat.LetGo);
            await vRunning.DisposeAsync();
            await using var vTurn = await vNext.WaitAsync(cLimit);
            Assert.Equal(3, vChat.LetGo);
        }

        vChat.LoadedVersionId = "chat";
        await using var vAfter = await vQueue.EnterAsync(Work("large", "u", "l", 90));
        Assert.Equal(3, vChat.LetGo);
    }

    [Fact(DisplayName = "REQ-FN-191 AModelThatDoesNotLetGoStopsTheWorkWithAReasonAndTheQueueGoesOn")]
    public async Task AHolderThatFails()
    {
        var vGate = new ComfyRunGate();
        var vQueue = new HeavyModelQueue(vGate, () => 100);
        var vChat = new Holder("chat", null) { Fails = true };
        var vName = vQueue.AddHolder(vChat);
        var vError = await Assert.ThrowsAsync<StudioContractException>(() => vQueue.EnterAsync(Work("large", "u", "l")));
        Assert.Equal((StudioErrorCode.InUse, true), (vError.Error.Code, vError.Error.CanRetry));
        Assert.False(vGate.IsHeld);
        vName.Dispose();
        await using var vTurn = await vQueue.EnterAsync(Work("large", "u", "l")).WaitAsync(cLimit);
        Assert.Single(vQueue.GetEntries("u"));
    }

    [Fact(DisplayName = "REQ-FN-191 StoppingWhileTheOtherModelLetsGoGivesTheTurnToTheNext")]
    public async Task CancelWhileLettingGo()
    {
        var vQueue = new HeavyModelQueue(new ComfyRunGate());
        var vChat = new Holder("chat", null) { Hangs = true };
        using var vName = vQueue.AddHolder(vChat);
        using var vStop = new CancellationTokenSource();
        var vFirst = vQueue.EnterAsync(Work("large", "u", "l"), null, vStop.Token);
        await UntilAsync(() => vChat.LetGo == 1);
        vChat.Hangs = false;
        var vNext = vQueue.EnterAsync(Work("chat", "u", "chat itself"));
        await vStop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => vFirst.WaitAsync(cLimit));
        await using var vTurn = await vNext.WaitAsync(cLimit);
        Assert.Equal(0, Assert.Single(vQueue.GetEntries("u")).Place);
    }

    [Fact(DisplayName = "REQ-FN-196 AVersionIsInUseWhileItRunsWaitsOrStaysLoaded")]
    public async Task InUse()
    {
        var vQueue = new HeavyModelQueue(new ComfyRunGate(), () => 100);
        var vFirst = await vQueue.EnterAsync(Work("a", "u", "a"));
        var vSecond = vQueue.EnterAsync(Work("b", "u", "b"));
        Assert.True(vQueue.IsInUse("a") && vQueue.IsInUse("b"));
        Assert.False(vQueue.IsInUse("c"));
        await vFirst.DisposeAsync();
        await (await vSecond).DisposeAsync();
        Assert.False(vQueue.IsInUse("a") || vQueue.IsInUse("b"));
        using var vName = vQueue.AddHolder(new Holder("c", 1));
        Assert.True(vQueue.IsInUse("c"));
    }

    [Fact(DisplayName = "REQ-FN-191 AListenerThatFailsNeverStopsTheQueue")]
    public async Task ABadListener()
    {
        var vGate = new ComfyRunGate();
        var vQueue = new HeavyModelQueue(vGate, () => 100);
        await using (await vQueue.EnterAsync(Work("a", "u", "a"), new Bad()).WaitAsync(cLimit))
        {
        }

        Assert.Empty(vQueue.GetEntries("u"));
        Assert.False(vGate.IsHeld);
        await using var vNext = await vQueue.EnterAsync(Work("b", "u", "b")).WaitAsync(cLimit);
    }

    private sealed class Bad : IProgress<int>
    {
        public void Report(int value) => throw new InvalidOperationException("a fault in another module");
    }

    private static HeavyModelWork Work(string aVersion, string aUser, string aLabel, long? aBytes = null) =>
        new() { UserId = aUser, ModelVersionId = aVersion, Label = aLabel, NeededBytes = aBytes };

    private static async Task UntilAsync(Func<bool> aDone)
    {
        var vEnd = DateTime.UtcNow + cLimit;
        while (!aDone())
        {
            Assert.True(DateTime.UtcNow < vEnd, "It did not happen in time.");
            await Task.Delay(10);
        }
    }

    private sealed class Places : IProgress<int>
    {
        public List<int> Seen { get; } = [];

        public void Report(int aValue) => Seen.Add(aValue);
    }

    private sealed class Holder(string aVersion, long? aBytes) : IHeavyModelHolder
    {
        public string? LoadedVersionId { get; set; } = aVersion;

        public long? LoadedBytes { get; set; } = aBytes;

        public bool Fails { get; init; }

        public volatile bool Hangs;

        public volatile int LetGo;

        public async Task LetGoAsync(CancellationToken aCancellationToken = default)
        {
            LetGo++;
            if (Fails)
            {
                throw new InvalidOperationException("no answer");
            }

            if (Hangs)
            {
                await Task.Delay(Timeout.Infinite, aCancellationToken);
            }

            LoadedVersionId = null;
        }
    }
}
