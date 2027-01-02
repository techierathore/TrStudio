using System.Buffers.Binary;

namespace TrStudio.Engine.Providers.LocalVoice;

/// <summary>Puts the head of a WAV file before 16-bit one-channel samples.</summary>
public static class VoiceWave
{
    /// <summary>Makes the file.</summary>
    /// <param name="aSamples">The samples, little-endian.</param>
    /// <param name="aRate">The samples in a second.</param>
    /// <returns>The bytes of a WAV file.</returns>
    public static byte[] Of(ReadOnlySpan<byte> aSamples, int aRate)
    {
        var vFile = new byte[44 + aSamples.Length];
        "RIFF"u8.CopyTo(vFile);
        BinaryPrimitives.WriteInt32LittleEndian(vFile.AsSpan(4), 36 + aSamples.Length);
        "WAVEfmt "u8.CopyTo(vFile.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(vFile.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(vFile.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(vFile.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(vFile.AsSpan(24), aRate);
        BinaryPrimitives.WriteInt32LittleEndian(vFile.AsSpan(28), aRate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(vFile.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(vFile.AsSpan(34), 16);
        "data"u8.CopyTo(vFile.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(vFile.AsSpan(40), aSamples.Length);
        aSamples.CopyTo(vFile.AsSpan(44));
        return vFile;
    }
}
