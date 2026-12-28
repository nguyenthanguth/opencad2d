using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the review of the crowded pick and of the rollover's glow found: the near search gives the answer the whole trace
    /// gives, and the glow rings a filled area without washing over what stands in it.
    /// </summary>
    public sealed class CrowdedPickAndGlowReviewTests
    {
        private static GeoPoint3 P(double x, double y) => new GeoPoint3(x, y, 0);

        private static DxfSpline Spline(GeoPoint3[] points, double[] knots) =>
            new DxfSpline(3, false, false, false, points, knots, null, 0, 0);

        // A square 100 by 100 among 210 small splines. Its bottom is a spline that runs evenly along y = 0 and, between the
        // knots at and at + 0.001, goes down 30 and back, between two of the places the trace draws it by; a line across that
        // spike 10 down has the trace cut it there, so that the area takes the spike in.
        private static CadDocument Spike(double at, bool knotsApart)
        {
            var db = new DxfDatabase("AC1032");
            double[] small = { 0, 0, 0, 0, 1, 1, 1, 1 };

            for (int i = 0; i < 210; i++)
            {
                double x = i % 30 * 3.0;
                double y = 500 + i / 30 * 3.0;
                db.ModelSpace.AppendEntity(
                    Spline(new[] { P(x, y), P(x + 1, y + 1), P(x + 2, y - 1), P(x + 2, y) }, small)
                );
            }

            double b = at + 0.001;
            double left = 100 * at;
            double right = left + 0.1;
            GeoPoint3[] bottom =
            {
                P(0, 0),
                P(left / 3, 0),
                P(2 * left / 3, 0),
                P(left, 0),
                P(left - 10, -40),
                P(right + 10, -40),
                P(right, 0),
                P(right + (100 - right) / 3, 0),
                P(right + 2 * (100 - right) / 3, 0),
                P(100, 0),
            };
            double[] joined = { 0, 0, 0, 0, at, at, at, b, b, b, 1, 1, 1, 1 };

            // The same spike with no knot twice: five knots 0.00025 apart and one control point 60 down between them.
            if (knotsApart)
            {
                double x = 100 * at;
                bottom = new[]
                {
                    P(0, 0),
                    P(x / 3, 0),
                    P(2 * x / 3, 0),
                    P(x - 10, 0),
                    P(x, -60),
                    P(x + 10, 0),
                    P(x + (100 - x) / 3, 0),
                    P(x + 2 * (100 - x) / 3, 0),
                    P(100, 0),
                };
                joined = new[] { 0, 0, 0, 0, at, at + 0.00025, at + 0.0005, at + 0.00075, at + 0.001, 1, 1, 1, 1 };
            }

            db.ModelSpace.AppendEntity(Spline(bottom, joined));
            db.ModelSpace.AppendEntity(new DxfLine(P(100, 0), P(100, 100)));
            db.ModelSpace.AppendEntity(new DxfLine(P(100, 100), P(0, 100)));
            db.ModelSpace.AppendEntity(new DxfLine(P(0, 100), P(0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(P(30, -10), P(70, -10)));
            return CadDocument.From(db);
        }

        [Theory]
        [InlineData(0.5045, -5.0, false)]
        [InlineData(0.5089, -20.0, false)]
        [InlineData(0.5045, -5.0, true)]
        [InlineData(0.5089, -20.0, true)]
        public void APickByASpikeOfASpline_FindsTheAreaTheWholeTraceFinds(double at, double y, bool knotsApart)
        {
            CadDocument document = Spike(at, knotsApart);
            var point = new GeoPoint2(50, y);
            CadBoundaryFinder.Scene scene = CadBoundaryFinder.Scene.ForPoints(
                document,
                document.ModelSpace,
                Tolerance.Default,
                null,
                null,
                0.0,
                0.0,
                true
            );
            scene.FullCycles(out _);
            var whole = scene.Find(point);

            var near = CadBoundaryFinder.Find(document, document.ModelSpace, point, Tolerance.Default);

            Assert.NotNull(whole);
            Assert.NotNull(near);
            Assert.Equal(whole[0].Area, near[0].Area, 6);
        }

        // The middle of a yellow solid under the cursor, its highlight drawn on the background alone.
        private static (SKColor Pixel, int Alpha) HoveredSolid(int background)
        {
            var db = new DxfDatabase("AC1032");
            var solid = new DxfHatch();
            solid.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            db.ModelSpace.AppendEntity(solid);
            solid.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2);
            solid.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(10, 10), new GeoPoint2(90, 10), new GeoPoint2(90, 90), new GeoPoint2(10, 90) },
                null
            );
            CadDocument document = CadDocument.From(db);
            var view = new CadView(100, 100);
            view.ZoomTo(new DisplayBox(0, 0, 100, 100), 0.0);
            var options = new CanvasOptions { Background = background, RolloverGlow = true };

            using (var bitmap = new SKBitmap(100, 100))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(new SKColor((byte)(background >> 16), (byte)(background >> 8), (byte)background));
                renderer.RenderHighlight(
                    canvas,
                    document,
                    document.ModelSpace,
                    view,
                    options,
                    new[] { solid.Handle },
                    true
                );
                canvas.Flush();
                return (bitmap.GetPixel(50, 50), options.SelectedFillAlpha);
            }
        }

        // The hovered fill is its lifted colour, (255,255,61), as see-through as a selected one; the glow is round it, not
        // under all of it, where it greyed what stands in the area.
        [Theory]
        [InlineData(0x000000)]
        [InlineData(0xFFFFFF)]
        public void TheGlowRingsAFilledArea_WithoutWashingOverIt(int background)
        {
            (SKColor pixel, int alpha) = HoveredSolid(background);
            int ground = background == 0 ? 0 : 255;

            int Over(int part) => (part * alpha + ground * (255 - alpha)) / 255;

            Assert.InRange(pixel.Red, Over(255) - 2, Over(255) + 2);
            Assert.InRange(pixel.Green, Over(255) - 2, Over(255) + 2);
            Assert.InRange(pixel.Blue, Over(61) - 2, Over(61) + 2);
        }

        private static string[] Exploded(string contents, double width)
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            var mtext = new DxfMText
            {
                Contents = contents,
                TextHeight = 2.0,
                Width = width,
                Location = P(0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(db);
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            EditingDrawings.Run(
                EditingDrawings.Session(document),
                "EXPLODE",
                new[] { mtext.Handle },
                EditingDrawings.Enter
            );
            return EditingDrawings
                .All<DxfDBText>(document.ModelSpace)
                .Select(t =>
                    System.FormattableString.Invariant($"{t.Position.X:0.###},{t.Position.Y:0.###} [{t.TextString}]")
                )
                .ToArray();
        }

        // AutoCAD 2021: a tracked run, "{\T1.6;a m} x", explodes into one TEXT of its words, not one a letter.
        [Fact]
        public void ATrackedRunExplodesAsOneText()
        {
            string[] texts = Exploded(@"{\T1.6;a m} x", 33.0);

            Assert.Contains(texts, t => t.EndsWith("[a m]"));
        }

        // AutoCAD 2021, 2 high: after "\pxl2;" a later "\pi3;" is still in heights (its line at 9.82, at 6.82 in units), and
        // so is "\pl6;" (11.82).
        [Theory]
        [InlineData(@"\pi3;", @"\pxi3;")]
        [InlineData(@"\pl6;", @"\pxl6;")]
        public void ParagraphCodesAfterAnXStayInHeights(string bare, string times)
        {
            string[] with = Exploded(@"\pxl2;aaaa\P" + times + "bbbb", 33.0);
            string[] without = Exploded(@"\pxl2;aaaa\P" + bare + "bbbb", 33.0);

            Assert.Equal(with, without);

            CadMTextParagraphFormat first = CadMTextParagraphFormat.Read(null, @"\pxl2;", 2.0);
            CadMTextParagraphFormat then = CadMTextParagraphFormat.Read(first, bare, 2.0);
            CadMTextParagraphFormat meant = CadMTextParagraphFormat.Read(first, times, 2.0);
            Assert.Equal(meant.FirstLineIndent, then.FirstLineIndent);
            Assert.Equal(meant.HangingIndent, then.HangingIndent);
        }
    }
}
