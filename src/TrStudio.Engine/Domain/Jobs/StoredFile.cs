using System.Buffers.Binary;
using TrStudio.Engine.Domain.Image;

namespace TrStudio.Engine.Domain.Jobs;

/// <summary>Whether a stored picture, clip or sound was written to its end (REQ-NFR-007). The version before wrote files in place, so one that was cut off is there too.</summary>
internal static class StoredFile
{
    /// <summary>Looks at the file itself, not at its name alone.</summary>
    /// <param name="aPath">The file.</param>
    /// <returns>Whether it is whole; null when its kind does not show that.</returns>
    public static bool? IsWhole(string aPath)
    {
        try
        {
            return Path.GetExtension(aPath).ToLowerInvariant() switch
            {
                ".png" => IsPng(aPath) && IsPicture(aPath),
                ".jpg" or ".jpeg" => StartsAndEnds(aPath, [0xFF, 0xD8, 0xFF], [0xFF, 0xD9]) && IsPicture(aPath),
                ".gif" => StartsAndEnds(aPath, "GIF8"u8, [0x3B]) && IsPicture(aPath),
                ".webp" => IsRiff(aPath) && IsPicture(aPath),
                ".wav" => IsRiff(aPath),
                ".mp4" or ".m4v" or ".mov" or ".m4a" => IsMovie(aPath),
                _ => null,
            };
        }
        catch (Exception vException) when (vException is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsPicture(string aPath)
    {
        try
        {
            var (vWidth, vHeight) = new ImageProcessor().Probe(File.ReadAllBytes(aPath));
            return vWidth > 0 && vHeight > 0;
        }
        catch (Exception vException) when (vException is not OutOfMemoryException)
        {
            return false;
        }
    }

    private static bool StartsAndEnds(string aPath, ReadOnlySpan<byte> aStart, ReadOnlySpan<byte> aEnd)
    {
        using var vFile = File.OpenRead(aPath);
        Span<byte> vBytes = stackalloc byte[8];
        return vFile.Length >= aStart.Length + aEnd.Length
            && vFile.ReadAtLeast(vBytes[..aStart.Length], aStart.Length, false) == aStart.Length && vBytes[..aStart.Length].SequenceEqual(aStart)
            && vFile.Seek(-aEnd.Length, SeekOrigin.End) >= 0
            && vFile.ReadAtLeast(vBytes[..aEnd.Length], aEnd.Length, false) == aEnd.Length && vBytes[..aEnd.Length].SequenceEqual(aEnd);
    }

    /// <summary>The length at its start is the length it has.</summary>
    private static bool IsRiff(string aPath)
    {
        using var vFile = File.OpenRead(aPath);
        Span<byte> vHead = stackalloc byte[8];
        return vFile.ReadAtLeast(vHead, 8, false) == 8 && vHead[..4].SequenceEqual("RIFF"u8) && vFile.Length >= 12 && vFile.Length == BinaryPrimitives.ReadUInt32LittleEndian(vHead[4..]) + 8L;
    }

    /// <summary>Part follows part up to the closing one, and nothing is behind it.</summary>
    private static bool IsPng(string aPath)
    {
        using var vFile = File.OpenRead(aPath);
        Span<byte> vHead = stackalloc byte[8];
        if (vFile.ReadAtLeast(vHead, 8, false) != 8 || !vHead.SequenceEqual<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return false;
        }

        while (vFile.ReadAtLeast(vHead, 8, false) == 8)
        {
            var vEnd = vFile.Position + BinaryPrimitives.ReadUInt32BigEndian(vHead) + 4L;
            if (vEnd > vFile.Length)
            {
                return false;
            }

            if (vHead[4..].SequenceEqual("IEND"u8))
            {
                return vEnd == vFile.Length;
            }

            vFile.Position = vEnd;
        }

        return false;
    }

    /// <summary>
    /// The boxes fill the file to its last byte. Among them are the one that says how to play it and one that holds picture or sound data, as long as it says. Data of
    /// no stated length ("up to the end of the file") does not show whether the file was cut off, so that is not whole.
    /// </summary>
    private static bool IsMovie(string aPath)
    {
        using var vFile = File.OpenRead(aPath);
        Span<byte> vHead = stackalloc byte[16];
        var (vAt, vIsPlayable, vHasData) = (0L, false, false);
        while (vAt < vFile.Length)
        {
            vFile.Position = vAt;
            if (vFile.ReadAtLeast(vHead[..8], 8, false) != 8)
            {
                return false;
            }

            var (vSize, vStart) = ((long)BinaryPrimitives.ReadUInt32BigEndian(vHead), 8);
            if (vSize == 1)
            {
                vStart = 16;
                vSize = vFile.ReadAtLeast(vHead[8..], 8, false) == 8 ? BinaryPrimitives.ReadInt64BigEndian(vHead[8..]) : 0;
            }

            if (vSize < vStart || vSize > vFile.Length - vAt)
            {
                return false;
            }

            vIsPlayable |= vHead[4..8].SequenceEqual("moov"u8);
            vHasData |= vHead[4..8].SequenceEqual("mdat"u8) && vSize > vStart;
            vAt += vSize;
        }

        return vIsPlayable && vHasData;
    }
}
