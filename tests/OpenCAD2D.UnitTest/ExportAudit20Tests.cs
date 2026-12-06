using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.ExportJsonTools;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit20 findings in Export: MInsert empty-block blowup (#12), Normal.Z &lt; 0 rotations in JSON
    /// (#40), TRACE vertices in JSON (#41), Polyline3d ControlVertex filtering (#42), IntersectWith tolerance check (#43),
    /// Hatch Annotates loop/hole check (#44), 3D tilted Circle/Arc in CadPrimitive (#45), 3D tilted Ellipse start/end
    /// parameters (#46), 360-degree angle wrap in CadDrawingDiff (#47), CadFlatten empty nested insert count and attribute
    /// cap (#60), closed Polyline3d OutlineOf (#61), CadDrawingGraph/CadPrimitive overflow/NaN guards (#62), leaf INSERT
    /// MTextAttribute text (#63), and missing-vs-null property diff (#64).
    /// </summary>
    public sealed class ExportAudit20Tests
    {
        // #12: Huge MInsert of a block containing only a variable ATTDEF produces 0 entities without being refused or blowing up.
        [Fact]
        public void Flatten_MInsertOfVariableAttdefOnlyBlock_DoesNotRefuseOrBlowUp()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;
            var block = new DxfBlockTableRecord { Name = "ATT_ONLY" };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "T1",
                    Prompt = "P1",
                    TextString = "Default",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 2.5,
                    Constant = false,
                }
            );
            db.ModelSpace.AppendEntity(new DxfMInsertBlock(new GeoPoint3(0, 0, 0), block, 32767, 32767, 10, 10));

            CadDocument doc = CadDocument.From(db, "minsert-att.dxf");
            CadFlatDrawing flat = CadFlatten.Walk(doc, null);

            Assert.Empty(flat.Entities);
            Assert.Empty(flat.Report.Refused);

            // Also verify the full 5-level 10x10 MInsert DAG (100^5 = 10^10 nodes if uncached) and 100x (1000x1000) MInserts.
            var dagDb = new DxfDatabase("AC1032");
            dagDb.Insunits = DxfUnits.Millimeters;
            var emptyLeaf = new DxfBlockTableRecord { Name = "Z_EMPTY" };
            dagDb.BlockTable.Add(emptyLeaf);
            var levels = new DxfBlockTableRecord[5];
            for (int lv = 0; lv < 5; lv++)
            {
                levels[lv] = new DxfBlockTableRecord { Name = "M_DAG_" + lv };
                dagDb.BlockTable.Add(levels[lv]);
            }

            for (int lv = 0; lv < 4; lv++)
            {
                levels[lv].AppendEntity(new DxfMInsertBlock(new GeoPoint3(0, 0, 0), levels[lv + 1], 10, 10, 1, 1));
            }

            levels[4].AppendEntity(new DxfMInsertBlock(new GeoPoint3(0, 0, 0), emptyLeaf, 10, 10, 1, 1));
            dagDb.ModelSpace.AppendEntity(new DxfMInsertBlock(new GeoPoint3(0, 0, 0), levels[0], 10, 10, 1, 1));

            var attBlock = new DxfBlockTableRecord { Name = "ATT_ONLY_2" };
            dagDb.BlockTable.Add(attBlock);
            attBlock.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "T",
                    Prompt = "P",
                    TextString = "V",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 2.5,
                    Constant = false,
                }
            );
            for (int i = 0; i < 100; i++)
            {
                dagDb.ModelSpace.AppendEntity(new DxfMInsertBlock(new GeoPoint3(i, 0, 0), attBlock, 1000, 1000, 1, 1));
            }

            var realBlock = new DxfBlockTableRecord { Name = "REAL_AFTER" };
            dagDb.BlockTable.Add(realBlock);
            realBlock.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            dagDb.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), realBlock));

            CadFlatDrawing dagFlat = CadFlatten.Walk(CadDocument.From(dagDb, "minsert-dag.dxf"), null);
            CadFlatEntity only = Assert.Single(dagFlat.Entities);
            Assert.IsType<DxfLine>(only.Entity);
            Assert.Empty(dagFlat.Report.Refused);
        }

        // #40: MText, DBText, and leaf BlockReference with Normal=(0,0,-1) report world XY rotations seen from above.
        [Fact]
        public void Json_NormalPointingDown_WritesWorldRotationForMTextTextAndLeafInsert()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;

            // (a) MText with Normal=(0,0,-1) and world Direction=(1,0,0) (horizontal -> 0 deg, while OCS Rotation is pi).
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                Normal = new GeoVector3(0, 0, -1),
                Direction = new GeoVector3(1, 0, 0),
                TextHeight = 5.0,
                Contents = "HORIZ",
            };
            db.ModelSpace.AppendEntity(mtext);

            // (b) DBText with Normal=(0,0,-1) and OCS Rotation=30 deg -> world baseline is 180 - 30 = 150 deg.
            var text = new DxfDBText
            {
                Position = new GeoPoint3(10, 0, 0),
                Normal = new GeoVector3(0, 0, -1),
                Rotation = Math.PI / 6.0,
                Height = 2.5,
                TextString = "FLIP",
            };
            db.ModelSpace.AppendEntity(text);

            // (c) Leaf BlockReference (xref) with Normal=(0,0,-1) and OCS Rotation=30 deg -> world angle 150 deg.
            DxfBlockTableRecord xrefBlock = db.AttachXref("ext.dwg", "X1");
            var xref = new DxfBlockReference(new GeoPoint3(20, 0, 0), xrefBlock)
            {
                Normal = new GeoVector3(0, 0, -1),
                Rotation = Math.PI / 6.0,
            };
            db.ModelSpace.AppendEntity(xref);

            // (d) DBText with a non-planar tilted normal towards -Z keeps its own rotation (no 180-r flip).
            var tiltedText = new DxfDBText
            {
                Position = new GeoPoint3(30, 0, 0),
                Normal = new GeoVector3(0, 0.6, -0.8),
                Rotation = Math.PI / 6.0,
                Height = 2.5,
                TextString = "TILT",
            };
            db.ModelSpace.AppendEntity(tiltedText);

            // (e) MText whose direction is nearly along Z (XY projection within Tolerance.Default.EqualVector)
            // falls back to mtext.Rotation instead of turning XY noise into a bogus angle.
            var verticalMText = new DxfMText
            {
                Location = new GeoPoint3(40, 0, 0),
                Normal = new GeoVector3(1, 0, 0),
                Direction = new GeoVector3(0, 1e-12, 1),
                TextHeight = 5.0,
                Contents = "VERT",
            };
            double expectedVerticalDeg = verticalMText.Rotation * (180.0 / Math.PI);
            expectedVerticalDeg %= 360.0;
            if (expectedVerticalDeg < 0.0)
            {
                expectedVerticalDeg += 360.0;
            }

            db.ModelSpace.AppendEntity(verticalMText);

            CadDocument doc = CadDocument.From(db, "flipped-rot.dxf");
            Dictionary<string, object> root = Obj(Parse(CadDrawingJson.Write(doc, null)));
            List<Dictionary<string, object>> entities = Arr(root["entities"]).Select(Obj).ToList();

            Dictionary<string, object> mtextJson = entities.Single(e =>
                (string)e["kind"] == "MTEXT" && (string)e["text"] == "HORIZ"
            );
            Dictionary<string, object> verticalMTextJson = entities.Single(e =>
                (string)e["kind"] == "MTEXT" && (string)e["text"] == "VERT"
            );
            Dictionary<string, object> textJson = entities.Single(e =>
                (string)e["kind"] == "TEXT" && (string)e["text"] == "FLIP"
            );
            Dictionary<string, object> tiltedTextJson = entities.Single(e =>
                (string)e["kind"] == "TEXT" && (string)e["text"] == "TILT"
            );
            Dictionary<string, object> insertJson = entities.Single(e => (string)e["kind"] == "INSERT");

            Assert.Equal(0.0, (double)mtextJson["rotation"], 4);
            Assert.Equal(expectedVerticalDeg, (double)verticalMTextJson["rotation"], 4);
            Assert.Equal(150.0, (double)textJson["rotation"], 4);
            Assert.Equal(30.0, (double)tiltedTextJson["rotation"], 4);
            Assert.Equal(150.0, (double)insertJson["rotation"], 4);
        }

        // #41: TRACE entities parsed from DXF as DxfUnknownEntity emit "vertices" as the schema requires.
        [Fact]
        public void Json_TraceEntity_EmitsVerticesMatchingSchema()
        {
            const string dxf =
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1032\n9\n$INSUNITS\n70\n4\n0\nENDSEC\n"
                + "0\nSECTION\n2\nENTITIES\n"
                + "0\nTRACE\n5\n100\n8\n0\n"
                + "10\n0.0\n20\n0.0\n30\n0.0\n"
                + "11\n10.0\n21\n0.0\n31\n0.0\n"
                + "12\n0.0\n22\n5.0\n32\n0.0\n"
                + "13\n10.0\n23\n5.0\n33\n0.0\n"
                + "0\nENDSEC\n0\nEOF\n";
            DxfDatabase db = DxfDatabase.Parse(dxf);
            CadDocument doc = CadDocument.From(db, "trace.dxf");

            object parsed = Parse(CadDrawingJson.Write(doc, null));
            Assert.Empty(Validate(parsed, Parse(CadDrawingJson.Schema)));
            Dictionary<string, object> root = Obj(parsed);
            Dictionary<string, object> trace = Arr(root["entities"])
                .Select(Obj)
                .Single(e => (string)e["kind"] == "TRACE");

            Assert.True(trace.ContainsKey("vertices"), "TRACE entity must carry vertices per schema.");
            List<object> verts = Arr(trace["vertices"]);
            Assert.Equal(4, verts.Count);
            Assert.Equal(new[] { 10.0, 5.0 }, Arr(verts[3]).Cast<double>().ToArray());
        }

        // #42: Spline-fitted DxfPolyline3d excludes ControlVertex points from JSON "vertices".
        [Fact]
        public void Json_SplinePolyline3d_ExcludesControlVertices()
        {
            const string dxf =
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1032\n9\n$INSUNITS\n70\n4\n0\nENDSEC\n"
                + "0\nSECTION\n2\nENTITIES\n"
                + "0\nPOLYLINE\n5\n100\n8\n0\n66\n1\n70\n12\n75\n6\n"
                + "0\nVERTEX\n5\n101\n8\n0\n10\n0.0\n20\n0.0\n30\n0.0\n70\n48\n"
                + "0\nVERTEX\n5\n102\n8\n0\n10\n5.0\n20\n5.0\n30\n0.0\n70\n48\n"
                + "0\nVERTEX\n5\n103\n8\n0\n10\n10.0\n20\n0.0\n30\n0.0\n70\n48\n"
                + "0\nVERTEX\n5\n104\n8\n0\n10\n0.0\n20\n0.0\n30\n0.0\n70\n40\n"
                + "0\nVERTEX\n5\n105\n8\n0\n10\n5.0\n20\n2.5\n30\n0.0\n70\n40\n"
                + "0\nVERTEX\n5\n106\n8\n0\n10\n10.0\n20\n0.0\n30\n0.0\n70\n40\n"
                + "0\nSEQEND\n5\n107\n8\n0\n"
                + "0\nENDSEC\n0\nEOF\n";
            DxfDatabase db = DxfDatabase.Parse(dxf);
            CadDocument doc = CadDocument.From(db, "poly3d-spline.dxf");

            Dictionary<string, object> root = Obj(Parse(CadDrawingJson.Write(doc, null)));
            Dictionary<string, object> poly = Arr(root["entities"])
                .Select(Obj)
                .Single(e => (string)e["kind"] == "POLYLINE");
            List<object> verts = Arr(poly["vertices"]);

            Assert.Equal(3, verts.Count);
            Assert.Equal(new[] { 5.0, 2.5 }, Arr(verts[1]).Cast<double>().ToArray());
        }

        // #43: CadDrawingGraph in Meters respects tolerance in mm instead of IntersectWith's hardcoded 0.001 drawing units.
        [Fact]
        public void Graph_MetersDrawingEllipseAndNearLine_DoesNotEmitFalseTouchesOutsideTolerance()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Meters; // 1 unit = 1000 mm
            var ellipse = new DxfEllipse(
                new GeoPoint3(0, 0, 0),
                GeoVector3.ZAxis,
                new GeoVector3(10, 0, 0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            // At t = pi/4 on ellipse (10 cos t, 5 sin t) = (7.0710678, 3.5355339), normal is proportional to (cos t / 10, sin t / 5) = (0.07071, 0.14142), unit normal = (1/sqrt(5), 2/sqrt(5)) = (0.4472136, 0.8944272).
            // Offset tangent line outward by 0.0005 m (0.5 mm, > 0.01 mm tolerance, < 0.001 m Tolerance.Default!).
            double cx = 10.0 * Math.Cos(Math.PI / 4.0) + 0.0005 * (1.0 / Math.Sqrt(5.0));
            double cy = 5.0 * Math.Sin(Math.PI / 4.0) + 0.0005 * (2.0 / Math.Sqrt(5.0));
            double tx = -10.0 * Math.Sin(Math.PI / 4.0);
            double ty = 5.0 * Math.Cos(Math.PI / 4.0);
            double tLen = Math.Sqrt(tx * tx + ty * ty);
            var line = new DxfLine(
                new GeoPoint3(cx - 2.0 * tx / tLen, cy - 2.0 * ty / tLen, 0),
                new GeoPoint3(cx + 2.0 * tx / tLen, cy + 2.0 * ty / tLen, 0)
            );
            var crossingLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(15, 0, 0));
            db.ModelSpace.AppendEntity(ellipse);
            db.ModelSpace.AppendEntity(line);
            db.ModelSpace.AppendEntity(crossingLine);

            CadDocument doc = CadDocument.From(db, "meters-ellipse.dxf");
            CadDrawingGraph graph = CadDrawingGraph.Build(doc, null, 0.01); // 0.01 mm tolerance

            Assert.DoesNotContain(graph.Edges, e =>
                e.Kind == CadGraphEdgeKind.Touches
                && (graph.Flat.Entities[e.Source].Entity == line || graph.Flat.Entities[e.Target].Entity == line)
            );
            Assert.Contains(graph.Edges, e =>
                e.Kind == CadGraphEdgeKind.Touches
                && (
                    (
                        graph.Flat.Entities[e.Source].Entity == ellipse
                        && graph.Flat.Entities[e.Target].Entity == crossingLine
                    )
                    || (
                        graph.Flat.Entities[e.Source].Entity == crossingLine
                        && graph.Flat.Entities[e.Target].Entity == ellipse
                    )
                )
            );
        }

        // #44: Leader pointing into the concave cutout of an L-shaped hatch or the hole of a ring hatch does not annotate it.
        [Fact]
        public void Graph_LeaderPointingOutsideLShapeOrInsideHatchHole_DoesNotEmitFalseAnnotates()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;

            // L-shaped hatch covering [0,0..100,50] U [0,50..50,100]; quadrant [50,50..100,100] is outside!
            var lHatch = new DxfHatch();
            lHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            lHatch.AppendLoop(
                DxfHatchLoopTypes.Default,
                new[]
                {
                    new GeoPoint2(0, 0),
                    new GeoPoint2(100, 0),
                    new GeoPoint2(100, 50),
                    new GeoPoint2(50, 50),
                    new GeoPoint2(50, 100),
                    new GeoPoint2(0, 100),
                },
                new double[6]
            );
            db.ModelSpace.AppendEntity(lHatch);

            // Leader pointing to (75, 75) inside AABB but OUTSIDE L-shape.
            var missLeader = new DxfLeader { HasArrowHead = true };
            missLeader.AppendVertex(new GeoPoint3(75, 75, 0));
            missLeader.AppendVertex(new GeoPoint3(120, 120, 0));
            db.ModelSpace.AppendEntity(missLeader);

            // Leader pointing to (25, 25) INSIDE L-shape.
            var hitLeader = new DxfLeader { HasArrowHead = true };
            hitLeader.AppendVertex(new GeoPoint3(25, 25, 0));
            hitLeader.AppendVertex(new GeoPoint3(-20, -20, 0));
            db.ModelSpace.AppendEntity(hitLeader);

            // Ring hatch at [200,0..300,100] with hole [225,25..275,75].
            var ringHatch = new DxfHatch();
            ringHatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            ringHatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[]
                {
                    new GeoPoint2(200, 0),
                    new GeoPoint2(300, 0),
                    new GeoPoint2(300, 100),
                    new GeoPoint2(200, 100),
                },
                new double[4]
            );
            ringHatch.AppendLoop(
                DxfHatchLoopTypes.Default,
                new[]
                {
                    new GeoPoint2(225, 25),
                    new GeoPoint2(275, 25),
                    new GeoPoint2(275, 75),
                    new GeoPoint2(225, 75),
                },
                new double[4]
            );
            db.ModelSpace.AppendEntity(ringHatch);

            var holeLeader = new DxfLeader { HasArrowHead = true };
            holeLeader.AppendVertex(new GeoPoint3(250, 50, 0));
            holeLeader.AppendVertex(new GeoPoint3(320, 120, 0));
            db.ModelSpace.AppendEntity(holeLeader);

            CadDocument doc = CadDocument.From(db, "hatch-annot.dxf");
            CadDrawingGraph graph = CadDrawingGraph.Build(doc, null, 0.01);

            Assert.DoesNotContain(graph.Edges, e =>
                e.Kind == CadGraphEdgeKind.Annotates && graph.Flat.Entities[e.Source].Entity == missLeader
            );
            Assert.Contains(graph.Edges, e =>
                e.Kind == CadGraphEdgeKind.Annotates
                && graph.Flat.Entities[e.Source].Entity == hitLeader
                && graph.Flat.Entities[e.Target].Entity == lHatch
            );
            Assert.DoesNotContain(graph.Edges, e =>
                e.Kind == CadGraphEdgeKind.Annotates && graph.Flat.Entities[e.Source].Entity == holeLeader
            );
        }

        // #45: 3D tilted Circle/Arc returns null from CadPrimitive.Of and does not emit false Touches against a non-intersecting line.
        [Fact]
        public void PrimitiveAndGraph_Tilted3dCircle_DoesNotEmitFalseTouches()
        {
            double s = Math.Sqrt(0.5);
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, s, s), 10.0);
            Assert.Null(CadPrimitive.Of(circle));

            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;
            var missLine = new DxfLine(new GeoPoint3(6, 6, 0), new GeoPoint3(8, 6, 0));
            var hitLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(15, 0, 0));
            db.ModelSpace.AppendEntity(circle);
            db.ModelSpace.AppendEntity(missLine);
            db.ModelSpace.AppendEntity(hitLine);

            CadDocument doc = CadDocument.From(db, "tilted-circle.dxf");
            CadDrawingGraph graph = CadDrawingGraph.Build(doc, null, 0.01);

            Assert.DoesNotContain(graph.Edges, e =>
                e.Kind == CadGraphEdgeKind.Touches
                && (
                    graph.Flat.Entities[e.Source].Entity == missLine || graph.Flat.Entities[e.Target].Entity == missLine
                )
            );
            Assert.Contains(graph.Edges, e =>
                e.Kind == CadGraphEdgeKind.Touches
                && (
                    (graph.Flat.Entities[e.Source].Entity == circle && graph.Flat.Entities[e.Target].Entity == hitLine)
                    || (
                        graph.Flat.Entities[e.Source].Entity == hitLine
                        && graph.Flat.Entities[e.Target].Entity == circle
                    )
                )
            );
        }

        // #46: 3D tilted elliptical arc writes its true startParam and endParam instead of skewing via 2D XY projection.
        [Fact]
        public void Json_Tilted3dEllipticalArc_WritesTrueStartAndEndParameters()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;
            var ellipse = new DxfEllipse(
                new GeoPoint3(0, 0, 0),
                new GeoVector3(0, 0.6, 0.8),
                new GeoVector3(10, 8, -6),
                0.5,
                0.0,
                Math.PI / 2.0
            );
            db.ModelSpace.AppendEntity(ellipse);

            CadDocument doc = CadDocument.From(db, "tilted-ellipse.dxf");
            Dictionary<string, object> root = Obj(Parse(CadDrawingJson.Write(doc, null)));
            Dictionary<string, object> json = Arr(root["entities"])
                .Select(Obj)
                .Single(e => (string)e["kind"] == "ELLIPSE");

            Assert.Equal(0.0, (double)json["startParam"], 4);
            Assert.Equal(Math.PI / 2.0, (double)json["endParam"], 4);
        }

        // #47: CadDrawingDiff wraps angle properties modulo 360 degrees so 0 and 359.999427 within epsilon are equal.
        [Fact]
        public void Diff_AngleNearZeroAnd360_WithinEpsilonIsUnchanged()
        {
            var dbA = new DxfDatabase("AC1032");
            dbA.Insunits = DxfUnits.Millimeters;
            var textA = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
                TextString = "A",
                Rotation = 0.0,
            };
            dbA.ModelSpace.AppendEntity(textA);

            var dbB = new DxfDatabase("AC1032");
            dbB.Insunits = DxfUnits.Millimeters;
            var textB = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
                TextString = "A",
                Rotation = -1e-5, // 359.999427 deg (0.000573 deg away from 0, <= 0.001)
            };
            dbB.ModelSpace.AppendEntity(textB);
            Assert.Equal(textA.Handle, textB.Handle);

            CadDrawingDiffResult diff = CadDrawingDiff.Compare(
                CadDocument.From(dbA, "a.dxf"),
                CadDocument.From(dbB, "b.dxf"),
                Tolerance.Default
            );

            Assert.Empty(diff.Changed);
            Assert.Equal(1, diff.Unchanged);
        }

        // #60: Empty-block cache counts nested empty inserts accurately, and WalkAtMost caps block attributes too.
        [Fact]
        public void Flatten_EmptyBlockNestedInsertCountAndAttributeCap_AreAccurate()
        {
            // (a) WRAPPER holds 5 inserts of EMPTY; placing WRAPPER twice enters 2 + 2*5 = 12 inserts.
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;
            var empty = new DxfBlockTableRecord { Name = "EMPTY" };
            var wrapper = new DxfBlockTableRecord { Name = "WRAPPER" };
            db.BlockTable.Add(empty);
            db.BlockTable.Add(wrapper);
            for (int i = 0; i < 5; i++)
            {
                wrapper.AppendEntity(new DxfBlockReference(new GeoPoint3(i, 0, 0), empty));
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), wrapper));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(10, 0, 0), wrapper));

            CadFlatDrawing flat = CadFlatten.Walk(CadDocument.From(db, "nested-empty.dxf"), null);
            Assert.Equal(12, flat.Report.Inserts);

            // (b) 1 insert with 50 attributes under cap 10 must be refused (1 leaf entity <= 10, not 50 attributes).
            var dbCap = new DxfDatabase("AC1032");
            dbCap.Insunits = DxfUnits.Millimeters;
            var blk = new DxfBlockTableRecord { Name = "MANY_ATTR" };
            dbCap.BlockTable.Add(blk);
            var ins = new DxfBlockReference(new GeoPoint3(0, 0, 0), blk);
            for (int i = 0; i < 50; i++)
            {
                ins.AttributeCollection.AppendAttribute(
                    new DxfAttributeReference
                    {
                        Tag = "T" + i,
                        TextString = "V" + i,
                        Position = new GeoPoint3(i, 0, 0),
                        Height = 2.5,
                    }
                );
            }

            dbCap.ModelSpace.AppendEntity(ins);

            CadFlatDrawing capped = CadFlatten.WalkAtMost(CadDocument.From(dbCap, "cap-attr.dxf"), null, 10);
            Assert.True(capped.Entities.Count <= 10, "Expected <= 10 entities, got " + capped.Entities.Count);
            Assert.NotEmpty(capped.Report.Refused);
        }

        // #61: Closed SimplePoly DxfPolyline3d uses exact vertices in OutlineOf so points near corners are detected as contained.
        [Fact]
        public void Graph_ClosedSimplePolyline3d_ContainsPointNearCorner()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;
            // Regular-ish 5-vertex pentagon: 48 uniform samples do not land on 5 corners and clip them off.
            var corners = new List<GeoPoint3>();
            for (int k = 0; k < 5; k++)
            {
                double angle = 2.0 * Math.PI * k / 5.0;
                corners.Add(new GeoPoint3(100.0 * Math.Cos(angle), 100.0 * Math.Sin(angle), 0.0));
            }

            var pentagon = new DxfPolyline3d(DxfPoly3dType.SimplePoly, corners, true);
            db.ModelSpace.AppendEntity(pentagon);
            // Point inside near vertex 1 (angle 72 deg: (30.9017, 95.1057)), scaled 0.99 -> (30.59, 94.15), clipped by 48-chord sampling!
            var nearCorner = new DxfDBPoint(new GeoPoint3(corners[1].X * 0.99, corners[1].Y * 0.99, 0.0));
            db.ModelSpace.AppendEntity(nearCorner);

            CadDocument doc = CadDocument.From(db, "pentagon3d.dxf");
            CadDrawingGraph graph = CadDrawingGraph.Build(doc, null, 0.01);

            Assert.Contains(graph.Edges, e =>
                e.Kind == CadGraphEdgeKind.Contains
                && graph.Flat.Entities[e.Source].Entity == pentagon
                && graph.Flat.Entities[e.Target].Entity == nearCorner
            );
        }

        // #62: CadPrimitive.Bulged and Side handle huge chords (1e200) and non-finite bulges without NaN.
        [Fact]
        public void Primitive_HugeChordAndNonFiniteBulge_ProduceFinitePrimitivesWithoutNaN()
        {
            var polyHuge = new DxfPolyline();
            polyHuge.AddVertexAt(0, new GeoPoint2(0, 0), 0.5, 0, 0);
            polyHuge.AddVertexAt(1, new GeoPoint2(1e200, 0), 0.0, 0, 0);
            List<CadPrimitive> hugePrims = CadPrimitive.Of(polyHuge);
            Assert.NotNull(hugePrims);
            Assert.Single(hugePrims);
            Assert.False(double.IsNaN(hugePrims[0].Cx));
            Assert.False(double.IsNaN(hugePrims[0].Cy));
            Assert.False(double.IsNaN(hugePrims[0].R));

            CadPrimitive nanBulge = CadPrimitive.Bulged(0, 0, 10, 0, double.NaN);
            Assert.False(nanBulge.IsArc);
            Assert.False(double.IsNaN(nanBulge.Cx));
            Assert.False(double.IsNaN(nanBulge.R));

            CadPrimitive infBulge = CadPrimitive.Bulged(0, 0, 10, 0, double.PositiveInfinity);
            Assert.False(infBulge.IsArc);

            // Graph with huge tolerance in Angstroms and extreme coordinate span stays finite and builds cleanly.
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Angstroms;
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(-1e308, 0, 0), new GeoPoint3(1e308, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDrawingGraph graph = CadDrawingGraph.Build(CadDocument.From(db, "angstroms.dxf"), null, 1e305);
            Assert.NotNull(graph);
        }

        // #63: Leaf BlockReference (e.g. xref) exports multiline MTextAttribute.Text instead of truncated TextString.
        [Fact]
        public void Json_LeafBlockReferenceWithMTextAttribute_WritesMTextAttributeText()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;
            DxfBlockTableRecord xrefBlock = db.AttachXref("a.dwg", "XREF_A");
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), xrefBlock);
            insert.AttributeCollection.AppendAttribute(
                new DxfAttributeReference
                {
                    Tag = "NOTE",
                    TextString = "Short",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 2.5,
                    IsMTextAttribute = true,
                    MTextAttribute = new DxfMText { Contents = "Line1\\PLine2", TextHeight = 2.5 },
                }
            );
            db.ModelSpace.AppendEntity(insert);

            CadDocument doc = CadDocument.From(db, "xref-mtext-attr.dxf");
            Dictionary<string, object> root = Obj(Parse(CadDrawingJson.Write(doc, null)));
            Dictionary<string, object> insJson = Arr(root["entities"])
                .Select(Obj)
                .Single(e => (string)e["kind"] == "INSERT");
            Dictionary<string, object> attrJson = Obj(Arr(insJson["attributes"]).Single());

            Assert.Equal("Line1\nLine2", (string)attrJson["text"]);
        }

        // #64: CadDrawingDiff distinguishes an explicit null property from an absent property.
        [Fact]
        public void Diff_ExplicitNullPropertyVsMissingProperty_ReportsDifference()
        {
            CadDocument docA = EditingDrawings.BlankWithMLeaderStyle();
            docA.Database.Insunits = DxfUnits.Millimeters;
            var mleader = new DxfMLeader { ContentType = DxfContentType.NoneContent };
            docA.Database.ModelSpace.AppendEntity(mleader);
            string handle = mleader.Handle;

            // Drawing B has a LINE with the exact same handle (no "text" property, whereas MULTILEADER has "text": null).
            string dxfB =
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1032\n9\n$INSUNITS\n70\n4\n0\nENDSEC\n"
                + "0\nSECTION\n2\nENTITIES\n"
                + "0\nLINE\n5\n"
                + handle
                + "\n8\n0\n10\n0.0\n20\n0.0\n30\n0.0\n11\n10.0\n21\n0.0\n31\n0.0\n"
                + "0\nENDSEC\n0\nEOF\n";
            CadDocument docB = CadDocument.From(DxfDatabase.Parse(dxfB), "b.dxf");

            CadDrawingDiffResult diff = CadDrawingDiff.Compare(docA, docB, Tolerance.Default);
            CadDrawingChange change = Assert.Single(diff.Changed);
            Assert.Contains("text", change.Properties);
        }
    }
}
