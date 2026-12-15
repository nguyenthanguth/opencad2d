using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity tests for audit46 package l46a (rows 5, 7, 8, 11, 13, 14, 15, 16, 20, 22):
    /// LAYLOCKFADECTL and locked-layer fading, LAYISO/LAYUNISO settings and wording, LAYMCH/-LAYMCH/LAYMCUR in Core,
    /// -LAYER stAte Import+Restore missing layers and IsLayout flag, LAYDEL/LAYMRG Defpoints and block warnings,
    /// -LAYER stAte Save existing name, -LAYER Description prompt/default, -LAYER MATerial and rEconcile,
    /// CHPROP/CHANGE LAyer xref-dependent refusal, frozen-layer Set/Make message, and -LAYER Ltype ? no-match line.
    /// </summary>
    // Its CadRender test sets the process-wide letter measure for a moment; run beside the text-measuring tests it changes their widths.
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Audit46LayerFixesTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "oc2d-l46a-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        private static CadCommandSession StartSession(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static CadDocument LayersDoc()
        {
            DxfDatabase db = TestDrawings.Drawing(
                TestDrawings.Layer("L1", 1)
                    + TestDrawings.Layer("L2", 2)
                    + TestDrawings.Layer("L3", 3)
                    + TestDrawings.Layer("L_LOCK", 4),
                null,
                TestDrawings.Line(0, 0, 10, 0, "0", handle: "A0"),
                TestDrawings.Line(0, 10, 10, 10, "L1", handle: "A1"),
                TestDrawings.Line(0, 20, 10, 20, "L2", handle: "A2"),
                TestDrawings.Line(0, 30, 10, 30, "L3", handle: "A3"),
                TestDrawings.Line(0, 40, 10, 40, "L_LOCK", handle: "A4")
            );
            db.LayerTable["L_LOCK"].IsLocked = true;
            return CadDocument.From(db, "layers.dxf");
        }

        // --- Row 5 ---

        [Fact]
        public void Row5_Laylockfadectl_VariableExistsWithDefault50AndBoundsMinus90To90()
        {
            CadDocument doc = Blank();
            CadCommandSession session = StartSession(doc);

            CadSystemVariable variable = session.Registry.FindVariable("LAYLOCKFADECTL");
            Assert.NotNull(variable);
            Assert.Equal(CadVariableKind.Integer, variable.Kind);
            Assert.Equal(50, variable.ValueForLisp(session));

            Run(session, "LAYLOCKFADECTL");
            Assert.Equal("Enter new value for LAYLOCKFADECTL <50>:", session.PromptText);
            Run(session, "91");
            Assert.Equal("Requires an integer between -90 and 90.", session.History.Last());
            Assert.True(session.IsRunning);
            Run(session, "-91");
            Assert.Equal("Requires an integer between -90 and 90.", session.History.Last());
            Run(session, "70");
            Assert.False(session.IsRunning);
            Assert.Equal(70, variable.ValueForLisp(session));

            Assert.True(variable.SetFromLisp(session, -40));
            Assert.Equal(-40, variable.ValueForLisp(session));
            Assert.False(variable.SetFromLisp(session, 91));
            Assert.False(variable.SetFromLisp(session, -91));
        }

        [Fact]
        public void Row5_LockedLayer_FadesOnScreenByLaylockfadectl_AndNotWhenNegativeOrZero()
        {
            DxfDatabase db = TestDrawings.Drawing(
                TestDrawings.Layer("LOCKED", 1),
                null,
                TestDrawings.Line(10, 50.5, 190, 50.5, "LOCKED", handle: "A1")
            );
            db.LayerTable["LOCKED"].IsLocked = true;
            CadDocument doc = CadDocument.From(db, "fade.dxf");
            CadCommandSession session = StartSession(doc);
            CadSystemVariable variable = session.Registry.FindVariable("LAYLOCKFADECTL");
            Assert.NotNull(variable);

            var view = new CadView(200, 100);
            view.ZoomTo(new DisplayBox(0, 0, 200, 100), 0.0);
            var options = new CanvasOptions { Background = 0x000000, FadeLockedLayers = true };

            byte RenderPeakRedAtCenter()
            {
                using (var bitmap = new SKBitmap(200, 100, SKColorType.Bgra8888, SKAlphaType.Premul))
                using (var canvas = new SKCanvas(bitmap))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    renderer.Render(canvas, doc, doc.ModelSpace, view, options);
                    byte peak = 0;

                    for (int y = 47; y <= 53; y++)
                    {
                        byte r = bitmap.GetPixel(100, y).Red;

                        if (r > peak)
                        {
                            peak = r;
                        }
                    }

                    return peak;
                }
            }

            // Default LAYLOCKFADECTL = 50 fades pure red (255) halfway to black (~127-128).
            byte faded50 = RenderPeakRedAtCenter();
            Assert.InRange(faded50, 115, 140);

            // Negative value disables fading while remembering magnitude.
            Assert.True(variable.SetFromLisp(session, -50));
            byte unfaded = RenderPeakRedAtCenter();
            Assert.InRange(unfaded, 240, 255);

            // Zero disables fading.
            Assert.True(variable.SetFromLisp(session, 0));
            Assert.InRange(RenderPeakRedAtCenter(), 240, 255);

            // Higher fade (80%) makes line darker than 50%.
            Assert.True(variable.SetFromLisp(session, 80));
            byte faded80 = RenderPeakRedAtCenter();
            Assert.True(faded80 < faded50, $"Expected 80% fade ({faded80}) < 50% fade ({faded50}).");
        }

        [Fact]
        public void Row5_LayisoAndLayuniso_SupportSettingsLockAndFade_RestoreClayer_AndMatchAutoCadWording()
        {
            CadDocument doc = LayersDoc();
            CadCommandSession session = StartSession(doc);

            // LAYUNISO with nothing isolated matches AutoCAD wording.
            Run(session, "LAYUNISO");
            Assert.Equal("No layers to restore from LAYISO command.", session.History.Last());

            // LAYISO -> Settings -> Lock and fade -> 60 -> isolate L1 & L2.
            Run(session, "LAYISO");
            Assert.Contains("Current setting: Hide layers, Viewports=Vpfreeze", session.History);
            Assert.Equal("Select objects on the layer(s) to be isolated or [Settings]:", session.PromptText);

            Run(session, "Settings");
            Assert.Equal("Enter setting for layers not isolated [Off/Lock and fade] <Off>:", session.PromptText);
            Run(session, "Lock");
            Assert.Equal("Enter fade value (0-90) <50>:", session.PromptText);
            Run(session, "95");
            Assert.Equal("Requires an integer between 0 and 90.", session.History.Last());
            Run(session, "60");
            Assert.Equal("Select objects on the layer(s) to be isolated or [Settings]:", session.PromptText);

            Run(session, new[] { "A1", "A2" }, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("2 layers have been isolated. Layer L1 is current.", session.History.Last());
            Assert.Equal(60, session.Registry.FindVariable("LAYLOCKFADECTL").ValueForLisp(session));
            Assert.Equal("L1", doc.Database.Clayer);
            Assert.True(doc.Database.LayerTable["0"].IsLocked);
            Assert.False(doc.Database.LayerTable["0"].IsOff);
            Assert.False(doc.Database.LayerTable["L1"].IsLocked);
            Assert.False(doc.Database.LayerTable["L2"].IsLocked);
            Assert.True(doc.Database.LayerTable["L3"].IsLocked);
            Assert.True(doc.Database.LayerTable["L_LOCK"].IsLocked);

            // LAYUNISO unlocks only layers locked by LAYISO (L_LOCK stays locked) and restores CLAYER to 0.
            Run(session, "LAYUNISO");
            Assert.Equal("Layers isolated by LAYISO command have been restored.", session.History.Last());
            Assert.Equal("0", doc.Database.Clayer);
            Assert.False(doc.Database.LayerTable["0"].IsLocked);
            Assert.False(doc.Database.LayerTable["L3"].IsLocked);
            Assert.True(doc.Database.LayerTable["L_LOCK"].IsLocked);

            // Switch back to Off mode -> Off -> isolate L1 alone -> restores CLAYER to 0.
            Run(session, "LAYISO");
            Assert.Contains("Current setting: Lock layers, Fade=60", session.History);
            Run(session, "Settings", "Off", "Off", new[] { "A1" }, Enter);
            Assert.Equal("Layer L1 has been isolated.", session.History.Last());
            Assert.Equal("L1", doc.Database.Clayer);
            Assert.True(doc.Database.LayerTable["0"].IsOff);

            Run(session, "LAYUNISO");
            Assert.Equal("Layers isolated by LAYISO command have been restored.", session.History.Last());
            Assert.Equal("0", doc.Database.Clayer);
            Assert.False(doc.Database.LayerTable["0"].IsOff);
        }

        // --- Row 7 ---

        [Fact]
        public void Row7_LaymchAndLaymcur_RegisteredInCore_SupportNameCreateAndMatchPrompts()
        {
            CadDocument doc = LayersDoc();
            CadCommandSession session = StartSession(doc);

            Assert.NotNull(session.Registry.Find("LAYMCH"));
            Assert.NotNull(session.Registry.Find("-LAYMCH"));
            Assert.NotNull(session.Registry.Find("LAYMCUR"));

            // -LAYMCH with locked-layer skip + Name -> existing layer L2 (one object).
            Run(session, "-LAYMCH");
            Assert.Equal("Select objects to be changed:", session.PromptText);
            Run(session, new[] { "A1", "A4" }, Enter);
            Assert.Equal("Select object on destination layer or [Name]:", session.PromptText);
            Run(session, "Name");
            Assert.Equal("Enter layer name:", session.PromptText);
            Run(session, "L2");
            Assert.False(session.IsRunning);
            Assert.Equal("One object changed to layer \"L2\"", session.History.Last());
            Assert.Equal("L2", doc.FindEntity("A1").Layer);
            Assert.Equal("L_LOCK", doc.FindEntity("A4").Layer);

            // LAYMCH with 2 objects + Name -> nonexistent layer -> Yes creates it.
            Run(session, "LAYMCH", new[] { "A1", "A2" }, Enter, "Name", "NEWLAY");
            Assert.Equal("Layer does not exist. Would you like to create it? [Yes/No] <Yes>:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("2 objects changed to layer \"NEWLAY\"", session.History.Last());
            Assert.True(doc.Database.LayerTable.Has("NEWLAY"));
            Assert.Equal("NEWLAY", doc.FindEntity("A1").Layer);
            Assert.Equal("NEWLAY", doc.FindEntity("A2").Layer);

            // LAYMCH pick destination object.
            Run(session, "LAYMCH", new[] { "A1" }, Enter, new[] { "A3" });
            Assert.Equal("One object changed to layer \"L3\"", session.History.Last());
            Assert.Equal("L3", doc.FindEntity("A1").Layer);

            // LAYMCUR in Core.
            Run(session, "LAYMCUR");
            Assert.Equal("Select object whose layer will become current:", session.PromptText);
            Run(session, (object)new[] { "A3" });
            Assert.False(session.IsRunning);
            Assert.Equal("L3 is now the current layer.", session.History.Last());
            Assert.Equal("L3", doc.Database.Clayer);
        }

        // --- Row 8 ---

        [Fact]
        public void Row8_LayerState_ImportAndRestore_CreatesMissingLayers_AndRecordsIsLayout()
        {
            Directory.CreateDirectory(_folder);
            string lasPath = Path.Combine(_folder, "st1.las");
            const string las =
                "  0\r\nLAYERSTATEDICTIONARY\r\n  0\r\nLAYERSTATE\r\n  1\r\nST1\r\n 91\r\n2047\r\n301\r\n\r\n290\r\n0\r\n302\r\n0\r\n"
                + "  8\r\nS3\r\n 90\r\n10\r\n 62\r\n7\r\n370\r\n-3\r\n  6\r\nContinuous\r\n  2\r\nColor_7\r\n440\r\n0\r\n"
                + "  8\r\nS2\r\n 90\r\n1\r\n 62\r\n7\r\n370\r\n-3\r\n  6\r\nContinuous\r\n  2\r\nColor_7\r\n440\r\n0\r\n"
                + "  8\r\nS1\r\n 90\r\n12\r\n 62\r\n1\r\n370\r\n35\r\n  6\r\nContinuous\r\n  2\r\nColor_1\r\n440\r\n33554585\r\n"
                + "  8\r\n0\r\n 90\r\n8\r\n 62\r\n7\r\n370\r\n-3\r\n  6\r\nContinuous\r\n  2\r\nColor_7\r\n440\r\n0\r\n";
            File.WriteAllText(lasPath, las);

            CadDocument blank = Blank();
            CadCommandSession session = StartSession(blank);
            Run(session, "-LAYER", "stAte", "Import", lasPath, "Restore", "ST1", Enter, Enter);

            Assert.True(blank.Database.LayerTable.Has("S1"));
            Assert.True(blank.Database.LayerTable.Has("S2"));
            Assert.True(blank.Database.LayerTable.Has("S3"));

            DxfLayerTableRecord s1 = blank.Database.LayerTable["S1"];
            Assert.Equal(1, s1.ColorIndex);
            Assert.True(s1.IsLocked);
            Assert.Equal(DxfLineWeight.LineWeight035, s1.LineWeight);
            Assert.Equal((byte)153, s1.Transparency.Alpha);

            DxfLayerTableRecord s2 = blank.Database.LayerTable["S2"];
            Assert.True(s2.IsOff);
            Assert.False(s2.IsPlottable);

            DxfLayerTableRecord s3 = blank.Database.LayerTable["S3"];
            Assert.True(s3.IsFrozen);

            // Snapshot records 290 = 0 in Model space and 290 = 1 in Paper space.
            CadLayerStates.Save(blank.Database, "ST_MS", string.Empty, CadLayerStates.All);
            CadSpace layout = blank.Spaces.First(s => !s.IsModel);
            blank.CurrentSpace = layout;
            CadLayerStates.Save(blank.Database, "ST_PS", string.Empty, CadLayerStates.All);

            CadLayerStateRow msRow = CadLayerStates.Rows(blank.Database, false).Single(r => r.Name == "ST_MS");
            CadLayerStateRow psRow = CadLayerStates.Rows(blank.Database, false).Single(r => r.Name == "ST_PS");
            Assert.False(msRow.IsLayout);
            Assert.True(psRow.IsLayout);
        }

        // --- Row 11 ---

        [Fact]
        public void Row11_LaydelAndLaymrg_AllowDefpoints_AndWarnAboutBlockDefinitions()
        {
            string blk1 = TestDrawings.Block("BLK1", TestDrawings.Line(0, 0, 10, 0, "L_B"));
            string blk2 = TestDrawings.Block("BLK2", TestDrawings.Line(0, 10, 10, 10, "L_B"));
            DxfDatabase db = TestDrawings.Drawing(
                TestDrawings.Layer("L1", 1) + TestDrawings.Layer("L_B", 2) + TestDrawings.Layer("Defpoints", 7),
                blk1 + blk2,
                TestDrawings.Line(0, 0, 10, 0, "L1", handle: "A1"),
                TestDrawings.Line(0, 20, 10, 20, "Defpoints", handle: "A2")
            );
            CadDocument doc = CadDocument.From(db, "laydel.dxf");
            CadCommandSession session = StartSession(doc);

            // -LAYDEL warns about 2 block definitions referencing L_B.
            Run(session, "-LAYDEL", "Name", "L_B", Enter);
            Assert.Contains(
                "There are 2 block definition(s) which reference the layer(s) you are deleting.",
                session.History
            );
            Assert.Contains(
                "The block(s) will be redefined and the entities referencing the layer(s)",
                session.History
            );
            Assert.Contains("will be removed from the block definition(s).", session.History);
            Run(session, "No");

            // -LAYMRG warns about 2 block definitions referencing L_B.
            Run(session, "-LAYMRG", "Name", "L_B", Enter, "Name", "L1");
            Assert.Contains(
                "There are 2 block definition(s) which reference the layer(s) you are merging.",
                session.History
            );
            Assert.Contains("will be changed to reference layer \"L1\".", session.History);
            Run(session, "No");

            // -LAYMRG allows merging Defpoints into L1.
            Run(session, "-LAYMRG", "Name", "Defpoints", Enter, "Name", "L1", "Yes");
            Assert.False(doc.Database.LayerTable.Has("Defpoints"));
            Assert.Equal("L1", doc.FindEntity("A2").Layer);

            // Re-add Defpoints and delete it with -LAYDEL.
            Assert.True(CadLayerEditor.Add(doc, "Defpoints").Succeeded);
            Run(session, "-LAYDEL", "Name", "Defpoints", Enter, "Yes");
            Assert.False(doc.Database.LayerTable.Has("Defpoints"));
        }

        // --- Row 13 ---

        [Fact]
        public void Row13_LayerStateSave_ExistingName_RejectsAndReprompts()
        {
            CadDocument doc = Blank();
            Assert.True(CadLayerEditor.Add(doc, "L1").Succeeded);
            CadCommandSession session = StartSession(doc);
            Run(session, "-LAYER", "stAte", "Save", "ST1", Enter);

            Run(session, "Save", "ST1");
            Assert.Equal("Layer state \"ST1\" already exists.", session.History.Last());
            Assert.Equal("Enter new layer state name:", session.PromptText);
            Assert.DoesNotContain(session.History, line => line.Contains("Overwrite?"));
            Run(session, Enter, Enter, Enter);
        }

        // --- Row 14 ---

        [Fact]
        public void Row14_LayerDescription_PromptHasSelectObjectsAndStarDefault()
        {
            CadDocument doc = LayersDoc();
            CadCommandSession session = StartSession(doc);

            Run(session, "-LAYER", "Description", "Desc Star");
            Assert.Equal(
                "Enter name list of layer(s) to apply description or <select objects>:  <*>:",
                session.PromptText
            );
            Run(session, Enter, Enter);

            Assert.Equal("Desc Star", doc.Database.LayerTable["0"].Description);
            Assert.Equal("Desc Star", doc.Database.LayerTable["L1"].Description);
            Assert.Equal("Desc Star", doc.Database.LayerTable["L2"].Description);
        }

        // --- Row 15 ---

        [Fact]
        public void Row15_LayerMaterialAndReconcile_MatchAutoCadPromptsAndState()
        {
            CadDocument doc = Blank();
            Assert.True(CadLayerEditor.Add(doc, "L1").Succeeded);
            Assert.True(CadLayerEditor.Add(doc, "L2").Succeeded);
            CadCommandSession session = StartSession(doc);

            // -LAYER MATerial: ? lists Global; unknown material refused & reprompted; Global applied to L1.
            Run(session, "-LAYER", "MATerial");
            Assert.Equal("Enter material name or [?] <Global>:", session.PromptText);
            Run(session, "?");
            Assert.Equal("Enter material name(s) to list <*>:", session.PromptText);
            Run(session, "*");
            Assert.Contains("Material names:", session.History);
            Assert.Contains("\"Global\"", session.History);

            Run(session, "MATerial", "NO_SUCH_MAT");
            Assert.Equal("Cannot find material \"NO_SUCH_MAT\".", session.History.Last());
            Assert.Equal("Enter material name or [?] <Global>:", session.PromptText);
            Run(session, "Global");
            Assert.Equal("Enter name list of layer(s) for material \"Global\" <0>:", session.PromptText);
            Run(session, "L1");
            Assert.False(
                session.History.Any(l => l.Contains("is not available here")),
                "MATerial should not print unavailable message."
            );

            // -LAYER rEconcile: lists unreconciled layers, reconciles L1, then all, then says none left.
            Run(session, "rEconcile");
            Assert.Equal(
                "Enter name list of layer(s) to turn reconcile or <select objects> or [?]:",
                session.PromptText
            );
            Run(session, "?");
            Assert.Contains("Unreconciled Layers", session.History);
            Assert.Contains("\"L1\"", session.History);

            Run(session, "rEconcile", "L1");
            Run(session, "rEconcile", "?");
            int heading = session.History.ToList().LastIndexOf("Unreconciled Layers");
            Assert.DoesNotContain("\"L1\"", session.History.Skip(heading));
            Assert.Contains("\"L2\"", session.History.Skip(heading));

            Run(session, "rEconcile", "*");
            Run(session, "rEconcile");
            Assert.Equal("No unreconciled layers in drawing.", session.History.Last());
            Run(session, Enter);
        }

        // --- Row 16 ---

        [Fact]
        public void Row16_ChpropAndChangeLayer_RefuseXrefDependentLayer()
        {
            DxfDatabase db = TestDrawings.Drawing(
                TestDrawings.Layer("L1", 1)
                    + TestDrawings.Layer("L2", 2)
                    + TestDrawings.Layer("L3", 3)
                    + TestDrawings.Layer("xrefsrc|XLAY", 7),
                null,
                TestDrawings.Line(0, 10, 10, 10, "L1", handle: "A1")
            );
            db.LayerTable["xrefsrc|XLAY"].SetDependent(true, true);
            CadDocument doc = CadDocument.From(db, "xdep.dxf");

            CadCommandSession session = StartSession(doc);

            Run(session, "CHPROP", new[] { "A1" }, Enter, "LAyer", "xrefsrc|XLAY");
            Assert.Equal("Invalid layer name.", session.History.Last());
            Assert.Equal("L1", doc.FindEntity("A1").Layer);
            Run(session, "L2", Enter);
            Assert.Equal("L2", doc.FindEntity("A1").Layer);

            Run(session, "CHANGE", new[] { "A1" }, Enter, "Properties", "LAyer", "xrefsrc|XLAY");
            Assert.Equal("Invalid layer name.", session.History.Last());
            Assert.Equal("L2", doc.FindEntity("A1").Layer);
            Run(session, "L3", Enter);
            Assert.Equal("L3", doc.FindEntity("A1").Layer);
        }

        // --- Row 20 ---

        [Fact]
        public void Row20_LayerSetAndMake_FrozenLayer_WritesAutoCadMessage()
        {
            CadDocument doc = LayersDoc();
            Assert.True(CadLayerEditor.SetFrozen(doc, "L2", true).Succeeded);
            CadCommandSession session = StartSession(doc);

            Run(session, "-LAYER", "Set", "L2");
            Assert.Equal("Layer \"L2\" is frozen.  Cannot be current layer until thawed.", session.History.Last());
            Assert.Equal("0", doc.Database.Clayer);

            Run(session, "Make", "L2");
            Assert.Equal("Layer \"L2\" is frozen.  Cannot be current layer until thawed.", session.History.Last());
            Assert.Equal("0", doc.Database.Clayer);
            Run(session, Enter);
        }

        // --- Row 22 ---

        [Fact]
        public void Row22_LayerLtypeQuestion_NoMatch_WritesNoMatchingLinetypeNamesFound()
        {
            CadDocument doc = LayersDoc();
            CadCommandSession session = StartSession(doc);

            Run(session, "-LAYER", "Ltype", "?", "NO_SUCH*", Enter);
            Assert.Contains("---------------- ------------------  No matching linetype names found.", session.History);
        }

        // --- Round 2 ---

        [Fact]
        public void Round2_Finding1_LayisoInLayoutViewport_DefaultFreezesInViewport_AndSettingsOffTurnsLayersOff()
        {
            CadDocument doc = Blank();
            Assert.True(CadLayerEditor.Add(doc, "WALLS").Succeeded);
            Assert.True(CadLayerEditor.Add(doc, "OTHER").Succeeded);

            var wallLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)) { Layer = "WALLS" };
            var otherLine = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(20, 10, 0)) { Layer = "OTHER" };
            doc.Database.ModelSpace.AppendEntity(wallLine);
            doc.Database.ModelSpace.AppendEntity(otherLine);
            doc = CadDocument.From(doc.Database, "layiso-vp.dxf");

            CadCommandSession session = StartSession(doc);
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            doc.CurrentSpace = layout;
            Run(session, "MVIEW", P(10, 10), P(190, 140));
            Run(session, "MSPACE");
            DxfViewport viewport = doc.ActiveViewport;
            Assert.NotNull(viewport);

            DxfLayerTableRecord other = doc.Database.LayerTable["OTHER"];

            // The default LAYISO setting is Viewports=Vpfreeze, as AutoCAD 2021 shows on a profile that never set it (probe lay10):
            // it VP-freezes OTHER in the active viewport without turning it off globally.
            Run(session, "LAYISO", new[] { wallLine.Handle }, Enter);
            Assert.Contains("Current setting: Hide layers, Viewports=Vpfreeze", session.History);
            Assert.False(other.IsOff);
            Assert.True(viewport.IsLayerFrozenInViewport(other));

            Run(session, "LAYUNISO");
            Assert.False(viewport.IsLayerFrozenInViewport(other));
            Assert.NotNull(doc.ActiveViewport);

            // Settings -> Off -> Off: turns OTHER off globally and does NOT VP-freeze it.
            Run(session, "LAYISO", "Settings", "Off", "Off", new[] { wallLine.Handle }, Enter);
            Assert.True(other.IsOff);
            Assert.False(viewport.IsLayerFrozenInViewport(other));

            Run(session, "LAYUNISO");
            Assert.False(viewport.IsLayerFrozenInViewport(other));
        }

        [Fact]
        public void Round2_Finding2_LockedLayerFading_CadRenderDoesNotFade()
        {
            DxfDatabase db = TestDrawings.Drawing(
                TestDrawings.Layer("LOCKED", 1),
                null,
                TestDrawings.Line(10, 50, 190, 50, "LOCKED", handle: "A1")
            );
            db.LayerTable["LOCKED"].IsLocked = true;
            CadDocument doc = CadDocument.From(db, "cadrender-locked.dxf");

            byte PeakRed(CadRenderImage image)
            {
                byte peak = 0;

                for (int i = 0; i < image.Rgb.Length; i += 3)
                {
                    if (image.Rgb[i] > peak)
                    {
                        peak = image.Rgb[i];
                    }
                }

                return peak;
            }

            var renderOptions = new CadRenderOptions
            {
                Width = 200,
                Height = 100,
                Background = 0x000000,
            };
            // CadRender sets the process-wide letter measure to Skia's; the other UnitTest classes expect it unset.
            Func<string, bool, bool, string, double> measure = CadTrueTypeFonts.MeasureWidth;
            byte at50;
            byte at0;

            try
            {
                doc.LayerLockFadeControl = 50;
                at50 = PeakRed(CadRender.Draw(doc, renderOptions));
                doc.LayerLockFadeControl = 0;
                at0 = PeakRed(CadRender.Draw(doc, renderOptions));
            }
            finally
            {
                CadTrueTypeFonts.MeasureWidth = measure;
            }

            Assert.Equal(at0, at50);
            Assert.True(at50 >= 120, $"Expected unfaded red pixel in CadRender, got {at50}.");
        }

        [Fact]
        public void Round2_Finding3_ReconcileWritesAutoCad280And290Xrecord_AndAgreesWithUnreconciledFilter()
        {
            CadDocument doc = Blank();
            Assert.True(CadLayerEditor.Add(doc, "L1").Succeeded);
            Assert.True(CadLayerEditor.Add(doc, "L2").Succeeded);
            CadCommandSession session = StartSession(doc);

            // Before reconciling, Unreconciled New Layers agrees with -LAYER rEconcile ?.
            Assert.Contains(
                "L1",
                CadLayerFilters.Visible(doc.Database, new[] { "Unreconciled New Layers" }, false, null)
            );
            Assert.Contains(
                "L2",
                CadLayerFilters.Visible(doc.Database, new[] { "Unreconciled New Layers" }, false, null)
            );

            Run(session, "-LAYER", "rEconcile", "L1", Enter);

            DxfLayerTableRecord l1 = doc.Database.LayerTable["L1"];
            Assert.NotNull(l1.ExtensionDictionary);
            var xrec = Assert.IsType<DxfXrecord>(l1.ExtensionDictionary.GetAt("ADSK_XREC_LAYER_RECONCILED"));
            Assert.Contains(xrec.Data, g => g.TypeCode == 290 && g.Value.Trim() == "1");
            Assert.DoesNotContain(xrec.Data, g => g.TypeCode == 70);
            string dxf = doc.Database.ToText();
            Assert.Contains("AcDbXrecord\n280\n1\n290\n1\n", dxf.Replace("\r\n", "\n"));

            // After reconciling L1, Unreconciled New Layers excludes L1 and still includes L2.
            var remaining = CadLayerFilters.Visible(doc.Database, new[] { "Unreconciled New Layers" }, false, null);
            Assert.DoesNotContain("L1", remaining);
            Assert.Contains("L2", remaining);
        }

        [Fact]
        public void Round2_Finding5_LayerMaterialOnBlankDrawing_CreatesMaterialDictionaryAndWritesGroup347()
        {
            CadDocument doc = Blank();
            Assert.True(CadLayerEditor.Add(doc, "L1").Succeeded);
            Assert.Null(doc.Database.MaterialDictionary);

            CadCommandSession session = StartSession(doc);
            Run(session, "-LAYER", "MATerial", "Global", "L1", Enter);

            DxfDBDictionary materials = doc.Database.MaterialDictionary;
            Assert.NotNull(materials);
            Assert.True(materials.Contains("ByBlock"));
            Assert.True(materials.Contains("ByLayer"));
            Assert.True(materials.Contains("Global"));

            string globalHandle = materials.GetAt("Global").Handle;
            string dxf = doc.Database.ToText().Replace("\r\n", "\n");
            Assert.Contains("\n347\n" + globalHandle + "\n", dxf);
        }

        [Fact]
        public void Round2_Finding6_SetvarClayerFrozenLayer_WritesAutoCadInvalidMessages_WhileLayerSetKeepsFrozenMessage()
        {
            CadDocument doc = Blank();
            Assert.True(CadLayerEditor.Add(doc, "L2").Succeeded);
            Assert.True(CadLayerEditor.SetFrozen(doc, "L2", true).Succeeded);
            CadCommandSession session = StartSession(doc);

            Run(session, "SETVAR", "CLAYER", "L2");
            Assert.False(session.IsRunning);
            Assert.Equal("0", doc.Database.Clayer);
            Assert.Equal("Cannot set CLAYER to that value.", session.History[session.History.Count - 2]);
            Assert.Equal("*Invalid*", session.History.Last());

            Run(session, "CLAYER", "L2");
            Assert.False(session.IsRunning);
            Assert.Equal("0", doc.Database.Clayer);
            Assert.Equal("Cannot set CLAYER to that value.", session.History[session.History.Count - 2]);
            Assert.Equal("*Invalid*", session.History.Last());

            // -LAYER Set still keeps its own AutoCAD message.
            Run(session, "-LAYER", "Set", "L2");
            Assert.Equal("Layer \"L2\" is frozen.  Cannot be current layer until thawed.", session.History.Last());
            Run(session, Enter);
        }
    }
}
