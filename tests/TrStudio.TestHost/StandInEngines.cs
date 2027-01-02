using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Globalization;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using TrStudio.InProcess;
using TrStudio.Models.Contracts;
using TrStudio.Models.Enums;
using TrStudio.Models.Repositories;
using TrStudio.Models.Services;

namespace TrStudio.TestHost;

/// <summary>TEST ONLY: tiny offline stand-ins for this Mac's model library, generation and voice. They make real picture, sound and video files with ffmpeg.</summary>
internal static class StandInEngines
{
    private static EngineHost? objHost;
    private static FakeLocalGeneration objGeneration = null!;
    private static FakeLocalVoice objVoice = null!;
    private static FakeLocalLibrary objLibrary = null!;
    private static volatile string objFail = string.Empty;
    private static volatile string objHold = string.Empty;
    private static int objSlide;

    public static void Add(IServiceCollection aServices, string aFolder)
    {
        Directory.CreateDirectory(aFolder);
        FakeLocalVoice.WordsFile = Path.Combine(aFolder, "stand-in-words.txt");
        objVoice = new FakeLocalVoice();
        objLibrary = new FakeLocalLibrary();
        objLibrary.Versions.Add(LocalFakes.Version("test-tune", "Test Tune", StudioModelKind.Music, new StudioModelTask { Task = GenerationTaskType.TextToMusic, TakesPrompt = true, TakesSeed = true, Settings = [LocalFakes.Number("Seconds", 1, 300)] }));
        objGeneration = new FakeLocalGeneration(() => objHost!.Services.GetRequiredService<IAssetRepository>(), () => aFolder)
        {
            Make = MakeAsync,
            Fails = aRequest => objFail.Length > 0 && aRequest.Label.EndsWith(objFail, StringComparison.OrdinalIgnoreCase) ? new StudioError(StudioErrorCode.EngineFailed, "The engine ran out of memory.") : null,
            Before = async (aRequest, aStop) =>
            {
                while (objHold.Length > 0 && aRequest.Label.EndsWith(objHold, StringComparison.OrdinalIgnoreCase)) { await Task.Delay(100, aStop); }
            },
        };
        aServices.AddSingleton<IStudioModelLibrary>(objLibrary);
        aServices.AddSingleton<IStudioGenerationService>(objGeneration);
        aServices.AddSingleton<IStudioVoiceService>(objVoice);
    }

    public static void Map(WebApplication aApp, EngineHost aHost)
    {
        objHost = aHost;
        aApp.MapPost("/test/stand-in", (string? fail, string? hold, string? without, int? slide) =>
        {
            (objFail, objHold) = (fail ?? string.Empty, hold ?? string.Empty);
            Interlocked.Exchange(ref objSlide, slide ?? 0);
            objLibrary.Versions.Clear();
            objLibrary.Versions.AddRange(new[] { LocalFakes.Picture, LocalFakes.Talking, LocalFakes.Moving }.Where(aVersion => aVersion.VersionId != without));
            return Results.Ok();
        });
        aApp.MapGet("/test/stand-in", () =>
        {
            lock (objGeneration.Asked)
            {
                return Results.Ok(new
                {
                    spoken = objVoice.Spoken.Select(aLine => new { aLine.Text, aLine.VoiceId, aLine.CharacterId }).ToList(),
                    asked = objGeneration.Asked.Select(aRequest => new { task = aRequest.Task.ToString(), aRequest.Label, version = aRequest.ModelVersionId, people = aRequest.References.Select(aReference => aReference.PersonName).OfType<string>().Distinct().ToList() }).ToList(),
                });
            }
        });
        aApp.MapGet("/test/outside", () => Results.Ok(OutsideCalls.Seen.ToArray()));
        aApp.MapPost("/test/outside", (string note) => { OutsideCalls.Seen.Enqueue($"{DateTime.Now:HH:mm:ss.fff} -- {note}"); return Results.Ok(); });
    }

