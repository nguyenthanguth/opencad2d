using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the cursor is on is drawn as AutoCAD 2021's window draws it (SELECTIONEFFECT 1; a red line 1 wide on black came
    /// out (243,61,61) with grey of about 81 and 36 beside it): its colour lifted a quarter towards white, its own width,
    /// and a grey glow about 3 pixels wide round it, dark on a light background.
    /// </summary>
    public sealed class RolloverGlowTests
    {
        private static SKColor[] Column(int background, float scale)
        {
            var db = new DxfDatabase("AC1032");
            var line = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0))
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
            };
            db.ModelSpace.AppendEntity(line);
            CadDocument document = CadDocument.From(db);
            var view = new CadView(200, 100);
            view.ZoomTo(new DisplayBox(0, 0.5, 100, 100.5), 0.0);
            var options = new CanvasOptions
            {
                Background = background,
                RolloverGlow = true,
                RolloverScale = scale,
            };

            using (var bitmap = new SKBitmap(200, 100))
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
                    new[] { line.Handle },
                    true
                );
                canvas.Flush();
                var column = new SKColor[100];

                for (int y = 0; y < 100; y++)
                {
                    column[y] = bitmap.GetPixel(100, y);
                }

                return column;
            }
        }

        private static int Core(SKColor[] column)
        {
            int best = 0;

            for (int y = 1; y < column.Length; y++)
            {
                if (column[y].Red - column[y].Green > column[best].Red - column[best].Green)
                {
                    best = y;
                }
            }

            return best;
        }

        [Fact]
        public void ARedLineUnderTheCursorOnBlack_IsLiftedAndGlowsGrey()
        {
            SKColor[] column = Column(0x000000, 1f);
            int core = Core(column);

            Assert.InRange(column[core].Green, 55, 68);

            // Grey beside it, fainter the further out, and nothing 6 pixels away.
            SKColor near = column[core - 2];
            SKColor far = column[core - 3];
            Assert.Equal(near.Red, near.Green);
            Assert.InRange(near.Green, 25, 100);
            Assert.True(far.Green < near.Green, far.Green + " < " + near.Green);
            Assert.Equal(0, column[core - 6].Green);
            Assert.Equal(0, column[core + 6].Green);
        }

        [Fact]
        public void TheGlowIsDarkOnALightBackground()
        {
            SKColor[] column = Column(0xFFFFFF, 1f);
            int core = Core(column);

            Assert.InRange(column[core - 2].Green, 150, 235);
            Assert.Equal(255, column[core - 6].Green);
        }

        [Fact]
        public void TheGlowIsTwiceAsWideAtTwiceTheScale()
        {
            SKColor[] column = Column(0x000000, 2f);
            int core = Core(column);

            Assert.True(column[core - 5].Green > 0, "5 pixels out");
            Assert.Equal(0, column[core - 9].Green);
        }
    }
}
