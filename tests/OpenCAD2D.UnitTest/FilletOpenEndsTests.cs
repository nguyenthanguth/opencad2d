using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// FILLET and CHAMFER of the first and last segments of an open polyline whose corner lies beyond its two ends: AutoCAD
    /// 2021 closes the polyline at the corner, keeping every segment between, and with No trim adds the arc or line alone
    /// (accoreconsole, 2026-12-27). The polyline here runs (30, 0), (0, 100), (100, 100), (70, 0); its legs meet at
    /// (50, -66.667).
    /// </summary>
    public sealed class FilletOpenEndsTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadDocument Drawing()
        {
            CadDocument d = Blank();
            var polyline = new DxfPolyline(4);

            foreach (GeoPoint2 p in new[] { P(30, 0), P(0, 100), P(100, 100), P(70, 0) })
            {
                polyline.AddVertexAt(polyline.NumberOfVertices, p, 0, 0, 0);
            }

            d.Database.ModelSpace.AppendEntity(polyline);
            return d;
        }

        private static readonly GeoPoint2 First = P(12, 60);

        private static readonly GeoPoint2 Last = P(82, 40);

        [Theory]
        [InlineData("FILLET", false, 42.337390, -41.124632, -0.744031)]
        [InlineData("FILLET", true, 42.337390, -41.124632, -0.744031)]
        [InlineData("CHAMFER", false, 47.701217, -59.004056, 0.0)]
        public void TheLegsCloseThePolylineAtTheirCorner(string command, bool turned, double x, double y, double bulge)
        {
            CadDocument d = Drawing();
            d.Database.Filletrad = 8;
            d.Database.Chamfera = 8;
            d.Database.Chamferb = 8;

            Run(Session(d), "TRIMMODE", "1", command, turned ? Last : First, turned ? First : Last);

            DxfPolyline p = All<DxfPolyline>(d.ModelSpace).Single();
            Assert.True(p.Closed);
            Assert.Equal(4, p.NumberOfVertices);
            Assert.Equal(x, p.GetPoint2dAt(0).X, 5);
            Assert.Equal(y, p.GetPoint2dAt(0).Y, 5);
            Assert.Equal(100.0 - x, p.GetPoint2dAt(3).X, 5);
            Assert.Equal(bulge, p.GetBulgeAt(3), 5);
        }

        [Fact]
        public void ARadiusOfNoughtClosesItAtTheCornerItself()
        {
            CadDocument d = Drawing();
            d.Database.Filletrad = 0;

            Run(Session(d), "TRIMMODE", "1", "FILLET", First, Last);

            DxfPolyline p = All<DxfPolyline>(d.ModelSpace).Single();
            Assert.True(p.Closed);
            Assert.Equal(3, p.NumberOfVertices);
            Assert.Equal(-200.0 / 3.0, p.GetPoint2dAt(0).Y, 5);
        }

        [Fact]
        public void NoTrimAddsTheArcAndLeavesThePolyline()
        {
            CadDocument d = Drawing();
            d.Database.Filletrad = 8;

            Run(Session(d), "TRIMMODE", "0", "FILLET", First, Last);

            Assert.False(All<DxfPolyline>(d.ModelSpace).Single().Closed);
            Assert.Equal(-38.825849, All<DxfArc>(d.ModelSpace).Single().Center.Y, 5);
        }
    }
}
