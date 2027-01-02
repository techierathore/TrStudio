using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TrStudio.Engine.Providers.LocalVoice;
using TrStudio.Models.Services;
using TrStudio.Tests.Unit.StudioContracts;

namespace TrStudio.Tests.Unit.LocalVoice;

/// <summary>
/// A disposable voice component: the worker that ships in the app (tools/local-voice/component/worker.py) with made-up engines in place of the
/// models. Nothing is loaded, downloaded or opened on the network. What the helper does is told by words in the text, and it writes what happened to a log.
/// </summary>
internal sealed class FakeVoice : IAsyncDisposable
{
    private static readonly Lazy<string> Python = new(() =>
    {
        using var vAsk = Process.Start(new ProcessStartInfo("/usr/bin/env") { ArgumentList = { "python3", "-c", "import sys; print(sys.executable)" }, RedirectStandardOutput = true })!;
        return vAsk.StandardOutput.ReadToEnd().Trim();
    });

    public FakeVoice(IHeavyModelQueue? aQueue = null, bool aHasQueue = true)
    {
        Folder = Path.Combine(TestTemp.Root, "trstudio-voice-tests", Guid.NewGuid().ToString("N"));
        Component = Path.Combine(Folder, "voice");
        Directory.CreateDirectory(Component);
        File.Copy(Path.Combine(Repository(), "tools", "local-voice", "component", "worker.py"), Path.Combine(Component, "worker.py"));
        File.WriteAllText(Path.Combine(Component, "engines.py"), Engines);
        File.WriteAllText(Path.Combine(Component, "run"), Run.Replace("PYTHON", Python.Value, StringComparison.Ordinal));
        File.SetUnixFileMode(Path.Combine(Component, "run"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Seal();
        Options = new LocalVoiceOptions
        {
            ComponentFolder = Component, WorkFolder = Path.Combine(Folder, "work"), StartWait = TimeSpan.FromSeconds(15), StopWait = TimeSpan.FromSeconds(1), LoadWait = TimeSpan.FromSeconds(15), TurnWait = TimeSpan.FromSeconds(30),
        };
        Queue = aHasQueue ? aQueue ?? new StandInHeavyModelQueue() : null;
        Runtime = new LocalVoiceRuntime(Options, NullLogger<LocalVoiceRuntime>.Instance);
        Engine = new LocalVoiceEngine(Runtime, Models, () => Queue, Options, NullLogger<LocalVoiceEngine>.Instance);
    }

    public string Folder { get; }

    public string Component { get; }

    public LocalVoiceOptions Options { get; }

    public IHeavyModelQueue? Queue { get; }

    public FakeModels Models { get; } = new();

    public LocalVoiceRuntime Runtime { get; }

    public LocalVoiceEngine Engine { get; }

    /// <summary>How the next start behaves: wrong, hang, die, die-once, garbage, late.</summary>
    public string Mode
    {
        set => File.WriteAllText(Path.Combine(Component, "mode"), value);
    }

    /// <summary>What the helpers wrote down.</summary>
    public string[] Log(string aWhat)
    {
        var vPath = Path.Combine(Component, "log.txt");
        return File.Exists(vPath) ? File.ReadAllLines(vPath).Where(aLine => aLine.StartsWith(aWhat + " ", StringComparison.Ordinal)).Select(aLine => aLine[(aWhat.Length + 1)..]).ToArray() : [];
    }

    /// <summary>Every process a helper of this component was or started.</summary>
    public int[] Processes => Log("start").Concat(Log("child")).Select(aLine => int.Parse(aLine.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture)).ToArray();

    /// <summary>The ones that still run. A process that ended a moment ago is given a second to be gone.</summary>
    public async Task<int[]> SurvivorsAsync()
    {
        var vUntil = DateTime.UtcNow.AddSeconds(3);
        while (true)
        {
            var vAlive = Processes.Where(IsAlive).ToArray();
            if (vAlive.Length == 0 || DateTime.UtcNow > vUntil)
            {
                return vAlive;
            }

            await Task.Delay(50);
        }
    }

    public static bool IsAlive(int aProcess)
    {
        using var vAsk = Process.Start(new ProcessStartInfo("/bin/ps") { ArgumentList = { "-o", "stat=", "-p", aProcess.ToString(System.Globalization.CultureInfo.InvariantCulture) }, RedirectStandardOutput = true })!;
        var vState = vAsk.StandardOutput.ReadToEnd().Trim();
        return vState.Length > 0 && !vState.StartsWith('Z');
    }

    /// <summary>Writes the manifest over the files as they are now.</summary>
    public void Seal(string aProgram = "run") => File.WriteAllText(Path.Combine(Component, VoiceComponent.ManifestName), JsonSerializer.Serialize(new
    {
        name = VoiceComponent.ComponentName, protocol = VoiceComponent.Protocol, version = "test", program = aProgram, arguments = Array.Empty<string>(),
        startFiles = new[] { "run", "worker.py", "engines.py" }.Select(aFile => new { path = aFile, sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(Component, aFile)))) }).ToArray(),
    }));

    public async ValueTask DisposeAsync()
    {
        await Engine.DisposeAsync();
        await Runtime.DisposeAsync();
        var vLeft = await SurvivorsAsync();
        Directory.Delete(Folder, recursive: true);
        Assert.True(vLeft.Length == 0, "helpers were left running: " + string.Join(", ", vLeft));
    }

    public static string Repository()
    {
        var vFolder = new DirectoryInfo(AppContext.BaseDirectory);
        while (vFolder is not null && !File.Exists(Path.Combine(vFolder.FullName, "tools", "local-voice", "component", "worker.py")))
        {
            vFolder = vFolder.Parent;
        }

        return vFolder?.FullName ?? throw new DirectoryNotFoundException("The repository was not found.");
    }

    private const string Run = """
        #!/bin/sh
        here="$(dirname "$0")"
        echo "start $$ $*" >> "$here/log.txt"
        mode="$(cat "$here/mode" 2>/dev/null)"
        case "$mode" in
          hang) exec /bin/sleep 300 ;;
          die) exit 3 ;;
          die-once) echo ok > "$here/mode"; exit 3 ;;
          garbage) printf 'HTTP/1.1 200 OK\r\n\r\nhello'; exec /bin/sleep 300 ;;
          wrong) read line; printf '{"id":1,"kind":"hello","last":true,"name":"trstudio-voice","protocol":1,"role":"speak","nonce":"0","pid":%s,"bytes":0}\n' "$$"; exec /bin/sleep 300 ;;
          late) /bin/sleep 0.7 ;;
        esac
        exec "PYTHON" -I -B -X utf8 "$here/worker.py" "$@"
        """;

    private const string Engines = """
        import array, math, os, socket, subprocess, time
        HERE = os.path.dirname(os.path.abspath(__file__))

        def note(line):
            with open(os.path.join(HERE, "log.txt"), "a") as f:
                f.write(line + "\n")

        def once(name):
            path = os.path.join(HERE, name)
            if os.path.exists(path):
                os.remove(path)
                return True
            return False

        def tone(seconds, rate=24000):
            return array.array("h", [int(9000 * math.sin(i * 0.06)) for i in range(int(seconds * rate))]).tobytes()

        def outside():
            tries = {"connect": lambda: socket.socket().connect(("127.0.0.1", 9)), "name": lambda: socket.getaddrinfo("localhost", 9), "port": lambda: socket.socket().bind(("127.0.0.1", 0))}
            for name, one in tries.items():
                try:
                    one()
                    note(f"outside {name} done")
                except OSError as e:
                    note(f"outside {name} {type(e).__name__}")

        def load(role, engine, folder, files, component):
            note(f"load {role} {engine} {os.getpid()}")
            if once("crash-on-load"):
                os._exit(9)
            if once("fail-on-load"):
                raise ValueError("a broken file")
            for name in sorted(os.environ):
                note(f"env {name}={os.environ[name]}")
            return Fake(role)

        class Fake:
            def __init__(self, role):
                self.role = role

            def speak(self, head, sample, check):
                note(f"speak {self.role} {len(sample)} {head['text']}")
                for word in head["text"].split():
                    if word == "helper":
                        note(f"child {subprocess.Popen(['/bin/sleep', '300']).pid}")
                    if word == "crash" or (word == "crash-once" and once("crash-once")):
                        os._exit(7)
                    if word == "stubborn":
                        time.sleep(60)
                    if word == "slow":
                        for _ in range(200):
                            check()
                            time.sleep(0.05)
                    if word == "outside":
                        outside()
                    if word == "fail":
                        raise ValueError("no such word")
                    if word == "print":
                        print("a library says something on its output", flush=True)
                    yield tone(0.05), 24000
                note("spoke " + head["text"])

            def to_16k(self, pcm, rate):
                return pcm

            def hear(self, pcm, language, check):
                note(f"hear {len(pcm)}")
                return "namaste", language or "hi"

            def compare(self, sound, text, language, by_piece, check):
                note(f"check {len(sound)} {text}")
                found = {"heard": text, "match": 100, "same": True, "letters": 100}
                if by_piece:
                    found.update(times=[[text, 0.1, 0.9]], timesPieces=[[text, 0.1, 0.9]], heardPieces=text)
                return found
        """;
}

/// <summary>Models that are here without any file.</summary>
internal sealed class FakeModels : IVoiceModelSource
{
    public Dictionary<string, string> Versions { get; } = new() { [VoiceRoles.Speak] = "speak-1", [VoiceRoles.Copy] = "copy-1", [VoiceRoles.Listen] = "listen-1" };

    public Task<VoiceModel> ResolveAsync(string aRole, string? aVersionId, CancellationToken aCancellationToken = default)
        => Task.FromResult(new VoiceModel(aVersionId ?? Versions[aRole], "fake", "/nowhere", new Dictionary<string, string>(), 1000));
}
