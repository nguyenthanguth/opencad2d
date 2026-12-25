using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Viewer.UnitTest
{
    /// <summary>
    /// The control zoomed deep into a wide drawing: what it shows lies where the drawing's coordinates say, to half a pixel,
    /// however wide the drawing and however near the view. The app's canvas works those places out in double precision.
    /// </summary>
    public class CadViewerDeepZoomTests
    {
        private const int Width = 400;
        private const int Height = 300;

        private readonly ITestOutputHelper _output;

        public CadViewerDeepZoomTests(ITestOutputHelper output) => _output = output;

        /// <summary>
        /// Lines, a circle, a huge arc, a solid and a dashed line about a point near the far corner of a drawing
        /// <paramref name="size"/> wide, one stray point at its origin; everything is given in pixels from that point.
        /// </summary>
        private static DisplayList2 Far(double size, double scale, out double x, out double y)
        {
            x = size - 1234.5678;
            y = 0.7 * size - 987.6543;
            double cx = x;
            double cy = y;
            double X(double px) => cx + px / scale;
            double Y(double py) => cy - py / scale;

            var list = new DisplayList2();
            var red = new DisplayStyle(0xFF0000, 0.25, null);
            var green = new DisplayStyle(0x00FF00, 0.25, null);
            var blue = new DisplayStyle(0x0000FF, 0.25, null);
            var yellow = new DisplayStyle(0xFFFF00, 0.25, null);
            var cyan = new DisplayStyle(0x00FFFF, 0.25, null);
            var white = new DisplayStyle(0xFF00FF, 0.25, null);
            var dashed = new DisplayStyle(0x808080, 0.25, new[] { 20.0 / scale, 20.0 / scale });

            list.Add(new DisplayPolyline2(new[] { 0.0, 0.0 }, false, red, "1", "0"));

            // A short line, on row 30.5 of the picture, from column 20 to 380.
            list.Add(new DisplayPolyline2(new[] { X(-180), Y(-119.5), X(180), Y(-119.5) }, false, red, "2", "0"));

            // A line as long as the drawing, down column 60.5 (from -100 of the point to far above it).
            list.Add(new DisplayPolyline2(new[] { X(-139.5), 0.0, X(-139.5), size }, false, green, "3", "0"));

            // A circle of 80 pixels about the point.
            list.Add(new DisplayArc2(x, y, 80.0 / scale, 0.0, 2.0 * Math.PI, blue, "4", "0"));

            // The top of a circle as large as the drawing, level at the point, on row 250.5.
            list.Add(new DisplayArc2(x, Y(100.5) - size, size, 0.0, Math.PI, yellow, "5", "0"));

            // A solid from column 320 to 360, row 60 to 100.
            list.Add(
                new DisplayFill2(
                    new[] { new[] { X(120), Y(-90), X(160), Y(-90), X(160), Y(-50), X(120), Y(-50) } },
                    false,
                    cyan,
                    "6",
                    "0"
                )
            );

            // A dashed line on row 280.5: 20 pixels drawn, 20 left, from half the drawing before the point.
            list.Add(
                new DisplayPolyline2(
                    new[] { x - Math.Round(size * scale / 80.0) * 40.0 / scale, Y(130.5), X(1000), Y(130.5) },
                    false,
                    dashed,
                    "7",
                    "0"
                )
            );

            // Its twin of one long hatch segment, on row 10.5.
            list.Add(new DisplaySegments2(new[] { X(-190), Y(-139.5), X(190), Y(-139.5) }, white, "8", "0"));
            return list;
        }

        private static Picture Shown(DisplayList2 list, double x, double y, double scale, CadViewer viewer = null)
        {
            viewer ??= new CadViewer { Drawing = list };
            viewer.Measure(new Size(Width, Height));
            viewer.Arrange(new Rect(0, 0, Width, Height));
            viewer.UpdateLayout();
            Picture.Of(Width, Height, viewer);
            viewer.View.ZoomToHeight(x, y, Height / scale);
            viewer.InvalidateVisual();
            viewer.UpdateLayout();
            return Picture.Of(Width, Height, viewer);
        }

        // The middle of what is lit with a colour's own channels in a run of pixels, down a column or along a row.
        private static double Middle(Picture picture, int rgb, int fixedAt, int from, int to, bool down)
        {
            double sum = 0.0;
            double weight = 0.0;

            for (int i = from; i <= to; i++)
            {
                int c = down ? picture[fixedAt, i] : picture[i, fixedAt];
                double lit = Lit(c, rgb);
                sum += lit * (i + 0.5);
                weight += lit;
            }

            return weight > 0.3 ? sum / weight : double.NaN;
        }

        // How much of a colour a pixel holds over the ground (33, 40, 48), 0 to 1; nought for another colour.
        private static double Lit(int c, int rgb)
        {
            int[] ground = { 0x21, 0x28, 0x30 };
            double share = double.NaN;

            for (int i = 0; i < 3; i++)
            {
                int shift = 16 - 8 * i;
                double of = (rgb >> shift) & 0xFF;
                double part = (((c >> shift) & 0xFF) - ground[i]) / (of - ground[i]);

                if (!double.IsNaN(share) && Math.Abs(part - share) > 0.15)
                {
                    return 0.0;
                }

                share = double.IsNaN(share) ? part : share;
            }

            return Math.Max(0.0, share);
        }

        [Theory]
        [InlineData(1e5, 10.0)]
        [InlineData(1e6, 100.0)]
        [InlineData(1e7, 1000.0)]
        [InlineData(1e7, 1e5)]
        [InlineData(1e7, 1e8)]
        public void WhatIsShownLiesWhereTheCoordinatesSay(double size, double scale)
        {
            Sta.Run(() =>
            {
                DisplayList2 list = Far(size, scale, out double x, out double y);
                Picture picture = Shown(list, x, y, scale);
                picture.Save($"deep-{size:0}-{scale:0}");

                void At(string what, double expected, double found)
                {
                    _output.WriteLine("{0}: expected {1}, found {2:0.00}", what, expected, found);
                    Assert.InRange(found, expected - 0.5, expected + 0.5);
                }

                At("short line", 30.5, Middle(picture, 0xFF0000, 200, 20, 40, true));
                At("long line", 60.5, Middle(picture, 0x00FF00, 150, 45, 75, false));
                At("circle, left", 120.0, Middle(picture, 0x0000FF, 150, 105, 135, false));
                At("circle, top", 70.0, Middle(picture, 0x0000FF, 200, 55, 85, true));
                At("huge arc", 250.5, Middle(picture, 0xFFFF00, 200, 235, 265, true));
                At("hatch segment", 10.5, Middle(picture, 0xFF00FF, 100, 0, 20, true));

                // The solid's own edges, to half a pixel: at 100 000 000 pixels a unit a double 10 000 000 from nought is a
                // fifth of a pixel apart from the next, here as on the canvas.
                Assert.Equal(1600, picture.Count(c => Lit(c, 0x00FFFF) > 0.5, 320, 60, 359, 99));
                Assert.Equal(1600, picture.Count(c => Lit(c, 0x00FFFF) > 0.5));

                // The dashes: a whole number of patterns from the start of the line to the point, at column 200.
                for (int column = 10; column < 390; column += 20)
                {
                    bool drawn = ((column - 200) % 40 + 40) % 40 < 20;
                    double lit = Lit(picture[column, 280], 0x808080);
                    Assert.True(drawn ? lit > 0.8 : lit < 0.2, $"dash at column {column}: {lit:0.00}");
                }
            });
        }

        // An arc all but straight, as of a polyline's segment with a bulge near nought: its centre is a billion units off.
        [Fact]
        public void AnArcOfARadiusFarPastTheDrawingLiesWhereItIs()
        {
            Sta.Run(() =>
            {
                const double radius = 1e9;
                double half = Math.Asin(200.0 / radius);
                var red = new DisplayStyle(0xFF0000, 0.25, null);
                var list = new DisplayList2();
                list.Add(new DisplayArc2(0.0, 40.0 - radius, radius, Math.PI / 2.0 - half, 2.0 * half, red, "1", "0"));
                list.Add(new DisplayPolyline2(new[] { -200.0, -100.0 }, false, red, "2", "0"));
                list.Add(new DisplayPolyline2(new[] { 200.0, 180.0 }, false, red, "3", "0"));

                // A pixel a unit about (0, 40): the arc on row 150, level to a fiftieth of a thousandth of a pixel.
                Picture picture = Shown(list, 0.0, 39.5, 1.0);
                picture.Save("deep-flat-arc");

                foreach (int column in new[] { 20, 200, 380 })
                {
                    Assert.InRange(Middle(picture, 0xFF0000, column, 130, 170, true), 149.0, 150.0);
                }
            });
        }

        // A drawing in metres, 2 wide: 20 pixels drawn and 20 left at 1 000 pixels a unit, in the control and in a group.
        [Fact]
        public void DashesKeepTheirLengthWhereAUnitIsManyPixels()
        {
            Sta.Run(() =>
            {
                var dashed = new DisplayStyle(0xFFFFFF, 0.25, new[] { 0.02, 0.02 });
                var list = new DisplayList2();
                list.Add(new DisplayPolyline2(new[] { 0.0, 0.0, 2.0, 0.0 }, false, dashed, "1", "0"));
                Picture shown = Shown(list, 0.2, 0.0005, 1000.0);
                var group = CadDrawing.ToWpf(list, 1000.0, System.Windows.Media.Colors.Black);
                Picture drawn = Picture.Of(400, 300, group, 1000.0, 0.0, 150.5, System.Windows.Media.Colors.Black);

                for (int column = 10; column < 390; column += 20)
                {
                    bool on = column % 40 < 20;
                    Assert.True(on == drawn[column, 150] > 0x808080, $"group, column {column}");
                    Assert.True(on == ((shown[column, 150] >> 16) > 0x80), $"control, column {column}");
                }
            });
        }

        // A host fits and prints the group by its bounds: those of a drawing in metres, 200 wide, at 1 000 pixels a unit.
        [Fact]
        public void TheBoundsOfAGroupInFinerUnitsAreTheDrawings()
        {
            Sta.Run(() =>
            {
                var white = new DisplayStyle(0xFFFFFF, 0.25, null);
                var list = new DisplayList2();
                var ring = new[] { 20.0, 40.0, 200.0, 40.0, 200.0, 100.0 };
                list.Add(new DisplayFill2(new[] { ring }, false, white, "1", "0"));
                list.Add(new DisplayPolyline2(ring, true, white, "2", "0"));

                Rect bounds = CadDrawing.ToWpf(list, 1000.0, Colors.Black).Bounds;

                Assert.InRange(bounds.Width, 179.9, 180.1);
                Assert.InRange(bounds.Height, 59.9, 60.1);
            });
        }

        // Paper with a viewport a hundredth of the model's size, the model 10 000 000 units from nought, the paper zoomed to
        // 1 000 pixels a unit.
        [Fact]
        public void ThroughAViewportTheModelLiesWhereItsCoordinatesSay()
        {
            Sta.Run(() =>
            {
                const double x = 10000000.0;
                const double y = 7000000.0;
                var red = new DisplayStyle(0xFF0000, 0.25, null);
                var model = new DisplayList2();
                // A stray point far above, so that the line lies far down from the corner of the model's extents.
                model.Add(new DisplayPolyline2(new[] { 0.0, 2 * y }, false, red, "1", "0"));

                // 27.5 pixels above the middle of the view, 10 pixels to a model unit, from half the model away.
                model.Add(new DisplayPolyline2(new[] { x / 2, y + 2.75, x + 5000, y + 2.75 }, false, red, "2", "0"));
                var paper = new DisplayList2();
                paper.Add(
                    new DisplayViewport2(
                        200,
                        150,
                        300,
                        200,
                        x,
                        y,
                        0.01,
                        0,
                        model,
                        new System.Collections.Generic.HashSet<string>(),
                        new DisplayStyle(0xFFFFFF, 0.25, null),
                        "3",
                        "0"
                    )
                );
                Picture picture = Shown(paper, 200.0, 150.0, 1000.0);
                picture.Save("deep-viewport");

                Assert.InRange(Middle(picture, 0xFF0000, 30, 100, 140, true), 122.0, 123.0);
                Assert.InRange(Middle(picture, 0xFF0000, 370, 100, 140, true), 122.0, 123.0);
            });
        }

        [Fact]
        public void ADragAndTheWheelKeepThePlacesAtADeepZoom()
        {
            Sta.Run(() =>
            {
                const double scale = 1000.0;
                DisplayList2 list = Far(1e7, scale, out double x, out double y);
                var viewer = new CadViewer { Drawing = list };
                Shown(list, x, y, scale, viewer);

                // Dragged past what was made round the first view, and back.
                for (int step = 0; step < 12; step++)
                {
                    viewer.PanBy(100.0, 0.0);
                    viewer.UpdateLayout();
                }

                Picture away = Picture.Of(Width, Height, viewer);
                Assert.InRange(Middle(away, 0x00FF00, 150, 0, 399, false), double.NaN, double.NaN);

                for (int step = 0; step < 11; step++)
                {
                    viewer.PanBy(-100.0, 0.0);
                    viewer.UpdateLayout();
                }

                // 100 pixels right of where it began.
                Picture back = Picture.Of(Width, Height, viewer);
                Assert.InRange(Middle(back, 0x00FF00, 150, 145, 175, false), 160.0, 161.0);

                viewer.ZoomAt(new Point(160.5, 150), 8.0);
                viewer.UpdateLayout();
                Picture zoomed = Picture.Of(Width, Height, viewer);
                Assert.InRange(Middle(zoomed, 0x00FF00, 150, 145, 175, false), 160.0, 161.0);

                viewer.ZoomExtents();
                viewer.UpdateLayout();
                Assert.InRange(viewer.View.PixelsPerUnit, 0.0, 1e-4);
            });
        }

        // The box of a text in the display is a guess of 0.6 of its height a letter; a W of Arial is 1.3 of its height wide,
        // so the end of a line of them lies far past its box.
        [Fact]
        public void TheEndOfALineOfWideLettersIsShownAtADeepZoom()
        {
            Sta.Run(() =>
            {
                var white = new DisplayStyle(0xFFFFFF, 0.25, null);
                var list = new DisplayList2();
                list.Add(new DisplayPolyline2(new[] { 1e7, 1e7 }, false, white, "1", "0"));
                list.Add(
                    new DisplayText2(new string('W', 80), 0.0, 0.0, 10.0, 0.0, 1.0, 0, 0, white, "2", "0", "Arial", 0.0)
                );

                // 100 units about x = 950: the box ends at 480, the letters past 1 000.
                Picture picture = Shown(list, 950.0, 5.0, 4.0);
                picture.Save("deep-long-text");

                Assert.True(picture.Count(c => c != 0x212830) > 1000);
            });
        }

        // The viewer keeps what it drew of the list: a picture's file may be gone when the view goes deep.
        [Fact]
        public void APictureIsReadOnceAndKeptForADeepZoom()
        {
            Sta.Run(() =>
            {
                string path = Path.Combine(Path.GetTempPath(), "viewer-" + Guid.NewGuid().ToString("N") + ".png");
                byte[] red = { 0, 0, 255, 0, 0, 255, 0, 0, 255, 0, 0, 255 };

                using (FileStream file = File.Create(path))
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(
                        BitmapFrame.Create(BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgr24, null, red, 6))
                    );
                    encoder.Save(file);
                }

                var white = new DisplayStyle(0xFFFFFF, 0.25, null);
                var list = new DisplayList2();
                list.Add(new DisplayPolyline2(new[] { 1e7, 1e7 }, false, white, "1", "0"));
                list.Add(new DisplayImage2(0, 0, 100, 0, 0, 100, null, false, path, "a.png", white, "2", "0"));
                var viewer = new CadViewer { Drawing = list };

                try
                {
                    viewer.Measure(new Size(Width, Height));
                    viewer.Arrange(new Rect(0, 0, Width, Height));
                    Picture.Of(Width, Height, viewer);
                }
                finally
                {
                    File.Delete(path);
                }

                Picture picture = Shown(list, 50.0, 50.0, 10.0, viewer);
                Assert.Equal(0xFF0000, picture[200, 150]);
            });
        }

        // A circle of 1 000 000 000 at 1 000 000 000 pixels a unit: a chord of the angle that keeps it to a tenth of a pixel
        // is 2 000 000 units long, and WPF would not hold its ends.
        [Fact]
        public void TheChordsOfAHugeArcEndNearTheWindow()
        {
            const double radius = 1e9;
            var window = new ViewerWindow(new DisplayBox(-1e-6, -1e-6, 1e-6, 1e-6), 1e9);
            var arc = new DisplayArc2(0.0, -radius, radius, Math.PI / 2.0 - 1e-6, 2e-6, null, "1", "0");

            double[][] pieces = window.ArcPieces(arc, 0.0).ToArray();

            Assert.NotEmpty(pieces);
            Assert.All(pieces.SelectMany(p => p), v => Assert.InRange(v, -1e-5, 1e-5));
        }
    }
}
