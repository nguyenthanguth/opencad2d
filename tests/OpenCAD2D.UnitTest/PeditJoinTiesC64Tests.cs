using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Associative dimensions of a lightweight polyline that PEDIT Join runs on at its start, as AutoCAD 2021's accoreconsole
    /// answered (C64): each point stays at its place, tied to the segment that holds it now.
    /// </summary>
    public sealed class PeditJoinTiesC64Tests
    {
        private static string Points(CadDocument document) =>
            string.Join(
                " ",
                All<DxfDimension>(document.ModelSpace)
                    .Cast<DxfRotatedDimension>()
                    .Select(d => At(d.XLine1Point) + "/" + At(d.XLine2Point))
            );

        private static string At(GeoPoint3 p) =>
            System.FormattableString.Invariant($"{System.Math.Round(p.X, 4)},{System.Math.Round(p.Y, 4)}");

        [Theory]
        [InlineData(0, 0, 10, 0, 0)]
        [InlineData(10, 0, 0, 0, 0)]
        [InlineData(0, 0, 10, 0, 2)]
        public void TheDimensionsOfThePolylineStayOnTheirPoints(
            double x1,
            double y1,
            double x2,
            double y2,
            int plineType
        )
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "(setvar \"DIMASSOC\" 2)");
            Run(session, "(command \"_.PLINE\" '(10 0) '(20 0) '(20 10) \"\")", "(setq p (entlast))");
            Run(session, "(command \"_.DIMLINEAR\" \"_END\" '(10 0) \"_END\" '(20 0) '(15 -10))");
            Run(session, "(command \"_.DIMLINEAR\" \"_END\" '(20 0) \"_END\" '(20 10) '(36 5))");
            Run(session, $"(command \"_.LINE\" '({x1} {y1}) '({x2} {y2}) \"\")", "(setq q (entlast))");

            Run(session, "(setvar \"PLINETYPE\" " + plineType + ")");
            Run(session, "(command \"_.PEDIT\" p \"_J\" q \"\" \"\")");

            Assert.Equal("10,0/20,0 20,0/20,10", Points(document));
            Run(session, "(command \"_.MOVE\" p \"\" '(0 0) '(7 1000))");
            Assert.Equal("17,1000/27,1000 27,1000/27,1010", Points(document));
        }

        [Fact]
        public void TheStartOfASegmentStaysItsStartWhereALineIsTakenBeforeIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "(setvar \"DIMASSOC\" 2)");
            Run(session, "(command \"_.PLINE\" '(10 0) '(20 0) '(20 10) \"\")", "(setq p (entlast))");
            Run(session, "(command \"_.DIMLINEAR\" \"_END\" '(10 0) \"_END\" '(20 0) '(15 -10))");
            Run(session, "(command \"_.LINE\" '(0 0) '(10 0) \"\")", "(setq q (entlast))");

            Run(session, "(command \"_.PEDIT\" p \"_J\" q \"\" \"\")");

            DxfOsnapPointRef first = All<DxfDimension>(document.ModelSpace)
                .Single()
                .DimAssoc.PointReferences.Single(r => r.PointIndex == 0);
            Assert.Equal("StartPoint 2", first.OsnapType + " " + first.GsMarker);
        }
    }
}