    private static async Task<string> MakeAsync(StudioGenerationRequest aRequest, IReadOnlyList<byte[]> aFiles, string aPath)
    {
        aPath += "-" + Guid.NewGuid().ToString("N")[..8];
        var vTone = (byte)(Math.Abs(aRequest.Label.GetHashCode(StringComparison.Ordinal)) % 120);
        if (aRequest.Task is GenerationTaskType.TextToImage or GenerationTaskType.ImageToImage)
        {
            var (vWidth, vHeight) = (aRequest.Settings.Width ?? 512, aRequest.Settings.Height ?? 512);
            using var vImage = new Image<Rgb24>(vWidth, vHeight);
            vImage.ProcessPixelRows(aRows =>
            {
                for (var vY = 0; vY < aRows.Height; vY++)
                {
                    var vRow = aRows.GetRowSpan(vY);
                    for (var vX = 0; vX < vRow.Length; vX++)
                    {
                        var vFace = Math.Pow((vX - (vWidth / 2.0)) / (vWidth / 5.0), 2) + Math.Pow((vY - (vHeight / 2.5)) / (vHeight / 6.0), 2) < 1;
                        vRow[vX] = vFace ? new Rgb24(214, 176, 150) : new Rgb24(vTone, (byte)(60 + (vY * 120 / vHeight)), 140);
                    }
                }
            });
            await vImage.SaveAsPngAsync(aPath + ".png");
            return aPath + ".png";
        }

        var vSeconds = (aRequest.Settings.Seconds ?? 5).ToString("0.###", CultureInfo.InvariantCulture);
        if (aRequest.Task == GenerationTaskType.TextToMusic)
        {
            await RunAsync($"-f lavfi -i \"sine=frequency=110:duration={vSeconds}\" -af volume=0.1 \"{aPath}.mp3\"");
            return aPath + ".mp3";
        }

        var vAt = aRequest.References.ToList().FindIndex(aReference => aReference.Role == StudioReferenceRole.Soundtrack);
        var vPicture = aRequest.References.ToList().FindIndex(aReference => aReference.Role is StudioReferenceRole.FirstFrame or StudioReferenceRole.SourcePicture);
        await File.WriteAllBytesAsync(aPath + "-first.png", aFiles[Math.Max(0, vPicture)]);
        if (vAt >= 0) { await File.WriteAllBytesAsync(aPath + "-sound.wav", aFiles[vAt]); }
        var vMove = "scale=480:864:force_original_aspect_ratio=increase,crop=480:864,drawbox=x='mod(t*90,440)':y=700:w=40:h=40:color=white:t=fill";
        // A broken movement, for as many silent clips as were asked for: the whole picture is white for three pictures.
        if (aRequest.Task == GenerationTaskType.ImageToVideo && Interlocked.Decrement(ref objSlide) >= 0) { vMove += ",drawbox=x=0:y=0:w=iw:h=ih:color=white:t=fill:enable='between(n,20,22)'"; }
        await RunAsync($"-loop 1 -framerate 24 -i \"{aPath}-first.png\" " + (vAt >= 0 ? $"-i \"{aPath}-sound.wav\" -c:a aac -b:a 128k " : string.Empty)
            + $"-t {vSeconds} -vf \"{vMove}\" -c:v libx264 -preset ultrafast -pix_fmt yuv420p \"{aPath}.mp4\"");
        return aPath + ".mp4";
    }

    private static async Task RunAsync(string aArguments)
    {
        using var vRun = Process.Start(new ProcessStartInfo("/opt/homebrew/bin/ffmpeg", "-y -loglevel error " + aArguments) { RedirectStandardError = true })!;
        var vError = await vRun.StandardError.ReadToEndAsync();
        await vRun.WaitForExitAsync();
        if (vRun.ExitCode != 0) { throw new InvalidOperationException(vError); }
    }
}

/// <summary>TEST ONLY: writes down every connection and web request this process begins.</summary>
internal sealed class OutsideCalls : EventListener
{
    public static ConcurrentQueue<string> Seen { get; } = new();

    protected override void OnEventSourceCreated(EventSource aSource)
    {
        if (aSource.Name is "System.Net.Http" or "System.Net.Sockets" or "System.Net.NameResolution") { EnableEvents(aSource, EventLevel.Informational); }
    }

    protected override void OnEventWritten(EventWrittenEventArgs aEvent)
    {
        if (aEvent.EventName is "RequestStart" or "ConnectStart" or "ResolutionStart")
        {
            Seen.Enqueue($"{DateTime.Now:HH:mm:ss.fff} {aEvent.EventSource.Name} {aEvent.EventName} {string.Join(' ', (aEvent.Payload ?? new([])).Take(4))}");
        }
    }
}
