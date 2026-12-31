namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>The exit codes of the add-cartoon command, numbered like the add-character command's.</summary>
public static class CartoonCommandExit
{
    /// <summary>The film was added.</summary>
    public const int Added = 0;

    /// <summary>The film could not be kept.</summary>
    public const int Failed = 1;

    /// <summary>TrStudio is open or another command is running; nothing was changed.</summary>
    public const int Refused = 2;

    /// <summary>A cartoon of that title is there already; nothing was changed.</summary>
    public const int AlreadyThere = 3;

    /// <summary>The command could not start: a word, the file or the sign-in was not usable.</summary>
    public const int CouldNotStart = 4;
}

/// <summary>What <c>--add-cartoon &lt;title&gt; &lt;file.mp4&gt;</c> was asked to add (BRD-348). The file is opened here, before any library is.</summary>
public static class CartoonCommand
{
    /// <summary>The launch argument that asks for the command; the title and the file come after it.</summary>
    public const string Argument = "--add-cartoon";

    /// <summary>Whether the launch arguments ask for the command.</summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <returns>True when <see cref="Argument"/> is present.</returns>
    public static bool IsRequested(IReadOnlyList<string> aArguments) => aArguments.Contains(Argument, StringComparer.Ordinal);

    /// <summary>Reads the words and opens the file.</summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <param name="aHome">The owner's real home folder.</param>
    /// <returns>The title and the open file; the caller closes it.</returns>
    /// <exception cref="ArgumentException">A word or the file is missing or wrong; the message is plain words.</exception>
    public static (string Title, FileStream File) Read(IReadOnlyList<string> aArguments, string aHome)
    {
        var vAt = aArguments.ToList().IndexOf(Argument);
        string Value(int aPlace, string aWhat) => vAt + aPlace < aArguments.Count && !aArguments[vAt + aPlace].StartsWith("--", StringComparison.Ordinal) && aArguments[vAt + aPlace].Trim().Length > 0
            ? aArguments[vAt + aPlace]
            : throw new ArgumentException($"{aWhat} is missing. Write it so: {Argument} \"Title\" file.mp4");

        var vTitle = Value(1, "the title");
        var vPath = Value(2, "the film's file");
        return FinishedFilms.Problem(vTitle, vPath) is { } vProblem ? throw new ArgumentException(vProblem) : (vTitle.Trim(), OwnerFile.Open(vPath, aHome));
    }
}
