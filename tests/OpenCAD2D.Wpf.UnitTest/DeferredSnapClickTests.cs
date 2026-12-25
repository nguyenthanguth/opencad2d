using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// TAN and PER clicked before the point they are measured from is known take the object, as AutoCAD 2021's Deferred
    /// Tangent does: LINE tangent to two circles of 10 about (0, 0) and of 20 about (50, 0), and CIRCLE 2P and 3P.
    /// </summary>
    public class DeferredSnapClickTests
    {
        private static CadDocument Scene(out CadCommandSession session)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "scene.dxf");
            session = new CadCommandSession(document) { PickAperture = 1.0, SnapAperture = 1.0 };
            session.Feed("CIRCLE");
            session.Feed("0,0");
            session.Feed("10");
            session.Feed("CIRCLE");
            session.Feed("50,0");
            session.Feed("20");
            return document;
        }

        private static void Click(
            CadDocument document,
            CadCommandSession session,
            CadSnapModes mode,
            double x,
            double y
        )
        {
            var snap = new ObjectSnap(Tolerance.Default) { Override = mode };
            CadPicking.Click(document, document.ModelSpace, session, snap, new GeoPoint2(x, y), 1.0, false);
        }

        [Fact]
        public void LineClickedTanThenTan_IsTheCommonTangentNearTheClicks()
        {
            CadDocument document = Scene(out CadCommandSession session);
            session.Feed("LINE");

            Click(document, session, CadSnapModes.Tangent, 0, 10);
            Click(document, session, CadSnapModes.Tangent, 50, 20);
            session.Enter();

            DxfLine line = document.ModelSpace.Block.OfType<DxfLine>().Single();
            Assert.Equal(-2.0, line.StartPoint.X, 3);
            Assert.Equal(9.798, line.StartPoint.Y, 3);
            Assert.Equal(46.0, line.EndPoint.X, 3);
            Assert.Equal(19.596, line.EndPoint.Y, 3);
        }

        [Fact]
        public void CircleTwoPointsClickedTan_TakesTheShortestDiameter()
        {
            CadDocument document = Scene(out CadCommandSession session);
            session.Feed("CIRCLE");
            session.Feed("2P");

            Click(document, session, CadSnapModes.Tangent, 10, 0);
            Click(document, session, CadSnapModes.Tangent, 30, 0);

            DxfCircle made = document.ModelSpace.Block.OfType<DxfCircle>().Last();
            Assert.Equal(20.0, made.Center.X, 6);
            Assert.Equal(10.0, made.Radius, 6);
        }

        [Fact]
        public void CircleThreePointsClickedTanFirst_TouchesTheObject()
        {
            CadDocument document = Scene(out CadCommandSession session);
            session.Feed("CIRCLE");
            session.Feed("3P");

            Click(document, session, CadSnapModes.Tangent, 10, 0);
            session.Feed("20,10");
            session.Feed("30,-10");

            DxfCircle made = document.ModelSpace.Block.OfType<DxfCircle>().Last();
            Assert.Equal(11.77051, made.Radius, 4);
        }

        [Fact]
        public void LineClickedTanThenTanOnACircleInside_IsRefused()
        {
            CadDocument document = Scene(out CadCommandSession session);
            session.Feed("CIRCLE");
            session.Feed("0,0");
            session.Feed("3");
            session.Feed("LINE");

            Click(document, session, CadSnapModes.Tangent, 0, 10);
            Click(document, session, CadSnapModes.Tangent, 0, 3);

            Assert.Contains(session.History, line => line.EndsWith("No tangent possible"));
            Assert.Empty(document.ModelSpace.Block.OfType<DxfLine>());
        }
    }
}
