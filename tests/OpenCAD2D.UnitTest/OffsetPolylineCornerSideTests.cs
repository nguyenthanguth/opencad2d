using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// OFFSET of a polyline picked on the side that stands nearest one of its corners (fix3-fb3a, CMD-09). The side is the one
    /// the pick is on seen from the whole polyline, not from the segment that leaves the corner: beside the corner (100, 0) of
    /// the triangle (0, 0), (100, 0), (0, 100) the point (105, -20) is outside it, as it is beside the corner of a square.
    /// The numbers are those of AutoCAD 2021 (accoreconsole, 2026-12-19, OFFSET 10 of each polyline and pick). Millimetres.
    /// </summary>
    public sealed class OffsetPolylineCornerSideTests
    {
        private static CadDocument Triangle(bool closed)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tight;
            Run(session, "PLINE", P(0, 0), P(100, 0), P(0, 100), closed ? "C" : (object)Enter);
            return document;
        }

        private static CadDocument Square()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tight;
            Run(session, "PLINE", P(0, 0), P(100, 0), P(100, 100), P(0, 100), "C");
            return document;
        }

        private static CadDocument LShape()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tight;
            Run(session, "PLINE", P(0, 0), P(100, 0), P(100, 100), Enter);
            return document;
        }

        /// <summary>A light polyline of the points and bulges (x, y, bulge in turn), on the normal given, in a drawing of its own.</summary>
        private static CadDocument Drawn(bool closed, GeoVector3 normal, params double[] xyb)
        {
            CadDocument document = Blank();
            var polyline = new DxfPolyline(xyb.Length / 3) { Closed = closed, Normal = normal };

            for (int i = 0; i < xyb.Length / 3; i++)
            {
                polyline.AddVertexAt(i, new GeoPoint2(xyb[3 * i], xyb[3 * i + 1]), xyb[3 * i + 2], 0.0, 0.0);
            }

            document.Database.ModelSpace.AppendEntity(polyline);
            return document;
        }

        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        /// <summary>The offset of the one polyline by 10, to the side of <paramref name="side"/>, as its vertices.</summary>
        private static List<GeoPoint2> OffsetBy10(CadDocument document, GeoPoint2 side)
        {
            DxfPolyline made = OffsetPolylineBy10(document, side);
            return Enumerable.Range(0, made.NumberOfVertices).Select(i => made.GetPoint2dAt(i)).ToList();
        }

        /// <summary>The polyline OFFSET 10 makes of the one polyline, to the side of <paramref name="side"/>.</summary>
        private static DxfPolyline OffsetPolylineBy10(CadDocument document, GeoPoint2 side)
        {
            DxfPolyline source = All<DxfPolyline>(document.ModelSpace).Single();
            CadCommandSession session = Session(document);
            session.Tolerance = Tight;
            Run(session, "OFFSET", "10", new[] { source.Handle }, side, Enter);
            return All<DxfPolyline>(document.ModelSpace).Single(p => p.Handle != source.Handle);
        }

        private static void Vertices(List<GeoPoint2> made, params double[] xy)
        {
            Assert.Equal(xy.Length / 2, made.Count);

            for (int i = 0; i < made.Count; i++)
            {
                Assert.Equal(xy[2 * i], made[i].X, 4);
                Assert.Equal(xy[2 * i + 1], made[i].Y, 4);
            }
        }

        [Fact]
        public void AClosedTriangle_PickedBesideAnAcuteCorner_OffsetsOutwards()
        {
            Vertices(OffsetBy10(Triangle(true), P(105, -20)), -10, -10, 124.142136, -10, -10, 124.142136);
        }

        [Theory]
        [InlineData(-20, 0)]
        [InlineData(130, -30)]
        [InlineData(103, 103)]
        [InlineData(100, 100)]
        [InlineData(-3, -3)]
        public void AClosedSquare_PickedOutsideNearAVertex_OffsetsOutwards(double x, double y)
        {
            Vertices(OffsetBy10(Square(), P(x, y)), -10, -10, 110, -10, 110, 110, -10, 110);
        }

        [Fact]
        public void AClosedSquare_PickedInside_OffsetsInwards()
        {
            Vertices(OffsetBy10(Square(), P(30, 30)), 10, 10, 90, 10, 90, 90, 10, 90);
        }

        [Theory]
        [InlineData(105, -20)]
        [InlineData(130, 0)]
        [InlineData(103, 5)]
        [InlineData(95, -20)]
        public void AnOpenTriangle_PickedOutsideItsCorner_OffsetsToTheRight(double x, double y)
        {
            Vertices(OffsetBy10(Triangle(false), P(x, y)), 0, -10, 124.142136, -10, 7.071068, 107.071068);
        }

        [Theory]
        [InlineData(130, -30)]
        [InlineData(130, 130)]
        public void AnOpenLShape_PickedOutsideItsCorner_OffsetsToTheRight(double x, double y)
        {
            Vertices(OffsetBy10(LShape(), P(x, y)), 0, -10, 110, -10, 110, 100);
        }

        [Theory]
        [InlineData(-20, 0)]
        [InlineData(103, 103)]
        [InlineData(-3, -3)]
        public void AClockwiseSquare_PickedOutsideNearAVertex_OffsetsOutwards(double x, double y)
        {
            CadDocument document = Drawn(true, Up, 0, 0, 0, 0, 100, 0, 100, 100, 0, 100, 0, 0);

            Vertices(OffsetBy10(document, P(x, y)), -10, -10, -10, 110, 110, 110, 110, -10);
        }

        [Fact]
        public void AClockwiseSquare_PickedInside_OffsetsInwards()
        {
            CadDocument document = Drawn(true, Up, 0, 0, 0, 0, 100, 0, 100, 100, 0, 100, 0, 0);

            Vertices(OffsetBy10(document, P(30, 30)), 10, 10, 10, 90, 90, 90, 90, 10);
        }

        [Fact]
        public void AClockwiseTriangle_PickedBesideAnAcuteCorner_OffsetsOutwards()
        {
            CadDocument document = Drawn(true, Up, 0, 0, 0, 0, 100, 0, 100, 0, 0);

            Vertices(OffsetBy10(document, P(-20, 105)), -10, -10, -10, 124.142136, 124.142136, -10);
        }

        [Theory]
        [InlineData(-20, 105)]
        [InlineData(-3, 100)]
        public void AnOpenClockwiseTriangle_PickedOutsideItsCorner_OffsetsToTheLeft(double x, double y)
        {
            CadDocument document = Drawn(false, Up, 0, 0, 0, 0, 100, 0, 100, 0, 0);

            Vertices(OffsetBy10(document, P(x, y)), -10, 0, -10, 124.142136, 107.071068, 7.071068);
        }

        [Fact]
        public void ATriangleOnANormalPointingDown_PickedBesideItsCorner_OffsetsOutwards()
        {
            // AutoCAD 2021, UCS X 180 with the triangle drawn and picked in it: the points of the polyline are those of its own plane.
            CadDocument closed = Drawn(true, new GeoVector3(0, 0, -1), 0, 0, 0, -100, 0, 0, 0, -100, 0);
            CadDocument open = Drawn(false, new GeoVector3(0, 0, -1), 0, 0, 0, -100, 0, 0, 0, -100, 0);

            Vertices(OffsetBy10(closed, P(105, 20)), 10, 10, -124.142136, 10, 10, -124.142136);
            Vertices(OffsetBy10(open, P(105, 20)), 0, 10, -124.142136, 10, -7.071068, -107.071068);
        }

        [Fact]
        public void ABulgedSegmentBesideTheCorner_IsOffsetOutwardsAsAutoCadDoes()
        {
            // The arc of bulge 0.5 arrives at (100, 0) in the first, leaves it in the second; the pick is (105, -20) in both.
            CadDocument arriving = Drawn(true, Up, 0, 0, 0.5, 100, 0, 0, 0, 100, 0);
            CadDocument leaving = Drawn(true, Up, 0, 0, 0, 100, 0, 0.5, 0, 100, 0);

            Vertices(OffsetBy10(arriving, P(105, -20)), -10, -3.197051, 112.825352, 1.316784, -10, 124.142136);
            Assert.Equal(0.553810, All<DxfPolyline>(arriving.ModelSpace).Last().GetBulgeAt(0), 4);
            Vertices(OffsetBy10(leaving, P(105, -20)), -10, -10, 108.281089, -10, -10, 108.281089);
            Assert.Equal(0.556818, All<DxfPolyline>(leaving.ModelSpace).Last().GetBulgeAt(1), 4);
        }

        [Theory]
        [InlineData(true, 105, -20, -10, -10, 124.142136, -10, -10, 124.142136)]
        [InlineData(false, 105, -20, 0, -10, 124.142136, -10, 7.071068, 107.071068)]
        public void AHeavyPolyline_PickedBesideItsCorner_OffsetsOutwards(
            bool closed,
            double x,
            double y,
            double x0,
            double y0,
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            CadDocument document = Blank();
            var heavy = new DxfPolyline2d { Closed = closed };
            heavy.AppendVertex(new DxfVertex2d(new GeoPoint3(0, 0, 0), 0.0, 0.0, 0.0, 0.0));
            heavy.AppendVertex(new DxfVertex2d(new GeoPoint3(100, 0, 0), 0.0, 0.0, 0.0, 0.0));
            heavy.AppendVertex(new DxfVertex2d(new GeoPoint3(0, 100, 0), 0.0, 0.0, 0.0, 0.0));
            document.Database.ModelSpace.AppendEntity(heavy);
            CadCommandSession session = Session(document);
            session.Tolerance = Tight;

            Run(session, "OFFSET", "10", new[] { heavy.Handle }, P(x, y), Enter);

            DxfPolyline2d made = All<DxfPolyline2d>(document.ModelSpace).Single(p => p.Handle != heavy.Handle);
            Near(new GeoPoint3(x0, y0, 0), made.GetPointAtParameter(0.0), 1E-4);
            Near(new GeoPoint3(x1, y1, 0), made.GetPointAtParameter(1.0), 1E-4);
            Near(new GeoPoint3(x2, y2, 0), made.GetPointAtParameter(2.0), 1E-4);
        }

        [Fact]
        public void AnOpenLShape_PickedInsideItsCorner_OffsetsToTheLeft()
        {
            Vertices(OffsetBy10(LShape(), P(80, 20)), 0, 10, 90, 10, 90, 100);
        }
    }
}
