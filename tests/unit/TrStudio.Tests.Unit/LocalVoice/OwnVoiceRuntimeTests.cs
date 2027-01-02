using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Contracts;
using TrStudio.Tests.Unit.StudioContracts;

namespace TrStudio.Tests.Unit.LocalVoice;

/// <summary>
/// The app's own voice (REQ-FN-193): it starts on the first use, once for all who ask, finishes what was asked, and leaves no process. Real helper
/// processes with made-up engines; no model, no network, no port of the owner's.
/// </summary>
public sealed class OwnVoiceRuntimeTests
{
    private static LocalVoiceClient Client(FakeVoice aVoice, string aAddress = "")
    {
        aVoice.Options.BaseUrl = aAddress;
        return new LocalVoiceClient(new PlainFactory(), aVoice.Options, null, new SpeechCheckClient(new PlainFactory(), aVoice.Options, null, aVoice.Engine), aVoice.Engine);
    }

    [Fact(DisplayName = "REQ-FN-193 twenty clicks at once start one helper and load one model, and every click gets its own sound")]
    public async Task ConcurrentClicksStartOnce()
    {
        await using var vVoice = new FakeVoice();
        var vClient = Client(vVoice);

        var vLines = await Task.WhenAll(Enumerable.Range(1, 20).Select(aOne => vClient.SpeakAsync($"line-{aOne}", "hi", "meera")));

        Assert.All(vLines, aLine => Assert.True(aLine.AudioSeconds > 0.04 && Encoding.ASCII.GetString(aLine.Wav, 0, 4) == "RIFF"));
        Assert.Single(vVoice.Log("start"));
        Assert.Single(vVoice.Log("load"));
        Assert.Equal(20, vVoice.Log("speak").Distinct().Count());
        Assert.Equal(20, vVoice.Log("speak").Length);
    }

    [Fact(DisplayName = "REQ-FN-193 while it starts the status says \"Starting Local voice…\", and the click that started it is finished once")]
    public async Task TheFirstClickStartsAndFinishes()
    {
        await using var vVoice = new FakeVoice { Mode = "late" };
        Assert.Equal(StudioVoiceState.Stopped, vVoice.Runtime.Status.State);

        var vLine = Client(vVoice).SpeakAsync("namaste", "hi", "meera");
        await UntilAsync(() => vVoice.Runtime.Status.State == StudioVoiceState.Starting);
        Assert.Equal("Starting Local voice…", vVoice.Runtime.Status.Line);
        Assert.True((await vLine).AudioSeconds > 0);

        Assert.Equal(StudioVoiceState.Ready, vVoice.Runtime.Status.State);
        Assert.Single(vVoice.Log("speak"));
    }

    [Theory(DisplayName = "REQ-FN-193 a program that is not the voice, answers nonsense, ends at once or never answers is refused in bounded time and ended")]
    [InlineData("wrong", 1)]
    [InlineData("garbage", 2)]
    [InlineData("die", 2)]
    [InlineData("hang", 2)]
    public async Task AWrongProgramIsRefused(string aMode, int aStarts)
    {
        await using var vVoice = new FakeVoice { Mode = aMode };
        vVoice.Options.StartWait = TimeSpan.FromSeconds(aMode == "hang" ? 1 : 10);
        var vWatch = Stopwatch.StartNew();

        var vProblem = await Assert.ThrowsAsync<VoiceFaultException>(() => Client(vVoice).SpeakAsync("namaste", "hi", "meera"));

        Assert.Equal(StudioErrorCode.VoiceNotReady, vProblem.Error.Code);
        Assert.True(vWatch.Elapsed < TimeSpan.FromSeconds(8), $"it took {vWatch.Elapsed}");
        Assert.Equal(aStarts, vVoice.Log("start").Length);
        Assert.Equal(StudioVoiceState.Failed, vVoice.Runtime.Status.State);
        Assert.Empty(await vVoice.SurvivorsAsync());
    }

    [Fact(DisplayName = "REQ-FN-193 a helper that fails to start once is started again, and the click is finished")]
    public async Task OneFailedStartIsTriedAgain()
    {
        await using var vVoice = new FakeVoice { Mode = "die-once" };
        Assert.True((await Client(vVoice).SpeakAsync("namaste", "hi", "meera")).AudioSeconds > 0);
        Assert.Equal(2, vVoice.Log("start").Length);
    }

