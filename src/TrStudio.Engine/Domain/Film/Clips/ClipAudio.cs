using System.Buffers.Binary;
using System.Text;

namespace TrStudio.Engine.Domain.Film.Clips;

/// <summary>
/// Makes a voice clip fit the program's limits (2 to 15 seconds) on the WAV bytes themselves, in C#: quiet is added at the end of a clip
/// that is too short and a clip that is too long is cut. No ffmpeg is needed, so it works in the sandboxed Mac app (owner brief of 4 Dec 2026).
/// </summary>
public static class ClipAudio
{
    /// <summary>Pads or trims a PCM or float WAV.</summary>
    /// <param name="aWav">The WAV file's bytes.</param>
    /// <param name="aMinSeconds">The shortest length wanted; quiet is added to reach it.</param>
    /// <param name="aMaxSeconds">The longest length allowed; the rest is cut.</param>
    /// <returns>The new WAV bytes, the same bytes when nothing had to change, or null when the bytes are not a WAV this can read.</returns>
    public static byte[]? Fit(byte[] aWav, double aMinSeconds, double aMaxSeconds)
    {
        if (aWav.Length < 44 || Encoding.ASCII.GetString(aWav, 0, 4) != "RIFF" || Encoding.ASCII.GetString(aWav, 8, 4) != "WAVE")
        {
            return null;
        }

        int vFormat = 0, vChannels = 0, vRate = 0, vAlign = 0, vBits = 0, vDataAt = -1, vDataLength = 0;
        var vAt = 12;
        while (vAt + 8 <= aWav.Length)
        {
            var vId = Encoding.ASCII.GetString(aWav, vAt, 4);
            var vSize = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(aWav.AsSpan(vAt + 4)), (uint)int.MaxValue);
            if (vId == "fmt " && vAt + 8 + 16 <= aWav.Length)
            {
                vFormat = BinaryPrimitives.ReadUInt16LittleEndian(aWav.AsSpan(vAt + 8));
                vChannels = BinaryPrimitives.ReadUInt16LittleEndian(aWav.AsSpan(vAt + 10));
                vRate = (int)BinaryPrimitives.ReadUInt32LittleEndian(aWav.AsSpan(vAt + 12));
                vAlign = BinaryPrimitives.ReadUInt16LittleEndian(aWav.AsSpan(vAt + 20));
                vBits = BinaryPrimitives.ReadUInt16LittleEndian(aWav.AsSpan(vAt + 22));
            }
            else if (vId == "data")
            {
                vDataAt = vAt + 8;
                vDataLength = Math.Min(vSize, aWav.Length - vDataAt);
                break;
            }

            vAt += 8 + vSize + (vSize & 1);
        }

        var vKnown = vFormat is 1 or 3 or 0xFFFE;
        if (!vKnown || vChannels == 0 || vRate == 0 || vAlign == 0 || vDataAt < 0)
        {
            return null;
        }

        var vFrames = vDataLength / vAlign;
        var vWanted = vFrames;
        var vMin = (int)Math.Ceiling(aMinSeconds * vRate);
        var vMax = (int)Math.Floor(aMaxSeconds * vRate);
        if (vFrames < vMin)
        {
            vWanted = vMin;
        }
        else if (vFrames > vMax)
        {
            vWanted = vMax;
        }

        if (vWanted == vFrames && vDataLength == vFrames * vAlign && vDataAt + vDataLength == aWav.Length)
        {
            return aWav;
        }

