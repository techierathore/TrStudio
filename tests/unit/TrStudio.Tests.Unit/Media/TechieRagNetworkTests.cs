using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Media.TechieRag;

namespace TrStudio.Tests.Unit.Media;

/// <summary>Runs alone, so no other test's connections are counted as TechieRag's.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class NetworkWatchCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Network watch";
}

/// <summary>Runs only when TechieRag's picture model is on this Mac; otherwise skipped with that reason, never passed.</summary>
public sealed class PictureModelFactAttribute : FactAttribute
{
    public PictureModelFactAttribute()
    {
        if (new TechieRagMedia(NullLogger<TechieRagMedia>.Instance).CheckOnDisk(TechieRagModel.Picture) is { } vMissing)
        {
            Skip = $"TechieRag's picture model is not on this Mac ({vMissing}), so no picture can be made without fetching it.";
        }
    }
}

/// <summary>Runs only when TechieRag's picture and talking-shot models are both on this Mac; otherwise skipped with that reason, never passed.</summary>
public sealed class TalkingModelFactAttribute : FactAttribute
{
    public TalkingModelFactAttribute()
    {
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance);
        if ((vMedia.CheckOnDisk(TechieRagModel.Picture) ?? vMedia.CheckOnDisk(TechieRagModel.TalkingShot)) is { } vMissing)
        {
            Skip = $"TechieRag's models are not both on this Mac ({vMissing}), so no shot can be made without fetching them.";
        }
        else if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "h3_shaders.metal")))
        {
            // Owner run of 31 Dec 2026: the Mac app carries TechieRag's H3 shader file; this test project's build does not copy it yet.
            Skip = "TechieRag's H3 shader file (h3_shaders.metal) is not in the test build, so no talking shot can be made here; the installed app's watch stands in.";
        }
    }
}

/// <summary>
/// REQ-NFR-037 (BRD-372; Codex review of 30 Dec 2026, finding 9): a picture or shot made through TechieRag never leaves this Mac, and the
/// only thing TechieRag sends out is the model fetch from Hugging Face, with the saved key if there is one. Every web request this program
/// starts and every connection it opens are watched while TechieRag works; a web request is stopped before it leaves, so nothing is fetched.
/// </summary>
[Collection(NetworkWatchCollection.Name)]
public sealed class TechieRagNetworkTests : IDisposable
{
    private const string Key = "test-key-not-a-real-one";
    private readonly string strFolder = Path.Combine(TestTemp.Root, "techierag-network-" + Guid.NewGuid().ToString("N"));

    public TechieRagNetworkTests() => Directory.CreateDirectory(strFolder);

    public void Dispose()
    {
        if (Directory.Exists(strFolder))
        {
            Directory.Delete(strFolder, true);
        }
    }

    [Fact(DisplayName = "REQ-NFR-037 the only place TechieRag's model fetch goes is huggingface.co, with the saved key, and nothing is fetched in the test")]
    public async Task TheFetchGoesOnlyToHuggingFace()
    {
        var vKeys = Substitute.For<ITechieRagKeySource>();
        vKeys.GetHuggingFaceKeyAsync().Returns(Key);
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, vKeys, null, Path.Combine(strFolder, "models"), new ComfyRunGate());
        using var vWatch = new NetworkWatch(aStopRequests: true);

        var vId = vMedia.StartFetch(TechieRagModel.Picture);
        var vEnd = await UntilOverAsync(vMedia, vId);

