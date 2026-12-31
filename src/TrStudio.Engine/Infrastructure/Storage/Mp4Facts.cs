using System.Buffers.Binary;

namespace TrStudio.Engine.Infrastructure.Storage;

/// <summary>
/// An MP4 file's length, read from its own header (the movie header box), so a clip's true length is known without another program
/// (Codex review of 30 Dec 2026, finding 4: a 5 second TechieRag clip showed as 1 second on Video studio).
/// </summary>
public static class Mp4Facts
{
    /// <summary>The length in seconds, or null when the file is no readable MP4.</summary>
    /// <param name="aPath">The file.</param>
    /// <returns>The seconds.</returns>
    public static double? Seconds(string? aPath)
    {
        if (string.IsNullOrWhiteSpace(aPath) || !File.Exists(aPath))
        {
            return null;
        }

        try
        {
            using var vStream = File.OpenRead(aPath);
            return Find(vStream, 0, vStream.Length, "moov") is { } vMoov && Find(vStream, vMoov.Start, vMoov.End, "mvhd") is { } vHeader
                ? MovieSeconds(vStream, vHeader.Start)
                : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The picture's width and height, read from the clip's own track header, or null when the file is no readable MP4 (Codex check D).</summary>
    /// <param name="aPath">The file.</param>
    /// <returns>The size.</returns>
    public static (int Width, int Height)? Size(string? aPath)
    {
        if (string.IsNullOrWhiteSpace(aPath) || !File.Exists(aPath))
        {
            return null;
        }

        try
        {
            using var vStream = File.OpenRead(aPath);
            if (Find(vStream, 0, vStream.Length, "moov") is not { } vMoov)
            {
                return null;
            }

            var vFrom = vMoov.Start;
            while (Find(vStream, vFrom, vMoov.End, "trak") is { } vTrack)
            {
                if (Find(vStream, vTrack.Start, vTrack.End, "tkhd") is { } vHeader && TrackSize(vStream, vHeader.Start) is { } vSize)
                {
                    return vSize;
                }

                vFrom = vTrack.End;
            }

            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A track header's width and height (16.16 numbers), or null for a sound track (no size).</summary>
    private static (int Width, int Height)? TrackSize(Stream aStream, long aStart)
    {
        var vData = new byte[96];
        aStream.Position = aStart;
        var vRead = aStream.Read(vData, 0, vData.Length);
        var vAt = vData[0] == 1 ? 88 : 76;
        if (vRead < vAt + 8)
        {
            return null;
        }

        var vWidth = (int)(BinaryPrimitives.ReadUInt32BigEndian(vData.AsSpan(vAt, 4)) >> 16);
        var vHeight = (int)(BinaryPrimitives.ReadUInt32BigEndian(vData.AsSpan(vAt + 4, 4)) >> 16);
        return vWidth > 0 && vHeight > 0 ? (vWidth, vHeight) : null;
    }

    private static (long Start, long End)? Find(Stream aStream, long aFrom, long aTo, string aType)
    {
        var vHead = new byte[16];
        var vAt = aFrom;
        while (vAt + 8 <= aTo)
        {
            aStream.Position = vAt;
            if (aStream.Read(vHead, 0, 8) < 8)
            {
                return null;
            }

            long vSize = BinaryPrimitives.ReadUInt32BigEndian(vHead.AsSpan(0, 4));
            var vType = System.Text.Encoding.ASCII.GetString(vHead, 4, 4);
            var vBody = vAt + 8;
            if (vSize == 1)
            {
                if (aStream.Read(vHead, 8, 8) < 8)
                {
                    return null;
                }

                vSize = (long)BinaryPrimitives.ReadUInt64BigEndian(vHead.AsSpan(8, 8));
                vBody += 8;
            }
            else if (vSize == 0)
            {
                vSize = aTo - vAt;
            }

            if (vSize < 8 || vAt + vSize > aTo)
            {
                return null;
            }

            if (vType == aType)
            {
                return (vBody, vAt + vSize);
            }

            vAt += vSize;
        }

        return null;
    }

    private static double? MovieSeconds(Stream aStream, long aStart)
    {
        var vData = new byte[32];
        aStream.Position = aStart;
        var vRead = aStream.Read(vData, 0, vData.Length);
        if (vRead < 20 || (vData[0] == 1 && vRead < 32))
        {
            return null;
        }

        var (vScale, vDuration) = vData[0] == 1
            ? (BinaryPrimitives.ReadUInt32BigEndian(vData.AsSpan(20, 4)), (double)BinaryPrimitives.ReadUInt64BigEndian(vData.AsSpan(24, 8)))
            : (BinaryPrimitives.ReadUInt32BigEndian(vData.AsSpan(12, 4)), (double)BinaryPrimitives.ReadUInt32BigEndian(vData.AsSpan(16, 4)));
        return vScale > 0 && vDuration > 0 ? vDuration / vScale : null;
    }
}
