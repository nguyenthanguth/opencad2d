using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The dot of a POINT on the screen is one pixel, as AutoCAD 2021 draws it (WMFOUT of the view, accoreconsole,
    /// 2026-12-29: PDMODE 0, a point on Defpoints and the centre of PDMODE 32, 64 and 96 are one SetPixel each). What else
    /// is drawn small keeps its look: a picture of <see cref="CadRender"/>, a preview of a plot, a line of no length. The
    /// drawing is one unit to the pixel, the point in the middle of a pixel.
    /// </summary>
    public sealed class PointDotPixelTests
    {
        private const int Side = 100;

        private static CadDocument Red(int pdmode, Func<DxfDatabase, DxfEntity> made, string layer = "0")
        {
            var database = new DxfDatabase("AC1027") { Pdmode = pdmode, Pdsize = 10.0 };

            if (layer != "0")
            {
                database.LayerTable.Add(new DxfLayerTableRecord { Name = layer });
            }

            DxfEntity entity = made(database);
            database.ModelSpace.AppendEntity(entity);
            entity.Layer = layer;
            entity.ColorIndex = 1;
            return CadDocument.From(database, "dot.dxf");
        }

        private static DxfDBPoint Point(DxfDatabase database) => new DxfDBPoint(new GeoPoint3(50.5, 50.5, 0));

        private static string Handle(CadDocument document) =>
            Assert.Single(document.GetDisplay(document.ModelSpace).Items).Handle;

        // The pixels of the 11 by 11 about (50.5, 50.5) that are not the ground, black.
        private static List<SKColor> Ink(CadDocument document, CanvasOptions options = null)
        {
            var view = new CadView(Side, Side);
            view.ZoomTo(new DisplayBox(0, 0, Side, Side), 0.0);
            options = options ?? new CanvasOptions();
            options.Background = 0;

            using (var bitmap = new SKBitmap(Side, Side, SKColorType.Bgra8888, SKAlphaType.Premul))
            {
                using (var canvas = new SKCanvas(bitmap))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    renderer.Render(canvas, document, document.ModelSpace, view, options);
                }

                var ink = new List<SKColor>();

                for (int row = 44; row <= 54; row++)
                {
                    for (int column = 45; column <= 55; column++)
                    {
                        SKColor c = bitmap.GetPixel(column, row);

                        if (c.Red + c.Green + c.Blue > 30)
                        {
                            ink.Add(c);
                        }
                    }
                }

                return ink;
            }
        }

        private static void OnePixel(CadDocument document)
        {
            SKColor only = Assert.Single(Ink(document));
            Assert.Equal(new SKColor(255, 0, 0), only);
        }

        [Fact]
        public void APointAtPdmodeZeroIsOnePixelOfItsColour() => OnePixel(Red(0, Point));

        [Theory]
        [InlineData(35)]
        [InlineData(1)]
        public void APointOnDefpointsIsOnePixel(int pdmode) => OnePixel(Red(pdmode, Point, "Defpoints"));

        // The mark is round the pixel and 5 from it: only the centre is in the 3 by 3 about the point.
        [Theory]
        [InlineData(32)]
        [InlineData(64)]
        [InlineData(96)]
        public void TheCentreOfAMarkIsOnePixel(int pdmode)
        {
            CadDocument document = Red(pdmode, Point);
            var view = new CadView(Side, Side);
            view.ZoomTo(new DisplayBox(0, 0, Side, Side), 0.0);

            using (var bitmap = new SKBitmap(Side, Side, SKColorType.Bgra8888, SKAlphaType.Premul))
            {
                using (var canvas = new SKCanvas(bitmap))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    renderer.Render(canvas, document, document.ModelSpace, view, new CanvasOptions { Background = 0 });
                }

                int lit = 0;

                for (int row = 48; row <= 50; row++)
                {
                    for (int column = 49; column <= 51; column++)
                    {
                        lit += bitmap.GetPixel(column, row).Red > 30 ? 1 : 0;
                    }
                }

                Assert.Equal(1, lit);
                Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(50, 49));
            }
        }

        [Fact]
        public void APointInABlockIsOnePixel()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfDBPoint(new GeoPoint3(0, 0, 0)) { ColorIndex = 1 });
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(50.5, 50.5, 0), block));
            OnePixel(CadDocument.From(database, "dot.dxf"));
        }

        [Fact]
        public void APointOfALinetypeWithDashesIsOnePixel()
        {
            CadDocument document = Red(0, database =>
            {
                var dashed = new DxfLinetypeTableRecord { Name = "D", PatternLength = 6 };
                database.LinetypeTable.Add(dashed);
                DxfDBPoint point = Point(database);
                database.ModelSpace.AppendEntity(point);
                point.Linetype = "D";
                point.Erase();
                return new DxfDBPoint(new GeoPoint3(50.5, 50.5, 0)) { Linetype = "D" };
            });
            OnePixel(document);
        }

        // Selected, a point is as wide as a selected line, in the selection's colour: more than the one pixel.
        [Fact]
        public void ASelectedPointIsSeenAsASelectedLine()
        {
            CadDocument document = Red(0, Point);
            var options = new CanvasOptions { Selected = new[] { Handle(document) } };

            List<SKColor> ink = Ink(document, options);

            Assert.InRange(ink.Count, 2, 9);
            Assert.All(ink, c => Assert.True(c.Blue > c.Red, c.ToString()));
        }

        // As the canvas draws what the cursor is on, over the scene it keeps: the halo too.
        [Fact]
        public void AHoveredPointIsSeenAsAHoveredLine()
        {
            CadDocument document = Red(0, Point);
            string handle = Handle(document);

            int Count(bool glow)
            {
                var view = new CadView(Side, Side);
                view.ZoomTo(new DisplayBox(0, 0, Side, Side), 0.0);

                using (var bitmap = new SKBitmap(Side, Side, SKColorType.Bgra8888, SKAlphaType.Premul))
                {
                    using (var canvas = new SKCanvas(bitmap))
                    using (var renderer = new SkiaCanvasRenderer())
                    {
                        canvas.Clear(SKColors.Black);
                        renderer.RenderHighlight(
                            canvas,
                            document,
                            document.ModelSpace,
                            view,
                            new CanvasOptions { Background = 0, RolloverGlow = glow },
                            new[] { handle },
                            true
                        );
                    }

                    int lit = 0;

                    for (int row = 44; row <= 54; row++)
                    {
                        for (int column = 45; column <= 55; column++)
                        {
                            SKColor c = bitmap.GetPixel(column, row);
                            lit += c.Red + c.Green + c.Blue > 6 ? 1 : 0;
                        }
                    }

                    return lit;
                }
            }

            int plain = Count(false);
            int glowing = Count(true);

            Assert.InRange(plain, 2, 9);
            Assert.True(glowing > plain + 8, plain + " without the halo, " + glowing + " with it");
        }

        // As before the point was one pixel: a disc 3 across, its edge smoothed, in 9 pixels.
        [Fact]
        public void APreviewOfAPlotKeepsItsDisc()
        {
            CadDocument document = Red(0, Point);
            var options = new CanvasOptions { PlotPreview = CadPlotStyleResolver.Create(document, (string)null) };

            Assert.Equal(9, Ink(document, options).Count);
        }

        [Theory]
        [InlineData("LINE")]
        [InlineData("CIRCLE")]
        public void ALineOrACircleOfNoSizeStaysOnePixel(string kind) =>
            OnePixel(
                Red(0, database =>
                    kind == "LINE"
                        ? (DxfEntity)new DxfLine(new GeoPoint3(50.5, 50.5, 0), new GeoPoint3(50.5, 50.5, 0))
                        : new DxfCircle(new GeoPoint3(50.5, 50.5, 0), GeoVector3.ZAxis, 0.0)
                )
            );

        // The dots of a linetype and of a hatch pattern stay as they were, a pixel's worth each: nowhere four in a row (a dot of a
        // hatch is a pixel stroked, up to three across).
        [Theory]
        [InlineData("LINETYPE")]
        [InlineData("HATCH")]
        public void TheDotsOfAPatternStayAsSmallAsTheyWere(string kind)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "dots.dxf");

            if (kind == "LINETYPE")
            {
                var dotted = new DxfLinetypeTableRecord { Name = "DOTTED", PatternLength = 8 };
                dotted.NumDashes = 2;
                dotted.SetDashLengthAt(0, 0);
                dotted.SetDashLengthAt(1, -8);
                document.Database.LinetypeTable.Add(dotted);
                var line = new DxfLine(new GeoPoint3(10.5, 50.5, 0), new GeoPoint3(90.5, 50.5, 0));
                document.Database.ModelSpace.AppendEntity(line);
                line.Linetype = "DOTTED";
                line.ColorIndex = 1;
            }
            else
            {
                CadCommandSession session = Session(document);
                Run(session, "REC", P(10, 10), P(90, 90));
                Run(session, "-HATCH", "Properties", "DOTS", "20", "0", "Select", "Last", Enter, Enter);
                Assert.Single(All<DxfHatch>(document.ModelSpace)).ColorIndex = 1;
            }

            var view = new CadView(Side, Side);
            view.ZoomTo(new DisplayBox(0, 0, Side, Side), 0.0);

            using (var bitmap = new SKBitmap(Side, Side, SKColorType.Bgra8888, SKAlphaType.Premul))
            {
                using (var canvas = new SKCanvas(bitmap))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    renderer.Render(canvas, document, document.ModelSpace, view, new CanvasOptions { Background = 0 });
                }

                // Red alone: the rectangle round the hatch is white.
                bool Lit(int column, int row)
                {
                    SKColor c = bitmap.GetPixel(column, row);
                    return c.Red > 100 && c.Green < 60;
                }

                int dots = 0;

                for (int row = 15; row < 85; row++)
                {
                    for (int column = 15; column < 85; column++)
                    {
                        if (Lit(column, row))
                        {
                            dots++;
                            Assert.False(
                                (Lit(column + 1, row) && Lit(column + 2, row) && Lit(column + 3, row))
                                    || (Lit(column, row + 1) && Lit(column, row + 2) && Lit(column, row + 3)),
                                column + ", " + row
                            );
                        }
                    }
                }

                Assert.True(dots >= 5, dots + " dots");
            }
        }

        // AutoCAD 2021 shows this one as a pixel too; it is no POINT and keeps its disc.
        [Fact]
        public void AnXlineSeenEndOnKeepsItsDisc()
        {
            CadDocument document = Red(0, database => new DxfXline
            {
                BasePoint = new GeoPoint3(50.5, 50.5, 0),
                UnitDir = new GeoVector3(0, 0, 1),
            });

            Assert.Equal(9, Ink(document).Count);
        }
    }

    /// <summary>A picture of <see cref="CadRender"/> keeps the disc of a point; alone, since a picture sets the measure of letters.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class PointDotRenderedPictureTests
    {
        [Fact]
        public void APictureKeepsTheDisc()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfDBPoint(new GeoPoint3(50.5, 50.5, 0)) { ColorIndex = 1 });
            CadDocument document = CadDocument.From(database, "dot.dxf");
            Func<string, bool, bool, string, double> measure = CadTrueTypeFonts.MeasureWidth;
            CadRenderImage image;

            try
            {
                image = CadRender.Draw(
                    document,
                    new CadRenderOptions
                    {
                        Width = 100,
                        Height = 100,
                        Box = new DisplayBox(0, 0, 100, 100),
                        Background = 0,
                    }
                );
            }
            finally
            {
                CadTrueTypeFonts.MeasureWidth = measure;
            }

            int lit = 0;

            for (int i = 0; i < image.Rgb.Length; i += 3)
            {
                lit += image.Rgb[i] > 30 ? 1 : 0;
            }

            Assert.Equal(9, lit);
        }
    }
}
