using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// STRETCH beside an arc segment a constraint is tied to, with the numbers AutoCAD 2021 came to (accoreconsole,
    /// 2026-12-28): the arc keeps its circle, and its end goes round it after what it is joined to.
    /// </summary>
    public sealed class ConstraintStretchArcAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        public void Stretch_BesideATangentArc_KeepsItsCircleAndSlidesItsEnd()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, P(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, P(100, 0), -0.3, 0, 0);
            polyline.AddVertexAt(2, P(95, 60), 0, 0, 0);
            polyline.AddVertexAt(3, P(30, 60), 0, 0, 0);
            document.Database.ModelSpace.AppendEntity(polyline);
            var circle = new DxfCircle(new GeoPoint3(180, 80, 0), GeoVector3.ZAxis, 15);
            document.Database.ModelSpace.AppendEntity(circle);
            Run(session, "GCHORIZONTAL", P(60, 60));
            Run(session, "GCTANGENT", P(88.5, 29.25), P(165, 80));
            Near(P(186.558, 88.1904), P(circle.Center.X, circle.Center.Y), 1E-3);

            Run(session, "STRETCH", "C", P(29, 59), P(31, 61), Enter, P(0, 0), P(4, 7));

            Near(P(100, 0), polyline.GetPoint2dAt(1), 1E-3);
            Near(P(99.5479, 67), polyline.GetPoint2dAt(2), 1E-3);
            Near(P(34, 67), polyline.GetPoint2dAt(3), 1E-3);
            Assert.Equal(-0.3421, polyline.GetBulgeAt(1), 3);
            Near(P(186.558, 88.1904), P(circle.Center.X, circle.Center.Y), 1E-3);

            Assert.True(document.Undo());
            Near(P(95, 60), document.ModelSpace.Block.OfType<DxfPolyline>().Single().GetPoint2dAt(2), 1E-3);
            Assert.True(document.Redo());
            Near(P(99.5479, 67), document.ModelSpace.Block.OfType<DxfPolyline>().Single().GetPoint2dAt(2), 1E-3);
        }
    }
}
