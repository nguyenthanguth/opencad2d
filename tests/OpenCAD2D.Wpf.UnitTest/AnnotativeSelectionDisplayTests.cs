using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Verifies <c>SELECTIONANNODISPLAY</c> rendering in <see cref="SkiaCanvasRenderer"/>: selecting an annotative entity
    /// with multiple scales draws faded alternate scale representations when <c>SELECTIONANNODISPLAY = 1</c> and omits them
    /// when <c>SELECTIONANNODISPLAY = 0</c>.
    /// </summary>
    public class AnnotativeSelectionDisplayTests
    {
        private static int CountNonBackground(SKBitmap bitmap, SKColor background, int x0, int y0, int x1, int y1)
        {
            int count = 0;

            for (int y = Math.Max(0, y0); y < Math.Min(bitmap.Height, y1); y++)
            {
                for (int x = Math.Max(0, x0); x < Math.Min(bitmap.Width, x1); x++)
                {
                    if (bitmap.GetPixel(x, y) != background)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        [Fact]
        public void SelectionAnnoDisplay_DrawsFadedAlternateScalesWhenOne_AndHidesThemWhenZero()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");
            DxfDatabase db = document.Database;
            db.Cannoscale = "1:50";

            var block = new DxfBlockTableRecord { Name = "SEL_ANNO_BLK" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            block.Annotative = DxfAnnotativeStates.True;

            // At 1:50 the line reaches X = 500; at 1:100 it reaches X = 1000.
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            DxfObjectContextCollection scales = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            insert.AddContext(scales.GetContext("1:50"));
            insert.AddContext(scales.GetContext("1:100"));

            var view = new CadView(400, 200);
            view.ZoomTo(new DisplayBox(-50, -100, 1100, 100));
            var options = new CanvasOptions { Background = 0x000000, Selected = new[] { insert.Handle } };
            var bg = new SKColor(0, 0, 0, 255);

            // Sample strip around X = [650, 950], which is only covered by the 1:100 alternate scale representation.
            int sampleLeft = (int)Math.Floor(view.DrawingToScreen.X(650, 0));
            int sampleRight = (int)Math.Ceiling(view.DrawingToScreen.X(950, 0));

            using (var renderer = new SkiaCanvasRenderer())
            {
                document.SelectionAnnoDisplay = 1;
                int drawnWhenOn;

                using (var bmpOn = new SKBitmap(400, 200, SKColorType.Bgra8888, SKAlphaType.Premul))
                using (var canvasOn = new SKCanvas(bmpOn))
                {
                    renderer.Render(canvasOn, document, document.ModelSpace, view, options);
                    drawnWhenOn = CountNonBackground(bmpOn, bg, sampleLeft, 0, sampleRight, 200);
                }

                document.SelectionAnnoDisplay = 0;
                int drawnWhenOff;

                using (var bmpOff = new SKBitmap(400, 200, SKColorType.Bgra8888, SKAlphaType.Premul))
                using (var canvasOff = new SKCanvas(bmpOff))
                {
                    renderer.Render(canvasOff, document, document.ModelSpace, view, options);
                    drawnWhenOff = CountNonBackground(bmpOff, bg, sampleLeft, 0, sampleRight, 200);
                }

                Assert.True(
                    drawnWhenOn > 0,
                    "Expected faded 1:100 alternate representation when SELECTIONANNODISPLAY=1."
                );
                Assert.Equal(0, drawnWhenOff);
            }
        }
    }
}
