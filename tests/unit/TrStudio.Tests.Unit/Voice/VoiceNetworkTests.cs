using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Globalization;
using TrStudio.Models.Contracts;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.Media;

namespace TrStudio.Tests.Unit.Voice;

/// <summary>
/// REQ-NFR-039: nothing spoken, heard or copied by the app's own voice leaves this Mac. Every web request and connection of the app is watched while a
/// line is spoken, a recording is kept and copied, and a sentence is heard; and the helper, asked to connect somewhere, may not.
/// </summary>
[Collection(NetworkWatchCollection.Name)]
public sealed class VoiceNetworkTests
{
    [Fact(DisplayName = "REQ-NFR-039 speaking, copying a voice and listening send nothing out, and a helper that tries to connect is stopped")]
    public async Task NothingLeavesThisMac()
    {
        await using var vKit = await StudioVoiceServiceTests.Kit.StartAsync();
        using var vWatch = new Watch();

        var vSaid = await vKit.SpeakAsync(new StudioSpeakRequest { Text = "namaste outside", VoiceId = "hi-meera", Language = "hi", KeepInLibrary = true });
        var (vClone, _) = await vKit.CloneAsync(null, "a disposable recording");
        var vCopied = await vKit.SpeaksAsync(vClone);
        var vHeard = new List<StudioListenEvent>();
        await foreach (var vEvent in vKit.Service<IStudioVoiceService>().ListenAsync(new StudioListenRequest { SessionId = Guid.NewGuid(), Language = "hi" }, SoundAsync(), "user-a"))
        {
            vHeard.Add(vEvent);
        }

        Assert.Equal(StudioSpeakEventKind.Completed, vSaid[^1].Kind);
        Assert.True(vCopied);
        Assert.Equal(StudioListenEventKind.Completed, vHeard[^1].Kind);
        Assert.Empty(vWatch.Seen);
        Assert.Equal(["connect PermissionError", "name PermissionError", "port PermissionError"], vKit.Voice.Log("outside"));
        foreach (var vHelper in vKit.Voice.Log("start").Select(aLine => aLine.Split(' ')[0]).Where(aId => LocalVoice.FakeVoice.IsAlive(int.Parse(aId, CultureInfo.InvariantCulture))))
        {
            Assert.Equal(string.Empty, OpenNetworkFiles(vHelper));
        }
    }

    [Fact(DisplayName = "REQ-NFR-039 the watch itself notices a connection, so an empty list means something")]
    public async Task TheWatchNotices()
    {
        using var vWatch = new Watch();
        using var vClient = new HttpClient();
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => vClient.GetAsync("http://127.0.0.1:9/"));
        Assert.NotEmpty(vWatch.Seen);
    }

    private static string OpenNetworkFiles(string aProcess)
    {
        using var vAsk = Process.Start(new ProcessStartInfo("/usr/sbin/lsof") { ArgumentList = { "-n", "-P", "-a", "-p", aProcess, "-i" }, RedirectStandardOutput = true, RedirectStandardError = true })!;
        return vAsk.StandardOutput.ReadToEnd().Trim();
    }

    private static async IAsyncEnumerable<ReadOnlyMemory<byte>> SoundAsync()
    {
        for (var vPiece = 0; vPiece < 14; vPiece++)
        {
            await Task.Yield();
            yield return Enumerable.Range(0, 1600).SelectMany(aAt => BitConverter.GetBytes((short)(vPiece < 5 ? 9000 * Math.Sin(aAt * 0.1) : 0))).ToArray();
        }
    }

    /// <summary>Every connection this program opens, and every web request but the app's own (trstudio.local is answered in the program, with no connection).</summary>
    private sealed class Watch : EventListener
    {
        public ConcurrentQueue<string> Seen { get; } = new();

        protected override void OnEventSourceCreated(EventSource aSource)
        {
            if (aSource.Name is "System.Net.Sockets" or "System.Net.Http")
            {
                EnableEvents(aSource, EventLevel.Informational);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs aEvent)
        {
            if (aEvent.EventName == "ConnectStart" || (aEvent.EventName == "RequestStart" && aEvent.Payload is not [_, "trstudio.local", ..]))
            {
                Seen.Enqueue(aEvent.EventName + " " + string.Join(' ', aEvent.Payload ?? []));
            }
        }
    }
}