        var vBytes = vWanted * vAlign;
        var vOut = new byte[vDataAt + vBytes];
        Array.Copy(aWav, vOut, vDataAt);
        Array.Copy(aWav, vDataAt, vOut, vDataAt, Math.Min(vBytes, vFrames * vAlign));
        if (vBytes > vFrames * vAlign && vBits == 8 && vFormat == 1)
        {
            // 8-bit PCM is unsigned: quiet is 128.
            Array.Fill(vOut, (byte)128, vDataAt + vFrames * vAlign, vBytes - vFrames * vAlign);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(vOut.AsSpan(vDataAt - 4), (uint)vBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(vOut.AsSpan(4), (uint)(vOut.Length - 8));
        return vOut;
    }

    /// <summary>
    /// Puts a voice on its own stretch of a shared timeline: <paramref name="aLeadSeconds"/> of quiet first, then the voice, then quiet to
    /// <paramref name="aTotalSeconds"/> (REQ-FN-155). The speakers of one shot each have a clip of their own; the video program takes every clip
    /// from the start of the shot, so a clip that waits through the lines before it keeps the speakers from talking over each other.
    /// </summary>
    /// <param name="aWav">The voice's WAV bytes.</param>
    /// <param name="aLeadSeconds">The quiet put before the voice.</param>
    /// <param name="aTotalSeconds">The length of the clip made (the voice is cut when it would run past it).</param>
    /// <returns>The new WAV bytes, or null when the bytes are not a WAV this can read.</returns>
    public static byte[]? Place(byte[] aWav, double aLeadSeconds, double aTotalSeconds)
    {
        if (aWav.Length < 44 || Encoding.ASCII.GetString(aWav, 0, 4) != "RIFF" || Encoding.ASCII.GetString(aWav, 8, 4) != "WAVE")
        {
            return null;
        }

        int vFormat = 0, vChannels = 0, vRate = 0, vAlign = 0, vBits = 0, vDataAt = -1, vDataLength = 0;
        var vAt = 12;
        while (vAt + 8 <= aWav.Length)
        {
            var vId = Encoding.ASCII.GetString(aWav, vAt, 4);
            var vSize = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(aWav.AsSpan(vAt + 4)), (uint)int.MaxValue);
            if (vId == "fmt " && vAt + 8 + 16 <= aWav.Length)
            {
                vFormat = BinaryPrimitives.ReadUInt16LittleEndian(aWav.AsSpan(vAt + 8));
                vChannels = BinaryPrimitives.ReadUInt16LittleEndian(aWav.AsSpan(vAt + 10));
                vRate = (int)BinaryPrimitives.ReadUInt32LittleEndian(aWav.AsSpan(vAt + 12));
                vAlign = BinaryPrimitives.ReadUInt16LittleEndian(aWav.AsSpan(vAt + 20));
                vBits = BinaryPrimitives.ReadUInt16LittleEndian(aWav.AsSpan(vAt + 22));
            }
            else if (vId == "data")
            {
                vDataAt = vAt + 8;
                vDataLength = Math.Min(vSize, aWav.Length - vDataAt);
                break;
            }

            vAt += 8 + vSize + (vSize & 1);
        }

        if (vFormat is not (1 or 3 or 0xFFFE) || vChannels == 0 || vRate == 0 || vAlign == 0 || vDataAt < 0)
        {
            return null;
        }

        var vVoiceFrames = vDataLength / vAlign;
        var vLeadFrames = (int)Math.Round(Math.Max(0, aLeadSeconds) * vRate);
        var vTotalFrames = Math.Max(vLeadFrames, (int)Math.Floor(aTotalSeconds * vRate));
        var vKeep = Math.Min(vVoiceFrames, vTotalFrames - vLeadFrames);
        var vBytes = vTotalFrames * vAlign;
        var vOut = new byte[vDataAt + vBytes];
        Array.Copy(aWav, vOut, vDataAt);
        if (vBits == 8 && vFormat == 1)
        {
            Array.Fill(vOut, (byte)128, vDataAt, vBytes);
        }

        Array.Copy(aWav, vDataAt, vOut, vDataAt + (vLeadFrames * vAlign), vKeep * vAlign);
        BinaryPrimitives.WriteUInt32LittleEndian(vOut.AsSpan(vDataAt - 4), (uint)vBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(vOut.AsSpan(4), (uint)(vOut.Length - 8));
        return vOut;
    }
}
