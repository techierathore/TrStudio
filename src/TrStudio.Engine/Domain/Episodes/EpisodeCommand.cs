using System.Globalization;
using Microsoft.Data.Sqlite;
using TrStudio.Engine.Domain.Film.Clips;
using TrStudio.Models.Repositories;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>What the nightly command was asked to do (REQ-UI-190, BRD-310).</summary>
public sealed class EpisodeCommandOptions
{
    /// <summary>The launch argument that asks for the command; its value is the folder of scripts.</summary>
    public const string Argument = "--make-episode";

    /// <summary>The folder of Lekhak script files (.json or .txt), taken in name order.</summary>
    public string Folder { get; init; } = string.Empty;

    /// <summary>The video model; <c>local</c> (the default) is this Mac.</summary>
    public string Model { get; init; } = EpisodeService.LocalModelId;

    /// <summary>The talking-shot program on Local; <c>h3</c> (the default) is film shots, <c>comfy</c> the ComfyUI video model.</summary>
    public string Talking { get; init; } = ClipPlan.TalkingChoice;

    /// <summary>The film shot size, e.g. 480x864; null takes the default size.</summary>
    public string? Size { get; init; }

    /// <summary>The voice on Local: <c>local</c> (the default) or <c>none</c>.</summary>
    public string Voice { get; init; } = EpisodeService.LocalVoice;

    /// <summary>horizontal or vertical; null takes the screen's default.</summary>
    public string? Orientation { get; init; }

    /// <summary>480p, 720p or 1080p for a paid model; null takes the default.</summary>
    public string? Resolution { get; init; }

    /// <summary>The picture model for the characters; null takes the one used last.</summary>
    public string? PictureModel { get; init; }

    /// <summary>Whether spoken lines are drawn as captions.</summary>
    public bool Captions { get; init; }

    /// <summary>Whether the launch arguments ask for the command.</summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <returns>True when <see cref="Argument"/> is present.</returns>
    public static bool IsRequested(IReadOnlyList<string> aArguments) => aArguments.Contains(Argument, StringComparer.Ordinal);

    /// <summary>Reads the options from the launch arguments.</summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <returns>The options, or null when the argument is absent or names no folder.</returns>
    public static EpisodeCommandOptions? Parse(IReadOnlyList<string> aArguments)
    {
        string? Value(string aName)
        {
            for (var vIndex = 0; vIndex < aArguments.Count - 1; vIndex++)
            {
                if (aArguments[vIndex] == aName && !aArguments[vIndex + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    return aArguments[vIndex + 1];
                }
            }

            return null;
        }

        var vFolder = Value(Argument);
        if (string.IsNullOrWhiteSpace(vFolder))
        {
            return null;
        }

        var vDefaults = new EpisodeCommandOptions();
        return new EpisodeCommandOptions
        {
            Folder = vFolder,
            Model = Value("--model") ?? vDefaults.Model,
            Talking = Value("--talking") ?? vDefaults.Talking,
            Size = Value("--size"),
            Voice = Value("--voice") ?? vDefaults.Voice,
            Orientation = Value("--orientation"),
            Resolution = Value("--resolution"),
            PictureModel = Value("--picture-model"),
            Captions = aArguments.Contains("--captions", StringComparer.Ordinal)
        };
    }
}

/// <summary>The exit codes a nightly job reads.</summary>
public static class EpisodeCommandExit
{
    /// <summary>An episode was made.</summary>
    public const int Made = 0;

    /// <summary>The episode stopped or failed while it was being made; run again to carry on.</summary>
    public const int Failed = 1;

    /// <summary>Another episode is being made; nothing was started.</summary>
    public const int Refused = 2;

    /// <summary>Every script in the folder is already made; nothing was started.</summary>
    public const int NothingToMake = 3;

    /// <summary>The command could not start: the folder, the sign-in or a script was not usable.</summary>
    public const int CouldNotStart = 4;
}

/// <summary>How the command ended: the exit code and the one log line.</summary>
/// <param name="ExitCode">See <see cref="EpisodeCommandExit"/>.</param>
/// <param name="Line">The single line written for the job's log.</param>
public sealed record EpisodeCommandResult(int ExitCode, string Line);

/// <summary>
/// Whether another episode is being made, asked before this process opens the library (opening it marks every unfinished run as
/// stopped, which would stop the one the open app is making). Two checks: a lock file that only one command holds at a time, and an
/// unfinished run in the library while another TrStudio process is alive.
/// </summary>
public static class EpisodeCommandGuard
{
    /// <summary>The lock file in the data folder.</summary>
    public const string LockFileName = "episode-command.lock";

