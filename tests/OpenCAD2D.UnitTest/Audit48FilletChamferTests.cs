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
    /// Regression tests for audit48 md48a (Rows 2, 7 and 11): FILLET and CHAMFER geometry parity, error wording, and the
    /// TRIMMODE, CHAMFERC, CHAMFERD and CHAMMODE system variables measured against AutoCAD 2021 accoreconsole.
    /// </summary>
    public sealed class Audit48FilletChamferTests
    {
        private static readonly Tolerance Tol = Tolerance.Default;

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tol;
            return Run(session, inputs);
        }

        private static void AssertPoint(GeoPoint2 expected, GeoPoint2 actual, double tol = 1E-3)
        {
            Assert.True(
                Math.Abs(expected.X - actual.X) <= tol && Math.Abs(expected.Y - actual.Y) <= tol,
                $"Expected ({expected.X:0.####}, {expected.Y:0.####}), got ({actual.X:0.####}, {actual.Y:0.####})."
            );
        }

        private static DxfPolyline AddLwPolyline(
            CadDocument doc,
            string layer,
            bool closed,
            params (double x, double y, double bulge)[] vertices
        )
        {
            var poly = new DxfPolyline(vertices.Length) { Layer = layer, Closed = closed };

            for (int i = 0; i < vertices.Length; i++)
            {
                poly.AddVertexAt(i, new GeoPoint2(vertices[i].x, vertices[i].y), vertices[i].bulge, 0.0, 0.0);
            }

            doc.Database.ModelSpace.AppendEntity(poly);
            return poly;
        }

        private static DxfPolyline2d AddHeavyPolyline(
            CadDocument doc,
            string layer,
            bool closed,
            params (double x, double y, double bulge)[] vertices
        )
        {
            var poly = new DxfPolyline2d { Layer = layer, Closed = closed };

            foreach ((double x, double y, double bulge) in vertices)
            {
                poly.AppendVertex(new DxfVertex2d(new GeoPoint3(x, y, 0.0), bulge, 0.0, 0.0, 0.0));
            }

            doc.Database.ModelSpace.AppendEntity(poly);
            return poly;
        }

        private static DxfLine AddLine(CadDocument doc, string layer, double x1, double y1, double x2, double y2)
        {
            var line = new DxfLine(new GeoPoint3(x1, y1, 0.0), new GeoPoint3(x2, y2, 0.0)) { Layer = layer };
            doc.Database.ModelSpace.AppendEntity(line);
            return line;
        }

        private static void EnsureLayer(CadDocument doc, string name)
        {
            if (!doc.Database.LayerTable.Has(name))
            {
                doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = name });
            }
        }

        // Row 7: TRIMMODE, CHAMFERC, CHAMFERD, CHAMMODE registered in SETVAR and AutoLISP and honoured by FILLET/CHAMFER.
        [Fact]
        public void Row7_TrimmodeChamfercChamferdChammode_AreRegisteredInSetvarAndLispAndHonoured()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc);

            // Defaults match AutoCAD 2021: TRIMMODE=1, CHAMFERC=0.0, CHAMFERD=0.0, CHAMMODE=0.
            Assert.NotNull(session.Registry.FindVariable("TRIMMODE"));
            Assert.NotNull(session.Registry.FindVariable("CHAMFERC"));
            Assert.NotNull(session.Registry.FindVariable("CHAMFERD"));
            Assert.NotNull(session.Registry.FindVariable("CHAMMODE"));

            Assert.Equal("1", session.Registry.FindVariable("TRIMMODE").GetValue(session));
            Assert.Equal("0.0000", session.Registry.FindVariable("CHAMFERC").GetValue(session));
            Assert.Equal("0", session.Registry.FindVariable("CHAMFERD").GetValue(session));
            Assert.Equal("0", session.Registry.FindVariable("CHAMMODE").GetValue(session));

            // SETVAR validation & undo: TRIMMODE and CHAMMODE require 0 or 1 and do not mark drawing modified.
            Run(session, "SETVAR", "TRIMMODE", "2", "0");
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Assert.Equal("0", session.Registry.FindVariable("TRIMMODE").GetValue(session));
            Assert.False(doc.IsModified);
            Run(session, "U");
            Assert.Equal("1", session.Registry.FindVariable("TRIMMODE").GetValue(session));

            Run(session, "SETVAR", "CHAMMODE", "-1", "1");
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Assert.Equal("1", session.Registry.FindVariable("CHAMMODE").GetValue(session));
            Assert.False(doc.IsModified);
            Run(session, "U");
            Assert.Equal("0", session.Registry.FindVariable("CHAMMODE").GetValue(session));

            // CHAMFERC refuses negative with AutoCAD's "Cannot set CHAMFERC to that value." and stores in drawing header.
            Run(session, "SETVAR", "CHAMFERC", "-1");
            Assert.Contains("Cannot set CHAMFERC to that value.", session.History);
            Run(session, "SETVAR", "CHAMFERC", "4");
            Assert.Equal(4.0, doc.Database.Chamferc, 6);
            Assert.True(doc.IsModified);

            // CHAMFERD accepts degrees on SETVAR (wraps -10 -> 350, 30 -> pi/6) and radians in LISP.
            Run(session, "SETVAR", "CHAMFERD", "-10");
            Assert.Equal("350", session.Registry.FindVariable("CHAMFERD").GetValue(session));
            Run(session, "SETVAR", "CHAMFERD", "30");
            Assert.Equal(30.0 * Math.PI / 180.0, doc.Database.Chamferd, 6);

            // AutoLISP (setvar)/(getvar) honoured directly by CHAMFER (Length=4, Angle=30, TRIMMODE=0 -> NOTRIM).
            Run(session, "(setvar \"CHAMMODE\" 1)");
            Run(session, "(setvar \"TRIMMODE\" 0)");
            AddLine(doc, "0", 0.0, 0.0, 20.0, 0.0);
            AddLine(doc, "0", 20.0, 0.0, 20.0, 20.0);
            Run(session, "CHAMFER", P(10.0, 0.0), P(20.0, 10.0));

            Assert.Contains("(NOTRIM mode) Current chamfer Length = 4.0000, Angle = 30", session.History);
            List<DxfLine> lines = All<DxfLine>(doc.ModelSpace).ToList();
            Assert.Equal(3, lines.Count);
            // NOTRIM leaves original two lines intact and adds chamfer line (16,0)-(20,2.3094).
            DxfLine cut = lines[2];
            AssertPoint(new GeoPoint2(16.0, 0.0), new GeoPoint2(cut.StartPoint.X, cut.StartPoint.Y));
            AssertPoint(
                new GeoPoint2(20.0, 4.0 * Math.Tan(Math.PI / 6.0)),
                new GeoPoint2(cut.EndPoint.X, cut.EndPoint.Y)
            );
        }

        // Row 11: Collinear wording (FILLET/CHAMFER), ARC/CIRCLE in CHAMFER, parallel lines in CHAMFER.
        [Fact]
        public void Row11_FilletAndChamfer_ErrorMessagesMatchAutoCad2021()
        {
            // (a) Collinear lines in FILLET and CHAMFER.
            CadDocument colDoc = Blank();
            AddLine(colDoc, "0", 0.0, 0.0, 10.0, 0.0);
            AddLine(colDoc, "0", 15.0, 0.0, 25.0, 0.0);
            CadCommandSession colFillet = Start(colDoc, "FILLET", "R", "2", P(5.0, 0.0), P(20.0, 0.0));
            Assert.Contains("Collinear lines connot be filleted.", colFillet.History);

            CadCommandSession colChamfer = Start(colDoc, "CHAMFER", "D", "2", "2", P(5.0, 0.0), P(20.0, 0.0));
            Assert.Contains("Collinear lines connot be chamfered.", colChamfer.History);

            // (b) ARC picked in CHAMFER (1st and 2nd pick) writes AutoCAD's wording and re-prompts.
            CadDocument arcDoc = Blank();
            AddLine(arcDoc, "0", 0.0, 0.0, 10.0, 0.0);
            arcDoc.Database.ModelSpace.AppendEntity(new DxfArc(new GeoPoint3(5.0, 10.0, 0.0), 5.0, 0.0, Math.PI));
            CadCommandSession arcFirst = Start(arcDoc, "CHAMFER", P(5.0, 15.0));
            Assert.Contains("Chamfer requires 2 lines (not arc segments).", arcFirst.History);
            Assert.True(arcFirst.IsRunning);
            Assert.StartsWith("Select first line", arcFirst.PromptText);

            CadCommandSession arcSecond = Start(arcDoc, "CHAMFER", P(5.0, 0.0), P(5.0, 15.0));
            Assert.Contains("Chamfer requires 2 lines (not arc segments).", arcSecond.History);
            Assert.True(arcSecond.IsRunning);
            Assert.StartsWith("Select second line", arcSecond.PromptText);

            // (c) Parallel non-collinear lines in CHAMFER write "Lines are parallel" + "*Invalid*".
            CadDocument parDoc = Blank();
            AddLine(parDoc, "0", 0.0, 0.0, 10.0, 0.0);
            AddLine(parDoc, "0", 0.0, 5.0, 10.0, 5.0);
            CadCommandSession parChamfer = Start(parDoc, "CHAMFER", "D", "2", "2", P(5.0, 0.0), P(5.0, 5.0));
            Assert.Contains("Lines are parallel", parChamfer.History);
            Assert.Contains("*Invalid*", parChamfer.History);
            Assert.DoesNotContain("Lines are parallel.", parChamfer.History);
        }

        // Row 2(1a): FILLET and CHAMFER on LWPOLYLINE + LINE (both orders, TRIM and NOTRIM, R=0).
        [Fact]
        public void Row2_FilletAndChamfer_LwPolylineWithLine_JoinsIntoSinglePolylineOnTrim()
        {
            // FILLET LWPOLYLINE (LA) + LINE (LB), R=2, TRIM -> 1 LWPOLYLINE on LA, 5 vertices.
            CadDocument doc1 = Blank();
            EnsureLayer(doc1, "LA");
            EnsureLayer(doc1, "LB");
            AddLwPolyline(doc1, "LA", false, (0.0, 0.0, 0.0), (10.0, 0.0, 0.0), (10.0, 10.0, 0.0));
            AddLine(doc1, "LB", 10.0, 10.0, 0.0, 10.0);
            Start(doc1, "FILLET", "R", "2", P(10.0, 5.0), P(5.0, 10.0));

            Assert.Empty(All<DxfLine>(doc1.ModelSpace));
            DxfPolyline p1 = Assert.Single(All<DxfPolyline>(doc1.ModelSpace));
            Assert.Equal("LA", p1.Layer);
            Assert.False(p1.Closed);
            Assert.Equal(5, p1.NumberOfVertices);
            AssertPoint(new GeoPoint2(0.0, 0.0), p1.GetPoint2dAt(0));
            AssertPoint(new GeoPoint2(10.0, 0.0), p1.GetPoint2dAt(1));
            AssertPoint(new GeoPoint2(10.0, 8.0), p1.GetPoint2dAt(2));
            Assert.True(Math.Abs(p1.GetBulgeAt(2) - (Math.Sqrt(2.0) - 1.0)) <= 1E-3);
            AssertPoint(new GeoPoint2(8.0, 10.0), p1.GetPoint2dAt(3));
            AssertPoint(new GeoPoint2(0.0, 10.0), p1.GetPoint2dAt(4));

            // CHAMFER LINE (LB, 1st -> Dist1=3) + LWPOLYLINE (LA, 2nd -> Dist2=5), TRIM -> 1 LWPOLYLINE on LA.
            CadDocument doc2 = Blank();
            EnsureLayer(doc2, "LA");
            EnsureLayer(doc2, "LB");
            AddLwPolyline(doc2, "LA", false, (0.0, 0.0, 0.0), (20.0, 0.0, 0.0), (20.0, 20.0, 0.0));
            AddLine(doc2, "LB", 20.0, 20.0, 0.0, 20.0);
            Start(doc2, "CHAMFER", "D", "3", "5", P(10.0, 20.0), P(20.0, 10.0));

            Assert.Empty(All<DxfLine>(doc2.ModelSpace));
            DxfPolyline p2 = Assert.Single(All<DxfPolyline>(doc2.ModelSpace));
            Assert.Equal("LA", p2.Layer);
            Assert.Equal(5, p2.NumberOfVertices);
            AssertPoint(new GeoPoint2(20.0, 15.0), p2.GetPoint2dAt(2));
            AssertPoint(new GeoPoint2(17.0, 20.0), p2.GetPoint2dAt(3));

            // NOTRIM leaves both LWPOLYLINE and LINE untouched and adds standalone ARC on current layer "0".
            CadDocument doc3 = Blank();
            EnsureLayer(doc3, "LA");
            EnsureLayer(doc3, "LB");
            AddLwPolyline(doc3, "LA", false, (0.0, 0.0, 0.0), (10.0, 0.0, 0.0), (10.0, 10.0, 0.0));
            AddLine(doc3, "LB", 10.0, 10.0, 0.0, 10.0);
            Start(doc3, "FILLET", "T", "N", "R", "2", P(10.0, 5.0), P(5.0, 10.0));

            Assert.Single(All<DxfPolyline>(doc3.ModelSpace));
            Assert.Single(All<DxfLine>(doc3.ModelSpace));
            DxfArc arc3 = Assert.Single(All<DxfArc>(doc3.ModelSpace));
            Assert.Equal("0", arc3.Layer);
            AssertPoint(new GeoPoint2(8.0, 8.0), new GeoPoint2(arc3.Center.X, arc3.Center.Y));
            Assert.Equal(2.0, arc3.Radius, 3);
        }

        // Row 2(1b): FILLET and CHAMFER on two different LWPOLYLINEs.
        [Fact]
        public void Row2_FilletAndChamfer_TwoDifferentLwPolylines_JoinIntoFirstPolyline()
        {
            // FILLET two LWPOLYLINEs (LA + LB), R=5, TRIM -> 1 LWPOLYLINE on LA, 6 vertices.
            CadDocument doc1 = Blank();
            EnsureLayer(doc1, "LA");
            EnsureLayer(doc1, "LB");
            AddLwPolyline(doc1, "LA", false, (0.0, 0.0, 0.0), (50.0, 0.0, 0.0), (50.0, 50.0, 0.0));
            AddLwPolyline(doc1, "LB", false, (50.0, 50.0, 0.0), (0.0, 50.0, 0.0), (0.0, 100.0, 0.0));
            Start(doc1, "FILLET", "R", "5", P(50.0, 25.0), P(25.0, 50.0));

            DxfPolyline p1 = Assert.Single(All<DxfPolyline>(doc1.ModelSpace));
            Assert.Equal("LA", p1.Layer);
            Assert.Equal(6, p1.NumberOfVertices);
            AssertPoint(new GeoPoint2(50.0, 45.0), p1.GetPoint2dAt(2));
            Assert.True(Math.Abs(p1.GetBulgeAt(2) - (Math.Sqrt(2.0) - 1.0)) <= 1E-3);
            AssertPoint(new GeoPoint2(45.0, 50.0), p1.GetPoint2dAt(3));
            AssertPoint(new GeoPoint2(0.0, 100.0), p1.GetPoint2dAt(5));

            // CHAMFER two LWPOLYLINEs (LA + LB), D=3,5, TRIM -> 1 LWPOLYLINE on LA, 6 vertices.
            CadDocument doc2 = Blank();
            EnsureLayer(doc2, "LA");
            EnsureLayer(doc2, "LB");
            AddLwPolyline(doc2, "LA", false, (0.0, 0.0, 0.0), (20.0, 0.0, 0.0), (20.0, 20.0, 0.0));
            AddLwPolyline(doc2, "LB", false, (20.0, 20.0, 0.0), (0.0, 20.0, 0.0), (0.0, 30.0, 0.0));
            Start(doc2, "CHAMFER", "D", "3", "5", P(20.0, 10.0), P(10.0, 20.0));

            DxfPolyline p2 = Assert.Single(All<DxfPolyline>(doc2.ModelSpace));
            Assert.Equal("LA", p2.Layer);
            Assert.Equal(6, p2.NumberOfVertices);
            AssertPoint(new GeoPoint2(20.0, 17.0), p2.GetPoint2dAt(2));
            AssertPoint(new GeoPoint2(15.0, 20.0), p2.GetPoint2dAt(3));
            AssertPoint(new GeoPoint2(0.0, 30.0), p2.GetPoint2dAt(5));
        }

        // Row 2(2): 2D heavy POLYLINE (DxfPolyline2d) in FILLET _P, CHAMFER _P, pairwise, and + LINE.
        [Fact]
        public void Row2_FilletAndChamfer_Heavy2dPolyline_IsSupportedAndStaysHeavy()
        {
            // FILLET _P on open heavy POLYLINE (0,0)-(10,0)-(10,10), R=2 -> 1 line was filleted, stays DxfPolyline2d.
            CadDocument doc1 = Blank();
            AddHeavyPolyline(doc1, "0", false, (0.0, 0.0, 0.0), (10.0, 0.0, 0.0), (10.0, 10.0, 0.0));
            CadCommandSession s1 = Start(doc1, "FILLET", "R", "2", "P", P(5.0, 0.0));

            Assert.Contains("1 line was filleted", s1.History);
            DxfPolyline2d h1 = Assert.Single(All<DxfPolyline2d>(doc1.ModelSpace));
            List<DxfVertex2d> v1 = h1.OfType<DxfVertex2d>().ToList();
            Assert.Equal(4, v1.Count);
            AssertPoint(new GeoPoint2(8.0, 0.0), new GeoPoint2(v1[1].Position.X, v1[1].Position.Y));
            Assert.True(Math.Abs(v1[1].Bulge - (Math.Sqrt(2.0) - 1.0)) <= 1E-3);
            AssertPoint(new GeoPoint2(10.0, 2.0), new GeoPoint2(v1[2].Position.X, v1[2].Position.Y));

            // CHAMFER _P on closed heavy POLYLINE 10x10, D=2,2 -> 4 lines were chamfered, 8 vertices.
            CadDocument doc2 = Blank();
            AddHeavyPolyline(doc2, "0", true, (0.0, 0.0, 0.0), (10.0, 0.0, 0.0), (10.0, 10.0, 0.0), (0.0, 10.0, 0.0));
            CadCommandSession s2 = Start(doc2, "CHAMFER", "D", "2", "2", "P", P(5.0, 0.0));
            Assert.Contains("4 lines were chamfered", s2.History);
            DxfPolyline2d h2 = Assert.Single(All<DxfPolyline2d>(doc2.ModelSpace));
            Assert.Equal(8, h2.OfType<DxfVertex2d>().Count());

            // Pairwise FILLET on heavy POLYLINE + LINE -> joins into 1 DxfPolyline2d (5 vertices).
            CadDocument doc3 = Blank();
            AddHeavyPolyline(doc3, "0", false, (0.0, 0.0, 0.0), (50.0, 0.0, 0.0), (50.0, 50.0, 0.0));
            AddLine(doc3, "0", 50.0, 50.0, 0.0, 50.0);
            Start(doc3, "FILLET", "R", "5", P(50.0, 25.0), P(25.0, 50.0));

            Assert.Empty(All<DxfLine>(doc3.ModelSpace));
            DxfPolyline2d h3 = Assert.Single(All<DxfPolyline2d>(doc3.ModelSpace));
            Assert.Equal(5, h3.OfType<DxfVertex2d>().Count());
        }

        // Row 2(4): CHAMFER _P and FILLET _P on LWPOLYLINE containing arc (bulge != 0) segments.
        [Fact]
        public void Row2_ChamferAndFilletPolyline_WithBulgeSegment_CornersAtArcEndpointsWork()
        {
            // CHAMFER _P (2,2) on closed rect (0,0)-(20,0)-(20,15)[b=0.5]-(0,15) -> 4 lines chamfered, top arc b=0.3619.
            CadDocument doc1 = Blank();
            AddLwPolyline(doc1, "0", true, (0.0, 0.0, 0.0), (20.0, 0.0, 0.0), (20.0, 15.0, 0.5), (0.0, 15.0, 0.0));
            CadCommandSession s1 = Start(doc1, "CHAMFER", "D", "2", "2", "P", P(10.0, 0.0));

            Assert.Contains("4 lines were chamfered", s1.History);
            DxfPolyline p1 = Assert.Single(All<DxfPolyline>(doc1.ModelSpace));
            Assert.Equal(8, p1.NumberOfVertices);
            // AutoCAD 2021 starts the ring at the end of the first corner's cut, so each vertex is one earlier than in the order of the corners.
            AssertPoint(new GeoPoint2(20.0, 13.0), p1.GetPoint2dAt(3));
            AssertPoint(new GeoPoint2(18.0, 15.0), p1.GetPoint2dAt(4));
            Assert.True(
                Math.Abs(p1.GetBulgeAt(4) - 0.3619) <= 1E-3,
                $"Expected bulge ~0.3619, got {p1.GetBulgeAt(4):0.####}"
            );
            AssertPoint(new GeoPoint2(2.0, 15.0), p1.GetPoint2dAt(5));

            // FILLET _P (R=2) on the same closed bulge polyline -> 4 lines filleted, tangent points (20,14.3007)-(19.5238,15.5961).
            CadDocument doc2 = Blank();
            AddLwPolyline(doc2, "0", true, (0.0, 0.0, 0.0), (20.0, 0.0, 0.0), (20.0, 15.0, 0.5), (0.0, 15.0, 0.0));
            CadCommandSession s2 = Start(doc2, "FILLET", "R", "2", "P", P(10.0, 0.0));

            Assert.Contains("4 lines were filleted", s2.History);
            DxfPolyline p2 = Assert.Single(All<DxfPolyline>(doc2.ModelSpace));
            Assert.Equal(8, p2.NumberOfVertices);
            AssertPoint(new GeoPoint2(20.0, 14.3007), p2.GetPoint2dAt(3), 1E-2);
            AssertPoint(new GeoPoint2(19.5238, 15.5961), p2.GetPoint2dAt(4), 1E-2);
        }

        // Row 2(3): FILLET on SPLINE + LINE (R=0 extend, R=2 extend + arc, R=2 crossing trim + arc).
        [Fact]
        public void Row2_Fillet_SplineWithLine_ExtendsOrTrimsAndCreatesTangentArc()
        {
            // (a) R=0, SPLINE (0,10)-(5,12)-(10,10) + LINE (10,0)-(20,0) -> extended to (26.6667, 0).
            CadDocument doc1 = Blank();
            CadCommandSession s1 = Start(doc1, "SPLINE", P(0.0, 10.0), P(5.0, 12.0), P(10.0, 10.0), Enter);
            AddLine(doc1, "0", 10.0, 0.0, 20.0, 0.0);
            Run(s1, "FILLET", "R", "0", P(8.0, 11.0), P(15.0, 0.0));

            DxfSpline sp1 = Assert.Single(All<DxfSpline>(doc1.ModelSpace));
            DxfLine l1 = Assert.Single(All<DxfLine>(doc1.ModelSpace));
            AssertPoint(new GeoPoint2(26.6667, 0.0), new GeoPoint2(sp1.EndPoint.X, sp1.EndPoint.Y), 1E-2);
            AssertPoint(new GeoPoint2(26.6667, 0.0), new GeoPoint2(l1.EndPoint.X, l1.EndPoint.Y), 1E-2);

            // (b) R=2, SPLINE (0,10)-(5,12)-(10,10) + LINE (10,0)-(30,0) -> arc c=(19.4460, 2.0), r=2.0.
            CadDocument doc2 = Blank();
            CadCommandSession s2 = Start(doc2, "SPLINE", P(0.0, 10.0), P(5.0, 12.0), P(10.0, 10.0), Enter);
            AddLine(doc2, "0", 10.0, 0.0, 30.0, 0.0);
            Run(s2, "FILLET", "R", "2", P(8.0, 11.0), P(20.0, 0.0));

            DxfSpline sp2 = Assert.Single(All<DxfSpline>(doc2.ModelSpace));
            DxfLine l2 = Assert.Single(All<DxfLine>(doc2.ModelSpace));
            DxfArc arc2 = Assert.Single(All<DxfArc>(doc2.ModelSpace));
            AssertPoint(new GeoPoint2(19.4460, 2.0), new GeoPoint2(arc2.Center.X, arc2.Center.Y), 1E-2);
            Assert.Equal(2.0, arc2.Radius, 3);
            AssertPoint(new GeoPoint2(20.4750, 3.7150), new GeoPoint2(sp2.EndPoint.X, sp2.EndPoint.Y), 1E-2);
            AssertPoint(new GeoPoint2(19.4460, 0.0), new GeoPoint2(l2.EndPoint.X, l2.EndPoint.Y), 1E-2);

            // (c) R=2, crossing SPLINE (0,0)-(10,15)-(20,0) + LINE (0,10)-(30,10) -> trims spline & line, arc c=(5.9901, 8.0).
            CadDocument doc3 = Blank();
            CadCommandSession s3 = Start(doc3, "SPLINE", P(0.0, 0.0), P(10.0, 15.0), P(20.0, 0.0), Enter);
            AddLine(doc3, "0", 0.0, 10.0, 30.0, 10.0);
            Run(s3, "FILLET", "R", "2", P(3.0, 5.0), P(25.0, 10.0));

            DxfSpline sp3 = Assert.Single(All<DxfSpline>(doc3.ModelSpace));
            DxfLine l3 = Assert.Single(All<DxfLine>(doc3.ModelSpace));
            DxfArc arc3 = Assert.Single(All<DxfArc>(doc3.ModelSpace));
            AssertPoint(new GeoPoint2(5.9901, 8.0), new GeoPoint2(arc3.Center.X, arc3.Center.Y), 2E-2);
            Assert.Equal(2.0, arc3.Radius, 3);
            AssertPoint(new GeoPoint2(4.2313, 8.9522), new GeoPoint2(sp3.EndPoint.X, sp3.EndPoint.Y), 2E-2);
            AssertPoint(new GeoPoint2(5.9901, 10.0), new GeoPoint2(l3.StartPoint.X, l3.StartPoint.Y), 2E-2);

            // (d) NOTRIM leaves SPLINE and LINE untouched and adds only the tangent arc.
            CadDocument doc4 = Blank();
            CadCommandSession s4 = Start(doc4, "SPLINE", P(0.0, 10.0), P(5.0, 12.0), P(10.0, 10.0), Enter);
            AddLine(doc4, "0", 10.0, 0.0, 30.0, 0.0);
            Run(s4, "FILLET", "T", "N", "R", "2", P(8.0, 11.0), P(20.0, 0.0));

            DxfSpline sp4 = Assert.Single(All<DxfSpline>(doc4.ModelSpace));
            DxfLine l4 = Assert.Single(All<DxfLine>(doc4.ModelSpace));
            DxfArc arc4 = Assert.Single(All<DxfArc>(doc4.ModelSpace));
            AssertPoint(new GeoPoint2(10.0, 10.0), new GeoPoint2(sp4.EndPoint.X, sp4.EndPoint.Y), 1E-3);
            AssertPoint(new GeoPoint2(30.0, 0.0), new GeoPoint2(l4.EndPoint.X, l4.EndPoint.Y), 1E-3);
            AssertPoint(new GeoPoint2(19.4460, 2.0), new GeoPoint2(arc4.Center.X, arc4.Center.Y), 1E-2);
        }

        // Additional AutoCAD 2021 parity edge cases: R=0 poly+line, middle/closed poly+line, non-adjacent & bulge single
        // corner, LWPOLYLINE+ARC refusal, CIRCLE in CHAMFER, and Undo round-trip.
        [Fact]
        public void Row2_AdditionalEdgeCases_MatchAutoCad2021AndUndoCleanly()
        {
            // (a) FILLET R=0 LWPOLYLINE + LINE joins at corner (10,10) into 4-vertex polyline, and U restores both.
            CadDocument doc1 = Blank();
            AddLwPolyline(doc1, "0", false, (0.0, 0.0, 0.0), (10.0, 0.0, 0.0), (10.0, 8.0, 0.0));
            AddLine(doc1, "0", 8.0, 10.0, 0.0, 10.0);
            CadCommandSession s1 = Start(doc1, "FILLET", "R", "0", P(10.0, 5.0), P(4.0, 10.0));
            DxfPolyline p1 = Assert.Single(All<DxfPolyline>(doc1.ModelSpace));
            Assert.Empty(All<DxfLine>(doc1.ModelSpace));
            Assert.Equal(4, p1.NumberOfVertices);
            AssertPoint(new GeoPoint2(10.0, 10.0), p1.GetPoint2dAt(2));
            Run(s1, "U");
            Assert.Single(All<DxfPolyline>(doc1.ModelSpace));
            Assert.Single(All<DxfLine>(doc1.ModelSpace));

            // (b) FILLET same LWPOLYLINE non-adjacent segments drops intermediate segment.
            CadDocument doc2 = Blank();
            AddLwPolyline(doc2, "0", false, (0.0, 0.0, 0.0), (20.0, 0.0, 0.0), (20.0, 10.0, 0.0), (5.0, 20.0, 0.0));
            Start(doc2, "FILLET", "R", "2", P(5.0, 0.0), P(12.5, 15.0));
            DxfPolyline p2 = Assert.Single(All<DxfPolyline>(doc2.ModelSpace));
            Assert.Equal(4, p2.NumberOfVertices);
            AssertPoint(new GeoPoint2(28.3944, 0.0), p2.GetPoint2dAt(1), 1E-2);
            AssertPoint(new GeoPoint2(29.5038, 3.6641), p2.GetPoint2dAt(2), 1E-2);

            // (c) CHAMFER same LWPOLYLINE straight+arc corner preserves arc radius (b=0.4250).
            CadDocument doc3 = Blank();
            AddLwPolyline(doc3, "0", false, (0.0, 0.0, 0.0), (50.0, 0.0, 0.5), (50.0, 50.0, 0.0));
            Start(doc3, "CHAMFER", "D", "5", "5", P(25.0, 0.0), P(62.5, 25.0));
            DxfPolyline p3 = Assert.Single(All<DxfPolyline>(doc3.ModelSpace));
            Assert.Equal(4, p3.NumberOfVertices);
            AssertPoint(new GeoPoint2(45.0, 0.0), p3.GetPoint2dAt(1));
            AssertPoint(new GeoPoint2(50.0, 5.0), p3.GetPoint2dAt(2));
            Assert.True(Math.Abs(p3.GetBulgeAt(2) - 0.4250) <= 1E-3);

            // (d) FILLET LWPOLYLINE + ARC writes AutoCAD's "Cannot fillet between these two entities.".
            CadDocument doc4 = Blank();
            AddLwPolyline(doc4, "0", false, (0.0, 0.0, 0.0), (80.0, 0.0, 0.0));
            doc4.Database.ModelSpace.AppendEntity(new DxfArc(new GeoPoint3(40.0, 40.0, 0.0), 40.0, 0.0, Math.PI / 2.0));
            CadCommandSession s4 = Start(doc4, "FILLET", "R", "5", P(60.0, 0.0), P(80.0, 40.0));
            Assert.Contains("Cannot fillet between these two entities.", s4.History);

            // (e) CHAMFER picking CIRCLE writes "Chamfer requires 2 lines (not arc segments).".
            CadDocument doc5 = Blank();
            doc5.Database.ModelSpace.AppendEntity(
                new DxfCircle(new GeoPoint3(20.0, 20.0, 0.0), new GeoVector3(0.0, 0.0, 1.0), 3.0)
            );
            CadCommandSession s5 = Start(doc5, "CHAMFER", P(23.0, 20.0));
            Assert.Contains("Chamfer requires 2 lines (not arc segments).", s5.History);
        }

        // Round 2 (Decision 1): Spline-fit and curve-fit heavy 2D POLYLINEs paired with a LINE or another POLYLINE are
        // refused with AutoCAD 2021's exact messages and left untouched (no silent flattening or erasure).
        [Fact]
        public void Row2_FittedHeavy2dPolyline_PairedWithLineOrPolyline_IsRefusedWithoutFlattening()
        {
            // (a) FILLET spline-fit heavy POLYLINE + LINE -> refused, spline-fit & control frame intact, line alive.
            CadDocument doc1 = Blank();
            DxfPolyline2d sp1 = AddHeavyPolyline(
                doc1,
                "0",
                false,
                (0.0, 0.0, 0.0),
                (10.0, 0.0, 0.0),
                (10.0, 10.0, 0.0),
                (20.0, 10.0, 0.0)
            );
            sp1.SplineFit();
            int sp1VertCount = sp1.OfType<DxfVertex2d>().Count();
            AddLine(doc1, "0", 15.0, 0.0, 15.0, 20.0);
            CadCommandSession s1 = Start(doc1, "FILLET", "R", "1", P(5.9375, 1.5625), P(15.0, 5.0));

            Assert.Contains("Cannot fillet a line with a splined or curved polyline.", s1.History);
            DxfPolyline2d after1 = Assert.Single(All<DxfPolyline2d>(doc1.ModelSpace));
            Assert.Equal(DxfPoly2dType.CubicSplinePoly, after1.PolyType);
            Assert.Equal(sp1VertCount, after1.OfType<DxfVertex2d>().Count());
            Assert.Equal(
                4,
                after1.OfType<DxfVertex2d>().Count(v => v.VertexType == DxfVertex2dType.SplineControlVertex)
            );
            Assert.Single(All<DxfLine>(doc1.ModelSpace));

            // (b) FILLET curve-fit heavy POLYLINE + LINE -> refused with same exact message, curve-fit intact.
            CadDocument doc2 = Blank();
            DxfPolyline2d cf2 = AddHeavyPolyline(
                doc2,
                "0",
                false,
                (0.0, 0.0, 0.0),
                (10.0, 0.0, 0.0),
                (10.0, 10.0, 0.0),
                (20.0, 10.0, 0.0)
            );
            cf2.CurveFit();
            int cf2VertCount = cf2.OfType<DxfVertex2d>().Count();
            AddLine(doc2, "0", 15.0, 0.0, 15.0, 20.0);
            CadCommandSession s2 = Start(doc2, "FILLET", "R", "1", P(5.0, -2.0711), P(15.0, 5.0));

            Assert.Contains("Cannot fillet a line with a splined or curved polyline.", s2.History);
            DxfPolyline2d after2 = Assert.Single(All<DxfPolyline2d>(doc2.ModelSpace));
            Assert.Equal(DxfPoly2dType.FitCurvePoly, after2.PolyType);
            Assert.Equal(cf2VertCount, after2.OfType<DxfVertex2d>().Count());
            Assert.Single(All<DxfLine>(doc2.ModelSpace));

            // (c) CHAMFER spline-fit heavy POLYLINE + LINE -> refused with AutoCAD's chamfer message, untouched.
            CadDocument doc3 = Blank();
            DxfPolyline2d sp3 = AddHeavyPolyline(
                doc3,
                "0",
                false,
                (0.0, 0.0, 0.0),
                (10.0, 0.0, 0.0),
                (10.0, 10.0, 0.0),
                (20.0, 10.0, 0.0)
            );
            sp3.SplineFit();
            AddLine(doc3, "0", 15.0, 0.0, 15.0, 20.0);
            CadCommandSession s3 = Start(doc3, "CHAMFER", "D", "1", "1", P(5.9375, 1.5625), P(15.0, 5.0));

            Assert.Contains("Cannot chamfer a line with a splined or curved polyline.", s3.History);
            DxfPolyline2d after3 = Assert.Single(All<DxfPolyline2d>(doc3.ModelSpace));
            Assert.Equal(DxfPoly2dType.CubicSplinePoly, after3.PolyType);
            Assert.Single(All<DxfLine>(doc3.ModelSpace));

            // (d) CHAMFER curve-fit heavy POLYLINE + LINE -> refused with same chamfer message, untouched.
            CadDocument doc4 = Blank();
            DxfPolyline2d cf4 = AddHeavyPolyline(
                doc4,
                "0",
                false,
                (0.0, 0.0, 0.0),
                (10.0, 0.0, 0.0),
                (10.0, 10.0, 0.0),
                (20.0, 10.0, 0.0)
            );
            cf4.CurveFit();
            AddLine(doc4, "0", 15.0, 0.0, 15.0, 20.0);
            CadCommandSession s4 = Start(doc4, "CHAMFER", "D", "1", "1", P(5.0, -2.0711), P(15.0, 5.0));

            Assert.Contains("Cannot chamfer a line with a splined or curved polyline.", s4.History);
            DxfPolyline2d after4 = Assert.Single(All<DxfPolyline2d>(doc4.ModelSpace));
            Assert.Equal(DxfPoly2dType.FitCurvePoly, after4.PolyType);
            Assert.Single(All<DxfLine>(doc4.ModelSpace));

            // (e) FILLET & CHAMFER spline-fit heavy POLYLINE + another POLYLINE -> refused, both untouched.
            CadDocument doc5 = Blank();
            DxfPolyline2d sp5 = AddHeavyPolyline(
                doc5,
                "0",
                false,
                (0.0, 0.0, 0.0),
                (10.0, 0.0, 0.0),
                (10.0, 10.0, 0.0),
                (20.0, 10.0, 0.0)
            );
            sp5.SplineFit();
            AddHeavyPolyline(doc5, "0", false, (15.0, 0.0, 0.0), (15.0, 20.0, 0.0), (25.0, 20.0, 0.0));
            CadCommandSession s5 = Start(doc5, "FILLET", "R", "1", P(5.9375, 1.5625), P(15.0, 5.0));

            Assert.Contains("Cannot fillet between these two entities.", s5.History);
            Assert.Equal(2, All<DxfPolyline2d>(doc5.ModelSpace).Count);
            Assert.Equal(DxfPoly2dType.CubicSplinePoly, sp5.PolyType);

            Run(s5, "CHAMFER", "D", "1", "1", P(5.9375, 1.5625), P(15.0, 5.0));
            Assert.Contains("Cannot chamfer between these two entities.", s5.History);
            Assert.Equal(2, All<DxfPolyline2d>(doc5.ModelSpace).Count);
            Assert.Equal(DxfPoly2dType.CubicSplinePoly, sp5.PolyType);
        }

        // Round 2 (Decision 2): FILLET _P and CHAMFER _P on a spline-fit heavy 2D POLYLINE edit drawn vertices in place
        // keeping f70=4 (PolyType) and the f16 control frame intact, matching AutoCAD 2021; curve-fit stays untouched.
        [Fact]
        public void Row2_FittedHeavy2dPolyline_FilletAndChamferPolyline_PreservesSplineFitAndControlFrame()
        {
            // (a) FILLET R=1 _P on spline-fit (0,0)-(10,0)-(10,10)-(20,10): 6 filleted, 1 parallel, f70=4 + 4 f16 kept.
            CadDocument doc1 = Blank();
            DxfPolyline2d sp1 = AddHeavyPolyline(
                doc1,
                "0",
                false,
                (0.0, 0.0, 0.0),
                (10.0, 0.0, 0.0),
                (10.0, 10.0, 0.0),
                (20.0, 10.0, 0.0)
            );
            sp1.SplineFit();
            CadCommandSession s1 = Start(doc1, "FILLET", "R", "1", "P", P(5.9375, 1.5625));

            Assert.Contains("6 lines were filleted", s1.History);
            Assert.Contains("1 was parallel", s1.History);
            DxfPolyline2d after1 = Assert.Single(All<DxfPolyline2d>(doc1.ModelSpace));
            Assert.Equal(DxfPoly2dType.CubicSplinePoly, after1.PolyType);
            List<DxfVertex2d> verts1 = after1.OfType<DxfVertex2d>().ToList();
            Assert.Equal(19, verts1.Count);
            Assert.Equal(4, verts1.Count(v => v.VertexType == DxfVertex2dType.SplineControlVertex));
            Assert.Equal(6, verts1.Count(v => v.VertexType == DxfVertex2dType.SimpleVertex));
            Assert.Equal(9, verts1.Count(v => v.VertexType == DxfVertex2dType.SplineFitVertex));
            List<DxfVertex2d> drawn1 = verts1.Where(v => v.VertexType != DxfVertex2dType.SplineControlVertex).ToList();
            AssertPoint(new GeoPoint2(3.1807, 0.4116), new GeoPoint2(drawn1[1].Position.X, drawn1[1].Position.Y), 1E-2);
            Assert.NotEqual(0.0, drawn1[1].Bulge);
            AssertPoint(new GeoPoint2(3.4495, 0.4856), new GeoPoint2(drawn1[2].Position.X, drawn1[2].Position.Y), 1E-2);
            AssertPoint(new GeoPoint2(10.0, 5.0), new GeoPoint2(drawn1[7].Position.X, drawn1[7].Position.Y), 1E-2);

            // Undo restores original 13-vertex spline-fit polyline.
            Run(s1, "U");
            DxfPolyline2d undone1 = Assert.Single(All<DxfPolyline2d>(doc1.ModelSpace));
            Assert.Equal(DxfPoly2dType.CubicSplinePoly, undone1.PolyType);
            Assert.Equal(13, undone1.OfType<DxfVertex2d>().Count());

            // (b) CHAMFER D=1,1 _P on spline-fit (0,0)-(10,0)-(10,10)-(20,10): 6 chamfered, 1 parallel, f70=4 + 4 f16 kept.
            CadDocument doc2 = Blank();
            DxfPolyline2d sp2 = AddHeavyPolyline(
                doc2,
                "0",
                false,
                (0.0, 0.0, 0.0),
                (10.0, 0.0, 0.0),
                (10.0, 10.0, 0.0),
                (20.0, 10.0, 0.0)
            );
            sp2.SplineFit();
            CadCommandSession s2 = Start(doc2, "CHAMFER", "D", "1", "1", "P", P(5.9375, 1.5625));

            Assert.Contains("6 lines were chamfered", s2.History);
            Assert.Contains("1 was parallel", s2.History);
            DxfPolyline2d after2 = Assert.Single(All<DxfPolyline2d>(doc2.ModelSpace));
            Assert.Equal(DxfPoly2dType.CubicSplinePoly, after2.PolyType);
            List<DxfVertex2d> verts2 = after2.OfType<DxfVertex2d>().ToList();
            Assert.Equal(19, verts2.Count);
            Assert.Equal(4, verts2.Count(v => v.VertexType == DxfVertex2dType.SplineControlVertex));
            Assert.Equal(6, verts2.Count(v => v.VertexType == DxfVertex2dType.SimpleVertex));
            Assert.Equal(9, verts2.Count(v => v.VertexType == DxfVertex2dType.SplineFitVertex));
            List<DxfVertex2d> drawn2 = verts2.Where(v => v.VertexType != DxfVertex2dType.SplineControlVertex).ToList();
            AssertPoint(new GeoPoint2(2.33, 0.30), new GeoPoint2(drawn2[1].Position.X, drawn2[1].Position.Y), 2E-2);
            AssertPoint(new GeoPoint2(4.24, 0.83), new GeoPoint2(drawn2[2].Position.X, drawn2[2].Position.Y), 2E-2);
            AssertPoint(new GeoPoint2(10.0, 5.0), new GeoPoint2(drawn2[7].Position.X, drawn2[7].Position.Y), 1E-2);

            // (c) FILLET _P and CHAMFER _P on curve-fit heavy POLYLINE report 0 and leave f70=2 untouched.
            CadDocument doc3 = Blank();
            DxfPolyline2d cf3 = AddHeavyPolyline(
                doc3,
                "0",
                false,
                (0.0, 0.0, 0.0),
                (10.0, 0.0, 0.0),
                (10.0, 10.0, 0.0),
                (20.0, 10.0, 0.0)
            );
            cf3.CurveFit();
            int cf3Count = cf3.OfType<DxfVertex2d>().Count();
            CadCommandSession s3 = Start(doc3, "FILLET", "R", "1", "P", P(5.0, -2.0711));
            Assert.Contains("0 lines were filleted", s3.History);
            Assert.Equal(DxfPoly2dType.FitCurvePoly, cf3.PolyType);
            Assert.Equal(cf3Count, cf3.OfType<DxfVertex2d>().Count());

            Run(s3, "CHAMFER", "D", "1", "1", "P", P(5.0, -2.0711));
            Assert.Contains("0 lines were chamfered", s3.History);
            Assert.Equal(DxfPoly2dType.FitCurvePoly, cf3.PolyType);
            Assert.Equal(cf3Count, cf3.OfType<DxfVertex2d>().Count());
        }

        // Picking two segments of the same curve-fit heavy 2D POLYLINE writes AutoCAD 2021's arc-segments message
        // (rr2-md48/acad/p3.out case J: "Cannot chamfer polyline arc segments.").
        [Fact]
        public void Row2_ChamferAndFillet_SameCurveFitPolylineTwoSegments_WriteAutoCadArcSegmentMessage()
        {
            CadDocument doc = Blank();
            DxfPolyline2d cf = AddHeavyPolyline(
                doc,
                "0",
                false,
                (0.0, 0.0, 0.0),
                (10.0, 0.0, 0.0),
                (10.0, 10.0, 0.0),
                (20.0, 10.0, 0.0)
            );
            cf.CurveFit();
            int beforeCount = cf.OfType<DxfVertex2d>().Count();

            CadCommandSession session = Start(doc, "CHAMFER", "D", "1", "1", P(5.0, -2.0711), P(15.0, 12.0711));
            Assert.Contains("Cannot chamfer polyline arc segments.", session.History);
            Assert.DoesNotContain("Chamfer requires 2 lines (not arc segments).", session.History);
            Assert.Equal(DxfPoly2dType.FitCurvePoly, cf.PolyType);
            Assert.Equal(beforeCount, cf.OfType<DxfVertex2d>().Count());

            int mark = session.History.Count;
            Run(session, "FILLET", "R", "1", P(5.0, -2.0711), P(15.0, 12.0711));
            Assert.Contains("Cannot fillet polyline arc segments.", session.History.Skip(mark));
            Assert.Equal(DxfPoly2dType.FitCurvePoly, cf.PolyType);
            Assert.Equal(beforeCount, cf.OfType<DxfVertex2d>().Count());
        }

        [Fact]
        public void FilletPolylineOfAClosedSquare_StartsItsRingAtTheEndOfTheFirstCornersArc_AsAutoCadDoes()
        {
            // AutoCAD 2021 (accoreconsole): a closed 20 by 20 polyline from (0,0), FILLETRAD 3, FILLET Polyline picked at (10,0) writes
            // (3,0) (17,0) (20,3) (20,17) (17,20) (3,20) (0,17) (0,3), the bulge 0.4142 on every second vertex from the second, so the
            // ring starts where the arc of the first corner ends and finishes where it begins.
            CadDocument document = Blank();
            AddLwPolyline(document, "0", true, (0.0, 0.0, 0.0), (20.0, 0.0, 0.0), (20.0, 20.0, 0.0), (0.0, 20.0, 0.0));
            Start(document, "FILLET", "R", "3", "P", P(10.0, 0.0));

            DxfPolyline polyline = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.True(polyline.Closed);
            double[,] expected =
            {
                { 3, 0, 0.0 },
                { 17, 0, Math.Sqrt(2.0) - 1.0 },
                { 20, 3, 0.0 },
                { 20, 17, Math.Sqrt(2.0) - 1.0 },
                { 17, 20, 0.0 },
                { 3, 20, Math.Sqrt(2.0) - 1.0 },
                { 0, 17, 0.0 },
                { 0, 3, Math.Sqrt(2.0) - 1.0 },
            };
            Assert.Equal(expected.GetLength(0), polyline.NumberOfVertices);

            for (int i = 0; i < expected.GetLength(0); i++)
            {
                AssertPoint(new GeoPoint2(expected[i, 0], expected[i, 1]), polyline.GetPoint2dAt(i));
                Assert.True(Math.Abs(polyline.GetBulgeAt(i) - expected[i, 2]) <= 1E-3, "bulge of vertex " + i);
            }

            // Two segments picked at the first vertex read the same way: (3,0) (20,0) (20,20) (0,20) (0,3), the arc on the last vertex.
            CadDocument pair = Blank();
            AddLwPolyline(pair, "0", true, (0.0, 0.0, 0.0), (20.0, 0.0, 0.0), (20.0, 20.0, 0.0), (0.0, 20.0, 0.0));
            Start(pair, "FILLET", "R", "3", P(10.0, 0.0), P(0.0, 10.0));
            DxfPolyline corner = Assert.Single(All<DxfPolyline>(pair.ModelSpace));
            Assert.Equal(5, corner.NumberOfVertices);
            AssertPoint(new GeoPoint2(3.0, 0.0), corner.GetPoint2dAt(0));
            AssertPoint(new GeoPoint2(0.0, 3.0), corner.GetPoint2dAt(4));
            Assert.True(Math.Abs(corner.GetBulgeAt(4) - (Math.Sqrt(2.0) - 1.0)) <= 1E-3);

            // An old-style (heavy) 2D polyline reads the same way (AutoCAD 2021: POLYLINE and VERTEX made with entmake, FILLET Polyline).
            CadDocument heavy = Blank();
            AddHeavyPolyline(heavy, "0", true, (0.0, 0.0, 0.0), (20.0, 0.0, 0.0), (20.0, 20.0, 0.0), (0.0, 20.0, 0.0));
            Start(heavy, "FILLET", "R", "3", "P", P(10.0, 0.0));
            List<DxfVertex2d> vertices = Assert
                .Single(All<DxfPolyline2d>(heavy.ModelSpace))
                .OfType<DxfVertex2d>()
                .ToList();
            Assert.Equal(8, vertices.Count);
            AssertPoint(new GeoPoint2(3.0, 0.0), new GeoPoint2(vertices[0].Position.X, vertices[0].Position.Y));
            AssertPoint(new GeoPoint2(0.0, 3.0), new GeoPoint2(vertices[7].Position.X, vertices[7].Position.Y));
            Assert.True(Math.Abs(vertices[7].Bulge - (Math.Sqrt(2.0) - 1.0)) <= 1E-3);
        }

        [Fact]
        public void ChamferOfTwoSegmentsAtTheFirstVertexOfAClosedPolyline_StartsItsRingAtTheEndOfTheCut_AsAutoCadDoes()
        {
            // AutoCAD 2021 (accoreconsole, probe fp6): a closed 20 by 20 polyline from (0,0), CHAMFER Distance 3 4, the segments picked
            // (10,0) then (0,10) reads (3,0) (20,0) (20,20) (0,20) (0,4); picked (0,10) then (10,0), the distances the other way round,
            // it reads (4,0) (20,0) (20,20) (0,20) (0,3).
            foreach (
                (GeoPoint2 first, GeoPoint2 second, double along, double back) in new[]
                {
                    (P(10.0, 0.0), P(0.0, 10.0), 3.0, 4.0),
                    (P(0.0, 10.0), P(10.0, 0.0), 4.0, 3.0),
                }
            )
            {
                CadDocument document = Blank();
                AddLwPolyline(
                    document,
                    "0",
                    true,
                    (0.0, 0.0, 0.0),
                    (20.0, 0.0, 0.0),
                    (20.0, 20.0, 0.0),
                    (0.0, 20.0, 0.0)
                );
                Start(document, "CHAMFER", "D", "3", "4", first, second);

                DxfPolyline polyline = Assert.Single(All<DxfPolyline>(document.ModelSpace));
                Assert.Equal(5, polyline.NumberOfVertices);
                AssertPoint(new GeoPoint2(along, 0.0), polyline.GetPoint2dAt(0));
                AssertPoint(new GeoPoint2(0.0, back), polyline.GetPoint2dAt(4));
            }
        }
    }
}
