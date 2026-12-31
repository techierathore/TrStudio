namespace TrStudio.Engine.Domain.Characters;

/// <summary>The exit codes of the add-character command, numbered like the episode command's.</summary>
public static class CharacterCommandExit
{
    /// <summary>The character was added.</summary>
    public const int Added = 0;

    /// <summary>The character could not be kept.</summary>
    public const int Failed = 1;

    /// <summary>TrStudio is open or another command is running; nothing was changed.</summary>
    public const int Refused = 2;

    /// <summary>A character of that name is there already; nothing was changed.</summary>
    public const int AlreadyThere = 3;

    /// <summary>The command could not start: a word, a file or the sign-in was not usable.</summary>
    public const int CouldNotStart = 4;
}

/// <summary>
/// What <c>--add-character</c> was asked to add (BRD-337): <c>--add-character &lt;name&gt; --look &lt;words&gt; --picture &lt;file&gt;
/// [--voice &lt;file&gt;] [--photo-of-a-real-person]</c>. The files are read here, before any library is opened.
/// </summary>
public static class CharacterCommand
{
    /// <summary>The launch argument that asks for the command; its value is the name.</summary>
    public const string Argument = "--add-character";

    /// <summary>The folders in the owner's home the sandboxed app may read.</summary>
    public static readonly string[] ReadableFolders = OwnerFile.ReadableFolders;

    /// <summary>Whether the launch arguments ask for the command.</summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <returns>True when <see cref="Argument"/> is present.</returns>
    public static bool IsRequested(IReadOnlyList<string> aArguments) => aArguments.Contains(Argument, StringComparer.Ordinal);

    /// <summary>Reads the words and the files, and checks them.</summary>
    /// <param name="aArguments">The process arguments.</param>
    /// <param name="aHome">The owner's real home folder.</param>
    /// <returns>The character to add.</returns>
    /// <exception cref="ArgumentException">A word or a file is missing or wrong; the message is plain words.</exception>
    public static CharacterAsIsRequest Read(IReadOnlyList<string> aArguments, string aHome)
    {
        string? Value(string aName)
        {
            var vAt = aArguments.ToList().IndexOf(aName);
            if (vAt < 0)
            {
                return null;
            }

            return vAt + 1 < aArguments.Count && !aArguments[vAt + 1].StartsWith("--", StringComparison.Ordinal) && aArguments[vAt + 1].Trim().Length > 0
                ? aArguments[vAt + 1]
                : throw new ArgumentException($"{aName} needs a value after it");
        }

        var vName = Value(Argument)!;
        var vLook = Value("--look") ?? throw new ArgumentException("--look is missing: the clothes, hair and age in words");
        var vPicture = Value("--picture") ?? throw new ArgumentException("--picture is missing: the picture file");
        var vVoice = Value("--voice");
        var vRequest = new CharacterAsIsRequest
        {
            Name = vName,
            Look = vLook,
            Picture = ReadFile(vPicture, aHome),
            VoiceFileName = vVoice is null ? null : Path.GetFileName(vVoice),
            Voice = vVoice is null ? null : ReadFile(vVoice, aHome),
            IsRealPersonPhoto = aArguments.Contains("--photo-of-a-real-person", StringComparer.Ordinal)
        };
        CharacterPhotoService.CheckAsIs(vRequest);
        return vRequest;
    }

    private static byte[] ReadFile(string aPath, string aHome)
    {
        using var vFile = OwnerFile.Open(aPath, aHome);
        if (vFile.Length > CharacterPhotoService.MaxUploadBytes)
        {
            throw new ArgumentException($"{vFile.Name} is too big (30 MB at most)");
        }

        try
        {
            var vBytes = new byte[vFile.Length];
            vFile.ReadExactly(vBytes);
            return vBytes;
        }
        catch (IOException vException)
        {
            throw new ArgumentException($"{vFile.Name} could not be read: {vException.Message}");
        }
    }
}
