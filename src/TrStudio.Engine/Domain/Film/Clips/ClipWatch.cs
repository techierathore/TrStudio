using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace TrStudio.Engine.Domain.Film.Clips;

/// <summary>
/// Looks over a silent clip before anyone sees it. LTXV now and then loses the picture between its two pinned ones: the whole frame slides
/// away and comes back, or it jumps in one frame. In a good movement every frame stays near one of the two pictures. Measured on
/// 23 Dec 2026 on 15 clips: the broken ones scored 1.2 to 2.3, the good ones 0.95 and less.
/// </summary>
internal static class ClipWatch
{
    /// <summary>The size of the small grey copies the clip is judged on.</summary>
    internal const int Width = 72, Height = 128;

    /// <summary>A score above this is a broken movement.</summary>
    internal const double Limit = 1.0;

    private const double Jump = 15, Stray = 20;

    /// <summary>The worst of the clip's movements; 0 is perfect.</summary>
    /// <param name="aFrames">The small copies in order, as PNG bytes.</param>
    /// <param name="aParts">The frames each movement goes on for; the last frame of one is the first of the next.</param>
    internal static double Score(IReadOnlyList<byte[]> aFrames, IReadOnlyList<int> aParts)
    {
        var vGrey = aFrames.Select(aPng =>
        {
            using var vImage = SixLabors.ImageSharp.Image.Load<L8>(aPng);
            var vPixels = new byte[vImage.Width * vImage.Height];
            vImage.CopyPixelDataTo(vPixels);
            return vPixels;
        }).ToList();
        double vWorst = 0;
        var vStart = 0;
        foreach (var vLength in aParts)
        {
            var vEnd = Math.Min(vStart + vLength, vGrey.Count - 1);
            var vSpan = Apart(vGrey[vStart], vGrey[vEnd]);
            for (var vAt = vStart + 1; vAt <= vEnd; vAt++)
            {
                var vFar = Math.Min(Apart(vGrey[vAt], vGrey[vStart]), Apart(vGrey[vAt], vGrey[vEnd]));
                vWorst = Math.Max(vWorst, Math.Max(Apart(vGrey[vAt], vGrey[vAt - 1]) / Jump, (vFar - vSpan) / Stray));
            }

            vStart = vEnd;
        }

        return vWorst;
    }

    private static double Apart(byte[] aOne, byte[] aOther)
    {
        long vSum = 0;
        for (var vAt = 0; vAt < aOne.Length; vAt++)
        {
            vSum += Math.Abs(aOne[vAt] - aOther[vAt]);
        }

        return vSum / (double)aOne.Length;
    }
}
