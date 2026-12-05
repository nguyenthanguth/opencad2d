using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 measurements for C-A's remaining cases: LINE then Enter after a PLINE ending in an arc (tangent
    /// continuation with positive, negative, point and zero lengths, and plain continuation after switching back to Line),
    /// and PLINE's "Specify length of line:" prompt with a point, a negative number and zero.
    /// </summary>
    public sealed class LineAfterPlineArcAndLengthTests
    {
        [Fact]
        public void LineEnterAfterPlineEndingInArc_PromptsLengthAndDrawsTangentLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // Semicircle from (10,0) to (10,10) leaving east -> leaves (10,10) going west (-1, 0).
            Run(session, "PLINE", P(0, 0), P(10, 0), "A", P(10, 10), Enter);
            Run(session, "LINE", Enter);
            Assert.Equal("Length of line:", session.PromptText);
            Run(session, "5", Enter);

            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(10, 10, 0), line.StartPoint);
            Near(new GeoPoint3(5, 10, 0), line.EndPoint);
        }

        [Fact]
        public void LineEnterAfterPlineEndingInArc_TakesNegativePointAndZeroLength()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // Negative length goes opposite to the arc's leaving tangent: (10,10) -> (15,10).
            Run(session, "PLINE", P(0, 0), P(10, 0), "A", P(10, 10), Enter);
            Run(session, "LINE", Enter, "-5", Enter);
            DxfLine negative = All<DxfLine>(document.ModelSpace).Last();
            Near(new GeoPoint3(10, 10, 0), negative.StartPoint);
            Near(new GeoPoint3(15, 10, 0), negative.EndPoint);

            // Point typed at "Length of line:" measures distance from (10,10) to (10,20) = 10 -> (0,10).
            Run(session, "PLINE", P(0, 0), P(10, 0), "A", P(10, 10), Enter);
            Run(session, "LINE", Enter, P(10, 20), Enter);
            DxfLine byPoint = All<DxfLine>(document.ModelSpace).Last();
            Near(new GeoPoint3(10, 10, 0), byPoint.StartPoint);
            Near(new GeoPoint3(0, 10, 0), byPoint.EndPoint);

            // Zero length creates a zero-length line and echoes AutoCAD's notice.
            Run(session, "PLINE", P(0, 0), P(10, 0), "A", P(10, 10), Enter);
            Run(session, "LINE", Enter, "0", Enter);
            DxfLine zero = All<DxfLine>(document.ModelSpace).Last();
            Near(new GeoPoint3(10, 10, 0), zero.StartPoint);
            Near(new GeoPoint3(10, 10, 0), zero.EndPoint);
            Assert.Contains("Zero length line created at (10.0000, 10.0000, 0.0000)", session.History);
        }

        [Fact]
        public void LineEnterAfterPlineArcSwitchedBackToLine_PromptsNextPointInsteadOfLength()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // Switching back to Line before ending PLINE clears the arc continuation flag, as AutoCAD 2021 does.
            Run(session, "PLINE", P(0, 0), P(10, 0), "A", P(10, 10), "L", Enter);
            Run(session, "LINE", Enter);

            Assert.Equal("Specify next point or [Undo]:", session.PromptText);
            Run(session, P(10, 20), Enter);

            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(10, 10, 0), line.StartPoint);
            Near(new GeoPoint3(10, 20, 0), line.EndPoint);
        }

        [Fact]
        public void LineEnterAfterPlineModeSwitch_FollowsEndingMode_ForLineBackToArcAndBareArcAndUndo()
        {
            // AutoCAD 2021: A 10,10 L A <Enter>; LINE <Enter> -> Length of line:, 5 gives (10,10)-(5,10).
            CadDocument document1 = Blank();
            CadCommandSession session1 = Session(document1);
            Run(session1, "PLINE", P(0, 0), P(10, 0), "A", P(10, 10), "L", "A", Enter);
            Run(session1, "LINE", Enter);
            Assert.Equal("Length of line:", session1.PromptText);
            Run(session1, "5", Enter);
            DxfLine line1 = Assert.Single(All<DxfLine>(document1.ModelSpace));
            Near(new GeoPoint3(10, 10, 0), line1.StartPoint);
            Near(new GeoPoint3(5, 10, 0), line1.EndPoint);

            // AutoCAD 2021: bare A (no arc drawn) <Enter>; LINE <Enter> -> Length of line:, 5 gives (10,0)-(15,0) along the line.
            CadDocument document2 = Blank();
            CadCommandSession session2 = Session(document2);
            Run(session2, "PLINE", P(0, 0), P(10, 0), "A", Enter);
            Run(session2, "LINE", Enter);
            Assert.Equal("Length of line:", session2.PromptText);
            Run(session2, "5", Enter);
            DxfLine line2 = Assert.Single(All<DxfLine>(document2.ModelSpace));
            Near(new GeoPoint3(10, 0, 0), line2.StartPoint);
            Near(new GeoPoint3(15, 0, 0), line2.EndPoint);

            // AutoCAD 2021: A 10,10 20,20 L U <Enter>; LINE <Enter> -> Length of line: from (10,10) going west.
            CadDocument document3 = Blank();
            CadCommandSession session3 = Session(document3);
            Run(session3, "PLINE", P(0, 0), P(10, 0), "A", P(10, 10), P(20, 20), "L", "U", Enter);
            Run(session3, "LINE", Enter);
            Assert.Equal("Length of line:", session3.PromptText);
            Run(session3, "5", Enter);
            DxfLine line3 = Assert.Single(All<DxfLine>(document3.ModelSpace));
            Near(new GeoPoint3(10, 10, 0), line3.StartPoint);
            Near(new GeoPoint3(5, 10, 0), line3.EndPoint);
        }

        [Fact]
        public void PlinePointEqualToLastVertex_AddsZeroLengthVertexWithoutError()
        {
            // AutoCAD 2021: PLINE 0,0 10,0 10,0 20,0 produces a 4-vertex polyline with LASTPOINT (20,0).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "PLINE", P(0, 0), P(10, 0), P(10, 0), P(20, 0), Enter);

            DxfPolyline pline = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(4, pline.NumberOfVertices);
            Near(P(0, 0), pline.GetPoint2dAt(0));
            Near(P(10, 0), pline.GetPoint2dAt(1));
            Near(P(10, 0), pline.GetPoint2dAt(2));
            Near(P(20, 0), pline.GetPoint2dAt(3));
            Near(P(20, 0), session.LastPoint);
            Assert.DoesNotContain("Invalid point: a segment needs two points apart.", session.History);
        }

        [Fact]
        public void PlineLength_PointMeasuresDistanceFromLastVertex_AndUpdatesLastPointToCreatedVertex()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // Distance from (10,0) to (13,4) is 5 -> vertex at (15,0), LASTPOINT = (15,0) not (13,4).
            Run(session, "PLINE", P(0, 0), P(10, 0), "L", P(13, 4), Enter);

            DxfPolyline pline = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(3, pline.NumberOfVertices);
            Near(P(15, 0), pline.GetPoint2dAt(2));
            Near(P(15, 0), session.LastPoint);
        }

        [Fact]
        public void PlineLength_NegativeGoesBackwardAndReversesDirectionForFollowingLength()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "PLINE", P(0, 0), P(10, 0), "L", "-5", "L", "5", Enter);

            DxfPolyline pline = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(4, pline.NumberOfVertices);
            Near(P(0, 0), pline.GetPoint2dAt(0));
            Near(P(10, 0), pline.GetPoint2dAt(1));
            Near(P(5, 0), pline.GetPoint2dAt(2));
            Near(P(0, 0), pline.GetPoint2dAt(3));
            Near(P(0, 0), session.LastPoint);
        }

        [Fact]
        public void PlineLength_ZeroAddsZeroLengthVertexWithoutError_AndPreservesDirection()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "PLINE", P(0, 0), P(10, 0), "L", "0", "L", "5", Enter);

            DxfPolyline pline = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.Equal(4, pline.NumberOfVertices);
            Near(P(0, 0), pline.GetPoint2dAt(0));
            Near(P(10, 0), pline.GetPoint2dAt(1));
            Near(P(10, 0), pline.GetPoint2dAt(2));
            Near(P(15, 0), pline.GetPoint2dAt(3));
            Assert.DoesNotContain("Invalid point: a segment needs two points apart.", session.History);

            // Also at the first vertex of a new PLINE: creates a 2-vertex zero-length polyline.
            CadDocument document2 = Blank();
            CadCommandSession session2 = Session(document2);
            Run(session2, "PLINE", P(0, 0), "L", "0", Enter);

            DxfPolyline zero = Assert.Single(All<DxfPolyline>(document2.ModelSpace));
            Assert.Equal(2, zero.NumberOfVertices);
            Near(P(0, 0), zero.GetPoint2dAt(0));
            Near(P(0, 0), zero.GetPoint2dAt(1));
        }
    }
}
