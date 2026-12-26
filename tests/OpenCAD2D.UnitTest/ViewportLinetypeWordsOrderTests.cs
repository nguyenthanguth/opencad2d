using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of a complex linetype are part of the line that carries them, so what is drawn after the line, a wipeout among it,
    /// covers them too, in a layout viewport as in model space.
    /// </summary>
    public class ViewportLinetypeWordsOrderTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AWipeoutDrawnAfterAGasLineCoversItsWordsInAViewportThatScalesThePattern(bool picture)
        {
            CadDocument document = Par2DashPlacementTests.Document(1.0, "GAS_LINE");
            CadAnnotationScale.EnsureList(document.Database);
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            var line = Par2DashPlacementTests.Line(-200.0, 0.0, 200.0, 0.0);
            line.Linetype = "GAS_LINE";
            line.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            var wipeout = new DxfWipeout();
            wipeout.SetFrom(
                new[]
                {
                    new GeoPoint2(-60, -30),
                    new GeoPoint2(60, -30),
                    new GeoPoint2(60, 30),
                    new GeoPoint2(-60, 30),
                    new GeoPoint2(-60, -30),
                },
                GeoVector3.ZAxis
            );
            var viewport = new DxfViewport();

            document.ApplyEdit("setup", null, s =>
            {
                s.Append(document.ModelSpace, line);
                s.Append(document.ModelSpace, wipeout);
                DxfWipeoutVariables.GetWipeoutVariables(s.Database).ShowFrames = false;

                if (!layout.Block.OfType<DxfViewport>().Any())
                {
                    s.Append(layout, new DxfViewport { Width = 297, Height = 210 });
                }

                viewport.SetDatabaseDefaults(s.Database);
                s.Append(layout, viewport);
                viewport.CenterPoint = new GeoPoint3(150, 100, 0);
                viewport.Width = 200;
                viewport.Height = 80;
                viewport.ViewCenter = new GeoPoint2(0, 0);
                viewport.ViewHeight = 160;
                viewport.On = true;
            });
            Run(Session(document), "TILEMODE", "0");

            if (picture)
            {
                // Of the shapes and the words, only those outside the wipeout may be drawn after it.
                CadVectorPicture drawn = CadVectorPicture.Of(document, layout, null, DisplayBox.Empty);
                int mask = drawn.Items.ToList().FindIndex(i => i is CadVectorFill f && f.Rgb == 0xFFFFFF);
                Assert.True(mask >= 0, "no wipeout in the picture");
                Assert.DoesNotContain(drawn.Items.Skip(mask + 1), i => i.Rgb == 0xFF0000);
                return;
            }

            var view = new CadView(1800, 1200);
            view.ZoomTo(new DisplayBox(0.0, 0.0, 300.0, 200.0), 0.0);

            using var bitmap = new SKBitmap(1800, 1200, SKColorType.Rgba8888, SKAlphaType.Premul);

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.Render(
                    canvas,
                    document,
                    layout,
                    view,
                    new CanvasOptions { Background = 0x000000, Paper = 0x000000 }
                );
            }

            // The wipeout is 120 by 60 in the model, 60 by 30 on the sheet about (150, 100): no red pixel inside it, and red beside it.
            int inside = 0;
            int beside = 0;

            for (double x = 100.0; x <= 200.0; x += 0.25)
            {
                for (double y = 90.0; y <= 110.0; y += 0.25)
                {
                    SKColor c = bitmap.GetPixel(
                        (int)Math.Round(view.DrawingToScreen.X(x, y)),
                        (int)Math.Round(view.DrawingToScreen.Y(x, y))
                    );

                    if (c.Red >= 64 && c.Green < 32 && c.Blue < 32)
                    {
                        if (x > 121.0 && x < 179.0)
                        {
                            inside++;
                        }
                        else if (x < 119.0 || x > 181.0)
                        {
                            beside++;
                        }
                    }
                }
            }

            Assert.True(beside > 0, "the line is not drawn beside the wipeout");
            Assert.Equal(0, inside);
        }
    }
}