    /// <summary>Takes the command's lock.</summary>
    /// <param name="aDataFolder">The data folder.</param>
    /// <returns>The lock to dispose when done, or null when another command holds it.</returns>
    public static IDisposable? TryLock(string aDataFolder)
    {
        Directory.CreateDirectory(aDataFolder);
        try
        {
            return new FileStream(Path.Combine(aDataFolder, LockFileName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Whether the library's file holds a run that is not finished (read only; the file is not changed).</summary>
    /// <param name="aDatabasePath">The library's database file.</param>
    /// <returns>True when a run is waiting, making its pictures, running or joining.</returns>
    public static bool HasUnfinishedRun(string aDatabasePath)
    {
        if (!File.Exists(aDatabasePath))
        {
            return false;
        }

        try
        {
            using var vConnection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = aDatabasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            vConnection.Open();
            using var vCommand = vConnection.CreateCommand();
            vCommand.CommandText = "SELECT COUNT(*) FROM \"EpisodeRun\" WHERE \"State\" IN ('Pending', 'Characters', 'Running', 'Joining')";
            return Convert.ToInt64(vCommand.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
        }
        catch (SqliteException)
        {
            // No table yet: nothing was ever made.
            return false;
        }
    }

    /// <summary>The plain refusal when another episode is being made, or null when the command may start.</summary>
    /// <param name="aDatabasePath">The library's database file.</param>
    /// <param name="aOtherAppRunning">Whether another TrStudio process is alive.</param>
    /// <returns>The reason, or null.</returns>
    public static string? Refusal(string aDatabasePath, Func<bool> aOtherAppRunning)
        => HasUnfinishedRun(aDatabasePath) && aOtherAppRunning()
            ? "Another episode is being made in the open TrStudio. Wait for it to finish or stop it, then run the command again."
            : null;
}

/// <summary>
/// The episode made without the screen (REQ-UI-190, BRD-310): takes the next script of a folder that is not yet made, in name order,
/// makes it on the same engine as the screen (a stopped run carries on, finished pictures, voices and clips kept), checks that its MP4
/// and text file are in the output folder, removes its working files (REQ-FN-164) and ends with one line and an exit code.
/// </summary>
public sealed class EpisodeCommand
{
    /// <summary>How the service says every part of a script is made; the command reads it as "go to the next script".</summary>
    public const string AllMadePrefix = "Every part is already made";

    private readonly EpisodeService objService;
    private readonly EpisodeRunner objRunner;
    private readonly IEpisodeRepository objRepository;
    private readonly EpisodeWorkFiles objWorkFiles;

    /// <summary>Initialises the command.</summary>
    public EpisodeCommand(EpisodeService aService, EpisodeRunner aRunner, IEpisodeRepository aRepository, EpisodeWorkFiles aWorkFiles)
    {
        objService = aService;
        objRunner = aRunner;
        objRepository = aRepository;
        objWorkFiles = aWorkFiles;
    }

    /// <summary>The script files of a folder in name order.</summary>
    /// <param name="aFolder">The folder.</param>
    /// <returns>The full paths.</returns>
    public static IReadOnlyList<string> ScriptsIn(string aFolder)
        => Directory.Exists(aFolder)
            ? Directory.EnumerateFiles(aFolder)
                .Where(aPath => !Path.GetFileName(aPath).StartsWith('.') && Path.GetExtension(aPath).ToLowerInvariant() is ".json" or ".txt")
                .OrderBy(aPath => Path.GetFileName(aPath), StringComparer.OrdinalIgnoreCase)
                .ThenBy(aPath => Path.GetFileName(aPath), StringComparer.Ordinal)
                .ToList()
            : Array.Empty<string>();

    /// <summary>Makes the next script that is not yet made.</summary>
    /// <param name="aOptions">What to make with.</param>
    /// <param name="aUserId">The library's owner.</param>
    /// <param name="aCancellationToken">Token to cancel (a stop request: the run is stopped and kept).</param>
    /// <returns>The exit code and the one log line.</returns>
    public async Task<EpisodeCommandResult> RunAsync(EpisodeCommandOptions aOptions, string aUserId, CancellationToken aCancellationToken = default)
    {
        if (!Directory.Exists(aOptions.Folder))
        {
            return Ended(EpisodeCommandExit.CouldNotStart, $"the folder {aOptions.Folder} was not found");
        }

        var vScripts = ScriptsIn(aOptions.Folder);
        if (vScripts.Count == 0)
        {
            return Ended(EpisodeCommandExit.CouldNotStart, $"the folder {aOptions.Folder} holds no script (.json or .txt)");
        }

        if (objService.IsBusy(aUserId))
        {
            return Ended(EpisodeCommandExit.Refused, "another episode is being made; nothing was started");
        }

        var vFaults = new List<string>();
        foreach (var vPath in vScripts)
        {
            var vName = Path.GetFileName(vPath);
            var vRequest = new EpisodeRequest
            {
                Files = { new EpisodeFileText { Name = vName, Text = await File.ReadAllTextAsync(vPath, aCancellationToken).ConfigureAwait(false) } },
                VideoModelId = aOptions.Model,
                PictureModelId = aOptions.PictureModel,
                Orientation = aOptions.Orientation,
                Resolution = aOptions.Resolution,
                Captions = aOptions.Captions,
                Voice = aOptions.Voice,
                Talking = string.Equals(aOptions.Model, EpisodeService.LocalModelId, StringComparison.OrdinalIgnoreCase) ? aOptions.Talking : null,
                TalkingSize = aOptions.Size
            };
            var (vFile, vView) = objService.Read(vRequest.Files);
            if (vFile is null)
            {
                vFaults.Add($"{vName}: {string.Join(" ", vView.Faults)}");
                continue;
            }

            IReadOnlyList<Guid> vRunIds;
            try
            {
                vRunIds = await objService.StartAsync(vRequest, aUserId, aCancellationToken).ConfigureAwait(false);
            }
            catch (ArgumentException vException) when (vException.Message.StartsWith(AllMadePrefix, StringComparison.Ordinal))
            {
                continue;
            }
            catch (ArgumentException vException)
            {
                vFaults.Add($"{vName}: {vException.Message}");
                continue;
            }
            catch (InvalidOperationException vException)
            {
                return Ended(EpisodeCommandExit.Refused, vException.Message);
            }

            return await FinishAsync(vName, vRunIds, aUserId, aCancellationToken).ConfigureAwait(false);
        }

        return vFaults.Count > 0
            ? Ended(EpisodeCommandExit.CouldNotStart, "no script could be started: " + string.Join(" | ", vFaults))
            : Ended(EpisodeCommandExit.NothingToMake, $"every script in {aOptions.Folder} is already made");
    }

    private async Task<EpisodeCommandResult> FinishAsync(string aName, IReadOnlyList<Guid> aRunIds, string aUserId, CancellationToken aCancellationToken)
    {
        // A stop request (the job is told to end) stops the run: its finished pictures, voices and clips are kept for the next night.
        using var vRegistration = aCancellationToken.Register(() => objService.Stop(aUserId));
        await objRunner.IdleAsync().ConfigureAwait(false);

        var vOutputs = new List<string>();
        foreach (var vRunId in aRunIds)
        {
            var vRun = await objRepository.GetAsync(vRunId, aUserId, CancellationToken.None).ConfigureAwait(false);
            if (vRun is null)
            {
                return Ended(EpisodeCommandExit.Failed, $"{aName}: a run was not found after it was made");
            }

            if (vRun.State != EpisodeStates.Succeeded)
            {
                return Ended(EpisodeCommandExit.Failed, $"{aName}: part {vRun.PartNumber} {vRun.State.ToLowerInvariant()}: {vRun.Message}");
            }

            var vMp4 = vRun.OutputPath;
            if (string.IsNullOrWhiteSpace(vMp4) || !File.Exists(vMp4) || !File.Exists(Path.ChangeExtension(vMp4, ".txt")))
            {
                return Ended(EpisodeCommandExit.Failed, $"{aName}: part {vRun.PartNumber} was made but its MP4 or text file is not in {objService.OutputFolder}");
            }

            await objWorkFiles.RemoveAsync(vRun, CancellationToken.None).ConfigureAwait(false);
            vOutputs.Add(vMp4);
        }

        return Ended(EpisodeCommandExit.Made, $"made {aName}: {string.Join(", ", vOutputs)}");
    }

    private static EpisodeCommandResult Ended(int aExitCode, string aWhat)
        => new(aExitCode, $"TrStudio make-episode {DateTime.Now:yyyy-MM-dd HH:mm:ss} exit={aExitCode} {aWhat}");
}

/// <summary>
/// REQ-FN-164: after an episode made by the command succeeds, its working files are removed: the tries that were set aside or
/// replaced, the voice pieces (and the files made from them) and the other steps' files (shot pictures). The final cut's clips and
/// the characters' pictures are kept, so Make this shot again (BRD-298) still works: a missing voice piece or shot picture is made
/// again then, from the same script.
/// </summary>
public sealed class EpisodeWorkFiles
{
    private readonly IEpisodeRepository objRepository;
    private readonly IAssetRepository objAssets;

    /// <summary>Initialises the clean-up.</summary>
    public EpisodeWorkFiles(IEpisodeRepository aRepository, IAssetRepository aAssets)
    {
        objRepository = aRepository;
        objAssets = aAssets;
    }

    /// <summary>The calls whose file is a working file of a finished run.</summary>
    /// <param name="aCalls">Every call of the run.</param>
    /// <returns>The calls to remove the file of.</returns>
    public static IReadOnlyList<EpisodeCall> WorkingCalls(IReadOnlyList<EpisodeCall> aCalls)
    {
        // The file a step stands on: its last call that has one. Final clips and character pictures are kept.
        var vKept = new HashSet<Guid>();
        foreach (var vGroup in aCalls.Where(aCall => aCall.AssetId is not null && IsKeptStep(aCall)).GroupBy(aCall => aCall.StepKey ?? ("call:" + aCall.CallIndex.ToString(CultureInfo.InvariantCulture)), StringComparer.Ordinal))
        {
            vKept.Add(vGroup.OrderBy(aCall => aCall.CallIndex).Last().AssetId!.Value);
        }

        return aCalls.Where(aCall => aCall.AssetId is { } vAsset && !vKept.Contains(vAsset)).ToList();
    }

    private static bool IsKeptStep(EpisodeCall aCall)
        => aCall.StepKey is null
            || aCall.StepKey.StartsWith("clip:", StringComparison.Ordinal)
            || aCall.StepKey.StartsWith("char:", StringComparison.Ordinal);

    /// <summary>Removes the working files of a finished run.</summary>
    /// <param name="aRun">The run, finished.</param>
    /// <param name="aCancellationToken">Token to cancel.</param>
    /// <returns>How many files were removed.</returns>
    public async Task<int> RemoveAsync(EpisodeRun aRun, CancellationToken aCancellationToken = default)
    {
        var vCalls = await objRepository.ListCallsAsync(aRun.EpisodeRunId, aRun.UserId, aCancellationToken).ConfigureAwait(false);
        var vRemoved = 0;
        foreach (var vCall in WorkingCalls(vCalls))
        {
            var vAsset = await objAssets.GetAsync(vCall.AssetId!.Value, aRun.UserId, aCancellationToken).ConfigureAwait(false);
            if (vAsset is null)
            {
                continue;
            }

            foreach (var vPath in new[] { vAsset.StoragePath, Path.ChangeExtension(vAsset.StoragePath, ".h3.wav") })
            {
                try
                {
                    if (File.Exists(vPath))
                    {
                        File.Delete(vPath);
                    }
                }
                catch (IOException)
                {
                    // Left for the next clean-up; the row is still removed.
                }
            }

            await objAssets.DeleteAsync(vAsset.AssetId, aRun.UserId, aCancellationToken).ConfigureAwait(false);
            vRemoved++;
        }

        return vRemoved;
    }
}

/// <summary>The command's exit-code table, for the usage text.</summary>
public static class EpisodeCommandHelp
{
    /// <summary>The line that shows the nightly job how to read the exit code.</summary>
    public static readonly string ExitCodes =
        $"{EpisodeCommandExit.Made} made, {EpisodeCommandExit.Failed} stopped or failed (run again to carry on), {EpisodeCommandExit.Refused} another episode is being made, " +
        $"{EpisodeCommandExit.NothingToMake} every script is made, {EpisodeCommandExit.CouldNotStart} could not start";
}
