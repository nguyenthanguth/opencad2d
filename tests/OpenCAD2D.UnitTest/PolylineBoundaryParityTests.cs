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
    /// AutoCAD 2021 parity tests for the shared polygon-boundary prompt loop of VPCLIP/MVIEW Polygonal and -HATCH draW
    /// boundary (measured via headless accoreconsole in <c>.claude/tmp/misc37-acad</c>): unified Arc prompt wording and
    /// Undo-to-Line transition, initial tangent from <see cref="CadCommandSession.LastSegment"/>, zero/negative Length and
    /// LASTPOINT update, duplicate line vertices and degenerate arc refusals, Close/CLose when already at the start point,
    /// and VPCLIP/MVIEW vertex-count and Arc-Enter closing rules.
    /// </summary>
    public sealed class PolylineBoundaryParityTests
    {
        private const string ArcPromptFirst =
            "Enter an arc boundary option [Angle/CEnter/Direction/Line/Radius/Second pt/Undo/Endpoint of arc] <Endpoint>:";
        private const string ArcPromptLater =
            "Enter an arc boundary option [Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo/Endpoint of arc] <Endpoint>:";
        private const string LinePromptFirst = "Specify next point or [Arc/Length/Undo]:";
        private const string LinePromptLater = "Specify next point or [Arc/Close/Length/Undo]:";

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

        [Fact]
        public void VpclipAndMviewPolygonal_ArcPromptAndUndoInArcMode_MatchAutoCad2021()
        {
            // VPCLIP Polygonal: 0-segment Arc prompt includes Endpoint of arc / <Endpoint>; Undo at 0 segments stays in Arc;
            // Undo after an arc segment removes it, resets LastPoint, and returns to Line mode.
            CadDocument vpDoc = WithViewport(out CadCommandSession vpSession, out string handle);
            Run(vpSession, "VPCLIP", new[] { handle }, Enter, P(20, 20));
            Assert.Equal(ArcPromptFirst, StepPrompt(vpSession, "A"));
            Assert.Equal(ArcPromptFirst, StepPrompt(vpSession, "U"));
            Assert.Equal("All segments already undone.", vpSession.History.Last());

            Assert.Equal(LinePromptFirst, StepPrompt(vpSession, "L"));
            Assert.Equal(LinePromptLater, StepPrompt(vpSession, P(60, 20)));
            Assert.Equal(ArcPromptLater, StepPrompt(vpSession, "A"));
            Assert.Equal(ArcPromptLater, StepPrompt(vpSession, P(60, 60)));
            Assert.Equal(LinePromptLater, StepPrompt(vpSession, "U"));
            Near(P(60, 20), vpSession.LastPoint);
            Run(vpSession, P(20, 60), "C");
            Assert.False(vpSession.IsRunning);
            Assert.True(Entity<DxfViewport>(vpDoc, handle).NonRectClipOn);

            // MVIEW Polygonal: Undo from 1 arc segment back to 0 segments returns to 0-segment Line prompt (no Close).
            CadDocument mvDoc = Blank();
            CadCommandSession mvSession = Session(mvDoc);
            mvSession.Tolerance = Tolerance.Default;
            mvDoc.CurrentSpace = mvDoc.Spaces[1];

            Run(mvSession, "MVIEW", "P", P(20, 20));
            Assert.Equal(ArcPromptFirst, StepPrompt(mvSession, "A"));
            Assert.Equal(ArcPromptLater, StepPrompt(mvSession, P(20, 60)));
            Assert.Equal(LinePromptFirst, StepPrompt(mvSession, "U"));
            Run(mvSession, Esc);
        }

        [Fact]
        public void VpclipAndMviewPolygonal_InitialTangentFollowsLastSegment_AsAutoCad2021()
        {
            // MVIEW Polygonal after a vertical line (0,0)->(0,10): Length 40 goes north to (20,60).
            CadDocument mvDoc = Blank();
            CadCommandSession mvSession = Session(mvDoc);
            mvSession.Tolerance = Tolerance.Default;
            mvDoc.CurrentSpace = mvDoc.Spaces[1];

            Run(mvSession, "LINE", P(0, 0), P(0, 10), Enter);
            Run(mvSession, "MVIEW", "P", P(20, 20), "L", "40", P(60, 60), Enter);

            DxfViewport mv = All<DxfViewport>(mvDoc.CurrentSpace).Last();
            DxfPolyline mvBorder = Assert.IsType<DxfPolyline>(mv.NonRectClipEntity);
            Assert.Equal(3, mvBorder.NumberOfVertices);
            Near(P(20, 20), mvBorder.GetPoint2dAt(0));
            Near(P(20, 60), mvBorder.GetPoint2dAt(1));
            Near(P(60, 60), mvBorder.GetPoint2dAt(2));

            // VPCLIP Polygonal after a vertical line: first Arc straight north (920,20)->(920,60) has 0 sweep -> *Invalid*.
            WithViewport(out CadCommandSession vpSession, out string handle);
            Run(vpSession, "LINE", P(900, 0), P(900, 10), Enter);
            Run(vpSession, "VPCLIP", new[] { handle }, Enter, P(920, 20), "A", P(920, 60));

            Assert.Equal("*Invalid*", vpSession.History.Last());
            Assert.Equal(ArcPromptFirst, vpSession.PromptText);
            Run(vpSession, Esc);
        }

        [Fact]
        public void VpclipAndHatchDrawBoundary_LengthZeroNegativeAndLastPoint_MatchAutoCad2021()
        {
            // 1) -HATCH draW boundary after a vertical line: Length 0 adds duplicate vertex and resets tangent to +X;
            //    Length -10 goes west to (10,20) and reverses tangent to -X; Length 40 goes west to (-30,20) and sets LASTPOINT;
            //    @0,20 goes north from (-30,20) to (-30,40).
            CadDocument hDoc = Blank();
            CadCommandSession hSession = Session(hDoc);
            hSession.Tolerance = Tolerance.Default;

            Run(hSession, "LINE", P(0, 0), P(0, 10), Enter);
            Run(hSession, "-HATCH", "W", "Y", P(20, 20));
            Assert.Equal("Specify length of line:", StepPrompt(hSession, "L"));
            Assert.Equal(LinePromptLater, StepPrompt(hSession, "0"));
            Assert.Equal("Specify length of line:", StepPrompt(hSession, "L"));
            Assert.Equal(LinePromptLater, StepPrompt(hSession, "-10"));
            Assert.Equal("Specify length of line:", StepPrompt(hSession, "L"));
            Assert.Equal(LinePromptLater, StepPrompt(hSession, "40"));
            Near(P(-30, 20), hSession.LastPoint);
            Run(hSession, "@0,20", "C", Enter, Enter);

            DxfPolyline hPl = Assert.Single(All<DxfPolyline>(hDoc.ModelSpace));
            Assert.True(hPl.Closed);
            Assert.Equal(5, hPl.NumberOfVertices);
            Near(P(20, 20), hPl.GetPoint2dAt(0));
            Near(P(20, 20), hPl.GetPoint2dAt(1));
            Near(P(10, 20), hPl.GetPoint2dAt(2));
            Near(P(-30, 20), hPl.GetPoint2dAt(3));
            Near(P(-30, 40), hPl.GetPoint2dAt(4));

            // 2) MVIEW Polygonal with the exact same sequence produces the identical vertices.
            CadDocument mDoc = Blank();
            CadCommandSession mSession = Session(mDoc);
            mSession.Tolerance = Tolerance.Default;
            mDoc.CurrentSpace = mDoc.Spaces[1];

            Run(mSession, "LINE", P(0, 0), P(0, 10), Enter);
            Run(mSession, "MVIEW", "P", P(20, 20), "L", "0", "L", "-10", "L", "40", "@0,20", Enter);

            DxfPolyline mPl = Assert.IsType<DxfPolyline>(All<DxfViewport>(mDoc.CurrentSpace).Last().NonRectClipEntity);
            Assert.True(mPl.Closed);
            Assert.Equal(5, mPl.NumberOfVertices);
            Near(P(20, 20), mPl.GetPoint2dAt(0));
            Near(P(20, 20), mPl.GetPoint2dAt(1));
            Near(P(10, 20), mPl.GetPoint2dAt(2));
            Near(P(-30, 20), mPl.GetPoint2dAt(3));
            Near(P(-30, 40), mPl.GetPoint2dAt(4));
        }

        [Fact]
        public void VpclipPolygonal_DuplicateLinePointKept_AndDegenerateArcSaysInvalid_AsAutoCad2021()
        {
            CadDocument document = WithViewport(out CadCommandSession session, out string handle);

            // Duplicate point after a vertical line resets tangent to +X, as AutoCAD 2021 does.
            Run(session, "LINE", P(0, 0), P(0, 10), Enter);
            Run(session, "VPCLIP", new[] { handle }, Enter, P(320, 20));
            Assert.Equal(LinePromptLater, StepPrompt(session, P(320, 20)));
            Assert.DoesNotContain("Invalid point: a segment needs two points apart.", session.History);

            // Length 40 after duplicate point goes east to (360, 20).
            Assert.Equal("Specify length of line:", StepPrompt(session, "L"));
            Assert.Equal(LinePromptLater, StepPrompt(session, "40"));

            // In Arc mode: duplicate point, straight-ahead (0 sweep), and opposite chord all write *Invalid*.
            Assert.Equal(ArcPromptLater, StepPrompt(session, "A"));
            Assert.Equal(ArcPromptLater, StepPrompt(session, P(360, 20)));
            Assert.Equal("*Invalid*", session.History.Last());
            Assert.Equal(ArcPromptLater, StepPrompt(session, P(380, 20)));
            Assert.Equal("*Invalid*", session.History.Last());
            Assert.Equal(ArcPromptLater, StepPrompt(session, P(340, 20)));
            Assert.Equal("*Invalid*", session.History.Last());

            Run(session, P(360, 60), "L", P(320, 60), "C");
            Assert.False(session.IsRunning);

            DxfPolyline border = Assert.IsType<DxfPolyline>(Entity<DxfViewport>(document, handle).NonRectClipEntity);
            Assert.True(border.Closed);
            Assert.Equal(5, border.NumberOfVertices);
            Near(P(320, 20), border.GetPoint2dAt(0));
            Near(P(320, 20), border.GetPoint2dAt(1));
            Near(P(360, 20), border.GetPoint2dAt(2));
            Near(P(360, 60), border.GetPoint2dAt(3));
            Near(P(320, 60), border.GetPoint2dAt(4));
            Assert.Equal(1.0, border.GetBulgeAt(2), 9);
        }

        [Fact]
        public void VpclipAndHatchDrawBoundary_CloseWhenAlreadyAtStartPoint_ClosesInLineAndArcMode()
        {
            // 1) -HATCH draW: Line Close when already at start point.
            CadDocument hLineDoc = Blank();
            CadCommandSession hLine = Session(hLineDoc);
            hLine.Tolerance = Tolerance.Default;
            Run(hLine, "-HATCH", "W", "Y", P(0, 0), P(40, 0), P(40, 40), P(0, 0), "C");
            Assert.Equal("Specify start point for new boundary or <Accept>:", hLine.PromptText);
            Run(hLine, Enter, Enter);
            DxfPolyline hLinePl = Assert.Single(All<DxfPolyline>(hLineDoc.ModelSpace));
            Assert.True(hLinePl.Closed);
            Assert.Equal(4, hLinePl.NumberOfVertices);
            Near(P(0, 0), hLinePl.GetPoint2dAt(3));
            Assert.Equal(800.0, Assert.Single(All<DxfHatch>(hLineDoc.ModelSpace)).Area, 6);

            // 2) -HATCH draW: Arc CLose when already at start point.
            CadDocument hArcDoc = Blank();
            CadCommandSession hArc = Session(hArcDoc);
            hArc.Tolerance = Tolerance.Default;
            Run(hArc, "-HATCH", "W", "Y", P(0, 0), P(40, 0), P(40, 40), P(0, 0), "A", "CL");
            Assert.Equal("Specify start point for new boundary or <Accept>:", hArc.PromptText);
            Run(hArc, Enter, Enter);
            DxfPolyline hArcPl = Assert.Single(All<DxfPolyline>(hArcDoc.ModelSpace));
            Assert.True(hArcPl.Closed);
            Assert.Equal(4, hArcPl.NumberOfVertices);
            Assert.Equal(0.0, hArcPl.GetBulgeAt(3), 9);
            Assert.Equal(800.0, Assert.Single(All<DxfHatch>(hArcDoc.ModelSpace)).Area, 6);

            // 3) VPCLIP Polygonal: Line Close when already at start point.
            CadDocument vpLineDoc = WithViewport(out CadCommandSession vpLine, out string vpLineHandle);
            Run(vpLine, "VPCLIP", new[] { vpLineHandle }, Enter, P(20, 20), P(60, 20), P(60, 60), P(20, 20), "C");
            Assert.False(vpLine.IsRunning);
            DxfPolyline vpLinePl = Assert.IsType<DxfPolyline>(
                Entity<DxfViewport>(vpLineDoc, vpLineHandle).NonRectClipEntity
            );
            Assert.True(vpLinePl.Closed);
            Assert.Equal(4, vpLinePl.NumberOfVertices);

            // 4) MVIEW Polygonal: Arc CLose when already at start point.
            CadDocument mvArcDoc = Blank();
            CadCommandSession mvArc = Session(mvArcDoc);
            mvArc.Tolerance = Tolerance.Default;
            mvArcDoc.CurrentSpace = mvArcDoc.Spaces[1];
            Run(mvArc, "MVIEW", "P", P(20, 20), P(60, 20), P(60, 60), P(20, 20), "A", "CL");
            Assert.False(mvArc.IsRunning);
            DxfPolyline mvArcPl = Assert.IsType<DxfPolyline>(
                All<DxfViewport>(mvArcDoc.CurrentSpace).Last().NonRectClipEntity
            );
            Assert.True(mvArcPl.Closed);
            Assert.Equal(4, mvArcPl.NumberOfVertices);
            Assert.Equal(0.0, mvArcPl.GetBulgeAt(3), 9);
        }

        [Fact]
        public void VpclipAndMviewPolygonal_VertexCountAndArcEnterClosing_MatchAutoCad2021()
        {
            // 1) 1 vertex + Enter (Line and Arc) exits quietly with no 3-vertex error message.
            CadDocument doc1 = WithViewport(out CadCommandSession s1, out string h1);
            Run(s1, "VPCLIP", new[] { h1 }, Enter, P(20, 20), Enter);
            Assert.False(s1.IsRunning);
            Assert.DoesNotContain("Clip polyline must have at least 3 vertices.", s1.History);
            Assert.False(Entity<DxfViewport>(doc1, h1).NonRectClipOn);

            Run(s1, "VPCLIP", new[] { h1 }, Enter, P(20, 20), "A", Enter);
            Assert.False(s1.IsRunning);
            Assert.DoesNotContain("Clip polyline must have at least 3 vertices.", s1.History);
            Assert.False(Entity<DxfViewport>(doc1, h1).NonRectClipOn);

            // 2) 2 vertices + Close (Line), 2 vertices + Arc + Enter, and 2 vertices + valid Arc + CLose
            //    all report "Clip polyline must have at least 3 vertices." and make no clip.
            CadDocument doc2 = WithViewport(out CadCommandSession s2, out string h2);
            Run(s2, "VPCLIP", new[] { h2 }, Enter, P(20, 20), P(60, 20), "C");
            Assert.False(s2.IsRunning);
            Assert.Equal("Clip polyline must have at least 3 vertices.", s2.History.Last());
            Assert.False(Entity<DxfViewport>(doc2, h2).NonRectClipOn);

            Run(s2, "VPCLIP", new[] { h2 }, Enter, P(20, 20), P(60, 20), "A", Enter);
            Assert.False(s2.IsRunning);
            Assert.Contains("Clip polyline must have at least 3 vertices.", s2.History);
            Assert.False(Entity<DxfViewport>(doc2, h2).NonRectClipOn);

            Run(s2, "VPCLIP", new[] { h2 }, Enter, P(20, 20), "A", P(60, 60), "CL");
            Assert.False(s2.IsRunning);
            Assert.Equal("Clip polyline must have at least 3 vertices.", s2.History.Last());
            Assert.False(Entity<DxfViewport>(doc2, h2).NonRectClipOn);

            // 3) 3 vertices + Arc + Enter closes with the tangent closing arc (bulge tan(pi/8)).
            CadDocument doc3 = WithViewport(out CadCommandSession s3, out string h3);
            Run(s3, "VPCLIP", new[] { h3 }, Enter, P(20, 20), P(60, 20), "A", P(60, 60), Enter);
            Assert.False(s3.IsRunning);
            DxfPolyline border3 = Assert.IsType<DxfPolyline>(Entity<DxfViewport>(doc3, h3).NonRectClipEntity);
            Assert.True(border3.Closed);
            Assert.Equal(3, border3.NumberOfVertices);
            Assert.Equal(0.0, border3.GetBulgeAt(0), 9);
            Assert.Equal(1.0, border3.GetBulgeAt(1), 9);
            Assert.Equal(Math.Tan(Math.PI / 8.0), border3.GetBulgeAt(2), 6);

            // 4) Arc + Enter when the closing chord runs straight back along the tangent writes *Invalid* and closes straight.
            CadDocument doc4 = Blank();
            CadCommandSession s4 = Session(doc4);
            s4.Tolerance = Tolerance.Default;
            doc4.CurrentSpace = doc4.Spaces[1];
            Run(s4, "MVIEW", "P", P(20, 20), P(60, 20), P(60, 60), P(20, 60), P(20, 100), "A", Enter);
            Assert.False(s4.IsRunning);
            Assert.Contains("*Invalid*", s4.History);
            DxfPolyline border4 = Assert.IsType<DxfPolyline>(
                All<DxfViewport>(doc4.CurrentSpace).Last().NonRectClipEntity
            );
            Assert.True(border4.Closed);
            Assert.Equal(5, border4.NumberOfVertices);
            Assert.Equal(0.0, border4.GetBulgeAt(4), 9);
        }
    }
}
