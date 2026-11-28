using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The boundary finder looking at what the view shows: an object with any part in the view is taken whole, as AutoCAD takes the objects it shows.</summary>
    public class BoundaryFinderViewTests
    {
        private static CadDocument LongBox()
        {
            var database = new DxfDatabase("AC1027");
            var box = new DxfPolyline();
            box.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            box.AddVertexAt(1, new GeoPoint2(1000, 0), 0.0, 0.0, 0.0);
            box.AddVertexAt(2, new GeoPoint2(1000, 100), 0.0, 0.0, 0.0);
            box.AddVertexAt(3, new GeoPoint2(0, 100), 0.0, 0.0, 0.0);
            box.Closed = true;
            database.ModelSpace.AppendEntity(box);
            return CadDocument.From(database, "long.dxf");
        }

        [Fact]
        public void AClosedPolylineWhoseFarSideIsOffTheScreen_StillClosesTheAreaRoundThePointPicked()
        {
            CadDocument document = LongBox();
            var view = new DisplayBox(-10, -10, 300, 110);

            var loops = CadBoundaryFinder.Find(document, document.ModelSpace, P(50, 50), Tolerance.Default, view);

            Assert.NotNull(loops);
            Assert.Equal(100000.0, Assert.Single(loops).Area, 6);
        }

        [Fact]
        public void ALineWhollyOffTheScreen_IsLeftOut_WhereTheSameLineShownCloses()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 100, 0)));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(0, 100, 0)));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(0, 0, 0)));
            CadDocument document = CadDocument.From(database, "square.dxf");

            // The view shows the left side and the bottom and top near it; the right side stands off to the right of it.
            var view = new DisplayBox(-10, -10, 50, 110);

            Assert.NotNull(CadBoundaryFinder.Find(document, document.ModelSpace, P(50, 50), Tolerance.Default));
            Assert.Null(CadBoundaryFinder.Find(document, document.ModelSpace, P(50, 50), Tolerance.Default, view));
        }
    }
}
