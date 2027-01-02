using System.Buffers.Binary;
using System.Text;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>A sound as samples: 48000 a second, left and right one after the other.</summary>
/// <param name="Samples">The samples, -1 to 1.</param>
public sealed record CartoonTrack(float[] Samples)
{
    /// <summary>The samples a second.</summary>
    public const int Rate = 48000;

    /// <summary>The length in seconds.</summary>
    public double Seconds => Samples.Length / 2.0 / Rate;
}

/// <summary>One scene's place in the film's sound.</summary>
/// <param name="Sound">The clip's own sound, or null when the scene is quiet.</param>
/// <param name="Seconds">How long the scene runs in the film.</param>
public sealed record CartoonPassage(CartoonTrack? Sound, double Seconds);

/// <summary>
/// The sound work of Films in C#, the same on the Mac app and the test host (BRD-342): the lines of one speaker joined into one
/// clip, every scene brought to the same loudness, the tune under them and quieter while someone speaks, and no peak over the limit.
/// </summary>
public static class CartoonSound
{
    /// <summary>The loudness every scene is brought to (LUFS, as phones and video sites use).</summary>
    public const double TargetLoudness = -16;

    /// <summary>The highest peak of the film's sound.</summary>
    public const float Limit = 0.95f;

    private const double TuneLevel = 0.30;
    private const double TuneUnderSpeech = 0.10;

    /// <summary>How far under the scenes' loudness the tune plays where there is nothing else to hear (the closing picture).</summary>
    private const double TuneAloneBelow = 3;

    /// <summary>Joins spoken lines into one WAV with a short pause between them; all come from the same voice, so they have the same form.</summary>
    /// <param name="aLines">The WAV files.</param>
    /// <param name="aPauseSeconds">The pause between two lines.</param>
    /// <returns>One WAV (one channel, 16 bit).</returns>
    public static byte[] Join(IReadOnlyList<byte[]> aLines, double aPauseSeconds = 0.35)
    {
        var vAll = new List<float>();
        var vRate = 0;
        foreach (var vLine in aLines)
        {
            var (vSamples, vOwnRate) = ReadMono(vLine);
            vRate = vRate == 0 ? vOwnRate : vRate;
            if (vAll.Count > 0)
            {
                vAll.AddRange(new float[(int)(aPauseSeconds * vRate)]);
            }

            vAll.AddRange(vOwnRate == vRate ? vSamples : Resample(vSamples, vOwnRate, vRate));
        }

        return Write(vAll.ToArray(), 1, vRate);
    }

    /// <summary>The loudness of a sound after ITU-R BS.1770 (LUFS); very low when it is quiet all through.</summary>
    /// <param name="aTrack">The sound.</param>
    /// <returns>The loudness.</returns>
    public static double Loudness(CartoonTrack aTrack)
    {
        var vFrames = aTrack.Samples.Length / 2;
        const int cBlock = CartoonTrack.Rate * 4 / 10;
        const int cStep = cBlock / 4;
        var vPower = new double[Math.Max(1, (vFrames / cStep) + 1)];
        for (var vChannel = 0; vChannel < 2; vChannel++)
        {
            // The two filters of BS.1770 at 48000 a second: the head's shelf, then the low cut.
            double vA1 = 0, vA2 = 0, vB1 = 0, vB2 = 0, vC1 = 0, vC2 = 0;
            for (var vFrame = 0; vFrame < vFrames; vFrame++)
            {
                double vIn = aTrack.Samples[(vFrame * 2) + vChannel];
                var vShelf = (1.53512485958697 * vIn) - (2.69169618940638 * vA1) + (1.19839281085285 * vA2) + (1.69065929318241 * vB1) - (0.73248077421585 * vB2);
                var vOut = vShelf - (2 * vB1) + vB2 + (1.99004745483398 * vC1) - (0.99007225036621 * vC2);
                (vA2, vA1, vB2, vB1, vC2, vC1) = (vA1, vIn, vB1, vShelf, vC1, vOut);
                vPower[vFrame / cStep] += vOut * vOut;
            }
        }

        var vBlocks = Enumerable.Range(0, Math.Max(1, vPower.Length - 4)).Select(aStart => vPower.Skip(aStart).Take(4).Sum() / cBlock).ToList();
        var vHeard = vBlocks.Where(aBlock => ToLoudness(aBlock) > -70).ToList();
        if (vHeard.Count == 0)
        {
            return -70;
        }

        var vGate = ToLoudness(vHeard.Average()) - 10;
        return ToLoudness(vHeard.Where(aBlock => ToLoudness(aBlock) > vGate).DefaultIfEmpty(vHeard.Max()).Average());
    }

