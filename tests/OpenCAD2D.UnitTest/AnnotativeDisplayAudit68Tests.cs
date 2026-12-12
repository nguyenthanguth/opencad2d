using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Audit68 annotative display parity tests against AutoCAD 2021 (rows 2, 3, 6, 8 and 9):
    /// viewport annotation scale (<c>ASDK_XREC_ANNOTATION_SCALE_INFO</c>), per-layout <c>ANNOALLVISIBLE</c>
    /// (<c>AcadAnnoAV</c>), per-scale context geometry in <see cref="DisplayBuilder"/>, <c>CANNOSCALE</c> in Paper Space
    /// and <c>CANNOSCALEVALUE</c>, and <c>SELECTIONANNODISPLAY</c>.
    /// </summary>
    public class AnnotativeDisplayAudit68Tests
    {
        private static CadDocument MetricDrawing() => CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");

        private static DxfAnnotationScale Scale(CadDocument document, string name) =>
            (DxfAnnotationScale)
                document.Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES").GetContext(name);

        private static string ScaleHandle(DxfDatabase db, string name)
        {
            var list = (DxfDBDictionary)db.NamedObjectsDictionary.GetAt("ACAD_SCALELIST");

            foreach (DxfDBDictionaryEntry entry in list)
            {
                string handle = entry.Value.Handle;
                string[] lines = db.ToText().Replace("\r\n", "\n").Split('\n');
                bool inObj = false;

                for (int i = 0; i + 1 < lines.Length; i += 2)
                {
                    string code = lines[i].Trim();
                    string val = lines[i + 1].Trim();

                    if (code == "0")
                    {
                        inObj = false;
                    }
                    else if (code == "5" && string.Equals(val, handle, StringComparison.OrdinalIgnoreCase))
                    {
                        inObj = true;
                    }
                    else if (inObj && code == "300" && string.Equals(val, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return handle;
                    }
                }
            }

            throw new InvalidOperationException("Scale not found: " + name);
        }

        private static void WriteViewportAnnotationScaleXrecord(DxfDatabase db, DxfViewport viewport, string scaleName)
        {
            if (viewport.ExtensionDictionary == null)
            {
                viewport.CreateExtensionDictionary();
            }

            var xrecord = new DxfXrecord
            {
                Data = new[] { new DxfTypedValue(90, "1"), new DxfTypedValue(340, ScaleHandle(db, scaleName)) },
            };
            viewport.ExtensionDictionary.SetAt("ASDK_XREC_ANNOTATION_SCALE_INFO", xrecord);
        }

        private static string ContextHandleFor(DxfDatabase db, DxfDBObject entity, string scaleName)
        {
            string targetScaleHandle = ScaleHandle(db, scaleName);
            DxfDBDictionary ext = entity.ExtensionDictionary;
            var mgr = (DxfDBDictionary)ext.GetAt("AcDbContextDataManager");
            var scales = (DxfDBDictionary)mgr.GetAt("ACDB_ANNOTATIONSCALES");
            string dxf = db.ToText();

            foreach (DxfDBDictionaryEntry entry in scales)
            {
                string handle = entry.Value.Handle;
                string[] lines = dxf.Replace("\r\n", "\n").Split('\n');
                bool inObj = false;
                string marker = null;

                for (int i = 0; i + 1 < lines.Length; i += 2)
                {
                    string code = lines[i].Trim();
                    string val = lines[i + 1].Trim();

                    if (code == "0")
                    {
                        inObj = false;
                        marker = null;
                    }
                    else if (code == "5" && string.Equals(val, handle, StringComparison.OrdinalIgnoreCase))
                    {
                        inObj = true;
                    }
                    else if (inObj && code == "100")
                    {
                        marker = val;
                    }
                    else if (inObj && code == "340" && marker == "AcDbAnnotScaleObjectContextData")
                    {
                        if (string.Equals(val, targetScaleHandle, StringComparison.OrdinalIgnoreCase))
                        {
                            return handle;
                        }

                        break;
                    }
                }
            }

            return null;
        }

        private static string PatchDxfObjectGroups(
            string dxf,
            string handle,
            string afterMarker,
            params (int code, string value)[] updates
        )
        {
            string[] lines = dxf.Replace("\r\n", "\n").Split('\n');
            var pending = new Dictionary<int, string>();

            foreach ((int code, string value) in updates)
            {
                pending[code] = value;
            }

            bool inObj = false;
            string marker = null;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string codeStr = lines[i].Trim();
                string val = lines[i + 1].Trim();

                if (codeStr == "0")
                {
                    if (inObj)
                    {
                        break;
                    }

                    marker = null;
                }
                else if (codeStr == "5" && string.Equals(val, handle, StringComparison.OrdinalIgnoreCase))
                {
                    inObj = true;
                }
                else if (inObj && codeStr == "100")
                {
                    marker = val;
                }
                else if (
                    inObj
                    && marker == afterMarker
                    && int.TryParse(codeStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c)
                    && pending.TryGetValue(c, out string replacement)
                )
                {
                    lines[i + 1] = replacement;
                    pending.Remove(c);
                }
            }

            Assert.Empty(pending);
            return string.Join("\n", lines);
        }

        [Fact]
        public void Row2_ViewportAnnotationScale_IndependentOfCustomScale_RendersListsDescribesAndEditsWithoutZooming()
        {
            CadDocument document = MetricDrawing();
            DxfDatabase db = document.Database;
            db.Cannoscale = "1:50";

            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "VP_TEST",
                Height = 125.0,
            };
            db.ModelSpace.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;
            text.AddContext(Scale(document, "1:100"));
            db.Cannoscale = "1:100";

            CadSpace layout1 = document.Spaces.Single(s => !s.IsModel);
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 100,
                Height = 100,
            };
            layout1.Block.AppendEntity(vp);
            vp.ViewCenter = new GeoPoint2(0, 0);
            vp.ViewHeight = 100.0 / 0.015; // CustomScale = 0.015 (not in scale list)
            vp.On = true;
            WriteViewportAnnotationScaleXrecord(db, vp, "1:50");

            // DisplayBuilder must render VP4 at its explicit 1:50 annotation scale (height 125), not Model Space 1:100 (250).
            var builder = new DisplayBuilder(db, document);
            builder.Build(db.ModelSpace, true);
            DisplayList2 sheet = builder.Build(layout1.Block, false);
            DisplayViewport2 drawn = sheet.Items.OfType<DisplayViewport2>().Single();
            Assert.Equal(125.0, drawn.Model.Items.OfType<DisplayText2>().Single().Height, 6);

            // LIST must print Annotation Scale: 1:50 (not 1:66.667 / Custom).
            document.CurrentSpace = layout1;
            CadCommandSession session = Session(document);
            Run(session, "LIST", new[] { vp.Handle }, Enter);
            Assert.Contains("                            Annotation Scale: 1:50", session.History);

            // Properties must show Annotation scale = 1:50.
            string propScale = CadProperties
                .Describe(document, layout1, new[] { vp.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == "Annotation scale")
                .Value;
            Assert.Equal("1:50", propScale);

            // Editing Annotation scale in Properties updates ASDK_XREC_ANNOTATION_SCALE_INFO without changing CustomScale,
            // and succeeds even when the viewport display is locked (matching AutoCAD 2021).
            vp.Locked = true;
            CadEditResult edit = CadPropertyEditor.Set(document, new[] { vp.Handle }, "Annotation scale", "1:100");
            Assert.True(edit.Succeeded);
            Assert.Equal(0.015, vp.CustomScale, 9);
            string afterScale = CadProperties
                .Describe(document, layout1, new[] { vp.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == "Annotation scale")
                .Value;
            Assert.Equal("1:100", afterScale);
        }

        [Fact]
        public void Row2_Cannoscale_InViewportMspace_ReadsAndWritesViewportScaleWithoutChangingModelOrCustomScale()
        {
            CadDocument document = MetricDrawing();
            DxfDatabase db = document.Database;
            db.Cannoscale = "1:50";

            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "MS_ONLY",
                Height = 125.0,
            };
            db.ModelSpace.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;

            CadSpace layout1 = document.Spaces.Single(s => !s.IsModel);
            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 100,
                Height = 100,
            };
            layout1.Block.AppendEntity(vp);
            vp.ViewCenter = new GeoPoint2(0, 0);
            vp.ViewHeight = 100.0 / 0.015;
            vp.On = true;
            WriteViewportAnnotationScaleXrecord(db, vp, "1:50");

            document.CurrentSpace = layout1;
            Assert.True(document.EnterViewport(vp.Handle));
            document.AnnoAutoScale = 4;

            CadCommandSession session = Session(document);
            CadSystemVariable canno = session.Registry.FindVariable("CANNOSCALE");
            Assert.Equal("\"1:50\"", canno.GetValue(session));

            Run(session, "CANNOSCALE", "1:20");
            Assert.Equal("\"1:20\"", canno.GetValue(session));
            Assert.Equal("1:50", db.Cannoscale);
            Assert.Equal(0.015, vp.CustomScale, 9);
            // AutoCAD 2021 (autoscale2.utf8.txt): ANNOAUTOSCALE=4 adds 1:20 to model-space annotative objects when
            // CANNOSCALE changes inside a viewport's MSPACE.
            Assert.Equal(new[] { "1:50", "1:20" }, text.GetContexts().Select(c => c.Name).ToArray());

            Assert.True(document.Undo());
            Assert.Equal("\"1:50\"", canno.GetValue(session));
            Assert.Equal(
                new[] { "1:50" },
                Entity<DxfDBText>(document, text.Handle).GetContexts().Select(c => c.Name).ToArray()
            );
        }

        [Fact]
        public void Row3_AnnoAllVisible_IsPerLayoutWithAcadAnnoAvXDataAndPaperSpaceDefaultZero()
        {
            CadDocument document = MetricDrawing();
            DxfDatabase db = document.Database;
            CadSpace model = document.ModelSpace;
            CadSpace layout1 = document.Spaces.Single(s => !s.IsModel);
            CadCommandSession session = Session(document);
            CadSystemVariable annoAv = session.Registry.FindVariable("ANNOALLVISIBLE");

            // AutoCAD 2021: Model defaults to 1, Paper Space layouts default to 0.
            Assert.Equal("1", annoAv.GetValue(session));
            document.CurrentSpace = layout1;
            Assert.Equal("0", annoAv.GetValue(session));

            // Setting ANNOALLVISIBLE = 1 on Layout1 writes AcadAnnoAV (1070 . 1) and does not alter Model.
            Run(session, "ANNOALLVISIBLE", "1");
            Assert.Equal("1", annoAv.GetValue(session));
            IReadOnlyList<DxfTypedValue> xdata = layout1.Layout.GetXDataForApplication("AcadAnnoAV");
            Assert.NotNull(xdata);
            Assert.Contains(xdata, g => g.TypeCode == 1070 && g.Value.Trim() == "1");

            document.CurrentSpace = model;
            Run(session, "ANNOALLVISIBLE", "0");
            Assert.Equal("0", annoAv.GetValue(session));
            Assert.False(db.AnnoAllVisible);

            document.CurrentSpace = layout1;
            Assert.Equal("1", annoAv.GetValue(session));

            // Turning Layout1 back to 0 leaves Model unchanged, and hides unsupported annotative objects in Layout1 viewports
            // even when Model Space has ANNOALLVISIBLE = 1 and the same CANNOSCALE.
            Run(session, "ANNOALLVISIBLE", "0");
            document.CurrentSpace = model;
            Run(session, "ANNOALLVISIBLE", "1");
            db.Cannoscale = "1:50";

            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "ONLY_1_100",
                Height = 250.0,
            };
            db.ModelSpace.AppendEntity(text);
            db.Cannoscale = "1:100";
            text.Annotative = DxfAnnotativeStates.True;
            db.Cannoscale = "1:50";

            var vp = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 100,
                Height = 100,
            };
            layout1.Block.AppendEntity(vp);
            vp.ViewCenter = new GeoPoint2(0, 0);
            vp.ViewHeight = 5000.0;
            vp.On = true;
            WriteViewportAnnotationScaleXrecord(db, vp, "1:50");

            var builder = new DisplayBuilder(db, document);
            DisplayList2 modelList = builder.Build(db.ModelSpace, true);
            Assert.Single(modelList.Items.OfType<DisplayText2>());

            DisplayList2 sheetHidden = builder.Build(layout1.Block, false);
            DisplayViewport2 vpHidden = sheetHidden.Items.OfType<DisplayViewport2>().Single();
            Assert.Empty(vpHidden.Model.Items.OfType<DisplayText2>());

            document.CurrentSpace = layout1;
            Run(session, "ANNOALLVISIBLE", "1");
            DisplayList2 sheetShown = document.GetDisplay(layout1);
            DisplayViewport2 vpShown = sheetShown.Items.OfType<DisplayViewport2>().Single();
            Assert.Single(vpShown.Model.Items.OfType<DisplayText2>());

            // Inside MSPACE of vp on Layout1, ANNOALLVISIBLE reads/writes Layout1, not Model.
            Assert.True(document.EnterViewport(vp.Handle));
            Assert.Equal("1", annoAv.GetValue(session));
            Run(session, "ANNOALLVISIBLE", "0");
            Assert.Equal("0", annoAv.GetValue(session));
            Assert.True(db.AnnoAllVisible);
        }

        [Fact]
        public void Row6_DisplayBuilder_UsesPerScaleTextMTextInsertAndHatchContextGeometry()
        {
            CadDocument document = MetricDrawing();
            DxfDatabase db = document.Database;
            db.Cannoscale = "1:50";
            DxfAnnotationScale s100 = Scale(document, "1:100");

            // 1) TEXT with distinct 1:100 position (999, 888) and rotation 30 deg.
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "MOVED",
                Height = 125.0,
                Rotation = 0.0,
            };
            db.ModelSpace.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;
            text.AddContext(s100);
            string textCtxHandle = ContextHandleFor(db, text, "1:100");

            // 2) MTEXT with distinct 1:100 location (500, 400), direction (0, 1, 0) (90 deg), and width 600.
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 125.0,
                Width = 200.0,
                Contents = "MULTI",
            };
            db.ModelSpace.AppendEntity(mtext);
            mtext.Annotative = DxfAnnotativeStates.True;
            mtext.AddContext(s100);
            string mtextCtxHandle = ContextHandleFor(db, mtext, "1:100");

            // 3) Annotative INSERT with distinct 1:100 position (300, 200), rotation 90 deg, scale (100, 100, 100).
            var block = new DxfBlockTableRecord { Name = "AN68_BLK" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            block.Annotative = DxfAnnotativeStates.True;
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(insert);
            insert.AddContext(Scale(document, "1:50"));
            insert.AddContext(s100);
            string blkCtxHandle = ContextHandleFor(db, insert, "1:100");

            // 4) Annotative HATCH with distinct 1:100 pattern angle (0 deg vs 45 deg) and base origin (0, 50).
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            hatch.SetPatternDefinitions(
                new[] { new DxfPatternDefinition(Math.PI / 4.0, 0.0, 0.0, -10.0, 10.0, Array.Empty<double>()) }
            );
            hatch.AppendLoop(
                DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline,
                new[]
                {
                    new GeoPoint2(0, 0),
                    new GeoPoint2(1000, 0),
                    new GeoPoint2(1000, 1000),
                    new GeoPoint2(0, 1000),
                },
                new[] { 0.0, 0.0, 0.0, 0.0 }
            );
            db.ModelSpace.AppendEntity(hatch);
            hatch.Annotative = DxfAnnotativeStates.True;
            hatch.AddContext(s100);
            string hatchCtxHandle = ContextHandleFor(db, hatch, "1:100");

            string dxf = db.ToText();
            dxf = PatchDxfObjectGroups(
                dxf,
                textCtxHandle,
                "AcDbAnnotScaleObjectContextData",
                (10, "999"),
                (20, "888"),
                (50, "30")
            );
            dxf = PatchDxfObjectGroups(
                dxf,
                mtextCtxHandle,
                "AcDbAnnotScaleObjectContextData",
                (10, "0"),
                (20, "1"),
                (30, "0"),
                (11, "500"),
                (21, "400"),
                (40, "600")
            );
            dxf = PatchDxfObjectGroups(
                dxf,
                blkCtxHandle,
                "AcDbAnnotScaleObjectContextData",
                (10, "300"),
                (20, "200"),
                (50, "90")
            );
            dxf = PatchDxfObjectGroups(
                dxf,
                hatchCtxHandle,
                "AcDbHatchObjectContextData",
                (53, "0"),
                (43, "0"),
                (44, "50"),
                (45, "0"),
                (46, "200")
            );

            CadDocument reloaded = CadDocument.From(DxfDatabase.Parse(dxf), "metric.dxf");
            DxfDatabase rdb = reloaded.Database;

            // Build at 1:100 and verify all four entities use their 1:100 context geometry.
            rdb.Cannoscale = "1:100";
            DisplayList2 list = new DisplayBuilder(rdb, reloaded).Build(rdb.ModelSpace, true);

            DisplayText2 drawnText = list.Items.OfType<DisplayText2>().Single(i => i.Handle == text.Handle);
            Assert.Equal(999.0, drawnText.X, 6);
            Assert.Equal(888.0, drawnText.Y, 6);
            Assert.Equal(Math.PI / 6.0, drawnText.Rotation, 6);
            Assert.Equal(250.0, drawnText.Height, 6);

            DisplayText2 drawnMText = list.Items.OfType<DisplayText2>().Single(i => i.Handle == mtext.Handle);
            Assert.Equal(500.0, drawnMText.X, 6);
            Assert.Equal(400.0, drawnMText.Y, 6);
            Assert.Equal(Math.PI / 2.0, drawnMText.Rotation, 6);
            Assert.Equal(250.0, drawnMText.Height, 6);

            DisplayItem2 drawnBlkLine = list.Items.Single(i => i.Handle == insert.Handle);
            Assert.Equal(300.0, drawnBlkLine.Bounds.MinX, 6);
            Assert.Equal(300.0, drawnBlkLine.Bounds.MaxX, 6);
            Assert.Equal(200.0, drawnBlkLine.Bounds.MinY, 6);
            Assert.Equal(1200.0, drawnBlkLine.Bounds.MaxY, 6);

            DisplaySegments2 drawnHatch = list.Items.OfType<DisplaySegments2>().Single(i => i.Handle == hatch.Handle);
            Assert.True(drawnHatch.Xy.Count >= 4);
            // Every hatch segment at 1:100 must be horizontal (angle 0 deg) with Y = 50 + 200*k.
            for (int i = 0; i + 3 < drawnHatch.Xy.Count; i += 4)
            {
                Assert.Equal(drawnHatch.Xy[i + 1], drawnHatch.Xy[i + 3], 6);
                double rem = ((drawnHatch.Xy[i + 1] - 50.0) % 200.0 + 200.0) % 200.0;
                Assert.True(rem < 1e-6 || Math.Abs(rem - 200.0) < 1e-6);
            }
        }

        [Fact]
        public void Row8_CannoscaleInPaperSpace_IsFixedAtOneToOne_AndCannoscaleValueIsReadOnly()
        {
            CadDocument document = MetricDrawing();
            CadCommandSession session = Session(document);
            CadSystemVariable canno = session.Registry.FindVariable("CANNOSCALE");
            CadSystemVariable cannoVal = session.Registry.FindVariable("CANNOSCALEVALUE");
            Assert.NotNull(cannoVal);
            Assert.True(cannoVal.IsReadOnly);

            Assert.Equal("1.000000000", cannoVal.GetValue(session));
            Run(session, "CANNOSCALEVALUE");
            Assert.Contains("CANNOSCALEVALUE = 1.000000000 (read only)", session.History);

            Run(session, "CANNOSCALE", "1:50");
            Assert.Equal("0.020000000", cannoVal.GetValue(session));
            Assert.Equal(0.02, (double)cannoVal.ValueForLisp(session), 12);

            Run(session, "CANNOSCALE", "2:1");
            Assert.Equal("2.000000000", cannoVal.GetValue(session));
            Assert.Equal(2.0, (double)cannoVal.ValueForLisp(session), 12);

            Run(session, "CANNOSCALE", "1:50");

            // Switch to Paper Space (outside viewport): CANNOSCALE is fixed at 1:1 and refuses changes.
            CadSpace layout1 = document.Spaces.Single(s => !s.IsModel);
            document.CurrentSpace = layout1;
            Assert.Equal("\"1:1\"", canno.GetValue(session));
            Assert.Equal("1.000000000", cannoVal.GetValue(session));

            Run(session, "CANNOSCALE", "1:50");
            Assert.Contains("Cannot set CANNOSCALE to that value.", session.History);
            Assert.Contains("*Invalid*", session.History);
            Assert.Equal("\"1:1\"", canno.GetValue(session));
            Assert.Equal("1:50", document.Database.Cannoscale);

            // AutoCAD 2021 rejects even typing "1:1" in Paper Space while accepting Enter.
            int before = session.History.Count;
            Run(session, "CANNOSCALE", "1:1");
            Assert.Contains("Cannot set CANNOSCALE to that value.", session.History.Skip(before));
            Assert.Contains("*Invalid*", session.History.Skip(before));

            before = session.History.Count;
            Run(session, "CANNOSCALE", Enter);
            Assert.DoesNotContain("Cannot set CANNOSCALE to that value.", session.History.Skip(before));
        }

        [Fact]
        public void Row9_SelectionAnnoDisplay_DefaultsToOne_ValidatesRange_AndUndoesInAppStorage()
        {
            CadDocument document = MetricDrawing();
            CadCommandSession session = Session(document);
            CadSystemVariable var = session.Registry.FindVariable("SELECTIONANNODISPLAY");
            Assert.NotNull(var);
            Assert.Equal(CadVariableStorage.App, var.Storage);
            Assert.Equal("1", var.GetValue(session));

            Run(session, "SELECTIONANNODISPLAY", "2", "-1", "0");
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Assert.Equal("0", var.GetValue(session));
            Assert.False(document.IsModified);

            Assert.True(document.Undo());
            Assert.Equal("1", var.GetValue(session));

            // Alternate scale representations are built for every scale supported by a selected annotative entity
            // other than the active scale (SELECTIONANNODISPLAY = 1).
            DxfDatabase db = document.Database;
            db.Cannoscale = "1:50";
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "ALT",
                Height = 125.0,
            };
            db.ModelSpace.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;
            text.AddContext(Scale(document, "1:100"));

            IReadOnlyList<DisplayItem2> alternates = new DisplayBuilder(db, document).BuildAlternateScales(
                db.ModelSpace,
                new[] { text.Handle },
                "1:50"
            );
            DisplayText2 altText = Assert.Single(alternates.OfType<DisplayText2>());
            Assert.Equal(250.0, altText.Height, 6);
        }

        [Fact]
        public void Round2_Finding2_BuildAlternateScales_DoesNotDuplicateDefaultWhenAnnoAllVisibleAndScaleUnsupported()
        {
            CadDocument document = MetricDrawing();
            DxfDatabase db = document.Database;
            db.Cannoscale = "1:50";

            var twoScales = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "TWO",
                Height = 125.0,
            };
            db.ModelSpace.AppendEntity(twoScales);
            twoScales.Annotative = DxfAnnotativeStates.True;
            twoScales.AddContext(Scale(document, "1:100"));

            var oneScale = new DxfDBText
            {
                Position = new GeoPoint3(0, 300, 0),
                TextString = "ONE",
                Height = 125.0,
            };
            db.ModelSpace.AppendEntity(oneScale);
            oneScale.Annotative = DxfAnnotativeStates.True;

            // At unsupported scale 1:2 with ANNOALLVISIBLE=1, both texts are already drawn at their default (1:50);
            // BuildAlternateScales must NOT draw 1:50 again, returning only 1:100 for twoScales and nothing for oneScale.
            db.Cannoscale = "1:2";
            db.AnnoAllVisible = true;
            IReadOnlyList<DisplayItem2> alternates = new DisplayBuilder(db, document).BuildAlternateScales(
                db.ModelSpace,
                new[] { twoScales.Handle, oneScale.Handle },
                "1:2"
            );
            DisplayText2 onlyAlt = Assert.Single(alternates.OfType<DisplayText2>());
            Assert.Equal(twoScales.Handle, onlyAlt.Handle);
            Assert.Equal(250.0, onlyAlt.Height, 6);
        }

        [Fact]
        public void Round2_Finding4_BuildLoose_OnClonedAnnotativeTextAcrossDatabases_ResolvesContextByScaleName()
        {
            CadDocument docA = MetricDrawing();
            DxfDatabase dbA = docA.Database;
            dbA.Cannoscale = "1:50";
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "COPIED",
                Height = 125.0,
                Rotation = 0.0,
            };
            dbA.ModelSpace.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;
            text.AddContext(Scale(docA, "1:100"));
            string ctxHandle = ContextHandleFor(dbA, text, "1:100");
            string dxfA = PatchDxfObjectGroups(
                dbA.ToText(),
                ctxHandle,
                "AcDbAnnotScaleObjectContextData",
                (10, "999"),
                (20, "888"),
                (50, "30")
            );
            CadDocument reloadedA = CadDocument.From(DxfDatabase.Parse(dxfA), "a.dxf");
            DxfDBText source = reloadedA.Database.ModelSpace.OfType<DxfDBText>().Single();
            var clone = (DxfDBText)source.Clone();

            // Build a second drawing where 1:100 has a different SCALE handle than in docA.
            CadDocument docB = Blank();
            DxfDatabase dbB = docB.Database;
            for (int i = 0; i < 20; i++)
            {
                dbB.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)));
            }

            DxfObjectContextCollection scalesB = dbB.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            scalesB.AddContext(
                new DxfAnnotationScale
                {
                    Name = "1:1",
                    PaperUnits = 1,
                    DrawingUnits = 1,
                }
            );
            scalesB.AddContext(
                new DxfAnnotationScale
                {
                    Name = "1:50",
                    PaperUnits = 1,
                    DrawingUnits = 50,
                }
            );
            scalesB.AddContext(
                new DxfAnnotationScale
                {
                    Name = "1:100",
                    PaperUnits = 1,
                    DrawingUnits = 100,
                }
            );
            Assert.NotEqual(ScaleHandle(reloadedA.Database, "1:100"), ScaleHandle(dbB, "1:100"));

            dbB.Cannoscale = "1:100";
            IReadOnlyList<DisplayItem2> loose = new DisplayBuilder(dbB, docB).BuildLoose(new[] { clone });
            DisplayText2 drawn = Assert.Single(loose.OfType<DisplayText2>());
            Assert.Equal(999.0, drawn.X, 6);
            Assert.Equal(888.0, drawn.Y, 6);
            Assert.Equal(250.0, drawn.Height, 6);
            Assert.Equal(Math.PI / 6.0, drawn.Rotation, 6);
        }

        [Fact]
        public void Round2_Finding5_AlignAndFitTextAtNonDefaultScale_UseContextSecondPointAndWidthFactor()
        {
            CadDocument document = MetricDrawing();
            DxfDatabase db = document.Database;
            db.Cannoscale = "1:50";
            DxfAnnotationScale s100 = Scale(document, "1:100");

            // Fit text (72=5): 1:50 spans (0,0)-(500,0) (span=500, H=125, W=0.6); 1:100 spans (100,50)-(400,50) (span=300).
            var fit = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                AlignmentPoint = new GeoPoint3(500, 0, 0),
                HorizontalMode = DxfTextHorizontalMode.TextFit,
                TextString = "FITTEXT",
                Height = 125.0,
                WidthFactor = 0.6,
            };
            db.ModelSpace.AppendEntity(fit);
            fit.Annotative = DxfAnnotativeStates.True;
            fit.AddContext(s100);
            string fitCtx = ContextHandleFor(db, fit, "1:100");

            // Align text (72=3): 1:50 spans (0,0)-(500,0) (span=500, H=60, W=1.0); 1:100 spans (100,50)-(100,300) (span=250, 90 deg).
            var align = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                AlignmentPoint = new GeoPoint3(500, 0, 0),
                HorizontalMode = DxfTextHorizontalMode.TextAlign,
                TextString = "ALIGNTEXT",
                Height = 60.0,
                WidthFactor = 1.0,
            };
            db.ModelSpace.AppendEntity(align);
            align.Annotative = DxfAnnotativeStates.True;
            align.AddContext(s100);
            string alignCtx = ContextHandleFor(db, align, "1:100");

            string dxf = db.ToText();
            dxf = PatchDxfObjectGroups(
                dxf,
                fitCtx,
                "AcDbAnnotScaleObjectContextData",
                (10, "100"),
                (20, "50"),
                (11, "400"),
                (21, "50"),
                (50, "0")
            );
            dxf = PatchDxfObjectGroups(
                dxf,
                alignCtx,
                "AcDbAnnotScaleObjectContextData",
                (10, "100"),
                (20, "50"),
                (11, "100"),
                (21, "300"),
                (50, "90")
            );

            CadDocument reloaded = CadDocument.From(DxfDatabase.Parse(dxf), "metric.dxf");
            reloaded.Database.Cannoscale = "1:100";
            DisplayList2 list = new DisplayBuilder(reloaded.Database, reloaded).Build(
                reloaded.Database.ModelSpace,
                true
            );

            DisplayText2 drawnFit = list.Items.OfType<DisplayText2>().Single(t => t.Handle == fit.Handle);
            Assert.Equal(100.0, drawnFit.X, 6);
            Assert.Equal(50.0, drawnFit.Y, 6);
            Assert.Equal(250.0, drawnFit.Height, 6);
            Assert.Equal(0.18, drawnFit.WidthFactor, 6);
            Assert.Equal(0.0, drawnFit.Rotation, 6);

            DisplayText2 drawnAlign = list.Items.OfType<DisplayText2>().Single(t => t.Handle == align.Handle);
            Assert.Equal(100.0, drawnAlign.X, 6);
            Assert.Equal(50.0, drawnAlign.Y, 6);
            Assert.Equal(30.0, drawnAlign.Height, 6);
            Assert.Equal(1.0, drawnAlign.WidthFactor, 6);
            Assert.Equal(Math.PI / 2.0, drawnAlign.Rotation, 6);
        }

        [Fact]
        public void Round2_Finding6_AnnoAllVisible_OnR12DrawingWithoutVariableDictionary_UsesInMemoryModelFallbackWithUndo()
        {
            string minimalR12 =
                "  0\nSECTION\n  2\nHEADER\n  9\n$ACADVER\n  1\nAC1009\n  0\nENDSEC\n"
                + "  0\nSECTION\n  2\nENTITIES\n  0\nENDSEC\n  0\nEOF\n";

            DxfDatabase db;
            using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(minimalR12)))
            {
                db = DxfDatabase.Open(ms);
            }

            CadDocument document = CadDocument.From(db, "r12.dxf");
            Assert.Single(document.Spaces);
            Assert.True(document.CurrentSpace.IsModel);

            CadCommandSession session = Session(document);
            CadSystemVariable annoAv = session.Registry.FindVariable("ANNOALLVISIBLE");

            // AutoCAD 2021 (verify5-r12.utf8.txt): R12 Model defaults to 1 and can be toggled with undo.
            Assert.Equal("1", annoAv.GetValue(session));
            Run(session, "ANNOALLVISIBLE", "0");
            Assert.Equal("0", annoAv.GetValue(session));

            Assert.True(document.Undo());
            Assert.Equal("1", annoAv.GetValue(session));
        }

        [Fact]
        public void Round3_Finding1_GripPreview_DrawsAnnotativeTextAtSourceCannoscaleAndViewportScale()
        {
            CadDocument document = MetricDrawing();
            DxfDatabase db = document.Database;
            db.Cannoscale = "1:50";

            // Annotative TEXT supporting both 1:50 (125 high) and 1:1 (2.5 high).
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "GRIP",
                Height = 125.0,
            };
            db.ModelSpace.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;
            text.AddContext(Scale(document, "1:1"));

            DisplayText2 mainText = Assert.Single(
                document.GetDisplay(document.ModelSpace).Items.OfType<DisplayText2>()
            );
            Assert.Equal(125.0, mainText.Height, 6);

            // 1. Hot-grip stretch preview (CadPreview.Stretching) draws at 1:50 (125), not scratch copy's 1:1 (2.5).
            document.Selection.Set(new[] { text.Handle });
            CadCommandSession session = Session(document);
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(text.Handle, 0) }));
            CadPreview preview = session.Prompt.Preview;
            Assert.NotNull(preview);
            DisplayText2 stretched = Assert.Single(preview.Items(P(50, 20)).OfType<DisplayText2>());
            Assert.Equal(125.0, stretched.Height, 6);

            // 2. Reshaping path (WblockCloneObjects into a new database, then BuildLoose) also draws at 1:50 (125).
            var copy = new DxfDatabase(db.Version);
            db.WblockCloneObjects(new DxfEntity[] { text }, copy.ModelSpace);
            DxfEntity cloned = copy.ModelSpace.Single();
            DisplayText2 reshaped = Assert.Single(
                new DisplayBuilder(copy, document).BuildLoose(new[] { cloned }).OfType<DisplayText2>()
            );
            Assert.Equal(125.0, reshaped.Height, 6);

            // 3. In MSPACE of a layout viewport whose annotation scale is 1:50 while Model CANNOSCALE is 1:1,
            //    loose previews draw at the viewport's annotation scale (125), not 1:1 (2.5).
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            string vpHandle = CadLayouts.AddViewport(
                document,
                layout.Name,
                new[] { 40.0, 60.0, 160.0, 140.0 },
                "1:50",
                new[] { 0.0, 0.0 },
                null
            );
            db.Cannoscale = "1:1";
            document.CurrentSpace = layout;
            Assert.True(document.EnterViewport(vpHandle));

            DisplayText2 vpPreview = Assert.Single(
                new DisplayBuilder(copy, document).BuildLoose(new[] { cloned }).OfType<DisplayText2>()
            );
            Assert.Equal(125.0, vpPreview.Height, 6);
        }

        [Fact]
        public void Round3_Finding4_BuildLoose_OnClonedAnnotativeInsertAndAttribAcrossDatabases_ResolvesByScaleName()
        {
            CadDocument docA = MetricDrawing();
            DxfDatabase dbA = docA.Database;
            dbA.Cannoscale = "1:50";

            var blockA = new DxfBlockTableRecord { Name = "R3_ANNO_BLK", Units = dbA.Insunits };
            dbA.BlockTable.Add(blockA);
            blockA.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var attdef = new DxfAttributeDefinition
            {
                Tag = "TAG",
                Prompt = "VAL",
                TextString = "VAL",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
            };
            blockA.AppendEntity(attdef);
            blockA.Annotative = DxfAnnotativeStates.True;

            CadCommandSession sessionA = Session(docA);
            Run(sessionA, "-INSERT", "R3_ANNO_BLK", P(0, 0), "1", "1", "0", "VAL");
            DxfBlockReference insert = dbA.ModelSpace.OfType<DxfBlockReference>().Single();
            insert.AddContext(Scale(docA, "1:100"));
            DxfAttributeReference attrib = insert.AttributeCollection.Cast<DxfAttributeReference>().Single();

            string insertCtxHandle = ContextHandleFor(dbA, insert, "1:100");
            string attrCtxHandle = ContextHandleFor(dbA, attrib, "1:50");
            string dxfA = PatchDxfObjectGroups(
                dbA.ToText(),
                insertCtxHandle,
                "AcDbAnnotScaleObjectContextData",
                (10, "300"),
                (20, "200")
            );
            dxfA = PatchDxfObjectGroups(dxfA, attrCtxHandle, "AcDbAnnotScaleObjectContextData", (10, "77"), (20, "88"));
            CadDocument reloadedA = CadDocument.From(DxfDatabase.Parse(dxfA), "a.dxf");
            DxfBlockReference sourceInsert = reloadedA.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            var clone = (DxfBlockReference)sourceInsert.Clone();

            // Second drawing with the same block name but different SCALE handles and ANNOALLVISIBLE = 0.
            CadDocument docB = Blank();
            DxfDatabase dbB = docB.Database;
            for (int i = 0; i < 20; i++)
            {
                dbB.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0)));
            }

            var blockB = new DxfBlockTableRecord { Name = "R3_ANNO_BLK" };
            dbB.BlockTable.Add(blockB);
            blockB.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            blockB.Annotative = DxfAnnotativeStates.True;

            DxfObjectContextCollection scalesB = dbB.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES");
            scalesB.AddContext(
                new DxfAnnotationScale
                {
                    Name = "1:1",
                    PaperUnits = 1,
                    DrawingUnits = 1,
                }
            );
            scalesB.AddContext(
                new DxfAnnotationScale
                {
                    Name = "1:50",
                    PaperUnits = 1,
                    DrawingUnits = 50,
                }
            );
            scalesB.AddContext(
                new DxfAnnotationScale
                {
                    Name = "1:100",
                    PaperUnits = 1,
                    DrawingUnits = 100,
                }
            );
            Assert.NotEqual(ScaleHandle(reloadedA.Database, "1:50"), ScaleHandle(dbB, "1:50"));
            Assert.NotEqual(ScaleHandle(reloadedA.Database, "1:100"), ScaleHandle(dbB, "1:100"));

            dbB.AnnoAllVisible = false;

            // At 1:100 (different SCALE handle, ANNOALLVISIBLE = 0): INSERT resolves by scale name (not hidden) at (300, 200).
            dbB.Cannoscale = "1:100";
            IReadOnlyList<DisplayItem2> loose100 = new DisplayBuilder(dbB, docB).BuildLoose(new[] { clone });
            DisplayItem2 drawnLine100 = Assert.Single(loose100, i => !(i is DisplayText2));
            Assert.Equal(300.0, drawnLine100.Bounds.MinX, 6);
            Assert.Equal(1300.0, drawnLine100.Bounds.MaxX, 6);
            Assert.Equal(200.0, drawnLine100.Bounds.MinY, 6);

            // At 1:50 (different SCALE handle, ANNOALLVISIBLE = 0): both INSERT and its annotative ATTRIB resolve by scale name.
            dbB.Cannoscale = "1:50";
            IReadOnlyList<DisplayItem2> loose50 = new DisplayBuilder(dbB, docB).BuildLoose(new[] { clone });
            DisplayItem2 drawnLine50 = Assert.Single(loose50, i => !(i is DisplayText2));
            Assert.Equal(500.0, drawnLine50.Bounds.MaxX - drawnLine50.Bounds.MinX, 6);
            DisplayText2 drawnAttr50 = Assert.Single(loose50.OfType<DisplayText2>());
            Assert.Equal(77.0, drawnAttr50.X, 6);
            Assert.Equal(88.0, drawnAttr50.Y, 6);
            Assert.Equal(attrib.Height, drawnAttr50.Height, 6);
        }

        [Fact]
        public void Round4_PaperOrientationBlockAtItsOwnContextPoint_TurnsAboutThatPoint()
        {
            CadDocument docA = MetricDrawing();
            DxfDatabase dbA = docA.Database;
            dbA.Cannoscale = "1:50";

            // An annotative block that matches the paper (AcadAnnoPO), with a line 10 long and an attribute at (10, 0).
            var block = new DxfBlockTableRecord { Name = "R4_PO_BLK", Units = dbA.Insunits };
            dbA.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            block.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "TAG",
                    Prompt = "VAL",
                    TextString = "VAL",
                    Position = new GeoPoint3(10, 0, 0),
                    Height = 2.5,
                }
            );
            block.Annotative = DxfAnnotativeStates.True;
            block.XData = new[] { new DxfTypedValue(1001, "AcadAnnoPO"), new DxfTypedValue(1070, "1") };

            // The INSERT stands at (0, 0); its 1:100 context places it at (300, 200).
            Run(Session(docA), "-INSERT", "R4_PO_BLK", P(0, 0), "1", "1", "0", "VAL");
            DxfBlockReference insert = dbA.ModelSpace.OfType<DxfBlockReference>().Single();
            insert.AddContext(Scale(docA, "1:100"));
            string dxf = PatchDxfObjectGroups(
                dbA.ToText(),
                ContextHandleFor(dbA, insert, "1:100"),
                "AcDbAnnotScaleObjectContextData",
                (10, "300"),
                (20, "200")
            );
            CadDocument document = CadDocument.From(DxfDatabase.Parse(dxf), "r4.dxf");
            DxfBlockReference reloaded = document.Database.ModelSpace.OfType<DxfBlockReference>().Single();
            Assert.Equal(DxfPaperOrientationStates.True, reloaded.PaperOrientation);

            CadSpace paper = document.Spaces.First(s => !s.IsModel);
            var viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(150, 100, 0),
                Width = 200.0,
                Height = 150.0,
            };
            paper.Block.AppendEntity(viewport);
            viewport.ViewCenter = new GeoPoint2(0, 0);
            viewport.ViewHeight = 15000.0;
            viewport.On = true;

            (DisplayPolyline2 line, DisplayText2 attribute, double twist) Draw(double degrees)
            {
                viewport.TwistAngle = degrees * Math.PI / 180.0;
                var builder = new DisplayBuilder(document.Database, document);
                builder.Build(document.Database.ModelSpace, true);
                DisplayViewport2 drawn = builder
                    .Build(paper.Block, false)
                    .Items.OfType<DisplayViewport2>()
                    .Single(v => v.Handle == viewport.Handle);
                return (
                    drawn.Model.Items.OfType<DisplayPolyline2>().Single(l => l.Handle == reloaded.Handle),
                    drawn
                        .Model.Items.OfType<DisplayText2>()
                        .Single(t => t.Handle == reloaded.Handle && t.Text == "VAL"),
                    drawn.Twist
                );
            }

            // Not twisted: the line is the 1:100 one, 1000 long from the context point.
            (DisplayPolyline2 flatLine, DisplayText2 flatAttribute, _) = Draw(0.0);
            Assert.Equal(300.0, flatLine.Xy[0], 6);
            Assert.Equal(200.0, flatLine.Xy[1], 6);
            Assert.Equal(1300.0, flatLine.Xy[2], 6);
            Assert.Equal(200.0, flatLine.Xy[3], 6);

            // Twisted 45 degrees: the block turns back about its own point at (300, 200), so its start stays there and the
            // line (horizontal on paper, net rotation 0) turns by -45 degrees; it does not swing about (0, 0).
            (DisplayPolyline2 line, DisplayText2 attribute, double twist) = Draw(45.0);
            double back = -45.0 * Math.PI / 180.0;
            double cos = Math.Cos(back);
            double sin = Math.Sin(back);
            Assert.Equal(300.0, line.Xy[0], 6);
            Assert.Equal(200.0, line.Xy[1], 6);
            Assert.Equal(300.0 + 1000.0 * cos, line.Xy[2], 6);
            Assert.Equal(200.0 + 1000.0 * sin, line.Xy[3], 6);
            double drawnAngle = Math.Atan2(line.Xy[3] - line.Xy[1], line.Xy[2] - line.Xy[0]);
            Assert.Equal(back, drawnAngle, 6);
            Assert.Equal(0.0, drawnAngle + twist, 6);

            // Its attribute turns about the same point.
            double ax = flatAttribute.X - 300.0;
            double ay = flatAttribute.Y - 200.0;
            Assert.Equal(300.0 + ax * cos - ay * sin, attribute.X, 6);
            Assert.Equal(200.0 + ax * sin + ay * cos, attribute.Y, 6);
        }
    }
}
