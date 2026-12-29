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
    /// Audit 57 package pe58a (rows H1, H2, H3, H7, M3, M4, M5, L1, L2, L3): AutoCAD 2021 parity for PEDIT, SPLINEDIT,
    /// JOIN, LIST of polylines and splines, PLINECONVERTMODE, and -BOUNDARY island detection.
    /// </summary>
    public class Audit57Pe58aParityTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static GeoPoint3 P3(double x, double y, double z = 0.0) => new GeoPoint3(x, y, z);

        // ==================== H1: SPLINEDIT AutoCAD 2021 keywords (Edit vertex / Reverse) & Fit data on CV spline ====================

        [Fact]
        public void H1_SplineEdit_UsesAutoCad2021Keywords_AndOffersFitDataOnCvSpline()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "SPLINE", P(0, 0), P(10, 10), P(20, 0), P(30, 10), Enter);
            DxfSpline fitSpline = Assert.Single(All<DxfSpline>(document.ModelSpace));

            Run(session, "SPLINEDIT", new[] { fitSpline.Handle });
            Assert.Equal(
                "Enter an option [Close/Join/Fit data/Edit vertex/convert to Polyline/Reverse/Undo/eXit] <eXit>:",
                session.PromptText
            );

            // _E enters Edit vertex (not rEverse), _R reverses the spline (not Refine).
            Run(session, "E");
            Assert.Equal(
                "Enter a vertex editing option [Add/Delete/Elevate order/Move/Weight/eXit] <eXit>:",
                session.PromptText
            );
            Run(session, "X", "R");
            Assert.Contains("Spline has been reversed.", session.History);
            Near(P3(30, 10), fitSpline.GetControlPointAt(0), 1E-6);

            // Closed spline drops Join and offers Open with Fit data still present.
            Run(session, "C");
            Assert.Equal(
                "Enter an option [Open/Fit data/Edit vertex/convert to Polyline/Reverse/Undo/eXit] <eXit>:",
                session.PromptText
            );
            Run(session, "X");

            // CV spline also offers Fit data and allows entering and exiting Fit data without error.
            CadDocument cvDoc = Blank();
            CadCommandSession cvSession = Start(
                cvDoc,
                "SPLINE",
                "M",
                "CV",
                P(0, 0),
                P(10, 10),
                P(20, 0),
                P(30, 10),
                Enter
            );
            DxfSpline cvSpline = Assert.Single(All<DxfSpline>(cvDoc.ModelSpace));
            Assert.False(cvSpline.HasFitData);

            Run(cvSession, "SPLINEDIT", new[] { cvSpline.Handle });
            Assert.Equal(
                "Enter an option [Close/Join/Fit data/Edit vertex/convert to Polyline/Reverse/Undo/eXit] <eXit>:",
                cvSession.PromptText
            );
            Run(cvSession, "F");
            Assert.Equal(
                "Enter a fit data option\n[Add/Close/Delete/Kink/Move/Purge/Tangents/toLerance/eXit] <eXit>:",
                cvSession.PromptText
            );
            Run(cvSession, "X", "X");
            Assert.False(cvSession.IsRunning);
            Assert.False(cvSpline.HasFitData);
        }

        // ==================== H2: PLINECONVERTMODE, SPLINEDIT convert precision loop/memory & PLINETYPE=0 ====================

        [Fact]
        public void H2_PlineConvertMode_ConvertsSplinesToArcsInPeditAndSplinedit_AndHonorsPrecisionAndPlineType()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "PLINECONVERTMODE");
            Assert.Equal("Enter new value for PLINECONVERTMODE <0>:", session.PromptText);
            Run(session, "-1");
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Run(session, "2");
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Run(session, "1");
            Assert.False(session.IsRunning);

            // PEDIT on fit spline (0,110)-(5,115)-(10,110) with PLINECONVERTMODE=1, precision=4 produces arc bulges.
            Run(session, "PEDITACCEPT", "1", "SPLINE", P(0, 110), P(5, 115), P(10, 110), Enter);
            DxfSpline peditSpline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Run(session, "PEDIT", new[] { peditSpline.Handle });
            Assert.Equal("Specify a precision <10>:", session.PromptText);
            Run(session, "4", "X");

            DxfPolyline peditPoly = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            double[] expectedBulges =
            {
                -0.00753555,
                -0.02713118,
                -0.06594475,
                -0.14621795,
                -0.14621795,
                -0.06594475,
                -0.02713118,
                -0.00753555,
                0.0,
            };
            Assert.Equal(expectedBulges.Length, peditPoly.NumberOfVertices);

            for (int i = 0; i < expectedBulges.Length; i++)
            {
                Assert.True(
                    Math.Abs(expectedBulges[i] - peditPoly.GetBulgeAt(i)) < 1E-7,
                    $"PEDIT bulge[{i}]: expected {expectedBulges[i]}, got {peditPoly.GetBulgeAt(i)}"
                );
            }

            // SPLINEDIT -> convert to Polyline shares precision <4>, loops on -1/100, uses arcs, and honors PLINETYPE=0.
            Run(session, "SPLINE", P(30, 120), P(40, 130), P(50, 120), Enter);
            DxfSpline seSpline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Run(session, "SPLINEDIT", new[] { seSpline.Handle }, "P");
            Assert.Equal("Specify a precision <4>:", session.PromptText);
            Run(session, "-1");
            Assert.Contains("Requires an integer between 0 and 99.", session.History);
            Assert.Equal("Specify a precision <4>:", session.PromptText);
            Run(session, "100");
            Assert.Equal("Specify a precision <4>:", session.PromptText);
            Run(session, "4");
            Assert.False(session.IsRunning);

            DxfPolyline sePoly = All<DxfPolyline>(document.ModelSpace).Last();
            Assert.Equal(expectedBulges.Length, sePoly.NumberOfVertices);

            for (int i = 0; i < expectedBulges.Length; i++)
            {
                Assert.True(
                    Math.Abs(expectedBulges[i] - sePoly.GetBulgeAt(i)) < 1E-7,
                    $"SPLINEDIT bulge[{i}]: expected {expectedBulges[i]}, got {sePoly.GetBulgeAt(i)}"
                );
            }

            // PLINETYPE=0 makes SPLINEDIT -> convert to Polyline create heavy 2D POLYLINE.
            Run(
                session,
                "PLINETYPE",
                "0",
                "PLINECONVERTMODE",
                "0",
                "SPLINE",
                P(60, 120),
                P(70, 130),
                P(80, 120),
                Enter
            );
            DxfSpline heavySpline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Run(session, "SPLINEDIT", new[] { heavySpline.Handle }, "P", "3");
            Assert.False(session.IsRunning);
            Assert.Single(All<DxfPolyline2d>(document.ModelSpace));

            // Subsequent PEDIT sees remembered precision <3>.
            Run(session, "SPLINE", P(90, 120), P(100, 130), P(110, 120), Enter);
            DxfSpline nextSpline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Run(session, "PEDIT", new[] { nextSpline.Handle });
            Assert.Equal("Specify a precision <3>:", session.PromptText);
        }

        // ==================== H3: JOIN single-source prompts (cLose, LINE, POLYLINE, SPLINE, unsupported) ====================

        [Fact]
        public void H3_Join_SingleSourceCloseArcAndEllipse_LinesAndUnsupportedSource()
        {
            // (a) Single-source ARC -> cLose -> CIRCLE.
            CadDocument arcDoc = Blank();
            var arc = new DxfArc(P3(50, 180), GeoVector3.ZAxis, 10.0, 0.0, Math.PI / 2.0);
            arcDoc.Database.ModelSpace.AppendEntity(arc);
            CadCommandSession arcSession = Start(arcDoc, "JOIN", new[] { arc.Handle }, Enter);
            Assert.Equal("Select arcs to join to source or [cLose]:", arcSession.PromptText);
            Run(arcSession, "L");
            Assert.False(arcSession.IsRunning);
            Assert.Contains("Arc converted to a circle.", arcSession.History);
            Assert.Empty(All<DxfArc>(arcDoc.ModelSpace));
            DxfCircle circle = Assert.Single(All<DxfCircle>(arcDoc.ModelSpace));
            Near(P3(50, 180), circle.Center, 1E-6);
            Assert.Equal(10.0, circle.Radius, 6);

            // (b) Single-source ELLIPSE arc -> cLose preserves StartParam and sets EndParam = StartParam + 2*pi
            // (AutoCAD 2021 rv-pe58a-ghfu24/probe.utf8.txt:84-87: 45..225 deg -> 41=0.7853981634, 42=7.0685834706).
            CadDocument ellDoc = Blank();
            double startParam = Math.PI / 4.0;
            var ell = new DxfEllipse(P3(0, 0), GeoVector3.ZAxis, new GeoVector3(10, 0, 0), 0.5, 0.0, Math.PI)
            {
                StartParam = startParam,
                EndParam = startParam + Math.PI,
            };
            ellDoc.Database.ModelSpace.AppendEntity(ell);
            CadCommandSession ellSession = Start(ellDoc, "JOIN", new[] { ell.Handle }, Enter);
            Assert.Equal("Select elliptical arcs to join to source or [cLose]:", ellSession.PromptText);
            Run(ellSession, "L");
            Assert.False(ellSession.IsRunning);
            Assert.Contains("Ellipse successfully closed.", ellSession.History);
            Assert.True(ell.Closed);
            Assert.Equal(startParam, ell.StartParam, 9);
            Assert.Equal(startParam + 2.0 * Math.PI, ell.EndParam, 9);

            // (c) Single-source LINE rejects perpendicular touching LINE (only joins collinear lines).
            CadDocument lineDoc = Blank();
            var l1 = new DxfLine(P3(0, 40), P3(10, 40));
            var lPerp = new DxfLine(P3(10, 40), P3(10, 50));
            var lCol = new DxfLine(P3(15, 40), P3(25, 40));
            lineDoc.Database.ModelSpace.AppendEntity(l1);
            lineDoc.Database.ModelSpace.AppendEntity(lPerp);
            lineDoc.Database.ModelSpace.AppendEntity(lCol);
            CadCommandSession lineSession = Start(lineDoc, "JOIN", new[] { l1.Handle }, Enter);
            Assert.Equal("Select lines to join to source:", lineSession.PromptText);
            Run(lineSession, new[] { lPerp.Handle }, Enter);
            Assert.Contains("0 lines joined to source, 1 object discarded from the operation", lineSession.History);
            Assert.Equal(3, All<DxfLine>(lineDoc.ModelSpace).Count());

            Run(lineSession, "JOIN", new[] { l1.Handle }, Enter, new[] { lCol.Handle }, Enter);
            Assert.Contains("1 line joined to source", lineSession.History);
            Near(P3(25, 40), l1.EndPoint, 1E-6);

            // (d) Single unsupported source (CIRCLE) asks for a supported object; Enter exits cleanly.
            CadDocument badDoc = Blank();
            var c1 = new DxfCircle(P3(0, 0), GeoVector3.ZAxis, 5.0);
            badDoc.Database.ModelSpace.AppendEntity(c1);
            CadCommandSession badSession = Start(badDoc, "JOIN", new[] { c1.Handle }, Enter);
            Assert.Equal(
                "Line, open polyline, arc, elliptical arc, or open spline expected.  Select a supported object:",
                badSession.PromptText
            );
            Run(badSession, Enter);
            Assert.False(badSession.IsRunning);

            // (e) Multi-pick one-by-one with invalid objects first (CIRCLE, POINT, corner LINE, LINE) joins the valid lines.
            CadDocument mixDoc = Blank();
            var mc = new DxfCircle(P3(120, 180), GeoVector3.ZAxis, 5.0);
            var mp = new DxfDBPoint(P3(135, 180));
            var ml1 = new DxfLine(P3(120, 160), P3(130, 160));
            var ml2 = new DxfLine(P3(130, 160), P3(130, 170));
            mixDoc.Database.ModelSpace.AppendEntity(mc);
            mixDoc.Database.ModelSpace.AppendEntity(mp);
            mixDoc.Database.ModelSpace.AppendEntity(ml1);
            mixDoc.Database.ModelSpace.AppendEntity(ml2);

            CadCommandSession mixSession = Start(
                mixDoc,
                "JOIN",
                new[] { mc.Handle },
                new[] { mp.Handle },
                new[] { ml1.Handle },
                new[] { ml2.Handle },
                Enter
            );
            Assert.False(mixSession.IsRunning);
            Assert.Empty(All<DxfLine>(mixDoc.ModelSpace));
            Assert.Single(All<DxfPolyline>(mixDoc.ModelSpace));
            Assert.Contains(
                "2 objects converted to 1 polyline, 2 objects discarded from the operation",
                mixSession.History
            );

            // (f) Single-source SPLINE prompt and combined summary.
            CadDocument spDoc = Blank();
            CadCommandSession spSession = Start(spDoc, "SPLINE", P(0, 120), P(5, 125), P(10, 120), Enter);
            DxfSpline jsp = Assert.Single(All<DxfSpline>(spDoc.ModelSpace));
            var jlTouch = new DxfLine(P3(10, 120), P3(20, 120));
            var jlFar = new DxfLine(P3(50, 120), P3(60, 120));
            spDoc.Database.ModelSpace.AppendEntity(jlTouch);
            spDoc.Database.ModelSpace.AppendEntity(jlFar);
            spDoc.Regen();
            Run(spSession, "JOIN", new[] { jsp.Handle }, Enter);
            Assert.Equal("Select any open curves to join to source:", spSession.PromptText);
            Run(spSession, new[] { jlTouch.Handle, jlFar.Handle }, Enter);
            Assert.Contains("1 object joined to source, 1 object discarded from the operation", spSession.History);
        }

        // ==================== JOIN elliptical arc end-to-end cases vs 10 mm gap (rv2-pe58a/probe.utf8.txt) ====================

        [Fact]
        public void Join_EllipticalArcTouchingOpenCurves_ConvertsToSpline_AndGapCaseDiscardsBoth()
        {
            // AutoCAD 2021 (rv2-pe58a/probe.utf8.txt): ELLIPSE _A (x0,y) (x0+20,y) 5 0 90 runs (x0,y)->(x0+10,y-5).
            // (a) Elliptical arc touching LINE -> "2 objects converted to 1 spline".
            {
                CadDocument doc = Blank();
                var ell = new DxfEllipse(
                    P3(70, 120),
                    GeoVector3.ZAxis,
                    new GeoVector3(-10, 0, 0),
                    0.5,
                    0.0,
                    Math.PI / 2.0
                );
                Near(P3(60, 120), ell.StartPoint, 1E-6);
                Near(P3(70, 115), ell.EndPoint, 1E-6);
                var line = new DxfLine(P3(60, 120), P3(50, 120));
                doc.Database.ModelSpace.AppendEntity(ell);
                doc.Database.ModelSpace.AppendEntity(line);

                CadCommandSession session = Start(doc, "JOIN", new[] { ell.Handle }, new[] { line.Handle }, Enter);
                Assert.False(session.IsRunning);
                Assert.Contains("2 objects converted to 1 spline", session.History);
                Assert.Single(All<DxfSpline>(doc.ModelSpace));
                Assert.Empty(All<DxfEllipse>(doc.ModelSpace));
                Assert.Empty(All<DxfLine>(doc.ModelSpace));
            }

            // (b) Elliptical arc touching LWPOLYLINE -> "2 objects converted to 1 spline".
            {
                CadDocument doc = Blank();
                var ell = new DxfEllipse(
                    P3(70, 150),
                    GeoVector3.ZAxis,
                    new GeoVector3(-10, 0, 0),
                    0.5,
                    0.0,
                    Math.PI / 2.0
                );
                var poly = new DxfPolyline();
                poly.AddVertexAt(0, P(60, 150), 0, 0, 0);
                poly.AddVertexAt(1, P(50, 150), 0, 0, 0);
                poly.AddVertexAt(2, P(50, 140), 0, 0, 0);
                doc.Database.ModelSpace.AppendEntity(ell);
                doc.Database.ModelSpace.AppendEntity(poly);

                CadCommandSession session = Start(doc, "JOIN", new[] { ell.Handle }, new[] { poly.Handle }, Enter);
                Assert.False(session.IsRunning);
                Assert.Contains("2 objects converted to 1 spline", session.History);
                Assert.Single(All<DxfSpline>(doc.ModelSpace));
                Assert.Empty(All<DxfEllipse>(doc.ModelSpace));
                Assert.Empty(All<DxfPolyline>(doc.ModelSpace));
            }

            // (c) Elliptical arc touching a non-coaxial elliptical arc -> "2 objects converted to 1 spline".
            {
                CadDocument doc = Blank();
                var ed = new DxfEllipse(
                    P3(70, 180),
                    GeoVector3.ZAxis,
                    new GeoVector3(-10, 0, 0),
                    0.5,
                    0.0,
                    Math.PI / 2.0
                );
                var ee = new DxfEllipse(
                    P3(50, 180),
                    GeoVector3.ZAxis,
                    new GeoVector3(-10, 0, 0),
                    0.8,
                    Math.PI,
                    1.5 * Math.PI
                );
                Near(P3(60, 180), ed.StartPoint, 1E-6);
                Near(P3(60, 180), ee.StartPoint, 1E-6);
                Near(P3(50, 188), ee.EndPoint, 1E-6);
                doc.Database.ModelSpace.AppendEntity(ed);
                doc.Database.ModelSpace.AppendEntity(ee);

                CadCommandSession session = Start(doc, "JOIN", new[] { ed.Handle }, new[] { ee.Handle }, Enter);
                Assert.False(session.IsRunning);
                Assert.Contains("2 objects converted to 1 spline", session.History);
                Assert.Single(All<DxfSpline>(doc.ModelSpace));
                Assert.Empty(All<DxfEllipse>(doc.ModelSpace));
            }

            // (d) LINE picked first, then touching elliptical arc -> "2 objects converted to 1 spline".
            {
                CadDocument doc = Blank();
                var ell = new DxfEllipse(
                    P3(70, 240),
                    GeoVector3.ZAxis,
                    new GeoVector3(-10, 0, 0),
                    0.5,
                    0.0,
                    Math.PI / 2.0
                );
                var line = new DxfLine(P3(60, 240), P3(50, 240));
                doc.Database.ModelSpace.AppendEntity(ell);
                doc.Database.ModelSpace.AppendEntity(line);

                CadCommandSession session = Start(doc, "JOIN", new[] { line.Handle }, new[] { ell.Handle }, Enter);
                Assert.False(session.IsRunning);
                Assert.Contains("2 objects converted to 1 spline", session.History);
                Assert.Single(All<DxfSpline>(doc.ModelSpace));
                Assert.Empty(All<DxfEllipse>(doc.ModelSpace));
                Assert.Empty(All<DxfLine>(doc.ModelSpace));
            }

            // (e) Audit57 H4 input 2 real geometry (10 mm gap: arc (60,90)-(70,85), LINE (80,90)-(90,90)) -> both discarded.
            {
                CadDocument doc = Blank();
                var ell = new DxfEllipse(
                    P3(70, 90),
                    GeoVector3.ZAxis,
                    new GeoVector3(-10, 0, 0),
                    0.5,
                    0.0,
                    Math.PI / 2.0
                );
                Near(P3(60, 90), ell.StartPoint, 1E-6);
                Near(P3(70, 85), ell.EndPoint, 1E-6);
                var line = new DxfLine(P3(80, 90), P3(90, 90));
                doc.Database.ModelSpace.AppendEntity(ell);
                doc.Database.ModelSpace.AppendEntity(line);

                CadCommandSession session = Start(doc, "JOIN", new[] { ell.Handle }, new[] { line.Handle }, Enter);
                Assert.False(session.IsRunning);
                Assert.Contains("0 objects joined, 2 objects discarded from the operation", session.History);
                Assert.Single(All<DxfEllipse>(doc.ModelSpace));
                Assert.Single(All<DxfLine>(doc.ModelSpace));
                Assert.Empty(All<DxfSpline>(doc.ModelSpace));
            }
        }

        [Fact]
        public void Join_EllipticalArcPickedFirstWithTouchingSpline_WritesConvertedTo1Spline()
        {
            // AutoCAD 2021 (rv2-pe58a/probe.utf8.txt:262-306): elliptical arc picked first + touching fit SPLINE
            // -> "2 objects converted to 1 spline" (even if the spline was created before the elliptical arc).
            foreach (bool splineCreatedFirst in new[] { false, true })
            {
                CadDocument doc = Blank();
                DxfEllipse ef = null;
                DxfSpline sf = null;

                if (splineCreatedFirst)
                {
                    Start(doc, "SPLINE", P(60, 210), P(50, 215), P(40, 210), P(30, 215), Enter);
                    sf = Assert.Single(All<DxfSpline>(doc.ModelSpace));
                    ef = new DxfEllipse(
                        P3(70, 210),
                        GeoVector3.ZAxis,
                        new GeoVector3(-10, 0, 0),
                        0.5,
                        0.0,
                        Math.PI / 2.0
                    );
                    doc.Database.ModelSpace.AppendEntity(ef);
                    doc.Regen();
                }
                else
                {
                    ef = new DxfEllipse(
                        P3(70, 210),
                        GeoVector3.ZAxis,
                        new GeoVector3(-10, 0, 0),
                        0.5,
                        0.0,
                        Math.PI / 2.0
                    );
                    doc.Database.ModelSpace.AppendEntity(ef);
                    Start(doc, "SPLINE", P(60, 210), P(50, 215), P(40, 210), P(30, 215), Enter);
                    sf = Assert.Single(All<DxfSpline>(doc.ModelSpace));
                }

                CadCommandSession session = Start(doc, "JOIN", new[] { ef.Handle }, new[] { sf.Handle }, Enter);
                Assert.False(session.IsRunning);
                Assert.Contains("2 objects converted to 1 spline", session.History);
                Assert.Single(All<DxfSpline>(doc.ModelSpace));
                Assert.Empty(All<DxfEllipse>(doc.ModelSpace));
            }

            // AutoCAD 2021 (04-join.utf8.txt:613): SPLINE picked first + touching LINE still writes "2 objects joined into 1 spline".
            {
                CadDocument doc = Blank();
                CadCommandSession session = Start(doc, "SPLINE", P(0, 120), P(5, 125), P(10, 120), Enter);
                DxfSpline sp = Assert.Single(All<DxfSpline>(doc.ModelSpace));
                var line = new DxfLine(P3(10, 120), P3(20, 120));
                doc.Database.ModelSpace.AppendEntity(line);
                doc.Regen();

                Run(session, "JOIN", new[] { sp.Handle }, new[] { line.Handle }, Enter);
                Assert.False(session.IsRunning);
                Assert.Contains("2 objects joined into 1 spline", session.History);
                Assert.Single(All<DxfSpline>(doc.ModelSpace));
                Assert.Empty(All<DxfLine>(doc.ModelSpace));
            }
        }

        // ==================== H7: PEDIT Edit vertex Break same interior vertex & Tangent on LWPOLYLINE ====================

        [Fact]
        public void H7_PeditEditVertex_BreakSameInteriorVertexSplitsOpenAndClosed_AndTangentAppliesOnLwPolylineFit()
        {
            // (a) Open LWPOLYLINE break at same interior vertex v1 -> 2 open polylines, preserving bulge on tail.
            CadDocument openDoc = Blank();
            var openPoly = new DxfPolyline();
            openPoly.AddVertexAt(0, P(0, 0), 0, 0, 0);
            openPoly.AddVertexAt(1, P(10, 0), 0.5, 0, 0);
            openPoly.AddVertexAt(2, P(20, 0), 0, 0, 0);
            openPoly.AddVertexAt(3, P(30, 0), 0, 0, 0);
            openDoc.Database.ModelSpace.AppendEntity(openPoly);

            CadCommandSession openSession = Start(
                openDoc,
                "PEDIT",
                new[] { openPoly.Handle },
                "E",
                "N",
                "B",
                "G",
                "X",
                "X"
            );
            Assert.DoesNotContain("*Invalid*", openSession.History);
            List<DxfPolyline> openPieces = All<DxfPolyline>(openDoc.ModelSpace).ToList();
            Assert.Equal(2, openPieces.Count);
            Assert.Equal(2, openPieces[0].NumberOfVertices);
            Near(P(10, 0), openPieces[0].GetPoint2dAt(1), 1E-6);
            Assert.Equal(0.0, openPieces[0].GetBulgeAt(1), 6);
            Assert.Equal(3, openPieces[1].NumberOfVertices);
            Near(P(10, 0), openPieces[1].GetPoint2dAt(0), 1E-6);
            Assert.Equal(0.5, openPieces[1].GetBulgeAt(0), 6);
            Near(P(30, 0), openPieces[1].GetPoint2dAt(2), 1E-6);

            // (b) Closed LWPOLYLINE break at same interior vertex v1 -> 2 open polylines: (0,0)-(10,0) and (10,0)-(10,10)-(0,10)-(0,0).
            CadDocument closedDoc = Blank();
            var closedPoly = new DxfPolyline { Closed = true };
            closedPoly.AddVertexAt(0, P(0, 0), 0, 0, 0);
            closedPoly.AddVertexAt(1, P(10, 0), 0, 0, 0);
            closedPoly.AddVertexAt(2, P(10, 10), 0, 0, 0);
            closedPoly.AddVertexAt(3, P(0, 10), 0, 0, 0);
            closedDoc.Database.ModelSpace.AppendEntity(closedPoly);

            CadCommandSession closedSession = Start(
                closedDoc,
                "PEDIT",
                new[] { closedPoly.Handle },
                "E",
                "N",
                "B",
                "G",
                "X",
                "X"
            );
            Assert.DoesNotContain("*Invalid*", closedSession.History);
            List<DxfPolyline> closedPieces = All<DxfPolyline>(closedDoc.ModelSpace).ToList();
            Assert.Equal(2, closedPieces.Count);
            Assert.False(closedPieces[0].Closed);
            Assert.Equal(2, closedPieces[0].NumberOfVertices);
            Assert.False(closedPieces[1].Closed);
            Assert.Equal(4, closedPieces[1].NumberOfVertices);
            Near(P(10, 0), closedPieces[1].GetPoint2dAt(0), 1E-6);
            Near(P(0, 0), closedPieces[1].GetPoint2dAt(3), 1E-6);

            // (c) Closed LWPOLYLINE break at v0 or vLast is *Invalid* (measured in AutoCAD 2021 probe3).
            CadDocument endDoc = Blank();
            var endPoly = new DxfPolyline { Closed = true };
            endPoly.AddVertexAt(0, P(0, 0), 0, 0, 0);
            endPoly.AddVertexAt(1, P(10, 0), 0, 0, 0);
            endPoly.AddVertexAt(2, P(10, 10), 0, 0, 0);
            endPoly.AddVertexAt(3, P(0, 10), 0, 0, 0);
            endDoc.Database.ModelSpace.AppendEntity(endPoly);
            CadCommandSession endSession = Start(
                endDoc,
                "PEDIT",
                new[] { endPoly.Handle },
                "E",
                "B",
                "G",
                "N",
                "N",
                "N",
                "B",
                "G",
                "X",
                "X"
            );
            Assert.Equal(2, endSession.History.Count(l => l == "*Invalid*"));
            Assert.Single(All<DxfPolyline>(endDoc.ModelSpace));

            // (d) LWPOLYLINE Edit vertex -> Tangent -> Fit applies user tangents matching AutoCAD 2021 (07-zoom-deep:418-420).
            CadDocument tanDoc = Blank();
            var tanPoly = new DxfPolyline();
            tanPoly.AddVertexAt(0, P(0, 0), 0, 0, 0);
            tanPoly.AddVertexAt(1, P(10, 0), 0, 0, 0);
            tanPoly.AddVertexAt(2, P(20, 10), 0, 0, 0);
            tanPoly.AddVertexAt(3, P(30, 10), 0, 0, 0);
            tanDoc.Database.ModelSpace.AppendEntity(tanPoly);

            Start(tanDoc, "PEDIT", new[] { tanPoly.Handle }, "E", "T", "45", "N", "T", "0", "X", "F", "X");
            DxfPolyline2d fitted = Assert.Single(All<DxfPolyline2d>(tanDoc.ModelSpace));
            List<DxfVertex2d> verts = fitted.ToList();
            Assert.Equal(6, verts.Count);
            Assert.True(verts[0].TangentUsed);
            Assert.Equal(Math.PI / 4.0, verts[0].Tangent, 4);
            Assert.True(verts[1].TangentUsed);
            Assert.Equal(0.0, verts[1].Tangent, 4);
            Assert.Equal(0.3494, verts[1].Bulge, 3);
            Near(P3(14.7122, 3.7504), verts[2].Position, 1E-3);
        }

        // ==================== M3: SPLINEDIT Open on closed fit spline & Fit data toLerance negative loop ====================

        [Fact]
        public void M3_SplineEdit_OpenOnClosedFitSplinePurgesFitDataAndSplitsClosingSpan_AndToleranceLoopsOnNegative()
        {
            // (a) Top-level Open after Close on a fit spline purges fit data and splits off the closing span
            // (preserving the closed spline's first 4 control points and AutoCAD 2021's knots 0 x4, 14.1421, 28.2843, 42.4264 x4;
            // the control-point coordinates differ from AutoCAD 2021 03:126-127 because of an older Close fault on this 4-point fit spline).
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc, "SPLINE", P(0, 0), P(10, 10), P(20, 0), P(30, 10), Enter);
            DxfSpline spline = Assert.Single(All<DxfSpline>(doc.ModelSpace));
            Run(session, "SPLINEDIT", new[] { spline.Handle }, "C");
            List<GeoPoint3> closedCps = spline.ControlPoints.ToList();
            Run(session, "O", "X");

            Assert.False(spline.Closed);
            Assert.False(spline.HasFitData);
            Assert.Equal(6, spline.NumControlPoints);
            double[] expectedKnots =
            {
                0.0,
                0.0,
                0.0,
                0.0,
                14.14213562373095,
                28.2842712474619,
                42.42640687119285,
                42.42640687119285,
                42.42640687119285,
                42.42640687119285,
            };
            Assert.Equal(expectedKnots.Length, spline.Knots.Count);

            for (int i = 0; i < expectedKnots.Length; i++)
            {
                Assert.Equal(expectedKnots[i], spline.Knots[i], 5);
            }

            Near(closedCps[0], spline.GetControlPointAt(0), 1E-6);
            Near(closedCps[1], spline.GetControlPointAt(1), 1E-6);
            Near(closedCps[2], spline.GetControlPointAt(2), 1E-6);
            Near(closedCps[3], spline.GetControlPointAt(3), 1E-6);
            Near(P3(30.0, 10.0), spline.GetControlPointAt(5), 1E-6);

            // (b) Fit data -> toLerance rejects negative with "Value must be positive." and re-prompts.
            CadDocument tolDoc = Blank();
            CadCommandSession tolSession = Start(tolDoc, "SPLINE", P(0, 0), P(10, 10), P(20, 0), P(30, 10), Enter);
            DxfSpline tolSpline = Assert.Single(All<DxfSpline>(tolDoc.ModelSpace));
            Run(tolSession, "SPLINEDIT", new[] { tolSpline.Handle }, "F", "L");
            Assert.Equal("Enter fit tolerance <1.0000E-10>:", tolSession.PromptText);
            Run(tolSession, "-1");
            Assert.Contains("Value must be positive.", tolSession.History);
            Assert.Equal("Enter fit tolerance <1.0000E-10>:", tolSession.PromptText);
            Run(tolSession, "0.5", "X", "X");
            Assert.Equal(0.5, tolSpline.FitTolerance, 6);
        }

        // ==================== M4: PEDIT Multiple No returns to prompt, Edit vertex Width negative loops, 2-vertex Spline stays LW ====================

        [Fact]
        public void M4_Pedit_MultipleNoReturnsToSelect_EditVertexWidthLoopsNegative_AndTwoVertexSplineStaysLightweight()
        {
            // (a) PEDIT Multiple with PEDITACCEPT=0, only lines, answer No -> returns to "Select polyline or [Multiple]:".
            CadDocument doc = Blank();
            var l1 = new DxfLine(P3(0, 0), P3(10, 0));
            var l2 = new DxfLine(P3(12, 0), P3(22, 0));
            doc.Database.ModelSpace.AppendEntity(l1);
            doc.Database.ModelSpace.AppendEntity(l2);
            CadCommandSession session = Start(doc, "PEDIT", "M", new[] { l1.Handle, l2.Handle }, Enter, "N");
            Assert.True(session.IsRunning);
            Assert.Equal("Select polyline or [Multiple]:", session.PromptText);
            Run(session, Esc);

            // (b) Edit vertex -> Width loops immediately on negative starting width and negative ending width.
            var pl = new DxfPolyline();
            pl.AddVertexAt(0, P(0, 0), 0, 0, 0);
            pl.AddVertexAt(1, P(10, 0), 0, 0, 0);
            pl.AddVertexAt(2, P(20, 0), 0, 0, 0);
            doc.Database.ModelSpace.AppendEntity(pl);
            doc.Regen();
            Run(session, "PEDIT", new[] { pl.Handle }, "E", "W");
            Assert.Equal("Specify starting width for next segment <0.0000>:", session.PromptText);
            Run(session, "-1");
            Assert.Contains("Value must be positive.", session.History);
            Assert.Equal("Specify starting width for next segment <0.0000>:", session.PromptText);
            Run(session, "1");
            Assert.Equal("Specify ending width for next segment <1.0000>:", session.PromptText);
            Run(session, "-2");
            Assert.Equal("Specify ending width for next segment <1.0000>:", session.PromptText);
            Run(session, "2", "X", "X");
            Assert.Equal(1.0, pl.GetStartWidthAt(0), 6);
            Assert.Equal(2.0, pl.GetEndWidthAt(0), 6);

            // (c) PEDIT -> Spline on 2-vertex open LWPOLYLINE leaves it as LWPOLYLINE.
            CadDocument twoDoc = Blank();
            var two = new DxfPolyline();
            two.AddVertexAt(0, P(0, 0), 0, 0, 0);
            two.AddVertexAt(1, P(10, 0), 0, 0, 0);
            twoDoc.Database.ModelSpace.AppendEntity(two);
            Start(twoDoc, "PEDIT", new[] { two.Handle }, "S", "X");
            Assert.Single(All<DxfPolyline>(twoDoc.ModelSpace));
            Assert.Empty(All<DxfPolyline2d>(twoDoc.ModelSpace));
        }

        // ==================== M5: SPLINEDIT Edit vertex Delete lowers degree & Weight <= 0 message ====================

        [Fact]
        public void M5_SplineEdit_EditVertexDeleteLowersDegreeToMin2_AndWeightZeroSaysPositiveAndNonzero()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc, "SPLINE", "M", "CV", P(0, 0), P(10, 10), P(20, 0), P(30, 10), Enter);
            DxfSpline spline = Assert.Single(All<DxfSpline>(doc.ModelSpace));
            Assert.Equal(3, spline.Degree);
            Assert.Equal(4, spline.NumControlPoints);

            // Delete control vertex at (10,10): degree drops 3 -> 2, control points 4 -> 3,
            // knots 0,0,0,1,1,1 and CVs (0,0), (20,0), (30,10) (AutoCAD 2021 probe4.utf8.txt:89-91).
            Run(session, "SPLINEDIT", new[] { spline.Handle }, "E", "D", P(10, 10));
            Assert.Equal(2, spline.Degree);
            Assert.Equal(3, spline.NumControlPoints);
            double[] deg2Knots = { 0.0, 0.0, 0.0, 1.0, 1.0, 1.0 };
            Assert.Equal(deg2Knots.Length, spline.Knots.Count);

            for (int i = 0; i < deg2Knots.Length; i++)
            {
                Assert.Equal(deg2Knots[i], spline.Knots[i], 9);
            }

            Near(P3(0, 0), spline.GetControlPointAt(0), 1E-6);
            Near(P3(20, 0), spline.GetControlPointAt(1), 1E-6);
            Near(P3(30, 10), spline.GetControlPointAt(2), 1E-6);

            // Delete (20,0): degree drops 2 -> 1, control points 3 -> 2, prints "Cannot delete beyond this." and returns to vertex menu.
            Run(session, P(20, 0));
            Assert.Equal(1, spline.Degree);
            Assert.Equal(2, spline.NumControlPoints);
            Assert.Contains("Cannot delete beyond this.", session.History);
            Assert.Equal(
                "Enter a vertex editing option [Add/Delete/Elevate order/Move/Weight/eXit] <eXit>:",
                session.PromptText
            );

            // Weight <= 0 prints "Value must be positive and nonzero.".
            Run(session, "W", "0");
            Assert.Contains("Value must be positive and nonzero.", session.History);
            Run(session, "-1");
            Assert.Equal(2, session.History.Count(l => l == "Value must be positive and nonzero."));
            Run(session, "X", "X", "X");
        }

        // ==================== L1: JOIN single-line combined summary with discarded count ====================

        [Fact]
        public void L1_Join_CombinesJoinedAndDiscardedCountsOnOneLine()
        {
            CadDocument doc = Blank();
            var mc = new DxfCircle(P3(120, 180), GeoVector3.ZAxis, 5.0);
            var mp = new DxfDBPoint(P3(135, 180));
            var ml1 = new DxfLine(P3(120, 160), P3(130, 160));
            var ml2 = new DxfLine(P3(130, 160), P3(140, 160));
            doc.Database.ModelSpace.AppendEntity(mc);
            doc.Database.ModelSpace.AppendEntity(mp);
            doc.Database.ModelSpace.AppendEntity(ml1);
            doc.Database.ModelSpace.AppendEntity(ml2);

            CadCommandSession session = Start(
                doc,
                "JOIN",
                new[] { ml1.Handle, ml2.Handle, mc.Handle, mp.Handle },
                Enter
            );
            // AutoCAD 2021, a circle and a point made before two lines that touch: a polyline, not one line.
            Assert.Contains(
                "2 objects converted to 1 polyline, 2 objects discarded from the operation",
                session.History
            );
            Assert.DoesNotContain("2 objects discarded from the operation", session.History);
        }

        // ==================== L2: LIST open variable-width LWPOLYLINE omits last vertex widths & default FitTolerance 1.0000E-10 ====================

        [Fact]
        public void L2_List_OmitsLastVertexWidthsOnOpenVariableLwPolyline_AndShowsDefaultSplineFitTolerance1E10()
        {
            CadDocument doc = Blank();
            var openVar = new DxfPolyline();
            openVar.AddVertexAt(0, P(0, 40), 0, 1, 2);
            openVar.AddVertexAt(1, P(10, 40), 0, 2, 2);
            openVar.AddVertexAt(2, P(20, 50), 0, 2, 2);
            doc.Database.ModelSpace.AppendEntity(openVar);

            CadCommandSession session = Start(doc, "LIST", new[] { openVar.Handle }, Enter);
            int lastPtIdx = session.History.ToList().FindIndex(l => l.Contains("X=  20.0000  Y=  50.0000"));
            Assert.True(lastPtIdx >= 0);
            List<string> afterLast = session.History.Skip(lastPtIdx + 1).ToList();
            Assert.DoesNotContain(afterLast, l => l.Contains("starting width") || l.Contains("ending width"));

            // Fresh SPLINE has default FitTolerance = 1.0000E-10 shown in LIST and SPLINEDIT -> Fit data -> toLerance.
            Run(session, "SPLINE", P(0, 80), P(5, 85), P(10, 80), P(15, 85), Enter);
            DxfSpline spline = Assert.Single(All<DxfSpline>(doc.ModelSpace));
            Run(session, "LIST", new[] { spline.Handle }, Enter);
            Assert.Contains("              Fit point tolerance: 1.0000E-10", session.History);
        }

        // ==================== L3: -BOUNDARY Island detection syncs HPISLANDDETECTIONMODE & refuses invalid with Yes/No ====================

        [Fact]
        public void L3_MinusBoundary_IslandDetectionSyncsHpIslandDetectionMode_AndRefusesInvalidWithYesOrNoPlease()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc, "HPISLANDDETECTIONMODE", "0", "-BOUNDARY", "A", "I");
            Assert.Equal("Do you want island detection? [Yes/No] <N>:", session.PromptText);
            Run(session, "abc");
            Assert.Contains("Yes or No, please.", session.History);
            Assert.Equal("Do you want island detection? [Yes/No] <N>:", session.PromptText);
            Run(session, "Y", Enter, Enter, "HPISLANDDETECTIONMODE");
            Assert.Equal("Enter new value for HPISLANDDETECTIONMODE <1>:", session.PromptText);
        }
    }
}
