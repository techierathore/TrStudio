using System.Text.Json.Nodes;
using TrStudio.Engine.Domain.Comfy;
using TrStudio.Engine.Domain.Install;
using TrStudio.Engine.Domain.RunPod.Pods;
using TrStudio.Engine.Infrastructure.ComfyServers;
using TrStudio.Models.Contracts;
using TrStudio.Models.Entities;

namespace TrStudio.Engine.Infrastructure.Install;

/// <summary>
/// A model install onto a ComfyUI server (REQ-FN-166, BRD-316, ADR-057): the server's TrStudio helper downloads the file straight into its
/// ComfyUI models folder (resumable), this app polls the helper for progress, speed and the end, and at the end asks ComfyUI itself for the
/// folder's list and confirms the file is there. A server with no helper, or a helper that does not answer, downloads nothing, and
/// never onto this Mac.
/// </summary>
public sealed class ServerModelInstaller
{
    /// <summary>How often the helper is asked for progress.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>How long a download on a RunPod computer may stay at the same size before it is started again where it stopped.</summary>
    public TimeSpan StallLimit { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>How long a download on a RunPod computer may stay slower than 2 MB/s before the screen says so (owner, 23 Dec 2026).</summary>
    public TimeSpan SlowLimit { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Maximum restarts per install, even when a stalled transfer intermittently advances.</summary>
    public const int StallRestarts = 5;

    // Keep the no-token choice and the original pod across pause, restart and resume.
    private const string PublicPrefix = "runpod-public:";
    internal static string PublicJob(string aPod) => PublicPrefix + aPod;
    internal static bool IsPublicJob(ModelInstallItem aItem) => aItem.HelperJobId?.StartsWith(PublicPrefix, StringComparison.Ordinal) == true;

    private const int LookFailuresAllowed = 15;

    private readonly HelperClient objHelper;
    private readonly IHttpClientFactory objHttp;
    private readonly RunPodComputerService? objRunPod;
    private readonly ComfyServerService? objServers;

    /// <summary>Initialises the installer.</summary>
    /// <param name="aHelper">The helper client.</param>
    /// <param name="aHttp">Factory of HTTP clients (for ComfyUI's folder list).</param>
    /// <param name="aRunPod">The RunPod computer service, for installs onto a RunPod computer (BRD-324).</param>
    /// <param name="aServers">The server check, run after an install so the new model is in the pickers at once (REQ-UI-193).</param>
    public ServerModelInstaller(HelperClient aHelper, IHttpClientFactory aHttp, RunPodComputerService? aRunPod = null, ComfyServerService? aServers = null)
    {
        objServers = aServers;
        objHelper = aHelper;
        objHttp = aHttp;
        objRunPod = aRunPod;
    }

    /// <summary>The plain reason nothing can be downloaded to this server, or null when its helper answers (checked before anything is queued).</summary>
    /// <param name="aServer">The server.</param>
    /// <param name="aFolder">The models folder wanted.</param>
    /// <param name="aCancellationToken">Cancellation token.</param>
    /// <returns>The sentence, or null.</returns>
    public async Task<string?> NoDownloadReasonAsync(ComfyServerContext aServer, string aFolder, CancellationToken aCancellationToken)
    {
        if (aServer.IsRunPod)
        {
            // A RunPod computer has no helper: RunPod's own run-a-command call puts the file there (BRD-324).
            return objRunPod is not null && aServer.Password.Length > 0 && await objRunPod.IsRunningAsync(aServer.RunPodPodId, aCancellationToken).ConfigureAwait(false)
                ? null
                : $"{aServer.Name} is stopped; nothing was downloaded. Start it on RunPod & Ops, then install again.";
        }

        if (!aServer.HasHelper)
        {
            return HelperClient.NoHelperMessage(aServer.Name, aFolder);
        }

        var vHealth = await objHelper.HealthAsync(aServer, aCancellationToken).ConfigureAwait(false);
        return vHealth.Reached ? null : HelperClient.NoHelperMessage(aServer.Name, aFolder) + " " + vHealth.Message;
    }

    /// <summary>
    /// Runs the install to its end: starts (or carries on) the helper's download, follows it, and confirms the file in ComfyUI's list. The
    /// item is updated as it goes and <paramref name="aPersist"/> is called each time a value changes.
    /// </summary>
    /// <param name="aItem">The install row.</param>
    /// <param name="aServer">The server.</param>
    /// <param name="aToken">The source's token, or null.</param>
    /// <param name="aPersist">Keeps the row.</param>
    /// <param name="aCancellationToken">Stops following (the helper is told to stop; its part is kept).</param>
    /// <returns>Null when the file is confirmed, else a plain failure.</returns>
    public async Task<string?> RunAsync(ModelInstallItem aItem, ComfyServerContext aServer, string? aToken, Func<ModelInstallItem, Task> aPersist, CancellationToken aCancellationToken)
    {
        var vFolder = aItem.Folder ?? "checkpoints";
        var vName = aItem.FileName ?? FileNameOf(aItem.DownloadUrl);
        var vReason = await NoDownloadReasonAsync(aServer, vFolder, aCancellationToken).ConfigureAwait(false);
        if (vReason is not null)
        {
            return vReason;
        }

        if (aServer.IsRunPod)
        {
            return await RunOnRunPodAsync(aItem, aServer, vFolder, vName, aToken, aPersist, aCancellationToken).ConfigureAwait(false);
        }

        string vId;
        try
        {
            var vStarted = await objHelper.JsonAsync(aServer, HttpMethod.Post, "/models/downloads", new { url = aItem.DownloadUrl, folder = vFolder, filename = vName, token = aToken }, HelperClient.QuickTimeout, aCancellationToken).ConfigureAwait(false);
            vId = (string?)vStarted["id"] ?? string.Empty;
        }
        catch (HelperException vException) when (vException.Message.Contains("is already in", StringComparison.Ordinal))
        {
            // The file is already there: only the confirmation is left.
            return await ConfirmAsync(aServer, vFolder, vName, aItem, aPersist, aCancellationToken).ConfigureAwait(false);
        }
        catch (HelperException vException)
        {
            return vException.Message;
        }

        aItem.HelperJobId = vId;
        await aPersist(aItem).ConfigureAwait(false);
        try
        {
            while (true)
            {
                await Task.Delay(PollInterval, aCancellationToken).ConfigureAwait(false);
                JsonNode vState;
                try
                {
                    vState = await objHelper.JsonAsync(aServer, HttpMethod.Get, "/models/downloads/" + vId, null, HelperClient.QuickTimeout, aCancellationToken).ConfigureAwait(false);
                }
                catch (HelperException vException)
                {
                    return $"{aServer.Name}'s helper stopped answering while the file was coming ({vException.Message}). Resume the install to carry on where it stopped.";
                }

                aItem.DownloadedBytes = (long?)vState["bytes"] ?? aItem.DownloadedBytes;
                aItem.TotalBytes = (long?)vState["total"] ?? aItem.TotalBytes;
                aItem.SpeedBytesPerSec = (double?)vState["bytesPerSecond"];
                await aPersist(aItem).ConfigureAwait(false);
                switch ((string?)vState["state"])
                {
                    case "done":
                        aItem.SpeedBytesPerSec = null;
                        return await ConfirmAsync(aServer, vFolder, vName, aItem, aPersist, aCancellationToken).ConfigureAwait(false);
                    case "failed":
                        return $"{aServer.Name}'s helper could not finish the download: {(string?)vState["message"]} Resume the install to carry on where it stopped.";
                    case "cancelled":
                        return "The download was stopped on the server.";
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Pause or cancel here: the helper keeps the part so a resume carries on.
            await StopAsync(aServer, vId).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// An install onto a RunPod computer (BRD-324): RunPod's run-a-command call finds the computer's ComfyUI folder, starts the download
    /// there in the background (carrying on a part if one is there), and is asked every few seconds how far it is; each look counts as
    /// use of the computer. One that stays at the same size is ended and started again from its part. At the end ComfyUI's own list
    /// confirms the file.
    /// </summary>
    private async Task<string?> RunOnRunPodAsync(ModelInstallItem aItem, ComfyServerContext aServer, string aFolder, string aName, string? aToken, Func<ModelInstallItem, Task> aPersist, CancellationToken aCancellationToken)
    {
        if (aName is "" or "." or ".." || aName.StartsWith('-') || aName.IndexOfAny(['/', '\\', '\'', '"', '`', '$']) >= 0 || aFolder.IndexOfAny(['\'', '"', '`', '$', '\\']) >= 0 || aFolder.Contains("..", StringComparison.Ordinal))
        {
            return "That file or folder name cannot be used on the RunPod computer.";
        }

        var vPod = aServer.RunPodPodId;
        string vModels;
        try
        {
            var vFind = await objRunPod!.ExecAsync(vPod, ["sh", "-c", "d=$(dirname \"$(find / -maxdepth 5 -type f -name main.py -path '*ComfyUI*' -not -path '*/custom_nodes/*' 2>/dev/null | head -1)\"); test -d \"$d/models\" && echo \"$d/models\""], 25, aCancellationToken).ConfigureAwait(false);
            vModels = vFind.Stdout.Trim();
            if (vModels.Length == 0)
            {
                return $"ComfyUI's models folder was not found on {aServer.Name}; nothing was downloaded.";
            }

            var vDir = vModels + "/" + aFolder;
            var vPart = Quote(aName + ".part");
            var vLog = Quote(aName + ".log");
            var vLock = Quote(aName + ".lock");
            // The worker and its streams inherit this exact file lock. Exit releases it even on a crash.
            // Print decimal bytes: awk's default scientific notation cannot be parsed as a long.
            var vLookScript = $$"""
                cd {{Quote(vDir)}} 2>/dev/null || { echo FAIL; exit 0; }
                exec 9>>{{vLock}}
                flock -n -E 75 9; state=$?
                if [ -f {{Quote(aName)}} ]; then echo DONE $(stat -c %s {{Quote(aName)}})
                elif [ "$state" = 75 ]; then
                  echo RUN $(stat -c %s {{vPart}}* 2>/dev/null | awk '{s+=$1} END {printf "%.0f",s}')
                elif [ "$state" = 0 ]; then
                  echo FAIL; tail -c 300 {{vLog}} 2>/dev/null || :
                else exit 1
                fi
                """;
            // Only signal the session whose leader holds this file's descriptor; wait for every writer to exit.
            var vStopScript = $$"""
                cd {{Quote(vDir)}} || exit 1
                exec 9>>{{vLock}}
                flock -n 9 && exit 0
                read -r pid < {{Quote(aName + ".pid")}} || exit 1
                case "$pid" in ''|*[!0-9]*|0|1) exit 1;; esac
                for sig in TERM KILL; do
                  if [ "/proc/$pid/fd/9" -ef {{vLock}} ]; then /bin/kill -"$sig" -- "-$pid"; fi
                  flock -w 3 9 && exit 0
                done
                exit 1
                """;

            async Task<RunPodExecResult> OnPodAsync(string aScript, CancellationToken aStop)
            {
                var vResult = await objRunPod!.ExecAsync(vPod, ["sh", "-c", aScript], 20, aStop).ConfigureAwait(false);
                if (vResult.TimedOut || vResult.ExitCode != 0)
                {
                    throw new RunPodApiException("The download command did not finish. Press Resume to reconnect to the file.");
                }

                return vResult;
            }

            // The download itself: the script placed on the computer once, called with the file's folder, name and address. The key goes
            // only in the call's values (RunPod's "env"), never in the command, so it is in no command line, log or screen.
            async Task StartAsync(CancellationToken aStop)
            {
                await PlaceFetchScriptAsync(vPod, aStop).ConfigureAwait(false);
                var vStart = await objRunPod!.ExecAsync(vPod, StartCommand(vDir, aName, aItem.DownloadUrl), 20, aStop, StartEnv(aToken)).ConfigureAwait(false);
                if (vStart.TimedOut || vStart.ExitCode != 0)
                {
                    throw new RunPodApiException("The download could not be started. Check the destination folder and retry.");
                }
            }

            // A download already going on there (TrStudio was closed meanwhile) is followed, never started twice into one part.
            if ((await OnPodAsync(vLookScript, aCancellationToken).ConfigureAwait(false)).Stdout.TrimStart() is not (['D', 'O', 'N', 'E', ..] or ['R', 'U', 'N', ..]))
            {
                await StartAsync(aCancellationToken).ConfigureAwait(false);
            }

            aItem.HelperJobId = IsPublicJob(aItem) ? PublicJob(vPod) : "runpod:" + vPod;
            await aPersist(aItem).ConfigureAwait(false);
            var vLastBytes = -1L;
            var vMovedAt = DateTime.UtcNow;
            var vPace = new DownloadPace(SlowLimit);
            var vRestarts = 0;
            var vLookFailures = 0;
            try
            {
                while (true)
                {
                    await Task.Delay(PollInterval, aCancellationToken).ConfigureAwait(false);
                    await objRunPod.TouchAsync(vPod, aCancellationToken).ConfigureAwait(false);
                    string vOut;
                    try
                    {
                        vOut = (await OnPodAsync(vLookScript, aCancellationToken).ConfigureAwait(false)).Stdout.Trim();
                        vLookFailures = 0;
                    }
                    catch (RunPodApiException) when (++vLookFailures < LookFailuresAllowed)
                    {
                        // One look RunPod did not answer says nothing about the download itself.
                        continue;
                    }

                    var vParts = vOut.Split((char[])[' ', '\n'], 3, StringSplitOptions.RemoveEmptyEntries);
                    if (vParts.FirstOrDefault() == "FAIL")
                    {
                        return $"The download stopped on {aServer.Name}: {vOut[4..].Trim()} Press Resume to carry on where it stopped.";
                    }

                    if (vParts.Length < 2 || vParts[0] is not ("RUN" or "DONE") || !long.TryParse(vParts[1], out var vBytes) || vBytes < 0)
                    {
                        return $"Could not read download progress on {aServer.Name}. Press Resume to reconnect.";
                    }
                    var vNow = DateTime.UtcNow;
                    // The true speed: the bytes of the last half minute, 0 when nothing comes (never the last speed seen).
                    vPace.Add(vNow, vBytes);
                    aItem.SpeedBytesPerSec = vPace.BytesPerSecond;
                    if (vBytes != vLastBytes)
                    {
                        if (vLastBytes >= 0)
                        {
                            aItem.ErrorMessage = null;
                        }

                        vLastBytes = vBytes;
                        vMovedAt = vNow;
                    }

                    // While pieces are joined, a piece is counted twice for a moment; never more than the whole file is shown.
                    aItem.DownloadedBytes = aItem.TotalBytes is > 0 ? Math.Min(vBytes, aItem.TotalBytes.Value) : vBytes;
                    var vSlow = vPace.SlowLine(vNow);
                    if (vSlow is not null && (aItem.ErrorMessage is null || aItem.ErrorMessage.StartsWith(DownloadPace.SlowStart, StringComparison.Ordinal)))
                    {
                        aItem.ErrorMessage = vSlow;
                    }
                    else if (vSlow is null && aItem.ErrorMessage?.StartsWith(DownloadPace.SlowStart, StringComparison.Ordinal) == true)
                    {
                        aItem.ErrorMessage = null;
                    }

                    if (vOut.StartsWith("DONE", StringComparison.Ordinal))
                    {
                        aItem.TotalBytes = vBytes;
                        aItem.SpeedBytesPerSec = null;
                        aItem.ErrorMessage = null;
                        return await ConfirmAsync(aServer, aFolder, aName, aItem, aPersist, aCancellationToken).ConfigureAwait(false);
                    }

                    if (vNow - vMovedAt >= StallLimit)
                    {
                        if (vRestarts >= StallRestarts)
                        {
                            await OnPodAsync(vStopScript, aCancellationToken).ConfigureAwait(false);
                            return $"The download on {aServer.Name} stopped moving and {StallRestarts} new tries did not help. Press Resume to carry on where it stopped.";
                        }

                        vRestarts++;
                        aItem.SpeedBytesPerSec = null;
                        aItem.ErrorMessage = $"The download stopped moving. TrStudio started it again where it stopped (try {vRestarts} of {StallRestarts}).";
                        await OnPodAsync(vStopScript, aCancellationToken).ConfigureAwait(false);
                        await StartAsync(aCancellationToken).ConfigureAwait(false);
                        vMovedAt = DateTime.UtcNow;
                    }

                    await aPersist(aItem).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (aCancellationToken.IsCancellationRequested)
            {
                // Pause or cancel: the download on the computer is ended too; its part stays for a resume.
                using var vLimit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                try
                {
                    await OnPodAsync(vStopScript, vLimit.Token).ConfigureAwait(false);
                }
                catch (Exception vException) when (vException is RunPodApiException or OperationCanceledException)
                {
                    // A computer that is gone downloads nothing.
                }

                throw;
            }
        }
        catch (RunPodApiException vException)
        {
            return $"RunPod could not run the download on {aServer.Name}: {vException.Message}";
        }
    }

    /// <summary>How many streams fetch one large file at once on a RunPod computer.</summary>
    public const int Streams = 8;

    /// <summary>A file smaller than this comes in one stream.</summary>
    public const long OneStreamBelow = 64L * 1024 * 1024;

    /// <summary>Where the fetch script is placed on the RunPod computer.</summary>
    public const string FetchScriptPath = "/tmp/trstudio/fetch.sh";

    /// <summary>The name of the value that carries the Hugging Face key to the fetch script (RunPod's "env" of the call).</summary>
    public const string KeyVariable = "TRSTUDIO_HF_KEY";

    /// <summary>The name of the value that carries the fetch script itself when it is placed.</summary>
    public const string ScriptVariable = "TRSTUDIO_FETCH_SCRIPT";

    /// <summary>
    /// The download on the RunPod computer (owner, 23 Dec 2026), placed there once: <c>sh fetch.sh folder name address</c>. The file's size
    /// is asked first; a large file is cut into <see cref="Streams"/> pieces fetched at once, each carrying on from what it already holds,
    /// then joined one piece at a time (so the disk never holds two copies). A small file, or one whose size cannot be read, comes in one
    /// stream. With a key, every request to Hugging Face is signed in: the key comes in <see cref="KeyVariable"/> and reaches curl on its
    /// standard input, never on a command line; curl does not send it on to the storage address Hugging Face redirects to.
    /// Jarvis, 23 Dec 2026: the old way sent this whole script, with the key four times, as one argument of every call. With the
    /// 870-letter key it was 6,110 to 6,690 letters, and RunPod takes at most 4,096 a argument, so it answered 422 for every file.
    /// </summary>
    public const string FetchScript = """
        #!/bin/sh
        # TrStudio: fetches one model file. Called as: sh fetch.sh <folder> <file name> <address>
        # The Hugging Face key, when one is saved, comes only in TRSTUDIO_HF_KEY and reaches curl on its standard input.
        dir="$1"; name="$2"; url="$3"
        C="-fsSL --connect-timeout 30 --speed-limit 10240 --speed-time 60"
        get() {
          if [ -n "$TRSTUDIO_HF_KEY" ]; then
            printf 'header = "Authorization: Bearer %s"\n' "$TRSTUDIO_HF_KEY" | curl -K - "$@"
          else
            curl "$@"
          fi
        }
        range() {
          s=$((i*c)); e=$((s+c-1)); [ $e -ge $size ] && e=$((size-1))
          P="$name.part.$i"; h=$(stat -c %s "$P" 2>/dev/null || echo 0)
        }
        fetch() {
          size=$(get -sIL --max-time 30 "$url" | tr -d '\r' | awk 'tolower($1)=="content-length:" {s=$2} END {printf "%.0f",s}')
          if [ -s "$name.part" ] || [ "$size" -lt 67108864 ]; then
            # Never discard a single-stream partial when a later HEAD succeeds, or start over if HEAD lost the range size.
            [ -f "$name.part.0" ] && return 1
            get $C -C - -o "$name.part" "$url" || return $?
            [ -s "$name.part" ]
            return
          fi
          c=$(( (size + 7) / 8 ))
          for i in 0 1 2 3 4 5 6 7; do
            range
            if [ -f "$P.new" ]; then cat "$P.new" >> "$P" && rm -f "$P.new"; h=$(stat -c %s "$P"); fi
            [ $h -gt $((e-s+1)) ] && rm -f "$P"
          done
          pids=''
          for i in 0 1 2 3 4 5 6 7; do
            range
            if [ $h -eq 0 ]; then
              get $C -r $s-$e -o "$P" "$url" & pids="$pids $!"
            elif [ $((s+h)) -le $e ]; then
              (get $C -r $((s+h))-$e -o "$P.new" "$url" && cat "$P.new" >> "$P" && rm -f "$P.new") & pids="$pids $!"
            fi
          done
          r=0
          for p in $pids; do wait $p || r=$?; done
          [ $r -eq 0 ] || return "$r"
          for i in 0 1 2 3 4 5 6 7; do range; [ $h -eq $((e-s+1)) ] || r=1; done
          [ $r -eq 0 ] || return 1
          for i in 1 2 3 4 5 6 7; do cat "$name.part.$i" >> "$name.part.0" && rm -f "$name.part.$i" || return 1; done
          mv "$name.part.0" "$name.part"
        }
        mkdir -p "$dir" && cd "$dir" || exit 1
        if [ "$4" != worker ]; then
          command -v setsid >/dev/null || exit 1
          exec 9>>"$name.lock"
          flock -w 1 -E 75 9 || { [ "$?" = 75 ] && exit 0; exit 1; }
          [ -f "$name" ] && exit 0
          setsid sh "$0" "$dir" "$name" "$url" worker </dev/null >/dev/null 2>&1 &
          echo started
          exit 0
        fi
        echo $$ > "$name.pid" || exit 1
        n=0
        until (fetch) > "$name.log" 2>&1; do
          result=$?; n=$((n+1))
          if [ "$n" -ge 6 ]; then echo "Transfer failed after $n attempts (exit $result)." >> "$name.log"; exit 1; fi
          sleep 3
        done
        [ -s "$name.part" ] && mv "$name.part" "$name" && rm -f "$name.log" "$name.pid"

        """;

    /// <summary>The call that places <see cref="FetchScript"/> on the computer: the script comes in <see cref="ScriptVariable"/>.</summary>
    public static IReadOnlyList<string> PlaceCommand { get; } =
        ["sh", "-c", $"mkdir -p /tmp/trstudio && printf '%s' \"${ScriptVariable}\" > {FetchScriptPath}.$$ && chmod 700 {FetchScriptPath}.$$ && mv {FetchScriptPath}.$$ {FetchScriptPath} && echo placed"];

    /// <summary>The values the placing call carries.</summary>
    public static IReadOnlyDictionary<string, string> PlaceEnv { get; } = new Dictionary<string, string> { [ScriptVariable] = FetchScript };

    /// <summary>One file's download call: only the script with the file's folder, name and address.</summary>
    /// <param name="aDir">The ComfyUI models folder for the file.</param>
    /// <param name="aName">The file name.</param>
    /// <param name="aUrl">The download address.</param>
    /// <returns>The command.</returns>
    public static IReadOnlyList<string> StartCommand(string aDir, string aName, string aUrl) => ["sh", FetchScriptPath, aDir, aName, aUrl];

    /// <summary>The values one file's download call carries: the key, or nothing without one.</summary>
    /// <param name="aToken">The key, or null.</param>
    /// <returns>The values, or null.</returns>
    public static IReadOnlyDictionary<string, string>? StartEnv(string? aToken)
        => string.IsNullOrEmpty(aToken) ? null : new Dictionary<string, string> { [KeyVariable] = aToken };

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> objPlaced = new(StringComparer.Ordinal);

    /// <summary>Places the fetch script on the computer the first time a file goes there in this run of the app.</summary>
    private async Task PlaceFetchScriptAsync(string aPodId, CancellationToken aCancellationToken)
    {
        if (objPlaced.ContainsKey(aPodId))
        {
            return;
        }

        var vPlaced = await objRunPod!.ExecAsync(aPodId, PlaceCommand, 20, aCancellationToken, PlaceEnv).ConfigureAwait(false);
        if (vPlaced.ExitCode != 0 || !vPlaced.Stdout.Contains("placed", StringComparison.Ordinal))
        {
            throw new RunPodApiException("the download script could not be placed on it. " + vPlaced.Stderr.Trim());
        }

        objPlaced[aPodId] = true;
    }

    private static string Quote(string aText) => "'" + aText.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    /// <summary>Tells the helper to stop a download (its part is kept).</summary>
    /// <param name="aServer">The server.</param>
    /// <param name="aHelperJobId">The helper's id for the download.</param>
    /// <returns>A task.</returns>
    public async Task StopAsync(ComfyServerContext aServer, string aHelperJobId)
    {
        if (aHelperJobId.Length == 0)
        {
            return;
        }

        try
        {
            using var vCleanup = new CancellationTokenSource(HelperClient.QuickTimeout);
            using var vDelete = await objHelper.SendAsync(aServer, HttpMethod.Delete, "/models/downloads/" + aHelperJobId, null, HelperClient.QuickTimeout, vCleanup.Token).ConfigureAwait(false);
        }
        catch (Exception vException) when (vException is HelperException or OperationCanceledException)
        {
            // A helper that is gone cannot be told; nothing more to do.
        }
    }

    /// <summary>
    /// Asks the rented computer's ComfyUI whether it has the MiniMax H3 node (<c>GET /object_info/MiniMaxH3ImageToVideo</c>), before any file
    /// is downloaded: a ComfyUI without it cannot use the 59 GB of H3 files, and the download would be paid for nothing. Null when the node is
    /// there or the question could not be answered (the install then goes on as before); else one plain line.
    /// </summary>
    /// <param name="aServer">The rented computer.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>Null, or why nothing was installed.</returns>
    public async Task<string?> NoH3NodeReasonAsync(ComfyServerContext aServer, CancellationToken aCancellationToken)
    {
        try
        {
            using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
            vLimit.CancelAfter(TimeSpan.FromSeconds(15));
            var vHttp = objHttp.CreateClient(ComfyServerService.HttpClientName);
            using var vResponse = await vHttp.GetAsync(aServer.Address.TrimEnd('/') + "/object_info/" + RentedVideoModels.H3Node, vLimit.Token).ConfigureAwait(false);
            if (!vResponse.IsSuccessStatusCode)
            {
                return null;
            }

            var vAnswer = System.Text.Json.Nodes.JsonNode.Parse(await vResponse.Content.ReadAsStringAsync(vLimit.Token).ConfigureAwait(false)) as System.Text.Json.Nodes.JsonObject;
            return vAnswer is null || vAnswer.ContainsKey(RentedVideoModels.H3Node) ? null : NoH3NodeLine(aServer.Name);
        }
        catch (Exception) when (!aCancellationToken.IsCancellationRequested)
        {
            // No answer is not a no: the install goes on as before.
            return null;
        }
    }

    /// <summary>The line said when the rented ComfyUI has no MiniMax H3 node.</summary>
    /// <param name="aName">The computer's name.</param>
    /// <returns>The line.</returns>
    public static string NoH3NodeLine(string aName)
        => $"{aName}'s ComfyUI has no MiniMax H3 node, so the video model files would be of no use there. Nothing was downloaded. Press Stop on RunPod & Ops.";

    private async Task<string?> ConfirmAsync(ComfyServerContext aServer, string aFolder, string aName, ModelInstallItem aItem, Func<ModelInstallItem, Task> aPersist, CancellationToken aCancellationToken)
    {
        // The end: ask ComfyUI itself for the folder's list (GET /models/{folder}) and look for the file.
        try
        {
            using var vLimit = CancellationTokenSource.CreateLinkedTokenSource(aCancellationToken);
            vLimit.CancelAfter(TimeSpan.FromSeconds(15));
            var vHttp = objHttp.CreateClient(ComfyServerService.HttpClientName);
            using var vResponse = await vHttp.GetAsync(aServer.Address.TrimEnd('/') + "/models/" + Uri.EscapeDataString(aFolder), vLimit.Token).ConfigureAwait(false);
            vResponse.EnsureSuccessStatusCode();
            var vFiles = JsonNode.Parse(await vResponse.Content.ReadAsStringAsync(vLimit.Token).ConfigureAwait(false)) as JsonArray;
            var vListed = vFiles?.Any(aNode => string.Equals(Path.GetFileName((aNode?.GetValue<string>() ?? string.Empty).Replace('\\', '/')), aName, StringComparison.Ordinal)) == true;
            if (!vListed)
            {
                return $"{aName} reached {aServer.Name}, but ComfyUI does not list it in {aFolder} yet. Refresh ComfyUI's models (press r in its window) or restart it, then press Test on Hardware & Setup.";
            }
        }
        catch (Exception vException) when (vException is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            if (aCancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return $"{aName} reached {aServer.Name}, but ComfyUI there did not answer when asked to list {aFolder}, so it could not be confirmed.";
        }

        aItem.DownloadedBytes = aItem.TotalBytes ?? aItem.DownloadedBytes;
        await aPersist(aItem).ConfigureAwait(false);
        if (objServers is not null)
        {
            await objServers.TestAsync(aServer.ServerId, aCancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>The file name an address ends in, or <c>model.bin</c>.</summary>
    /// <param name="aUrl">The download address.</param>
    /// <returns>The name.</returns>
    public static string FileNameOf(string aUrl)
    {
        var vName = Uri.TryCreate(aUrl, UriKind.Absolute, out var vUri) ? Path.GetFileName(vUri.AbsolutePath) : string.Empty;
        return string.IsNullOrWhiteSpace(vName) ? "model.bin" : vName;
    }
}
