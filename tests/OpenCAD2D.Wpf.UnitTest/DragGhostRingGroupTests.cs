using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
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
    /// Spatial grouping of filled TrueType letter rings in a drag ghost: closing ring groups at each
    /// <see cref="CadRTree.PackOrder"/> tile boundary keeps every group's box compact instead of spanning the top of one
    /// vertical strip and the bottom of the next, while keeping every outline drawn once and every overlapping ring cluster
    /// intact.
    /// </summary>
    public class DragGhostRingGroupTests
    {
        private const int Width = 600;
        private const int Height = 450;

        internal static CadCanvas CreateCanvas(
            MainViewModel model,
            DisplayBox viewBox,
            int width = Width,
            int height = Height
        )
        {
            var canvas = new CadCanvas
            {
                Document = model.Document,
                Space = model.Space,
                View = model.View,
                Session = model.Session,
                Snap = model.Snap,
            };
            canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
            canvas.Measure(new Size(width, height));
            canvas.Arrange(new Rect(0, 0, width, height));
            model.SetCanvasSize(width, height);
            canvas.View.ZoomTo(viewBox);
            model.NotifyViewChangedByUser();
            canvas.RenderNow();
            return canvas;
        }

        private static byte[] RenderPixels(CadCanvas canvas)
        {
            var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            canvas.InvalidateVisual();
            canvas.UpdateLayout();
            bitmap.Render(canvas);
            var pixels = new byte[Width * Height * 4];
            bitmap.CopyPixels(pixels, Width * 4, 0);
            return pixels;
        }

        private static void AddLetterRings(List<double[]> paths, double x, double y, int ringCount)
        {
            // Outer contour [x..x+10, y..y+10].
            paths.Add(new[] { x, y, x + 10.0, y, x + 10.0, y + 10.0, x, y + 10.0, x, y });

            if (ringCount >= 2)
            {
                // First inner hole (like 'O' or 'A').
                paths.Add(
                    new[] { x + 2.0, y + 1.5, x + 8.0, y + 1.5, x + 8.0, y + 4.5, x + 2.0, y + 4.5, x + 2.0, y + 1.5 }
                );
            }

            if (ringCount >= 3)
            {
                // Second inner hole (like 'B' or '8').
                paths.Add(
                    new[] { x + 2.0, y + 5.5, x + 8.0, y + 5.5, x + 8.0, y + 8.5, x + 2.0, y + 8.5, x + 2.0, y + 5.5 }
                );
            }
        }

        private static void AssertEveryOutlinePresentOnce(int[] packedOrder, int expectedCount)
        {
            Assert.Equal(expectedCount, packedOrder.Length);
            var sorted = (int[])packedOrder.Clone();
            Array.Sort(sorted);

            for (int i = 0; i < expectedCount; i++)
            {
                Assert.Equal(i, sorted[i]);
            }
        }

        internal static double MaxBoxHeight(DisplayBox[] boxes)
        {
            double maxHeight = 0.0;

            for (int i = 0; i < boxes.Length; i++)
            {
                double h = boxes[i].MaxY - boxes[i].MinY;

                if (h > maxHeight)
                {
                    maxHeight = h;
                }
            }

            return maxHeight;
        }

        internal static DxfDatabase TallTrueTypeTextSheet(bool onlyNearStripView, out List<string> handles)
        {
            var db = new DxfDatabase("AC1027");
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "ARIAL", FileName = "arial.ttf" });
            handles = new List<string>();

            // 6 columns x 35 rows = 210 TrueType "ILOB" texts (1, 1, 2 and 3 rings per letter -> 7 rings per text,
            // ~1 470 rings total, inside CadGhost.LetterPathsLimit = 1 500) laid out over x = 0 .. 5 160, y = 0 .. 17 040.
            for (int col = 0; col < 6; col++)
            {
                double x = col * 1000.0;

                for (int row = 0; row < 35; row++)
                {
                    double y = row * 500.0;

                    if (onlyNearStripView && (col > 0 || y < 8000.0 || y > 9000.0))
                    {
                        continue;
                    }

                    var text = new DxfDBText
                    {
                        Position = new GeoPoint3(x, y, 0),
                        Height = 40.0,
                        TextString = "ILOB",
                        TextStyleName = "ARIAL",
                        ColorIndex = 4,
                    };
                    db.ModelSpace.AppendEntity(text);
                    handles.Add(text.Handle);
                }
            }

            return db;
        }

        /// <summary>
        /// 20 000 TrueType-like letters (60% 1-ring, 30% 2-ring, 10% 3-ring; 1.5 rings per letter on average) laid out over a
        /// tall 400 x 20 000 grid: no ring group spans two vertical strips, every group's box stays within a few tiles tall,
        /// and every outline appears exactly once.
        /// </summary>
        [Fact]
        public void TallGridOfTrueTypeLikeLetters_HasNoRingGroupSpanningVerticalStrips_AndKeepsEveryOutlineOnce()
        {
            const int cols = 20;
            const int rows = 1000;
            const double stepX = 20.0;
            const double stepY = 20.0;
            double totalHeight = (rows - 1) * stepY + 10.0;

            var paths = new List<double[]>(cols * rows * 2);

            for (int col = 0; col < cols; col++)
            {
                double x = col * stepX;

                for (int row = 0; row < rows; row++)
                {
                    double y = row * stepY;
                    int mod = (row * cols + col) % 10;
                    int ringCount =
                        mod < 6 ? 1
                        : mod < 9 ? 2
                        : 3;
                    AddLetterRings(paths, x, y, ringCount);
                }
            }

            int count = paths.Count;
            var colours = new int[count];
            var rings = new bool[count];

            for (int i = 0; i < count; i++)
            {
                colours[i] = 0xFFFFFF;
                rings[i] = true;
            }

            var view = new CadView(Width, Height);
            DisplayBox[] boxes = CadCanvas.BuildGhostGroupBoxes(view, paths, colours, rings, out int[] order);

            AssertEveryOutlinePresentOnce(order, count);
            Assert.True(boxes.Length > 100, "Expected many spatial ring groups, got " + boxes.Length);

            double tileHeight = totalHeight / Math.Sqrt(boxes.Length);
            double maxHeight = MaxBoxHeight(boxes);
            Assert.True(
                maxHeight <= 3.0 * tileHeight,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Tallest ring group box height was {0:F1} (> 3 tiles = {1:F1}; total height {2:F1}, {3} groups).",
                    maxHeight,
                    3.0 * tileHeight,
                    totalHeight,
                    boxes.Length
                )
            );
        }

        /// <summary>
        /// 20 000 TrueType-like letters with skewed ring density (1-ring letters in the lower half, 3-ring letters in the
        /// upper half, average 2.0): even when the global average is an exact integer, closing groups at each tile boundary
        /// prevents local density drift from crossing vertical strips.
        /// </summary>
        [Fact]
        public void TallGridWithSkewedRingCounts_HasNoRingGroupSpanningVerticalStrips_AndKeepsEveryOutlineOnce()
        {
            const int cols = 20;
            const int rows = 1000;
            const double stepX = 20.0;
            const double stepY = 20.0;
            double totalHeight = (rows - 1) * stepY + 10.0;

            var paths = new List<double[]>(cols * rows * 2);

            for (int col = 0; col < cols; col++)
            {
                double x = col * stepX;

                for (int row = 0; row < rows; row++)
                {
                    double y = row * stepY;
                    int ringCount = row < rows / 2 ? 1 : 3;
                    AddLetterRings(paths, x, y, ringCount);
                }
            }

            int count = paths.Count;
            var colours = new int[count];
            var rings = new bool[count];

            for (int i = 0; i < count; i++)
            {
                colours[i] = 0xFFFFFF;
                rings[i] = true;
            }

            var view = new CadView(Width, Height);
            DisplayBox[] boxes = CadCanvas.BuildGhostGroupBoxes(view, paths, colours, rings, out int[] order);

            AssertEveryOutlinePresentOnce(order, count);
            Assert.True(boxes.Length > 100, "Expected many spatial ring groups, got " + boxes.Length);

            double tileHeight = totalHeight / Math.Sqrt(boxes.Length);
            double maxHeight = MaxBoxHeight(boxes);
            Assert.True(
                maxHeight <= 3.0 * tileHeight,
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Tallest skewed ring group box height was {0:F1} (> 3 tiles = {1:F1}; total height {2:F1}, {3} groups).",
                    maxHeight,
                    3.0 * tileHeight,
                    totalHeight,
                    boxes.Length
                )
            );
        }

        /// <summary>
        /// Moving 210 TrueType "ILOB" texts laid out over a tall 5 160 x 17 040 area builds compact ring groups (none taller
        /// than a few tiles), and viewing a single strip in the middle draws only the local group with pixels identical to
        /// moving only the local texts.
        /// </summary>
        [Fact]
        public void MoveOfTallTrueTypeTextSheet_HasNoRingGroupSpanningStrips_AndViewOnOneStripMatchesPixels()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                // Exact 4:3 view box centred on column 0, row 17 (y = 8 500) so only one vertical strip meets the view.
                var stripView = new DisplayBox(-50, 8400, 350, 8700);
                using (var folder = new TestFolder())
                {
                    DxfDatabase fullDb = TallTrueTypeTextSheet(false, out List<string> fullHandles);
                    DxfDatabase localDb = TallTrueTypeTextSheet(true, out List<string> localHandles);

                    var fullModel = new MainViewModel();
                    var localModel = new MainViewModel();
                    Assert.True(fullModel.Open(folder.Write("tall-ttf-full.dxf", fullDb)));
                    Assert.True(localModel.Open(folder.Write("tall-ttf-local.dxf", localDb)));

                    CadCanvas fullCanvas = CreateCanvas(fullModel, stripView);
                    CadCanvas localCanvas = CreateCanvas(localModel, stripView);

                    try
                    {
                        localModel.Document.Selection.Set(localHandles.ToArray());
                        localModel.Execute("MOVE");
                        localModel.Execute("0,0");
                        localCanvas.MoveCursorTo(15, 10);
                        byte[] expectedPixels = RenderPixels(localCanvas);

                        fullModel.Document.Selection.Set(fullHandles.ToArray());
                        fullModel.Execute("MOVE");
                        fullModel.Execute("0,0");
                        fullCanvas.MoveCursorTo(15, 10);
                        byte[] actualPixels = RenderPixels(fullCanvas);

                        DisplayBox[] boxes = fullCanvas.LastGhostGroupBoxes;
                        Assert.True(boxes.Length >= 20, "Expected multiple spatial ring groups, got " + boxes.Length);

                        double maxHeight = MaxBoxHeight(boxes);
                        Assert.True(
                            maxHeight < 5000.0,
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "Tallest ring group box height on MOVE of tall TrueType texts was {0:F1} (expected < 5000; {1} groups, drew {2} figs / {3} paths).",
                                maxHeight,
                                boxes.Length,
                                fullCanvas.LastGhostFiguresDrawn,
                                fullCanvas.LastGhostPathsDrawn
                            )
                        );
                        Assert.InRange(fullCanvas.LastGhostFiguresDrawn, 1, 4);
                        Assert.InRange(fullCanvas.LastGhostPathsDrawn, 7, 64);
                        Assert.Equal(expectedPixels, actualPixels);
                    }
                    finally
                    {
                        fullCanvas.Dispose();
                        localCanvas.Dispose();
                    }
                }
            });
        }
    }

    /// <summary>
    /// Times a dragged ghost frame of a tall sheet of TrueType texts with the view placed on a single vertical strip.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class DragGhostRingGroupSpeedTests
    {
        private const int Width = 800;
        private const int Height = 600;
        private readonly ITestOutputHelper _output;

        /// <summary>Makes the speed test class with the output the runner gives it.</summary>
        /// <param name="output">Where a test writes the times it measured.</param>
        public DragGhostRingGroupSpeedTests(ITestOutputHelper output) => _output = output;

        private static void Frame(CadCanvas canvas, RenderTargetBitmap bitmap)
        {
            canvas.InvalidateVisual();
            canvas.UpdateLayout();
            bitmap.Render(canvas);
        }

        /// <summary>
        /// Times MOVE dragging 210 TrueType "ILOB" texts laid out over a tall area with the view zoomed onto one strip: each
        /// dragged frame stays well under 40 ms and draws only the local ring groups.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void AMoveOfTallTrueTypeTexts_WithViewOnOneStrip_DragsInOneFrameUnderFortyMilliseconds()
        {
            TextWindowTextBoxTests.OnSta(() =>
            {
                var stripView = new DisplayBox(-50, 8400, 350, 8700);
                using (var folder = new TestFolder())
                {
                    DxfDatabase database = DragGhostRingGroupTests.TallTrueTypeTextSheet(
                        false,
                        out List<string> handles
                    );
                    var model = new MainViewModel();
                    Assert.True(model.Open(folder.Write("tall-ttf-speed.dxf", database)));
                    CadCanvas canvas = DragGhostRingGroupTests.CreateCanvas(model, stripView, Width, Height);

                    try
                    {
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

                        DisplayBox[] boxes = canvas.LastGhostGroupBoxes;
                        double maxHeight = DragGhostRingGroupTests.MaxBoxHeight(boxes);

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
                                "idle {0:F1} ms, first {1:F1} ms (figs={2}/{3}, paths={4}, maxBoxH={5:F1}), median {6:F1} ms, worst {7:F1} ms",
                                idle,
                                first,
                                drawnFigs,
                                boxes.Length,
                                drawnPaths,
                                maxHeight,
                                median,
                                frames[frames.Count - 1]
                            )
                        );
                        Assert.True(
                            median < 40.0,
                            "A dragged frame on one strip of tall TrueType texts took "
                                + median.ToString("F1", CultureInfo.InvariantCulture)
                                + " ms."
                        );
                    }
                    finally
                    {
                        canvas.Dispose();
                    }
                }
            });
        }
    }
}
