using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// GCCOINCIDENT of two points moves a free second line, arc or polyline segment bodily, as AutoCAD 2021's accoreconsole moves
    /// it (probe j of C17 and set 104 of its 600 random ones). The first point of each is the end, at 40,110, of a line from
    /// 0,100.
    /// </summary>
    public sealed class CoincidentCarryTests
    {
        private static CadCommandSession Start()
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 100), P(40, 110), Enter);
            return session;
        }

        private static string F(double d) => (System.Math.Round(d, 3) + 0.0).ToString(CultureInfo.InvariantCulture);

        private static string Second(CadCommandSession session)
        {
            DxfEntity e = session.Document.ModelSpace.Block.Where(x => !x.IsErased).ElementAt(1);

            return e is DxfLine l
                ? $"{F(l.StartPoint.X)},{F(l.StartPoint.Y)} {F(l.EndPoint.X)},{F(l.EndPoint.Y)}"
                : string.Join(
                    " ",
                    Enumerable
                        .Range(0, ((DxfPolyline)e).NumberOfVertices)
                        .Select(((DxfPolyline)e).GetPoint2dAt)
                        .Select(v => $"{F(v.X)},{F(v.Y)}")
                );
        }

        [Theory]
        // The points picked, and where the second line, (60,130)-(90,100), goes: taken by its end, its middle and its start.
        [InlineData(39.2, 109.8, 89.4, 100.6, "10,140 40,110")]
        [InlineData(39.2, 109.8, 75, 115, "25,125 55,95")]
        [InlineData(20, 105, 60.6, 129.4, "20,105 50,75")]
        public void ALineIsCarried(double x1, double y1, double x2, double y2, string moved)
        {
            CadCommandSession session = Start();
            Run(session, "LINE", P(60, 130), P(90, 100), Enter);

            Run(session, "GCCOINCIDENT", P(x1, y1), P(x2, y2));

            Assert.Equal(moved, Second(session));
        }

        [Theory]
        // The polyline (60,130) (90,100) (120,120): the segment picked moves; at a vertex, the one that starts there, whichever
        // side of the vertex it was picked on.
        [InlineData(60.6, 129.4, "40,110 70,80 120,120")]
        [InlineData(90, 100, "60,130 40,110 70,130")]
        [InlineData(89.6, 100.4, "60,130 40,110 70,130")]
        public void ASegmentOfAPolylineIsCarried(double x, double y, string moved)
        {
            CadCommandSession session = Start();
            Run(session, "PLINE", P(60, 130), P(90, 100), P(120, 120), Enter);

            Run(session, "GCCOINCIDENT", P(39.2, 109.8), P(x, y));

            Assert.Equal(moved, Second(session));
        }

        [Fact]
        public void AnArcIsCarriedByItsStart_AndUndoPutsItBack()
        {
            CadCommandSession session = Start();
            Run(session, "ARC", "C", P(80, 120), P(100, 120), P(80, 140));

            Run(session, "GCCOINCIDENT", P(39.2, 109.8), P(99.9, 120.5));

            DxfArc Arc() => All<DxfArc>(session.Document.ModelSpace).Single();
            string Centre() => $"{F(Arc().Center.X)},{F(Arc().Center.Y)} r{F(Arc().Radius)}";
            Assert.Equal("20,110 r20", Centre());

            Run(session, "U");

            Assert.Equal("80,120 r20", Centre());

            Run(session, "REDO");

            Assert.Equal("20,110 r20", Centre());
        }

        [Fact]
        public void AHorizontalLineIsCarriedWhole()
        {
            CadCommandSession session = Start();
            Run(session, "LINE", P(60, 130), P(90, 100), Enter);
            Run(session, "GCHORIZONTAL", P(75, 115));
            DxfLine Line() => All<DxfLine>(session.Document.ModelSpace).Last();
            double length = Line().Length;

            Run(session, "GCCOINCIDENT", P(39.2, 109.8), P(Line().StartPoint.X + 0.4, Line().StartPoint.Y));

            Assert.Equal("40,110", $"{F(Line().StartPoint.X)},{F(Line().StartPoint.Y)}");
            Assert.Equal(length, Line().Length, 6);
            Assert.Equal(110.0, Line().EndPoint.Y, 6);
        }
    }
}
