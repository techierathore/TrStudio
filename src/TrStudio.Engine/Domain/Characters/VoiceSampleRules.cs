using System.Buffers.Binary;
using System.Text;

namespace TrStudio.Engine.Domain.Characters;

/// <summary>
/// The rules of a character's voice sample (REQ-UI-184, BRD-302): a WAV or MP3 clip of 2 to 15 seconds. The length is read from the
/// bytes themselves, in C#, so no outside program is needed in the sandboxed Mac app.
/// </summary>
public static class VoiceSampleRules
{
    /// <summary>The shortest voice sample, in seconds.</summary>
    public const double MinSeconds = 2.0;

    /// <summary>The longest voice sample, in seconds.</summary>
    public const double MaxSeconds = 15.0;

    /// <summary>A clip of "2 seconds" is a few thousandths short once its bytes are counted; this much is forgiven at either end.</summary>
    public const double Tolerance = 0.05;

    /// <summary>The file endings a voice sample may have.</summary>
    public static readonly string[] Extensions = { ".wav", ".mp3" };

    /// <summary>The words the Local voice speaks when it makes the sample for a character.</summary>
    /// <param name="aName">The character's name.</param>
    /// <returns>A short line of about five seconds.</returns>
    public static string SampleLine(string aName)
        => $"Hello, my name is {aName.Trim()}. This is how my voice sounds, and I will speak all of my lines like this.";

    /// <summary>The length of a WAV or MP3 file in seconds.</summary>
    /// <param name="aBytes">The file.</param>
    /// <param name="aExtension">The file ending, e.g. <c>.wav</c>.</param>
    /// <returns>The seconds, or null when the bytes are not a clip that can be read.</returns>
    public static double? Seconds(byte[] aBytes, string aExtension)
    {
        var vExtension = (aExtension ?? string.Empty).ToLowerInvariant();
        return vExtension switch
        {
            ".wav" => WavSeconds(aBytes),
            ".mp3" => Mp3Seconds(aBytes),
            _ => null
        };
    }

    /// <summary>A plain sentence when the length is not allowed, else null.</summary>
    /// <param name="aSeconds">The clip's length, or null when unreadable.</param>
    /// <returns>The problem in plain words, or null.</returns>
    public static string? Problem(double? aSeconds)
    {
        if (aSeconds is not { } vSeconds)
        {
            return "That voice clip could not be read. Pick a WAV or MP3 file.";
        }

        if (vSeconds < MinSeconds - Tolerance)
        {
            return $"That clip is {vSeconds:0.#} seconds long. A voice sample must be 2 to 15 seconds.";
        }

        return vSeconds > MaxSeconds + Tolerance ? $"That clip is {vSeconds:0.#} seconds long. A voice sample must be 2 to 15 seconds. Cut it shorter." : null;
    }

    /// <summary>The length of a PCM or float WAV, walking its chunks.</summary>
    /// <param name="aWav">The file.</param>
    /// <returns>The seconds, or null.</returns>
    public static double? WavSeconds(byte[] aWav)
    {
        if (aWav.Length < 44 || Encoding.ASCII.GetString(aWav, 0, 4) != "RIFF" || Encoding.ASCII.GetString(aWav, 8, 4) != "WAVE")
        {
            return null;
        }

        var vByteRate = 0;
        var vAt = 12;
        while (vAt + 8 <= aWav.Length)
        {
            var vId = Encoding.ASCII.GetString(aWav, vAt, 4);
            var vSize = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(aWav.AsSpan(vAt + 4)), (uint)int.MaxValue);
            if (vId == "fmt " && vAt + 8 + 12 <= aWav.Length)
            {
                vByteRate = (int)BinaryPrimitives.ReadUInt32LittleEndian(aWav.AsSpan(vAt + 16));
            }
            else if (vId == "data")
            {
                var vLength = Math.Min(vSize, aWav.Length - (vAt + 8));
                return vByteRate > 0 ? (double)vLength / vByteRate : null;
            }

            vAt += 8 + vSize + (vSize & 1);
        }

        return null;
    }

    private static readonly int[] cBitratesV1L3 = { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 0 };
    private static readonly int[] cBitratesV2L3 = { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160, 0 };
    private static readonly int[] cRatesV1 = { 44100, 48000, 32000, 0 };

    /// <summary>The length of an MP3 (layer 3), by adding up its frames; an ID3 tag in front is skipped.</summary>
    /// <param name="aMp3">The file.</param>
    /// <returns>The seconds, or null.</returns>
    public static double? Mp3Seconds(byte[] aMp3)
    {
        var vAt = 0;
        if (aMp3.Length > 10 && aMp3[0] == 'I' && aMp3[1] == 'D' && aMp3[2] == '3')
        {
            vAt = 10 + ((aMp3[6] & 0x7F) << 21 | (aMp3[7] & 0x7F) << 14 | (aMp3[8] & 0x7F) << 7 | (aMp3[9] & 0x7F));
        }

        double vSeconds = 0;
        var vFrames = 0;
        while (vAt + 4 <= aMp3.Length)
        {
            if (aMp3[vAt] != 0xFF || (aMp3[vAt + 1] & 0xE0) != 0xE0)
            {
                vAt++;
                continue;
            }

            var vVersionBits = (aMp3[vAt + 1] >> 3) & 3;
            var vLayerBits = (aMp3[vAt + 1] >> 1) & 3;
            var vBitrateIndex = aMp3[vAt + 2] >> 4;
            var vRateIndex = (aMp3[vAt + 2] >> 2) & 3;
            if (vVersionBits == 1 || vLayerBits != 1 || vBitrateIndex is 0 or 15 || vRateIndex == 3)
            {
                vAt++;
                continue;
            }

            var vV1 = vVersionBits == 3;
            var vRate = cRatesV1[vRateIndex] / (vV1 ? 1 : vVersionBits == 2 ? 2 : 4);
            var vBitrate = (vV1 ? cBitratesV1L3 : cBitratesV2L3)[vBitrateIndex] * 1000;
            var vPadding = (aMp3[vAt + 2] >> 1) & 1;
            var vSamples = vV1 ? 1152 : 576;
            var vLength = (vV1 ? 144 : 72) * vBitrate / vRate + vPadding;
            if (vLength < 4)
            {
                vAt++;
                continue;
            }

            vSeconds += (double)vSamples / vRate;
            vFrames++;
            vAt += vLength;
        }

        return vFrames > 0 ? vSeconds : null;
    }
}
