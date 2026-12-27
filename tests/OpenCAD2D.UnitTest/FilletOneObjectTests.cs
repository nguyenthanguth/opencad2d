using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>FILLET and CHAMFER of one object picked twice, as AutoCAD 2021 answers (accoreconsole, 2026-12-27).</summary>
    public sealed class FilletOneObjectTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static DxfPolyline Polyline(CadDocument d, bool closed, params double[] xy)
        {
            var polyline = new DxfPolyline(xy.Length / 2) { Closed = closed };

            for (int i = 0; i < xy.Length / 2; i++)
            {
                polyline.AddVertexAt(i, new GeoPoint2(xy[2 * i], xy[2 * i + 1]), 0, 0, 0);
            }

            d.Database.ModelSpace.AppendEntity(polyline);
            return polyline;
        }

        private static CadCommandSession Corner(CadDocument d, string command, double size, GeoPoint2 a, GeoPoint2 b)
        {
            d.Database.Filletrad = size;
            d.Database.Chamfera = size;
            d.Database.Chamferb = size;
            return Run(Session(d), command, a, b);
        }

        private static GeoPoint2[] Vertices(CadDocument d)
        {
            DxfPolyline p = All<DxfPolyline>(d.ModelSpace).Single();
            return Enumerable.Range(0, p.NumberOfVertices).Select(p.GetPoint2dAt).ToArray();
        }

        [Theory]
        [InlineData("FILLET", "Cannot fillet an entity with itself.")]
        [InlineData("CHAMFER", "Cannot chamfer an entity with itself.")]
        public void ALinePickedTwiceIsRefused(string command, string message)
        {
            CadDocument d = Blank();
            d.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));

            Assert.Contains(message, Corner(d, command, 10, P(20, 0), P(80, 0)).History);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SidesOfAPolylineAlongParallelLinesAreParallel(bool closed)
        {
            CadDocument d = Blank();
            Polyline(d, closed, 0, 0, 100, 0, 100, 50, 0, 50);

            CadCommandSession session = Corner(d, "FILLET", 10, P(50, 0), P(50, 50));

            Assert.Contains("Lines are parallel", session.History);
            Assert.Equal(4, Vertices(d).Length);
        }

        [Fact]
        public void ACornerOfAClosedPolylineWithOneSideBetweenTakesThatSide()
        {
            // AutoCAD 2021: sides 0 and 3 of the pentagon meet at (-86.795, 0) and (-92.608, 18.137) with R 10; side 4 goes.
            CadDocument d = Blank();
            Polyline(d, true, 0, 0, 100, 0, 120, 70, 50, 120, -20, 70);

            Corner(d, "FILLET", 0, P(50, 0), P(15, 95));

            GeoPoint2[] made = Vertices(d);
            Assert.Equal(4, made.Length);
            Near(P(-118, 0), made[0], 1E-6);
            Near(P(100, 0), made[1]);
            Near(P(50, 120), made[3]);
        }

        [Theory]
        [InlineData(50, 0, 50, 100)]
        [InlineData(50, 100, 50, 0)]
        public void OfAQuadrilateralTheSideTheTwoMeetBeyondGoes(double ax, double ay, double bx, double by)
        {
            CadDocument d = Blank();
            Polyline(d, true, 0, 0, 100, 0, 90, 80, 10, 120);

            Corner(d, "FILLET", 0, P(ax, ay), P(bx, by));

            GeoPoint2[] made = Vertices(d);
            Assert.Equal(3, made.Length);
            Near(P(250, 0), made[1], 1E-6);
        }

        [Fact]
        public void WithTwoSidesBetweenAClosedPolylineIsRefused()
        {
            CadDocument d = Blank();
            Polyline(d, true, 0, 0, 100, 0, 150, 80, 100, 160, 0, 160, -50, 80);

            CadCommandSession session = Corner(d, "FILLET", 0, P(125, 40), P(-25, 120));

            Assert.Contains(
                "Lines belonging to polylines must be consecutive or separated by one segment",
                session.History
            );
            Assert.Equal(6, Vertices(d).Length);
        }

        [Fact]
        public void WithMoreSidesBetweenAnOpenPolylineDiverges()
        {
            CadDocument d = Blank();
            Polyline(d, false, 0, 0, 100, 0, 150, 20, 150, 60, 200, 80, 200, 180);

            CadCommandSession session = Corner(d, "FILLET", 0, P(50, 0), P(200, 130));

            Assert.Contains("Lines diverge", session.History);
            Assert.Equal(6, Vertices(d).Length);
        }
    }
}
