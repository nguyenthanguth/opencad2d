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
    /// An arc segment whose end lies straight back along the way the polyline came (Close to a start behind the last vertex, a
    /// point behind it, Direction pointing the other way from the chord) is no arc: AutoCAD 2021 says *Invalid* and asks the
    /// endpoint again in PLINE (accoreconsole probe b_pline), where OpenCAD2D wrote a bulge of 1.6E16, an arc of 360 degrees
    /// of a radius of 8E16 mm (finding CMD-02). The Polygonal of VPCLIP and MVIEW and the draW boundary of HATCH share the code
    /// and ask the same; AutoCAD's own words there were not measured.
    /// </summary>
    public class PlineArcOppositeChordTests
    {
        private const string ArcPrompt = "Specify endpoint of arc";

        private static CadCommandSession PlineArcAt10(CadDocument document)
        {
            CadCommandSession session = Session(document);
            return Run(session, "PLINE", P(0, 0), P(10, 0), "A");
        }

        private static void AssertAsksTheArcEndAgain(CadCommandSession session)
        {
            Assert.Equal("*Invalid*", session.History.Last());
            Assert.True(session.IsRunning);
            Assert.StartsWith(ArcPrompt, session.PromptText);
        }

        private static void AssertTwoStraightVertices(CadDocument document)
        {
            DxfPolyline polyline = All<DxfPolyline>(document.ModelSpace).Single();
            Assert.Equal(2, polyline.NumberOfVertices);
            Assert.False(polyline.Closed);

            for (int i = 0; i < 2; i++)
            {
                Assert.Equal(0.0, polyline.GetBulgeAt(i));
            }
        }

        [Fact]
        public void PlineArc_CloseToAStartBehindTheLastVertex_IsInvalid_AndAsksAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = PlineArcAt10(document);

            Run(session, "CL");

            AssertAsksTheArcEndAgain(session);
            Run(session, Enter);
            AssertTwoStraightVertices(document);
        }

        [Fact]
        public void PlineArc_APointBehindTheLastVertex_IsInvalid_AndAsksAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = PlineArcAt10(document);

            Run(session, P(-10, 0));

            AssertAsksTheArcEndAgain(session);
            Run(session, Enter);
            AssertTwoStraightVertices(document);
        }

        [Fact]
        public void PlineArc_APointBehindTheLastVertexWithinTheTolerance_IsInvalid_ButOneOffByAMillimetreIsAnArc()
        {
            CadDocument document = Blank();
            CadCommandSession session = PlineArcAt10(document);
            Run(session, P(-10, 1E-9));
            AssertAsksTheArcEndAgain(session);

            // 1 mm off the way over 20 mm: a turn of 2 * atan2(1, -20) leaves the way on the left, a long thin arc.
            Run(session, P(-10, 1), Enter);

            DxfPolyline polyline = All<DxfPolyline>(document.ModelSpace).Single();
            Assert.Equal(3, polyline.NumberOfVertices);
            double bulge = polyline.GetBulgeAt(1);
            Assert.True(Math.Abs(bulge) > 1.0 && Math.Abs(bulge) < 1E3, "bulge " + bulge);
        }

        [Fact]
        public void PlineArc_DirectionAgainstTheChord_IsInvalid_AndAsksTheArcEndAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = PlineArcAt10(document);

            Run(session, "D", "0", P(-10, 0));

            AssertAsksTheArcEndAgain(session);
            Run(session, Enter);
            AssertTwoStraightVertices(document);
        }

        [Fact]
        public void PlineArc_DirectionToAPointAhead_StillMakesItsArc()
        {
            CadDocument document = Blank();
            CadCommandSession session = PlineArcAt10(document);

            Run(session, "D", "0", P(20, 10), Enter);

            // Leaving east and ending at (20, 10) from (10, 0): the chord is 45 degrees up, the sweep 90, the bulge tan(22.5).
            DxfPolyline polyline = All<DxfPolyline>(document.ModelSpace).Single();
            Assert.Equal(Math.Tan(Math.PI / 8.0), polyline.GetBulgeAt(1), 9);
        }

        [Fact]
        public void VpclipPolygonal_ArcCloseAndAPointBehind_AreInvalid_AndTheCommandAsksAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string viewport = All<DxfViewport>(document.CurrentSpace).Last().Handle;

            Run(session, "VPCLIP", new[] { viewport }, Enter, P(30, 30), P(110, 30), "Arc", "CL");
            AssertAsksTheClipArcEndAgain(session);

            Run(session, P(30, 30));
            AssertAsksTheClipArcEndAgain(session);

            Run(session, "Line", P(110, 90), Enter);

            DxfViewport clipped = Entity<DxfViewport>(document, viewport);
            DxfPolyline border = Assert.IsType<DxfPolyline>(clipped.NonRectClipEntity);
            Assert.Equal(3, border.NumberOfVertices);

            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(0.0, border.GetBulgeAt(i));
            }
        }

        private static void AssertAsksTheClipArcEndAgain(CadCommandSession session)
        {
            Assert.Equal("*Invalid*", session.History.Last());
            Assert.True(session.IsRunning);
            Assert.StartsWith("Enter an arc boundary option", session.PromptText);
        }

        [Fact]
        public void MviewPolygonal_ArcCloseBehindTheLastVertex_IsInvalid_AndAsksAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];

            Run(session, "MV", "P", P(30, 30), P(110, 30), "Arc", "CL");

            AssertAsksTheClipArcEndAgain(session);
        }

        [Fact]
        public void HatchDrawBoundary_ArcCloseBehindTheLastVertex_IsInvalid_AndAsksAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "W", "N", P(10, 10), P(60, 10), "Arc", "CL");

            Assert.Equal("*Invalid*", session.History.Last());
            Assert.True(session.IsRunning);
        }
    }
}