        Assert.NotEmpty(vWatch.Requests);
        Assert.All(vWatch.Requests, aAsked =>
        {
            Assert.Equal("https", aAsked.Uri.Scheme);
            Assert.Equal("huggingface.co", aAsked.Uri.Host);
            Assert.Equal($"Bearer {Key}", aAsked.Authorization);
        });
        Assert.Empty(vWatch.Connections);
        Assert.Equal("failed", vEnd.State);
        var vModels = Path.Combine(strFolder, "models");
        Assert.True(!Directory.Exists(vModels) || !Directory.EnumerateFiles(vModels, "*", SearchOption.AllDirectories).Any(), "nothing may be fetched in the test");
    }

    /// <summary>
    /// What a picture sends out while its model is already on this Mac. TechieRag 1.2.3 asks huggingface.co for the model's file list before
    /// every picture and shot (filed in the TechieRag feedback, 30 Dec 2026); that ask is all that goes out, and nothing of the picture.
    /// </summary>
    [PictureModelFact(DisplayName = "REQ-NFR-037 a picture with its model on this Mac sends out only TechieRag's ask for the model's file list on huggingface.co, nothing of the picture")]
    public async Task APictureSendsOutOnlyTheModelListAsk()
    {
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, null, null, null, new ComfyRunGate());
        using var vWatch = new NetworkWatch(aStopRequests: true);
        var vPrompt = "a red kite over a green field, cartoon";

        var vEnd = await vMedia.MakePictureAsync(new TechieRagPicture(vPrompt, Path.Combine(strFolder, "picture.png")), "NFR-037 test", null, CancellationToken.None);

        var vAsked = Assert.Single(vWatch.Requests);
        Assert.Equal("https://huggingface.co", vAsked.Uri.GetLeftPart(UriPartial.Authority));
        Assert.StartsWith("/api/models/", vAsked.Uri.AbsolutePath, StringComparison.Ordinal);
        Assert.Contains("/tree/", vAsked.Uri.AbsolutePath, StringComparison.Ordinal);
        Assert.DoesNotContain("kite", vAsked.Uri.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Null(vAsked.Authorization);
        Assert.Empty(vWatch.Connections);
        // The ask was stopped here, so TechieRag 1.2.3 makes no picture: it cannot make one with no network (filed upstream).
        Assert.Equal("failed", vEnd.State);
    }

    /// <summary>
    /// Codex re-check of 31 Dec 2026: the test above stops at the first request, so it never sees a finished picture. Here nothing is
    /// stopped: the picture is made to the end, and every connection the program opens meanwhile must be one of the web connections
    /// to huggingface.co, and no request may carry the prompt.
    /// </summary>
    [PictureModelFact(DisplayName = "REQ-NFR-037 a finished TechieRag picture opened connections only to huggingface.co, and nothing of the picture went out")]
    public async Task AFinishedPictureWentOnlyToHuggingFace()
    {
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, null, null, null, new ComfyRunGate());
        using var vWatch = new NetworkWatch(aStopRequests: false);
        var vPicture = Path.Combine(strFolder, "finished.png");

        var vEnd = await vMedia.MakePictureAsync(new TechieRagPicture("a red kite over a green field, cartoon", vPicture), "NFR-037 test", null, CancellationToken.None);

        Assert.Equal("done", vEnd.State);
        Assert.True(new FileInfo(vPicture).Length > 1000, "the picture must be made to the end");
        Assert.All(vWatch.Requests, aAsked =>
        {
            Assert.Equal("https://huggingface.co", aAsked.Uri.GetLeftPart(UriPartial.Authority));
            Assert.DoesNotContain("kite", aAsked.Uri.ToString(), StringComparison.OrdinalIgnoreCase);
        });
        var vHuggingFace = vWatch.WebConnections.Where(aOpen => aOpen.Host == "huggingface.co").Select(aOpen => aOpen.Address).ToHashSet();
        Assert.All(vWatch.WebConnections, aOpen => Assert.Equal("huggingface.co", aOpen.Host));
        Assert.All(vWatch.Connections, aOpen => Assert.Contains(NetworkWatch.AddressOf(aOpen), vHuggingFace));
        Assert.Equal(vWatch.Connections.Count, vWatch.WebConnections.Count);
        WatchNote.Write("picture", vWatch.Requests.Select(aAsked => aAsked.Uri.GetLeftPart(UriPartial.Path)), vWatch.WebConnections.Select(aOpen => $"{aOpen.Host} {aOpen.Address}"));
    }

    /// <summary>Codex re-check of 31 Dec 2026: a talking shot made to the end, with a voice sample, watched the same way.</summary>
    [TalkingModelFact(DisplayName = "REQ-NFR-037 a finished TechieRag talking shot opened connections only to huggingface.co, and nothing of the shot went out")]
    public async Task AFinishedTalkingShotWentOnlyToHuggingFace()
    {
        var vMedia = new TechieRagMedia(NullLogger<TechieRagMedia>.Instance, null, null, null, new ComfyRunGate());
        var vFace = Path.Combine(strFolder, "face.png");
        Assert.Equal("done", (await vMedia.MakePictureAsync(new TechieRagPicture("a smiling cartoon boy facing the camera, plain wall", vFace), "NFR-037 face", null, CancellationToken.None)).State);
        var vVoice = Path.Combine(strFolder, "voice.wav");
        File.WriteAllBytes(vVoice, Tone(2.5));
        var vShot = Path.Combine(strFolder, "shot.mp4");
        using var vWatch = new NetworkWatch(aStopRequests: false);

        var vEnd = await vMedia.MakeShotAsync(new TechieRagShot("The boy says \"namaste\" to the camera.", [vFace], [vVoice], vShot, Seconds: 2.5, Steps: 8), "NFR-037 shot", null, CancellationToken.None);

        Assert.True(vEnd.State == "done", vEnd.Line);
        Assert.True(new FileInfo(vShot).Length > 1000, "the shot must be made to the end");
        Assert.All(vWatch.Requests, aAsked =>
        {
            Assert.Equal("https://huggingface.co", aAsked.Uri.GetLeftPart(UriPartial.Authority));
            Assert.DoesNotContain("namaste", aAsked.Uri.ToString(), StringComparison.OrdinalIgnoreCase);
        });
        var vHuggingFace = vWatch.WebConnections.Where(aOpen => aOpen.Host == "huggingface.co").Select(aOpen => aOpen.Address).ToHashSet();
        Assert.All(vWatch.WebConnections, aOpen => Assert.Equal("huggingface.co", aOpen.Host));
        Assert.All(vWatch.Connections, aOpen => Assert.Contains(NetworkWatch.AddressOf(aOpen), vHuggingFace));
        WatchNote.Write("talking-shot", vWatch.Requests.Select(aAsked => aAsked.Uri.GetLeftPart(UriPartial.Path)), vWatch.WebConnections.Select(aOpen => $"{aOpen.Host} {aOpen.Address}"));
    }

    /// <summary>A plain 16 kHz mono tone of the given length, as a WAV.</summary>
    private static byte[] Tone(double aSeconds)
    {
        const int Rate = 16000;
        var vCount = (int)(Rate * aSeconds);
        using var vStream = new MemoryStream();
        using var vWriter = new BinaryWriter(vStream);
        vWriter.Write("RIFF"u8.ToArray()); vWriter.Write(36 + vCount * 2); vWriter.Write("WAVEfmt "u8.ToArray());
        vWriter.Write(16); vWriter.Write((short)1); vWriter.Write((short)1); vWriter.Write(Rate); vWriter.Write(Rate * 2); vWriter.Write((short)2); vWriter.Write((short)16);
        vWriter.Write("data"u8.ToArray()); vWriter.Write(vCount * 2);
        for (var vAt = 0; vAt < vCount; vAt++)
        {
            vWriter.Write((short)(Math.Sin(2 * Math.PI * 220 * vAt / Rate) * 8000));
        }

        vWriter.Flush();
        return vStream.ToArray();
    }

    [Fact(DisplayName = "REQ-NFR-037 the watch reads a socket's address the way the web connection names it")]
    public void TheWatchReadsAnAddress()
    {
        Assert.Equal("18.164.52.75", NetworkWatch.AddressOf("InterNetwork:16:{1,187,18,164,52,75,0,0,0,0,0,0,0,0}"));
        Assert.Equal("2600:9000:2000::1", NetworkWatch.AddressOf("InterNetworkV6:28:{1,187,0,0,0,0,38,0,144,0,32,0,0,0,0,0,0,0,0,0,0,1,0,0,0,0}"));
    }

    /// <summary>What a finished run saw, kept under the ignored test output for the run notes.</summary>
    private static class WatchNote
    {
        public static void Write(string aName, IEnumerable<string> aRequests, IEnumerable<string> aConnections)
            => File.WriteAllLines(Path.Combine(TestTemp.Root, $"nfr-037-{aName}.txt"), aRequests.Select(aLine => "request " + aLine).Concat(aConnections.Select(aLine => "connection " + aLine)));
    }

    private static async Task<TechieRagStatus> UntilOverAsync(TechieRagMedia aMedia, string aId)
    {
        var vUntil = DateTime.UtcNow.AddMinutes(2);
        while (DateTime.UtcNow < vUntil)
        {
            if (aMedia.Get(aId) is { IsOver: true } vStatus)
            {
                return vStatus;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("The fetch did not end.");
    }

    /// <summary>Every web request this program starts (stopped before it leaves, when asked) and every connection it opens.</summary>
    private sealed class NetworkWatch : EventListener, IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
    {
        private readonly bool blnStop;
        private readonly IDisposable objAll;
        private readonly ConcurrentQueue<IDisposable> objSubscriptions = new();

        public NetworkWatch(bool aStopRequests)
        {
            blnStop = aStopRequests;
            objAll = DiagnosticListener.AllListeners.Subscribe(this);
        }

        public ConcurrentQueue<(Uri Uri, string? Authorization)> Requests { get; } = new();

        public ConcurrentQueue<string> Connections { get; } = new();

        /// <summary>The web connections the program's HTTP stack opened: the host asked for and the address it reached.</summary>
        public ConcurrentQueue<(string Host, string Address)> WebConnections { get; } = new();

        /// <summary>The IP address in a socket event's address ("InterNetwork:16:{port,port,a,b,c,d,...}").</summary>
        public static string AddressOf(string aSocket)
        {
            var vOpen = aSocket.IndexOf('{');
            var vBytes = aSocket[(vOpen + 1)..aSocket.IndexOf('}')].Split(',').Select(byte.Parse).ToArray();
            return aSocket.StartsWith("InterNetworkV6", StringComparison.Ordinal)
                ? new System.Net.IPAddress(vBytes[6..22]).ToString()
                : new System.Net.IPAddress(vBytes[2..6]).ToString();
        }

        public override void Dispose()
        {
            objAll.Dispose();
            while (objSubscriptions.TryDequeue(out var vSubscription))
            {
                vSubscription.Dispose();
            }

            base.Dispose();
        }

        void IObserver<DiagnosticListener>.OnNext(DiagnosticListener aListener)
        {
            if (aListener.Name == "HttpHandlerDiagnosticListener")
            {
                objSubscriptions.Enqueue(aListener.Subscribe(this));
            }
        }

        void IObserver<KeyValuePair<string, object?>>.OnNext(KeyValuePair<string, object?> aEvent)
        {
            if (aEvent.Key is not ("System.Net.Http.HttpRequestOut.Start" or "System.Net.Http.Request"))
            {
                return;
            }

            if (aEvent.Value?.GetType().GetProperty("Request")?.GetValue(aEvent.Value) is not HttpRequestMessage { RequestUri: { } vUri } vRequest)
            {
                return;
            }

            if (!Requests.Any(aAsked => ReferenceEquals(aAsked.Uri, vUri)))
            {
                Requests.Enqueue((vUri, vRequest.Headers.Authorization?.ToString()));
            }

            if (blnStop)
            {
                throw new HttpRequestException("REQ-NFR-037 test: the request was stopped before it left this Mac.");
            }
        }

        protected override void OnEventSourceCreated(EventSource aSource)
        {
            if (aSource.Name is "System.Net.Sockets" or "System.Net.Http")
            {
                EnableEvents(aSource, EventLevel.Informational);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs aEvent)
        {
            if (aEvent.EventName == "ConnectStart")
            {
                Connections.Enqueue(string.Join(" ", aEvent.Payload ?? []));
            }
            else if (aEvent.EventName == "ConnectionEstablished" && aEvent.PayloadNames is { } vNames && aEvent.Payload is { } vValues)
            {
                string Value(string aName) => vNames.IndexOf(aName) is var vAt and >= 0 ? vValues[vAt]?.ToString() ?? string.Empty : string.Empty;
                var vAddress = Value("remoteAddress");
                WebConnections.Enqueue((Value("host"), System.Net.IPAddress.TryParse(vAddress, out var vIp) ? (vIp.IsIPv4MappedToIPv6 ? vIp.MapToIPv4() : vIp).ToString() : vAddress));
            }
        }

        void IObserver<DiagnosticListener>.OnCompleted()
        {
        }

        void IObserver<DiagnosticListener>.OnError(Exception aError)
        {
        }

        void IObserver<KeyValuePair<string, object?>>.OnCompleted()
        {
        }

        void IObserver<KeyValuePair<string, object?>>.OnError(Exception aError)
        {
        }
    }
}
