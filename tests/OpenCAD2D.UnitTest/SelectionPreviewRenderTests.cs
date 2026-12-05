using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Canvas hover and selection preview rendering: preview colour tint, +1 device pixel thicker stroke on canvas only,
    /// multi-handle <see cref="CanvasOptions.Preview"/>, and unchanged stroke width in plots and PDF output.
    /// </summary>
    public sealed class SelectionPreviewRenderTests
    {
        private static CadView PixelView()
        {
            var view = new CadView(200, 150);
            view.ZoomTo(new DisplayBox(0, 0, 200, 150), 0.0);
            return view;
        }

        /// <summary>
        /// Effective stroke thickness in device pixels along column <paramref name="x"/>, computed by integrating pixel
        /// coverage relative to the peak stroke intensity (exact for antialiased horizontal lines).
        /// </summary>
        private static double VerticalCoveragePixels(SKBitmap bitmap, int x, int yMin, int yMax)
        {
            int peak = 0;

            for (int y = yMin; y <= yMax; y++)
            {
                SKColor c = bitmap.GetPixel(x, y);
                int maxChannel = Math.Max(c.Red, Math.Max(c.Green, c.Blue));

                if (maxChannel > peak)
                {
                    peak = maxChannel;
                }
            }

            if (peak == 0)
            {
                return 0.0;
            }

            double sum = 0.0;

            for (int y = yMin; y <= yMax; y++)
            {
                SKColor c = bitmap.GetPixel(x, y);
                int maxChannel = Math.Max(c.Red, Math.Max(c.Green, c.Blue));
                sum += (double)maxChannel / peak;
            }

            return sum;
        }

        [Fact]
        public void HoveredAndPreviewedWeightedLine_IsDrawnOneDevicePixelThickerOnCanvas_AndTintedHalfwayToSelection()
        {
            var db = new DxfDatabase("AC1027");
            var line1 = new DxfLine(new GeoPoint3(20, 100, 0), new GeoPoint3(180, 100, 0))
            {
                ColorIndex = 1,
                LineWeight = (DxfLineWeight)100,
            };
            var line2 = new DxfLine(new GeoPoint3(20, 50, 0), new GeoPoint3(180, 50, 0))
            {
                ColorIndex = 1,
                LineWeight = (DxfLineWeight)100,
            };
            db.ModelSpace.AppendEntity(line1);
            db.ModelSpace.AppendEntity(line2);
            CadDocument doc = CadDocument.From(db, "weighted.dxf");

            using (var renderer = new SkiaCanvasRenderer())
            using (var normalBmp = new SKBitmap(200, 150))
            using (var previewBmp = new SKBitmap(200, 150))
            using (var normalCanvas = new SKCanvas(normalBmp))
            using (var previewCanvas = new SKCanvas(previewBmp))
            {
                var normalOpt = new CanvasOptions { ShowLineWeights = true };
                var previewOpt = new CanvasOptions
                {
                    ShowLineWeights = true,
                    Preview = new[] { line1.Handle, line2.Handle },
                };

                renderer.Render(normalCanvas, doc, doc.ModelSpace, PixelView(), normalOpt);
                renderer.Render(previewCanvas, doc, doc.ModelSpace, PixelView(), previewOpt);

                // Drawing y=100 maps to screen y=50; drawing y=50 maps to screen y=100.
                // 1.00 mm at 96 dpi is 3.78 px; preview adds +1.00 device pixel -> 4.78 px.
                double normalWidth1 = VerticalCoveragePixels(normalBmp, 100, 35, 65);
                double previewWidth1 = VerticalCoveragePixels(previewBmp, 100, 35, 65);
                double normalWidth2 = VerticalCoveragePixels(normalBmp, 100, 85, 115);
                double previewWidth2 = VerticalCoveragePixels(previewBmp, 100, 85, 115);

                Assert.InRange(previewWidth1 - normalWidth1, 0.9, 1.1);
                Assert.InRange(previewWidth2 - normalWidth2, 0.9, 1.1);

                // Red (255, 0, 0) mixed halfway with #3D9BFF is (158, 77, 127).
                SKColor tinted = previewBmp.GetPixel(100, 50);
                Assert.InRange(tinted.Red, 154, 162);
                Assert.InRange(tinted.Green, 73, 81);
                Assert.InRange(tinted.Blue, 123, 131);
            }
        }

        [Fact]
        public void PlotAndPdf_IgnorePreviewAndNeverThickenOrTintLines()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(20, 75, 0), new GeoPoint3(180, 75, 0))
            {
                ColorIndex = 1,
                LineWeight = (DxfLineWeight)100,
            };
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "plot-preview.dxf");
            var plotSettings = new CadPlotSettings();
            CadPlotStyleResolver resolver = CadPlotStyleResolver.Create(doc, plotSettings);

            using (var renderer = new SkiaCanvasRenderer())
            using (var plainBmp = new SKBitmap(200, 150))
            using (var previewBmp = new SKBitmap(200, 150))
            using (var plainCanvas = new SKCanvas(plainBmp))
            using (var previewCanvas = new SKCanvas(previewBmp))
            {
                var plainOpt = new CanvasOptions { ShowLineWeights = true, PlotPreview = resolver };
                var withPreviewOpt = new CanvasOptions
                {
                    ShowLineWeights = true,
                    PlotPreview = resolver,
                    Hover = line.Handle,
                    Preview = new[] { line.Handle },
                };

                renderer.Render(plainCanvas, doc, doc.ModelSpace, PixelView(), plainOpt);
                renderer.Render(previewCanvas, doc, doc.ModelSpace, PixelView(), withPreviewOpt);

                Assert.Equal(plainBmp.Bytes, previewBmp.Bytes);
            }

            // PDF output ignores canvas Preview/Hover and succeeds cleanly.
            string pdfPath = Path.Combine(Path.GetTempPath(), "sel-preview-" + Guid.NewGuid().ToString("N") + ".pdf");

            try
            {
                CadPdfWriter.Write(pdfPath, doc, doc.ModelSpace, plotSettings, DisplayBox.Empty);
                Assert.True(new FileInfo(pdfPath).Length > 0);
            }
            finally
            {
                if (File.Exists(pdfPath))
                {
                    File.Delete(pdfPath);
                }
            }
        }
    }
}
