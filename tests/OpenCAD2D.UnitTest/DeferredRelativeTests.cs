using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// @dx,dy typed after TAN or PER taken deferred, as AutoCAD 2021's accoreconsole drew it (probes s2 q8 and q9, c1 ac10):
    /// a line leaves the circle along or square to the typed direction, and CIRCLE 2P and 3P count from LASTPOINT, which the
    /// deferred pick has not moved.
    /// </summary>
    public sealed class DeferredRelativeTests
    {
        private const double On = 7.0710678118654755;

        // A circle of 10 about 0,0, an arc of 10 about 50,0 from 0 to 90 degrees, a line at y = -40, and LASTPOINT 200,200.
        private static CadCommandSession Scene()
        {
            CadCommandSession session = Run(
                Session(Blank()),
                "CIRCLE",
                "0,0",
                "10",
                "ARC",
                "C",
                "50,0",
                "60,0",
                "50,10",
                "LINE",
                "-30,-40",
                "100,-40",
                Enter,
                "LINE",
                "200,190",
                "200,200",
                Enter
            );
            session.SnapAperture = 1.0;
            return session;
        }

        private static string Picked(double x, double y) =>
            x.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            + ","
            + y.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

        private static CadCommandSession Snapped(CadCommandSession session, CadSnapModes mode)
        {
            session.SnapOverride = mode;
            return session;
        }

        private static DxfLine LineOf(CadCommandSession session, CadSnapModes mode, string pick, string typed)
        {
            int before = All<DxfLine>(session.Document.ModelSpace).Count();
            Run(session, "LINE");
            Run(Snapped(session, mode), pick, typed, Enter);
            DxfLine[] lines = All<DxfLine>(session.Document.ModelSpace).ToArray();
            Assert.Equal(before + 1, lines.Length);
            return lines[lines.Length - 1];
        }

        private static void Is(DxfLine line, double x1, double y1, double x2, double y2)
        {
            Assert.Equal(x1, line.StartPoint.X, 6);
            Assert.Equal(y1, line.StartPoint.Y, 6);
            Assert.Equal(x2, line.EndPoint.X, 6);
            Assert.Equal(y2, line.EndPoint.Y, 6);
        }

        [Theory]
        [InlineData(On, On, "@20,0", 0, 10, 20, 10)]
        [InlineData(On, -On, "@20,0", 0, -10, 20, -10)]
        [InlineData(10, 0, "@20,0", 0, 10, 20, 10)]
        [InlineData(On, On, "@0,30", 10, 0, 10, 30)]
        [InlineData(On, On, "@20,20", -On, On, 20 - On, 20 + On)]
        [InlineData(On, On, "@20<0", 0, 10, 20, 10)]
        [InlineData(On, On, "@20<90", 10, 0, 10, 20)]
        public void ATangentLineTypedAsAnOffset_LeavesTheCircleAlongIt(
            double pickX,
            double pickY,
            string typed,
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            CadCommandSession session = Scene();

            Is(LineOf(session, CadSnapModes.Tangent, Picked(pickX, pickY), typed), x1, y1, x2, y2);
            Assert.Equal(x2, session.LastPoint.X, 6);
            Assert.Equal(y2, session.LastPoint.Y, 6);
        }

        [Theory]
        [InlineData(On, On, "@20,0", 10, 0, 30, 0)]
        [InlineData(On, On, "@20,20", On, On, 20 + On, 20 + On)]
        [InlineData(-On, -On, "@20,20", -On, -On, 20 - On, 20 - On)]
        public void APerpendicularLineTypedAsAnOffset_LeavesTheCircleThroughItsCentre(
            double pickX,
            double pickY,
            string typed,
            double x1,
            double y1,
            double x2,
            double y2
        ) => Is(LineOf(Scene(), CadSnapModes.Perpendicular, Picked(pickX, pickY), typed), x1, y1, x2, y2);

        [Fact]
        public void AnArcThatDoesNotReachTheDirection_HasNoTangent_AndTheObjectIsStillHeld()
        {
            CadCommandSession session = Scene();
            Run(session, "LINE");
            Run(Snapped(session, CadSnapModes.Tangent), Picked(50 + On, On), "@20,20");

            Assert.Contains("No tangent possible", session.History);
            Assert.Equal(220.0, session.LastPoint.X, 6);

            Run(session, "70,0", Enter);
            Assert.Equal(70.0, All<DxfLine>(session.Document.ModelSpace).Last().EndPoint.X, 6);
        }

        [Theory]
        [InlineData("@0,50")]
        [InlineData("@5,50")]
        public void APerpendicularOffAStraightLine_HasNoLineOfAnOffset(string typed)
        {
            CadCommandSession session = Scene();
            int before = All<DxfLine>(session.Document.ModelSpace).Count();
            Run(session, "LINE");
            Run(Snapped(session, CadSnapModes.Perpendicular), "20,-40", typed);

            Assert.Contains("Line specification not valid", session.History);
            Assert.Equal(before, All<DxfLine>(session.Document.ModelSpace).Count());
        }

        [Fact]
        public void CircleTwoPoints_CountsAnOffsetFromTheLastPoint()
        {
            CadCommandSession session = Scene();
            Run(session, "CIRCLE", "2P");
            Run(Snapped(session, CadSnapModes.Tangent), Picked(On, On), "@20,0");

            DxfCircle made = All<DxfCircle>(session.Document.ModelSpace).Last();
            Assert.Equal(113.699700, made.Center.X, 5);
            Assert.Equal(103.363364, made.Center.Y, 5);
            Assert.Equal(143.660687, made.Radius, 5);
        }

        [Fact]
        public void CircleThreePoints_CountsAnOffsetFromTheLastPoint()
        {
            CadCommandSession session = Scene();
            Run(session, "CIRCLE", "3P");
            Run(Snapped(session, CadSnapModes.Tangent), Picked(On, On), "@20,0", "@0,20");

            DxfCircle made = All<DxfCircle>(session.Document.ModelSpace).Last();
            Assert.Equal(19.358654, made.Center.X, 5);
            Assert.Equal(210.0, made.Center.Y, 5);
            Assert.Equal(200.890392, made.Radius, 5);
        }
    }
}
