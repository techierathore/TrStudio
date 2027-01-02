using System.Diagnostics;
using TrStudio.Engine.Domain.ModelSources;

namespace TrStudio.Tests.Unit.LocalModels;

/// <summary>REQ-FN-196: all apps that share the model folder fetch a model one after the other. The names are agreed between the apps and do not change.</summary>
public sealed class SharedModelLockTests : IDisposable
{
    private const string Model = "trstudio/voice/faster-whisper";
    private readonly string strRoot = Path.Combine(TestTemp.Root, "lock-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(strRoot))
        {
            Directory.Delete(strRoot, true);
        }
    }

    [Fact(DisplayName = "REQ-FN-196 TheLockAndTheStagingFolderHaveTheAgreedNames")]
    public void Names()
    {
        Assert.Equal(Path.Combine(strRoot, ".techierag", "locks", "write-trstudio-voice-faster-whisper.lock"), SharedModelLock.PathOf(strRoot, Model));
        var vHalf = SharedModelLock.NewStaging(strRoot, Model + "/model.bin", ".part");
        Assert.Matches("/\\.techierag/staging/[0-9a-f]{32}/trstudio/voice/faster-whisper/model\\.bin\\.part$", vHalf);
        Assert.NotEqual(vHalf, SharedModelLock.NewStaging(strRoot, Model + "/model.bin", ".part"));
        Assert.Equal(Path.Combine(strRoot, Model, "model.bin.part"), SharedModelLock.TargetOf(vHalf));
        Assert.Null(SharedModelLock.TargetOf(Path.Combine(strRoot, Model, "model.bin.part")));
        Assert.False(Directory.Exists(strRoot));
    }

    [Fact(DisplayName = "REQ-FN-196 TwoAtOnceGoOneAfterTheOtherAndTheSecondIsToldAfterAMoment")]
    public async Task TwoAtOnce()
    {
        var vTold = 0;
        var vFirst = await SharedModelLock.TakeAsync(strRoot, Model, () => vTold += 100, default);
        Assert.Null(SharedModelLock.TryTake(strRoot, Model));
        Assert.NotNull(Using(SharedModelLock.TryTake(strRoot, "trstudio/voice/chatterbox-multilingual")));
        var vWatch = Stopwatch.StartNew();
        var vSecond = SharedModelLock.TakeAsync(strRoot, Model, () => vTold++, default);
        await Task.Delay(1_000);
        Assert.Equal((0, false), (vTold, vSecond.IsCompleted));
        while (vTold == 0 && vWatch.Elapsed < TimeSpan.FromSeconds(8))
        {
            await Task.Delay(20);
        }

        Assert.InRange(vWatch.Elapsed.TotalSeconds, 1.9, 4);
        vFirst.Dispose();
        using var vTaken = await vSecond.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, vTold);

        // The file stays when the lock is let go, and there is nothing in it.
        vTaken.Dispose();
        Assert.Equal(0, new FileInfo(SharedModelLock.PathOf(strRoot, Model)).Length);
    }

    [Fact(DisplayName = "REQ-FN-196 StopEndsTheWaitAndTheLockOfAnAppThatEndedIsFree")]
    public async Task AHolderThatEnds()
    {
        // Another program of this Mac holds the file in the same way and then ends without letting it go.
        var vPath = SharedModelLock.PathOf(strRoot, Model);
        Directory.CreateDirectory(Path.GetDirectoryName(vPath)!);
        using var vOther = Process.Start(new ProcessStartInfo("/usr/bin/perl", ["-e", "open(F, '+>>', $ARGV[0]) or die; flock(F, 6) or die; $| = 1; print \"held\\n\"; sleep 60;", vPath]) { RedirectStandardOutput = true })!;
        try
        {
            Assert.Equal("held", await vOther.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.Null(SharedModelLock.TryTake(strRoot, Model));
            using var vStop = new CancellationTokenSource(400);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SharedModelLock.TakeAsync(strRoot, Model, () => { }, vStop.Token));
        }
        finally
        {
            vOther.Kill();
            await vOther.WaitForExitAsync();
        }

        using var vMine = SharedModelLock.TryTake(strRoot, Model);
        Assert.NotNull(vMine);
    }

    private static SharedModelLock? Using(SharedModelLock? aLock)
    {
        aLock?.Dispose();
        return aLock;
    }
}
