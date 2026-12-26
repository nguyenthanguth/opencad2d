using System;
using System.Collections.Generic;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Draws a plot stamp (<see cref="CadPlotStamp"/>) on a PDF page or a PNG or JPG plot: its lines in the stamp's font,
    /// black, at the corner of the sheet the stamp names, turned for a vertical or upside-down stamp, and half round more,
    /// in the opposite corner, on a plot upside down. The text of a PDF is its own, which a reader finds.
    /// </summary>
    internal static class CadPlotStampPainter
    {
        /// <summary>The distance from one baseline to the next, in heights of the letters, as a text of the canvas is spaced.</summary>
        private const double LineStep = 1.25;

        /// <summary>
        /// Draws the lines of a stamp on a page.
        /// </summary>
        /// <param name="canvas">The page's canvas.</param>
        /// <param name="stamp">The stamp.</param>
        /// <param name="lines">The lines of the stamp, from <see cref="CadPlotStamp.Lines"/>.</param>
        /// <param name="page">The plot laid on its sheet.</param>
        /// <param name="sheetToCanvas">From the sheet's units, Y upward, to the canvas.</param>
        /// <param name="plotUpsideDown">Whether the plot is upside down, the stamp then turned with it.</param>
        /// <param name="sheetUnitsPerMillimetre">The sheet's units to a millimetre: 1 for a sheet in millimetres, 96 / 25.4 for one in pixels.</param>
        public static void Draw(
            SKCanvas canvas,
            CadPlotStamp stamp,
            IReadOnlyList<string> lines,
            CadPlotPage page,
            Affine2 sheetToCanvas,
            bool plotUpsideDown = false,
            double sheetUnitsPerMillimetre = 1.0
        )
        {
            if (lines == null || lines.Count == 0 || stamp == null)
            {
                return;
            }

            // Everything in the canvas's units, a millimetre of the sheet being this many of them.
            double perMillimetre = sheetToCanvas.Scale * sheetUnitsPerMillimetre;
            double height = stamp.ToMillimetres(stamp.TextHeight) * perMillimetre;

            if (
                !CadRender.IsFinite(perMillimetre)
                || !(perMillimetre > 0.0)
                || !CadRender.IsFinite(height)
                || !(height > 0.0)
            )
            {
                return;
            }

            double step = height * LineStep;
            SKTypeface primary = SkiaCanvasRenderer.DrawnFace(stamp.FontName, "Arial", false, false);
            float fontSize = (float)(height * SkiaCanvasRenderer.EmPerHeightOf(primary, stamp.FontName));

            if (float.IsNaN(fontSize) || float.IsInfinity(fontSize) || !(fontSize > 0f))
            {
                return;
            }

            using (var paint = new SKPaint { IsAntialias = true, Color = SKColors.Black })
            {
                var lineRuns = new List<List<KeyValuePair<string, SKTypeface>>>(lines.Count);
                double width = 0.0;

                foreach (string line in lines)
                {
                    List<KeyValuePair<string, SKTypeface>> runs = CadGlyphFallback.Runs(primary, line);
                    lineRuns.Add(runs);
                    double lineWidth = 0.0;

                    foreach (KeyValuePair<string, SKTypeface> run in runs)
                    {
                        using (var font = new SKFont(run.Value, fontSize))
                        {
                            lineWidth += font.MeasureText(run.Key);
                        }
                    }

                    width = Math.Max(width, lineWidth);
                }

                double block = height + (lines.Count - 1) * step;
                DisplayBox box = stamp.Footprint(
                    page,
                    width / perMillimetre,
                    block / perMillimetre,
                    plotUpsideDown,
                    sheetUnitsPerMillimetre
                );
                double centreX = sheetToCanvas.X((box.MinX + box.MaxX) / 2.0, (box.MinY + box.MaxY) / 2.0);
                double centreY = sheetToCanvas.Y((box.MinX + box.MaxX) / 2.0, (box.MinY + box.MaxY) / 2.0);

                canvas.Save();

                try
                {
                    canvas.Translate((float)centreX, (float)centreY);

                    // A vertical stamp reads up the sheet, a quarter turned against the clock; upside down turns it half round more,
                    // and a plot upside down half round again.
                    canvas.RotateDegrees(
                        (float)(
                            (stamp.Vertical ? -90.0 : 0.0)
                            + (stamp.UpsideDown ? 180.0 : 0.0)
                            + (plotUpsideDown ? 180.0 : 0.0)
                        )
                    );

                    for (int i = 0; i < lineRuns.Count; i++)
                    {
                        float x = (float)(-width / 2.0);
                        float y = (float)(-block / 2.0 + height + i * step);

                        foreach (KeyValuePair<string, SKTypeface> run in lineRuns[i])
                        {
                            using (var font = new SKFont(run.Value, fontSize))
                            {
                                font.Embolden = SkiaCanvasRenderer.IsThickened(run.Value);
                                font.SkewX = SkiaCanvasRenderer.SlantOf(run.Value);
                                canvas.DrawText(run.Key, x, y, SKTextAlign.Left, font, paint);
                                x += font.MeasureText(run.Key);
                            }
                        }
                    }
                }
                finally
                {
                    canvas.Restore();
                }
            }
        }
    }
}
