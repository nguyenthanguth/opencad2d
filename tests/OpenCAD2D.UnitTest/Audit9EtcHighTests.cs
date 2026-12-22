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
    public class Audit9EtcHighTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tol;
            return Run(session, inputs);
        }

        private static DxfPolyline Box(double x, double y, double width, double height)
        {
            var polyline = new DxfPolyline { Closed = true };
            polyline.AddVertexAt(0, new GeoPoint2(x, y), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(1, new GeoPoint2(x + width, y), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(2, new GeoPoint2(x + width, y + height), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(3, new GeoPoint2(x, y + height), 0.0, 0.0, 0.0);
            return polyline;
        }

        private static List<DxfUnknownEntity> Regions(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfUnknownEntity>().Where(e => e.DxfName == "REGION").ToList();

        // #28: UNION / INTERSECT / SUBTRACT keep the first-selected region's handle and layer
        [Fact]
        public void Union_KeepsFirstSelectedRegionHandleAndLayer_NotLexicographicallySmallest()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "TEMP" });

            var r1 = DxfUnknownEntity.CreateRegion(
                DxfRegionShape.Create(new DxfCurve[] { Box(0, 0, 20, 20) }, null, Tol),
                db
            );
            r1.Layer = "TEMP";
            db.ModelSpace.AppendEntity(r1);

            var r2 = DxfUnknownEntity.CreateRegion(
                DxfRegionShape.Create(new DxfCurve[] { Box(10, 0, 20, 20) }, null, Tol),
                db
            );
            r2.Layer = "WALLS";
            db.ModelSpace.AppendEntity(r2);

            // Ensure r2's handle sorts AFTER r1's handle ordinally so picking r2 first exposes the bug.
            Assert.True(string.CompareOrdinal(r1.Handle, r2.Handle) < 0);

            CadDocument doc = CadDocument.From(db, "union-order.dxf");
            Start(doc, "UNION", new[] { r2.Handle }, new[] { r1.Handle }, Enter);

            DxfUnknownEntity kept = Assert.Single(Regions(doc));
            Assert.Equal(r2.Handle, kept.Handle);
            Assert.Equal("WALLS", kept.Layer);
        }

        [Fact]
        public void Intersect_KeepsFirstSelectedRegionHandleAndLayer()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "TEMP" });

            var r1 = DxfUnknownEntity.CreateRegion(
                DxfRegionShape.Create(new DxfCurve[] { Box(0, 0, 20, 20) }, null, Tol),
                db
            );
            r1.Layer = "TEMP";
            db.ModelSpace.AppendEntity(r1);

            var r2 = DxfUnknownEntity.CreateRegion(
                DxfRegionShape.Create(new DxfCurve[] { Box(10, 0, 20, 20) }, null, Tol),
                db
            );
            r2.Layer = "WALLS";
            db.ModelSpace.AppendEntity(r2);

            CadDocument doc = CadDocument.From(db, "intersect-order.dxf");
            Start(doc, "INTERSECT", new[] { r2.Handle }, new[] { r1.Handle }, Enter);

            DxfUnknownEntity kept = Assert.Single(Regions(doc));
            Assert.Equal(r2.Handle, kept.Handle);
            Assert.Equal("WALLS", kept.Layer);
        }

        [Fact]
        public void Subtract_KeepsFirstSelectedSourceRegionHandleAndLayer()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS" });
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "TEMP" });

            var r1 = DxfUnknownEntity.CreateRegion(
                DxfRegionShape.Create(new DxfCurve[] { Box(0, 0, 20, 20) }, null, Tol),
                db
            );
            r1.Layer = "TEMP";
            db.ModelSpace.AppendEntity(r1);

            var r2 = DxfUnknownEntity.CreateRegion(
                DxfRegionShape.Create(new DxfCurve[] { Box(10, 0, 20, 20) }, null, Tol),
                db
            );
            r2.Layer = "WALLS";
            db.ModelSpace.AppendEntity(r2);

            var tool = DxfUnknownEntity.CreateRegion(
                DxfRegionShape.Create(new DxfCurve[] { Box(15, 5, 5, 5) }, null, Tol),
                db
            );
            db.ModelSpace.AppendEntity(tool);

            CadDocument doc = CadDocument.From(db, "subtract-order.dxf");
            Start(doc, "SUBTRACT", new[] { r2.Handle }, new[] { r1.Handle }, Enter, new[] { tool.Handle }, Enter);

            DxfUnknownEntity kept = Assert.Single(Regions(doc));
            Assert.Equal(r2.Handle, kept.Handle);
            Assert.Equal("WALLS", kept.Layer);
        }

        // #29: REGION erases source boundaries and exits quietly on empty selection
        [Fact]
        public void Region_ErasesSourceCurve_AndExitsQuietlyOnEmptySelection()
        {
            var db = new DxfDatabase("AC1027");
            DxfPolyline box = Box(0, 0, 40, 30);
            db.ModelSpace.AppendEntity(box);
            CadDocument doc = CadDocument.From(db, "region-delobj.dxf");

            CadCommandSession empty = Start(doc, "REGION", Enter);
            Assert.DoesNotContain("0 loops extracted.", empty.History);
            Assert.DoesNotContain("0 Regions created.", empty.History);

            Start(doc, "REGION", new[] { box.Handle }, Enter);
            Assert.Single(Regions(doc));
            Assert.Empty(doc.ModelSpace.Block.OfType<DxfPolyline>());
        }

        // #30: -HYPERLINK Insert Area does not double-transform UCS
        [Fact]
        public void HyperlinkInsertArea_UnderShiftedUcs_PlacesRectangleAtUcsCornersNotDoubled()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "hyperlink-ucs.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;
            Run(session, "UCS", "100,0", Enter);
            Run(session, "-HYPERLINK", "Insert", "Area", "0,0", "10,10", "https://example.com", Enter, Enter);

            DxfPolyline rect = Assert.Single(doc.ModelSpace.Block.OfType<DxfPolyline>());
            GeoPoint2 p0 = rect.GetPoint2dAt(0);
            GeoPoint2 p2 = rect.GetPoint2dAt(2);
            Assert.True(p0.DistanceTo(new GeoPoint2(100, 0)) < 1e-6, "Corner 0 was " + p0);
            Assert.True(p2.DistanceTo(new GeoPoint2(110, 10)) < 1e-6, "Corner 2 was " + p2);
        }

        // #31: DELCONSTRAINT erases dimensional constraint dimension inside c.Apply so Undo restores it
        [Fact]
        public void DelConstraint_OnFreshDrawingWithDimConstraint_UndoRestoresDimension()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(line);
            CadDocument setup = CadDocument.From(db, "delcon.dxf");
            Start(setup, "DCLINEAR", P(0, 0), P(10, 0), P(5, 5), Enter);
            Assert.Single(setup.ModelSpace.Block.OfType<DxfDimension>());

            // Re-open as a fresh document (no undo states yet) to test EnsureStart snapshot order.
            CadDocument fresh = CadDocument.From(setup.Database, "delcon-fresh.dxf");
            string lineHandle = fresh.ModelSpace.Block.OfType<DxfLine>().Single().Handle;
            Assert.Single(fresh.ModelSpace.Block.OfType<DxfDimension>());

            Start(fresh, "DELCONSTRAINT", new[] { lineHandle }, Enter);
            Assert.Empty(fresh.ModelSpace.Block.OfType<DxfDimension>());

            Assert.True(fresh.Undo());
            Assert.Single(fresh.ModelSpace.Block.OfType<DxfDimension>());
        }

        // #32: ADDSELECTED on a fresh drawing does not pollute the initial undo snapshot with source's Clayer/Cecolor
        [Fact]
        public void AddSelected_OnFreshDrawing_UndoRestoresOriginalClayerAndCecolor()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS" });
            var sample = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))
            {
                Layer = "WALLS",
                ColorIndex = 1,
            };
            db.ModelSpace.AppendEntity(sample);
            db.Clayer = "0";
            db.Cecolor = DxfColor.ByLayer;

            CadDocument doc = CadDocument.From(db, "addselected-undo.dxf");
            Start(doc, "ADDSELECTED", new[] { sample.Handle }, P(0, 10), P(20, 10), Enter);

            Assert.Equal("0", doc.Database.Clayer);
            Assert.Equal(DxfColorMethod.ByLayer, doc.Database.Cecolor.ColorMethod);
            Assert.Equal(2, doc.ModelSpace.Block.OfType<DxfLine>().Count());

            Assert.True(doc.Undo());
            Assert.Single(doc.ModelSpace.Block.OfType<DxfLine>());
            Assert.Equal("0", doc.Database.Clayer);
            Assert.Equal(DxfColorMethod.ByLayer, doc.Database.Cecolor.ColorMethod);
        }

        // #33: GCFIX Object on an Arc fixes the arc as one object (audit62 H5) without an over-constrained error
        [Fact]
        public void GcFix_ObjectOnArc_SucceedsWithoutOverConstrainedError()
        {
            var db = new DxfDatabase("AC1027");
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI / 2.0);
            db.ModelSpace.AppendEntity(arc);
            CadDocument doc = CadDocument.From(db, "gcfix-arc.dxf");

            CadCommandSession session = Start(doc, "GCFIX", "Object", P(10, 0));

            Assert.DoesNotContain(session.History, line => line.Contains("over-constrain"));
            Assert.Single(CadConstraintStore.Read(doc.Database, doc.ModelSpace.Block, doc.FindEntity).Geometric);
        }

        // #42: -LAYER PStyle ? when PlotStyleNameDictionary is null does not throw NullReferenceException
        [Fact]
        public void Layer_PStyleQuestionMark_WhenPlotStyleNameDictionaryIsNull_DoesNotThrow()
        {
            var raw = new DxfDatabase("AC1027");
            raw.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            raw.NamedObjectsDictionary.Remove("ACAD_PLOTSTYLENAME");
            DxfDatabase db = DxfDatabase.Parse(raw.ToText());
            Assert.Null(db.PlotStyleNameDictionary);
            CadDocument doc = CadDocument.From(db, "layer-pstyle-null.dxf");

            CadCommandSession session = Start(doc, "-LAYER", "PStyle", "?");

            Assert.True(session.IsRunning);
            Assert.Equal("Enter Plot Style Name or [?] <Normal>:", session.PromptText);
            Assert.Contains("Plot Style Names:", session.History);
            // Enter at the name goes back to the options (AutoCAD 2021), and Enter there ends -LAYER.
            Run(session, Enter, Enter);
            Assert.False(session.IsRunning);
        }
    }
}
