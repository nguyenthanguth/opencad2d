using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// PER at an end of CIRCLE 2P's diameter takes the foot of LASTPOINT on the object at once, as AutoCAD 2021 does
    /// (measured in accoreconsole), where LINE defers it to the second point and TAN stays deferred.
    /// </summary>
    public class DeferredDiameterFromLastPointTests
    {
        // Two lines, y = -40 from x -30 to 100 and y = x + 40 from x 0 to 60, a circle of radius 10 about (200, 0) and an
        // arc of radius 10 about (300, 0); LASTPOINT at lastPoint.
        private static CadCommandSession Scene(string lastPoint)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.SnapAperture = 1.0;
            Run(session, "LINE", "-30,-40", "100,-40", Enter, "LINE", "0,40", "60,100", Enter);
            Run(session, "CIRCLE", "200,0", "10", "ARC", "C", "300,0", "310,0", "300,10");
            Run(session, "ID", lastPoint);
            return session;
        }

        // An entry "per x,y" or "tan x,y" picks with the override at x,y; any other is typed.
        private static void Give(CadCommandSession session, string entry)
        {
            if (entry.StartsWith("per "))
            {
                session.SnapOverride = CadSnapModes.Perpendicular;
                Run(session, entry.Substring(4));
            }
            else if (entry.StartsWith("tan "))
            {
                session.SnapOverride = CadSnapModes.Tangent;
                Run(session, entry.Substring(4));
            }
            else
            {
                Run(session, entry);
            }
        }

        [Theory]
        [InlineData("50,200", "per 20,-40", "70,30", 60, -5, 36.40055)]
        [InlineData("-10,90", "per 20,-40", "70,30", 30, -5, 53.1507)]
        [InlineData("300,80", "per 20,-40", "70,30", 185, -5, 120.2082)]
        [InlineData("50,200", "per 30,70", "70,30", 87.5, 87.5, 60.1041)]
        [InlineData("10,0", "per 30,70", "5,5", -5, 15, 14.1421)]
        [InlineData("150,0", "per 210,0", "250,30", 230, 15, 25)]
        [InlineData("400,100", "per 307.0710678,7.0710678", "250,30", 278.5355, 18.5355, 30.7524)]
        [InlineData("50,200", "per 20,-40", "per 30,70", 17.5, -7.5, 45.9619)]
        [InlineData("50,200", "per 20,-40", "tan 200,10", 129.8312, -18.7117, 82.6209)]
        [InlineData("50,200", "tan 200,10", "per 20,-40", 129.8312, -18.7117, 82.6209)]
        [InlineData("50,200", "tan 20,-40", "70,30", 70, -5, 35)]
        public void CircleTwoPointsIsAutoCads(
            string lastPoint,
            string first,
            string second,
            double x,
            double y,
            double radius
        )
        {
            CadCommandSession session = Scene(lastPoint);
            Run(session, "CIRCLE", "2P");

            Give(session, first);
            Give(session, second);

            DxfCircle made = All<DxfCircle>(session.Document.ModelSpace).Last();
            Assert.Equal(x, made.Center.X, 3);
            Assert.Equal(y, made.Center.Y, 3);
            Assert.Equal(radius, made.Radius, 3);
        }

        // AutoCAD 2021 (accoreconsole): PER on the circle of 10 about (200, 0) picked at (210, 0), as near to its foot at
        // (200, 10) as to the one at (200, -10), takes the foot nearer LASTPOINT; picked nearer one of them, that one.
        [Theory]
        [InlineData("200,100", "210,0", 200, 10)]
        [InlineData("200,100", "190,0", 200, 10)]
        [InlineData("200,-100", "210,0", 200, -10)]
        [InlineData("200,100", "200,-10", 200, -10)]
        [InlineData("200,-100", "200,10", 200, 10)]
        public void PerOnACircleTakesOfTwoFeetAsNearThePickTheOneNearerLastPoint(
            string lastPoint,
            string pick,
            double x,
            double y
        )
        {
            CadCommandSession session = Scene(lastPoint);
            Run(session, "CIRCLE", "2P");
            Give(session, "per " + pick);
            Run(session, "250,30");

            DxfCircle circle = All<DxfCircle>(session.Document.ModelSpace).Last();
            Assert.Equal((x + 250) / 2, circle.Center.X, 6);
            Assert.Equal((y + 30) / 2, circle.Center.Y, 6);

            Run(session, "ID", lastPoint, "PLINE");
            Give(session, "per " + pick);
            Run(session, "250,30", Enter);

            DxfPolyline line = All<DxfPolyline>(session.Document.ModelSpace).Last();
            Assert.Equal(x, line.GetPoint3dAt(0).X, 6);
            Assert.Equal(y, line.GetPoint3dAt(0).Y, 6);
        }

        // AutoCAD 2021: measured from the centre of the circle, PER takes the point at 0 or at 180 degrees, whichever is
        // nearer the pick, the one at 0 where both are as near.
        [Theory]
        [InlineData("210,0", 210)]
        [InlineData("200,-10", 210)]
        [InlineData("207.0711,7.0711", 210)]
        [InlineData("192.9289,-7.0711", 190)]
        public void PerFromTheCentreOfACircleTakesThePointAtZeroOrHalfATurn(string pick, double x)
        {
            CadCommandSession session = Scene("200,0");

            foreach (string command in new[] { "LINE", "PLINE" })
            {
                Run(session, command, "200,0");
                Give(session, "per " + pick);
                Run(session, Enter);
            }

            DxfLine line = All<DxfLine>(session.Document.ModelSpace).Last();
            Assert.Equal(x, line.EndPoint.X, 6);
            Assert.Equal(0, line.EndPoint.Y, 6);
            DxfPolyline polyline = All<DxfPolyline>(session.Document.ModelSpace).Last();
            Assert.Equal(x, polyline.GetPoint3dAt(1).X, 6);
            Assert.Equal(0, polyline.GetPoint3dAt(1).Y, 6);
        }

        // AutoCAD 2021: ARC takes PER and TAN at its start point from LASTPOINT at once, as PLINE does.
        [Theory]
        [InlineData("50,200", "per 20,-40", "70,30", "90,0", 53, -3, 37.121422)]
        [InlineData("10,90", "per 20,-40", "70,30", "90,0", 44.375, -8.75, 46.456465)]
        [InlineData("200,100", "per 210,0", "250,30", "260,0", 230.294118, 6.764706, 30.466386)]
        [InlineData("200,-100", "per 210,0", "250,30", "260,0", 228.157895, 6.052632, 32.412251)]
        [InlineData("250,60", "tan 210,0", "250,30", "260,0", 233.137578, 7.712526, 27.947679)]
        public void ArcTakesPerAndTanAtItsStartFromLastPoint(
            string lastPoint,
            string first,
            string second,
            string third,
            double x,
            double y,
            double radius
        )
        {
            CadCommandSession session = Scene(lastPoint);
            Run(session, "ARC");
            Give(session, first);
            Run(session, second, third);

            DxfArc arc = All<DxfArc>(session.Document.ModelSpace).Last();
            Assert.Equal(x, arc.Center.X, 4);
            Assert.Equal(y, arc.Center.Y, 4);
            Assert.Equal(radius, arc.Radius, 4);
        }

        [Fact]
        public void ALineStillDefersItsPerToTheSecondPoint()
        {
            CadCommandSession session = Scene("50,200");
            Run(session, "LINE");

            Give(session, "per 20,-40");
            Run(session, "70,30", Enter);

            DxfLine made = All<DxfLine>(session.Document.ModelSpace).Last();
            Assert.Equal(70, made.StartPoint.X, 6);
            Assert.Equal(-40, made.StartPoint.Y, 6);
        }
    }
}
