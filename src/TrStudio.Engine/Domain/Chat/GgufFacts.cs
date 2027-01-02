using System.Text;

namespace TrStudio.Engine.Domain.Chat;

/// <summary>What the first lines of a GGUF file say (BRD-381). The words of the model's dictionary, which come later, are not read.</summary>
/// <param name="ContextTokens">The most tokens the model reads at once, or null when it does not say.</param>
/// <param name="IsAdapter">Whether it is an add-on for another model.</param>
internal sealed record GgufFacts(int? ContextTokens, bool IsAdapter)
{
    private const uint Mark = 0x46554747;
    private const int MostValues = 10_000;
    private const ulong LongestText = 1024 * 1024;

    /// <summary>Reads the file's own description.</summary>
    /// <param name="aPath">The file.</param>
    /// <returns>The facts, or null when this is not a GGUF model.</returns>
    public static GgufFacts? Read(string aPath)
    {
        try
        {
            using var vFile = new BinaryReader(new FileStream(aPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8);
            if (vFile.ReadUInt32() != Mark || vFile.ReadUInt32() is not (2 or 3))
            {
                return null;
            }

            vFile.ReadUInt64();
            var vCount = Math.Min(vFile.ReadUInt64(), MostValues);
            var (vContext, vIsAdapter) = ((long?)null, false);
            for (ulong vAt = 0; vAt < vCount; vAt++)
            {
                var vName = Text(vFile);
                if (vName.StartsWith("tokenizer.", StringComparison.Ordinal))
                {
                    break;
                }

                var vValue = Value(vFile, vFile.ReadUInt32());
                vContext = vName.EndsWith(".context_length", StringComparison.Ordinal) ? vValue as long? : vContext;
                vIsAdapter |= vName == "general.type" && vValue as string == "adapter";
            }

            return new GgufFacts(vContext is > 0 and <= int.MaxValue ? (int)vContext.Value : null, vIsAdapter);
        }
        catch (Exception vProblem) when (vProblem is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static object? Value(BinaryReader aFile, uint aKind)
    {
        switch (aKind)
        {
            case 0 or 1 or 7:
                return (long)aFile.ReadByte();
            case 2 or 3:
                return (long)aFile.ReadUInt16();
            case 4:
                return (long)aFile.ReadUInt32();
            case 5:
                return (long)aFile.ReadInt32();
            case 6:
                aFile.ReadUInt32();
                return null;
            case 8:
                return Text(aFile);
            case 9:
                var vKind = aFile.ReadUInt32();
                for (var vLeft = aFile.ReadUInt64(); vLeft > 0; vLeft--)
                {
                    Value(aFile, vKind);
                }

                return null;
            case 10 or 11:
                return aFile.ReadInt64();
            case 12:
                aFile.ReadInt64();
                return null;
            default:
                throw new InvalidDataException("An unknown kind of value.");
        }
    }

    private static string Text(BinaryReader aFile)
    {
        var vLength = aFile.ReadUInt64();
        var vBytes = vLength <= LongestText ? aFile.ReadBytes((int)vLength) : throw new InvalidDataException("A text is too long.");
        return vBytes.Length == (int)vLength ? Encoding.UTF8.GetString(vBytes) : throw new EndOfStreamException();
    }
}
