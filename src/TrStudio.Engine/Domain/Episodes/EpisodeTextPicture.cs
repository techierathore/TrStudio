using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace TrStudio.Engine.Domain.Episodes;

/// <summary>
/// Draws words into a transparent picture the size of the finished frame, so a computer whose ffmpeg has no text filter
/// (<c>drawtext</c>, as the Homebrew build) can still put the hook, the closing line, captions and on-screen text on the video
/// with the overlay filter (BRD-291). The words are shaped by SixLabors.Fonts, so Hindi (Devanagari) letters join correctly.
/// </summary>
public static class EpisodeTextPicture
{
    /// <summary>Fonts tried in order; the first that exists on this computer and has Devanagari draws every word.</summary>
    private static readonly string[] cFontFiles =
    {
        "/System/Library/Fonts/Kohinoor.ttc",
        "/System/Library/Fonts/Supplemental/Devanagari Sangam MN.ttc",
        "/System/Library/Fonts/Supplemental/DevanagariMT.ttc",
        "/usr/share/fonts/truetype/noto/NotoSansDevanagari-Bold.ttf",
        "/usr/share/fonts/truetype/noto/NotoSansDevanagari-Regular.ttf",
        "C:\\Windows\\Fonts\\Nirmala.ttf"
    };

    private static readonly object cLock = new();
    private static FontFamily? cFamily;
    private static bool cLoaded;

    /// <summary>Whether a font with Devanagari was found, so words can be drawn on this computer.</summary>
    public static bool IsAvailable => Family() is not null;

    /// <summary>Writes the picture.</summary>
    /// <param name="aPath">The PNG to write.</param>
    /// <param name="aText">The words.</param>
    /// <param name="aWidth">The frame's width.</param>
    /// <param name="aHeight">The frame's height.</param>
    /// <param name="aKind">title (middle, larger), caption (low) or onscreen (high).</param>
    /// <returns>True when the file was written.</returns>
    public static async Task<bool> WriteAsync(string aPath, string aText, int aWidth, int aHeight, string aKind)
    {
        var vFamily = Family();
        if (vFamily is null || string.IsNullOrWhiteSpace(aText))
        {
            return false;
        }

        var vTitle = aKind == EpisodePlanner.TitleKind;
        var vSize = vTitle ? Math.Min(aWidth, aHeight) / 14f : aHeight / 20f;
        var vFont = vFamily.Value.CreateFont(vSize, vFamily.Value.GetAvailableStyles().Contains(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular);
        var vWrap = aWidth * 0.84f;
        var vOptions = new RichTextOptions(vFont)
        {
            WrappingLength = vWrap,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            LineSpacing = 1.15f
        };
        var vBounds = TextMeasurer.MeasureBounds(aText, vOptions);
        var vHeightOfText = vBounds.Height;
        var vTop = aKind switch
        {
            "caption" => aHeight - vHeightOfText - (aHeight / 12f) - (vSize * 0.4f),
            "onscreen" => aHeight / 12f,
            _ => (aHeight - vHeightOfText) / 2f
        };
        vOptions.Origin = new PointF(aWidth / 2f, vTop);
        var vPad = vSize * 0.35f;
        var vBox = new RectangularPolygon(
            (aWidth / 2f) + vBounds.X - vPad,
            vTop + vBounds.Y - (vPad * 0.6f),
            vBounds.Width + (vPad * 2f),
            vHeightOfText + (vPad * 1.2f));

        using var vImage = new Image<Rgba32>(aWidth, aHeight, Color.Transparent);
        vImage.Mutate(aContext =>
        {
            aContext.Fill(Color.Black.WithAlpha(0.55f), vBox);
            aContext.DrawText(vOptions, aText, Color.White);
        });
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(aPath)!);
        await vImage.SaveAsPngAsync(aPath).ConfigureAwait(false);
        return File.Exists(aPath);
    }

    internal static FontFamily? Family()
    {
        lock (cLock)
        {
            if (cLoaded)
            {
                return cFamily;
            }

            cLoaded = true;
            var vCollection = new FontCollection();
            foreach (var vFile in cFontFiles.Where(File.Exists))
            {
                try
                {
                    if (vFile.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase))
                    {
                        foreach (var vCandidate in vCollection.AddCollection(vFile).Where(aFamily => aFamily.Name.Contains("Devanagari", StringComparison.OrdinalIgnoreCase)))
                        {
                            cFamily = vCandidate;
                            if (vCandidate.GetAvailableStyles().Contains(FontStyle.Bold))
                            {
                                break;
                            }
                        }
                    }
                    else
                    {
                        cFamily = vCollection.Add(vFile);
                    }
                }
                catch (Exception vException) when (vException is FontException or InvalidFontFileException or IOException)
                {
                    cFamily = null;
                }

                if (cFamily is not null)
                {
                    break;
                }
            }

            return cFamily;
        }
    }
}
