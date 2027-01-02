using System.Buffers.Binary;
using System.Text;
using TrStudio.Engine.Domain.Characters;
using TrStudio.Engine.Infrastructure.Storage;
using TrStudio.Models.Contracts;
using ImageFile = SixLabors.ImageSharp.Image;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>What a finished file really is, read from the file itself and not from what was asked (REQ-FN-191).</summary>
internal static class MadeFile
{
    /// <summary>Reads a result. A file that is missing, empty or not what its ending says is no result.</summary>
    /// <param name="aPath">The file.</param>
    /// <returns>The facts, without id and digest; null when it is no result.</returns>
    public static StudioResultAsset? Read(string aPath)
    {
        var vFacts = new FileInfo(aPath);
        if (!vFacts.Exists || vFacts.Length == 0)
        {
            return null;
        }

        try
        {
            switch (vFacts.Extension.ToLowerInvariant())
            {
                case ".png" or ".jpg" or ".jpeg" or ".webp":
                    var vPicture = ImageFile.Identify(aPath);
                    return new StudioResultAsset { Kind = "image", Width = vPicture.Width, Height = vPicture.Height };
                case ".mp4":
                    return Mp4Facts.Seconds(aPath) is { } vLength
                        ? new StudioResultAsset { Kind = "video", Width = Mp4Facts.Size(aPath)?.Width, Height = Mp4Facts.Size(aPath)?.Height, Seconds = Math.Round(vLength, 2), HasSound = HasSound(aPath) }
                        : null;
                case ".wav":
                    return VoiceSampleRules.WavSeconds(File.ReadAllBytes(aPath)) is { } vSound ? new StudioResultAsset { Kind = "audio", Seconds = Math.Round(vSound, 2), HasSound = true } : null;
                case ".mp3" or ".m4a" or ".flac":
                    return new StudioResultAsset { Kind = "audio", HasSound = true };
                case ".glb":
                    return Starts(aPath, "glTF"u8) ? new StudioResultAsset { Kind = "model3d" } : null;
                default:
                    return null;
            }
        }
        catch (Exception vUnreadable) when (vUnreadable is IOException or SixLabors.ImageSharp.ImageFormatException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Whether an MP4 has a sound track: a track whose handler is "soun".</summary>
    /// <param name="aPath">The clip.</param>
    /// <returns>Whether it has sound.</returns>
    public static bool HasSound(string aPath)
    {
        using var vStream = File.OpenRead(aPath);
        return Boxes(vStream, 0, vStream.Length).Where(aBox => aBox.Type == "moov").SelectMany(aMovie => Boxes(vStream, aMovie.Start, aMovie.End)).Where(aBox => aBox.Type == "trak")
            .SelectMany(aTrack => Boxes(vStream, aTrack.Start, aTrack.End)).Where(aBox => aBox.Type == "mdia").SelectMany(aMedia => Boxes(vStream, aMedia.Start, aMedia.End))
            .Where(aBox => aBox.Type == "hdlr" && aBox.End - aBox.Start >= 12).ToArray().Any(aHandler =>
            {
                var vKind = new byte[4];
                vStream.Position = aHandler.Start + 8;
                return vStream.ReadAtLeast(vKind, 4, false) == 4 && Encoding.ASCII.GetString(vKind) == "soun";
            });
    }

    private static List<(string Type, long Start, long End)> Boxes(FileStream aStream, long aFrom, long aTo)
    {
        var vBoxes = new List<(string, long, long)>();
        var vHead = new byte[16];
        for (var vAt = aFrom; vAt + 8 <= aTo;)
        {
            aStream.Position = vAt;
            if (aStream.ReadAtLeast(vHead.AsSpan(0, 8), 8, false) < 8)
            {
                break;
            }

            long vSize = BinaryPrimitives.ReadUInt32BigEndian(vHead);
            var vBody = 8;
            if (vSize == 1)
            {
                if (aStream.ReadAtLeast(vHead.AsSpan(8, 8), 8, false) < 8)
                {
                    break;
                }

                vSize = BinaryPrimitives.ReadInt64BigEndian(vHead.AsSpan(8));
                vBody = 16;
            }

            vSize = vSize == 0 ? aTo - vAt : vSize;
            if (vSize < vBody || vSize > aTo - vAt)
            {
                break;
            }

            vBoxes.Add((Encoding.ASCII.GetString(vHead, 4, 4), vAt + vBody, vAt + vSize));
            vAt += vSize;
        }

        return vBoxes;
    }

    private static bool Starts(string aPath, ReadOnlySpan<byte> aMark)
    {
        using var vStream = File.OpenRead(aPath);
        var vHead = new byte[aMark.Length];
        return vStream.ReadAtLeast(vHead, vHead.Length, false) == vHead.Length && aMark.SequenceEqual(vHead);
    }
}
