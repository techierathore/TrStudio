using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using TrStudio.Engine.Domain.Episodes;

namespace TrStudio.Engine.Domain.Cartoons;

/// <summary>Draws the closing picture of a cartoon (BRD-342): the story's last line in a white box with an orange frame on warm yellow.</summary>
public static class CartoonClosingPicture
{
    /// <summary>How long the closing picture stays, in seconds.</summary>
    public const double Seconds = 3.6;

    /// <summary>The seconds of the closing picture at the end of a film: only a cartoon has one, realistic people end on the last scene.</summary>
    /// <param name="aCartoon">The look.</param>
    /// <returns>The seconds, 0 without one.</returns>
    public static double SecondsOf(bool aCartoon) => aCartoon ? Seconds : 0;

    /// <summary>Writes the picture.</summary>
    /// <param name="aPath">The PNG to write.</param>
    /// <param name="aWords">The words.</param>
    /// <param name="aWidth">The frame's width.</param>
    /// <param name="aHeight">The frame's height.</param>
    /// <returns>A task.</returns>
    public static async Task WriteAsync(string aPath, string aWords, int aWidth, int aHeight)
    {
        using var vImage = new Image<Rgba32>(aWidth, aHeight, Color.ParseHex("FDE9B3"));
        if (EpisodeTextPicture.Family() is { } vFamily && !string.IsNullOrWhiteSpace(aWords))
        {
            var vStyle = vFamily.GetAvailableStyles().Contains(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
            var vSize = aWidth / 13f;
            RichTextOptions vOptions;
            FontRectangle vBounds;
            do
            {
                // A long line is drawn smaller until it fits the box.
                vOptions = new RichTextOptions(vFamily.CreateFont(vSize, vStyle))
                {
                    WrappingLength = aWidth * 0.70f,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextAlignment = TextAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    LineSpacing = 1.3f,
                    Origin = new PointF(aWidth / 2f, aHeight / 2f)
                };
                vBounds = TextMeasurer.MeasureBounds(aWords, vOptions);
                vSize *= 0.9f;
            }
            while (vBounds.Height > aHeight * 0.6f && vSize > 14);

            var vPad = aWidth * 0.07f;
            var vBox = new RectangleF((aWidth * 0.08f), vBounds.Top - vPad, aWidth * 0.84f, vBounds.Height + (vPad * 2));
            vImage.Mutate(aContext =>
            {
                FillRounded(aContext, vBox, aWidth * 0.05f, Color.ParseHex("F0943A"));
                var vEdge = aWidth * 0.008f;
                FillRounded(aContext, new RectangleF(vBox.X + vEdge, vBox.Y + vEdge, vBox.Width - (2 * vEdge), vBox.Height - (2 * vEdge)), (aWidth * 0.05f) - vEdge, Color.White);
                aContext.DrawText(vOptions, aWords, Color.ParseHex("3A3A3A"));
            });
        }

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(aPath)!);
        await vImage.SaveAsPngAsync(aPath).ConfigureAwait(false);
    }

    private static void FillRounded(IImageProcessingContext aContext, RectangleF aBox, float aRadius, Color aColor)
    {
        aContext.Fill(aColor, new RectangleF(aBox.X + aRadius, aBox.Y, aBox.Width - (2 * aRadius), aBox.Height));
        aContext.Fill(aColor, new RectangleF(aBox.X, aBox.Y + aRadius, aBox.Width, aBox.Height - (2 * aRadius)));
        foreach (var vCorner in new[] { (aBox.Left + aRadius, aBox.Top + aRadius), (aBox.Right - aRadius, aBox.Top + aRadius), (aBox.Left + aRadius, aBox.Bottom - aRadius), (aBox.Right - aRadius, aBox.Bottom - aRadius) })
        {
            aContext.Fill(aColor, new SixLabors.ImageSharp.Drawing.EllipsePolygon(vCorner.Item1, vCorner.Item2, aRadius));
        }
    }
}
