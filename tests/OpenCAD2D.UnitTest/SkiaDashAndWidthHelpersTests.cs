using System;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The dash lengths and the line widths the canvas's renderer draws with come from two helpers (<c>DashIntervals</c> and
    /// <c>LineweightPixels</c>) that the renderer and the ghosts a command drags share; these give what the code they replaced
    /// gave, bit for bit, over a grid of patterns, zooms and line weights.
    /// </summary>
    public class SkiaDashAndWidthHelpersTests
    {
        // The code the renderer had before the helpers, kept here as the reference.
        private static float[] OldIntervals(double[] dashes, double zoom, out double total)
        {
            total = 0.0;

            if (double.IsNaN(zoom) || double.IsInfinity(zoom) || !(zoom > 0.0))
            {
                return null;
            }

            var intervals = new float[dashes.Length % 2 == 0 ? dashes.Length : dashes.Length * 2];

            for (int i = 0; i < intervals.Length; i++)
            {
                double length = dashes[i % dashes.Length] * zoom;

                if (double.IsNaN(length) || double.IsInfinity(length))
                {
                    return null;
                }

                float interval = (float)Math.Max(length, i % 2 == 0 ? 0.5 : 1.0);

                if (float.IsNaN(interval) || float.IsInfinity(interval))
                {
                    return null;
                }

                intervals[i] = interval;
                total += interval;
            }

            return double.IsNaN(total) || double.IsInfinity(total) || total < 3.0 ? null : intervals;
        }

        /// <summary>Over patterns of 1, 2, 3 and 4 lengths (a dot, a gap, an odd one) and zooms from 0.001 to 1 000, the intervals and their sum equal the old code's, and a pattern the old code drew solid is solid.</summary>
        [Fact]
        public void DashIntervals_GiveWhatTheRenderersOwnCodeGave()
        {
            var patterns = new[]
            {
                new[] { 12.7, -6.35 },
                new[] { 0.0, -6.35 },
                new[] { 5.0, -2.0, 1.0 },
                new[] { 0.4, -0.2 },
                new[] { 10.0 },
                new[] { 12.7, -6.35, 0.0, -6.35 },
                new[] { double.NaN, 1.0 },
            };

            foreach (double[] pattern in patterns)
            {
                for (double zoom = 0.001; zoom < 2000.0; zoom *= 1.7)
                {
                    float[] expected = OldIntervals(pattern, zoom, out double expectedTotal);
                    float[] actual = SkiaCanvasRenderer.DashIntervals(pattern, zoom, out double actualTotal);

                    if (expected == null)
                    {
                        Assert.Null(actual);
                        continue;
                    }

                    Assert.Equal(expected, actual);
                    Assert.Equal(expectedTotal, actualTotal);
                }
            }

            Assert.Null(SkiaCanvasRenderer.DashIntervals(new[] { 1.0, 1.0 }, 0.0, out _));
            Assert.Null(SkiaCanvasRenderer.DashIntervals(new[] { 1.0, 1.0 }, double.NaN, out _));
        }

        /// <summary>Over line weights from 0 to 2.11 mm and scales from 0.1 to 5, the width equals the formula the renderer wrote out at each place: a pixel at the least, 96 pixels to the inch.</summary>
        [Fact]
        public void LineweightPixels_GiveTheFormulaTheRendererWroteOut()
        {
            foreach (double lineWeight in new[] { 0.0, 0.05, 0.13, 0.25, 0.5, 0.7, 1.0, 2.0, 2.11 })
            {
                for (double scale = 0.1; scale < 5.0; scale += 0.37)
                {
                    Assert.Equal(
                        Math.Max(1.0, lineWeight * 96.0 / 25.4 * scale),
                        SkiaCanvasRenderer.LineweightPixels(lineWeight, scale)
                    );
                    var options = new CanvasOptions { ShowLineWeights = true, LineweightScale = scale };
                    Assert.Equal(
                        Math.Max((float)Math.Max(1.0, lineWeight * 96.0 / 25.4 * scale), options.MinimumLineWidth),
                        SkiaCanvasRenderer.LineWidth(options, lineWeight)
                    );
                    options.ShowLineWeights = false;
                    Assert.Equal(
                        Math.Max(1f, options.MinimumLineWidth),
                        SkiaCanvasRenderer.LineWidth(options, lineWeight)
                    );
                }
            }
        }
    }
}
