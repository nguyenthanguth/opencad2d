using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace OpenCAD2D.Viewer.UnitTest
{
    /// <summary>Every kind of item of a display list drawn by <see cref="CadDrawing.ToWpf"/>, its pixels read back.</summary>
    public class CadDrawingTests
    {
        private const int Black = 0x000000;
        private const int White = 0xFFFFFF;
        private const int Red = 0xFF0000;
        private const int Green = 0x00FF00;

        private static DisplayStyle Style(int rgb, double weight = 0.25, double[] dashes = null) =>
            new DisplayStyle(rgb, weight, dashes);

        private static DisplayPolyline2 Line(double x0, double y0, double x1, double y1, DisplayStyle style) =>
            new DisplayPolyline2(new[] { x0, y0, x1, y1 }, false, style, "1", "0");

        private static double[] Square(double x, double y, double side) =>
            new[] { x, y, x + side, y, x + side, y + side, x, y + side };

        private static DisplayFill2 Fill(int rgb, bool mask, params double[][] rings) =>
            new DisplayFill2(rings, mask, Style(rgb), "2", "0");

        /// <summary>
        /// Draws items on a ground, a pixel to the unit, the drawing's (0, 0) at the lower left of a picture 100 by 100. Two
        /// faint points at the corners hold the extents to (0, 0) to (100, 100); not the ground's own colour, as colour 7
        /// would turn them.
        /// </summary>
        private static Picture Draw(string name, int ground, params DisplayItem2[] items)
        {
            var list = new DisplayList2();

            foreach (DisplayItem2 item in items)
            {
                list.Add(item);
            }

            int faint = ground == Black ? 0x101010 : 0xF0F0F0;

            foreach (double corner in new[] { 0.0, 100.0 })
            {
                list.Add(new DisplayPolyline2(new[] { corner, corner }, false, Style(faint), "c", "0"));
            }

            Color color = Color.FromRgb((byte)(ground >> 16), (byte)(ground >> 8), (byte)ground);
            Picture picture = null;
            Sta.Run(() =>
            {
                DrawingGroup group = CadDrawing.ToWpf(list, 1.0, color);
                Assert.True(group.IsFrozen);
                picture = Picture.Of(100, 100, group, 1.0, 0.0, 0.0, color);
                picture.Bitmap.Freeze();
            });
            picture.Save(name);
            return picture;
        }

        private static int RedOf(int c) => c >> 16;

        private static bool IsRed(int c) => (c >> 16) > 200 && ((c >> 8) & 0xFF) < 60 && (c & 0xFF) < 60;

        private static bool IsLit(int c) => ((c >> 16) | ((c >> 8) & 0xFF) | (c & 0xFF)) > 100;

        [Fact]
        public void ALineIsDrawnOnItsPathTheWayUpTheDrawingIs()
        {
            // y = 30.5 in the drawing is the middle of the row 69 of a picture 100 high.
            Picture picture = Draw("line", Black, Line(10, 30.5, 90, 30.5, Style(Red)));

            Assert.Equal(Red, picture[50, 69]);
            Assert.Equal(Black, picture[50, 30]);
        }

        [Fact]
        public void AClosedPolylineHasItsLastSegmentAndAnOpenOneNot()
        {
            var open = new DisplayPolyline2(new[] { 20.5, 20.5, 80.5, 20.5, 80.5, 80.5 }, false, Style(Red), "1", "0");
            var closed = new DisplayPolyline2(new[] { 20.5, 20.5, 80.5, 20.5, 80.5, 80.5 }, true, Style(Red), "1", "0");

            // The third segment runs from (80.5, 80.5) back to (20.5, 20.5), through the middle of the picture.
            Assert.Equal(Black, Draw("open", Black, open)[50, 49]);
            Assert.True(IsLit(Draw("closed", Black, closed)[50, 49]));
        }

        [Fact]
        public void ColourSevenTurnsBlackOnWhiteAndWhiteOnBlack()
        {
            Assert.Equal(Black, Draw("seven-on-white", White, Line(10, 50.5, 90, 50.5, Style(White)))[50, 49]);
            Assert.Equal(White, Draw("seven-on-black", Black, Line(10, 50.5, 90, 50.5, Style(Black)))[50, 49]);
        }

        [Fact]
        public void ALineweightIsAsWideAsOnTheCanvas()
        {
            // 2.11 mm at 96 pixels an inch is 7.97 pixels.
            Picture picture = Draw("lineweight", Black, Line(10, 50, 90, 50, Style(Red, 2.11)));

            Assert.InRange(picture.Count(IsRed, 50, 0, 50, 99), 7, 9);
        }

        [Fact]
        public void ADashedLineLeavesItsGapsAndEachLineStartsItsOwnPattern()
        {
            DisplayStyle dashed = Style(Red, 0.25, new[] { 10.0, 10.0 });
            Picture picture = Draw("dashes", Black, Line(5, 30.5, 90, 30.5, dashed), Line(5, 60.5, 90, 60.5, dashed));

            foreach (int row in new[] { 69, 39 })
            {
                Assert.Equal(Red, picture[10, row]);
                Assert.Equal(Black, picture[20, row]);
                Assert.Equal(Red, picture[30, row]);
                Assert.Equal(Black, picture[40, row]);
            }
        }

        [Fact]
        public void SegmentsOfAHatchAreDrawnAndAFilledOneWhereTheyRunDense()
        {
            double[] lines = Enumerable
                .Range(0, 7)
                .SelectMany(i => new[] { 20.0, 20.5 + 10 * i, 80.0, 20.5 + 10 * i })
                .ToArray();
            var open = new DisplaySegments2(lines, Style(Red), "1", "0");
            Picture picture = Draw("segments", Black, open);

            Assert.Equal(Red, picture[50, 79]);
            Assert.Equal(Black, picture[50, 74]);

            // Lines 0.5 apart inside a square are closer than 2 pixels: the square is filled with their colour.
            double[] dense = Enumerable
                .Range(0, 120)
                .SelectMany(i => new[] { 20.0, 20.0 + 0.5 * i, 80.0, 20.0 + 0.5 * i })
                .ToArray();
            var full = new DisplaySegments2(dense, Style(Red), "1", "0") { Rings = new[] { Square(20, 20, 60) } };

            Assert.Equal(Red, Draw("dense", Black, full)[50, 50]);
        }

        [Fact]
        public void AnArcRunsCounterclockwiseFromItsStartAndACircleAllRound()
        {
            var arc = new DisplayArc2(50.5, 50.5, 30, 0, Math.PI / 2, Style(Red), "1", "0");
            Picture quarter = Draw("arc", Black, arc);

            // The first quadrant: up and to the right of the centre.
            Assert.True(quarter.Count(IsLit, 70, 26, 73, 29) > 0);
            Assert.Equal(0, quarter.Count(IsLit, 0, 0, 45, 99));
            Assert.Equal(0, quarter.Count(IsLit, 0, 55, 99, 99));

            var circle = new DisplayArc2(50.5, 50.5, 30, 0, 2 * Math.PI, Style(Red), "1", "0");
            Picture round = Draw("circle", Black, circle);

            Assert.True(IsLit(round[20, 49]));
            Assert.True(IsLit(round[80, 49]));
            Assert.True(IsLit(round[50, 19]));
            Assert.True(IsLit(round[50, 79]));
        }

        [Fact]
        public void APointIsADotAndARayRunsToTheEdge()
        {
            var point = new DisplayPolyline2(new[] { 50.0, 50.0 }, false, Style(Red), "1", "0");
            var ray = new DisplayRay2(10, 20.5, 1, 0, false, Style(Green), "2", "0");
            Picture picture = Draw("point-ray", Black, point, ray);

            Assert.Equal(Red, picture[50, 50]);
            Assert.Equal(Green, picture[99, 79]);
            Assert.Equal(Black, picture[5, 79]);
        }

        [Fact]
        public void ADashedRayLeavesItsGapsFromItsBasePoint()
        {
            var ray = new DisplayRay2(10, 20.5, 1, 0, false, Style(Red, 0.25, new[] { 10.0, 10.0 }), "1", "0");
            Picture picture = Draw("ray-dashed", Black, ray);

            // Dashes of 10 from x = 10: lit from 10 to 20, bare from 20 to 30, and so to the edge.
            Assert.Equal(Red, picture[15, 79]);
            Assert.Equal(Black, picture[25, 79]);
            Assert.Equal(Red, picture[95, 79]);
            Assert.Equal(Black, picture[5, 79]);
        }

        [Fact]
        public void AFontFileThatIsNotInstalledIsDrawnFromTheFileNamedAndNoOtherOfItsFolder()
        {
            // Arial, and Consolas, a font of one width a letter, under family names no machine has, in one folder.
            string folder = Path.Combine(Path.GetTempPath(), "viewer-font-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string proportional = Renamed(folder, "arial.ttf", "aaa.ttf", "Arial", "Arixl");
            string one = Renamed(folder, "consola.ttf", "zzz.ttf", "Consolas", "Consxlas");
            var widths = new double[4];

            Sta.Run(() =>
            {
                widths[0] = ViewerFonts.MeasureWidth(one, false, false, "iiiiiiii");
                widths[1] = ViewerFonts.MeasureWidth(one, false, false, "WWWWWWWW");
                widths[2] = ViewerFonts.MeasureWidth(proportional, false, false, "iiiiiiii");
                widths[3] = ViewerFonts.MeasureWidth(proportional, false, false, "WWWWWWWW");
            });

            Assert.False(ViewerFonts.HasFamily("Consxlas"));
            Assert.Equal(widths[1], widths[0], 9);
            Assert.True(widths[3] > 2.0 * widths[2]);
        }

        // A copy of a font of Windows in a folder, its family renamed to one of as many letters.
        private static string Renamed(string folder, string font, string file, string family, string other)
        {
            string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            byte[] bytes = File.ReadAllBytes(Path.Combine(fonts, font));

            foreach (Encoding encoding in new[] { Encoding.BigEndianUnicode, Encoding.ASCII })
            {
                byte[] from = encoding.GetBytes(family);
                byte[] to = encoding.GetBytes(other);

                for (int i = 0; i + from.Length <= bytes.Length; i++)
                {
                    if (from.Select((b, k) => bytes[i + k] == b).All(same => same))
                    {
                        to.CopyTo(bytes, i);
                    }
                }
            }

            string path = Path.Combine(folder, file);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        [Fact]
        public void TheDiameterSignIsDrawnAsTheCanvasDrawsIt()
        {
            // arial.ttf has no U+2205 (%%c): AutoCAD 2021 and the app draw and measure its U+00D8.
            Sta.Run(() =>
                Assert.Equal(
                    ViewerFonts.MeasureWidth("Arial", false, false, "\u00D8 25"),
                    ViewerFonts.MeasureWidth("Arial", false, false, "\u2205 25"),
                    9
                )
            );
        }

        [Fact]
        public void AFillLeavesItsHoleAndAWipeoutHidesWhatIsUnderIt()
        {
            Picture holed = Draw("fill-hole", Black, Fill(Red, false, Square(10, 10, 80), Square(30, 30, 40)));

            Assert.Equal(Red, holed[15, 50]);
            Assert.Equal(Black, holed[50, 50]);

            Picture masked = Draw(
                "wipeout",
                Black,
                Line(10, 50.5, 90, 50.5, Style(Red)),
                Fill(White, true, Square(30, 30, 40)),
                Line(40, 40.5, 60, 40.5, Style(Green))
            );

            // Drawn in the order of the list: the line before the wipeout is hidden, the one after it is not.
            Assert.Equal(Red, masked[20, 49]);
            Assert.Equal(Black, masked[50, 49]);
            Assert.Equal(Green, masked[50, 59]);
        }

        [Fact]
        public void ALinearGradientRunsFromItsFirstColourToItsLast()
        {
            var gradient = new DisplayGradient2(
                new[] { Square(10, 10, 80) },
                DisplayGradientKind.Linear,
                0.0,
                0f,
                new[] { 0f, 1f },
                new[] { Red, Green },
                Style(Red),
                "1",
                "0"
            );
            Picture picture = Draw("gradient", Black, gradient);

            Assert.True(RedOf(picture[12, 50]) > 230);
            Assert.True(RedOf(picture[87, 50]) < 25);
            Assert.InRange(RedOf(picture[50, 50]), 110, 145);

            var round = new DisplayGradient2(
                new[] { Square(10, 10, 80) },
                DisplayGradientKind.Spherical,
                0.0,
                0f,
                new[] { 0f, 1f },
                new[] { Red, Green },
                Style(Red),
                "1",
                "0"
            );
            Picture radial = Draw("gradient-radial", Black, round);

            // A spherical ramp is its last colour in the middle and its first at the radius.
            Assert.True(RedOf(radial[50, 50]) < 40);
            Assert.True(RedOf(radial[12, 50]) > 200);
        }

        [Fact]
        public void WordsAreDrawnOnTheirBaselineAsHighAsTheTextAndAlignedByIt()
        {
            var left = new DisplayText2("HHHH", 10, 40, 20, 0, 1, 0, 0, Style(Red), "1", "0", "Arial", 0);
            Picture picture = Draw("text", Black, left);

            // Capitals 20 high on a baseline at y = 40: the rows 40 to 59, from x = 10.
            Assert.True(picture.Count(IsLit, 10, 41, 70, 58) > 100);
            Assert.Equal(0, picture.Count(IsLit, 0, 0, 99, 38));
            Assert.Equal(0, picture.Count(IsLit, 0, 61, 99, 99));
            Assert.Equal(0, picture.Count(IsLit, 0, 0, 9, 99));

            var right = new DisplayText2("HHHH", 90, 40, 20, 0, 1, 2, 0, Style(Red), "1", "0", "Arial", 0);
            Picture other = Draw("text-right", Black, right);

            Assert.Equal(0, other.Count(IsLit, 91, 0, 99, 99));
            Assert.True(other.Count(IsLit, 70, 41, 90, 58) > 0);

            var upright = new DisplayText2("HHHH", 50, 10, 20, Math.PI / 2, 1, 0, 0, Style(Red), "1", "0", "Arial", 0);
            Picture turned = Draw("text-turned", Black, upright);

            // Turned a quarter counterclockwise: up from y = 10, the capitals to the left of x = 50.
            Assert.True(turned.Count(IsLit, 30, 30, 50, 89) > 100);
            Assert.Equal(0, turned.Count(IsLit, 52, 0, 99, 99));
        }

        [Fact]
        public void WordsOfAShxFontAreTheirStrokesAndLettersTheFaceLacksAreStillDrawn()
        {
            // One stroke from (20, 30.5) to (80, 30.5): what is drawn of a text with strokes, not its letters.
            var strokes = new[] { new[] { 20.0, 30.5, 80.0, 30.5 } };
            var shx = new DisplayText2(
                "AB",
                20,
                30,
                20,
                0,
                1,
                0,
                0,
                Style(Red),
                "1",
                "0",
                "txt.shx",
                0,
                false,
                strokes,
                60,
                0
            );
            Picture stroked = Draw("shx", Black, shx);

            Assert.Equal(Red, stroked[50, 69]);
            Assert.Equal(0, stroked.Count(IsLit, 0, 0, 99, 66));

            var korean = new DisplayText2("\uD55C\uAE00", 10, 40, 30, 0, 1, 0, 0, Style(Red), "1", "0", "Arial", 0);

            Assert.True(Draw("korean", Black, korean).Count(IsLit) > 100);
        }

        [Fact]
        public void APictureIsLaidTheWayUpItIsAndCutByItsClip()
        {
            // Two pixels one above the other: red over green.
            byte[] pixels = { 0, 0, 255, 255, 0, 255, 0, 255 };
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "viewer-" + Guid.NewGuid() + ".png");

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(
                BitmapFrame.Create(BitmapSource.Create(1, 2, 96, 96, PixelFormats.Bgra32, null, pixels, 4))
            );

            using (var file = System.IO.File.Create(path))
            {
                encoder.Save(file);
            }

            try
            {
                var clip = new[] { Square(20, 20, 50) };
                var image = new DisplayImage2(20, 20, 60, 0, 0, 60, clip, false, path, "a.png", Style(White), "1", "0");
                Picture picture = Draw("picture", Black, image);

                Assert.True(IsRed(picture[40, 35]));
                Assert.Equal(Green, picture[40, 75]);
                Assert.Equal(Black, picture[75, 50]);
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        [Fact]
        public void AViewportShowsModelSpaceAtItsScaleWithinItsFrameWithoutItsFrozenLayers()
        {
            var model = new DisplayList2();
            model.Add(new DisplayPolyline2(new[] { 1000.0, 2000, 1400, 2000 }, false, Style(Red), "1", "A"));
            model.Add(new DisplayPolyline2(new[] { 1000.0, 2100, 1400, 2100 }, false, Style(Green), "2", "B"));
            var frozen = new System.Collections.Generic.HashSet<string> { "B" };

            // 60 by 60 at (20, 20) showing the model about (1100, 2000) a tenth as large: the line runs from x 40 to 80.
            var viewport = new DisplayViewport2(
                50.5,
                50.5,
                60,
                60,
                1100,
                2000,
                0.1,
                0,
                model,
                frozen,
                Style(White),
                "3",
                "0"
            );
            Picture picture = Draw("viewport", Black, viewport);

            Assert.True(IsLit(picture[60, 49]));
            Assert.Equal(Black, picture[30, 49]);
            Assert.Equal(Black, picture[90, 49]);
            Assert.Equal(0, picture.Count(c => c == Green));
            Assert.Equal(White, picture[20, 40]);
        }

        [Fact]
        public void TheTransparencyOfAStyleLetsWhatIsUnderShow()
        {
            DisplayStyle half = Style(Green);
            half.Alpha = 128;
            var over = new DisplayFill2(new[] { Square(10, 10, 80) }, false, half, "2", "0");
            Picture picture = Draw("alpha", Black, Fill(Red, false, Square(10, 10, 80)), over);

            Assert.InRange(RedOf(picture[50, 50]), 115, 140);
            Assert.InRange((picture[50, 50] >> 8) & 0xFF, 115, 140);
        }

        [Fact]
        public void AnEmptyListIsAnEmptyGroup()
        {
            Sta.Run(() => Assert.True(CadDrawing.ToWpf(new DisplayList2(), 1.0, Colors.Black).Bounds.IsEmpty));
        }

        [Fact]
        public void AScaleThatIsNotOneIsRefused()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => CadDrawing.ToWpf(new DisplayList2(), 0.0, Colors.Black));
            Assert.Throws<ArgumentNullException>(() => CadDrawing.ToWpf(null, 1.0, Colors.Black));
            Assert.Throws<ArgumentNullException>(() => CadDrawing.Prepare(null));
        }
    }
}
