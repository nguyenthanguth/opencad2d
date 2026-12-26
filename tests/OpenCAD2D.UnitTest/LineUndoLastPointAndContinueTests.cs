using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// LINE and PLINE put the last point back at the vertex left where U takes a segment back, so that @5,0 goes on from it;
    /// and Enter at the first prompt of LINE goes on from the end of the line or arc drawn last, asking "Length of line:" after
    /// an arc, a point typed there a distance from the arc's end (finding CMD-05, accoreconsole probe k_line). Not measured in
    /// AutoCAD: the same U in the Polygonal of VPCLIP and MVIEW, Enter at LINE after a PLINE (its arc segments ask the length
    /// too here), and a negative or nought length. Where U takes every segment back the line or arc drawn before is the one a
    /// later LINE goes on from; where a segment is left, it goes on from the point U took back (accoreconsole: after 0,0 10,0
    /// 20,5 U the next one starts at 20,5).
    /// </summary>
    public class LineUndoLastPointAndContinueTests
    {
        [Fact]
        public void LineUndo_PutsTheLastPointBack_SoARelativePointGoesOnFromTheVertexLeft()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", P(0, 0), P(10, 0), P(10, 20), "U");
            Near(P(10, 0), session.LastPoint);
            Run(session, "@5,0", Enter);

            DxfLine second = All<DxfLine>(document.ModelSpace).Last();
            Near(new GeoPoint3(10, 0, 0), second.StartPoint);
            Near(new GeoPoint3(15, 0, 0), second.EndPoint);
        }

        [Fact]
        public void PlineUndo_PutsTheLastPointBack_SoARelativePointGoesOnFromTheVertexLeft()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "PLINE", P(0, 100), P(10, 100), P(10, 120), "U");
            Near(P(10, 100), session.LastPoint);
            Run(session, "@5,0", Enter);

            DxfPolyline polyline = All<DxfPolyline>(document.ModelSpace).Single();
            Assert.Equal(3, polyline.NumberOfVertices);
            Near(P(15, 100), polyline.GetPoint2dAt(2));
        }

        [Fact]
        public void VpclipPolygonalUndo_PutsTheLastPointBack_SoARelativePointGoesOnFromTheVertexLeft()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];

            Run(session, "MV", "P", P(30, 30), P(110, 30), P(110, 90), "U");
            Near(P(110, 30), session.LastPoint);
            Run(session, "@5,0", P(30, 90), Enter);

            DxfViewport viewport = All<DxfViewport>(document.CurrentSpace).Last();
            DxfPolyline border = Assert.IsType<DxfPolyline>(viewport.NonRectClipEntity);
            Assert.Equal(4, border.NumberOfVertices);
            Near(P(115, 30), border.GetPoint2dAt(2));
        }

        [Fact]
        public void LineEnterAtTheFirstPoint_GoesOnFromTheEndOfTheLastLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(15, 0), Enter);

            Run(session, "LINE", Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Specify next point or [Undo]:", session.PromptText);
            Run(session, P(20, 30), Enter);

            DxfLine added = All<DxfLine>(document.ModelSpace).Last();
            Near(new GeoPoint3(15, 0, 0), added.StartPoint);
            Near(new GeoPoint3(20, 30, 0), added.EndPoint);
        }

        [Fact]
        public void LineEnterAtTheFirstPoint_AfterAnArc_AsksTheLengthAndLeavesAlongTheArcsEnd()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // The arc (100, 0) through (110, 10) to (120, 0) runs clockwise, so it ends going straight down.
            Run(session, "ARC", P(100, 0), P(110, 10), P(120, 0));
            Run(session, "LINE", Enter);
            Assert.Equal("Length of line:", session.PromptText);

            // A point typed as the length is a distance from the end of the arc: (150, 50) is 58.3095 mm from (120, 0).
            Run(session, P(150, 50));
            Assert.Equal("Specify next point or [Undo]:", session.PromptText);
            Run(session, Enter);

            DxfLine added = All<DxfLine>(document.ModelSpace).Single();
            Near(new GeoPoint3(120, 0, 0), added.StartPoint);
            Near(new GeoPoint3(120, -Math.Sqrt(3400.0), 0), added.EndPoint, 1E-6);
        }

        [Fact]
        public void LineEnterAtTheFirstPoint_WithNoLineOrArcDrawn_ReportsNothingToContinueAndReasks()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", Enter);

            Assert.True(session.IsRunning);
            Assert.Equal("No line or arc to continue.", session.History.Last());
            Assert.Equal("Specify first point:", session.PromptText);
            Run(session, Esc);
            Assert.Empty(All<DxfLine>(document.ModelSpace));
        }

        [Fact]
        public void LineThenUndoThenEnter_StillLeavesAnEmptyLineUndoStep_AsAutoCadDoes()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", P(0, 0), P(10, 0), "U", Enter);

            Assert.True(document.CanUndo);
            Assert.Empty(All<DxfLine>(document.ModelSpace));
        }

        /// <summary>The arc (100, 0) through (110, 10) to (120, 0), which ends going straight down.</summary>
        private static CadDocument AfterAnArc(out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "ARC", P(100, 0), P(110, 10), P(120, 0));
            return document;
        }

        [Fact]
        public void LineThatDrewAndTookBackEverySegment_LeavesTheNextLineGoingOnFromTheArcAsBefore()
        {
            CadDocument document = AfterAnArc(out CadCommandSession session);

            Run(session, "LINE", P(0, 0), P(10, 0), "U", Enter);
            Run(session, "LINE", Enter);

            Assert.Equal("Length of line:", session.PromptText);
            Run(session, "10");
            DxfLine added = All<DxfLine>(document.ModelSpace).Single();
            Near(new GeoPoint3(120, 0, 0), added.StartPoint);
            Near(new GeoPoint3(120, -10, 0), added.EndPoint, 1E-6);
        }

        [Fact]
        public void LineContinuedFromAnArc_ThenTakenBackWithU_LeavesTheNextLineGoingOnFromTheArcAsBefore()
        {
            CadDocument document = AfterAnArc(out CadCommandSession session);

            Run(session, "LINE", Enter, "10", "U", Enter);
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Run(session, "LINE", Enter);

            Assert.Equal("Length of line:", session.PromptText);
        }

        [Fact]
        public void PlineThatDrewAndTookBackEverySegment_LeavesTheNextLineGoingOnFromTheArcAsBefore()
        {
            AfterAnArc(out CadCommandSession session);

            Run(session, "PLINE", P(0, 0), P(10, 0), "U", Enter);
            Run(session, "LINE", Enter);

            Assert.Equal("Length of line:", session.PromptText);
        }

        [Fact]
        public void LineWithAFirstSegmentOfNoLength_ThenU_GoesOnFromThePointTakenBack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", P(1, 2), P(1, 2), P(10, 5), "U", Enter);
            Run(session, "LINE", Enter, P(30, 40), Enter);

            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count());
            Near(new GeoPoint3(10, 5, 0), All<DxfLine>(document.ModelSpace).Last().StartPoint);
        }

        [Fact]
        public void LineThatTookBackEverySegment_InADrawingWithNothingDrawn_HasNothingToContinue()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", P(0, 0), P(10, 0), P(20, 5), "U", "U", Enter);
            Run(session, "LINE", Enter);

            Assert.True(session.IsRunning);
            Assert.Equal("No line or arc to continue.", session.History.Last());
            Run(session, Esc);
        }

        [Fact]
        public void LineWithASecondSegmentOfNoLength_ThenU_GoesOnFromThePointTakenBack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", P(0, 0), P(10, 0), P(10, 0), P(20, 5), "U", Enter);
            Run(session, "LINE", Enter, P(30, 30), Enter);

            DxfLine added = All<DxfLine>(document.ModelSpace).Last();
            Near(new GeoPoint3(20, 5, 0), added.StartPoint);
            Near(new GeoPoint3(30, 30, 0), added.EndPoint);
        }

        [Fact]
        public void LineThatTookBackOnlyItsLastSegment_GoesOnFromThePointTakenBack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", P(0, 0), P(10, 0), P(10, 20), "U", Enter);
            Run(session, "LINE", Enter);

            Run(session, P(30, 30), Enter);
            DxfLine added = All<DxfLine>(document.ModelSpace).Last();
            Near(new GeoPoint3(10, 20, 0), added.StartPoint);
        }
    }
}