    /// <summary>Makes the whole film's sound.</summary>
    /// <param name="aPassages">Every stretch of the film in order, a cartoon's closing picture last.</param>
    /// <param name="aTune">The tune, or null.</param>
    /// <returns>A WAV as long as the film.</returns>
    public static byte[] Film(IReadOnlyList<CartoonPassage> aPassages, CartoonTrack? aTune)
    {
        var vSpeech = new float[(int)Math.Round(aPassages.Sum(aPassage => aPassage.Seconds) * CartoonTrack.Rate) * 2];
        var vAt = 0.0;
        foreach (var vPassage in aPassages)
        {
            if (vPassage.Sound is { Samples.Length: > 0 } vSound)
            {
                var vStart = (int)Math.Round(vAt * CartoonTrack.Rate) * 2;
                var vLength = Math.Min(Math.Min((int)(vPassage.Seconds * CartoonTrack.Rate) * 2, vSound.Samples.Length), vSpeech.Length - vStart);
                var vCut = new CartoonTrack(vSound.Samples[..vLength]);
                var vGain = Gain(Loudness(vCut));
                var vFade = CartoonTrack.Rate / 50 * 2;
                for (var vIndex = 0; vIndex < vLength; vIndex++)
                {
                    // A clip starts and ends from quiet in two hundredths of a second, so no join clicks.
                    var vEdge = Math.Min(1f, Math.Min(vIndex, vLength - 1 - vIndex) / (float)vFade);
                    vSpeech[vStart + vIndex] = (float)(vCut.Samples[vIndex] * vGain * vEdge);
                }
            }

            vAt += vPassage.Seconds;
        }

        // Each stretch is limited first, so a loud word does not make the tune dip.
        LimitPeaks(vSpeech);
        if (aTune is { Samples.Length: > 0 })
        {
            AddTune(vSpeech, aTune, aPassages);
            LimitPeaks(vSpeech);
        }

        return Write(vSpeech, 2, CartoonTrack.Rate);
    }

    /// <summary>Reads a WAV (16, 24 or 32 bit, or float) as one channel.</summary>
    /// <param name="aWav">The file's bytes.</param>
    /// <returns>The samples and how many there are a second.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a WAV this can read.</exception>
    public static (float[] Samples, int Rate) ReadMono(byte[] aWav)
    {
        if (aWav.Length < 44 || Encoding.ASCII.GetString(aWav, 0, 4) != "RIFF")
        {
            throw new InvalidDataException("The spoken line is not a WAV sound.");
        }

        int vFormat = 0, vChannels = 0, vRate = 0, vBits = 0;
        for (var vAt = 12; vAt + 8 <= aWav.Length;)
        {
            var vId = Encoding.ASCII.GetString(aWav, vAt, 4);
            var vSize = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(aWav.AsSpan(vAt + 4)), (uint)(aWav.Length - vAt - 8));
            var vBody = aWav.AsSpan(vAt + 8, vSize);
            if (vId == "fmt ")
            {
                vFormat = BinaryPrimitives.ReadUInt16LittleEndian(vBody);
                vChannels = BinaryPrimitives.ReadUInt16LittleEndian(vBody[2..]);
                vRate = BinaryPrimitives.ReadInt32LittleEndian(vBody[4..]);
                vBits = BinaryPrimitives.ReadUInt16LittleEndian(vBody[14..]);
            }
            else if (vId == "data" && vChannels > 0 && vBits is 16 or 24 or 32)
            {
                var vStep = vBits / 8;
                var vSamples = new float[vSize / (vStep * vChannels)];
                for (var vIndex = 0; vIndex < vSamples.Length; vIndex++)
                {
                    var vSum = 0.0;
                    for (var vChannel = 0; vChannel < vChannels; vChannel++)
                    {
                        var vOne = vBody.Slice(((vIndex * vChannels) + vChannel) * vStep, vStep);
                        vSum += vBits == 16 ? BinaryPrimitives.ReadInt16LittleEndian(vOne) / 32768.0
                            : vBits == 24 ? ((vOne[0] << 8) | (vOne[1] << 16) | (vOne[2] << 24)) / 2147483648.0
                            : vFormat == 1 ? BinaryPrimitives.ReadInt32LittleEndian(vOne) / 2147483648.0
                            : BinaryPrimitives.ReadSingleLittleEndian(vOne);
                    }

                    vSamples[vIndex] = (float)(vSum / vChannels);
                }

                return (vSamples, vRate);
            }

            vAt += 8 + vSize + (vSize & 1);
        }

