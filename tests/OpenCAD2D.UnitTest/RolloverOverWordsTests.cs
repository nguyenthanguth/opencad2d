using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the cursor is on leaves the words drawn over it as they are: a solid, a solid hatch or a gradient under the
    /// cursor is ringed, not filled again over the drawing, and a wipeout is ringed at the width of a line.
    /// </summary>
    public sealed class RolloverOverWordsTests
    {
        private const int Wide = 200;
        private const int High = 100;

        private static (SKColor[,] Scene, SKColor[,] Hovered) Drawn(
            System.Func<DxfDatabase, DxfEntity> under,
            bool glow = true
        )
        {
            var db = new DxfDatabase("AC1032");
            DxfEntity area = under(db);
            db.ModelSpace.AppendEntity(area);
            db.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = "MMMMMM",
                    Position = new GeoPoint3(25, 40, 0),
                    Height = 20,
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                }
            );
            CadDocument document = CadDocument.From(db);
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            var view = new CadView(Wide, High);
            view.ZoomTo(new DisplayBox(0, 0, 200, 100), 0.0);
            var options = new CanvasOptions { Background = 0x000000, RolloverGlow = glow };

            using (var bitmap = new SKBitmap(Wide, High))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.Render(canvas, document, document.ModelSpace, view, options);
                canvas.Flush();
                SKColor[,] scene = Pixels(bitmap);
                renderer.RenderHighlight(
                    canvas,
                    document,
                    document.ModelSpace,
                    view,
                    options,
                    new[] { area.Handle },
                    true
                );
                canvas.Flush();
                return (scene, Pixels(bitmap));
            }
        }

        private static SKColor[,] Pixels(SKBitmap bitmap)
        {
            var pixels = new SKColor[Wide, High];

            for (int x = 0; x < Wide; x++)
            {
                for (int y = 0; y < High; y++)
                {
                    pixels[x, y] = bitmap.GetPixel(x, y);
                }
            }

            return pixels;
        }

        private static DxfColor Red => DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);

        private static DxfEntity Solid(DxfDatabase db) =>
            new DxfSolid(
                new GeoPoint3(10, 20, 0),
                new GeoPoint3(190, 20, 0),
                new GeoPoint3(10, 80, 0),
                new GeoPoint3(190, 80, 0)
            )
            {
                Color = Red,
            };

        // The words are green: every pixel of them well inside the area stays as it was.
        private static void WordsStay(SKColor[,] scene, SKColor[,] hovered)
        {
            int letters = 0;

            for (int x = 20; x < 180; x++)
            {
                for (int y = 28; y < 72; y++)
                {
                    if (scene[x, y].Green > 200 && scene[x, y].Red < 80)
                    {
                        letters++;
                    }

                    Assert.True(scene[x, y] == hovered[x, y], x + "," + y + ": " + scene[x, y] + " " + hovered[x, y]);
                }
            }

            Assert.True(letters > 20, "no words in the scene: " + letters);
        }

        [Fact]
        public void ASolidUnderTheCursorIsRingedAndItsWordsStay()
        {
            (SKColor[,] scene, SKColor[,] hovered) = Drawn(Solid);

            WordsStay(scene, hovered);
            // The glow outside its lower edge (y 80 is the drawing's y 20), and the edge lifted.
            Assert.NotEqual(scene[100, 82], hovered[100, 82]);
            Assert.NotEqual(scene[100, 80], hovered[100, 80]);
        }

        [Fact]
        public void ASolidHatchAndAGradientKeepTheirWordsToo()
        {
            DxfEntity Hatch(DxfDatabase db, bool gradient)
            {
                var hatch = new DxfHatch();
                hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
                hatch.AppendLoop(
                    DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline,
                    new[]
                    {
                        new GeoPoint2(10, 20),
                        new GeoPoint2(190, 20),
                        new GeoPoint2(190, 80),
                        new GeoPoint2(10, 80),
                    },
                    new[] { 0.0, 0.0, 0.0, 0.0 }
                );
                hatch.Color = Red;

                if (gradient)
                {
                    hatch.SetGradient(DxfGradientPatternType.PreDefinedGradient, "LINEAR");
                }

                return hatch;
            }

            (SKColor[,] scene, SKColor[,] hovered) = Drawn(db => Hatch(db, false));
            WordsStay(scene, hovered);
            (scene, hovered) = Drawn(db => Hatch(db, true));
            WordsStay(scene, hovered);
        }

        [Fact]
        public void ASolidThatFillsTheViewIsStillSeenUnderTheCursor()
        {
            // No edge of it is in the view, so no ring is: it is washed with the hover's colour at half strength.
            (SKColor[,] scene, SKColor[,] hovered) = Drawn(db => new DxfSolid(
                new GeoPoint3(-100, -100, 0),
                new GeoPoint3(300, -100, 0),
                new GeoPoint3(-100, 200, 0),
                new GeoPoint3(300, 200, 0)
            )
            {
                Color = Red,
            });

            Assert.NotEqual(scene[5, 5], hovered[5, 5]);
            int words = 0;

            for (int x = 20; x < 180; x++)
            {
                for (int y = 28; y < 72; y++)
                {
                    if (scene[x, y].Green > 200)
                    {
                        words++;
                        Assert.True(hovered[x, y].Green > hovered[5, 5].Green + 60, x + "," + y + ": " + hovered[x, y]);
                    }
                }
            }

            Assert.True(words > 20, "no words in the scene: " + words);
        }

        [Fact]
        public void AWipeoutIsRingedAtTheWidthOfALine()
        {
            (SKColor[,] scene, SKColor[,] hovered) = Drawn(db =>
            {
                var wipeout = new DxfWipeout();
                wipeout.SetFrom(
                    new[]
                    {
                        new GeoPoint2(10, 20),
                        new GeoPoint2(190, 20),
                        new GeoPoint2(190, 80),
                        new GeoPoint2(10, 80),
                        new GeoPoint2(10, 20),
                    },
                    GeoVector3.ZAxis
                );
                return wipeout;
            });
            (SKColor[,] _, SKColor[,] line) = Drawn(db =>
            {
                var square = new DxfPolyline { Closed = true };
                square.AddVertexAt(0, new GeoPoint2(10, 20), 0, 0, 0);
                square.AddVertexAt(1, new GeoPoint2(190, 20), 0, 0, 0);
                square.AddVertexAt(2, new GeoPoint2(190, 80), 0, 0, 0);
                square.AddVertexAt(3, new GeoPoint2(10, 80), 0, 0, 0);
                return square;
            });

            // Across the lower edge, the wipeout's frame and ring look as a rectangle of lines under the cursor does.
            for (int y = 72; y < 92; y++)
            {
                Assert.InRange(hovered[100, y].Red - line[100, y].Red, -6, 6);
            }
        }
    }
}
