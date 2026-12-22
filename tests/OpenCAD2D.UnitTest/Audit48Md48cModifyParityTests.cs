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
    /// Parity tests for audit48 package md48c (rows 4, 5, 6, 7-vars EDGEMODE/PROJMODE/EXPLMODE, 9, 12, 13),
    /// each checked directly against AutoCAD 2021's headless accoreconsole.
    /// </summary>
    public sealed class Audit48Md48cModifyParityTests
    {
        private static readonly GeoVector3 Up = GeoVector3.ZAxis;

        private static CadDocument Drawing(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");

            foreach (DxfEntity entity in entities)
            {
                database.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(database, "md48c.dxf");
        }

        private static void UndoesToTheBytes(CadDocument document, string before, string step)
        {
            Assert.Equal(step, document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
            Assert.False(document.CanUndo);
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfLine Line3(double x1, double y1, double z1, double x2, double y2, double z2) =>
            new DxfLine(new GeoPoint3(x1, y1, z1), new GeoPoint3(x2, y2, z2));

        private static DxfPolyline ClosedRect(double x1, double y1, double x2, double y2)
        {
            var poly = new DxfPolyline { Closed = true };
            poly.AddVertexAt(0, new GeoPoint2(x1, y1), 0.0, 0.0, 0.0);
            poly.AddVertexAt(1, new GeoPoint2(x2, y1), 0.0, 0.0, 0.0);
            poly.AddVertexAt(2, new GeoPoint2(x2, y2), 0.0, 0.0, 0.0);
            poly.AddVertexAt(3, new GeoPoint2(x1, y2), 0.0, 0.0, 0.0);
            return poly;
        }

        private static DxfUnknownEntity AddRectRegion(CadDocument document, double x1, double y1, double x2, double y2)
        {
            DxfPolyline box = ClosedRect(x1, y1, x2, y2);
            DxfRegionShape shape = DxfRegionShape.Create(new DxfCurve[] { box }, null, Tolerance.Default);
            DxfUnknownEntity region = DxfUnknownEntity.CreateRegion(shape, document.Database);
            document.Database.ModelSpace.AppendEntity(region);
            return region;
        }

        private static DxfBlockTableRecord DefineLineBlock(CadDocument document, string name, bool explodable = true)
        {
            var block = new DxfBlockTableRecord { Name = name, Explodable = explodable };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            return block;
        }

        // Row 4: BREAKATPOINT and BREAK @ on closed LWPOLYLINE and closed heavy 2D POLYLINE (AutoCAD probe1).
        [Fact]
        public void Row4_BreakAtPointAndBreakAt_SplitsClosedPolylines_AndKeepsClosedSplineRefusal()
        {
            // (a) BREAKATPOINT at mid-segment (5,0) splits closed LWPOLYLINE into 2 open LWPOLYLINEs.
            DxfPolyline closed = ClosedRect(0, 0, 10, 10);
            CadDocument doc = Drawing(closed);
            CadCommandSession session = Start(doc, "BREAKATPOINT", P(5, 0), P(5, 0));

            Assert.DoesNotContain("A closed object is not broken at one point.", session.History);
            List<DxfPolyline> pieces = All<DxfPolyline>(doc.ModelSpace).OrderBy(p => p.NumberOfVertices).ToList();
            Assert.Equal(2, pieces.Count);
            Assert.All(pieces, p => Assert.False(p.Closed));
            Assert.Equal(2, pieces[0].NumberOfVertices);
            Near(P(0, 0), pieces[0].GetPoint2dAt(0));
            Near(P(5, 0), pieces[0].GetPoint2dAt(1));
            Assert.Equal(5, pieces[1].NumberOfVertices);
            Near(P(5, 0), pieces[1].GetPoint2dAt(0));
            Near(P(10, 0), pieces[1].GetPoint2dAt(1));
            Near(P(10, 10), pieces[1].GetPoint2dAt(2));
            Near(P(0, 10), pieces[1].GetPoint2dAt(3));
            Near(P(0, 0), pieces[1].GetPoint2dAt(4));

            // (b) BREAK F (5,0) @ gives the same 2 open LWPOLYLINEs.
            DxfPolyline closedForBreak = ClosedRect(0, 0, 10, 10);
            CadDocument breakDoc = Drawing(closedForBreak);
            Start(breakDoc, "BREAK", P(5, 0), "F", P(5, 0), "@");
            List<DxfPolyline> breakPieces = All<DxfPolyline>(breakDoc.ModelSpace)
                .OrderBy(p => p.NumberOfVertices)
                .ToList();
            Assert.Equal(2, breakPieces.Count);
            Assert.All(breakPieces, p => Assert.False(p.Closed));
            Assert.Equal(2, breakPieces[0].NumberOfVertices);
            Assert.Equal(5, breakPieces[1].NumberOfVertices);

            // (c) BREAKATPOINT at vertex 0 (0,0) leaves closed LWPOLYLINE unchanged with no error.
            DxfPolyline closedV0 = ClosedRect(0, 0, 10, 10);
            CadDocument v0Doc = Drawing(closedV0);
            CadCommandSession v0Session = Start(v0Doc, "BREAKATPOINT", P(0, 0), P(0, 0));
            DxfPolyline stillClosed = Assert.Single(All<DxfPolyline>(v0Doc.ModelSpace));
            Assert.True(stillClosed.Closed);
            Assert.DoesNotContain("A closed object is not broken at one point.", v0Session.History);

            // (d) BREAKATPOINT at vertex 1 (10,0) splits into 2 open LWPOLYLINEs (2 verts & 4 verts).
            DxfPolyline closedV1 = ClosedRect(0, 0, 10, 10);
            CadDocument v1Doc = Drawing(closedV1);
            Start(v1Doc, "BREAKATPOINT", P(10, 0), P(10, 0));
            List<DxfPolyline> v1Pieces = All<DxfPolyline>(v1Doc.ModelSpace).OrderBy(p => p.NumberOfVertices).ToList();
            Assert.Equal(2, v1Pieces.Count);
            Assert.Equal(2, v1Pieces[0].NumberOfVertices);
            Assert.Equal(4, v1Pieces[1].NumberOfVertices);

            // (e) Tapered width (1..3) and bulge (1.0) preserved across split (AutoCAD BAP_CLOSED_WIDTH_BULGE).
            var styled = new DxfPolyline { Closed = true };
            styled.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 1.0, 3.0);
            styled.AddVertexAt(1, new GeoPoint2(10, 0), 1.0, 3.0, 3.0);
            styled.AddVertexAt(2, new GeoPoint2(10, 10), 0.0, 3.0, 3.0);
            styled.AddVertexAt(3, new GeoPoint2(0, 10), 0.0, 3.0, 3.0);
            CadDocument styledDoc = Drawing(styled);
            Start(styledDoc, "BREAKATPOINT", P(5, 0), P(5, 0));
            List<DxfPolyline> styledPieces = All<DxfPolyline>(styledDoc.ModelSpace)
                .OrderBy(p => p.NumberOfVertices)
                .ToList();
            Assert.Equal(2, styledPieces.Count);
            Assert.Equal(1.0, styledPieces[0].GetStartWidthAt(0), 6);
            Assert.Equal(2.0, styledPieces[0].GetEndWidthAt(0), 6);
            Assert.Equal(2.0, styledPieces[1].GetStartWidthAt(0), 6);
            Assert.Equal(3.0, styledPieces[1].GetEndWidthAt(0), 6);
            Assert.Equal(1.0, styledPieces[1].GetBulgeAt(1), 6);

            // (f) Closed heavy 2D POLYLINE splits into 2 open heavy 2D POLYLINEs (AutoCAD BAP_CLOSED_HEAVY).
            var heavy = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 0, 0),
                    new GeoPoint3(10, 10, 0),
                    new GeoPoint3(0, 10, 0),
                },
                0.0,
                true,
                0.0,
                0.0,
                new[] { 0.0, 0.0, 0.0, 0.0 }
            );
            CadDocument heavyDoc = Drawing(heavy);
            Start(heavyDoc, "BREAKATPOINT", P(5, 0), P(5, 0));
            List<DxfPolyline2d> heavyPieces = All<DxfPolyline2d>(heavyDoc.ModelSpace).OrderBy(p => p.Count()).ToList();
            Assert.Equal(2, heavyPieces.Count);
            Assert.All(heavyPieces, p => Assert.False(p.Closed));
            Assert.Equal(2, heavyPieces[0].Count());
            Assert.Equal(5, heavyPieces[1].Count());

            // (g) Closed periodic SPLINE refuses with AutoCAD's exact message (AutoCAD BAP_CLOSED_SPLINE).
            CadDocument splineDoc = Blank();
            CadCommandSession splineSession = Start(
                splineDoc,
                "SPLINE",
                P(0, 0),
                P(10, 0),
                P(10, 10),
                P(0, 10),
                "C",
                Enter
            );
            DxfSpline closedSpline = Assert.Single(All<DxfSpline>(splineDoc.ModelSpace));
            Assert.True(closedSpline.Closed);
            Run(splineSession, "BREAKATPOINT", new[] { closedSpline.Handle }, P(5, 0));
            Assert.Contains("Cannot break a closed, periodic curve at only one point.", splineSession.History);
            Assert.Single(All<DxfSpline>(splineDoc.ModelSpace));
        }

        // Row 5: JOIN of circular arcs forming 360 degrees prompts to convert to CIRCLE (AutoCAD probe2).
        [Fact]
        public void Row5_JoinArcsFormingFullCircle_PromptsAndConvertsOnYes_LeavesUntouchedOnNo()
        {
            // (a) Two half arcs -> Yes (default Enter) -> CIRCLE, single undo restores both arcs.
            var a1 = new DxfArc(new GeoPoint3(0, 0, 0), 10, 0, Math.PI);
            var a2 = new DxfArc(new GeoPoint3(0, 0, 0), 10, Math.PI, 2.0 * Math.PI);
            CadDocument doc = Drawing(a1, a2);
            string before = doc.Database.ToText();

            CadCommandSession session = Start(doc, "JOIN", new[] { a1.Handle, a2.Handle }, Enter);
            Assert.Equal(
                "Combined arc segments form a circle.  Convert to circle? [Yes/No] <Yes>:",
                session.PromptText
            );
            Run(session, Enter);
            Assert.Contains("2 arcs joined and converted to circle", session.History);
            Assert.Empty(All<DxfArc>(doc.ModelSpace));
            Assert.Empty(All<DxfPolyline>(doc.ModelSpace));
            DxfCircle circle = Assert.Single(All<DxfCircle>(doc.ModelSpace));
            Near(new GeoPoint3(0, 0, 0), circle.Center);
            Assert.Equal(10.0, circle.Radius, 9);
            UndoesToTheBytes(doc, before, "JOIN");

            // (b) Two half arcs -> No -> leaves both arcs untouched, no circle, no polyline, no discarded line.
            var b1 = new DxfArc(new GeoPoint3(0, 0, 0), 10, 0, Math.PI);
            var b2 = new DxfArc(new GeoPoint3(0, 0, 0), 10, Math.PI, 2.0 * Math.PI);
            CadDocument noDoc = Drawing(b1, b2);
            CadCommandSession noSession = Start(noDoc, "JOIN", new[] { b1.Handle, b2.Handle }, Enter, "N");
            Assert.Equal(2, All<DxfArc>(noDoc.ModelSpace).Count);
            Assert.Empty(All<DxfCircle>(noDoc.ModelSpace));
            Assert.Empty(All<DxfPolyline>(noDoc.ModelSpace));
            Assert.DoesNotContain(noSession.History, l => l.Contains("discarded"));

            // (c) Three 120-degree arcs -> Yes -> "3 arcs joined and converted to circle".
            var t1 = new DxfArc(new GeoPoint3(0, 0, 0), 10, 0, 2.0 * Math.PI / 3.0);
            var t2 = new DxfArc(new GeoPoint3(0, 0, 0), 10, 2.0 * Math.PI / 3.0, 4.0 * Math.PI / 3.0);
            var t3 = new DxfArc(new GeoPoint3(0, 0, 0), 10, 4.0 * Math.PI / 3.0, 2.0 * Math.PI);
            CadDocument threeDoc = Drawing(t1, t2, t3);
            CadCommandSession threeSession = Start(
                threeDoc,
                "JOIN",
                new[] { t1.Handle, t2.Handle, t3.Handle },
                Enter,
                "Y"
            );
            Assert.Contains("3 arcs joined and converted to circle", threeSession.History);
            Assert.Single(All<DxfCircle>(threeDoc.ModelSpace));

            // (d) Overlapping arcs covering 360 degrees -> Yes -> CIRCLE.
            var o1 = new DxfArc(new GeoPoint3(0, 0, 0), 10, 0, 210.0 * Math.PI / 180.0);
            var o2 = new DxfArc(new GeoPoint3(0, 0, 0), 10, Math.PI, 30.0 * Math.PI / 180.0);
            CadDocument ovDoc = Drawing(o1, o2);
            CadCommandSession ovSession = Start(ovDoc, "JOIN", new[] { o1.Handle, o2.Handle }, Enter, "Y");
            Assert.Contains("2 arcs joined and converted to circle", ovSession.History);
            Assert.Single(All<DxfCircle>(ovDoc.ModelSpace));

            // (e) Source mode (pick 1 arc, Enter, pick 2nd half arc, Enter) -> prompts and converts to CIRCLE.
            var s1 = new DxfArc(new GeoPoint3(0, 0, 0), 10, 0, Math.PI);
            var s2 = new DxfArc(new GeoPoint3(0, 0, 0), 10, Math.PI, 2.0 * Math.PI);
            CadDocument srcDoc = Drawing(s1, s2);
            CadCommandSession srcSession = Start(
                srcDoc,
                "JOIN",
                new[] { s1.Handle },
                Enter,
                new[] { s2.Handle },
                Enter
            );
            Assert.Equal(
                "Combined arc segments form a circle.  Convert to circle? [Yes/No] <Yes>:",
                srcSession.PromptText
            );
            Run(srcSession, "Y");
            Assert.Contains("2 arcs joined and converted to circle", srcSession.History);
            Assert.Single(All<DxfCircle>(srcDoc.ModelSpace));

            // (f) Two gapped arcs (0..90 and 180..270) do NOT prompt for circle; they join into 1 arc.
            var g1 = new DxfArc(new GeoPoint3(0, 0, 0), 10, 0, Math.PI / 2.0);
            var g2 = new DxfArc(new GeoPoint3(0, 0, 0), 10, Math.PI, 1.5 * Math.PI);
            CadDocument gapDoc = Drawing(g1, g2);
            CadCommandSession gapSession = Start(gapDoc, "JOIN", new[] { g1.Handle, g2.Handle }, Enter);
            Assert.Contains("2 arcs joined into 1 arc", gapSession.History);
            Assert.Single(All<DxfArc>(gapDoc.ModelSpace));
            Assert.Empty(All<DxfCircle>(gapDoc.ModelSpace));
        }

        // Row 6: TRIM and EXTEND with a REGION as cutting/boundary edge (AutoCAD 01b and probe1).
        [Fact]
        public void Row6_TrimAndExtend_WithRegionAsEdge_CutsAndExtends_AndDoesNotExtendRegionEdges()
        {
            // (a) Standard TRIM with REGION as cutting edge.
            CadDocument doc = Blank();
            DxfUnknownEntity region = AddRectRegion(doc, 50, 0, 70, 20);
            var cross = new DxfLine(new GeoPoint3(40, 10, 0), new GeoPoint3(80, 10, 0));
            doc.Database.ModelSpace.AppendEntity(cross);

            Start(doc, "TRIM", "O", "S", "T", new[] { region.Handle }, Enter, P(60, 10), Enter);
            List<DxfLine> trimmed = All<DxfLine>(doc.ModelSpace).OrderBy(l => l.StartPoint.X).ToList();
            Assert.Equal(2, trimmed.Count);
            Near(new GeoPoint3(40, 10, 0), trimmed[0].StartPoint);
            Near(new GeoPoint3(50, 10, 0), trimmed[0].EndPoint);
            Near(new GeoPoint3(70, 10, 0), trimmed[1].StartPoint);
            Near(new GeoPoint3(80, 10, 0), trimmed[1].EndPoint);

            // (b) Standard EXTEND with REGION as boundary edge.
            CadDocument extDoc = Blank();
            DxfUnknownEntity extReg = AddRectRegion(extDoc, 50, 0, 70, 20);
            var stub = new DxfLine(new GeoPoint3(40, 10, 0), new GeoPoint3(45, 10, 0));
            extDoc.Database.ModelSpace.AppendEntity(stub);

            Start(extDoc, "EXTEND", "O", "S", "B", new[] { extReg.Handle }, Enter, P(44, 10), Enter);
            DxfLine extended = Entity<DxfLine>(extDoc, stub.Handle);
            Near(new GeoPoint3(40, 10, 0), extended.StartPoint);
            Near(new GeoPoint3(50, 10, 0), extended.EndPoint);

            // (c) With EDGEMODE=1, REGION edges are NOT extended for TRIM or EXTEND (AutoCAD probe1 REGION_EDGEMODE1).
            CadDocument emDoc = Blank();
            DxfUnknownEntity emReg = AddRectRegion(emDoc, 50, 0, 70, 20);
            var above = new DxfLine(new GeoPoint3(40, 30, 0), new GeoPoint3(80, 30, 0));
            var aboveStub = new DxfLine(new GeoPoint3(40, 35, 0), new GeoPoint3(45, 35, 0));
            emDoc.Database.ModelSpace.AppendEntity(above);
            emDoc.Database.ModelSpace.AppendEntity(aboveStub);

            CadCommandSession emSession = Start(
                emDoc,
                "SETVAR",
                "EDGEMODE",
                "1",
                "TRIM",
                "O",
                "S",
                "T",
                new[] { emReg.Handle },
                Enter,
                P(60, 30),
                Enter
            );
            Assert.Contains("Does not intersect with the cutting edge.", emSession.History);
            Near(new GeoPoint3(80, 30, 0), Entity<DxfLine>(emDoc, above.Handle).EndPoint);

            int extMark = emSession.History.Count;
            // The mode is Standard already, where B would be BOX (AutoCAD 2021, ss3 extend_B).
            Run(emSession, "EXTEND", "O", "S", new[] { emReg.Handle }, Enter, P(44, 35), Enter);
            Assert.Contains("Path does not intersect with the bounding edge.", emSession.History.Skip(extMark));
            Near(new GeoPoint3(45, 35, 0), Entity<DxfLine>(emDoc, aboveStub.Handle).EndPoint);
        }

        // Row 7 subset: EDGEMODE and PROJMODE registered/validated/honoured, and EXPLMODE=0 allows equal-magnitude positive-product (-2,-2,2) (AutoCAD probe1/4).
        [Fact]
        public void Row7_EdgeModeProjMode_AndExplModePositiveDetScale_MatchAutoCad2021()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc);

            // Defaults via AutoLISP getvar.
            Run(session, "(getvar \"EDGEMODE\")");
            Assert.Equal("0", session.History.Last());
            Run(session, "(getvar \"PROJMODE\")");
            Assert.Equal("1", session.History.Last());

            // Range refusals match AutoCAD 2021 (probe1).
            Run(session, "SETVAR", "EDGEMODE", "-1");
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Run(session, "2");
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Run(session, "1");
            Run(session, "(getvar \"EDGEMODE\")");
            Assert.Equal("1", session.History.Last());

            Run(session, "SETVAR", "PROJMODE", "-1");
            Assert.Contains("Requires an integer between 0 and 2.", session.History);
            Run(session, "3");
            Assert.Contains("Requires an integer between 0 and 2.", session.History);
            Run(session, "0");
            Run(session, "(getvar \"PROJMODE\")");
            Assert.Equal("0", session.History.Last());

            // EDGEMODE=1 honoured in TRIM Standard (cuts at implied edge), and TRIM Edge updates EDGEMODE.
            DxfLine h = Line3(0, 0, 0, 20, 0, 0);
            DxfLine shortEdge = Line3(10, 5, 0, 10, 15, 0);
            CadDocument edgeDoc = Drawing(h, shortEdge);
            CadCommandSession edgeSession = Start(
                edgeDoc,
                "SETVAR",
                "TRIMEXTENDMODE",
                "0",
                "SETVAR",
                "EDGEMODE",
                "1",
                "TRIM",
                new[] { shortEdge.Handle },
                Enter,
                P(15, 0),
                "E",
                "N",
                Enter
            );
            Near(new GeoPoint3(10, 0, 0), Entity<DxfLine>(edgeDoc, h.Handle).EndPoint);
            Run(edgeSession, "(getvar \"EDGEMODE\")");
            Assert.Equal("0", edgeSession.History.Last());

            // PROJMODE=0 vs PROJMODE=1 on lines at Z=0 and Z=10 (AutoCAD probe1 TRIM_PM0_Z10 / TRIM_PM1_Z10).
            DxfLine baseLine = Line3(0, 0, 0, 20, 0, 0);
            DxfLine highEdge = Line3(10, -5, 10, 10, 5, 10);
            CadDocument projDoc = Drawing(baseLine, highEdge);
            CadCommandSession projSession = Start(
                projDoc,
                "SETVAR",
                "TRIMEXTENDMODE",
                "0",
                "SETVAR",
                "PROJMODE",
                "0",
                "TRIM",
                new[] { highEdge.Handle },
                Enter,
                P(15, 0),
                Enter
            );
            Assert.Contains("Does not intersect with the cutting edge.", projSession.History);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfLine>(projDoc, baseLine.Handle).EndPoint);

            Run(projSession, "SETVAR", "PROJMODE", "1", "TRIM", new[] { highEdge.Handle }, Enter, P(15, 0), Enter);
            Near(new GeoPoint3(10, 0, 0), Entity<DxfLine>(projDoc, baseLine.Handle).EndPoint);

            // EXPLMODE=0 rejects reflections (-2,-2,-2), but explodes equal-magnitude positive-product (-2,-2,2) (AutoCAD probe4 case B & C).
            CadDocument expDoc = Blank();
            DxfBlockTableRecord blk = DefineLineBlock(expDoc, "B_XM");
            var negCube = new DxfBlockReference(new GeoPoint3(0, 0, 0), blk)
            {
                ScaleFactors = new GeoVector3(-2, -2, -2),
            };
            var rot180 = new DxfBlockReference(new GeoPoint3(40, 0, 0), blk)
            {
                ScaleFactors = new GeoVector3(-2, -2, 2),
            };
            expDoc.Database.ModelSpace.AppendEntity(negCube);
            expDoc.Database.ModelSpace.AppendEntity(rot180);

            CadCommandSession expSession = Start(expDoc, "SETVAR", "EXPLMODE", "0");
            int mark = expSession.History.Count;
            Run(expSession, "EXPLODE", new[] { negCube.Handle }, Enter);
            List<string> refusedOut = expSession.History.Skip(mark).ToList();
            Assert.Contains("1 was not uniformly and positively scaled.", refusedOut);
            Assert.Equal("None found.", refusedOut.Last());
            Assert.NotNull(expDoc.FindEntity(negCube.Handle));

            Run(expSession, "EXPLODE", new[] { rot180.Handle }, Enter);
            Assert.Null(expDoc.FindEntity(rot180.Handle));
            Assert.Single(All<DxfLine>(expDoc.ModelSpace));
        }

        // Row 9 (what int32 lacked): EXPLODE wide polyline warnings and ELLIPSE/SPLINE/RAY/XLINE kept until Enter.
        [Fact]
        public void Row9_Explode_WidePolylineWarnings_AndEllipseSplineRayXline_MatchAutoCad2021()
        {
            // (a) Wide LWPOLYLINE prints both width-lost warning lines once per wide polyline; zero-width prints neither.
            var wide1 = new DxfPolyline();
            wide1.AddVertexAt(0, new GeoPoint2(0, 0), 0, 1, 2);
            wide1.AddVertexAt(1, new GeoPoint2(10, 0), 0, 2, 2);
            wide1.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            var wide2 = new DxfPolyline();
            wide2.AddVertexAt(0, new GeoPoint2(20, 0), 0, 0, 0);
            wide2.AddVertexAt(1, new GeoPoint2(30, 0), 0, 0, 0);
            wide2.ConstantWidth = 1.5;
            var thin = new DxfPolyline();
            thin.AddVertexAt(0, new GeoPoint2(40, 0), 0, 0, 0);
            thin.AddVertexAt(1, new GeoPoint2(50, 0), 0, 0, 0);

            CadDocument wideDoc = Drawing(wide1, wide2, thin);
            CadCommandSession wideSession = Start(wideDoc, "EXPLODE", new[] { wide1.Handle, wide2.Handle }, Enter);
            Assert.Equal(2, wideSession.History.Count(l => l == "Exploding this polyline has lost width information."));
            Assert.Equal(2, wideSession.History.Count(l => l == "The UNDO command will restore it."));

            int markThin = wideSession.History.Count;
            Run(wideSession, "EXPLODE", new[] { thin.Handle }, Enter);
            Assert.DoesNotContain(
                "Exploding this polyline has lost width information.",
                wideSession.History.Skip(markThin)
            );

            // Wide heavy 2D POLYLINE also prints the warning.
            var wideHeavy = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0) },
                0.0,
                false,
                1.0,
                2.0,
                new[] { 0.0, 0.0 }
            );
            CadDocument heavyDoc = Drawing(wideHeavy);
            CadCommandSession heavySession = Start(heavyDoc, "EXPLODE", new[] { wideHeavy.Handle }, Enter);
            Assert.Contains("Exploding this polyline has lost width information.", heavySession.History);
            Assert.Contains("The UNDO command will restore it.", heavySession.History);

            // (b) LINE + CIRCLE + ELLIPSE + SPLINE: 2 rejected at selection, ELLIPSE & SPLINE reported after Enter.
            var line = Line3(0, 0, 0, 10, 0, 0);
            var circle = new DxfCircle(new GeoPoint3(20, 0, 0), Up, 5);
            var ellipse = new DxfEllipse(new GeoPoint3(45, 0, 0), Up, new GeoVector3(5, 0, 0), 0.6, 0, 2.0 * Math.PI);
            CadDocument primDoc = Drawing(line, circle, ellipse);
            CadCommandSession primSession = Start(primDoc, "SPLINE", P(60, 0), P(65, 5), P(70, 0), Enter, Enter, Enter);
            DxfSpline spline = Assert.Single(All<DxfSpline>(primDoc.ModelSpace));
            Run(primSession, "EXPLODE", new[] { line.Handle, circle.Handle, ellipse.Handle, spline.Handle });
            Assert.Contains("2 were not able to be exploded.", primSession.History);
            Assert.DoesNotContain("Cannot explode ELLIPSE", primSession.History);
            Assert.DoesNotContain("Cannot explode SPLINE", primSession.History);
            Run(primSession, Enter);
            Assert.Contains("Cannot explode ELLIPSE", primSession.History);
            Assert.Contains("Cannot explode SPLINE", primSession.History);
            Assert.DoesNotContain("None found.", primSession.History);

            // RAY and XLINE also report "Cannot explode RAY" / "Cannot explode XLINE" after Enter (AutoCAD probe2).
            var ray = new DxfRay { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) };
            var xline = new DxfXline { BasePoint = new GeoPoint3(0, 10, 0), UnitDir = new GeoVector3(1, 0, 0) };
            CadDocument infDoc = Drawing(ray, xline);
            CadCommandSession infSession = Start(infDoc, "EXPLODE", new[] { ray.Handle, xline.Handle }, Enter);
            Assert.Contains("Cannot explode RAY", infSession.History);
            Assert.Contains("Cannot explode XLINE", infSession.History);
            Assert.DoesNotContain("were not able to be exploded.", infSession.History);

            // (c) Associative patterned HATCH exploded prints "Hatch boundary associativity removed." (Row 9b verified).
            CadDocument hatchDoc = Drawing(ClosedRect(0, 0, 10, 10));
            CadCommandSession hatchSession = Start(hatchDoc, "-HATCH", "P", "ANSI31", "1", "0", P(5, 5), Enter);
            DxfHatch assocHatch = Assert.Single(All<DxfHatch>(hatchDoc.ModelSpace));
            Assert.True(assocHatch.Associative);
            int hatchMark = hatchSession.History.Count;
            Run(hatchSession, "EXPLODE", new[] { assocHatch.Handle }, Enter);
            Assert.Contains("Hatch boundary associativity removed.", hatchSession.History.Skip(hatchMark));
        }

        // Row 12: TRIM messages for non-trimmable objects and no intersection with cutting edge (including MLINE).
        [Fact]
        public void Row12_TrimMessages_CannotTrimObject_AndDoesNotIntersectWithCuttingEdge()
        {
            CadDocument doc = Blank();
            DxfBlockTableRecord blk = DefineLineBlock(doc, "BLK_T");
            var edge = Line3(10, 5, 0, 10, 15, 0);
            var line = Line3(0, 0, 0, 20, 0, 0);
            var ins = new DxfBlockReference(new GeoPoint3(25, 5, 0), blk);
            var text = new DxfDBText
            {
                Position = new GeoPoint3(35, 5, 0),
                Height = 2.5,
                TextString = "HI",
            };
            doc.Database.ModelSpace.AppendEntity(edge);
            doc.Database.ModelSpace.AppendEntity(line);
            doc.Database.ModelSpace.AppendEntity(ins);
            doc.Database.ModelSpace.AppendEntity(text);
            DxfUnknownEntity region = AddRectRegion(doc, 50, 0, 70, 20);

            CadCommandSession session = Start(
                doc,
                "TRIM",
                "O",
                "S",
                "T",
                new[] { edge.Handle },
                Enter,
                P(15, 0),
                new[] { ins.Handle },
                new[] { region.Handle },
                new[] { text.Handle },
                Enter
            );

            Assert.Contains("Does not intersect with the cutting edge.", session.History);
            Assert.DoesNotContain("Object does not intersect an edge.", session.History);
            Assert.Equal(3, session.History.Count(l => l == "Cannot TRIM this object."));
            Assert.DoesNotContain("This block reference cannot be trimmed.", session.History);
            Assert.DoesNotContain("This region cannot be trimmed.", session.History);
            Assert.DoesNotContain("This text cannot be trimmed.", session.History);

            // TRIM of an MLINE that misses the cutting edge uses the same AutoCAD wording (MlineTrim.cs).
            CadDocument mlineDoc = Blank();
            CadCommandSession mlineSession = Start(mlineDoc, "MLINE", P(0, 0), P(20, 0), Enter);
            DxfUnknownEntity mline = Assert.Single(All<DxfUnknownEntity>(mlineDoc.ModelSpace));
            var farEdge = Line3(10, 20, 0, 10, 30, 0);
            mlineDoc.Database.ModelSpace.AppendEntity(farEdge);
            int mlMark = mlineSession.History.Count;
            Run(mlineSession, "TRIM", "O", "S", "T", new[] { farEdge.Handle }, Enter, new[] { mline.Handle }, Enter);
            List<string> mlOut = mlineSession.History.Skip(mlMark).ToList();
            Assert.Contains("Does not intersect with the cutting edge.", mlOut);
            Assert.DoesNotContain("Object does not intersect an edge.", mlOut);
        }

        // Row 13: JOIN "0 objects joined, N objects discarded...", quiet source-alone Enter, and "2 elliptical arcs joined into 1 arc".
        [Fact]
        public void Row13_JoinWording_ZeroObjectsJoined_QuietSourceAlone_AndEllipticalArcsInto1Arc()
        {
            // (a) Disjoint lines -> "0 objects joined, 2 objects discarded from the operation".
            DxfLine l1 = Line3(0, 0, 0, 10, 0, 0);
            DxfLine l2 = Line3(0, 20, 0, 10, 20, 0);
            CadDocument disjointDoc = Drawing(l1, l2);
            CadCommandSession disjointSession = Start(disjointDoc, "JOIN", new[] { l1.Handle, l2.Handle }, Enter);
            Assert.Contains("0 objects joined, 2 objects discarded from the operation", disjointSession.History);

            // (b) 1 line + 1 unjoinable circle -> "0 objects joined, 2 objects discarded from the operation".
            DxfLine ln = Line3(0, 0, 0, 10, 0, 0);
            var cir = new DxfCircle(new GeoPoint3(20, 0, 0), Up, 5);
            CadDocument mixedDoc = Drawing(ln, cir);
            CadCommandSession mixedSession = Start(mixedDoc, "JOIN", new[] { ln.Handle, cir.Handle }, Enter);
            Assert.Contains("0 objects joined, 2 objects discarded from the operation", mixedSession.History);

            // (c) Source picked alone, then Enter at "Select objects to join:" -> AutoCAD 2021 writes nothing (rv-md48c-probe/p2.out).
            DxfLine alone = Line3(0, 0, 0, 10, 0, 0);
            CadDocument aloneDoc = Drawing(alone);
            CadCommandSession aloneSession = Start(aloneDoc, "JOIN", new[] { alone.Handle }, Enter, Enter);
            Assert.DoesNotContain(aloneSession.History, l => l.Contains("discarded"));
            Assert.DoesNotContain(aloneSession.History, l => l.Contains("0 objects joined"));

            // (d) Two elliptical arcs -> "2 elliptical arcs joined into 1 arc" (not "into 1 elliptical arc").
            var e1 = new DxfEllipse(new GeoPoint3(5, 0, 0), Up, new GeoVector3(5, 0, 0), 0.6, 0, Math.PI / 2.0);
            var e2 = new DxfEllipse(new GeoPoint3(5, 0, 0), Up, new GeoVector3(5, 0, 0), 0.6, Math.PI, 1.5 * Math.PI);
            CadDocument ellDoc = Drawing(e1, e2);
            CadCommandSession ellSession = Start(ellDoc, "JOIN", new[] { e1.Handle, e2.Handle }, Enter);
            Assert.Contains("2 elliptical arcs joined into 1 arc", ellSession.History);
            Assert.DoesNotContain("2 elliptical arcs joined into 1 elliptical arc", ellSession.History);
        }

        // Mirrored LWPOLYLINE and 2D POLYLINE with Normal = (0, 0, -1) and Elevation = 5 lie at world Z = -5.
        // Verified in AutoCAD 2021 (nit33-acad/p1.out: trans (-10,-5,5) -> (10,-5,-5), PROJMODE 0 keeps (20,0,0),
        // PROJMODE 1 trims to (10,0,0)).
        [Fact]
        public void Row7_TrimWithProjMode1_MirroredPolylineWithNegativeZNormal_UsesNegativeElevationWorldZ()
        {
            GeoVector3 down = new GeoVector3(0.0, 0.0, -1.0);

            // (a) Mirrored LWPOLYLINE edge (OCS (-10,-5)..(-10,5), Normal (0,0,-1), Elevation 5 -> world (10,-5,-5)..(10,5,-5)).
            DxfLine lineLw = Line3(0, 0, 0, 20, 0, 0);
            var mirroredLw = new DxfPolyline { Normal = down, Elevation = 5.0 };
            mirroredLw.AddVertexAt(0, new GeoPoint2(-10.0, -5.0), 0.0, 0.0, 0.0);
            mirroredLw.AddVertexAt(1, new GeoPoint2(-10.0, 5.0), 0.0, 0.0, 0.0);
            CadDocument docLw = Drawing(lineLw, mirroredLw);

            CadCommandSession sLw = Start(
                docLw,
                "SETVAR",
                "TRIMEXTENDMODE",
                "0",
                "SETVAR",
                "PROJMODE",
                "0",
                "TRIM",
                new[] { mirroredLw.Handle },
                Enter,
                P(15, 0),
                Enter
            );
            Assert.Contains("Does not intersect with the cutting edge.", sLw.History);
            Near(new GeoPoint3(20, 0, 0), Entity<DxfLine>(docLw, lineLw.Handle).EndPoint);

            int markLw = sLw.History.Count;
            Run(sLw, "SETVAR", "PROJMODE", "1", "TRIM", new[] { mirroredLw.Handle }, Enter, P(15, 0), Enter);
            Assert.DoesNotContain("Does not intersect with the cutting edge.", sLw.History.Skip(markLw));
            Near(new GeoPoint3(10, 0, 0), Entity<DxfLine>(docLw, lineLw.Handle).EndPoint);

            // (b) Mirrored 2D heavy POLYLINE edge with Normal (0,0,-1) and Elevation 5 -> world Z = -5.
            DxfLine lineHeavy = Line3(0, 0, 0, 20, 0, 0);
            var mirroredHeavy = new DxfPolyline2d { Normal = down, Elevation = 5.0 };
            CadDocument docHeavy = Drawing(lineHeavy, mirroredHeavy);
            mirroredHeavy.AppendVertex(new DxfVertex2d { Position = new GeoPoint3(-10.0, -5.0, 5.0) });
            mirroredHeavy.AppendVertex(new DxfVertex2d { Position = new GeoPoint3(-10.0, 5.0, 5.0) });

            CadCommandSession sHeavy = Start(
                docHeavy,
                "SETVAR",
                "TRIMEXTENDMODE",
                "0",
                "SETVAR",
                "PROJMODE",
                "1",
                "TRIM",
                new[] { mirroredHeavy.Handle },
                Enter,
                P(15, 0),
                Enter
            );
            Assert.DoesNotContain("Does not intersect with the cutting edge.", sHeavy.History);
            Near(new GeoPoint3(10, 0, 0), Entity<DxfLine>(docHeavy, lineHeavy.Handle).EndPoint);
        }
    }
}
