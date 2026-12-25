using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A justified TEXT stands where AutoCAD 2021 stands it: bottom is its font's descent below the baseline, and Middle the
    /// middle of the ink of its words. Each number is AutoCAD's EXTMIN and EXTMAX of one text 10 high held at (100, 100),
    /// read in its console; "Hgpx" of arial.ttf held by Bottom left has its baseline at 102.96, so that the cell reaches from
    /// 100 to 115.61.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)] // Sets the canvas's measure, which other tests read as none.
    public sealed class TextAlignmentExtentsTests : IDisposable
    {
        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;

        private readonly Func<string, bool, bool, double> _em = CadTextInk.CanvasEm;

        public void Dispose()
        {
            CadTrueTypeFonts.MeasureWidth = _measure;
            CadTextInk.CanvasEm = _em;
        }

        [InstalledFontTheory("Arial", "Calibri")]
        [InlineData("arial.ttf", "Hgpx", 0, 0, 100.0, 97.04, 132.61, 112.65)]
        [InlineData("arial.ttf", "Hgpx", 0, 1, 100.0, 100.0, 132.62, 115.62)]
        [InlineData("arial.ttf", "Hgpx", 0, 2, 100.0, 92.03, 132.62, 107.65)]
        [InlineData("arial.ttf", "Hgpx", 0, 3, 100.0, 87.04, 132.62, 102.65)]
        [InlineData("arial.ttf", "Hgpx", 1, 1, 83.69, 100.0, 116.31, 115.62)]
        [InlineData("arial.ttf", "Hgpx", 4, 0, 83.69, 93.50, 116.31, 109.12)]
        [InlineData("arial.ttf", "HHH", 4, 0, 84.86, 92.03, 115.13, 107.65)]
        [InlineData("arial.ttf", "ooo", 4, 0, 88.34, 93.42, 111.66, 109.03)]
        [InlineData("calibri.ttf", "Hgpx", 0, 1, 100.0, 100.0, 132.33, 119.23)]
        [InlineData("calibri.ttf", "Hgpx", 4, 0, 83.83, 92.17, 116.17, 111.40)]
        public void AJustifiedText_HasTheExtentsOfAutoCad(
            string font,
            string words,
            int horizontal,
            int vertical,
            double minX,
            double minY,
            double maxX,
            double maxY
        )
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Under test", FileName = font });
            var text = new DxfDBText
            {
                Position = new GeoPoint3(100, 100, 0),
                Height = 10.0,
                TextString = words,
            };
            database.ModelSpace.AppendEntity(text);
            text.TextStyleName = "Under test";
            text.HorizontalMode = (DxfTextHorizontalMode)horizontal;
            text.VerticalMode = (DxfTextVerticalMode)vertical;

            if (horizontal != 0 || vertical != 0)
            {
                text.AlignmentPoint = new GeoPoint3(100, 100, 0);
            }

            CadDocument document = CadDocument.From(database, "justify.dxf");
            CadRender.Prepare(document);
            document.Regen();

            DisplayBox box = document.GetDisplay(document.ModelSpace).ExtentsBounds;

            Assert.InRange(box.MinX, minX - 0.02, minX + 0.02);
            Assert.InRange(box.MinY, minY - 0.02, minY + 0.02);
            Assert.InRange(box.MaxX, maxX - 0.02, maxX + 0.02);
            Assert.InRange(box.MaxY, maxY - 0.02, maxY + 0.02);
        }

        /// <summary>A TEXT on a tilted plane is seen as AutoCAD's EXTMIN and EXTMAX hold it: entmake at (100, 50, 5) in the
        /// plane, turned by <paramref name="degrees"/>.</summary>
        [InstalledFontTheory("Arial")]
        [InlineData("arial.ttf", 0.6, 0.0, 0.8, 0.0, -47.12, 100.0, -34.63, 132.61)]
        [InlineData("arial.ttf", 0.0, 0.6, 0.8, 0.0, -132.62, -47.12, -99.99, -34.63)]
        [InlineData("arial.ttf", 0.3, 0.4, 0.866, 0.0, -137.15, 18.59, -102.93, 48.99)]
        [InlineData("arial.ttf", 0.3, 0.4, 0.866, 30.0, -136.19, 15.97, -104.33, 35.68)]
        [InlineData("arial.ttf", 0.6, 0.0, -0.8, 0.0, 40.63, 100.0, 53.12, 132.61)]
        public void ATextOnATiltedPlane_HasTheExtentsOfAutoCad(
            string font,
            double nx,
            double ny,
            double nz,
            double degrees,
            double minX,
            double minY,
            double maxX,
            double maxY
        )
        {
            double length = Math.Sqrt((nx * nx) + (ny * ny) + (nz * nz));
            var n = new GeoVector3(nx / length, ny / length, nz / length);

            // AutoCAD's arbitrary axis: the plane's X is Z crossed with the normal, away from the Z axis.
            double across = Math.Sqrt((n.X * n.X) + (n.Y * n.Y));
            var x = new GeoVector3(-n.Y / across, n.X / across, 0.0);
            var y = new GeoVector3((n.Y * x.Z) - (n.Z * x.Y), (n.Z * x.X) - (n.X * x.Z), (n.X * x.Y) - (n.Y * x.X));
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Under test", FileName = font });
            var text = new DxfDBText
            {
                Normal = n,
                Height = 10.0,
                TextString = "Hgpx",
                Rotation = degrees * Math.PI / 180.0,
            };
            text.Position = new GeoPoint3(
                (100.0 * x.X) + (50.0 * y.X) + (5.0 * n.X),
                (100.0 * x.Y) + (50.0 * y.Y) + (5.0 * n.Y),
                (100.0 * x.Z) + (50.0 * y.Z) + (5.0 * n.Z)
            );
            database.ModelSpace.AppendEntity(text);
            text.TextStyleName = "Under test";
            CadDocument document = CadDocument.From(database, "tilted.dxf");
            CadRender.Prepare(document);
            document.Regen();

            DisplayBox box = document.GetDisplay(document.ModelSpace).ExtentsBounds;

            Assert.InRange(box.MinX, minX - 0.05, minX + 0.05);
            Assert.InRange(box.MinY, minY - 0.05, minY + 0.05);
            Assert.InRange(box.MaxX, maxX - 0.05, maxX + 0.05);
            Assert.InRange(box.MaxY, maxY - 0.05, maxY + 0.05);
        }
    }
}
