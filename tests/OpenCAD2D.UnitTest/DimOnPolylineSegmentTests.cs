using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// DIM on the segment of a polyline under the pick, as AutoCAD 2021 does it: a straight segment dimensions like a line (a
    /// linear dimension, an aligned one beside a slanting segment, an angle with a second segment or line), an arc segment like
    /// an arc (its radius). The numbers are those of AutoCAD 2021's window (hover and click on a RECTANG, a PLINE and an arc
    /// segment), the ties those of the dimension's association written back.
    /// </summary>
    public class DimOnPolylineSegmentTests
    {
        private static void AssertTie(
            DxfOsnapPointRef reference,
            int index,
            DxfOsnapType type,
            string handle,
            int marker,
            double parameter
        )
        {
            Assert.Equal(index, reference.PointIndex);
            Assert.Equal(type, reference.OsnapType);
            Assert.Equal(handle, reference.ObjectHandle);
            Assert.Equal(marker, reference.GsMarker);
            Assert.Equal(parameter, reference.NearParameter, 5);
        }

        [Fact]
        public void ADimClickOnAnEdgeOfARectangle_MakesTheLinearDimensionOfThatEdge_TiedToItsMarker()
        {
            // AutoCAD 2021: RECTANG 0,0 100,50, DIM, click on the top edge (50, 50), then (50, 80): one linear dimension of 100,
            // its origins (100, 50) then (0, 50) (the edge's start and end), its line at 80, tied to marker 3 of the polyline.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "RECTANG", P(0, 0), P(100, 50));
            string rectangle = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;

            Run(session, "DIM", P(50, 50), P(50, 80), Enter);

            var dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(100.0, dimension.Measurement, 6);
            Near(new GeoPoint3(100, 50, 0), dimension.XLine1Point);
            Near(new GeoPoint3(0, 50, 0), dimension.XLine2Point);
            Assert.Equal(80.0, dimension.DimLinePoint.Y, 6);
            AssertTie(dimension.DimAssoc.PointReferences[0], 0, DxfOsnapType.StartPoint, rectangle, 3, 0.0);
            AssertTie(dimension.DimAssoc.PointReferences[1], 1, DxfOsnapType.Endpoint, rectangle, 3, 1.0);
        }

        [Fact]
        public void ADimClickOnTheClosingEdgeOfARectangle_MakesTheDimensionOfThatEdge()
        {
            // The last (closing) edge of the rectangle is segment 4: from (0, 50) down to (0, 0).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "RECTANG", P(0, 0), P(100, 50));
            string rectangle = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;

            Run(session, "DIM", P(0, 25), P(-30, 25), Enter);

            var dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(50.0, dimension.Measurement, 6);
            Near(new GeoPoint3(0, 50, 0), dimension.XLine1Point);
            Near(new GeoPoint3(0, 0, 0), dimension.XLine2Point);
            Assert.Equal(4, dimension.DimAssoc.PointReferences[0].GsMarker);
            Assert.Equal(rectangle, dimension.DimAssoc.PointReferences[1].ObjectHandle);
        }

        [Fact]
        public void ADimClickBesideASlantingSegmentOfAPolyline_MakesTheAlignedDimensionOfThatSegment()
        {
            // AutoCAD 2021: PLINE 0,80 60,110, DIM, click (30, 95), then (30, 105) beside it: an aligned dimension (type 33) of
            // 67.082 from (0, 80) to (60, 110).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINE", P(0, 80), P(60, 110), Enter);
            string polyline = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;

            Run(session, "DIM", P(30, 95), P(30, 105), Enter);

            var dimension = Assert.Single(All<DxfAlignedDimension>(document.ModelSpace));
            Assert.Equal(System.Math.Sqrt(60 * 60 + 30 * 30), dimension.Measurement, 6);
            Near(new GeoPoint3(0, 80, 0), dimension.XLine1Point);
            Near(new GeoPoint3(60, 110, 0), dimension.XLine2Point);
            AssertTie(dimension.DimAssoc.PointReferences[0], 0, DxfOsnapType.StartPoint, polyline, 1, 0.0);
            AssertTie(dimension.DimAssoc.PointReferences[1], 1, DxfOsnapType.Endpoint, polyline, 1, 1.0);
        }

        [Fact]
        public void ADimClickOnAnArcSegmentOfAPolyline_MakesItsRadiusDimension_TiedToItsCenter()
        {
            // AutoCAD 2021: a polyline from (0, 200) to (100, 200), round a half circle to (100, 300), DIM, click on the arc at
            // (150, 250), then a point: a radius dimension of 50 about (100, 250), tied as Center of marker 2 at 4.71239.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINE", P(0, 200), P(100, 200), "A", P(100, 300), Enter);
            string polyline = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;

            Run(session, "DIM", P(150, 250), P(130, 270), Enter);

            var dimension = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            Assert.Equal(50.0, dimension.Measurement, 6);
            Near(new GeoPoint3(100, 250, 0), dimension.Center);
            DxfOsnapPointRef center = Assert.Single(dimension.DimAssoc.PointReferences);
            AssertTie(center, 1, DxfOsnapType.Center, polyline, 2, 4.71239);
        }

        [Fact]
        public void ADimClickOnAClockwiseArcSegmentOfAPolyline_MakesItsRadiusDimension()
        {
            // The same half circle turning the other way, from (100, 200) down to (100, 100): radius 50 about (100, 150).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINE", P(0, 200), P(100, 200), "A", P(100, 100), Enter);
            string polyline = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;

            Run(session, "DIM", P(150, 150), P(130, 170), Enter);

            var dimension = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            Assert.Equal(50.0, dimension.Measurement, 6);
            Near(new GeoPoint3(100, 150, 0), dimension.Center);
            Assert.Equal(polyline, Assert.Single(dimension.DimAssoc.PointReferences).ObjectHandle);
        }

        [Fact]
        public void TheRadiusOfAnArcSegmentDimensionedByDim_FollowsThePolylineWhenItMoves()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINE", P(0, 200), P(100, 200), "A", P(100, 300), Enter);
            string polyline = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;
            Run(session, "DIM", P(150, 250), P(130, 270), Enter);
            document.Selection.Set(new[] { polyline });

            Run(session, "MOVE", P(0, 0), P(10, 5));

            var dimension = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            Near(new GeoPoint3(110, 255, 0), dimension.Center);
        }

        [Fact]
        public void ADimClickOnAnArcSegmentThenTheAngularOption_MakesTheAngleItSpans()
        {
            // The half circle spans 180 degrees; its angle is tied to the polyline's marker 2, its ends and its center.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "PLINE", P(0, 200), P(100, 200), "A", P(100, 300), Enter);
            string polyline = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;

            Run(session, "DIM", P(150, 250), "Angular", P(130, 270), Enter);

            var angle = Assert.Single(All<DxfPoint3AngularDimension>(document.ModelSpace));
            Assert.Equal(System.Math.PI, angle.Measurement, 6);
            Assert.Equal(new[] { 0, 1, 2 }, angle.DimAssoc.PointReferences.Select(r => r.PointIndex));
            Assert.All(angle.DimAssoc.PointReferences, r =>
            {
                Assert.Equal(polyline, r.ObjectHandle);
                Assert.Equal(2, r.GsMarker);
            });
        }

        [Fact]
        public void ADimClickOnASegmentThenOnAnother_MakesTheAngleOfTheTwo_TiedToBothAsAutoCadTiesThem()
        {
            // AutoCAD 2021: RECTANG 0,0 100,50, DIM, the top edge (50, 50), then the right edge (100, 25), then (80, 35): the
            // angle of 90 degrees, its first line the one picked second, (100, 0)-(100, 50), its second the top edge
            // (100, 50)-(0, 50); the four ties of markers 2, 2, 3, 3.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "RECTANG", P(0, 0), P(100, 50));
            string rectangle = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;

            Run(session, "DIM", P(50, 50), P(100, 25), P(80, 35), Enter);

            var angle = Assert.Single(All<DxfLineAngularDimension2>(document.ModelSpace));
            Assert.Equal(System.Math.PI / 2.0, angle.Measurement, 6);
            Near(new GeoPoint3(100, 0, 0), angle.XLine1Start);
            Near(new GeoPoint3(100, 50, 0), angle.XLine1End);
            Near(new GeoPoint3(100, 50, 0), angle.XLine2Start);
            Near(new GeoPoint3(0, 50, 0), angle.XLine2End);
            Assert.Equal(new[] { 2, 2, 3, 3 }, angle.DimAssoc.PointReferences.Select(r => r.GsMarker));
            Assert.All(angle.DimAssoc.PointReferences, r => Assert.Equal(rectangle, r.ObjectHandle));
        }

        [Fact]
        public void ADimClickOnASegmentThenOnALine_MakesTheAngleOfTheTwo()
        {
            // AutoCAD 2021: the bottom edge of a RECTANG 0,0 100,50 (30, 0) and the line (130, 0)-(190, 60) (160, 30), then
            // (150, 12): an angle of 45 degrees, its first line the line (marker 0), its second the edge (marker 1).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "RECTANG", P(0, 0), P(100, 50), "LINE", P(130, 0), P(190, 60), Enter);
            string rectangle = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;

            Run(session, "DIM", P(30, 0), P(160, 30), P(150, 12), Enter);

            var angle = Assert.Single(All<DxfLineAngularDimension2>(document.ModelSpace));
            Assert.Equal(System.Math.PI / 4.0, angle.Measurement, 6);
            Near(new GeoPoint3(130, 0, 0), angle.XLine1Start);
            Near(new GeoPoint3(190, 60, 0), angle.XLine1End);
            Near(new GeoPoint3(0, 0, 0), angle.XLine2Start);
            Near(new GeoPoint3(100, 0, 0), angle.XLine2End);
            Assert.Equal(
                new[] { line, line, rectangle, rectangle },
                angle.DimAssoc.PointReferences.Select(r => r.ObjectHandle)
            );
            Assert.Equal(new[] { 0, 0, 1, 1 }, angle.DimAssoc.PointReferences.Select(r => r.GsMarker));
        }

        [Fact]
        public void ADimClickAwayFromAnyPolylineSide_StillStartsTheTwoOriginDimension()
        {
            // A click in the middle of a rectangle, far from its edges, is the first origin, as a click on empty canvas is.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "RECTANG", P(0, 0), P(100, 50));

            Run(session, "DIM", P(50, 25), P(90, 25), P(70, 60), Enter);

            var dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Near(new GeoPoint3(50, 25, 0), dimension.XLine1Point);
            Near(new GeoPoint3(90, 25, 0), dimension.XLine2Point);
        }
    }
}
