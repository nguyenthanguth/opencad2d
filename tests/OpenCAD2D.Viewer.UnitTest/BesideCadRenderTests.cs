using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.UnitTest;
using Xunit;

namespace OpenCAD2D.Viewer.UnitTest
{
    /// <summary>A drawing shown by the viewer beside the picture <see cref="CadRender"/> makes of it, at the same view.</summary>
    public class BesideCadRenderTests
    {
        private const int Ground = 0x212830;

        /// <summary>
        /// A drawing 400 by 300 with a line, a heavy and a dashed one, a circle, an arc, a polyline with an arc in it, a TEXT,
        /// an MTEXT that wraps, a solid, a pattern and a gradient hatch.
        /// </summary>
        private static CadDocument Sheet()
        {
            DxfDatabase database = TestDrawings.DrawingWithLinetypes(
                TestDrawings.Linetype("DASHED", 12.0, -6.0),
                null,
                null,
                TestDrawings.Line(0, 0, 400, 0),
                TestDrawings.Line(400, 0, 400, 300),
                TestDrawings.Line(400, 300, 0, 300),
                TestDrawings.Line(0, 300, 0, 0),
                TestDrawings.Entity(
                    "LINE",
                    "0",
                    1,
                    null,
                    "370",
                    200,
                    "10",
                    20.0,
                    "20",
                    270.0,
                    "11",
                    180.0,
                    "21",
                    270.0
                ),
                TestDrawings.Entity(
                    "LINE",
                    "0",
                    3,
                    null,
                    "6",
                    "DASHED",
                    "10",
                    20.0,
                    "20",
                    250.0,
                    "11",
                    180.0,
                    "21",
                    250.0
                ),
                TestDrawings.Circle(70, 180, 45, color: 2),
                TestDrawings.Arc(170, 180, 45, 20, 250),
                TestDrawings.Polyline("0", "B1", true, 230, 150, 0, 300, 150, 1, 300, 220, 0, 230, 220, 0),
                TestDrawings.Text(20, 100, 14, "The quick brown fox 0123456789"),
                TestDrawings.Entity(
                    "MTEXT",
                    "0",
                    256,
                    null,
                    "10",
                    20.0,
                    "20",
                    85.0,
                    "40",
                    10.0,
                    "41",
                    150.0,
                    "71",
                    1,
                    "1",
                    "A paragraph that is longer than its box wraps onto lines of its own, as the canvas wraps it."
                )
            );

            // Gradients are of R2004: in an AC1015 drawing such a hatch is its first colour alone.
            var written = new MemoryStream();
            database.Save(written);
            database = DxfDatabase.Parse(Encoding.ASCII.GetString(written.ToArray()).Replace("AC1015", "AC1032"));
            Hatch(database, 210, 20, h => h.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID"), 5);
            Hatch(
                database,
                270,
                20,
                h =>
                {
                    h.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
                    h.PatternAngle = Math.PI / 4.0;
                    h.PatternSpace = 4.0;
                },
                4
            );
            Hatch(database, 330, 20, h => Gradient(h, "LINEAR"), 5);
            Hatch(database, 330, 90, h => Gradient(h, "SPHERICAL"), 5);
            return CadDocument.From(database, "sheet.dxf");
        }

        // From red to yellow.
        private static void Gradient(DxfHatch hatch, string name)
        {
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.SetGradient(DxfGradientPatternType.PreDefinedGradient, name);
            hatch.SetGradientColors(
                new[]
                {
                    new DxfGradientColor(DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1), 0f),
                    new DxfGradientColor(DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2), 1f),
                }
            );
        }

