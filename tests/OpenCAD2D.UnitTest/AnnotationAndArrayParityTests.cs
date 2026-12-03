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
    /// Parity with AutoCAD 2021 for annotation and arrays: DIMLINEAR and DIMALIGNED &lt;select object&gt; on polyline
    /// segments, circles and arcs (CMD-11); ARRAYRECT, ARRAYPOLAR and ARRAYPATH base-point and tangent-direction prompts,
    /// Key point and Expression (CMD-16); and TEXT direct justification keywords and positive-height retry (CMD-18).
    /// </summary>
    public class AnnotationAndArrayParityTests
    {
        private static CadDocument Drawing(params string[] entities) =>
            CadDocument.From(TestDrawings.Drawing(string.Empty, string.Empty, entities), "parity.dxf");

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void DimLinearSelectObject_OnRectangleSide_DimensionsThePickedSegment()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "RECTANG", P(0, 0), P(50, 30));

            Run(session, "DIMLINEAR", Enter, P(25, 0), P(25, -20));

            DxfRotatedDimension bottom = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(50.0, bottom.Measurement, 4);
            Near(new GeoPoint3(0, 0, 0), bottom.XLine1Point, 1E-6);
            Near(new GeoPoint3(50, 0, 0), bottom.XLine2Point, 1E-6);

            Run(session, "DIMLINEAR", Enter, P(50, 15), P(70, 15));

            DxfRotatedDimension right = All<DxfRotatedDimension>(document.ModelSpace)
                .Single(d => d.Handle != bottom.Handle);
            Assert.Equal(30.0, right.Measurement, 4);
            Near(new GeoPoint3(50, 0, 0), right.XLine1Point, 1E-6);
            Near(new GeoPoint3(50, 30, 0), right.XLine2Point, 1E-6);
        }

        [Fact]
        public void DimLinearSelectObject_OnRectangleWithLaterLineAtCorner_TiesBothEndsToRectangleSegment1()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "RECTANG",
                P(0, -60),
                P(50, -30),
                "LINE",
                P(50, -60),
                P(80, -80),
                Enter
            );
            string rectHandle = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;

            Run(session, "DIMLINEAR", Enter, P(25, -60), P(25, -80));

            DxfRotatedDimension dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(50.0, dimension.Measurement, 4);
            DxfOsnapPointRef[] refs = dimension.DimAssoc.PointReferences.ToArray();
            Assert.Equal(2, refs.Length);
            Assert.Equal(rectHandle, refs[0].ObjectHandle);
            Assert.Equal(DxfOsnapType.StartPoint, refs[0].OsnapType);
            Assert.Equal(1, refs[0].GsMarker);
            Assert.Equal(0.0, refs[0].NearParameter, 6);
            Assert.Equal(rectHandle, refs[1].ObjectHandle);
            Assert.Equal(DxfOsnapType.Endpoint, refs[1].OsnapType);
            Assert.Equal(1, refs[1].GsMarker);
            Assert.Equal(1.0, refs[1].NearParameter, 6);
        }

        [Fact]
        public void DimLinearSelectObject_OnThirdSegmentOfOpenPolyline_TiesStartAndEndToMarker3()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "PLINE", P(0, 0), P(10, 0), P(10, 10), P(30, 10), Enter);
            string plineHandle = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;

            Run(session, "DIMLINEAR", Enter, P(20, 10), P(20, 25));

            DxfRotatedDimension dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(20.0, dimension.Measurement, 4);
            DxfOsnapPointRef[] refs = dimension.DimAssoc.PointReferences.ToArray();
            Assert.Equal(2, refs.Length);
            Assert.Equal(plineHandle, refs[0].ObjectHandle);
            Assert.Equal(DxfOsnapType.StartPoint, refs[0].OsnapType);
            Assert.Equal(3, refs[0].GsMarker);
            Assert.Equal(0.0, refs[0].NearParameter, 6);
            Assert.Equal(plineHandle, refs[1].ObjectHandle);
            Assert.Equal(DxfOsnapType.Endpoint, refs[1].OsnapType);
            Assert.Equal(3, refs[1].GsMarker);
            Assert.Equal(1.0, refs[1].NearParameter, 6);
        }

        [Fact]
        public void DimAlignedSelectObject_OnPolylineArcSegment_DimensionsItsChordEnds()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "PLINE",
                P(0, 0),
                P(10, 0),
                "A",
                "S",
                P(20, -10),
                P(30, 0),
                Enter
            );
            string ccwHandle = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;

            Run(session, "DIMALIGNED", Enter, P(20, -10), P(20, -25));

            DxfAlignedDimension ccwDim = Assert.Single(All<DxfAlignedDimension>(document.ModelSpace));
            Assert.Equal(20.0, ccwDim.Measurement, 4);
            Near(new GeoPoint3(10, 0, 0), ccwDim.XLine1Point, 1E-6);
            Near(new GeoPoint3(30, 0, 0), ccwDim.XLine2Point, 1E-6);
            DxfOsnapPointRef[] ccwRefs = ccwDim.DimAssoc.PointReferences.ToArray();
            Assert.Equal(2, ccwRefs.Length);
            Assert.Equal(ccwHandle, ccwRefs[0].ObjectHandle);
            Assert.Equal(DxfOsnapType.StartPoint, ccwRefs[0].OsnapType);
            Assert.Equal(2, ccwRefs[0].GsMarker);
            Assert.Equal(Math.PI, ccwRefs[0].NearParameter, 6);
            Assert.Equal(ccwHandle, ccwRefs[1].ObjectHandle);
            Assert.Equal(DxfOsnapType.Endpoint, ccwRefs[1].OsnapType);
            Assert.Equal(2, ccwRefs[1].GsMarker);
            Assert.Equal(2.0 * Math.PI, ccwRefs[1].NearParameter, 6);

            Run(session, "PLINE", P(0, 40), P(10, 40), "A", "S", P(20, 50), P(30, 40), Enter);
            string cwHandle = All<DxfPolyline>(document.ModelSpace).Single(p => p.Handle != ccwHandle).Handle;

            Run(session, "DIMALIGNED", Enter, P(20, 50), P(20, 65));

            DxfAlignedDimension cwDim = All<DxfAlignedDimension>(document.ModelSpace)
                .Single(d => d.Handle != ccwDim.Handle);
            Assert.Equal(20.0, cwDim.Measurement, 4);
            Near(new GeoPoint3(30, 40, 0), cwDim.XLine1Point, 1E-6);
            Near(new GeoPoint3(10, 40, 0), cwDim.XLine2Point, 1E-6);
            DxfOsnapPointRef[] cwRefs = cwDim.DimAssoc.PointReferences.ToArray();
            Assert.Equal(2, cwRefs.Length);
            Assert.Equal(cwHandle, cwRefs[0].ObjectHandle);
            Assert.Equal(DxfOsnapType.Endpoint, cwRefs[0].OsnapType);
            Assert.Equal(2, cwRefs[0].GsMarker);
            Assert.Equal(0.0, cwRefs[0].NearParameter, 6);
            Assert.Equal(cwHandle, cwRefs[1].ObjectHandle);
            Assert.Equal(DxfOsnapType.StartPoint, cwRefs[1].OsnapType);
            Assert.Equal(2, cwRefs[1].GsMarker);
            Assert.Equal(Math.PI, cwRefs[1].NearParameter, 6);
        }

        [Fact]
        public void DimLinearSelectObject_OnCircle_DimensionsDiameterAlongHorizontalVerticalAndRotated()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "CIRCLE", P(100, 0), "10");
            string circleHandle = Assert.Single(All<DxfCircle>(document.ModelSpace)).Handle;
            GeoPoint2 oblique = P(100.0 + 10.0 / Math.Sqrt(2.0), 10.0 / Math.Sqrt(2.0));

            Run(session, "DIMLINEAR", Enter, oblique, P(100, 25));
            DxfRotatedDimension horizontal = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(20.0, horizontal.Measurement, 4);
            Near(new GeoPoint3(110, 0, 0), horizontal.XLine1Point, 1E-6);
            Near(new GeoPoint3(90, 0, 0), horizontal.XLine2Point, 1E-6);
            DxfOsnapPointRef[] hRefs = horizontal.DimAssoc.PointReferences.ToArray();
            Assert.Equal(2, hRefs.Length);
            Assert.All(hRefs, r =>
            {
                Assert.Equal(DxfOsnapType.Quadrant, r.OsnapType);
                Assert.Equal(circleHandle, r.ObjectHandle);
            });
            Assert.Equal(0.0, hRefs[0].NearParameter, 6);
            Assert.Equal(Math.PI, hRefs[1].NearParameter, 6);

            Run(session, "DIMLINEAR", Enter, oblique, P(130, 0));
            DxfRotatedDimension vertical = All<DxfRotatedDimension>(document.ModelSpace)
                .Single(d => d.Handle != horizontal.Handle);
            Assert.Equal(20.0, vertical.Measurement, 4);
            Near(new GeoPoint3(100, 10, 0), vertical.XLine1Point, 1E-6);
            Near(new GeoPoint3(100, -10, 0), vertical.XLine2Point, 1E-6);

            Run(session, "DIMLINEAR", Enter, oblique, "R", "30", P(100, 30));
            DxfRotatedDimension rotated = All<DxfRotatedDimension>(document.ModelSpace)
                .Single(d => d.Handle != horizontal.Handle && d.Handle != vertical.Handle);
            double c30 = Math.Cos(Math.PI / 6.0) * 10.0;
            double s30 = Math.Sin(Math.PI / 6.0) * 10.0;
            Assert.Equal(20.0, rotated.Measurement, 4);
            Near(new GeoPoint3(100.0 + c30, s30, 0), rotated.XLine1Point, 1E-6);
            Near(new GeoPoint3(100.0 - c30, -s30, 0), rotated.XLine2Point, 1E-6);
        }

        [Fact]
        public void DimAlignedSelectObject_OnCircle_DimensionsDiameterThroughPickPoint()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "CIRCLE", P(100, 0), "10");
            string circleHandle = Assert.Single(All<DxfCircle>(document.ModelSpace)).Handle;
            double d = 10.0 / Math.Sqrt(2.0);
            GeoPoint2 oblique = P(100.0 + d, d);

            Run(session, "DIMALIGNED", Enter, oblique, P(120, 20));

            DxfAlignedDimension dimension = Assert.Single(All<DxfAlignedDimension>(document.ModelSpace));
            Assert.Equal(20.0, dimension.Measurement, 4);
            Near(new GeoPoint3(100.0 + d, d, 0), dimension.XLine1Point, 1E-6);
            Near(new GeoPoint3(100.0 - d, -d, 0), dimension.XLine2Point, 1E-6);
            DxfOsnapPointRef[] refs = dimension.DimAssoc.PointReferences.ToArray();
            Assert.Equal(2, refs.Length);
            Assert.All(refs, r =>
            {
                Assert.Equal(DxfOsnapType.Quadrant, r.OsnapType);
                Assert.Equal(circleHandle, r.ObjectHandle);
            });
            Assert.Equal(Math.PI / 4.0, refs[0].NearParameter, 6);
            Assert.Equal(5.0 * Math.PI / 4.0, refs[1].NearParameter, 6);
        }

        [Fact]
        public void DimLinearAndAlignedSelectObject_OnArc_DimensionsItsChordEnds()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "ARC", "C", P(150, 0), P(160, 0), P(150, 10));
            GeoPoint2 pick = P(150.0 + 10.0 / Math.Sqrt(2.0), 10.0 / Math.Sqrt(2.0));

            Run(session, "DIMLINEAR", Enter, pick, P(150, 30));
            DxfRotatedDimension linear = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(10.0, linear.Measurement, 4);
            Near(new GeoPoint3(160, 0, 0), linear.XLine1Point, 1E-6);
            Near(new GeoPoint3(150, 10, 0), linear.XLine2Point, 1E-6);

            Run(session, "DIMALIGNED", Enter, pick, P(165, 15));
            DxfAlignedDimension aligned = Assert.Single(All<DxfAlignedDimension>(document.ModelSpace));
            Assert.Equal(10.0 * Math.Sqrt(2.0), aligned.Measurement, 4);
            Near(new GeoPoint3(160, 0, 0), aligned.XLine1Point, 1E-6);
            Near(new GeoPoint3(150, 10, 0), aligned.XLine2Point, 1E-6);
        }

        [Fact]
        public void DimLinearSelectObject_RefusesUnsupportedObjectAndAsksAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "POINT", P(200, 0), "LINE", P(0, 0), P(50, 0), Enter);

            Run(session, "DIMLINEAR", Enter, P(200, 0));

            Assert.Contains("Object selected is not a line, arc or circle.", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Select object to dimension:", session.PromptText);

            Run(session, P(25, 0), P(25, -10));

            Assert.False(session.IsRunning);
            DxfRotatedDimension dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            Assert.Equal(50.0, dimension.Measurement, 4);
        }

        [Fact]
        public void ArrayBasePointAndTangentPrompts_DoNotRepeatOr()
        {
            CadDocument document = Drawing(
                TestDrawings.Line(0, 0, 10, 0, handle: "B1"),
                TestDrawings.Line(0, 100, 100, 100, handle: "B2")
            );
            CadCommandSession session = Start(document);

            Run(session, "ARRAYRECT", new[] { "B1" }, Enter, "B");
            Assert.Equal("Specify base point or [Key point] <centroid>:", session.PromptText);
            Run(session, Esc);

            Run(session, "ARRAYPOLAR", new[] { "B1" }, Enter, "B");
            Assert.Equal("Specify base point or [Key point] <centroid>:", session.PromptText);
            Run(session, Enter, P(50, 0), "B");
            Assert.Equal("Specify base point or [Key point] <centroid>:", session.PromptText);
            Run(session, Esc);

            Run(session, "ARRAYPATH", new[] { "B1" }, Enter, P(20, 100), "B");
            Assert.Equal("Specify base point or [Key point] <end of path curve>:", session.PromptText);
            Run(session, Enter, "T");
            Assert.Equal("Specify first point of tangent direction vector or [Normal]:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void ArrayKeyPoint_RefusesPointOffSourceAndSetsBasePointOnSource()
        {
            CadDocument document = Drawing(
                TestDrawings.Line(0, 0, 10, 0, handle: "B1"),
                TestDrawings.Line(0, 100, 100, 100, handle: "B2")
            );
            CadCommandSession session = Start(document);

            Run(session, "ARRAYPATH", new[] { "B1" }, Enter, P(20, 100), "B", "K");
            Assert.Equal("Specify a key point on a source object as the base point:", session.PromptText);

            Run(session, P(50, 50));
            Assert.Contains("No valid constraint point found.", session.History);
            Assert.Equal("Specify a key point on a source object as the base point:", session.PromptText);

            Run(session, P(3, 0), "I", "50", Enter, "X");
            Assert.False(session.IsRunning);

            // Key point P(3, 0) on (0, 0)-(10, 0) snaps to its nearest constraint point, midpoint (5, 0), which moves to path
            // start (0, 100): items land at (-5, 100)-(5, 100), (45, 100)-(55, 100) and (95, 100)-(105, 100).
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace).Where(l => l.Handle != "B2").ToList();
            Assert.Equal(3, lines.Count);
            Near(new GeoPoint3(-5, 100, 0), lines[0].StartPoint, 1E-6);
            Near(new GeoPoint3(5, 100, 0), lines[0].EndPoint, 1E-6);
            Near(new GeoPoint3(45, 100, 0), lines[1].StartPoint, 1E-6);
            Near(new GeoPoint3(95, 100, 0), lines[2].StartPoint, 1E-6);

            // ARRAYRECT associative Key point P(1, 0) on (0, 0)-(10, 0) snaps to start endpoint (0, 0).
            CadDocument rectDoc = Blank();
            CadCommandSession rectSession = Start(rectDoc, "LINE", P(0, 0), P(10, 0), Enter);
            string lineHandle = Assert.Single(All<DxfLine>(rectDoc.ModelSpace)).Handle;
            Run(rectSession, "ARRAYRECT", new[] { lineHandle }, Enter, "AS", "Y", "B", "K", P(1, 0), "X");
            Assert.False(rectSession.IsRunning);
            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(rectDoc.ModelSpace));
            Near(new GeoPoint3(0, 0, 0), arrayInsert.Position, 1E-6);
        }

        [Fact]
        public void ArrayExpression_EvaluatesArithmeticAndValidatesErrors()
        {
            CadDocument document = Drawing(
                TestDrawings.Line(0, 0, 10, 0, handle: "B1"),
                TestDrawings.Line(0, 100, 100, 100, handle: "B2")
            );
            CadCommandSession session = Start(document);

            Run(session, "ARRAYRECT", new[] { "B1" }, Enter, "COL", "E");
            Assert.Equal("Enter expression<4>:", session.PromptText);

            Run(session, "badexpr");
            Assert.Contains(
                "The syntax is incorrect or a variable is not defined.  Reenter the expression or value.",
                session.History
            );
            Assert.Equal("Enter expression<4>:", session.PromptText);

            foreach (string bad in new[] { "0", "2.5", "-1", "40000" })
            {
                int before = session.History.Count;
                Run(session, bad);
                Assert.Contains(
                    "Requires an integer between 1 an 32767, or option keyword.",
                    session.History.Skip(before)
                );
                Assert.Equal("Enter expression<4>:", session.PromptText);
            }

            Run(session, "2+3", "E");
            Assert.Equal("Enter expression:", session.PromptText);

            Run(session, "0");
            Assert.Contains(
                "The parameter cannot be set to 0.  Enter a non-zero number or expression.",
                session.History
            );
            Assert.Equal("Enter expression:", session.PromptText);

            Run(session, "10*2", "R", "1", Enter, Enter, "X");

            List<DxfLine> rectLines = All<DxfLine>(document.ModelSpace).Where(l => l.Handle != "B2").ToList();
            Assert.Equal(5, rectLines.Count);
            Assert.Equal(new[] { 0.0, 20.0, 40.0, 60.0, 80.0 }, rectLines.Select(l => Math.Round(l.StartPoint.X, 4)));
        }

        [Fact]
        public void ArrayPolarAndPathExpression_EvaluatesAnglesDistanceAndItemCount()
        {
            CadDocument angleDoc = Drawing(TestDrawings.Line(0, 0, 10, 0, handle: "B1"));
            CadCommandSession angleSession = Start(angleDoc);

            Run(angleSession, "ARRAYPOLAR", new[] { "B1" }, Enter, P(50, 0), "I", "E", "1+2", "A", "EX", "30+15", "X");
            Assert.False(angleSession.IsRunning);
            List<DxfLine> angleLines = All<DxfLine>(angleDoc.ModelSpace).ToList();
            Assert.Equal(3, angleLines.Count);
            double s45 = 50.0 / Math.Sqrt(2.0);
            Near(new GeoPoint3(0, 0, 0), angleLines[0].StartPoint, 1E-6);
            Near(new GeoPoint3(50.0 - s45, -s45, 0), angleLines[1].StartPoint, 1E-6);
            Near(new GeoPoint3(50, -50, 0), angleLines[2].StartPoint, 1E-6);

            CadDocument fillDoc = Drawing(TestDrawings.Line(0, 0, 10, 0, handle: "B1"));
            CadCommandSession fillSession = Start(fillDoc);

            Run(fillSession, "ARRAYPOLAR", new[] { "B1" }, Enter, P(50, 0), "I", "E", "1+2", "F", "EX", "90*2", "X");
            Assert.False(fillSession.IsRunning);
            List<DxfLine> fillLines = All<DxfLine>(fillDoc.ModelSpace).ToList();
            Assert.Equal(3, fillLines.Count);
            Near(new GeoPoint3(0, 0, 0), fillLines[0].StartPoint, 1E-6);
            Near(new GeoPoint3(50, -50, 0), fillLines[1].StartPoint, 1E-6);
            Near(new GeoPoint3(100, 0, 0), fillLines[2].StartPoint, 1E-6);

            CadDocument pathDoc = Drawing(
                TestDrawings.Line(0, 0, 10, 0, handle: "B1"),
                TestDrawings.Line(0, 100, 100, 100, handle: "B2")
            );
            CadCommandSession path = Start(pathDoc);

            Run(path, "ARRAYPATH", new[] { "B1" }, Enter, P(20, 100), "I", "E", "10+5", "E", "2+2", "X");
            Assert.False(path.IsRunning);
            List<DxfLine> pathLines = All<DxfLine>(pathDoc.ModelSpace).Where(l => l.Handle != "B2").ToList();
            Assert.Equal(4, pathLines.Count);
            Assert.Equal(new[] { 0.0, 15.0, 30.0, 45.0 }, pathLines.Select(l => Math.Round(l.StartPoint.X, 4)));
        }

        [Fact]
        public void TextStartPrompt_AcceptsJustificationKeywordsDirectly()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            Run(session, "TEXT", "MC");
            Assert.Equal("Specify middle point of text:", session.PromptText);
            Run(session, P(10, 20), "5", "0", "HELLO", Enter);

            DxfDBText mc = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, mc.Justify);
            Near(new GeoPoint3(10, 20, 0), mc.AlignmentPoint, 1E-6);
            Assert.Equal(5.0, mc.Height, 6);
            Assert.Equal("HELLO", mc.TextString);

            Run(session, "TEXT", "C", P(30, 0), "4", "0", "MID", Enter);
            DxfDBText center = All<DxfDBText>(document.ModelSpace).Single(t => t.TextString == "MID");
            Assert.Equal(DxfAttachmentPoint.BaseCenter, center.Justify);

            Run(session, "TEXT", "A", P(50, 0), P(80, 0), "ALIGN", Enter);
            DxfDBText aligned = All<DxfDBText>(document.ModelSpace).Single(t => t.TextString == "ALIGN");
            Assert.Equal(DxfAttachmentPoint.BaseAlign, aligned.Justify);
            Near(new GeoPoint3(50, 0, 0), aligned.Position, 1E-6);
            Near(new GeoPoint3(80, 0, 0), aligned.AlignmentPoint, 1E-6);
        }

        [Fact]
        public void TextHeightPrompt_RefusesZeroAndNegativeAndAsksAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);

            Run(session, "TEXT", P(0, 0), "0");
            Assert.True(session.IsRunning);
            Assert.Contains("Value must be positive and nonzero.", session.History);
            Assert.Equal("Specify height <2.5000>:", session.PromptText);

            Run(session, "-5");
            Assert.True(session.IsRunning);
            Assert.Equal(2, session.History.Count(l => l == "Value must be positive and nonzero."));
            Assert.Equal("Specify height <2.5000>:", session.PromptText);

            Run(session, "3", "0", "OK", Enter);
            Assert.False(session.IsRunning);

            DxfDBText text = Assert.Single(All<DxfDBText>(document.ModelSpace));
            Assert.Equal(3.0, text.Height, 6);
            Assert.Equal("OK", text.TextString);
        }
    }
}
