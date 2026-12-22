using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// How fast a drag of a large selection is drawn when most of its figures lie off screen: 15 000 white 20-vertex
    /// polylines (285 000 segments) placed well outside the view and 10 white lines inside it, MOVE dragging all 15 010
    /// across the canvas on an offscreen STA thread. Without view culling WPF strokes all 285 000 off-screen segments every
    /// mouse move; with per-figure box culling only the visible chunk is drawn, keeping a dragged frame near the idle frame
    /// time.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class DragGhostViewCullingSpeedTests
    {
        private const int Width = 800;
        private const int Height = 600;
        private readonly ITestOutputHelper _output;

        /// <summary>Makes the test class with the output the runner gives it.</summary>
        /// <param name="output">Where a test writes the times it measured.</param>
        public DragGhostViewCullingSpeedTests(ITestOutputHelper output) => _output = output;

        private static DxfDatabase MostlyOffScreen(out List<string> handles)
        {
            var db = new DxfDatabase("AC1027");
            handles = new List<string>(15010);

            for (int i = 0; i < 10; i++)
            {
                var line = new DxfLine(
                    new GeoPoint3(20.0, 20.0 + 25.0 * i, 0),
                    new GeoPoint3(350.0, 20.0 + 25.0 * i, 0)
                );
                db.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            for (int i = 0; i < 15000; i++)
            {
                double x = 50000.0 + (i % 150) * 60.0;
                double y = (i / 150) * 60.0;
                var poly = new DxfPolyline();

                for (int v = 0; v < 20; v++)
                {
                    poly.AddVertexAt(v, new GeoPoint2(x + v * 2.5, y + (v % 2) * 20.0), 0.0, 0.0, 0.0);
                }

                db.ModelSpace.AppendEntity(poly);
                handles.Add(poly.Handle);
            }

            return db;
        }

        private static void Frame(CadCanvas canvas, RenderTargetBitmap bitmap)
        {
            canvas.InvalidateVisual();
            canvas.UpdateLayout();
            bitmap.Render(canvas);
        }

        /// <summary>
        /// Times MOVE dragging 15 010 objects where 15 000 dense polylines stay off screen and 10 lines stay in view: each
        /// mouse move stays under 40 ms in WPF's software renderer.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void AMoveOfFifteenThousandOffScreenPolylines_AndTenVisibleLines_DragsInOneFrameUnderFortyMilliseconds()
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        DxfDatabase database = MostlyOffScreen(out List<string> handles);
                        var model = new MainViewModel();
                        Assert.True(model.Open(folder.Write("offscreen.dxf", database)));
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
                        model.SetCanvasSize(Width, Height);
                        canvas.View.ZoomTo(new DisplayBox(0, 0, 400, 300));
                        model.NotifyViewChangedByUser();
                        canvas.RenderNow();

                        var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
                        Frame(canvas, bitmap);
                        var watch = Stopwatch.StartNew();
                        Frame(canvas, bitmap);
                        double idle = watch.Elapsed.TotalMilliseconds;

                        model.Document.Selection.Set(handles.ToArray());
                        model.Execute("MOVE");
                        model.Execute("0,0");

                        canvas.MoveCursorTo(15, 10);
                        watch.Restart();
                        Frame(canvas, bitmap);
                        double first = watch.Elapsed.TotalMilliseconds;
                        int drawnFigs = canvas.LastGhostFiguresDrawn;
                        int drawnPaths = canvas.LastGhostPathsDrawn;

                        double median = double.MaxValue;
                        var frames = new List<double>();

                        for (int round = 0; round < 3; round++)
                        {
                            frames.Clear();

                            for (int k = 0; k < 10; k++)
                            {
                                canvas.MoveCursorTo(15.0 + 2.0 * k, 10.0 + k + round);
                                watch.Restart();
                                Frame(canvas, bitmap);
                                frames.Add(watch.Elapsed.TotalMilliseconds);
                            }

                            frames.Sort();
                            median = Math.Min(median, frames[frames.Count / 2]);
                        }

                        _output.WriteLine(
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "idle {0:F1} ms, first {1:F1} ms (figs={2}, paths={3}), median {4:F1} ms, worst {5:F1} ms",
                                idle,
                                first,
                                drawnFigs,
                                drawnPaths,
                                median,
                                frames[frames.Count - 1]
                            )
                        );
                        canvas.Dispose();
                        Assert.True(
                            median < 40.0,
                            "A dragged frame with 15 000 off-screen polylines took "
                                + median.ToString("F1", CultureInfo.InvariantCulture)
                                + " ms."
                        );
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
        }

        /// <summary>
        /// Times grouping 50 000 TrueType letter rings stacked in a single vertical column (sharing the same X span, as a tall
        /// schedule or table does): with spatial overlap lookup through <see cref="CadRTree"/> and union-find, grouping stays
        /// near-linear (under 500 ms) rather than quadratic (~3 000 ms under an X-axis sweep).
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void AColumnOfFiftyThousandLetterRings_IsGroupedInUnderFiveHundredMilliseconds()
        {
            const int count = 50000;
            var paths = new double[count][];
            var colours = new int[count];
            var rings = new bool[count];

            // 25 000 outer-and-hole letter pairs stacked vertically along x = [0, 100]: every ring shares the same X span,
            // each pair overlaps (outer encloses hole), and distinct rows are separated in Y.
            for (int row = 0; row < count / 2; row++)
            {
                double y0 = row * 20.0;
                int outer = 2 * row;
                int hole = outer + 1;
                paths[outer] = new[] { 0.0, y0, 100.0, y0, 100.0, y0 + 12.0, 0.0, y0 + 12.0, 0.0, y0 };
                paths[hole] = new[]
                {
                    20.0,
                    y0 + 2.0,
                    80.0,
                    y0 + 2.0,
                    80.0,
                    y0 + 10.0,
                    20.0,
                    y0 + 10.0,
                    20.0,
                    y0 + 2.0,
                };
                colours[outer] = 0xFFFFFF;
                colours[hole] = 0xFFFFFF;
                rings[outer] = true;
                rings[hole] = true;
            }

            var view = new CadView(Width, Height);
            double best = double.MaxValue;
            int groups = 0;

            for (int round = 0; round < 3; round++)
            {
                var watch = Stopwatch.StartNew();
                groups = CadCanvas.BuildGhostGroupCount(view, paths, colours, rings);
                best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
            }

            _output.WriteLine(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "50 000 column rings -> {0} groups in {1:F1} ms (best of 3)",
                    groups,
                    best
                )
            );
            Assert.True(groups > 1, "Expected multiple spatial groups, got " + groups);
            Assert.True(
                best < 500.0,
                "Grouping 50 000 column rings took " + best.ToString("F1", CultureInfo.InvariantCulture) + " ms."
            );
        }
    }
}