    [Fact(DisplayName = "REQ-FN-193 a helper that crashes before it gave anything is started once more and the line is spoken; one that always crashes is given up")]
    public async Task ACrashIsRepairedOnce()
    {
        await using var vVoice = new FakeVoice();
        await File.WriteAllTextAsync(Path.Combine(vVoice.Component, "crash-once"), string.Empty);
        Assert.True((await Client(vVoice).SpeakAsync("crash-once", "hi", "meera")).AudioSeconds > 0);
        Assert.Equal(2, vVoice.Log("start").Length);

        var vProblem = await Assert.ThrowsAnyAsync<VoiceFaultException>(() => Client(vVoice).SpeakAsync("crash", "hi", "meera"));
        Assert.Equal(StudioErrorCode.EngineFailed, vProblem.Error.Code);
        Assert.Equal(3, vVoice.Log("start").Length);
        Assert.True((await Client(vVoice).SpeakAsync("again", "hi", "meera")).AudioSeconds > 0);
    }

    [Fact(DisplayName = "REQ-FN-193 a crash while the model loads is repaired too, and a model that cannot be loaded says so without a second try")]
    public async Task ACrashWhileLoading()
    {
        await using var vVoice = new FakeVoice();
        await File.WriteAllTextAsync(Path.Combine(vVoice.Component, "crash-on-load"), string.Empty);
        Assert.True((await Client(vVoice).SpeakAsync("namaste", "hi", "meera")).AudioSeconds > 0);

        await vVoice.Runtime.StopAsync();
        await File.WriteAllTextAsync(Path.Combine(vVoice.Component, "fail-on-load"), string.Empty);
        var vBefore = vVoice.Log("load").Length;
        var vProblem = await Assert.ThrowsAsync<VoiceFaultException>(() => Client(vVoice).SpeakAsync("namaste", "hi", "meera"));
        Assert.Contains("could not be loaded", vProblem.Message, StringComparison.Ordinal);
        Assert.Equal(vBefore + 1, vVoice.Log("load").Length);
    }

    [Fact(DisplayName = "REQ-FN-193 after sound was given a crash is reported and nothing is said twice")]
    public async Task ACrashInTheMiddleIsNotRepeated()
    {
        await using var vVoice = new FakeVoice();
        var vPieces = 0;
        await Assert.ThrowsAnyAsync<VoiceFaultException>(async () =>
        {
            await foreach (var vReply in vVoice.Engine.RunAsync(Job("one two crash"), default))
            {
                vPieces += vReply.Kind == "audio" ? 1 : 0;
            }
        });

        Assert.Equal(2, vPieces);
        Assert.Single(vVoice.Log("speak"));
    }

    [Fact(DisplayName = "REQ-FN-193 when a helper crashes, what it had started ends with it")]
    public async Task ACrashLeavesNothingBehind()
    {
        await using var vVoice = new FakeVoice();
        await Assert.ThrowsAnyAsync<VoiceFaultException>(async () =>
        {
            await foreach (var vReply in vVoice.Engine.RunAsync(Job("helper crash"), default))
            {
                Assert.Equal("audio", vReply.Kind);
            }
        });

        Assert.Single(vVoice.Log("child"));
        Assert.Empty(await vVoice.SurvivorsAsync());
    }

