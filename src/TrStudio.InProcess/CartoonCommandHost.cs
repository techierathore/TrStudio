using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using TrStudio.Engine.Domain.Cartoons;
using TrStudio.Engine.Domain.Episodes;
using TrStudio.Engine.Domain.Film.Clips;

namespace TrStudio.InProcess;

/// <summary>
/// BRD-348: a finished film added to Cartoon reels without the screen. The installed app started with <c>--add-cartoon</c> opens no window:
/// it opens the file, then the owner's library, copies the film in, writes one line and ends with an exit code
/// (<see cref="CartoonCommandExit"/>), as <see cref="CharacterCommandHost"/> does for a character.
/// </summary>
public static class CartoonCommandHost
{
    /// <summary>Runs the command as the process's whole life.</summary>
    /// <param name="aOpen">Builds the engine of the app's data folder; called only once the file is open and no other TrStudio is.</param>
    /// <param name="aArguments">The process arguments.</param>
    /// <param name="aOtherAppRunning">Whether another TrStudio process is alive.</param>
    /// <param name="aLog">Where the one line goes.</param>
    /// <returns>The exit code.</returns>
    public static int RunProcess(Func<LibraryRouter> aOpen, string[] aArguments, Func<bool> aOtherAppRunning, TextWriter aLog)
        => Task.Run(() => RunAsync(aOpen, aArguments, aOtherAppRunning, aLog)).GetAwaiter().GetResult();

    /// <summary>Runs the command.</summary>
    /// <param name="aOpen">Builds (does not start) the engine of the app's data folder.</param>
    /// <param name="aArguments">The process arguments.</param>
    /// <param name="aOtherAppRunning">Whether another TrStudio process is alive.</param>
    /// <param name="aLog">Where the one line goes.</param>
    /// <returns>The exit code.</returns>
    public static async Task<int> RunAsync(Func<LibraryRouter> aOpen, IReadOnlyList<string> aArguments, Func<bool> aOtherAppRunning, TextWriter aLog)
    {
        var (vExit, vWhat) = await AddAsync(aOpen, aArguments, aOtherAppRunning).ConfigureAwait(false);
        await aLog.WriteLineAsync($"TrStudio add-cartoon {DateTime.Now:yyyy-MM-dd HH:mm:ss} exit={vExit} {vWhat.ReplaceLineEndings(" ")}").ConfigureAwait(false);
        await aLog.FlushAsync().ConfigureAwait(false);
        return vExit;
    }

    private static async Task<(int Exit, string What)> AddAsync(Func<LibraryRouter> aOpen, IReadOnlyList<string> aArguments, Func<bool> aOtherAppRunning)
    {
        string vTitle;
        FileStream vOpened;
        try
        {
            (vTitle, vOpened) = CartoonCommand.Read(aArguments, TrStudio.Engine.Infrastructure.Storage.MacHome.RealHome());
        }
        catch (ArgumentException vException)
        {
            return (CartoonCommandExit.CouldNotStart, vException.Message);
        }

        await using var vFile = vOpened;
        // Opening the library marks whatever the open app is making as stopped, so the command waits for the app to be closed.
        if (aOtherAppRunning())
        {
            return (CartoonCommandExit.Refused, "TrStudio is open. Quit it and run the command again; nothing was changed.");
        }

        await using var vLibraries = aOpen();
        if (vLibraries.OwnerUserId() is not { } vOwner)
        {
            return (CartoonCommandExit.CouldNotStart, "open TrStudio and sign in once, so the command knows whose library to use");
        }

        using var vLock = EpisodeCommandGuard.TryLock(vLibraries.DataFolder);
        if (vLock is null)
        {
            return (CartoonCommandExit.Refused, "another TrStudio command is running; nothing was changed");
        }

        if (!await vLibraries.StartAsync().ConfigureAwait(false))
        {
            return (CartoonCommandExit.CouldNotStart, "the library could not be opened: " + vLibraries.Root.StartupProblem);
        }

        try
        {
            var (vResult, vReel, vMessage) = await vLibraries.Root.Services.GetRequiredService<FinishedFilms>().AddAsync(vTitle, Path.GetFileName(vFile.Name), vFile, vOwner).ConfigureAwait(false);
            return vResult switch
            {
                FinishedFilmResult.Added => (CartoonCommandExit.Added, string.Create(CultureInfo.InvariantCulture, $"added {vReel!.Title}: film kept as it is ({vFile.Length} bytes, {vReel.DurationSeconds:0.0} s)")),
                FinishedFilmResult.AlreadyThere => (CartoonCommandExit.AlreadyThere, vMessage),
                _ => (CartoonCommandExit.CouldNotStart, vMessage)
            };
        }
        catch (Exception vException)
        {
            return (CartoonCommandExit.Failed, $"{vTitle} was not added: {vException.Message}");
        }
    }
}
