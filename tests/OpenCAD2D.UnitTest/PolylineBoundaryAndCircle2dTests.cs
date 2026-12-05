using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Characterisation tests for the polyline-like boundary prompts shared by VPCLIP/MVIEW Polygonal and -HATCH draW
    /// boundary (pinning every prompt, keyword and resulting geometry), plus CIRCLE Ttr and 3P _tan on old-style 2D
    /// polylines (<see cref="DxfPolyline2d"/>).
    /// </summary>
    public sealed class PolylineBoundaryAndCircle2dTests
    {
        private static CadDocument WithViewport(out CadCommandSession session, out string handle)
        {
            CadDocument document = Blank();
            session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            handle = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            return document;
        }

        private static string StepPrompt(CadCommandSession session, object input)
        {
            Run(session, input);
            return session.PromptText;
        }

        #region VPCLIP Polygonal characterisation

        [Fact]
        public void VpclipPolygonal_LineArcUndoLengthClosePrompts_AndResultingGeometry()
        {
            CadDocument document = WithViewport(out CadCommandSession session, out string handle);

            Run(session, "VPCLIP", new[] { handle }, Enter);
            Assert.Equal("Specify start point:", session.PromptText);

            // First point -> 0 segments, no Close option yet.
            Assert.Equal("Specify next point or [Arc/Length/Undo]:", StepPrompt(session, P(20, 20)));

            // Undo with 0 segments writes message and stays at 0-segment line prompt.
            Assert.Equal("Specify next point or [Arc/Length/Undo]:", StepPrompt(session, "U"));
            Assert.Equal("All segments already undone.", session.History.Last());

            // Length along initial east tangent (1,0): 40 -> (60,20).
            Assert.Equal("Specify length of line:", StepPrompt(session, "L"));
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, "40"));

            // Duplicate point (zero-length segment) refused.
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, P(60, 20)));
            Assert.Equal("Invalid point: a segment needs two points apart.", session.History.Last());

            // Switch to Arc mode -> >=1 segment includes CLose.
            Assert.Equal(
                "Enter an arc boundary option or [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo]:",
                StepPrompt(session, "A")
            );

            // Impossible opposite-chord arc (straight back west along -1,0) -> NoArc writes *Invalid*.
            Assert.Equal(
                "Enter an arc boundary option or [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo]:",
                StepPrompt(session, P(40, 20))
            );
            Assert.Equal("*Invalid*", session.History.Last());

            // Half-circle arc leaving east to (60, 60) -> bulge +1, leaving tangent west (-1,0).
            Assert.Equal(
                "Enter an arc boundary option or [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo]:",
                StepPrompt(session, P(60, 60))
            );

            // Undo in VPCLIP stays in Arc mode (unlike HATCH) and resets LastPoint to (60, 20).
            Assert.Equal(
                "Enter an arc boundary option or [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo]:",
                StepPrompt(session, "U")
            );
            Near(P(60, 20), session.LastPoint);

            // Re-draw half-circle arc to (60, 60), switch to Line mode, add (20, 60), then Close.
            StepPrompt(session, P(60, 60));
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, "L"));
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, P(20, 60)));
            Run(session, "C");
            Assert.False(session.IsRunning);

            DxfViewport viewport = Entity<DxfViewport>(document, handle);
            DxfPolyline border = Assert.IsType<DxfPolyline>(viewport.NonRectClipEntity);
            Assert.True(border.Closed);
            Assert.Equal(4, border.NumberOfVertices);
            Near(P(20, 20), border.GetPoint2dAt(0));
            Near(P(60, 20), border.GetPoint2dAt(1));
            Near(P(60, 60), border.GetPoint2dAt(2));
            Near(P(20, 60), border.GetPoint2dAt(3));
            Assert.Equal(0.0, border.GetBulgeAt(0), 9);
            Assert.Equal(1.0, border.GetBulgeAt(1), 9);
            Assert.Equal(0.0, border.GetBulgeAt(2), 9);
            Assert.Equal(0.0, border.GetBulgeAt(3), 9);
        }

        [Fact]
        public void VpclipPolygonal_AllArcSubOptions_AndArcClose_PinPromptsAndGeometry()
        {
            CadDocument document = WithViewport(out CadCommandSession session, out string handle);

            Run(session, "VPCLIP", new[] { handle }, Enter, P(50, 20));
            // 0 segments in Arc mode -> no CLose keyword.
            Assert.Equal(
                "Enter an arc boundary option or [Angle/CEnter/Direction/Line/Radius/Second pt/Undo]:",
                StepPrompt(session, "A")
            );

            const string vpclipArcPrompt =
                "Enter an arc boundary option or [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo]:";

            // 1) Angle: 90 deg to (70, 40) (center at (50, 40), radius 20, bulge tan(pi/8)).
            Assert.Equal("Specify included angle:", StepPrompt(session, "A"));
            Assert.Equal(
                "Specify endpoint of arc (hold Ctrl to switch direction) or [CEnter/Radius]:",
                StepPrompt(session, "90")
            );
            Assert.Equal(vpclipArcPrompt, StepPrompt(session, P(70, 40)));

            // 2) CEnter: center (50, 40), end (50, 60) -> 90 deg CCW arc.
            Assert.Equal("Specify center point of arc:", StepPrompt(session, "CE"));
            Assert.Equal(
                "Specify endpoint of arc (hold Ctrl to switch direction) or [Angle/Length]:",
                StepPrompt(session, P(50, 40))
            );
            Assert.Equal(vpclipArcPrompt, StepPrompt(session, P(50, 60)));

            // 3) Direction: tangent west (-1,0) from (50,60) to (30,40) -> 90 deg CCW arc.
            Assert.Equal("Specify the tangent direction for the start point of arc:", StepPrompt(session, "D"));
            Assert.Equal(
                "Specify endpoint of the arc (hold Ctrl to switch direction):",
                StepPrompt(session, P(40, 60))
            );
            Assert.Equal(vpclipArcPrompt, StepPrompt(session, P(30, 40)));

            // 4) Second pt: through (32, 26) to (40, 20) -> 90 deg CCW arc (center (45,35), r=sqrt(250)).
            Assert.Equal("Specify second point on arc:", StepPrompt(session, "S"));
            Assert.Equal("Specify end point of arc:", StepPrompt(session, P(32, 26)));
            Assert.Equal(vpclipArcPrompt, StepPrompt(session, P(40, 20)));

            // 5) Radius: radius 20 to (45, 20) (chord 5 -> sweep = 2*asin(2.5/20)) — then close with CLose in arc mode.
            Assert.Equal("Specify radius of arc:", StepPrompt(session, "R"));
            Assert.Equal(
                "Specify endpoint of arc (hold Ctrl to switch direction) or [Angle]:",
                StepPrompt(session, "20")
            );
            Assert.Equal(vpclipArcPrompt, StepPrompt(session, P(45, 20)));

            // Close in arc mode back to (50, 20): tangent leaving radius-20 arc is +asin(0.125), so CLose sweep is -2*asin(0.125).
            Run(session, "CL");
            Assert.False(session.IsRunning);

            DxfPolyline border = Assert.IsType<DxfPolyline>(Entity<DxfViewport>(document, handle).NonRectClipEntity);
            Assert.True(border.Closed);
            Assert.Equal(6, border.NumberOfVertices);
            Near(P(50, 20), border.GetPoint2dAt(0));
            Near(P(70, 40), border.GetPoint2dAt(1));
            Near(P(50, 60), border.GetPoint2dAt(2));
            Near(P(30, 40), border.GetPoint2dAt(3));
            Near(P(40, 20), border.GetPoint2dAt(4));
            Near(P(45, 20), border.GetPoint2dAt(5));
            double quarterTurnBulge = Math.Tan(Math.PI / 8.0);
            double radius20Bulge = Math.Tan(Math.Asin(0.125) / 2.0);
            Assert.Equal(quarterTurnBulge, border.GetBulgeAt(0), 6);
            Assert.Equal(quarterTurnBulge, border.GetBulgeAt(1), 6);
            Assert.Equal(quarterTurnBulge, border.GetBulgeAt(2), 6);
            Assert.Equal(quarterTurnBulge, border.GetBulgeAt(3), 6);
            Assert.Equal(radius20Bulge, border.GetBulgeAt(4), 6);
            Assert.Equal(-radius20Bulge, border.GetBulgeAt(5), 6);
        }

        [Fact]
        public void MviewPolygonal_DrivesSharedBoundaryRoutine_WithArcAndLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];

            Run(session, "MVIEW", "P");
            Assert.Equal("Specify start point:", session.PromptText);
            Assert.Equal("Specify next point or [Arc/Length/Undo]:", StepPrompt(session, P(20, 20)));
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, P(100, 20)));
            Assert.Equal(
                "Enter an arc boundary option or [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo]:",
                StepPrompt(session, "A")
            );
            Assert.Equal(
                "Enter an arc boundary option or [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo]:",
                StepPrompt(session, P(100, 80))
            );
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, "L"));
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, P(20, 80)));
            Run(session, "C");
            Assert.False(session.IsRunning);

            DxfViewport viewport = All<DxfViewport>(document.CurrentSpace).Last();
            Assert.True(viewport.NonRectClipOn);
            DxfPolyline border = Assert.IsType<DxfPolyline>(viewport.NonRectClipEntity);
            Assert.True(border.Closed);
            Assert.Equal(4, border.NumberOfVertices);
            Near(P(20, 20), border.GetPoint2dAt(0));
            Near(P(100, 20), border.GetPoint2dAt(1));
            Near(P(100, 80), border.GetPoint2dAt(2));
            Near(P(20, 80), border.GetPoint2dAt(3));
            Assert.Equal(0.0, border.GetBulgeAt(0), 9);
            Assert.Equal(1.0, border.GetBulgeAt(1), 9);
            Assert.Equal(0.0, border.GetBulgeAt(2), 9);
            Assert.Equal(0.0, border.GetBulgeAt(3), 9);
        }

        [Fact]
        public void VpclipPolygonal_EnterWithFewerThanThreeVertices_SaysSoAndMakesNoClip()
        {
            CadDocument document = WithViewport(out CadCommandSession session, out string handle);
            Run(session, "VPCLIP", new[] { handle }, Enter, P(30, 30), P(80, 30), Enter);

            Assert.Equal("Clip polyline must have at least 3 vertices.", session.History.Last());
            Assert.False(Entity<DxfViewport>(document, handle).NonRectClipOn);
        }

        #endregion

        #region -HATCH draW boundary characterisation

        [Fact]
        public void HatchDrawBoundary_LineArcUndoLengthClosePrompts_AndResultingGeometry()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "W", "Y");
            Assert.Equal("Specify start point:", session.PromptText);

            // First point -> 0 segments, no Close option yet.
            Assert.Equal("Specify next point or [Arc/Length/Undo]:", StepPrompt(session, P(0, 0)));

            // Undo with 0 segments writes message and stays at 0-segment prompt.
            Assert.Equal("Specify next point or [Arc/Length/Undo]:", StepPrompt(session, "U"));
            Assert.Equal("All segments already undone.", session.History.Last());

            // Length: non-positive ignored; positive 40 along east (1,0) -> (40,0).
            Assert.Equal("Specify length of line:", StepPrompt(session, "L"));
            Assert.Equal("Specify next point or [Arc/Length/Undo]:", StepPrompt(session, "0"));
            StepPrompt(session, "L");
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, "40"));

            // Switch to Arc mode -> HATCH prompt has WithoutOr + "Endpoint of arc" + default <Endpoint>.
            Assert.Equal(
                "Enter an arc boundary option [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo/Endpoint of arc] <Endpoint>:",
                StepPrompt(session, "A")
            );

            // Impossible opposite-chord arc -> NoArc writes *Invalid*.
            Assert.Equal(
                "Enter an arc boundary option [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo/Endpoint of arc] <Endpoint>:",
                StepPrompt(session, P(20, 0))
            );
            Assert.Equal("*Invalid*", session.History.Last());

            // Half-circle arc to (40, 40), then Undo -> HATCH returns to LINE mode and resets LastPoint to (40, 0).
            StepPrompt(session, P(40, 40));
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, "U"));
            Near(P(40, 0), session.LastPoint);

            // Re-enter Arc mode, draw half-circle arc to (40, 40), switch to Line, add (0, 40), Close.
            StepPrompt(session, "A");
            StepPrompt(session, P(40, 40));
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, "L"));
            StepPrompt(session, P(0, 40));
            // After Close, HATCH asks for start point of next boundary shape.
            Assert.Equal("Specify start point for new boundary or <Accept>:", StepPrompt(session, "C"));

            // Enter ends draW boundary back to -HATCH main prompt; Enter finishes hatch.
            Run(session, Enter, Enter);
            Assert.False(session.IsRunning);

            DxfPolyline kept = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.True(kept.Closed);
            Assert.Equal(4, kept.NumberOfVertices);
            Near(P(0, 0), kept.GetPoint2dAt(0));
            Near(P(40, 0), kept.GetPoint2dAt(1));
            Near(P(40, 40), kept.GetPoint2dAt(2));
            Near(P(0, 40), kept.GetPoint2dAt(3));
            Assert.Equal(0.0, kept.GetBulgeAt(0), 9);
            Assert.Equal(1.0, kept.GetBulgeAt(1), 9);
            Assert.Equal(0.0, kept.GetBulgeAt(2), 9);
            Assert.Equal(0.0, kept.GetBulgeAt(3), 9);

            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Equal(1, hatch.NumberOfLoops);
            // Area = 40*40 rectangle + semicircle of radius 20 = 1600 + 200*pi.
            Assert.Equal(1600.0 + 200.0 * Math.PI, hatch.Area, 3);
        }

        [Fact]
        public void HatchDrawBoundary_AllArcSubOptions_AndEndpointDefault_PinPromptsAndGeometry()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "W", "Y", P(50, 20));
            // 0 segments in Arc mode -> no CLose keyword.
            Assert.Equal(
                "Enter an arc boundary option [Angle/CEnter/Direction/Line/Radius/Second pt/Undo/Endpoint of arc] <Endpoint>:",
                StepPrompt(session, "A")
            );

            const string hatchArcPrompt =
                "Enter an arc boundary option [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo/Endpoint of arc] <Endpoint>:";

            // 1) Angle
            Assert.Equal("Specify included angle:", StepPrompt(session, "A"));
            Assert.Equal(
                "Specify endpoint of arc (hold Ctrl to switch direction) or [CEnter/Radius]:",
                StepPrompt(session, "90")
            );
            Assert.Equal(hatchArcPrompt, StepPrompt(session, P(70, 40)));

            // 2) CEnter
            Assert.Equal("Specify center point of arc:", StepPrompt(session, "CE"));
            Assert.Equal(
                "Specify endpoint of arc (hold Ctrl to switch direction) or [Angle/Length]:",
                StepPrompt(session, P(50, 40))
            );
            Assert.Equal(hatchArcPrompt, StepPrompt(session, P(50, 60)));

            // 3) Direction
            Assert.Equal("Specify the tangent direction for the start point of arc:", StepPrompt(session, "D"));
            Assert.Equal(
                "Specify endpoint of the arc (hold Ctrl to switch direction):",
                StepPrompt(session, P(40, 60))
            );
            Assert.Equal(hatchArcPrompt, StepPrompt(session, P(30, 40)));

            // 4) Second pt
            Assert.Equal("Specify second point on arc:", StepPrompt(session, "S"));
            Assert.Equal("Specify end point of arc:", StepPrompt(session, P(32, 26)));
            Assert.Equal(hatchArcPrompt, StepPrompt(session, P(40, 20)));

            // 5) Radius
            Assert.Equal("Specify radius of arc:", StepPrompt(session, "R"));
            Assert.Equal(
                "Specify endpoint of arc (hold Ctrl to switch direction) or [Angle]:",
                StepPrompt(session, "20")
            );
            Assert.Equal(hatchArcPrompt, StepPrompt(session, P(45, 20)));

            // Close back to (50, 20) via Enter at arc prompt (Endpoint of arc default ends shape open, reclosed when on start).
            Assert.Equal(hatchArcPrompt, StepPrompt(session, P(50, 20)));
            // Enter answers default "Endpoint of arc" -> ends shape and asks Specify start point for next loop.
            Assert.Equal("Specify start point for new boundary or <Accept>:", StepPrompt(session, Enter));

            Run(session, Enter, Enter);
            Assert.False(session.IsRunning);

            DxfPolyline kept = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.False(kept.Closed);
            Assert.Equal(7, kept.NumberOfVertices);
            Near(P(50, 20), kept.GetPoint2dAt(0));
            Near(P(70, 40), kept.GetPoint2dAt(1));
            Near(P(50, 60), kept.GetPoint2dAt(2));
            Near(P(30, 40), kept.GetPoint2dAt(3));
            Near(P(40, 20), kept.GetPoint2dAt(4));
            Near(P(45, 20), kept.GetPoint2dAt(5));
            Near(P(50, 20), kept.GetPoint2dAt(6));
            double quarterTurnBulge = Math.Tan(Math.PI / 8.0);
            double radius20Bulge = Math.Tan(Math.Asin(0.125) / 2.0);
            Assert.Equal(quarterTurnBulge, kept.GetBulgeAt(0), 6);
            Assert.Equal(quarterTurnBulge, kept.GetBulgeAt(1), 6);
            Assert.Equal(quarterTurnBulge, kept.GetBulgeAt(2), 6);
            Assert.Equal(quarterTurnBulge, kept.GetBulgeAt(3), 6);
            Assert.Equal(radius20Bulge, kept.GetBulgeAt(4), 6);
            Assert.Equal(-radius20Bulge, kept.GetBulgeAt(5), 6);
            Assert.Equal(0.0, kept.GetBulgeAt(6), 9);

            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            // Polygon area 900 + 3*200*(pi/2 - 1) + 125*(pi/2 - 1) + opposite radius-20 arcs cancelling = 175 + 362.5*pi.
            Assert.Equal(175.0 + 362.5 * Math.PI, hatch.Area, 2);
        }

        [Fact]
        public void HatchDrawBoundary_ZeroLengthLineKept_CloseAfterZeroLengthEndsShape_NoSweepArcInvalid_AndCtrlHeldFlipsArc()
        {
            // 1) Zero-length line kept as vertex, then Close completes loop; also no-sweep arc writes *Invalid*; Ctrl held flips arc.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "W", "Y", P(0, 0));
            // Zero-length line (0,0)->(0,0) is kept in HATCH mode.
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, P(0, 0)));
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, P(40, 0)));
            Assert.Equal(
                "Enter an arc boundary option [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo/Endpoint of arc] <Endpoint>:",
                StepPrompt(session, "A")
            );
            // Straight ahead along leaving tangent (+1, 0): sweep == 0 -> *Invalid*.
            Assert.Equal(
                "Enter an arc boundary option [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo/Endpoint of arc] <Endpoint>:",
                StepPrompt(session, P(60, 0))
            );
            Assert.Equal("*Invalid*", session.History.Last());

            // Ctrl held flips the arc direction: leaving west (-1,0) instead of east (+1,0) to (40,40) gives bulge -1 (inward semicircle).
            Assert.True(session.Feed(P(40, 40), false, true));
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, "L"));
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, P(0, 40)));
            Assert.Equal("Specify start point for new boundary or <Accept>:", StepPrompt(session, "C"));

            // 2) Second shape: zero-length line followed immediately by Close ends the shape and adds no loop.
            Assert.Equal("Specify next point or [Arc/Length/Undo]:", StepPrompt(session, P(100, 0)));
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo]:", StepPrompt(session, P(100, 0)));
            Assert.Equal("Specify start point for new boundary or <Accept>:", StepPrompt(session, "C"));

            Run(session, Enter, Enter);
            Assert.False(session.IsRunning);

            DxfPolyline kept = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.True(kept.Closed);
            Assert.Equal(5, kept.NumberOfVertices);
            Near(P(0, 0), kept.GetPoint2dAt(0));
            Near(P(0, 0), kept.GetPoint2dAt(1));
            Near(P(40, 0), kept.GetPoint2dAt(2));
            Near(P(40, 40), kept.GetPoint2dAt(3));
            Near(P(0, 40), kept.GetPoint2dAt(4));
            Assert.Equal(0.0, kept.GetBulgeAt(0), 9);
            Assert.Equal(0.0, kept.GetBulgeAt(1), 9);
            Assert.Equal(-1.0, kept.GetBulgeAt(2), 9);
            Assert.Equal(0.0, kept.GetBulgeAt(3), 9);
            Assert.Equal(0.0, kept.GetBulgeAt(4), 9);

            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Equal(1, hatch.NumberOfLoops);
            // Area = 40*40 rectangle MINUS inward semicircle of radius 20 = 1600 - 200*pi.
            Assert.Equal(1600.0 - 200.0 * Math.PI, hatch.Area, 3);
        }

        #endregion

        #region CIRCLE Ttr and 3P _tan on old-style 2D polyline (DxfPolyline2d)

        private static CadDocument With2dRectangle(double elevation = 0.0)
        {
            var database = new DxfDatabase("AC1027");
            var poly = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0, 0, elevation),
                    new GeoPoint3(50, 0, elevation),
                    new GeoPoint3(50, 30, elevation),
                    new GeoPoint3(0, 30, elevation),
                },
                elevation,
                true,
                0.0,
                0.0,
                null
            );
            database.ModelSpace.AppendEntity(poly);
            return CadDocument.From(database, "poly2d.dxf");
        }

        [Fact]
        public void CircleTtr_TouchesTwoStraightSidesOfA2dPolyline()
        {
            CadDocument document = With2dRectangle();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "CIRCLE", "T", P(25, 0), P(0, 15), "5");

            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Near(new GeoPoint3(5, 5, 0), circle.Center, 1E-6);
            Assert.Equal(5.0, circle.Radius, 6);
        }

        private static CadDocument WithLwRectangle(double elevation = 0.0)
        {
            var database = new DxfDatabase("AC1027");
            var poly = new DxfPolyline { Closed = true, Elevation = elevation };
            poly.AddVertexAt(0, P(0, 0), 0.0, 0.0, 0.0);
            poly.AddVertexAt(1, P(50, 0), 0.0, 0.0, 0.0);
            poly.AddVertexAt(2, P(50, 30), 0.0, 0.0, 0.0);
            poly.AddVertexAt(3, P(0, 30), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(poly);
            return CadDocument.From(database, "lwpoly.dxf");
        }

        [Fact]
        public void CircleTtr_TouchesTwoSidesOfA2dPolylineAtAnElevation_JustAsAnLwpolyline()
        {
            // Measured in AutoCAD 2021 (accoreconsole): both LWPOLYLINE (group 38 = 5) and heavy 2D POLYLINE (vertices Z = 5)
            // put a CIRCLE Ttr touching two of their sides at Z = 5, normal (0, 0, 1).
            CadDocument document = With2dRectangle(elevation: 5.0);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "CIRCLE", "T", P(25, 0), P(0, 15), "5");

            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Near(new GeoPoint3(5, 5, 5), circle.Center, 1E-6);
            Assert.Equal(5.0, circle.Radius, 6);
            Assert.Equal(0.0, (circle.Normal - GeoVector3.ZAxis).Length, 9);
        }

        [Fact]
        public void CircleTtr_OnLwpolylineAndHeavyPolylineAtElevation5_KeepsElevationAndNormalAsInAutoCAD()
        {
            // Measured in AutoCAD 2021 (accoreconsole): LWPOLYLINE (38 = 5) and heavy POLYLINE (vertices Z = 5),
            // CIRCLE Ttr radius 2 -> (10 2.0 2.0 5.0), (40 . 2.0), (210 0.0 0.0 1.0).
            foreach (CadDocument document in new[] { WithLwRectangle(5.0), With2dRectangle(5.0) })
            {
                CadCommandSession session = Session(document);
                session.Tolerance = Tolerance.Default;

                Run(session, "CIRCLE", "T", P(25, 0), P(0, 15), "2");

                DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
                Near(new GeoPoint3(2, 2, 5), circle.Center, 1E-6);
                Assert.Equal(2.0, circle.Radius, 6);
                Assert.Equal(0.0, (circle.Normal - GeoVector3.ZAxis).Length, 9);
            }

            // Mixed straight + arc segments at elevation 5 (both LWPOLYLINE and heavy 2D POLYLINE):
            // AutoCAD 2021: (10 25.8579 15.0 5.0), r = 5.
            var lwDb = new DxfDatabase("AC1027");
            var lwMix = new DxfPolyline { Closed = true, Elevation = 5.0 };
            lwMix.AddVertexAt(0, P(0, 0), 0.0, 0.0, 0.0);
            lwMix.AddVertexAt(1, P(40, 0), 1.0, 0.0, 0.0);
            lwMix.AddVertexAt(2, P(40, 20), 0.0, 0.0, 0.0);
            lwMix.AddVertexAt(3, P(0, 20), 0.0, 0.0, 0.0);
            lwDb.ModelSpace.AppendEntity(lwMix);

            var heavyDb = new DxfDatabase("AC1027");
            heavyDb.ModelSpace.AppendEntity(
                new DxfPolyline2d(
                    DxfPoly2dType.SimplePoly,
                    new[]
                    {
                        new GeoPoint3(0, 0, 5),
                        new GeoPoint3(40, 0, 5),
                        new GeoPoint3(40, 20, 5),
                        new GeoPoint3(0, 20, 5),
                    },
                    5.0,
                    true,
                    0.0,
                    0.0,
                    new[] { 0.0, 1.0, 0.0, 0.0 }
                )
            );

            foreach (DxfDatabase db in new[] { lwDb, heavyDb })
            {
                CadDocument doc = CadDocument.From(db, "mix5.dxf");
                CadCommandSession session = Session(doc);
                session.Tolerance = Tolerance.Default;

                Run(session, "CIRCLE", "T", P(50, 10), P(20, 20), "5");

                DxfCircle circle = Assert.Single(All<DxfCircle>(doc.ModelSpace));
                Near(new GeoPoint3(40.0 - Math.Sqrt(200.0), 15.0, 5.0), circle.Center, 1E-6);
                Assert.Equal(5.0, circle.Radius, 6);
                Assert.Equal(0.0, (circle.Normal - GeoVector3.ZAxis).Length, 9);
            }
        }

        [Theory]
        [InlineData(0.0, 0.0, 0.0, true)]
        [InlineData(0.0, 0.0, 0.0, false)]
        [InlineData(3.0, 0.0, 3.0, true)]
        [InlineData(3.0, 0.0, 3.0, false)]
        [InlineData(0.0, 4.0, 4.0, true)]
        [InlineData(3.0, 4.0, 7.0, true)]
        public void CircleTtr_WhenTwoObjectsDifferInElevation_FallsBackToUcsPlusElevationInEitherOrder(
            double ucsZ,
            double elevation,
            double expectedZ,
            bool polylineFirst
        )
        {
            // Measured in AutoCAD 2021 (accoreconsole): LWPOLYLINE at Z=5 + vertical LINE at x=60, Z=0, radius 5 ->
            // center (55, 5, ucsZ + elevation) regardless of pick order.
            CadDocument document = WithLwRectangle(5.0);
            document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(60, -10, 0), new GeoPoint3(60, 40, 0)));
            document.Database.Elevation = elevation;

            if (ucsZ != 0.0)
            {
                document.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0, 0, ucsZ), GeoVector3.XAxis, GeoVector3.YAxis));
            }

            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            GeoPoint2 first = polylineFirst ? P(25, 0) : P(60, 15);
            GeoPoint2 second = polylineFirst ? P(60, 15) : P(25, 0);
            Run(session, "CIRCLE", "T", first, second, "5");

            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Near(new GeoPoint3(55, 5, expectedZ), circle.Center, 1E-6);
            Assert.Equal(5.0, circle.Radius, 6);
            Assert.Equal(0.0, (circle.Normal - GeoVector3.ZAxis).Length, 9);
        }

        [Fact]
        public void CircleTtr_InUcsWithOriginAtZ3_KeepsCommonObjectElevationAndPlainCircleUsesUcsZ()
        {
            // Measured in AutoCAD 2021 (accoreconsole): UCS Origin (0,0,3), ELEVATION=0:
            // - LWPOLYLINE at WCS Z=5 -> CIRCLE Ttr puts circle at WCS Z=5 (also when UCS rotated 90 deg about Z).
            // - LWPOLYLINE at WCS Z=0 -> CIRCLE Ttr puts circle at WCS Z=0.
            // - Plain CIRCLE center (10,10) r=2 -> WCS Z=3.
            CadDocument doc5 = WithLwRectangle(5.0);
            doc5.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0, 0, 3), GeoVector3.XAxis, GeoVector3.YAxis));
            CadCommandSession s5 = Session(doc5);
            s5.Tolerance = Tolerance.Default;
            Run(s5, "CIRCLE", "T", P(25, 0), P(0, 15), "2");
            Near(new GeoPoint3(2, 2, 5), Assert.Single(All<DxfCircle>(doc5.ModelSpace)).Center, 1E-6);

            // Same under UCS origin (0,0,3) rotated 90 deg around Z.
            CadDocument docRot = WithLwRectangle(5.0);
            docRot.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0, 0, 3), GeoVector3.YAxis, -GeoVector3.XAxis));
            CadCommandSession sRot = Session(docRot);
            sRot.Tolerance = Tolerance.Default;
            Run(sRot, "CIRCLE", "T", P(25, 0), P(0, 15), "2");
            Near(new GeoPoint3(2, 2, 5), Assert.Single(All<DxfCircle>(docRot.ModelSpace)).Center, 1E-6);

            // LWPOLYLINE at WCS Z=0 under UCS origin (0,0,3) keeps Z=0.
            CadDocument doc0 = WithLwRectangle(0.0);
            doc0.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0, 0, 3), GeoVector3.XAxis, GeoVector3.YAxis));
            CadCommandSession s0 = Session(doc0);
            s0.Tolerance = Tolerance.Default;
            Run(s0, "CIRCLE", "T", P(25, 0), P(0, 15), "2");
            Near(new GeoPoint3(2, 2, 0), Assert.Single(All<DxfCircle>(doc0.ModelSpace)).Center, 1E-6);

            // Plain CIRCLE under UCS origin (0,0,3) uses UCS Z=3.
            CadDocument docPlain = Blank();
            docPlain.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0, 0, 3), GeoVector3.XAxis, GeoVector3.YAxis));
            CadCommandSession sPlain = Session(docPlain);
            sPlain.Tolerance = Tolerance.Default;
            Run(sPlain, "CIRCLE", P(10, 10), "2");
            Near(new GeoPoint3(10, 10, 3), Assert.Single(All<DxfCircle>(docPlain.ModelSpace)).Center, 1E-6);
        }

        [Fact]
        public void Circle2PAtElevation4AndDiameterInUcsAtZ3WithElevation4_LandOnUcsZPlusElevation()
        {
            // The construction plane UCS.Origin.Z + ELEVATION, as for the plain CIRCLE above (AutoCAD 2021).
            CadDocument twoPoints = Blank();
            twoPoints.Database.Elevation = 4.0;
            CadCommandSession s2 = Session(twoPoints);
            s2.Tolerance = Tolerance.Default;
            Run(s2, "CIRCLE", "2P", P(0, 0), P(10, 0));
            DxfCircle c2 = Assert.Single(All<DxfCircle>(twoPoints.ModelSpace));
            Near(new GeoPoint3(5, 0, 4), c2.Center, 1E-6);
            Assert.Equal(5.0, c2.Radius, 6);

            CadDocument diameter = Blank();
            diameter.Database.Elevation = 4.0;
            diameter.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0, 0, 3), GeoVector3.XAxis, GeoVector3.YAxis));
            CadCommandSession sD = Session(diameter);
            sD.Tolerance = Tolerance.Default;
            Run(sD, "CIRCLE", P(10, 10), "D", "4");
            DxfCircle cD = Assert.Single(All<DxfCircle>(diameter.ModelSpace));
            Near(new GeoPoint3(10, 10, 7), cD.Center, 1E-6);
            Assert.Equal(2.0, cD.Radius, 6);
        }

        [Fact]
        public void Circle3P_WithTanSnaps_MatchesAutoCadElevationRulesForCommonMixedAndPointFirstInputs()
        {
            // Measured in AutoCAD 2021 (accoreconsole):
            // 1. 3 _tan on LWPOLYLINE or heavy 2D POLYLINE at Z=5 (under WCS or UCS Z=3) -> Z=5.
            foreach (CadDocument doc in new[] { WithLwRectangle(5.0), With2dRectangle(5.0) })
            {
                doc.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0, 0, 3), GeoVector3.XAxis, GeoVector3.YAxis));
                CadCommandSession session = Session(doc);
                session.Tolerance = Tolerance.Default;
                Run(session, "CIRCLE", "3P", "_tan", P(25, 0), "_tan", P(0, 15), "_tan", P(25, 30));
                DxfCircle circle = Assert.Single(All<DxfCircle>(doc.ModelSpace));
                Near(new GeoPoint3(15, 15, 5), circle.Center, 1E-6);
                Assert.Equal(15.0, circle.Radius, 6);
            }

            // 2. _tan Z=5 first + _tan Z=5 + plain point (under UCS Z=3) -> Z=5.
            CadDocument docTanFirst = WithLwRectangle(5.0);
            docTanFirst.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0, 0, 3), GeoVector3.XAxis, GeoVector3.YAxis));
            CadCommandSession sTanFirst = Session(docTanFirst);
            sTanFirst.Tolerance = Tolerance.Default;
            Run(sTanFirst, "CIRCLE", "3P", "_tan", P(25, 0), "_tan", P(0, 15), P(10, 10));
            Assert.Equal(5.0, Assert.Single(All<DxfCircle>(docTanFirst.ModelSpace)).Center.Z, 6);

            // 3. Plain point first + _tan Z=5 + _tan Z=5 (under UCS Z=3) -> Z=3 (first point fixes Z).
            CadDocument docPtFirst = WithLwRectangle(5.0);
            docPtFirst.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0, 0, 3), GeoVector3.XAxis, GeoVector3.YAxis));
            CadCommandSession sPtFirst = Session(docPtFirst);
            sPtFirst.Tolerance = Tolerance.Default;
            Run(sPtFirst, "CIRCLE", "3P", P(10, 10), "_tan", P(25, 0), "_tan", P(0, 15));
            Assert.Equal(3.0, Assert.Single(All<DxfCircle>(docPtFirst.ModelSpace)).Center.Z, 6);

            // 4. _tan Z=5 first + two plain points (under UCS Z=3) -> Z=5.
            CadDocument docOneTan = WithLwRectangle(5.0);
            docOneTan.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0, 0, 3), GeoVector3.XAxis, GeoVector3.YAxis));
            CadCommandSession sOneTan = Session(docOneTan);
            sOneTan.Tolerance = Tolerance.Default;
            Run(sOneTan, "CIRCLE", "3P", "_tan", P(25, 0), P(10, 10), P(20, 10));
            Near(new GeoPoint3(15, 6.25, 5), Assert.Single(All<DxfCircle>(docOneTan.ModelSpace)).Center, 1E-6);

            // 5. Three _tan lines at differing Z (5, 5, 9) under UCS Z=3 -> falls back to UCS Z=3.
            var dbMixed = new DxfDatabase("AC1027");
            dbMixed.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 5), new GeoPoint3(50, 0, 5)));
            dbMixed.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 5), new GeoPoint3(0, 30, 5)));
            dbMixed.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 30, 9), new GeoPoint3(50, 30, 9)));
            CadDocument docMixed = CadDocument.From(dbMixed, "mixed3p.dxf");
            docMixed.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0, 0, 3), GeoVector3.XAxis, GeoVector3.YAxis));
            CadCommandSession sMixed = Session(docMixed);
            sMixed.Tolerance = Tolerance.Default;
            Run(sMixed, "CIRCLE", "3P", "_tan", P(25, 0), "_tan", P(0, 15), "_tan", P(25, 30));
            Near(new GeoPoint3(15, 15, 3), Assert.Single(All<DxfCircle>(docMixed.ModelSpace)).Center, 1E-6);
        }

        [Fact]
        public void CircleTtr_TouchesACurveFitAndSplineFit2dPolylineAtElevation()
        {
            var database = new DxfDatabase("AC1027");
            var fitted = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0, 0, 5),
                    new GeoPoint3(20, 0, 5),
                    new GeoPoint3(20, 20, 5),
                    new GeoPoint3(0, 20, 5),
                },
                5.0,
                true,
                0.0,
                0.0,
                null
            );
            database.ModelSpace.AppendEntity(fitted);
            fitted.CurveFit();

            var splined = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(100, 0, 5),
                    new GeoPoint3(150, 0, 5),
                    new GeoPoint3(150, 30, 5),
                    new GeoPoint3(100, 30, 5),
                },
                5.0,
                false,
                0.0,
                0.0,
                null
            );
            database.ModelSpace.AppendEntity(splined);
            splined.SplineFit();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(-10, 40, 0), new GeoPoint3(160, 40, 0)));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(90, -15, 5), new GeoPoint3(160, -15, 5)));

            CadDocument document = CadDocument.From(database, "poly2d_fit.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            // Curve-fit 2D polyline at elevation 5 (top around y=24.14) + line at y=40, Z=0 -> mismatched Z falls back to 0.
            GeoPoint3 onFit = fitted.GetClosestPointTo(new GeoPoint3(10, 25, 5), false);
            Run(session, "CIRCLE", "T", P(onFit.X, onFit.Y), P(10, 40), "10");
            DxfCircle fitCircle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Assert.Equal(10.0, fitCircle.Radius, 6);
            Assert.Equal(0.0, fitCircle.Center.Z, 6);

            // Spline-fit 2D polyline at elevation 5 + line at y=40, Z=0 -> mismatched Z falls back to 0.
            GeoPoint3 onSpline = splined.GetClosestPointTo(new GeoPoint3(125, 0, 5), false);
            Run(session, "CIRCLE", "T", P(onSpline.X, onSpline.Y), P(125, 40), "15");
            Assert.Equal(2, All<DxfCircle>(document.ModelSpace).Count);
            DxfCircle splineMixed = All<DxfCircle>(document.ModelSpace).Last();
            Assert.Equal(15.0, splineMixed.Radius, 6);
            Assert.Equal(0.0, splineMixed.Center.Z, 6);

            // Spline-fit 2D polyline at elevation 5 + line at y=-15, Z=5 -> matching Z keeps Z=5.
            Run(session, "CIRCLE", "T", P(onSpline.X, onSpline.Y), P(125, -15), "10");
            Assert.Equal(3, All<DxfCircle>(document.ModelSpace).Count);
            DxfCircle splineAt5 = All<DxfCircle>(document.ModelSpace).Last();
            Assert.Equal(10.0, splineAt5.Radius, 6);
            Assert.Equal(5.0, splineAt5.Center.Z, 6);
        }

        [Fact]
        public void CircleTtr_TouchesAnArcSegmentOfA2dPolyline_AndALine()
        {
            var database = new DxfDatabase("AC1027");
            var poly = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(10, 0, 0), new GeoPoint3(-10, 0, 0) },
                0.0,
                false,
                0.0,
                0.0,
                new[] { 1.0, 0.0 }
            );
            database.ModelSpace.AppendEntity(poly);
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(-20, 20, 0), new GeoPoint3(30, 20, 0)));
            CadDocument document = CadDocument.From(database, "poly2d_arc.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "CIRCLE", "T", P(0, 10), P(0, 20), "5");

            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Near(new GeoPoint3(0, 15, 0), circle.Center, 1E-6);
            Assert.Equal(5.0, circle.Radius, 6);
        }

        [Fact]
        public void Circle3P_TanSnap_TouchesThreeSidesOfA2dPolyline()
        {
            CadDocument document = With2dRectangle();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "CIRCLE", "3P", "_tan", P(25, 0), "_tan", P(0, 15), "_tan", P(25, 30));

            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Near(new GeoPoint3(15, 15, 0), circle.Center, 1E-6);
            Assert.Equal(15.0, circle.Radius, 6);
        }

        private static DxfPolyline2d MixedHeavyPolyline() =>
            new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(40, 0, 0),
                    new GeoPoint3(40, 20, 0),
                    new GeoPoint3(0, 20, 0),
                },
                0.0,
                true,
                0.0,
                0.0,
                new[] { 0.0, 1.0, 0.0, 0.0 }
            );

        [Fact]
        public void CircleTtr_TouchesStraightAndArcSegmentsOfAClosedMixed2dPolylineAsInAutoCAD()
        {
            // Measured in AutoCAD 2021 (-PLINE 0,0 40,0 A 40,20 L 0,20 C + CONVERTPOLY Heavy + LINE -10,25 70,25):
            // two straight sides -> (5, 5), r=5; arc (50,10) + line (50,25) -> (51.1803, 20), r=5;
            // arc (50,10) + top straight side (20,20) -> (25.8579, 15), r=5.
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(MixedHeavyPolyline());
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(-10, 25, 0), new GeoPoint3(70, 25, 0)));
            CadDocument document = CadDocument.From(database, "poly2d_mixed.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "CIRCLE", "T", P(20, 0), P(0, 10), "5");
            DxfCircle twoLines = All<DxfCircle>(document.ModelSpace).Last();
            Near(new GeoPoint3(5, 5, 0), twoLines.Center, 1E-6);
            Assert.Equal(5.0, twoLines.Radius, 6);

            Run(session, "CIRCLE", "T", P(50, 10), P(50, 25), "5");
            DxfCircle arcAndLine = All<DxfCircle>(document.ModelSpace).Last();
            Near(new GeoPoint3(40.0 + Math.Sqrt(125.0), 20.0, 0.0), arcAndLine.Center, 1E-6);
            Assert.Equal(5.0, arcAndLine.Radius, 6);

            Run(session, "CIRCLE", "T", P(50, 10), P(20, 20), "5");
            DxfCircle arcAndPolyLine = All<DxfCircle>(document.ModelSpace).Last();
            Near(new GeoPoint3(40.0 - Math.Sqrt(200.0), 15.0, 0.0), arcAndPolyLine.Center, 1E-6);
            Assert.Equal(5.0, arcAndPolyLine.Radius, 6);

            // Explicit TAN override at CIRCLE Ttr's deferred-tangent prompts passes through cleanly as in AutoCAD.
            session.Feed("CIRCLE");
            session.Feed("T");
            session.SnapOverride = CadSnapModes.Tangent;
            session.Feed("20,0");
            session.SnapOverride = CadSnapModes.Tangent;
            session.Feed("0,10");
            session.Feed("5");
            Assert.False(session.IsRunning);
            DxfCircle withExplicitTan = All<DxfCircle>(document.ModelSpace).Last();
            Near(new GeoPoint3(5, 5, 0), withExplicitTan.Center, 1E-6);
            Assert.Equal(5.0, withExplicitTan.Radius, 6);
        }

        [Fact]
        public void Circle3P_AndLine_TanSnap_TouchArcSegmentsOfA2dPolylineAsInAutoCAD()
        {
            // Measured in AutoCAD 2021 on the same heavy 2D polyline:
            // CIRCLE 3P _tan 20,0 _tan 50,10 _tan 20,20 -> center (20, 10), r=10;
            // LINE 60,30 _tan 50,10 -> end (49.114378, 5.885622).
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(MixedHeavyPolyline());
            CadDocument document = CadDocument.From(database, "poly2d_tan.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "CIRCLE", "3P", "_tan", P(20, 0), "_tan", P(50, 10), "_tan", P(20, 20));
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            Near(new GeoPoint3(20, 10, 0), circle.Center, 1E-6);
            Assert.Equal(10.0, circle.Radius, 6);

            session.Feed("LINE");
            session.Feed("60,30");
            session.SnapOverride = CadSnapModes.Tangent;
            session.Feed("50,10");
            session.Feed(string.Empty);
            Assert.False(session.IsRunning);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            double angle = Math.Atan2(20.0, 20.0) - Math.Acos(10.0 / Math.Sqrt(800.0));
            var expectedTan = new GeoPoint3(40.0 + 10.0 * Math.Cos(angle), 10.0 + 10.0 * Math.Sin(angle), 0.0);
            Near(new GeoPoint3(60, 30, 0), line.StartPoint, 1E-6);
            Near(expectedTan, line.EndPoint, 1E-4);

            // Live ObjectSnap Tangent mode also snaps to the arc segment of the heavy 2D polyline.
            var snap = new ObjectSnap(Tolerance.Default) { IsOn = true, Override = CadSnapModes.Tangent };
            CadSnapResult live = snap.Snap(
                document.GetPickIndex(document.ModelSpace),
                new GeoPoint2(50, 10),
                2.0,
                new GeoPoint2(60, 30)
            );
            Assert.Equal(CadSnapKind.Tangent, live.Kind);
            Assert.Equal(expectedTan.X, live.Point.X, 4);
            Assert.Equal(expectedTan.Y, live.Point.Y, 4);
        }

        #endregion
    }
}
