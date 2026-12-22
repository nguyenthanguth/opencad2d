using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// How fast a drag of many lines with a linetype or a line weight is drawn, offscreen on an STA thread: lines 300 long laid
    /// at random over a view 760 by 570 wide (a pixel to the unit, a DASHED pattern of 19.05 about 20 pixels), all in view, MOVE
    /// taking every one and the cursor moving the ghost. A frame is the canvas drawn through WPF's software renderer as a test has
    /// no card, the drawing itself included, so each case is measured next to the same lines drawn solid with no weight. A frame draws at most <c>CadCanvas.DashesPerFrame</c> dashes, the rest of the lines solid.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class DragGhostDashedSpeedTests
    {
        private const int Width = 800;
        private const int Height = 600;
        private readonly ITestOutputHelper _output;

        /// <summary>Makes the test class with the output the runner gives it.</summary>
        /// <param name="output">Where a test writes the times it measured.</param>
        public DragGhostDashedSpeedTests(ITestOutputHelper output) => _output = output;

        private static DxfDatabase Lines(int count, string linetype, DxfLineWeight weight)
        {
            var db = new DxfDatabase("AC1027");
            var dashed = new DxfLinetypeTableRecord
            {
                Name = "DASHED",
                AsciiDescription = "Dashed",
                NumDashes = 2,
            };
            dashed.SetDashLengthAt(0, 12.7);
            dashed.SetDashLengthAt(1, -6.35);
            dashed.PatternLength = 19.05;
            db.LinetypeTable.Add(dashed);
            var random = new Random(11);

            for (int i = 0; i < count; i++)
            {
                double x = random.NextDouble() * 460.0;
                double y = random.NextDouble() * 570.0;
                double angle = random.NextDouble() * 0.5;
                var line = new DxfLine(
                    new GeoPoint3(x, y, 0),
                    new GeoPoint3(x + 300.0 * Math.Cos(angle), y + 300.0 * Math.Sin(angle) * 0.5, 0)
                )
                {
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)(1 + i % 6)),
                };

                if (linetype != null)
                {
                    line.Linetype = linetype;
                }

                if (weight != DxfLineWeight.ByLayer)
                {
                    line.LineWeight = weight;
                }

                db.ModelSpace.AppendEntity(line);
            }

            return db;
        }

        /// <summary>The median of the frames of the cursor moving a MOVE ghost of every line, the best of three rounds, and the first frame.</summary>
        private static void Measure(
            DxfDatabase database,
            bool weights,
            bool scaling,
            out double median,
            out double first,
            out int figures
        )
        {
            double m = 0.0;
            double f = 0.0;
            int figs = 0;
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        var model = new MainViewModel();
                        model.Open(folder.Write("dashed.dxf", database));
                        var canvas = new CadCanvas
                        {
                            Document = model.Document,
                            Space = model.Space,
                            View = model.View,
                            Session = model.Session,
                            Snap = model.Snap,
                        };
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(Width, Height));
                        canvas.Arrange(new Rect(0, 0, Width, Height));
                        canvas.View.ZoomTo(new DisplayBox(0, 0, 760, 570));
                        canvas.Options.ShowLineWeights = weights;
                        canvas.RenderNow();
                        var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
                        var watch = new Stopwatch();

                        model.Snap.Modes = CadSnapModes.None;
                        model.Document.Selection.Set(
                            model.Document.Database.ModelSpace.Cast<DxfEntity>().Select(e => e.Handle).ToArray()
                        );
                        model.Execute(scaling ? "SCALE" : "MOVE");
                        model.Execute(scaling ? "380,285" : "0,0");
                        canvas.MoveCursorTo(scaling ? 410 : 100, scaling ? 285 : 100);
                        watch.Restart();
                        Frame(canvas, bitmap);
                        f = watch.Elapsed.TotalMilliseconds;
                        double best = double.MaxValue;
                        var frames = new List<double>();

                        for (int round = 0; round < 3; round++)
                        {
                            frames.Clear();

                            for (int k = 0; k < 9; k++)
                            {
                                if (scaling)
                                {
                                    // A factor of about 30, from the middle of the view.
                                    canvas.MoveCursorTo(410.0 + 0.5 * k, 285.0 + 0.1 * round);
                                }
                                else
                                {
                                    canvas.MoveCursorTo(100.0 + 7.0 * k, 100.0 + 3.0 * k + round);
                                }

                                watch.Restart();
                                Frame(canvas, bitmap);
                                frames.Add(watch.Elapsed.TotalMilliseconds);
                            }

                            frames.Sort();
                            best = Math.Min(best, frames[frames.Count / 2]);
                        }

                        m = best;
                        figs = canvas.LastGhostFiguresDrawn;
                        canvas.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failure);
            median = m;
            first = f;
            figures = figs;
        }

        private static void Frame(CadCanvas canvas, RenderTargetBitmap bitmap)
        {
            canvas.InvalidateVisual();
            canvas.UpdateLayout();
            bitmap.Render(canvas);
        }

        /// <summary>Lines 300 long, DASHED, drawn solid, or 0.70 mm wide, dragged by MOVE: the frame of each, the first and the median of 9.</summary>
        /// <param name="count">How many lines.</param>
        [Theory]
        [Trait("Category", "Timing")]
        [InlineData(10000)]
        [InlineData(100000)]
        public void AMoveOfManyDashedLines_DragsInAFrameThatStaysUsable(int count)
        {
            Measure(
                Lines(count, null, DxfLineWeight.ByLayer),
                false,
                false,
                out double solid,
                out double solidFirst,
                out int solidFigures
            );
            Measure(
                Lines(count, "DASHED", DxfLineWeight.ByLayer),
                false,
                false,
                out double dashed,
                out double dashedFirst,
                out int dashedFigures
            );
            Measure(
                Lines(count, null, DxfLineWeight.LineWeight070),
                true,
                false,
                out double wide,
                out double wideFirst,
                out int wideFigures
            );

            _output.WriteLine(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} lines: solid median {1:F1} ms (first {2:F1}, {3} figures), DASHED median {4:F1} ms (first {5:F1}, {6} figures), 0.70 mm median {7:F1} ms (first {8:F1}, {9} figures)",
                    count,
                    solid,
                    solidFirst,
                    solidFigures,
                    dashed,
                    dashedFirst,
                    dashedFigures,
                    wide,
                    wideFirst,
                    wideFigures
                )
            );
            // The dashes a frame draws are capped (CadCanvas.DashesPerFrame), so dashed lines cost a frame about what solid ones do.
            Assert.True(
                dashed < solid * 1.5 + 60.0,
                "A frame of DASHED lines took "
                    + dashed.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms, solid ones "
                    + solid.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms."
            );
            Assert.True(
                wide < solid * 1.5 + 60.0,
                "A frame of lines 0.70 mm wide took "
                    + wide.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms, solid ones "
                    + solid.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms."
            );
        }

        /// <summary>
        /// Lines 300 long, DASHED, drawn solid, or 0.70 mm wide, dragged by SCALE from the middle of the view by a factor of about
        /// 30: each dash is a fixed length on the screen, so the lines scaled by 30 have 30 times the dashes the box of a line
        /// says, which the frame's count charges (an estimate that left the factor out would let 1 000 000 dashes through).
        /// </summary>
        /// <param name="count">How many lines.</param>
        [Theory]
        [Trait("Category", "Timing")]
        [InlineData(2000)]
        [InlineData(10000)]
        public void AScaleOfManyDashedLines_DragsInAFrameThatStaysUsable(int count)
        {
            Measure(
                Lines(count, null, DxfLineWeight.ByLayer),
                false,
                true,
                out double solid,
                out double solidFirst,
                out int solidFigures
            );
            Measure(
                Lines(count, "DASHED", DxfLineWeight.ByLayer),
                false,
                true,
                out double dashed,
                out double dashedFirst,
                out int dashedFigures
            );

            _output.WriteLine(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} lines scaled by 30: solid median {1:F1} ms (first {2:F1}, {3} figures), DASHED median {4:F1} ms (first {5:F1}, {6} figures)",
                    count,
                    solid,
                    solidFirst,
                    solidFigures,
                    dashed,
                    dashedFirst,
                    dashedFigures
                )
            );
            Assert.True(
                dashed < solid * 1.5 + 60.0,
                "A frame of DASHED lines scaled by 30 took "
                    + dashed.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms, solid ones "
                    + solid.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms."
            );
        }
    }
}
