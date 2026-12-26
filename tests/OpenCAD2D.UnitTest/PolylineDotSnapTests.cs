using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A polyline with both vertices at one point gives no object snap, PER among them, as AutoCAD 2021 finds none on it
    /// (measured in accoreconsole: "No Perpendicular found for specified point.").
    /// </summary>
    public class PolylineDotSnapTests
    {
        [Theory]
        [InlineData("_per")]
        [InlineData("_nea")]
        public void NoPerpendicularOrNearestIsFoundOnAPolylineDot(string mode)
        {
            var db = new DxfDatabase("AC1032");
            var dot = new DxfPolyline();
            dot.AddVertexAt(0, new GeoPoint2(10, 10), 0, 0, 0);
            dot.AddVertexAt(1, new GeoPoint2(10, 10), 0, 0, 0);
            db.ModelSpace.AppendEntity(dot);
            CadCommandSession session = Session(CadDocument.From(db, "dot.dxf"));
            session.SetLastPoint(new GeoPoint3(0, 0, 0));
            Run(session, "ID");
            session.FeedTyped(mode);
            Run(session, "10.3,10.2");

            Assert.True(session.IsRunning);
            Assert.Equal(0.0, session.LastPoint.X, 6);
        }
    }
}
