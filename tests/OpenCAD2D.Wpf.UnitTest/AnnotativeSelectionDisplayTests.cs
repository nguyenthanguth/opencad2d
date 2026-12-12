using System;
using System.Linq;
using System.Runtime.CompilerServices;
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

        [Fact]
        public void SelectionAnnoDisplay_CachesAlternateScalesAcrossRepaints_AndInvalidatesOnChange()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");
            DxfDatabase db = document.Database;
            db.Cannoscale = "1:50";

            var block = new DxfBlockTableRecord { Name = "SEL_CACHE_BLK" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            block.Annotative = DxfAnnotativeStates.True;

            var insert1 = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            var insert2 = new DxfBlockReference(new GeoPoint3(0, 200, 0), block);
            db.ModelSpace.AppendEntity(insert1);
            db.ModelSpace.AppendEntity(insert2);
            DxfObjectContextCollection scales = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            insert1.AddContext(scales.GetContext("1:50"));
            insert1.AddContext(scales.GetContext("1:100"));
            insert2.AddContext(scales.GetContext("1:50"));
            insert2.AddContext(scales.GetContext("1:100"));

            var view = new CadView(400, 200);
            view.ZoomTo(new DisplayBox(-50, -100, 1100, 350));
            var options = new CanvasOptions { Background = 0x000000, Selected = new[] { insert1.Handle } };

            using (var renderer = new SkiaCanvasRenderer())
            using (var bmp = new SKBitmap(400, 200, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bmp))
            {
                document.SelectionAnnoDisplay = 1;

                // Two consecutive repaints with the same selection build alternate scales only once.
                renderer.Render(canvas, document, document.ModelSpace, view, options);
                Assert.Equal(1, renderer.AlternateScaleBuildCount);

                renderer.Render(canvas, document, document.ModelSpace, view, options);
                Assert.Equal(1, renderer.AlternateScaleBuildCount);

                // Highlight overlay repaint with the same selection also reuses the cached items.
                renderer.RenderHighlight(canvas, document, document.ModelSpace, view, options, options.Selected, false);
                Assert.Equal(1, renderer.AlternateScaleBuildCount);

                // Changing the current scale invalidates and rebuilds once.
                db.Cannoscale = "1:100";
                renderer.Render(canvas, document, document.ModelSpace, view, options);
                Assert.Equal(2, renderer.AlternateScaleBuildCount);

                // Changing selection via CadDocument.Selection uses Selection.Version on hits and rebuilds once.
                document.Selection.Set(new[] { insert1.Handle, insert2.Handle });
                options.Selected = document.Selection.Handles;
                renderer.Render(canvas, document, document.ModelSpace, view, options);
                Assert.Equal(3, renderer.AlternateScaleBuildCount);

                renderer.Render(canvas, document, document.ModelSpace, view, options);
                Assert.Equal(3, renderer.AlternateScaleBuildCount);

                // Same selection in a different order (separate array) still hits the cache.
                options.Selected = new[] { insert2.Handle, insert1.Handle };
                renderer.Render(canvas, document, document.ModelSpace, view, options);
                Assert.Equal(3, renderer.AlternateScaleBuildCount);

                // Mutating Selection invalidates via Version even though Selected is the same Handles collection.
                document.Selection.Remove(new[] { insert2.Handle });
                options.Selected = document.Selection.Handles;
                renderer.Render(canvas, document, document.ModelSpace, view, options);
                Assert.Equal(4, renderer.AlternateScaleBuildCount);

                // Switching to another drawing invalidates and rebuilds once.
                CadDocument other = CadDocument.From(CadTemplate.CreateMetric(), "other.dxf");
                other.Database.Cannoscale = "1:50";
                var otherBlock = new DxfBlockTableRecord { Name = "SEL_CACHE_OTHER" };
                other.Database.BlockTable.Add(otherBlock);
                otherBlock.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
                otherBlock.Annotative = DxfAnnotativeStates.True;
                var otherInsert = new DxfBlockReference(new GeoPoint3(0, 0, 0), otherBlock);
                other.Database.ModelSpace.AppendEntity(otherInsert);
                DxfObjectContextCollection otherScales = other.Database.ObjectContextManager.GetContextCollection(
                    "ACDB_ANNOTATIONSCALES"
                );
                otherInsert.AddContext(otherScales.GetContext("1:50"));
                otherInsert.AddContext(otherScales.GetContext("1:100"));

                options.Selected = new[] { otherInsert.Handle };
                renderer.Render(canvas, other, other.ModelSpace, view, options);
                Assert.Equal(5, renderer.AlternateScaleBuildCount);
                renderer.Render(canvas, other, other.ModelSpace, view, options);
                Assert.Equal(5, renderer.AlternateScaleBuildCount);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference<CadDocument> RenderTemporaryAnnotativeDocument(
            SkiaCanvasRenderer renderer,
            SKCanvas canvas,
            CadView view
        )
        {
            CadDocument temp = CadDocument.From(CadTemplate.CreateMetric(), "temp-closed.dxf");
            DxfDatabase db = temp.Database;
            db.Cannoscale = "1:50";

            var block = new DxfBlockTableRecord { Name = "TEMP_ANNO_BLK" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            block.Annotative = DxfAnnotativeStates.True;

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            DxfObjectContextCollection scales = db.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            insert.AddContext(scales.GetContext("1:50"));
            insert.AddContext(scales.GetContext("1:100"));

            temp.Selection.Set(new[] { insert.Handle });
            temp.SelectionAnnoDisplay = 1;
            var options = new CanvasOptions { Background = 0x000000, Selected = temp.Selection.Handles };
            renderer.Render(canvas, temp, temp.ModelSpace, view, options);
            return new WeakReference<CadDocument>(temp);
        }

        [Fact]
        public void Round3_Finding2_AlternateScaleCache_DoesNotKeepClosedDocumentAlive()
        {
            var view = new CadView(400, 200);
            view.ZoomTo(new DisplayBox(-50, -100, 1100, 100));

            using (var renderer = new SkiaCanvasRenderer())
            using (var bmp = new SKBitmap(400, 200, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bmp))
            {
                WeakReference<CadDocument> weakDoc = RenderTemporaryAnnotativeDocument(renderer, canvas, view);

                // Render a different document with no selection (simulating closing the previous drawing tab).
                CadDocument other = CadDocument.From(CadTemplate.CreateMetric(), "other-empty.dxf");
                renderer.Render(canvas, other, other.ModelSpace, view, new CanvasOptions { Background = 0x000000 });

                for (int i = 0; i < 4; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }

                Assert.False(
                    weakDoc.TryGetTarget(out _),
                    "Alternate-scale cache kept the closed CadDocument alive after switching to another document."
                );
            }
        }
    }
}
