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

        /// <summary>The offset of the one polyline by 10, to the side of <paramref name="side"/>, as its vertices.</summary>
        private static List<GeoPoint2> OffsetBy10(CadDocument document, GeoPoint2 side)
        {
            DxfPolyline source = All<DxfPolyline>(document.ModelSpace).Single();
            CadCommandSession session = Session(document);
            session.Tolerance = Tight;
            Run(session, "OFFSET", "10", new[] { source.Handle }, side, Enter);
            DxfPolyline made = All<DxfPolyline>(document.ModelSpace).Single(p => p.Handle != source.Handle);
            return Enumerable.Range(0, made.NumberOfVertices).Select(i => made.GetPoint2dAt(i)).ToList();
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

        [Fact]
        public void AnOpenLShape_PickedInsideItsCorner_OffsetsToTheLeft()
        {
            Vertices(OffsetBy10(LShape(), P(80, 20)), 0, 10, 90, 10, 90, 100);
        }
    }
}
