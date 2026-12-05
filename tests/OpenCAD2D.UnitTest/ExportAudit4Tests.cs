using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.ExportJsonTools;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit4 findings in Export: DxfPolyline2d OCS-to-WCS and bulged outlines,
    /// null MTextAttribute safety, CadFlatten empty-block/MInsert/cycle blowup guards, CadFlatDrawing thread safety,
    /// concentric arc contact point, spline/framed DxfMLeader, circle hatch loops, leaf indexPath,
    /// non-finite/overflowing extents, Degrees(-1e-16) diff wrap, and CadPrimitive underflow/start tolerance.
    /// </summary>
    public class ExportAudit4Tests
    {
        // #25: DxfPolyline2d uses WCS VertexPosition, negates bulge when Normal.Z < 0, and tessellates bulges in OutlineOf.
        [Fact]
        public void Polyline2d_WithInvertedNormal_ExportsWcsVertices_AndDetectsTouchesAndContains()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;
            // OCS rectangle (10,0)-(100,50) with Normal=(0,0,-1) sits in WCS at X in [-100..-10], Y in [0..50].
            var ocsCorners = new[]
            {
                new GeoPoint3(10, 0, 0),
                new GeoPoint3(100, 0, 0),
                new GeoPoint3(100, 50, 0),
                new GeoPoint3(10, 50, 0),
            };
            var poly = new DxfPolyline2d(DxfPoly2dType.SimplePoly, ocsCorners, 0.0, true, 0.0, 0.0, null)
            {
                Normal = new GeoVector3(0, 0, -1),
            };
            db.ModelSpace.AppendEntity(poly);
            var touching = new DxfLine(new GeoPoint3(-150, 0, 0), new GeoPoint3(-100, 0, 0));
            db.ModelSpace.AppendEntity(touching);
            var inside = new DxfLine(new GeoPoint3(-80, 10, 0), new GeoPoint3(-20, 40, 0));
            db.ModelSpace.AppendEntity(inside);

            // Closed 2-vertex bulged DxfPolyline2d (circle of radius 20 about (50, 50)) containing a line at (50, 50).
            var circlePoly = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(30, 50, 0), new GeoPoint3(70, 50, 0) },
                0.0,
                true,
                0.0,
                0.0,
                new[] { 1.0, 1.0 }
            );
            db.ModelSpace.AppendEntity(circlePoly);
            var inCircle = new DxfLine(new GeoPoint3(45, 50, 0), new GeoPoint3(55, 50, 0));
            db.ModelSpace.AppendEntity(inCircle);

            CadDocument doc = CadDocument.From(db, "poly2d.dxf");
            Dictionary<string, object> root = Obj(Parse(CadDrawingJson.Write(doc, null)));
            Dictionary<string, object> polyJson = Arr(root["entities"])
                .Select(Obj)
                .First(e => (string)e["kind"] == "POLYLINE" && Arr(e["vertices"]).Count == 4);
            double firstX = (double)Arr(Arr(polyJson["vertices"])[0])[0];
            Assert.True(firstX < 0.0, "Expected WCS negative X for Normal=(0,0,-1), got " + firstX);

            CadDrawingGraph graph = CadDrawingGraph.Build(doc, null, 0.01);
            Assert.Contains(graph.Edges, e => e.Kind == CadGraphEdgeKind.Touches);
            Assert.Contains(graph.Edges, e =>
                e.Kind == CadGraphEdgeKind.Contains && graph.Flat.Entities[e.Source].Entity == poly
            );
            Assert.Contains(graph.Edges, e =>
                e.Kind == CadGraphEdgeKind.Contains && graph.Flat.Entities[e.Source].Entity == circlePoly
            );
        }

        // #26: Null MTextAttribute on DxfAttributeReference does not throw NRE, and constant MText DxfAttributeDefinition exports its text.
        [Fact]
        public void MTextAttribute_NullCheck_AndAttributeDefinitionMText_DoNotCrash()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;
            var block = new DxfBlockTableRecord { Name = "B1" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var constDef = new DxfAttributeDefinition
            {
                Tag = "NOTE",
                Prompt = "Note",
                TextString = "ShortDef",
                Position = new GeoPoint3(0, 5, 0),
                Height = 2.5,
                Constant = true,
                IsMTextAttributeDefinition = true,
                MTextAttributeDefinition = new DxfMText { Contents = "MultiLine\\PDef", TextHeight = 2.5 },
            };
            block.AppendEntity(constDef);

            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            var attr = new DxfAttributeReference
            {
                Tag = "T1",
                TextString = "Fallback",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
                IsMTextAttribute = true,
            };
            insert.AttributeCollection.AppendAttribute(attr);
            db.ModelSpace.AppendEntity(insert);

            CadDocument doc = CadDocument.From(db, "attr.dxf");
            string json = CadDrawingJson.Write(doc, null);
            Assert.Contains("Fallback", json);
            Assert.Contains("MultiLine\\nDef", json);
            CadDrawingGraph graph = CadDrawingGraph.Build(doc, null, 0.01);
            string graphJson = graph.ToJson();
            Assert.Contains("Fallback", graphJson);
            Assert.Contains("MultiLine\\nDef", graphJson);
        }

        // #27: CadFlatten guards huge empty MInsertBlock and deep empty-block DAGs without dropping real content.
        [Fact]
        public void Flatten_GuardsEmptyMInsert_AndEmptyBlockDag()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;

            // 1. MInsertBlock of empty block with 32767 x 32767 cells (1.07B iterations if unguarded).
            var emptyBlock = new DxfBlockTableRecord { Name = "EMPTY" };
            db.BlockTable.Add(emptyBlock);
            var minsert = new DxfMInsertBlock(new GeoPoint3(0, 0, 0), emptyBlock, 32767, 32767, 10, 10);
            db.ModelSpace.AppendEntity(minsert);

            // 2. 5-level DAG of empty blocks: L0 -> 100x L1 -> ... -> 100x L4 (100M empty visits if unguarded).
            var levels = new DxfBlockTableRecord[5];
            for (int lv = 0; lv < 5; lv++)
            {
                levels[lv] = new DxfBlockTableRecord { Name = "DAG_" + lv };
                db.BlockTable.Add(levels[lv]);
            }
            for (int lv = 0; lv < 4; lv++)
            {
                for (int k = 0; k < 100; k++)
                {
                    levels[lv].AppendEntity(new DxfBlockReference(new GeoPoint3(k, 0, 0), levels[lv + 1]));
                }
            }
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), levels[0]));

            // 3. Real content placed after the empty blow-up must still be walked cleanly.
            var realBlock = new DxfBlockTableRecord { Name = "REAL" };
            db.BlockTable.Add(realBlock);
            realBlock.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), realBlock));

            CadDocument doc = CadDocument.From(db, "blowup.dxf");
            CadFlatDrawing flat = CadFlatten.Walk(doc, null);

            CadFlatEntity only = Assert.Single(flat.Entities);
            Assert.IsType<DxfLine>(only.Entity);
            Assert.Empty(flat.Report.Refused);
        }

        // Round 2 #1: 10 001 empty inserts followed by one insert holding a LINE still exports that LINE with no refusals.
        [Fact]
        public void Flatten_AfterTenThousandEmptyInserts_StillWalksNonEmptyInsert()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;
            var empty = new DxfBlockTableRecord { Name = "EMPTY" };
            var full = new DxfBlockTableRecord { Name = "FULL" };
            db.BlockTable.Add(empty);
            db.BlockTable.Add(full);
            full.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(25, 0, 0)));

            for (int i = 0; i < 10001; i++)
            {
                db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(i, 0, 0), empty));
            }

            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 10, 0), full));

            CadDocument doc = CadDocument.From(db, "many-empty.dxf");
            CadFlatDrawing flat = CadFlatten.Walk(doc, null);

            CadFlatEntity only = Assert.Single(flat.Entities);
            Assert.IsType<DxfLine>(only.Entity);
            Assert.Empty(flat.Report.Refused);
        }

        // #60: Concurrent reads of CadFlatDrawing.BoxOf / DrawnIn across threads are thread-safe.
        [Fact]
        public void FlatDrawing_ConcurrentJsonAndGraphBuild_IsThreadSafe()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;
            for (int i = 0; i < 40; i++)
            {
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(100, i, 0)));
            }
            CadDocument doc = CadDocument.From(db, "race.dxf");

            for (int iter = 0; iter < 15; iter++)
            {
                CadFlatDrawing flat = CadFlatten.Walk(doc, null);
                Parallel.For(0, 8, k =>
                {
                    if (k % 2 == 0)
                    {
                        Assert.NotNull(CadDrawingJson.Write(flat, doc));
                    }
                    else
                    {
                        Assert.NotNull(CadDrawingGraph.Build(flat, 0.01).ToJson());
                    }
                });
            }
        }

        // #61: Concentric overlapping arcs return a contact point inside the overlap (not hardcoded angle 0).
        [Fact]
        public void ConcentricOverlappingArcs_ReturnContactPointInOverlapRange()
        {
            CadPrimitive a = CadPrimitive.Arc(0, 0, 10, Math.PI / 2.0, Math.PI / 2.0); // 90..180 deg
            CadPrimitive b = CadPrimitive.Arc(0, 0, 10, 2.0 * Math.PI / 3.0, Math.PI / 2.0); // 120..210 deg

            double d = CadPrimitive.Distance(a, b, out double x, out double y);

            Assert.Equal(0.0, d, 9);
            // Must NOT be (10, 0) which is at angle 0 outside both arcs!
            Assert.True(x < 0.0, "Expected contact point in quadrant II (x < 0), got (" + x + ", " + y + ")");
            Assert.True(y > 0.0, "Expected contact point in quadrant II (y > 0), got (" + x + ", " + y + ")");
        }

        // #62: Spline DxfMLeader and framed DxfMLeader export real leader lines and Annotates edges.
        [Fact]
        public void MLeader_SplineAndFramedText_ExportsLeaderLines_AndAnnotatesTarget()
        {
            CadDocument doc = EditingDrawings.BlankWithMLeaderStyle();
            DxfDatabase db = doc.Database;
            db.Insunits = DxfUnits.Millimeters;
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10);
            db.ModelSpace.AppendEntity(circle);

            var mleader = new DxfMLeader
            {
                ContentType = DxfContentType.MTextContent,
                LeaderLineType = DxfLeaderType.SplineLeader,
                EnableFrameText = true,
                MText = new DxfMText
                {
                    Contents = "Note",
                    TextHeight = 3.0,
                    Location = new GeoPoint3(40, 30, 0),
                },
                TextLocation = new GeoPoint3(40, 30, 0),
            };
            int leaderIdx = mleader.AddLeader();
            int lineIdx = mleader.AddLeaderLine(leaderIdx);
            mleader.AddFirstVertex(lineIdx, new GeoPoint3(10, 0, 0));
            mleader.AddLastVertex(lineIdx, new GeoPoint3(30, 25, 0));
            db.ModelSpace.AppendEntity(mleader);

            Dictionary<string, object> root = Obj(Parse(CadDrawingJson.Write(doc, null)));
            Dictionary<string, object> mlJson = Arr(root["entities"])
                .Select(Obj)
                .Single(e => (string)e["kind"] == "MULTILEADER");
            List<object> lines = Arr(mlJson["lines"]);
            // Exactly 1 leader line (not 0 for spline, and no extra 4 lines from EnableFrameText).
            Assert.Single(lines);

            CadDrawingGraph graph = CadDrawingGraph.Build(doc, null, 0.01);
            Assert.Contains(graph.Edges, e =>
                e.Kind == CadGraphEdgeKind.Annotates
                && graph.Flat.Entities[e.Source].Entity == mleader
                && graph.Flat.Entities[e.Target].Entity == circle
            );
        }

        // Round 2 #3: Straight DxfMLeader preserves its landing/dogleg segment in JSON lines (including when EnableLanding is off).
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MLeader_StraightLeader_PreservesLandingSegmentInJson(bool enableLanding)
        {
            CadDocument doc = EditingDrawings.BlankWithMLeaderStyle();
            DxfDatabase db = doc.Database;
            db.Insunits = DxfUnits.Millimeters;

            var mleader = new DxfMLeader
            {
                ContentType = DxfContentType.MTextContent,
                LeaderLineType = DxfLeaderType.StraightLeader,
                EnableLanding = enableLanding,
                MText = new DxfMText
                {
                    Contents = "Note",
                    TextHeight = 3.0,
                    Location = new GeoPoint3(40, 30, 0),
                },
                TextLocation = new GeoPoint3(40, 30, 0),
            };
            int leaderIdx = mleader.AddLeader();
            int lineIdx = mleader.AddLeaderLine(leaderIdx);
            mleader.AddFirstVertex(lineIdx, new GeoPoint3(10, 0, 0));
            mleader.AddLastVertex(lineIdx, new GeoPoint3(30, 25, 0));
            db.ModelSpace.AppendEntity(mleader);

            Dictionary<string, object> root = Obj(Parse(CadDrawingJson.Write(doc, null)));
            Dictionary<string, object> mlJson = Arr(root["entities"])
                .Select(Obj)
                .Single(e => (string)e["kind"] == "MULTILEADER");
            List<object> line = Arr(Assert.Single(Arr(mlJson["lines"])));
            Assert.Equal(3, line.Count);
            Assert.Equal(new[] { 10.0, 0.0 }, Arr(line[0]).Select(v => (double)v).ToArray());
            Assert.Equal(new[] { 30.0, 25.0 }, Arr(line[1]).Select(v => (double)v).ToArray());
            Assert.Equal(new[] { 38.0, 25.0 }, Arr(line[2]).Select(v => (double)v).ToArray());
        }

        // #63: DxfHatch with a GeoCircle3 curve loop exports non-empty loop points in JSON.
        [Fact]
        public void Hatch_WithCircleCurveLoop_ExportsNonEmptyLoopPointsInJson()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;
            var circle = new DxfCircle(new GeoPoint3(50, 50, 0), GeoVector3.ZAxis, 25.0);
            db.ModelSpace.AppendEntity(circle);
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.AppendLoop(
                new DxfHatchLoop(
                    DxfHatchLoopTypes.Default,
                    new object[] { new GeoCircle3(new GeoPoint3(50, 50, 0), GeoVector3.ZAxis, 25.0) }
                )
            );
            db.ModelSpace.AppendEntity(hatch);

            CadDocument doc = CadDocument.From(db, "hatchcircle.dxf");
            Dictionary<string, object> root = Obj(Parse(CadDrawingJson.Write(doc, null)));
            Dictionary<string, object> hatchJson = Arr(root["entities"])
                .Select(Obj)
                .Single(e => (string)e["kind"] == "HATCH");
            List<object> loops = Arr(hatchJson["loops"]);
            Assert.Single(loops);
            Assert.NotEmpty(Arr(loops[0]));
        }

        // #64: Nested leaf inserts (e.g. xrefs) keep their indexPath in JSON so CadDrawingDiff identifies them accurately.
        [Fact]
        public void NestedLeafInserts_KeepIndexPathInJson_ForAccurateDiff()
        {
            var db = new DxfDatabase("AC1032");
            db.Insunits = DxfUnits.Millimeters;
            DxfBlockTableRecord xrefA = db.AttachXref("missingA.dwg", "XREF_A");
            DxfBlockTableRecord xrefB = db.AttachXref("missingB.dwg", "XREF_B");
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), xrefA));
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(20, 0, 0), xrefB));
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), outer));

            CadDocument doc = CadDocument.From(db, "leaf.dxf");
            Dictionary<string, object> root = Obj(Parse(CadDrawingJson.Write(doc, null)));
            Dictionary<string, object>[] inserts = Arr(root["entities"])
                .Select(Obj)
                .Where(e => (string)e["kind"] == "INSERT")
                .ToArray();
            Assert.Equal(2, inserts.Length);
            Assert.True(inserts[0].ContainsKey("indexPath"));
            Assert.True(inserts[1].ContainsKey("indexPath"));
            Assert.Equal(0.0, (double)Arr(inserts[0]["indexPath"])[0]);
            Assert.Equal(1.0, (double)Arr(inserts[1]["indexPath"])[0]);
        }

        // #65: ExtentsBoxOf returns null when scaling overflows to Infinity instead of emitting null inside box array.
        [Fact]
        public void ExtentsBoxOf_OverflowAfterUnitScale_ReturnsNullNotInfiniteBox()
        {
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1e295, 0, 0));
            double scale = CadUnitScale.Millimetres(DxfUnits.Parsecs); // ~3.085e19 -> 1e295 * 3e19 overflows to Infinity
            Assert.Null(CadDrawingJson.ExtentsBoxOf(line, scale));
        }

        // #81: Degrees(-1e-16) normalizes to 0.0 (not 360.0) so CadDrawingDiff sees no spurious rotation change.
        [Fact]
        public void Degrees_TinyNegativeZero_NormalizesToZero_Not360()
        {
            Assert.Equal(0.0, CadDrawingJson.Degrees(-1e-16), 12);
            Assert.Equal(0.0, CadDrawingJson.Degrees(-1e-12), 12);
        }

        // #82: CadPrimitive handles chord underflow and CadPrimitive.Arc.Includes handles -5e-13 at Start.
        [Fact]
        public void Primitive_HandlesUnderflowChord_AndArcStartTolerance()
        {
            var poly = new DxfPolyline();
            poly.AddVertexAt(0, new GeoPoint2(0.0, 0.0), 0.5, 0.0, 0.0);
            poly.AddVertexAt(1, new GeoPoint2(1e-200, 0.0), 0.0, 0.0, 0.0);
            List<CadPrimitive> prims = CadPrimitive.Of(poly);
            Assert.NotNull(prims);
            Assert.All(prims, p =>
            {
                Assert.False(double.IsNaN(p.R) || double.IsInfinity(p.R));
                Assert.False(double.IsNaN(p.Cx) || double.IsInfinity(p.Cx));
            });

            CadPrimitive arc = CadPrimitive.Arc(0.0, 0.0, 1e10, 0.5, 1.0);
            Assert.True(arc.Includes(0.5 - 5e-13));
        }
    }
}