        private static void Hatch(DxfDatabase database, double x, double y, Action<DxfHatch> fill, int color)
        {
            var hatch = new DxfHatch();
            fill(hatch);
            hatch.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)color);
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[]
                {
                    new GeoPoint2(x, y),
                    new GeoPoint2(x + 50, y),
                    new GeoPoint2(x + 50, y + 50),
                    new GeoPoint2(x, y + 50),
                },
                null
            );
            database.ModelSpace.AppendEntity(hatch);
        }

        private static bool Lit(int c) =>
            Math.Abs((c >> 16) - (Ground >> 16))
                + Math.Abs(((c >> 8) & 0xFF) - ((Ground >> 8) & 0xFF))
                + Math.Abs((c & 0xFF) - (Ground & 0xFF))
            > 90;

        // The share of the lit pixels of one picture with no lit pixel of the other within two.
        private static double Unmatched(Picture one, Picture other)
        {
            int lit = 0;
            int alone = 0;

            for (int y = 0; y < one.Height; y++)
            {
                for (int x = 0; x < one.Width; x++)
                {
                    if (!Lit(one[x, y]))
                    {
                        continue;
                    }

                    lit++;
                    alone += other.Count(Lit, x - 2, y - 2, x + 2, y + 2) == 0 ? 1 : 0;
                }
            }

            Assert.True(lit > 1000);
            return (double)alone / lit;
        }

        [Fact]
        public void TheViewerShowsWhatCadRenderDraws()
        {
            var box = new DisplayBox(-10, -10, 410, 310);
            var options = new CadRenderOptions
            {
                Width = 840,
                Height = 640,
                Box = box,
                Background = Ground,
                Layout = "Model",
            };

            // CadRender first: its measure of the letters and its fonts stay the drawing's.
            CadDocument drawn = Sheet();
            CadRenderImage rendered = CadRender.Draw(drawn, options);
            double[] m = CadRender.Transform(drawn, options);
            Picture skia = Picture.FromRgb(rendered.Width, rendered.Height, rendered.Rgb);
            skia.Save("sheet-cadrender");

            Picture wpf = null;
            Sta.Run(() =>
            {
                Color ground = Color.FromRgb(0x21, 0x28, 0x30);
                DisplayList2 list = drawn.GetDisplay(drawn.ModelSpace);
                double scale = m[0];
                DrawingGroup group = CadDrawing.ToWpf(list, scale, ground);
                double x = list.ExtentsBounds.MinX;
                double y = list.ExtentsBounds.MaxY;
                wpf = Picture.Of(840, 640, group, scale, m[0] * x + m[2], m[4] * y + m[5], ground);
                wpf.Bitmap.Freeze();
            });
            wpf.Save("sheet-viewer");

            // The gradients are gradients in both: halfway from red to yellow is in each picture.
            static bool Orange(int c) => (c >> 16) > 200 && Math.Abs(((c >> 8) & 0xFF) - 128) < 40 && (c & 0xFF) < 40;
            Assert.True(skia.Count(Orange) > 100);
            Assert.True(wpf.Count(Orange) > 100);
            Assert.InRange(Unmatched(skia, wpf), 0.0, 0.01);
            Assert.InRange(Unmatched(wpf, skia), 0.0, 0.01);
        }

        // What a picture holds over the ground, in whole pixels of white.
        private static double Ink(Picture picture)
        {
            double sum = 0.0;

            for (int y = 0; y < picture.Height; y++)
            {
                for (int x = 0; x < picture.Width; x++)
                {
                    sum += Math.Max(0, ((picture[x, y] >> 16) & 0xFF) - (Ground >> 16)) / (255.0 - (Ground >> 16));
                }
            }

            return sum;
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(0.1)]
        [InlineData(0.3)]
        public void AHatchDashUnderHalfAPixelIsTheCanvassDot(double dash)
        {
            // Rows 10 apart of dashes 10 apart, a pixel to the unit, in a square 200 by 200: 400 dots or dashes.
            var database = new DxfDatabase("AC1032");
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.CustomDefined, "DOTTY");
            hatch.SetPatternDefinitions(
                new[] { new DxfPatternDefinition(0.0, 0.5, 0.5, 0.0, 10.0, new[] { dash, -(10.0 - dash) }) }
            );
            hatch.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 7);
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(200, 0), new GeoPoint2(200, 200), new GeoPoint2(0, 200) },
                null
            );
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database, "dots.dxf");
            var options = new CadRenderOptions
            {
                Width = 220,
                Height = 220,
                Box = new DisplayBox(-10, -10, 210, 210),
                Background = Ground,
            };
            CadRenderImage rendered = CadRender.Draw(document, options);
            Picture skia = Picture.FromRgb(rendered.Width, rendered.Height, rendered.Rgb);
            skia.Save($"dots-{dash:0.0}-cadrender");

            Sta.Run(() =>
            {
                DisplayList2 list = document.GetDisplay(document.ModelSpace);
                var viewer = new CadViewer { Drawing = list };
                viewer.Measure(new Size(220, 220));
                viewer.Arrange(new Rect(0, 0, 220, 220));
                viewer.View.ZoomToHeight(100.0, 100.0, 220.0);
                Picture wpf = Picture.Of(220, 220, viewer);
                wpf.Save($"dots-{dash:0.0}-viewer");

                Assert.InRange(Ink(skia), 300.0, 2000.0);
                Assert.InRange(Ink(wpf) / Ink(skia), 0.8, 1.25);
            });
        }

        [Fact]
        public void ALargeHatchShownDenseMakesNoLines_AndShownNearIsCadRendersLines()
        {
            // 5 000 lines 0.04 apart over a square 200 by 200: more than a list keeps as numbers.
            var database = new DxfDatabase("AC1032");
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            hatch.PatternSpace = 0.04;
            hatch.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 7);
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(200, 0), new GeoPoint2(200, 200), new GeoPoint2(0, 200) },
                null
            );
            database.ModelSpace.AppendEntity(hatch);
            CadDocument document = CadDocument.From(database, "wide.dxf");

            Sta.Run(() =>
            {
                DisplayList2 list = document.GetDisplay(document.ModelSpace);
                DisplaySegments2 lines = list.Items.OfType<DisplaySegments2>().Single();
                var viewer = new CadViewer { Drawing = list };
                viewer.Measure(new Size(220, 220));
                viewer.Arrange(new Rect(0, 0, 220, 220));
                viewer.View.ZoomToHeight(100.0, 100.0, 220.0);
                Assert.True(Ink(Picture.Of(220, 220, viewer)) > 10000.0);
                Assert.False(lines.HasNumbers);

                // 0.4 units high, the lines 0.04 apart are 22 pixels apart: ten of them, not a fill.
                viewer.View.ZoomToHeight(100.0, 100.0, 0.4);
                viewer.InvalidateVisual();
                viewer.UpdateLayout();
                double ink = Ink(Picture.Of(220, 220, viewer));
                Assert.InRange(ink, 1000.0, 6000.0);
            });
        }

        [Fact]
        public void ZoomedDeepFarFromNoughtTheViewerStillShowsWhatCadRenderDraws()
        {
            // Words, a solid, a circle and lines 40 units across, 10 000 000 units from a stray point at nought, at 20 pixels
            // a unit.
            const double x = 10000000.0;
            const double y = 7000000.0;
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(
                    null,
                    null,
                    TestDrawings.Entity("POINT", "0", 7, null, "10", 0.0, "20", 0.0),
                    TestDrawings.Line(x, y, x + 40, y + 7),
                    TestDrawings.Line(x - 500, y + 2.5, x + 500, y + 2.5),
                    TestDrawings.Circle(x + 30, y + 20, 8, color: 2),
                    TestDrawings.Text(x + 3, y + 24, 3, "Plan 0123"),
                    TestDrawings.Entity(
                        "SOLID",
                        "0",
                        3,
                        null,
                        "10",
                        x + 5,
                        "20",
                        y + 10,
                        "11",
                        x + 12,
                        "21",
                        y + 10,
                        "12",
                        x + 5,
                        "22",
                        y + 16,
                        "13",
                        x + 12,
                        "23",
                        y + 16
                    )
                ),
                "far.dxf"
            );
            var options = new CadRenderOptions
            {
                Width = 800,
                Height = 600,
                Box = new DisplayBox(x, y, x + 40, y + 30),
                Background = Ground,
                Layout = "Model",
            };
            CadRenderImage rendered = CadRender.Draw(document, options);
            Picture skia = Picture.FromRgb(rendered.Width, rendered.Height, rendered.Rgb);
            skia.Save("far-cadrender");
            double[] m = CadRender.Transform(document, options);

            Sta.Run(() =>
            {
                var viewer = new CadViewer { Drawing = document.GetDisplay(document.ModelSpace) };
                viewer.Measure(new Size(800, 600));
                viewer.Arrange(new Rect(0, 0, 800, 600));
                Picture.Of(800, 600, viewer);
                viewer.View.ZoomToHeight((400 - m[2]) / m[0], (300 - m[5]) / m[4], 600 / m[0]);
                viewer.InvalidateVisual();
                viewer.UpdateLayout();
                Picture wpf = Picture.Of(800, 600, viewer);
                wpf.Save("far-viewer");

                Assert.InRange(Unmatched(skia, wpf), 0.0, 0.01);
                Assert.InRange(Unmatched(wpf, skia), 0.0, 0.01);
            });
        }

        [Fact]
        public void TransparencyIsShownByNeitherOnTheScreen()
        {
            // A green solid of transparency 50 (group 440) over the ground: the app's canvas, which CadRender is, draws it
            // whole, and so does the viewer.
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(
                    null,
                    null,
                    TestDrawings.Entity(
                        "SOLID",
                        "0",
                        3,
                        null,
                        "440",
                        0x0200007F,
                        "10",
                        0.0,
                        "20",
                        0.0,
                        "11",
                        100.0,
                        "21",
                        0.0,
                        "12",
                        0.0,
                        "22",
                        100.0,
                        "13",
                        100.0,
                        "23",
                        100.0
                    )
                )
            );
            CadRenderImage rendered = CadRender.Draw(
                document,
                new CadRenderOptions
                {
                    Width = 100,
                    Height = 100,
                    Background = Ground,
                }
            );
            Assert.Equal(0x00FF00, Picture.FromRgb(rendered.Width, rendered.Height, rendered.Rgb)[50, 50]);

            Sta.Run(() =>
            {
                var viewer = new CadViewer { Drawing = document.GetDisplay(document.ModelSpace) };
                viewer.Measure(new Size(100, 100));
                viewer.Arrange(new Rect(0, 0, 100, 100));
                Assert.Equal(0x00FF00, Picture.Of(100, 100, viewer)[50, 50]);
            });
        }

        // Sitka Small is a named instance of a variable font: AutoCAD 2021 sets it at an em of 1.494 heights, its
        // "Hamburgefonts" 10 high 117.244 wide.
        [Fact]
        public void ANamedInstanceOfAVariableFontIsSetAtItsOwnCapitalHeight()
        {
            if (!ViewerFonts.HasFamily("Sitka Small"))
            {
                return;
            }

            double wpf = 10.0 * ViewerFonts.MeasureWidth("Sitka Small", false, false, "Hamburgefonts");
            double skia =
                10.0
                * global::OpenCAD2D.Wpf.SkiaCanvasRenderer.MeasureWidth("Sitka Small", false, false, "Hamburgefonts");
            Assert.InRange(wpf, 117.0, 117.5);
            Assert.InRange(skia, 117.0, 117.5);
        }

        // AutoCAD 2021 draws a style in bold or italic of a file or family with no such face in that face made so.
        [Theory]
        [InlineData("calibril.ttf", true, false)]
        [InlineData("lucon.ttf", false, true)]
        [InlineData("impact.ttf", true, false)]
        [InlineData("impact.ttf", false, true)]
        [InlineData("Arial Black", false, true)]
        public void ALookAFontHasNoFaceForIsMadeFromItsOwn(string name, bool bold, bool italic)
        {
            Sta.Run(() =>
            {
                DrawingGroup Letters(bool b, bool i)
                {
                    var group = new DrawingGroup();

                    using (DrawingContext context = group.Open())
                    {
                        ViewerFonts.Face(name, b, i).Draw(context, "HHHH", Brushes.White);
                    }

                    return group;
                }

                int Lit(bool b, bool i) =>
                    Picture
                        .Of(600, 200, Letters(b, i), 1.0, 10, 150, Color.FromRgb(0x21, 0x28, 0x30))
                        .Count(BesideCadRenderTests.Lit);

                int plain = Lit(false, false);
                int made = Lit(bold, italic);

                // Bold is more ink; slanted letters stand on the same foot, their tops further right.
                if (bold)
                {
                    Assert.True(made > 1.05 * plain, $"{plain} {made}");
                }
                else
                {
                    Assert.True(Letters(false, true).Bounds.Right > Letters(false, false).Bounds.Right + 10.0);
                }
            });
        }

        [Fact]
        public void TheMeasureOfTheViewerIsTheCanvassOwn()
        {
            foreach (bool bold in new[] { false, true })
            {
                double wpf = ViewerFonts.MeasureWidth("Arial", bold, false, "AgWMWq jyf_| 0123");
                double skia = global::OpenCAD2D.Wpf.SkiaCanvasRenderer.MeasureWidth(
                    "Arial",
                    bold,
                    false,
                    "AgWMWq jyf_| 0123"
                );
                Assert.InRange(wpf / skia, 0.995, 1.005);
            }
        }
    }
}
