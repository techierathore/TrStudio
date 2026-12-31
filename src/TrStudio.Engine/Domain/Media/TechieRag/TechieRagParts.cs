using System.Text;
using System.Text.RegularExpressions;

namespace TrStudio.Engine.Domain.Media.TechieRag;

/// <summary>
/// Pure rules for TechieRag's 15-second limit (BRD-368, BRD-369): a script in parts of whole sentences, each at most 15
/// seconds, in order, with nothing dropped; and kept voice samples fitted to TechieRag's limits (each 2 to 15 seconds,
/// at most three, 15 seconds together) by keeping the start of a longer WAV sample.
/// </summary>
public static partial class TechieRagParts
{
    /// <summary>The most seconds TechieRag makes in one call.</summary>
    public const double MostSeconds = 15;

    /// <summary>Words spoken a second, for the length of a part (a calm narrator).</summary>
    public const double WordsPerSecond = 2.4;

    /// <summary>The seconds a part of text takes to say, with half a second of air, at most 15.</summary>
    /// <param name="aText">The words.</param>
    /// <returns>The seconds.</returns>
    public static double SecondsOf(string aText) =>
        Math.Min(MostSeconds, Math.Round(Words(aText) / WordsPerSecond + 0.5, 1));

    /// <summary>Splits a script into parts of whole sentences, each at most 15 seconds; a sentence longer than that is split at its commas, then between words.</summary>
    /// <param name="aScript">The script.</param>
    /// <returns>The parts in order; joined with spaces they hold every word of the script.</returns>
    public static IReadOnlyList<string> Split(string aScript)
    {
        var vMostWords = (int)Math.Floor((MostSeconds - 0.5) * WordsPerSecond);
        var vPieces = new List<string>();
        foreach (var vSentence in Sentences().Split(aScript.Trim()).Where(s => s.Trim().Length > 0))
        {
            if (Words(vSentence) <= vMostWords)
            {
                vPieces.Add(vSentence.Trim());
                continue;
            }

            foreach (var vClause in vSentence.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var vWords = vClause.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                for (var vAt = 0; vAt < vWords.Length; vAt += vMostWords)
                {
                    vPieces.Add(string.Join(' ', vWords.Skip(vAt).Take(vMostWords)));
                }
            }
        }

        var vParts = new List<string>();
        var vCurrent = new StringBuilder();
        foreach (var vPiece in vPieces)
        {
            var vTry = vCurrent.Length == 0 ? vPiece : vCurrent + " " + vPiece;
            if (vCurrent.Length > 0 && Words(vTry) > vMostWords)
            {
                vParts.Add(vCurrent.ToString());
                vCurrent.Clear();
                vTry = vPiece;
            }

            vCurrent.Clear().Append(vTry);
        }

        if (vCurrent.Length > 0)
        {
            vParts.Add(vCurrent.ToString());
        }

        return vParts;
    }

    /// <summary>The share of 15 seconds each of so many voice samples may have, at least 2 seconds.</summary>
    /// <param name="aCount">How many samples, 1 to 3.</param>
    /// <returns>The seconds each.</returns>
    public static double ShareOf(int aCount) => Math.Max(2, Math.Floor(MostSeconds / Math.Max(1, aCount) * 10) / 10 - 0.1);

    /// <summary>
    /// Writes a copy of a PCM WAV sample cut to its first <paramref name="aSeconds"/> seconds when it is longer; returns
    /// the original when it is short enough, or when it is not a plain PCM WAV (TechieRag then checks it itself).
    /// </summary>
    /// <param name="aPath">The sample.</param>
    /// <param name="aSeconds">The most seconds.</param>
    /// <param name="aFolder">Where the cut copy goes.</param>
    /// <returns>The file to give TechieRag.</returns>
    public static string Fit(string aPath, double aSeconds, string aFolder)
    {
        try
        {
            var vBytes = File.ReadAllBytes(aPath);
            if (vBytes.Length < 44 || Encoding.ASCII.GetString(vBytes, 0, 4) != "RIFF" || Encoding.ASCII.GetString(vBytes, 8, 4) != "WAVE")
            {
                return aPath;
            }

            int vAt = 12, vByteRate = 0, vBlock = 0, vFmtAt = -1, vFmtSize = 0;
            while (vAt + 8 <= vBytes.Length)
            {
                var vId = Encoding.ASCII.GetString(vBytes, vAt, 4);
                var vSize = BitConverter.ToInt32(vBytes, vAt + 4);
                if (vId == "fmt ")
                {
                    vFmtAt = vAt;
                    vFmtSize = vSize;
                    vByteRate = BitConverter.ToInt32(vBytes, vAt + 16);
                    vBlock = BitConverter.ToInt16(vBytes, vAt + 20);
                }
                else if (vId == "data" && vFmtAt > 0 && vByteRate > 0)
                {
                    var vAvailable = Math.Min(vSize, vBytes.Length - vAt - 8);
                    var vKeep = (int)Math.Min(vAvailable, (long)(aSeconds * vByteRate));
                    vKeep -= vKeep % Math.Max(1, vBlock);
                    if (vKeep >= vAvailable)
                    {
                        return aPath;
                    }

                    Directory.CreateDirectory(aFolder);
                    var vOut = Path.Combine(aFolder, $"{Path.GetFileNameWithoutExtension(aPath)}-{aSeconds:0.0}s-{Guid.NewGuid():N}.wav");
                    using var vStream = File.Create(vOut);
                    using var vWriter = new BinaryWriter(vStream);
                    vWriter.Write(Encoding.ASCII.GetBytes("RIFF"));
                    vWriter.Write(4 + 8 + vFmtSize + 8 + vKeep);
                    vWriter.Write(Encoding.ASCII.GetBytes("WAVE"));
                    vWriter.Write(vBytes, vFmtAt, 8 + vFmtSize);
                    vWriter.Write(Encoding.ASCII.GetBytes("data"));
                    vWriter.Write(vKeep);
                    vWriter.Write(vBytes, vAt + 8, vKeep);
                    return vOut;
                }

                vAt += 8 + vSize + (vSize & 1);
            }
        }
        catch (IOException)
        {
        }

        return aPath;
    }

    private static int Words(string aText) => aText.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    [GeneratedRegex(@"(?<=[.!?।…])\s+")]
    private static partial Regex Sentences();
}
