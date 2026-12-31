using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Film.Clips;

namespace TrStudio.InProcess;

/// <summary>
/// BRD-337: one character added without the screen. The installed app started with <c>--add-character</c> opens no window: it reads the
/// files, opens the owner's library, adds the character with its picture unchanged, writes one line and ends with an exit code
/// (<see cref="CharacterCommandExit"/>), as <see cref="EpisodeCommandHost"/> does for an episode.
/// </summary>
public static class CharacterCommandHost
{
    /// <summary>Runs the command as the process's whole life.</summary>
    /// <param name="aOpen">Builds the engine of the app's data folder; called only once the files are read and no other TrStudio is open.</param>
    /// <param name="aArguments">The process arguments.</param>
    /// <param name="aLog">Where the one line goes.</param>
    /// <returns>The exit code.</returns>
    public static int RunProcess(Func<LibraryRouter> aOpen, string[] aArguments, TextWriter aLog)
        => Task.Run(() => RunAsync(aOpen, aArguments, EpisodeCommandHost.AnotherAppProcessRunning, aLog)).GetAwaiter().GetResult();

    /// <summary>Runs the command.</summary>
    /// <param name="aOpen">Builds (does not start) the engine of the app's data folder.</param>
    /// <param name="aArguments">The process arguments.</param>
    /// <param name="aOtherAppRunning">Whether another TrStudio process is alive.</param>
    /// <param name="aLog">Where the one line goes.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> RunAsync(Func<LibraryRouter> aOpen, IReadOnlyList<string> aArguments, Func<bool> aOtherAppRunning, TextWriter aLog)
    {
        var (vExit, vWhat) = await AddAsync(aOpen, aArguments, aOtherAppRunning).ConfigureAwait(false);
        await aLog.WriteLineAsync($"TrStudio add-character {DateTime.Now:yyyy-MM-dd HH:mm:ss} exit={vExit} {vWhat.ReplaceLineEndings(" ")}").ConfigureAwait(false);
        await aLog.FlushAsync().ConfigureAwait(false);
        return vExit;
    }

    private static async Task<(int Exit, string What)> AddAsync(Func<LibraryRouter> aOpen, IReadOnlyList<string> aArguments, Func<bool> aOtherAppRunning)
    {
        CharacterAsIsRequest vRequest;
        try
        {
            vRequest = CharacterCommand.Read(aArguments, TrStudio.Engine.Infrastructure.Storage.MacHome.RealHome());
        }
        catch (ArgumentException vException)
        {
            return (CharacterCommandExit.CouldNotStart, vException.Message);
        }

        // Opening the library marks whatever the open app is making as stopped, so the command waits for the app to be closed.
        if (aOtherAppRunning())
        {
            return (CharacterCommandExit.Refused, "TrStudio is open. Quit it and run the command again; nothing was changed.");
        }

        await using var vLibraries = aOpen();
        if (vLibraries.OwnerUserId() is not { } vOwner)
        {
            return (CharacterCommandExit.CouldNotStart, "open TrStudio and sign in once, so the command knows whose library to use");
        }

        using var vLock = EpisodeCommandGuard.TryLock(vLibraries.DataFolder);
        if (vLock is null)
        {
            return (CharacterCommandExit.Refused, "another TrStudio command is running; nothing was changed");
        }

        if (!await vLibraries.StartAsync().ConfigureAwait(false))
        {
            return (CharacterCommandExit.CouldNotStart, "the library could not be opened: " + vLibraries.Root.StartupProblem);
        }

        try
        {
            var vAdded = await vLibraries.Root.Services.GetRequiredService<CharacterPhotoService>().AddAsIsAsync(vRequest, vOwner).ConfigureAwait(false);
            var vVoice = vAdded.VoiceSampleSeconds is { } vSeconds
                ? string.Create(CultureInfo.InvariantCulture, $"voice clip kept ({vSeconds:0.0} s)")
                : "no voice clip was given, so this character cannot speak in Cartoon reels yet";
            return (CharacterCommandExit.Added, $"added {vAdded.Name}: picture kept as it is ({vRequest.Picture.Length} bytes), {vVoice}");
        }
        catch (CharacterExistsException vException)
        {
            return (CharacterCommandExit.AlreadyThere, vException.Message);
        }
        catch (Exception vException)
        {
            return (CharacterCommandExit.Failed, $"{vRequest.Name} was not added: {vException.Message}");
        }
    }
}