        throw new InvalidDataException("The spoken line's sound could not be read.");
    }

    /// <summary>Writes a 16 bit WAV.</summary>
    /// <param name="aSamples">The samples.</param>
    /// <param name="aChannels">1 or 2.</param>
    /// <param name="aRate">Samples a second.</param>
    /// <returns>The file's bytes.</returns>
    public static byte[] Write(float[] aSamples, int aChannels, int aRate)
    {
        var vOut = new byte[44 + (aSamples.Length * 2)];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(vOut, 0);
        BinaryPrimitives.WriteInt32LittleEndian(vOut.AsSpan(4), vOut.Length - 8);
        Encoding.ASCII.GetBytes("WAVEfmt ").CopyTo(vOut, 8);
        BinaryPrimitives.WriteInt32LittleEndian(vOut.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(vOut.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(vOut.AsSpan(22), (short)aChannels);
        BinaryPrimitives.WriteInt32LittleEndian(vOut.AsSpan(24), aRate);
        BinaryPrimitives.WriteInt32LittleEndian(vOut.AsSpan(28), aRate * aChannels * 2);
        BinaryPrimitives.WriteInt16LittleEndian(vOut.AsSpan(32), (short)(aChannels * 2));
        BinaryPrimitives.WriteInt16LittleEndian(vOut.AsSpan(34), 16);
        Encoding.ASCII.GetBytes("data").CopyTo(vOut, 36);
        BinaryPrimitives.WriteInt32LittleEndian(vOut.AsSpan(40), aSamples.Length * 2);
        for (var vIndex = 0; vIndex < aSamples.Length; vIndex++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(vOut.AsSpan(44 + (vIndex * 2)), (short)Math.Round(Math.Clamp(aSamples[vIndex], -1f, 1f) * 32767));
        }

        return vOut;
    }

    private static double ToLoudness(double aPower) => aPower <= 0 ? -200 : -0.691 + (10 * Math.Log10(aPower));

    /// <summary>The gain that brings a loudness to the target; a nearly quiet clip is raised by 20 dB at most.</summary>
    private static double Gain(double aLoudness) => aLoudness <= -69 ? 1 : Math.Pow(10, Math.Min(20, TargetLoudness - aLoudness) / 20);

    private static void AddTune(float[] aFilm, CartoonTrack aTune, IReadOnlyList<CartoonPassage> aPassages)
    {
        var vTuneGain = Gain(Loudness(aTune));
        const int cBlock = CartoonTrack.Rate / 100;
        var vFrames = aFilm.Length / 2;
        var vTuneFrames = aTune.Samples.Length / 2;
        var vSpoken = new bool[(vFrames / cBlock) + 1];
        for (var vFrame = 0; vFrame < vFrames; vFrame++)
        {
            vSpoken[vFrame / cBlock] |= Math.Abs(aFilm[vFrame * 2]) > 0.03f || Math.Abs(aFilm[(vFrame * 2) + 1]) > 0.03f;
        }

        // Where a stretch has no sound of its own (the closing picture), the tune is what is heard: the part of the tune that plays there is
        // brought near the scenes' loudness, however soft the tune is at that place.
        var vAlone = new double[vSpoken.Length];
        var vAt = 0.0;
        foreach (var vPassage in aPassages)
        {
            var vStart = Math.Min(vFrames, (int)Math.Round(vAt * CartoonTrack.Rate));
            vAt += vPassage.Seconds;
            var vEnd = Math.Min(vFrames, (int)Math.Round(vAt * CartoonTrack.Rate));
            if (vPassage.Sound is { Samples.Length: > 0 } || vEnd <= vStart)
            {
                continue;
            }

            var vPart = new float[(vEnd - vStart) * 2];
            for (var vFrame = vStart; vFrame < vEnd; vFrame++)
            {
                var vFrom = vFrame % vTuneFrames * 2;
                vPart[(vFrame - vStart) * 2] = aTune.Samples[vFrom];
                vPart[((vFrame - vStart) * 2) + 1] = aTune.Samples[vFrom + 1];
            }

            Array.Fill(vAlone, Gain(Loudness(new CartoonTrack(vPart))) * Math.Pow(10, -TuneAloneBelow / 20), vStart / cBlock, (vEnd / cBlock) - (vStart / cBlock));
        }

        var vLevel = vTuneGain * TuneLevel;
        for (var vFrame = 0; vFrame < vFrames; vFrame++)
        {
            // Quieter from 0.3 s before a word to 0.5 s after it, and the change itself takes about a fifth of a second.
            if (vFrame % cBlock == 0)
            {
                var vBlock = vFrame / cBlock;
                var vNear = Enumerable.Range(Math.Max(0, vBlock - 50), Math.Min(81, vSpoken.Length - Math.Max(0, vBlock - 50))).Any(aIndex => vSpoken[aIndex]);
                var vWanted = vAlone[vBlock] > 0 ? vAlone[vBlock] : vTuneGain * (vNear ? TuneUnderSpeech : TuneLevel);
                vLevel += (vWanted - vLevel) * 0.08;
            }

            var vFade = Math.Min(1, Math.Min(vFrame, vFrames - vFrame) / (double)CartoonTrack.Rate);
            var vTuneAt = vFrame % vTuneFrames * 2;
            aFilm[vFrame * 2] += (float)(aTune.Samples[vTuneAt] * vLevel * vFade);
            aFilm[(vFrame * 2) + 1] += (float)(aTune.Samples[vTuneAt + 1] * vLevel * vFade);
        }
    }

    /// <summary>Brings every peak under the limit: the sound is turned down a little ahead of the peak and back up after it.</summary>
    private static void LimitPeaks(float[] aSamples)
    {
        const int cBlock = CartoonTrack.Rate / 200;
        var vFrames = aSamples.Length / 2;
        var vNeed = Enumerable.Repeat(1.0, (vFrames / cBlock) + 3).ToArray();
        for (var vFrame = 0; vFrame < vFrames; vFrame++)
        {
            var vPeak = Math.Max(Math.Abs(aSamples[vFrame * 2]), Math.Abs(aSamples[(vFrame * 2) + 1]));
            if (vPeak > Limit)
            {
                vNeed[vFrame / cBlock] = Math.Min(vNeed[vFrame / cBlock], Limit / vPeak);
            }
        }

        // The gain at each block's edge is the lowest need on either side of it; afterwards it comes back slowly.
        var vEdge = new double[vNeed.Length + 1];
        vEdge[0] = vNeed[0];
        for (var vBlock = 1; vBlock < vNeed.Length; vBlock++)
        {
            vEdge[vBlock] = Math.Min(Math.Min(vNeed[vBlock - 1], vNeed[vBlock]), vEdge[vBlock - 1] + 0.05);
        }

        for (var vFrame = 0; vFrame < vFrames; vFrame++)
        {
            var vBlock = vFrame / cBlock;
            var vPart = (vFrame % cBlock) / (double)cBlock;
            var vGain = (float)((vEdge[vBlock] * (1 - vPart)) + (vEdge[vBlock + 1] * vPart));
            aSamples[vFrame * 2] *= vGain;
            aSamples[(vFrame * 2) + 1] *= vGain;
        }
    }

    /// <summary>The same sound with another number of samples a second.</summary>
    /// <param name="aSamples">One channel.</param>
    /// <param name="aFrom">Its samples a second.</param>
    /// <param name="aTo">The wanted samples a second.</param>
    /// <returns>The samples.</returns>
    internal static float[] Resample(float[] aSamples, int aFrom, int aTo)
    {
        var vOut = new float[(int)((long)aSamples.Length * aTo / aFrom)];
        for (var vIndex = 0; vIndex < vOut.Length; vIndex++)
        {
            var vAt = vIndex * (double)aFrom / aTo;
            var vLow = (int)vAt;
            var vHigh = Math.Min(vLow + 1, aSamples.Length - 1);
            vOut[vIndex] = (float)(aSamples[vLow] + ((aSamples[vHigh] - aSamples[vLow]) * (vAt - vLow)));
        }

        return vOut;
    }
}