    [Fact(DisplayName = "REQ-FN-193 a cancel ends the wait at once; a helper that confirms it stays for the next line, one that does not is ended")]
    public async Task ACancelIsQuickAndCleansUp()
    {
        await using var vVoice = new FakeVoice();
        var vClient = Client(vVoice);
        await vClient.SpeakAsync("warm", "hi", "meera");
        foreach (var (vWord, vStarts) in new[] { ("slow", 1), ("stubborn", 2) })
        {
            using var vStop = new CancellationTokenSource();
            var vLine = vClient.SpeakAsync(vWord, "hi", "meera", null, vStop.Token);
            await UntilAsync(() => vVoice.Log("speak").Any(aLine => aLine.EndsWith(vWord, StringComparison.Ordinal)));
            var vWatch = Stopwatch.StartNew();
            await vStop.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => vLine);
            Assert.True(vWatch.ElapsedMilliseconds < 700, $"{vWord}: {vWatch.ElapsedMilliseconds} ms");

            Assert.True((await vClient.SpeakAsync("next", "hi", "meera")).AudioSeconds > 0);
            Assert.Equal(vStarts, vVoice.Log("start").Length);
        }
    }

    [Fact(DisplayName = "REQ-FN-193 the turn in the queue is given back only when the helper has finished or is gone")]
    public async Task TheTurnWaitsForTheHelper()
    {
        var vQueue = new StandInHeavyModelQueue();
        await using var vVoice = new FakeVoice(vQueue);
        using var vStop = new CancellationTokenSource();
        var vLine = Client(vVoice).SpeakAsync("stubborn", "hi", "meera", null, vStop.Token);
        await UntilAsync(() => vVoice.Log("speak").Length == 1);
        var vHelper = vVoice.Processes.Single();
        var vNext = vQueue.EnterAsync(new HeavyModelWork { UserId = "somebody", ModelVersionId = "a-picture-model", NeededBytes = 5 });

        await vStop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => vLine);
        await using var vTurn = await vNext.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(FakeVoice.IsAlive(vHelper), "another model got the turn while the helper still worked");
    }

    [Fact(DisplayName = "REQ-FN-193 weights are loaded on the first use, only in a turn, and let go when another model needs the turn; without the queue nothing is loaded")]
    public async Task WeightsGoThroughTheQueue()
    {
        var vQueue = new StandInHeavyModelQueue();
        await using (var vVoice = new FakeVoice(vQueue))
        {
            Assert.Equal(StudioVoiceState.Ready, (await vVoice.Runtime.StartAsync()).State);
            Assert.Empty(vVoice.Log("load"));
            var vClient = Client(vVoice);
            var vTurn = await vQueue.EnterAsync(new HeavyModelWork { UserId = "somebody", ModelVersionId = "a-picture-model" });
            var vLine = vClient.SpeakAsync("namaste", "hi", "meera");
            await Task.Delay(400);
            Assert.Empty(vVoice.Log("load"));
            await vTurn.DisposeAsync();
            await vLine;
            await vClient.SpeakAsync("again", "hi", "meera");
            Assert.Single(vVoice.Log("load"));

            await (await vQueue.EnterAsync(new HeavyModelWork { UserId = "somebody", ModelVersionId = "a-picture-model" })).DisposeAsync();
            Assert.DoesNotContain(vVoice.Log("load"), aLoad => FakeVoice.IsAlive(int.Parse(aLoad.Split(' ')[2], System.Globalization.CultureInfo.InvariantCulture)));
            Assert.True((await vClient.SpeakAsync("once more", "hi", "meera")).AudioSeconds > 0);
        }

        await using var vAlone = new FakeVoice(aHasQueue: false);
        Assert.Equal(StudioErrorCode.NotAvailable, (await Assert.ThrowsAsync<VoiceFaultException>(() => Client(vAlone).SpeakAsync("namaste", "hi", "meera"))).Error.Code);
        Assert.Empty(vAlone.Log("start"));
    }

    [Fact(DisplayName = "REQ-FN-193 stop ends every helper and what a helper started, also in the middle of a line, and the next use starts again")]
    public async Task StopLeavesNothing()
    {
        await using var vVoice = new FakeVoice();
        var vClient = Client(vVoice);
        var vLine = vClient.SpeakAsync("helper stubborn", "hi", "meera");
        await UntilAsync(() => vVoice.Log("child").Length == 1);
        await vVoice.Runtime.StartAsync();
        Assert.Equal(4, vVoice.Processes.Count(FakeVoice.IsAlive));

        await vVoice.Engine.StopAsync();

        await Assert.ThrowsAnyAsync<Exception>(() => vLine);
        Assert.Empty(await vVoice.SurvivorsAsync());
        Assert.Equal(StudioVoiceState.Stopped, vVoice.Runtime.Status.State);
        Assert.True((await vClient.SpeakAsync("again", "hi", "meera")).AudioSeconds > 0);
    }

    [Fact(DisplayName = "REQ-FN-193 stop during a start leaves nothing either, and the click is told")]
    public async Task StopDuringAStart()
    {
        await using var vVoice = new FakeVoice { Mode = "hang" };
        var vLine = Client(vVoice).SpeakAsync("namaste", "hi", "meera");
        await UntilAsync(() => vVoice.Log("start").Length == 1);
        await vVoice.Runtime.StopAsync();
        await Assert.ThrowsAsync<VoiceFaultException>(() => vLine);
        Assert.Empty(await vVoice.SurvivorsAsync());
    }

    [Fact(DisplayName = "REQ-FN-193 the last call before the app closes ends everything at once")]
    public async Task TheLastCallEndsEverything()
    {
        await using var vVoice = new FakeVoice();
        var vLine = Client(vVoice).SpeakAsync("helper stubborn", "hi", "meera");
        await UntilAsync(() => vVoice.Log("child").Length == 1);

        VoiceChildKill(vVoice);

        Assert.Empty(await vVoice.SurvivorsAsync());
        await vVoice.Engine.StopAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => vLine);
    }

    /// <summary>The signal of quitting, for this component only: other tests of this run have helpers too.</summary>
    private static void VoiceChildKill(FakeVoice aVoice) => aVoice.Runtime.KillNow();

    [Fact(DisplayName = "REQ-FN-193 when the app is killed its helper ends by itself, with what it started")]
    public async Task AKilledAppLeavesNoHelper()
    {
        await using var vVoice = new FakeVoice();
        // A stand-in for the app: it starts the helper as the app does, asks for a line, and is then killed like a crashed program.
        const string App = """
            import json, os, subprocess, sys, time
            helper = subprocess.Popen([sys.argv[1], "--role", "speak"], stdin=subprocess.PIPE, stdout=subprocess.PIPE)
            def send(**head):
                helper.stdin.write(json.dumps(head).encode() + b"\n"); helper.stdin.flush()
            send(id=1, op="hello", nonce="n", parent=os.getpid(), protocol=1, bytes=0)
            send(id=2, op="load", engine="fake", folder="/nowhere", bytes=0)
            send(id=3, op="speak", text="helper stubborn", voice="meera", bytes=0)
            time.sleep(300)
            """;
        using var vApp = Process.Start(new ProcessStartInfo("/usr/bin/env") { ArgumentList = { "python3", "-c", App, Path.Combine(vVoice.Component, "run") } })!;
        await UntilAsync(() => vVoice.Log("child").Length == 1);
        Assert.Equal(2, vVoice.Processes.Count(FakeVoice.IsAlive));

        vApp.Kill();
        await vApp.WaitForExitAsync();

        Assert.Empty(await vVoice.SurvivorsAsync());
    }

    [Fact(DisplayName = "REQ-FN-193 a component whose files were changed, or whose manifest names a program outside it, is not started")]
    public async Task AChangedComponentIsNotStarted()
    {
        await using var vVoice = new FakeVoice();
        await File.AppendAllTextAsync(Path.Combine(vVoice.Component, "engines.py"), "\n# changed\n");
        Assert.Contains("damaged or was changed", (await Assert.ThrowsAsync<VoiceFaultException>(() => Client(vVoice).SpeakAsync("namaste", "hi", "meera"))).Message, StringComparison.Ordinal);

        foreach (var vProgram in new[] { "/bin/sh", "../run", "worker-that-is-not-listed.py" })
        {
            vVoice.Seal(vProgram);
            Assert.Throws<VoiceFaultException>(() => vVoice.Runtime.OpenComponent());
        }

        Assert.Empty(vVoice.Log("start"));
    }

    [Fact(DisplayName = "REQ-NFR-039 the helper gets none of the user's settings, and its libraries are told to stay off the network")]
    public async Task TheHelperIsAlone()
    {
        await using var vVoice = new FakeVoice();
        await Client(vVoice).SpeakAsync("print namaste", "hi", "meera");

        var vNames = vVoice.Log("env").Select(aLine => aLine.Split('=')[0]).ToArray();
        Assert.Contains("HF_HUB_OFFLINE=1", vVoice.Log("env"));
        Assert.Contains("TRANSFORMERS_OFFLINE=1", vVoice.Log("env"));
        Assert.DoesNotContain("PYTHONPATH", vNames);
        Assert.DoesNotContain("USER", vNames);
        Assert.StartsWith("HOME=" + vVoice.Folder, vVoice.Log("env").Single(aLine => aLine.StartsWith("HOME=", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-193 another program at the saved address on this Mac is only asked how it stands: the app's own voice speaks, and that program goes on")]
    public async Task AnotherServiceIsLeftAlone()
    {
        await using var vVoice = new FakeVoice();
        await using var vOther = new SmallServer(_ => "hello from another program");
        var vClient = Client(vVoice, vOther.Address);
        vVoice.Options.SpeechCheckUrl = vOther.Address;

        Assert.True((await vClient.SpeakAsync("namaste", "hi", "meera")).AudioSeconds > 0);
        Assert.True((await vClient.Speech!.CheckSoundAsync([1, 2], "namaste", "hi")).Same);
        await vClient.FreeAsync();
        await vVoice.Engine.StopAsync();

        Assert.All(vOther.Asked, aLine => Assert.StartsWith("GET /health", aLine, StringComparison.Ordinal));
        Assert.Equal("hello from another program", await new HttpClient().GetStringAsync(vOther.Address + "/health"));
    }

    [Fact(DisplayName = "REQ-FN-193 a Local voice the user runs at the saved address is used as before and never stopped; one chosen on another machine is never replaced")]
    public async Task TheUsersOwnServerIsUsed()
    {
        await using var vVoice = new FakeVoice();
        await using var vTheirs = new SmallServer(aLine => aLine.StartsWith("GET", StringComparison.Ordinal) ? """{"model":"indic-parler-tts","ready":true,"error":null}""" : "RIFF-their-own-sound");
        var vClient = Client(vVoice, vTheirs.Address);

        Assert.Equal("RIFF-their-own-sound", Encoding.ASCII.GetString((await vClient.SpeakAsync("namaste", "hi", "meera")).Wav));
        await vVoice.Engine.StopAsync();
        Assert.True((await vClient.CheckAsync()).Ready);

        // TEST-NET-1: an address nobody has; the reason is the server's, not a voice from somewhere else.
        var vFar = Client(vVoice, "http://192.0.2.1:9");
        using var vStop = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAnyAsync<Exception>(() => vFar.SpeakAsync("namaste", "hi", "meera", null, vStop.Token));
        Assert.Empty(vVoice.Log("start"));
    }

    [Fact(DisplayName = "REQ-FN-193 the voice of a sample, the speech check and the word times come from the app's own voice, and the check says it is ready without starting anything")]
    public async Task CopyingAndListening()
    {
        await using var vVoice = new FakeVoice();
        var vClient = Client(vVoice);
        var vHealth = await vClient.CheckAsync();
        Assert.True(vHealth is { Reachable: true, Ready: true, CopiesSamples: true, IsOwn: true } && (await vClient.Speech!.CheckAsync()).Ready);
        Assert.Empty(vVoice.Log("start"));

        await vClient.SpeakLikeAsync("namaste", "hi", new byte[321], 7);
        Assert.Equal("copy 321 namaste", vVoice.Log("speak").Single());

        // Asked again when the line has its turn: a sample that may not be used any more is never given to the helper.
        var vNo = await Assert.ThrowsAsync<LocalVoiceException>(() => vClient.SpeakLikeAsync("namaste", "hi", new byte[321], 7, default, _ => Task.FromResult<string?>("The consent was taken back.")));
        Assert.Equal("The consent was taken back.", vNo.Message);
        Assert.Single(vVoice.Log("speak"));
        await vClient.SpeakLikeAsync("phir se", "hi", new byte[321], 7, default, _ => Task.FromResult<string?>(null));
        Assert.Equal(2, vVoice.Log("speak").Count());

        Assert.Equal("घर आओ", (await vClient.Speech!.CheckSoundAsync([1, 2, 3], "घर आओ", "hi")).Heard);
        Assert.Equal(0.9, (await vClient.Speech.HearAsync([1, 2, 3], "घर", "hi")).Whole.Single().End);

        var vResult = await LocalVoiceConnection.CheckSavedAsync(vClient);
        Assert.True(vResult is { Connected: true, Ready: true, SpeechCheckAnswers: true });
        Assert.DoesNotContain("start.sh", vResult.Message + vResult.SpeechCheckMessage, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "REQ-FN-193 the model is the exact one asked for, else the one chosen, else the only one here; with two here nothing is guessed")]
    public async Task TheExactModel()
    {
        var vFile = Path.Combine(TestTemp.Root, Guid.NewGuid().ToString("N"));
        await File.WriteAllTextAsync(vFile, "x");
        try
        {
            StudioModelVersion Version(string aId, StudioModelReadiness aReadiness = StudioModelReadiness.Verified) => new()
            {
                VersionId = aId, ModelName = aId, Kind = StudioModelKind.SpeechOut, Engine = LibraryVoiceModelSource.SpeakEngine, Readiness = aReadiness,
                Tasks = [new StudioModelTask { Task = Models.Enums.GenerationTaskType.TextToSpeech }], Parts = [new StudioModelPart { FileName = Path.GetFileName(vFile), LocalPath = vFile }],
            };
            async Task<StudioErrorCode?> CodeAsync(IReadOnlyList<StudioModelVersion> aHere, string? aAsked)
            {
                try
                {
                    await new LibraryVoiceModelSource(new StandInModelLibrary([.. aHere]), null).ResolveAsync(VoiceRoles.Speak, aAsked);
                    return null;
                }
                catch (VoiceFaultException vProblem)
                {
                    return vProblem.Error.Code;
                }
            }

            Assert.Null(await CodeAsync([Version("a")], null));
            Assert.Equal(StudioErrorCode.ModelNotReady, await CodeAsync([], null));
            Assert.Equal(StudioErrorCode.ModelNotReady, await CodeAsync([Version("a"), Version("b")], null));
            Assert.Null(await CodeAsync([Version("a"), Version("b")], "b"));
            Assert.Equal(StudioErrorCode.ModelNotReady, await CodeAsync([Version("a", StudioModelReadiness.Available)], "a"));
            Assert.Equal(StudioErrorCode.ModelIncompatible, await CodeAsync([Version("a") with { Engine = "another" }], "a"));
            Assert.Equal(StudioErrorCode.NotAvailable, (await Assert.ThrowsAsync<VoiceFaultException>(() => new LibraryVoiceModelSource(null, null).ResolveAsync(VoiceRoles.Speak, "a"))).Error.Code);
        }
        finally
        {
            File.Delete(vFile);
        }
    }

    private static VoiceJob Job(string aText) => new(VoiceRoles.Speak, null, "user-a", "a line", () => new JsonObject { ["op"] = "speak", ["text"] = aText, ["voice"] = "meera" });

    internal static async Task UntilAsync(Func<bool> aDone)
    {
        var vUntil = DateTime.UtcNow.AddSeconds(15);
        while (!aDone())
        {
            Assert.True(DateTime.UtcNow < vUntil, "it did not happen in 15 seconds");
            await Task.Delay(20);
        }
    }

    private sealed class PlainFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string aName) => new();
    }

    /// <summary>A program of somebody else on a free port of this Mac.</summary>
    private sealed class SmallServer : IAsyncDisposable
    {
        private readonly TcpListener objListener = new(IPAddress.Loopback, 0);
        private readonly Task objWork;

        public SmallServer(Func<string, string> aAnswer)
        {
            objListener.Start();
            Address = "http://127.0.0.1:" + ((IPEndPoint)objListener.LocalEndpoint).Port;
            objWork = Task.Run(async () =>
            {
                while (true)
                {
                    using var vClient = await objListener.AcceptTcpClientAsync();
                    await using var vStream = vClient.GetStream();
                    var vBuffer = new byte[65536];
                    var vRead = await vStream.ReadAsync(vBuffer);
                    var vLine = Encoding.UTF8.GetString(vBuffer, 0, vRead).Split("\r\n")[0];
                    lock (Asked)
                    {
                        Asked.Add(vLine);
                    }

                    var vBody = Encoding.UTF8.GetBytes(aAnswer(vLine));
                    await vStream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {vBody.Length}\r\nConnection: close\r\n\r\n"));
                    await vStream.WriteAsync(vBody);
                }
            });
        }

        public string Address { get; }

        public List<string> Asked { get; } = [];

        public async ValueTask DisposeAsync()
        {
            objListener.Dispose();
            await Task.WhenAny(objWork, Task.Delay(1000));
        }
    }
}
