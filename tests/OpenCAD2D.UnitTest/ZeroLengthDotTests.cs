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
    /// A LINE of no length, a polyline of equal vertices or of one and a circle of no size are a dot, as AutoCAD 2021 shows
    /// them (measured in accoreconsole): one pixel on the screen and the lineweight's dot in a plot, picked by a window, taken
    /// by END (a circle by CEN) and counted in the extents.
    /// </summary>
    public class ZeroLengthDotTests
    {
        private static CadDocument Drawing(string kind)
        {
            var db = new DxfDatabase("AC1032");
            var at = new GeoPoint3(100, 50, 0);
            DxfEntity entity;

            if (kind == "line")
            {
                entity = new DxfLine(at, at);
            }
            else if (kind == "circle")
            {
                entity = new DxfCircle(at, new GeoVector3(0, 0, 1), 1E-12);
            }
            else
            {
                var polyline = new DxfPolyline();
                polyline.AddVertexAt(0, new GeoPoint2(100, 50), 0, 0, 0);

                if (kind == "polyline of two")
                {
                    polyline.AddVertexAt(1, new GeoPoint2(100, 50), 0, 0, 0);
                }

                entity = polyline;
            }

            entity.LineWeight = DxfLineWeight.LineWeight100;
            db.ModelSpace.AppendEntity(entity);
            return CadDocument.From(db, "dot.dxf");
        }

        [Theory]
        [InlineData("line")]
        [InlineData("polyline of one")]
        [InlineData("polyline of two")]
        [InlineData("circle")]
        public void ADotIsShownCountedInTheExtentsAndSelectedByAWindow(string kind)
        {
            CadDocument document = Drawing(kind);
            CadCommandSession session = Session(document);

            DisplayItem2 item = Assert.Single(document.GetDisplay(document.ModelSpace).Items);
            DisplayBox extents = document.GetDisplay(document.ModelSpace).ExtentsBounds;
            Assert.Equal(100.0, extents.MinX, 6);
            Assert.Equal(100.0, extents.MaxX, 6);
            Assert.Equal(50.0, extents.MinY, 6);
            Assert.Equal(50.0, extents.MaxY, 6);
            Assert.True(item.DistanceTo(100, 50) < 1E-6);

            Run(session, "ERASE", "W", P(95, 45), P(105, 55), Enter);

            Assert.Empty(document.GetDisplay(document.ModelSpace).Items);
            Assert.True(document.Undo());
            Assert.Single(document.GetDisplay(document.ModelSpace).Items);
        }

        [Theory]
        [InlineData("line", CadSnapModes.Endpoint, CadSnapKind.Endpoint)]
        [InlineData("line", CadSnapModes.Midpoint, CadSnapKind.Midpoint)]
        [InlineData("line", CadSnapModes.Nearest, CadSnapKind.Nearest)]
        [InlineData("polyline of one", CadSnapModes.Endpoint, CadSnapKind.Endpoint)]
        [InlineData("polyline of two", CadSnapModes.Endpoint, CadSnapKind.Endpoint)]
        [InlineData("circle", CadSnapModes.Center, CadSnapKind.Center)]
        [InlineData("circle", CadSnapModes.Quadrant, CadSnapKind.Quadrant)]
        public void ADotIsSnappedTo(string kind, CadSnapModes mode, CadSnapKind found)
        {
            CadDocument document = Drawing(kind);
            var snap = new ObjectSnap(Tight) { Modes = mode };

            CadSnapResult result = snap.Snap(document.GetPickIndex(document.ModelSpace), P(100.3, 50.2), 1.0);

            Assert.Equal(found, result.Kind);
            Assert.Equal(100.0, result.Point.X, 6);
            Assert.Equal(50.0, result.Point.Y, 6);
        }

        [Theory]
        [InlineData("line")]
        [InlineData("polyline of one")]
        [InlineData("polyline of two")]
        [InlineData("circle")]
        public void ADotIsPlottedAsWideAsItsLineweight(string kind)
        {
            CadDocument document = Drawing(kind);

            // 1 mm wide at 10 pixels a millimetre: some 80 pixels round the point.
            int inked = InkedPixels(document);

            Assert.InRange(inked, 40, 130);
        }

        // The dark pixels of a plot 1:1 of the window 90,40 to 110,60 at 10 pixels a millimetre.
        private static int InkedPixels(CadDocument document)
        {
            const double PerMillimetre = 10.0;
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(90, 40, 110, 60),
                FitToPaper = false,
                PaperUnits = 1,
                DrawingUnits = 1,
                PlotLineweights = true,
            };
            CadPlotPage page = CadPlotPage.Compute(document, document.ModelSpace, settings, DisplayBox.Empty);
            int height = (int)Math.Ceiling(page.SheetHeight * PerMillimetre);

            using (var bitmap = new SKBitmap((int)Math.Ceiling(page.SheetWidth * PerMillimetre), height))
            {
                using (var canvas = new SKCanvas(bitmap))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    canvas.Clear(SKColors.White);
                    renderer.RenderPlot(
                        canvas,
                        document,
                        document.ModelSpace,
                        page,
                        settings,
                        new Affine2(PerMillimetre, 0.0, 0.0, -PerMillimetre, 0.0, height)
                    );
                }

                int inked = 0;

                for (int j = 0; j < bitmap.Height; j++)
                {
                    for (int i = 0; i < bitmap.Width; i++)
                    {
                        if (bitmap.GetPixel(i, j).Red < 128)
                        {
                            inked++;
                        }
                    }
                }

                return inked;
            }
        }
    }
}
