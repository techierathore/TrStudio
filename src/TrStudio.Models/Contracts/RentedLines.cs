using System.Globalization;

namespace TrStudio.Models.Contracts;

/// <summary>
/// The three fixed lines of the rented computer's screens (Jarvis, 23 Dec 2026: a run read the wrong words, pressed Install 6½ minutes late
/// and passed its money stop). Each line is shown only when it is true, always with the same words and its own data-testid, so a person or a
/// test waits on one thing.
/// </summary>
public static class RentedLines
{
    /// <summary>data-testid="ready-to-install": the rented computer runs, its ComfyUI answers, and the video model files are not all in.</summary>
    public const string ReadyToInstall = "Ready to install: the rented computer's ComfyUI answers.";

    /// <summary>data-testid="all-files-in": every file of the install is in; {0} is the count.</summary>
    public const string AllFilesInFormat = "All files are in: {0} of {0}.";

    /// <summary>data-testid="money-limit": the app stopped the computer at the money limit; {0} is the limit, as $X.XX.</summary>
    public const string MoneyLimitFormat = "Money limit reached ({0}): the rented computer was stopped.";

    /// <summary>The all-files line for a count.</summary>
    /// <param name="aCount">How many files.</param>
    /// <returns>For example "All files are in: 11 of 11."</returns>
    public static string AllFilesIn(int aCount) => string.Format(CultureInfo.InvariantCulture, AllFilesInFormat, aCount);

    /// <summary>The money-limit line for a limit.</summary>
    /// <param name="aLimit">The limit in US dollars.</param>
    /// <returns>For example "Money limit reached ($3.00): the rented computer was stopped."</returns>
    public static string MoneyLimit(decimal aLimit)
        => string.Format(CultureInfo.InvariantCulture, MoneyLimitFormat, "$" + aLimit.ToString("0.00", CultureInfo.InvariantCulture));

    /// <summary>True when a stopped computer's note is the money-limit line.</summary>
    /// <param name="aNote">The computer's note.</param>
    /// <returns>True for the money-limit line.</returns>
    public static bool IsMoneyLimit(string? aNote)
        => aNote is not null && aNote.StartsWith("Money limit reached (", StringComparison.Ordinal) && aNote.EndsWith("): the rented computer was stopped.", StringComparison.Ordinal);

    /// <summary>Whether "ready to install" is true.</summary>
    /// <param name="aComputer">The rented computer, or null.</param>
    /// <param name="aFilesIn">How many video model files are on it.</param>
    /// <param name="aFilesTotal">How many there are in all.</param>
    /// <param name="aInstalling">True while a video model file waits or comes.</param>
    /// <returns>True when the line shows.</returns>
    public static bool ShowsReadyToInstall(RunPodComputerView? aComputer, int aFilesIn, int aFilesTotal, bool aInstalling)
        => aComputer is { State: "Running", ComfyAnswers: true } && !aInstalling && aFilesIn < aFilesTotal;

    /// <summary>Whether "all files in" is true: the install has files and every one of them is completed.</summary>
    /// <param name="aFiles">The install's files.</param>
    /// <param name="aCompleted">How many are completed.</param>
    /// <returns>True when the line shows.</returns>
    public static bool ShowsAllFilesIn(int aFiles, int aCompleted) => aFiles > 0 && aCompleted == aFiles;
}
