using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public class Audit18RestTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);

        private sealed class AlwaysRefuseGate : ICadEditGate
        {
            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string refusal)
            {
                refusal = "Blocked by test gate.";
                return false;
            }
        }

        private static CadSpace FirstPaperSpace(CadDocument doc) => doc.Spaces.First(s => !s.IsModel);

        private static DxfDatabase MakeStbDatabase(string extraStyle = "Heavy")
        {
            var raw = new DxfDatabase("AC1027");
            raw.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            raw.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            string text = raw.ToText().Replace("\r\n", "\n");
            string dictionary = raw.PlotStyleNameDictionary.Handle;
            string normal = "  3\nNormal\n350\n" + raw.PlotStyleNameDictionary.GetAt("Normal").Handle + "\n";
            text = text.Replace(normal, normal + "  3\n" + extraStyle + "\n350\nFF01\n");
            int end = text.LastIndexOf("  0\nENDSEC\n", StringComparison.Ordinal);
            text = text.Insert(
                end,
                "  0\nACDBPLACEHOLDER\n  5\nFF01\n102\n{ACAD_REACTORS\n330\n"
                    + dictionary
                    + "\n102\n}\n330\n"
                    + dictionary
                    + "\n"
            );
            return DxfDatabase.Parse(text);
        }

        // #11: CadArrays.Edit must refuse an associative array on a locked layer.
        [Fact]
        public void Row11_ArrayEdit_RefusesArrayOnLockedLayer()
        {
            CadDocument doc = Blank();
            doc.ApplyEdit("LAYER", null, s =>
            {
                s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED" });
                s.Database.Clayer = "LOCKED";
            });
            CadCommandSession session = Session(doc);
            Run(session, "LINE", "0,0", "10,0", Enter);
            string lineHandle = All<DxfLine>(doc.ModelSpace).Single().Handle;
            Run(session, "ARRAYRECT", new[] { lineHandle }, Enter, "AS", "Y", "X");
            DxfBlockReference arrayInsert = All<DxfBlockReference>(doc.ModelSpace).Single();
            Assert.Equal("LOCKED", arrayInsert.Layer);
            int colsBefore = CadArrays.TryRead(doc, arrayInsert.Handle).Columns;

            Assert.True(CadLayerEditor.SetLocked(doc, "LOCKED", true).Succeeded);

            CadEditResult result = CadArrays.Edit(doc, arrayInsert.Handle, a => a.Columns = colsBefore + 3);
            Assert.False(result.Succeeded);
            Assert.Contains("locked", result.Message, StringComparison.OrdinalIgnoreCase);

            CadAssocArray after = CadArrays.TryRead(doc, arrayInsert.Handle);
            Assert.Equal(colsBefore, after.Columns);
        }

        // #15: CadFind.ReplaceAll must skip locked DxfAttributeReference on an unlocked INSERT.
        [Fact]
        public void Row15_FindReplace_SkipsLockedAttributeOnUnlockedInsert()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            var block = new DxfBlockTableRecord { Name = "TAGBLK" };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "CODE",
                    TextString = "OLD",
                    Position = GeoPoint3.Origin,
                    Height = 2.5,
                    Layer = "LOCKED",
                }
            );
            var insert = new DxfBlockReference(GeoPoint3.Origin, block) { Layer = "0" };
            db.ModelSpace.AppendEntity(insert);
            var att = new DxfAttributeReference
            {
                Tag = "CODE",
                TextString = "OLD",
                Position = GeoPoint3.Origin,
                Height = 2.5,
                Layer = "LOCKED",
            };
            insert.AttributeCollection.AppendAttribute(att);

            CadDocument doc = CadDocument.From(db, "row15.dxf");
            IReadOnlyList<CadFindResult> found = CadFind.Find(
                doc,
                "OLD",
                new CadFindOptions(),
                CadFindScope.EntireDrawing
            );
            Assert.Single(found);

            CadEditResult replaced = CadFind.ReplaceAll(doc, found, "OLD", "NEW", new CadFindOptions());
            Assert.False(replaced.Succeeded);
            Assert.Contains("locked", replaced.Message, StringComparison.OrdinalIgnoreCase);

            DxfBlockReference afterInsert = All<DxfBlockReference>(doc.ModelSpace).Single();
            Assert.Equal("OLD", afterInsert.AttributeCollection[0].TextString);
        }

        // #36: CadCalcSnap.SnapAt and CadCalcSnap.Snap respect rotated UCS and VP-frozen layers.
        [Fact]
        public void Row36_CalcSnap_RespectsRotatedUcsAndViewportFrozenLayers()
        {
            var db = new DxfDatabase("AC1027");
            var circle = new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 10.0);
            db.ModelSpace.AppendEntity(circle);
            CadDocument doc = CadDocument.From(db, "row36.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tol;
            Run(session, "UCS", "Z", "45");

            GeoPoint2 expectedQuad = new GeoPoint2(10.0 * Math.Cos(Math.PI / 4.0), 10.0 * Math.Sin(Math.PI / 4.0));
            GeoPoint2? fromSnapAt = CadCalcSnap.SnapAt(session, CadSnapModes.Quadrant, new GeoPoint2(7.07, 7.07), null);
            Assert.True(fromSnapAt.HasValue, "Expected SnapAt to find rotated UCS quadrant.");
            Assert.True(
                fromSnapAt.Value.IsEqualTo(expectedQuad, new Tolerance(1e-3, 1e-3)),
                "Expected UCS quadrant " + expectedQuad + ", got " + fromSnapAt.Value
            );

            GeoPoint2? fromSnap = CadCalcSnap.Snap(
                session,
                CadSnapKind.Quadrant,
                circle.Handle,
                new GeoPoint2(7.07, 7.07),
                null
            );
            Assert.True(fromSnap.HasValue, "Expected Snap to find rotated UCS quadrant.");
            Assert.True(
                fromSnap.Value.IsEqualTo(expectedQuad, new Tolerance(1e-3, 1e-3)),
                "Expected UCS quadrant " + expectedQuad + ", got " + fromSnap.Value
            );

            // VP-frozen layer check in an active layout viewport.
            var db2 = new DxfDatabase("AC1027");
            db2.LayerTable.Add(new DxfLayerTableRecord { Name = "HID" });
            var hiddenLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "HID" };
            var visibleLine = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)) { Layer = "0" };
            db2.ModelSpace.AppendEntity(hiddenLine);
            db2.ModelSpace.AppendEntity(visibleLine);

            CadDocument doc2 = CadDocument.From(db2, "row36b.dxf");
            CadSpace layout = FirstPaperSpace(doc2);
            doc2.ShowSpace(layout);
            string vpHandle = null;
            doc2.ApplyEdit("VPORTS", null, s =>
            {
                var vp = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(50, 50, 0),
                    Width = 100,
                    Height = 100,
                    ViewCenter = new GeoPoint2(5, 2.5),
                    ViewHeight = 20,
                    On = true,
                };
                s.Append(layout, vp);
                vp.FreezeLayersInViewport(new[] { s.Database.LayerTable["HID"] });
                vpHandle = vp.Handle;
            });
            doc2.EnterViewport(vpHandle);
            CadCommandSession session2 = Session(doc2);
            session2.Tolerance = Tol;

            GeoPoint2? hiddenSnap = CadCalcSnap.SnapAt(session2, CadSnapModes.Endpoint, new GeoPoint2(0, 0), null);
            Assert.Null(hiddenSnap);

            GeoPoint2? visibleSnap = CadCalcSnap.SnapAt(session2, CadSnapModes.Endpoint, new GeoPoint2(0, 5), null);
            Assert.True(visibleSnap.HasValue);
            Assert.True(visibleSnap.Value.IsEqualTo(new GeoPoint2(0, 5), Tol));
        }

        // #42: CadQuickMeasure.Inside and CadSelectSimilar ignore VP-frozen layers.
        [Fact]
        public void Row42_QuickMeasureAndSelectSimilar_IgnoreViewportFrozenLayers()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "HID" });
            var hiddenCircle = new DxfCircle(new GeoPoint3(50, 50, 0), GeoVector3.ZAxis, 20.0) { Layer = "HID" };
            var hiddenLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "HID" };
            var visibleLine = new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)) { Layer = "0" };
            db.ModelSpace.AppendEntity(hiddenCircle);
            db.ModelSpace.AppendEntity(hiddenLine);
            db.ModelSpace.AppendEntity(visibleLine);

            CadDocument doc = CadDocument.From(db, "row42.dxf");
            CadSpace layout = FirstPaperSpace(doc);
            doc.ShowSpace(layout);
            string vpHandle = null;
            doc.ApplyEdit("VPORTS", null, s =>
            {
                var vp = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(50, 50, 0),
                    Width = 100,
                    Height = 100,
                    ViewCenter = new GeoPoint2(50, 50),
                    ViewHeight = 100,
                    On = true,
                };
                s.Append(layout, vp);
                vp.FreezeLayersInViewport(new[] { s.Database.LayerTable["HID"] });
                vpHandle = vp.Handle;
            });
            doc.EnterViewport(vpHandle);

            // Quick Measure inside the VP-frozen circle must report nothing.
            CadQuickMeasure.Reading reading = CadQuickMeasure.Read(doc, new GeoPoint2(50, 50), 0.5, a =>
                a.ToString(CultureInfo.InvariantCulture)
            );
            Assert.Empty(reading.Report);

            // SelectSimilar (mode 0: type only) must skip the VP-frozen line.
            IReadOnlyList<string> similar = CadSelectSimilar.Find(
                doc,
                doc.WorkingSpace,
                new[] { visibleLine.Handle },
                0
            );
            Assert.Single(similar);
            Assert.Equal(visibleLine.Handle, similar[0]);
        }

        // #48: CadPropertyEditor.SetPoint must roll back partial X edit when Y is refused.
        [Fact]
        public void Row48_PropertyEditorSetPoint_CancelsPartialXEditWhenYRefused()
        {
            var db = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(10, 20, 0), GeoVector3.ZAxis, 5.0);
            db.ModelSpace.AppendEntity(circle);
            CadDocument doc = CadDocument.From(db, "row48.dxf");

            CadEditResult result = CadPropertyEditor.SetPoint(
                doc,
                new[] { circle.Handle },
                "Center X",
                new GeoPoint2(100.0, double.NaN)
            );

            Assert.False(result.Succeeded);
            Assert.False(doc.CanUndo);
            DxfCircle after = All<DxfCircle>(doc.ModelSpace).Single();
            Assert.True(after.Center.IsEqualTo(new GeoPoint3(10, 20, 0), Tol));
        }

        // #49: CadPropertyEditor must guard scale division overflow and zero Viewport ViewHeight.
        [Fact]
        public void Row49_PropertyEditor_GuardsScaleOverflowAndZeroViewportViewHeight()
        {
            // 1) Viewport with ViewHeight = 0 (from DXF group 45 = 0): setting Width must not write Infinity into CustomScale/ViewHeight.
            var dbVp = new DxfDatabase("AC1027");
            CadDocument docVp0 = CadDocument.From(dbVp, "row49vp.dxf");
            CadSpace layout0 = FirstPaperSpace(docVp0);
            string vpHandle = null;
            docVp0.ApplyEdit("VPORTS", null, s =>
            {
                var vp = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(50, 50, 0),
                    Width = 100,
                    Height = 100,
                    ViewHeight = 123.45,
                };
                s.Append(layout0, vp);
                vpHandle = vp.Handle;
            });
            string vpDxf = docVp0.Database.ToText().Replace("\r\n", "\n").Replace(" 45\n123.45\n", " 45\n0.0\n");
            CadDocument docVp = CadDocument.From(DxfDatabase.Parse(vpDxf), "row49vp.dxf");
            var vpBefore = (DxfViewport)docVp.FindEntity(vpHandle);
            Assert.Equal(0.0, vpBefore.ViewHeight, 6);

            CadEditResult vpRes = CadPropertyEditor.Set(docVp, new[] { vpHandle }, "Width", "200");
            Assert.True(vpRes.Succeeded, vpRes.Message);
            var vpAfter = (DxfViewport)docVp.FindEntity(vpHandle);
            Assert.Equal(200.0, vpAfter.Width, 6);
            Assert.False(double.IsInfinity(vpAfter.ViewHeight) || double.IsNaN(vpAfter.ViewHeight));

            // 2) Ellipse Major radius overflow: MajorRadius = 1e-100, setting Major radius = 1e250 overflows v/MajorRadius.
            var dbEl = new DxfDatabase("AC1027");
            var ellipse = new DxfEllipse(
                GeoPoint3.Origin,
                GeoVector3.ZAxis,
                new GeoVector3(1e-100, 0, 0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            dbEl.ModelSpace.AppendEntity(ellipse);
            CadDocument docEl = CadDocument.From(dbEl, "row49el.dxf");
            CadEditResult elRes = CadPropertyEditor.Set(docEl, new[] { ellipse.Handle }, "Major radius", "1e250");
            Assert.False(elRes.Succeeded);
            Assert.True(elRes.Refused);

            // 3) Annotative Paper text height overflow at scale 1:100.
            var dbTxt = new DxfDatabase("AC1027");
            CadAnnotationScale.EnsureList(dbTxt);
            DxfObjectContextCollection scales = dbTxt.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );
            DxfAnnotationScale scale100 = scales.OfType<DxfAnnotationScale>().First(s => s.Name == "1:100");
            dbTxt.Cannoscale = scale100.Name;
            var text = new DxfDBText
            {
                Position = GeoPoint3.Origin,
                Height = 250.0,
                TextString = "A",
            };
            dbTxt.ModelSpace.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;
            text.AddContext(scale100);
            CadDocument docTxt = CadDocument.From(dbTxt, "row49txt.dxf");
            CadEditResult txtRes = CadPropertyEditor.Set(docTxt, new[] { text.Handle }, "Paper text height", "1e307");
            Assert.False(txtRes.Succeeded);
            Assert.False(double.IsInfinity(All<DxfDBText>(docTxt.ModelSpace).Single().Height));

            // 4) Table width overflow.
            var dbTbl = new DxfDatabase("AC1027");
            var tbl = new DxfTable(GeoPoint3.Origin, 1, 1, 10.0, 1e-100);
            dbTbl.ModelSpace.AppendEntity(tbl);
            CadDocument docTbl = CadDocument.From(dbTbl, "row49tbl.dxf");
            CadEditResult tblRes = CadPropertyEditor.Set(docTbl, new[] { tbl.Handle }, "Table width", "1e250");
            Assert.False(tblRes.Succeeded);
            Assert.True(tblRes.Refused);
        }

        // #50: Deleting or editing nested filter ["Parent", "Sub"] must not drop root legacy filter "Sub".
        [Fact]
        public void Row50_LayerFilters_DeleteAndEditNestedFilter_KeepsRootLegacyFilterOfSameName()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.CreateExtensionDictionary();
            db.LayerTable.ExtensionDictionary.SetAt("ACAD_LAYERFILTERS", new DxfDBDictionary());
            var legacyDict = (DxfDBDictionary)db.LayerTable.ExtensionDictionary.GetAt("ACAD_LAYERFILTERS");
            legacyDict.SetAt("Sub", new DxfXrecord());
            legacyDict.GetAt("Sub").XData = new[]
            {
                new DxfTypedValue(1001, "ACAD"),
                new DxfTypedValue(1000, "( NAME== \"A*\" )"),
            };
            CadDocument doc = CadDocument.From(db, "row50.dxf");

            Assert.True(CadLayerFilters.AddGroup(doc, null, "Parent", null).Succeeded);
            Assert.True(CadLayerFilters.AddProperty(doc, new[] { "Parent" }, "Sub", "NAME==\"B*\"").Succeeded);

            // Editing nested ["Parent", "Sub"] must keep root legacy "Sub".
            Assert.True(CadLayerFilters.SetExpression(doc, new[] { "Parent", "Sub" }, "NAME==\"C*\"").Succeeded);
            IReadOnlyList<CadLayerFilter> afterEdit = CadLayerFilters.Read(doc.Database);
            Assert.Contains(afterEdit, f => f.Name == "Sub");

            // Deleting nested ["Parent", "Sub"] must still keep root legacy "Sub".
            Assert.True(CadLayerFilters.Delete(doc, new[] { "Parent", "Sub" }).Succeeded);
            IReadOnlyList<CadLayerFilter> afterDelete = CadLayerFilters.Read(doc.Database);
            Assert.Contains(afterDelete, f => f.Name == "Sub");
        }

        // #54: CadFind empty replace must not add undo/dirty; formula cells must be skipped.
        [Fact]
        public void Row54_Find_EmptyReplaceDoesNotDirty_SkipsFormulaCells()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "row54.dxf");
            Assert.False(doc.IsModified);
            Assert.False(doc.CanUndo);

            CadEditResult emptyReplace = CadFind.ReplaceAll(doc, Array.Empty<CadFindResult>(), "A", "B", null);
            Assert.True(emptyReplace.Succeeded);
            Assert.False(doc.IsModified);
            Assert.False(doc.CanUndo);

            // Formula cell in table must not be overwritten into static text by CadFind.ReplaceAll.
            var tbl = new DxfTable(GeoPoint3.Origin, 2, 1, 10.0, 20.0);
            tbl.SetTextString(0, 0, "10");
            doc.ApplyEdit("TABLE", null, s => s.Append(doc.ModelSpace, tbl));
            Assert.True(CadTableEditor.InsertFormula(doc, tbl.Handle, 1, 0, "=A1*2").Succeeded);
            DxfTable tableNow = All<DxfTable>(doc.ModelSpace).Single();
            Assert.Equal("=A1*2", tableNow.GetFormula(1, 0, 0));
            Assert.Equal("20", tableNow.TextString(1, 0));

            IReadOnlyList<CadFindResult> matches = CadFind.Find(
                doc,
                "20",
                new CadFindOptions(),
                CadFindScope.EntireDrawing
            );
            CadFind.ReplaceAll(doc, matches, "20", "99", new CadFindOptions());
            DxfTable tableAfter = All<DxfTable>(doc.ModelSpace).Single();
            Assert.Equal("=A1*2", tableAfter.GetFormula(1, 0, 0));
            Assert.Equal("20", tableAfter.TextString(1, 0));
        }

        // #55: CadLayerEditor.Translate must not log when EditGate refuses, and must not leave Clayer on frozen "0".
        [Fact]
        public void Row55_LayerTranslate_NoLogOnRefusedEdit_AndDoesNotLeaveClayerOnFrozenZero()
        {
            // Part 1: EditGate refusal must not populate log with fake success lines.
            var db1 = new DxfDatabase("AC1027");
            db1.LayerTable.Add(new DxfLayerTableRecord { Name = "OLD" });
            db1.LayerTable.Add(new DxfLayerTableRecord { Name = "NEW" });
            db1.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0)) { Layer = "OLD" });
            CadDocument doc1 = CadDocument.From(db1, "row55a.dxf");
            doc1.EditGate = new AlwaysRefuseGate();

            var log = new List<string>();
            CadEditResult refused = CadLayerEditor.Translate(
                doc1,
                new[] { new CadLayerMapping("OLD", CadTranslateLayer.Of(db1.LayerTable["NEW"], db1)) },
                new CadLayerTranslatorSettings(),
                log
            );
            Assert.False(refused.Succeeded);
            Assert.Empty(log);

            // Part 2: Current layer OLD translated to frozen NEW when layer "0" is also frozen must not leave Clayer frozen.
            var db2 = new DxfDatabase("AC1027");
            db2.LayerTable.Add(new DxfLayerTableRecord { Name = "OLD" });
            db2.LayerTable.Add(new DxfLayerTableRecord { Name = "NEW", IsFrozen = true });
            db2.Clayer = "OLD";
            db2.LayerTable["0"].IsFrozen = true;
            CadDocument doc2 = CadDocument.From(db2, "row55b.dxf");

            CadEditResult ok = CadLayerEditor.Translate(
                doc2,
                new[] { new CadLayerMapping("OLD", CadTranslateLayer.Of(db2.LayerTable["NEW"], db2)) },
                new CadLayerTranslatorSettings(),
                null
            );
            Assert.True(ok.Succeeded);
            Assert.False(doc2.Database.LayerTable[doc2.Database.Clayer].IsFrozen);
        }

        // #71: RestoreAsOverrides restores VP plot style in STB drawings, and CadLayerStateEdit handles STB/CTB plot style.
        [Fact]
        public void Row71_LayerStates_RestoreAsOverridesAppliesPlotStyle_AndLayerStateEditHandlesPlotStyle()
        {
            DxfDatabase db = MakeStbDatabase("Heavy");
            db.LayerTable["WALL"].PlotStyleName = "Heavy";
            CadLayerStates.Save(db, "S1", string.Empty, CadLayerStates.All);
            db.LayerTable["WALL"].PlotStyleName = "Normal";

            CadDocument doc = CadDocument.From(db, "row71.dxf");
            CadSpace layout = FirstPaperSpace(doc);
            string vpHandle = null;
            doc.ApplyEdit("VPORTS", null, s =>
            {
                var vp = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(50, 50, 0),
                    Width = 100,
                    Height = 100,
                    ViewHeight = 100,
                    On = true,
                };
                s.Append(layout, vp);
                vpHandle = vp.Handle;
            });

            var vpEntity = (DxfViewport)doc.FindEntity(vpHandle);
            List<string> changed = CadLayerStates.RestoreAsOverrides(doc.Database, "S1", vpEntity, false);
            Assert.Contains("WALL", changed);
            DxfLayerViewportProperties vpProps = doc.Database.LayerTable["WALL"].GetViewportOverrides(vpEntity);
            Assert.True(vpProps.IsPlotStyleOverridden);
            Assert.Equal("Heavy", vpProps.PlotStyleName);

            // Part 2a: CadLayerStateEdit.Add in STB drawing must keep record.PlotStyleName, not "Color_<index>".
            var extra = new DxfLayerTableRecord { Name = "EXTRA" };
            doc.Database.LayerTable.Add(extra);
            extra.PlotStyleName = "Heavy";
            DxfXrecord stateRecord = CadLayerStates.Find(doc.Database, "S1");
            CadLayerStateEdit edit = CadLayerStateEdit.Read(doc.Database, "S1", stateRecord);
            CadLayerStateLayer added = edit.Add("EXTRA");
            Assert.NotNull(added);
            List<DxfTypedValue> written = edit.Data(stateRecord);
            List<DxfTypedValue> extraGroups = CadLayerStates
                .Layers(doc.Database, written)
                .Single(p => string.Equals(p.Key, "EXTRA", StringComparison.OrdinalIgnoreCase))
                .Value;
            Assert.Contains(extraGroups, g => g.TypeCode == 1 && g.Value == "Heavy");

            // Part 2b: In CTB drawing, editing a layer's color in CadLayerStateEdit must update "Color_<index>".
            var ctb = new DxfDatabase("AC1027");
            ctb.LayerTable.Add(
                new DxfLayerTableRecord { Name = "A", Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1) }
            );
            CadLayerStates.Save(ctb, "C1", string.Empty, CadLayerStates.All);
            DxfXrecord ctbRec = CadLayerStates.Find(ctb, "C1");
            CadLayerStateEdit ctbEdit = CadLayerStateEdit.Read(ctb, "C1", ctbRec);
            ctbEdit.Layers.Single(l => l.Name == "A").Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3);
            List<DxfTypedValue> ctbData = ctbEdit.Data(ctbRec);
            List<DxfTypedValue> aGroups = CadLayerStates
                .Layers(ctb, ctbData)
                .Single(p => string.Equals(p.Key, "A", StringComparison.OrdinalIgnoreCase))
                .Value;
            Assert.Contains(aGroups, g => g.TypeCode == 1 && g.Value == "Color_3");
        }

        // #72: CadDesignCenter must exclude "Model" from Layouts and roll back BringNeeded on CopyDimStyle failure.
        [Fact]
        public void Row72_DesignCenter_ExcludesModelLayout_AndRollsBackDimStyleHelpersOnRefusal()
        {
            var srcDb = new DxfDatabase("AC1027");
            var styleRec = new DxfTextStyleTableRecord { Name = "DIM_ONLY_STYLE" };
            srcDb.TextStyleTable.Add(styleRec);
            var dimStyle = new DxfDimStyleTableRecord { Name = "SPECIAL$0", Dimtxsty = styleRec };
            srcDb.DimStyleTable.Add(dimStyle);
            CadDocument srcDoc = CadDocument.From(srcDb, "src.dxf");
            CadDesignCenterDrawing from = CadDesignCenterDrawing.Of(srcDoc, "src.dxf");

            // Part 1: "Model" must not be imported as a paper layout.
            CadDocument doc1 = Blank();
            int layoutsBefore = doc1.Database.Layouts.Count;
            CadDesignCenterResult layoutRes = CadDesignCenter.Add(
                doc1,
                from,
                CadDesignCenterKind.Layouts,
                new[] { "Model" }
            );
            Assert.Empty(layoutRes.Added);
            Assert.Equal(layoutsBefore, doc1.Database.Layouts.Count);

            // Part 2: If CopyDimStyle fails (CadDimStyleEditor.Add refuses "$" name after BringNeeded copied text style), text style must roll back.
            CadDocument doc2 = Blank();
            CadDesignCenterResult dimRes = CadDesignCenter.Add(
                doc2,
                from,
                CadDesignCenterKind.Dimstyles,
                new[] { "SPECIAL$0" }
            );
            Assert.Empty(dimRes.Added);
            Assert.False(doc2.Database.TextStyleTable.Has("DIM_ONLY_STYLE"));
        }

        // #84: CadFilterLine.ColorWords(-1) must not throw IndexOutOfRangeException.
        [Fact]
        public void Row84_FilterLineColorWords_NegativeIndexDoesNotThrow()
        {
            Assert.Equal("-1", CadFilterLine.ColorWords(-1));
            Assert.Equal("0 - By Block", CadFilterLine.ColorWords(0));
            Assert.Equal("1 - Red", CadFilterLine.ColorWords(1));
            Assert.Equal("7 - White", CadFilterLine.ColorWords(7));
            Assert.Equal("8", CadFilterLine.ColorWords(8));
            Assert.Equal("256 - By Layer", CadFilterLine.ColorWords(256));
        }

        // #86: CadQuickSelect deduplicates current handles and compares string properties as text.
        [Fact]
        public void Row86_QuickSelect_DeduplicatesCurrentHandles_AndComparesStringPropertiesAsText()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(GeoPoint3.Origin, new GeoPoint3(10, 0, 0)) { Layer = "0" };
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "row86.dxf");

            var qsDup = new CadQuickSelect(doc, null, new[] { line.Handle, line.Handle });
            Assert.Equal(1, qsDup.Count);
            Assert.Single(qsDup.Match("Line", null, CadQuickSelectOperator.SelectAll, null, true, Tol));

            var qs = new CadQuickSelect(doc);
            IReadOnlyList<string> badLayer = qs.Match(
                "Line",
                "Layer",
                CadQuickSelectOperator.EqualTo,
                "0.0",
                true,
                Tol
            );
            Assert.Empty(badLayer);
            Assert.Single(qs.Match("Line", "Layer", CadQuickSelectOperator.EqualTo, "0", true, Tol));
        }

        // #87: CadClipboardData.ToFormat must sanitize CR/LF in header metadata fields.
        [Fact]
        public void Row87_ClipboardFormat_SanitizesNewlinesInHeaderFields()
        {
            const string payload = "  0\nSECTION\n  2\nENTITIES\n  0\nENDSEC\n  0\nEOF\n";
            var data = new CadClipboardData(payload, "txt", "src\n\nbad", "a\n\nb", "Model\r\nExtra", 1);
            string formatted = data.ToFormat();
            CadClipboardData read = CadClipboardData.FromFormat(formatted, "txt");
            Assert.NotNull(read);
            Assert.Equal(payload, read.Drawing);
        }

        // #92: Null names must not throw ArgumentNullException in LayerWalk, DesignCenter, and LayerStates.
        [Fact]
        public void Row92_NullNames_DoNotThrowInLayerWalkDesignCenterAndLayerStates()
        {
            var db = new DxfDatabase("AC1027");
            CadDocument doc = CadDocument.From(db, "row92.dxf");

            // CadLayerWalkRequest.Walk and Purge with null entry.
            CadCommandSession session = Session(doc);
            CadLayerWalkRequest captured = null;
            session.UiRequested += (s, e) =>
            {
                if (e.Name == "LAYWALK" && e.Payload is CadLayerWalkRequest req)
                {
                    captured = req;
                    req.Walk(new string[] { null, "0" });
                    req.Purge(new string[] { null });
                    req.Restore();
                    e.Handled = true;
                }
            };
            session.Feed("LAYWALK");
            Assert.NotNull(captured);

            // CadDesignCenter.Add with null entry.
            CadDocument srcDoc = Blank();
            CadDesignCenterDrawing from = CadDesignCenterDrawing.Of(srcDoc, "src.dxf");
            CadDesignCenterResult dc = CadDesignCenter.Add(
                doc,
                from,
                CadDesignCenterKind.Layers,
                new string[] { null }
            );
            Assert.Empty(dc.Added);

            // CadLayerStates.LinetypeOf with empty group 6 value.
            var groups = new List<DxfTypedValue> { new DxfTypedValue(6, string.Empty) };
            Assert.Null(CadLayerStates.LinetypeOf(db, groups));
        }

        // #93: CadLayerFilters renaming nested filter to dynamic filter name must be allowed.
        [Fact]
        public void Row93_LayerFilters_NestedDynamicNameRename()
        {
            CadDocument doc = Blank();
            Assert.True(CadLayerFilters.AddGroup(doc, null, "Parent", null).Succeeded);
            Assert.True(CadLayerFilters.AddGroup(doc, new[] { "Parent" }, "Child", null).Succeeded);
            CadEditResult renamed = CadLayerFilters.Rename(doc, new[] { "Parent", "Child" }, "All Used Layers");
            Assert.True(renamed.Succeeded, renamed.Message);
        }

        // #94: CadMlineEdit.Cross and Cut must not throw on a malformed 0-element MLINE.
        [Fact]
        public void Row94_MlineEdit_ZeroElementMlineDoesNotThrowInCrossOrCut()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            Run(session, "MLINE", "0,0", "100,0", Enter);
            Run(session, "MLINE", "50,-50", "50,50", Enter);
            string text = doc.Database.ToText().Replace("\r\n", "\n");
            // Corrupt both MLINESTYLE element count (71 = 2 -> 0) and MLINE element count (73 = 2 -> 0).
            string[] lines = text.Split('\n');
            var rebuilt = new List<string>(lines.Length);
            bool inMline = false;
            bool inStyle = false;
            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                string val = lines[i + 1];
                if (code == "0")
                {
                    inMline = val.Trim() == "MLINE";
                    inStyle = val.Trim() == "MLINESTYLE";
                }

                if (inStyle && code == "71")
                {
                    rebuilt.Add(lines[i]);
                    rebuilt.Add("0");
                    continue;
                }

                if (inStyle && (code == "49" || code == "62" || code == "6"))
                {
                    continue;
                }

                if (inMline && code == "73")
                {
                    rebuilt.Add(lines[i]);
                    rebuilt.Add("0");
                    continue;
                }

                if (inMline && (code == "74" || code == "41" || code == "75" || code == "42"))
                {
                    continue;
                }

                rebuilt.Add(lines[i]);
                rebuilt.Add(val);
            }

            DxfDatabase malformed = DxfDatabase.Parse(string.Join("\n", rebuilt) + "\n");
            List<DxfUnknownEntity> mlines = malformed.ModelSpace.OfType<DxfUnknownEntity>().ToList();
            Assert.Equal(2, mlines.Count);
            var b1 = new DxfMlineBuilder(mlines[0]);
            var b2 = new DxfMlineBuilder(mlines[1]);

            CadMlineEdit.Cross(
                b1,
                0,
                new GeoPoint3(50, 0, 0),
                b2,
                0,
                new GeoPoint3(50, 0, 0),
                CadMlineEdit.Joint.Open,
                out bool selfInt
            );
            Assert.False(selfInt);

            CadMlineEdit.Cut(b1, 0, 0, false, new GeoPoint3(20, 0, 0), 0, new GeoPoint3(80, 0, 0), false);
        }

        // #95: CadLayerEditor.Showing must not mutate Shown when SetShown is refused (failed group).
        [Fact]
        public void Row95_LayerWalk_RefusedSetShownDoesNotMutateSelected()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALL" });
            CadDocument doc = CadDocument.From(db, "row95.dxf");
            var showing = new CadLayerShowing(doc, "LAYWALK");

            // Simulate a failed edit in an open group so SetShown is refused.
            doc.BeginGroup("LAYWALK");
            doc.ApplyEdit("FAIL", null, s => throw new InvalidOperationException("boom"));
            CadEditResult showRes = showing.Show(new[] { "WALL" });
            Assert.False(showRes.Succeeded);
            Assert.Empty(showing.Shown);
            doc.CancelGroup();

            // Also verify Back() keeps Shown intact when refused.
            Assert.True(showing.Show(new[] { "WALL" }).Succeeded);
            Assert.Single(showing.Shown);
            doc.BeginGroup("LAYWALK");
            doc.ApplyEdit("FAIL", null, s => throw new InvalidOperationException("boom"));
            CadEditResult backRes = showing.Back();
            Assert.False(backRes.Succeeded);
            Assert.Single(showing.Shown);
            doc.CancelGroup();
        }

        // #99: CadPropertyEditor rejects standalone '\r' in Hatch Pattern name and block attribute value.
        [Fact]
        public void Row99_PropertyEditor_RejectsCarriageReturnInHatchPatternAndAttribute()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "TAG",
                    TextString = "OK",
                    Position = GeoPoint3.Origin,
                    Height = 2.5,
                }
            );
            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(insert);
            insert.AttributeCollection.AppendAttribute(
                new DxfAttributeReference
                {
                    Tag = "TAG",
                    TextString = "OK",
                    Position = GeoPoint3.Origin,
                    Height = 2.5,
                }
            );
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            db.ModelSpace.AppendEntity(hatch);

            CadDocument doc = CadDocument.From(db, "row99.dxf");
            CadEditResult attrRes = CadPropertyEditor.Set(doc, new[] { insert.Handle }, "TAG", "A\rB");
            Assert.False(attrRes.Succeeded);
            Assert.True(attrRes.Refused, "Expected Refused, got Failed: " + attrRes.Message);
            Assert.Contains("one line", attrRes.Message, StringComparison.OrdinalIgnoreCase);

            CadEditResult hatchRes = CadPropertyEditor.Set(doc, new[] { hatch.Handle }, "Pattern name", "A\rB");
            Assert.False(hatchRes.Succeeded);
            Assert.True(hatchRes.Refused, "Expected Refused, got Failed: " + hatchRes.Message);
            Assert.Contains("one line", hatchRes.Message, StringComparison.OrdinalIgnoreCase);
        }

        // #104 (item 8): CadViewportLayerEditor.SetPlotStyle must match plot style names case-insensitively like CadLayerEditor.
        [Fact]
        public void Row104_ViewportLayerSetPlotStyle_MatchesCaseInsensitively()
        {
            DxfDatabase db = MakeStbDatabase("Heavy");
            CadDocument doc = CadDocument.From(db, "row104.dxf");
            CadSpace layout = FirstPaperSpace(doc);
            string vpHandle = null;
            doc.ApplyEdit("VPORTS", null, s =>
            {
                var vp = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(50, 50, 0),
                    Width = 100,
                    Height = 100,
                    ViewHeight = 100,
                    On = true,
                };
                s.Append(layout, vp);
                vpHandle = vp.Handle;
            });

            CadEditResult res = CadViewportLayerEditor.SetPlotStyle(doc, vpHandle, "WALL", "heavy");
            Assert.True(res.Succeeded, res.Message);
            var vpEntity = (DxfViewport)doc.FindEntity(vpHandle);
            Assert.Equal("Heavy", doc.Database.LayerTable["WALL"].GetViewportOverrides(vpEntity).PlotStyleName);
        }
    }
}
