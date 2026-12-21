using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Layouts and viewports (fix3-fp4), each measured in AutoCAD 2021's console: ZOOM, PAN and a view given to a locked
    /// viewport that VPMAX has maximized (the view moves in model space, no switch to Paper space, VPMIN puts the view back);
    /// a click on the clip boundary of a clipped viewport taken for the viewport by VPCLIP, VPSCALE, VPMAX and VPLAYER ?;
    /// the annotation scale of a viewport made through <see cref="CadLayouts.AddViewport"/>; layer states that keep the layers
    /// of external references and a viewport's freeze and overrides.
    /// </summary>
    public sealed class LayoutViewportFp4Tests
    {
        private static readonly DxfColor Yellow = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2);

        /// <summary>
        /// A rectangle from (0, 0) to (2 000, 1 000) in model space, and on Layout1 two viewports, 200 by 100 about (110, 60) and
        /// 60 by 60 about (300, 60), each showing it at 1:10 about its middle; a canvas of 1 000 by 600 pixels over the sheet.
        /// </summary>
        private static CadDocument TwoViewports(out CadCommandSession session, out string first, out string second)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "MV", P(270, 30), P(330, 90));
            first = All<DxfViewport>(document.CurrentSpace)[All<DxfViewport>(document.CurrentSpace).Count - 2].Handle;
            second = All<DxfViewport>(document.CurrentSpace).Last().Handle;
            var view = new CadView(1000, 600);
            view.ZoomTo(new DisplayBox(0, 0, 400, 240), 0.0);
            session.View = view;
            return document;
        }

        private static void Succeeds(CadEditResult result) => Assert.True(result.Succeeded, result.Message);

        private static DxfViewport Viewport(CadDocument document, string handle) =>
            Entity<DxfViewport>(document, handle);

        // ---- LP-12: a maximized viewport whose display is locked ----

        [Fact]
        public void ZoomExtents_InAMaximizedLockedViewport_ZoomsModelSpaceAndSaysNothingOfPaperSpace()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out _);
            Viewport(document, first).Locked = true;
            Run(session, "VPMAX", (object)new[] { first });
            Assert.Equal(first, document.MaximizedViewportHandle);
            double heightBefore = Viewport(document, first).ViewHeight;
            DisplayBox paperBefore = session.View.VisibleBox;
            int historyBefore = session.History.Count;

            Run(session, "ZOOM", "E");

            Assert.False(session.IsRunning);
            string[] added = session.History.Skip(historyBefore).ToArray();
            Assert.DoesNotContain("Viewport is view-locked. Switching to Paper space.", added);
            Assert.DoesNotContain("Switching back to Model space.", added);
            Assert.NotEqual(heightBefore, Viewport(document, first).ViewHeight, 6);
            Assert.Equal(paperBefore.Width, session.View.VisibleBox.Width, 9);
            Assert.Equal(paperBefore.MinX, session.View.VisibleBox.MinX, 9);
            Assert.True(Viewport(document, first).Locked);
        }

        [Fact]
        public void ZoomExtents_InALockedViewportNotMaximized_StillSwitchesToPaperSpace()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out _);
            Viewport(document, first).Locked = true;
            Assert.True(document.EnterViewport(first));
            double heightBefore = Viewport(document, first).ViewHeight;
            int historyBefore = session.History.Count;

            Run(session, "ZOOM", "E");

            Assert.Contains(
                "Viewport is view-locked. Switching to Paper space.",
                session.History.Skip(historyBefore).ToArray()
            );
            Assert.Equal(heightBefore, Viewport(document, first).ViewHeight, 9);
        }

        [Fact]
        public void TheViewOfALockedViewport_IsGivenOnlyWhileVpmaxHasItMaximized_AndVpminPutsItBack()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out _);
            DxfViewport viewport = Viewport(document, first);
            GeoPoint2 center = viewport.ViewCenter;
            double height = viewport.ViewHeight;
            viewport.Locked = true;

            CadEditResult refused = document.SetViewportView(first, new GeoPoint2(500, 300), 400.0, "ZOOM");
            Assert.False(refused.Succeeded);
            Assert.Equal(height, viewport.ViewHeight, 9);

            Run(session, "VPMAX", (object)new[] { first });
            CadEditResult given = document.SetViewportView(first, new GeoPoint2(500, 300), 400.0, "ZOOM");
            Assert.True(given.Succeeded);
            Assert.Equal(400.0, viewport.ViewHeight, 9);

            Run(session, "-PAN", P(0, 0), P(5, 5));
            Assert.False(session.IsRunning);
            Assert.NotEqual(500.0, viewport.ViewCenter.X, 6);

            Run(session, "VPMIN");
            Assert.Equal(center.X, viewport.ViewCenter.X, 6);
            Assert.Equal(center.Y, viewport.ViewCenter.Y, 6);
            Assert.Equal(height, viewport.ViewHeight, 6);
            Assert.True(viewport.Locked);
        }

        // ---- LP-13: the clip boundary of a clipped viewport is the viewport ----

        /// <summary>The first viewport of <see cref="TwoViewports"/> clipped to a triangle; the handle of its boundary.</summary>
        private static string Clipped(CadDocument document, CadCommandSession session, string viewport)
        {
            Run(session, "VPCLIP", (object)new[] { viewport });
            Run(session, Enter, P(30, 30), P(190, 30), P(110, 90), Enter);
            DxfEntity boundary = Viewport(document, viewport).NonRectClipEntity;
            Assert.NotNull(boundary);
            return boundary.Handle;
        }

        [Fact]
        public void Vpclip_TakesAClickOnTheBoundaryOfAClippedViewportForTheViewport()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out _);
            string boundary = Clipped(document, session, first);
            int historyBefore = session.History.Count;

            Run(session, "VPCLIP", (object)new[] { boundary });

            Assert.DoesNotContain("Object selected was not a viewport.", session.History.Skip(historyBefore).ToArray());
            Assert.Equal("Select clipping object or [Polygonal/Delete] <Polygonal>:", session.PromptText);
            Run(session, "Delete");
            Assert.Null(Viewport(document, first).NonRectClipEntity);
        }

        [Fact]
        public void Vpmax_TakesAClickOnTheBoundaryOfAClippedViewportForTheViewport()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out _);
            string boundary = Clipped(document, session, first);

            Run(session, "VPMAX");
            Assert.Equal("Select a viewport to maximize:", session.PromptText);
            Run(session, (object)new[] { boundary });

            Assert.False(session.IsRunning);
            Assert.Equal(first, document.MaximizedViewportHandle);
        }

        [Fact]
        public void VpLayerList_TakesAClickOnTheBoundaryOfAClippedViewportForTheViewport()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out _);
            string boundary = Clipped(document, session, first);
            int historyBefore = session.History.Count;

            Run(session, "VPLAYER", "?", (object)new[] { boundary });

            string[] added = session.History.Skip(historyBefore).ToArray();
            Assert.DoesNotContain("The object selected is not a viewport.", added);
            Assert.Contains("Layers currently frozen in viewport " + Viewport(document, first).Number + ":", added);
        }

        [Fact]
        public void Vpscale_TakesAClickOnTheBoundaryOfAClippedViewportForTheViewport()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out _);
            string boundary = Clipped(document, session, first);
            int historyBefore = session.History.Count;

            Run(session, "VPSCALE", (object)new[] { boundary });

            string[] added = session.History.Skip(historyBefore).ToArray();
            Assert.DoesNotContain("The object selected is not a viewport.", added);
            Assert.Contains("PS:MS == 1:10", added);
        }

        [Fact]
        public void TheViewportAClickPicks_IsTheOneAClippedViewportAndItsBoundaryAreSelectedAs()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out _);
            string boundary = Clipped(document, session, first);

            // Selecting a clipped viewport takes its boundary too ("2 found"): the Layer manager's VP columns and the status bar's
            // viewport scale work on the one viewport the two are.
            document.Selection.Set(new[] { first, boundary });

            Assert.Equal(first, CadViewportLayerEditor.TargetViewport(document)?.Handle);
        }

        [Fact]
        public void ViewportOf_GivesTheViewportOfAViewportOfItsBoundaryAndNothingForAnyOtherObject()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out string second);
            string boundary = Clipped(document, session, first);
            string rectangle = All<DxfEntity>(document.ModelSpace).First().Handle;

            Assert.Equal(first, CadViewportClips.ViewportOf(document, first).Handle);
            Assert.Equal(first, CadViewportClips.ViewportOf(document, boundary).Handle);
            Assert.Equal(second, CadViewportClips.ViewportOf(document, second).Handle);
            Assert.Null(CadViewportClips.ViewportOf(document, rectangle));
            Assert.Null(CadViewportClips.ViewportOf(document, "FFFFFF"));
            Assert.Null(CadViewportClips.ViewportOf(document, null));
        }

        // ---- LP-14: the annotation scale of a viewport made with a scale ----

        /// <summary>A drawing from the metric template, which lists the annotation scales (1:50, 1:100, 2:1 ...) AutoCAD lists.</summary>
        private static CadDocument Metric() => CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");

        [Theory]
        [InlineData("1:50")]
        [InlineData("1:100")]
        [InlineData("2:1")]
        public void AddViewport_GivesTheViewportTheAnnotationScaleOfTheScaleAskedFor(string scale)
        {
            CadDocument document = Metric();
            Assert.Equal("1:1", document.Database.Cannoscale);

            string handle = CadLayouts.AddViewport(
                document,
                "Layout1",
                new[] { 10.0, 10.0, 210.0, 110.0 },
                scale,
                null,
                null
            );

            Assert.Equal(scale, CadAnnotationScale.ViewportScaleName(document.Database, Viewport(document, handle)));
        }

        [Fact]
        public void AddViewport_KeepsCannoscaleForAScaleTheDrawingDoesNotList()
        {
            CadDocument document = Metric();

            string handle = CadLayouts.AddViewport(
                document,
                "Layout1",
                new[] { 10.0, 10.0, 210.0, 110.0 },
                "1:37",
                null,
                null
            );

            Assert.Equal("1:1", CadAnnotationScale.ViewportScaleName(document.Database, Viewport(document, handle)));
        }

        // ---- F-12: layer states ----

        /// <summary>
        /// A drawing of an external reference's layer as AutoCAD 2021 writes it: grid|GRID, flagged 48 (dependent, resolved) and
        /// green.
        /// </summary>
        private static CadDocument WithXrefLayer(out DxfLayerTableRecord layer)
        {
            string text = CadTemplate.CreateMetric().ToText();
            int table = text.IndexOf("  0\nTABLE\n  2\nLAYER\n", StringComparison.Ordinal);
            int end = text.IndexOf("  0\nENDTAB\n", table, StringComparison.Ordinal);
            const string Record =
                "  0\nLAYER\n  5\nFFF1\n330\n2\n100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n  2\ngrid|GRID\n 70\n48\n 62\n3\n  6\nContinuous\n370\n-3\n";
            CadDocument document = CadDocument.From(DxfDatabase.Parse(text.Insert(end, Record)), "host.dxf");
            layer = document.Database.LayerTable["grid|GRID"];
            Assert.True(layer.IsDependent);
            return document;
        }

        [Fact]
        public void ALayerStateSaved_KeepsTheLayersOfExternalReferences_AndRestoresThem()
        {
            CadDocument document = WithXrefLayer(out DxfLayerTableRecord grid);
            CadCommandSession session = Session(document);

            Run(session, "-LAYER", "stAte", "Save", "Plan", Enter, Enter, Enter);

            DxfXrecord record = CadLayerStates.Find(document.Database, "Plan");
            string[] saved = CadLayerStates.Layers(document.Database, record.Data).Select(l => l.Key).ToArray();
            Assert.Contains("grid|GRID", saved);

            grid.ColorIndex = 5;
            grid.IsLocked = true;
            Run(session, "-LAYER", "stAte", "Restore", "Plan", Enter, Enter);

            Assert.Equal(3, grid.ColorIndex);
            Assert.False(grid.IsLocked);
        }

        /// <summary>
        /// TwoViewports with the layer DIM: in the first viewport worked through DIM is frozen and drawn yellow, as AutoCAD 2021
        /// saved them in a state of its own (flag 32 of the layer, colour 2).
        /// </summary>
        private static CadDocument ViewportOverrides(out CadCommandSession session, out string first, out string second)
        {
            CadDocument document = TwoViewports(out session, out first, out second);
            Assert.True(CadLayerEditor.Add(document, "DIM").Succeeded);
            Assert.True(CadViewportLayerEditor.SetFrozen(document, new[] { first }, new[] { "DIM" }, true).Succeeded);
            Assert.True(CadViewportLayerEditor.SetColor(document, first, "DIM", Yellow).Succeeded);
            return document;
        }

        private static List<DxfTypedValue> LayerGroups(CadDocument document, string state, string layer) =>
            CadLayerStates
                .Layers(document.Database, CadLayerStates.Find(document.Database, state).Data)
                .Single(l => string.Equals(l.Key, layer, StringComparison.OrdinalIgnoreCase))
                .Value;

        [Fact]
        public void ALayerStateSavedThroughAViewport_KeepsTheFreezeAndTheOverridesThere()
        {
            CadDocument document = ViewportOverrides(out CadCommandSession session, out string first, out _);
            Assert.True(document.EnterViewport(first));

            Run(session, "-LAYER", "stAte", "Save", "Vp", Enter, Enter, Enter);

            List<DxfTypedValue> dim = LayerGroups(document, "Vp", "DIM");
            Assert.Equal(
                CadLayerStates.FrozenInViewport,
                CadLayerStates.Whole(dim, 90) & CadLayerStates.FrozenInViewport
            );
            Assert.Equal(2, CadLayerStates.Whole(dim, 62));
            Assert.False(document.Database.LayerTable["DIM"].IsFrozen);
        }

        [Fact]
        public void ALayerStateSavedThroughAViewport_KeepsGroup1AsTheOwnColourOfTheLayer()
        {
            CadDocument document = ViewportOverrides(out CadCommandSession session, out string first, out _);
            Assert.True(document.EnterViewport(first));

            Run(session, "-LAYER", "stAte", "Save", "Vp", Enter, Enter, Enter);

            // AutoCAD 2021's record of a layer 7 drawn yellow in the viewport: 62 2 and the plot style Color_7.
            List<DxfTypedValue> dim = LayerGroups(document, "Vp", "DIM");
            Assert.Equal(2, CadLayerStates.Whole(dim, 62));
            Assert.Equal("Color_7", CadLayerStates.Text(dim, 1));
        }

        [Fact]
        public void ALayerStateSavedThroughAViewport_KeepsTheLinetypeLineweightAndTransparencyThere()
        {
            CadDocument document = Metric();
            document.Database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "DASHED" });
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string handle = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;
            Assert.True(CadLayerEditor.Add(document, "DIM").Succeeded);
            Succeeds(CadViewportLayerEditor.SetLinetype(document, handle, "DIM", "DASHED"));
            Succeeds(CadViewportLayerEditor.SetLineWeight(document, handle, "DIM", DxfLineWeight.LineWeight050));
            Succeeds(CadViewportLayerEditor.SetTransparency(document, handle, "DIM", new DxfTransparency(127)));
            Assert.True(document.EnterViewport(handle));

            Run(session, "-LAYER", "stAte", "Save", "Vp", Enter, Enter, Enter);

            // As AutoCAD 2021 saved a layer with a viewport's DASHED, 0.50 mm and 50 per cent: 331 the linetype, 370 50, 440 0x0200007F.
            List<DxfTypedValue> dim = LayerGroups(document, "Vp", "DIM");
            Assert.Equal(50, CadLayerStates.Whole(dim, 370));
            Assert.Equal(0x0200007F, CadLayerStates.Whole(dim, 440));
            Assert.Equal("DASHED", CadLayerStates.LinetypeOf(document.Database, dim));
        }

        [Fact]
        public void TheLayerOfAnExternalReference_IsSavedWithItsGroup93_AfterTheLineweight()
        {
            CadDocument document = WithXrefLayer(out DxfLayerTableRecord grid);
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "stAte", "Save", "Plan", Enter, Enter, Enter);

            List<DxfTypedValue> groups = LayerGroups(document, "Plan", "grid|GRID");
            Assert.Equal(0, CadLayerStates.Whole(groups, 93));
            Assert.Equal(new short[] { 90, 62, 370, 93, 331, 1, 440 }, groups.Select(g => g.TypeCode).ToArray());

            // A colour changed in the drawing is 272 there, as AutoCAD 2021 wrote it.
            CadXrefLayers.Mark(grid, CadXrefLayers.Color);
            Run(session, "-LAYER", "stAte", "Save", "Plan2", Enter, Enter, Enter);
            Assert.Equal(272, CadLayerStates.Whole(LayerGroups(document, "Plan2", "grid|GRID"), 93));
        }

        [Fact]
        public void TheStateEditor_KeepsTheFlagOfALayerFrozenInTheViewport_UntilTheFreezeIsChanged()
        {
            CadDocument document = ViewportOverrides(out CadCommandSession session, out string first, out _);
            Assert.True(document.EnterViewport(first));
            Run(session, "-LAYER", "stAte", "Save", "Vp", Enter, Enter, Enter);
            DxfXrecord record = CadLayerStates.Find(document.Database, "Vp");
            CadLayerStateEdit edit = CadLayerStateEdit.Read(document.Database, "Vp", record);
            CadLayerStateLayer dim = edit.Layers.Single(l => l.Name == "DIM");
            Assert.True(dim.IsFrozen);

            int Flags() =>
                CadLayerStates.Whole(
                    CadLayerStates.Layers(document.Database, edit.Data(record)).Single(l => l.Key == "DIM").Value,
                    90
                );

            Assert.Equal(CadLayerStates.FrozenInViewport, Flags() & CadLayerStates.FrozenFlags);

            // Put back as it was, the flag is as it was; given to a layer that was not frozen, the state's own 2.
            dim.IsFrozen = false;
            Assert.Equal(0, Flags() & CadLayerStates.FrozenFlags);
            dim.IsFrozen = true;
            Assert.Equal(CadLayerStates.FrozenInViewport, Flags() & CadLayerStates.FrozenFlags);
            edit.Layers.Single(l => l.Name == "0").IsFrozen = true;
            Assert.Equal(2, ZeroFlags() & CadLayerStates.FrozenFlags);

            int ZeroFlags() =>
                CadLayerStates.Whole(
                    CadLayerStates.Layers(document.Database, edit.Data(record)).Single(l => l.Key == "0").Value,
                    90
                );
        }

        [Fact]
        public void ALayerStateSavedOnThePaper_KeepsTheLayersAsTheyAre()
        {
            CadDocument document = ViewportOverrides(out CadCommandSession session, out _, out _);

            Run(session, "-LAYER", "stAte", "Save", "Sheet", Enter, Enter, Enter);

            List<DxfTypedValue> dim = LayerGroups(document, "Sheet", "DIM");
            Assert.Equal(0, CadLayerStates.Whole(dim, 90) & CadLayerStates.FrozenInViewport);
            Assert.Equal(7, CadLayerStates.Whole(dim, 62));
        }

        [Fact]
        public void ALayerStateOfAViewport_RestoredPlain_FreezesAndRecoloursTheLayers_AsAutoCADDoes()
        {
            CadDocument document = ViewportOverrides(
                out CadCommandSession session,
                out string first,
                out string second
            );
            Assert.True(document.EnterViewport(first));
            Run(session, "-LAYER", "stAte", "Save", "Vp", Enter, Enter, Enter);
            document.LeaveViewport();
            DxfLayerTableRecord dim = document.Database.LayerTable["DIM"];
            Assert.False(dim.IsFrozen);
            Assert.Equal(7, dim.ColorIndex);

            Run(session, "-LAYER", "stAte", "Restore", "Vp", Enter, Enter);

            // As AutoCAD 2021 restored it: the layer frozen in the drawing, in the colour the viewport showed it.
            Assert.True(dim.IsFrozen);
            Assert.Equal(2, dim.ColorIndex);
            Assert.False(Viewport(document, second).IsLayerFrozenInViewport(dim));
        }

        [Fact]
        public void ALayerStateOfAViewport_RestoredAsOverridesInAnother_FreezesTheLayerThere()
        {
            CadDocument document = ViewportOverrides(
                out CadCommandSession session,
                out string first,
                out string second
            );
            Assert.True(document.EnterViewport(first));
            Run(session, "-LAYER", "stAte", "Save", "Vp", Enter, Enter, Enter);
            document.LeaveViewport();
            DxfLayerTableRecord dim = document.Database.LayerTable["DIM"];
            DxfViewport other = Viewport(document, second);
            Assert.False(other.IsLayerFrozenInViewport(dim));

            CadLayerStates.RestoreAsOverrides(document.Database, "Vp", other, false);

            Assert.True(other.IsLayerFrozenInViewport(dim));
            Assert.False(dim.IsFrozen);
            Assert.True(dim.GetViewportOverrides(other).IsColorOverridden);
            Assert.Equal(2, dim.GetViewportOverrides(other).Color.ColorIndex);
        }

        // ---- F-26, F-27: measured in AutoCAD 2021, which asks again ----

        [Fact]
        public void DraworderAbove_EnterAtTheReferenceObjects_AsksAgain_AsAutoCADDoes()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", P(0, 0), "10");
            Run(session, "CIRCLE", P(5, 0), "10");
            Run(session, "DRAWORDER", "L", Enter, "Above objects");
            Assert.Equal("Select reference objects:", session.PromptText);

            Run(session, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Select reference objects:", session.PromptText);
            Run(session, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Select reference objects:", session.PromptText);
        }

        [Fact]
        public void VpLayerRemoveOverrides_EnterAtTheOptions_SaysInvalidAndAsksAgain_AsAutoCADDoes()
        {
            CadDocument document = TwoViewports(out CadCommandSession session, out string first, out _);
            Assert.True(document.EnterViewport(first));
            int historyBefore = session.History.Count;

            Run(session, "VPLAYER", "reMoveoverrides", Enter);

            Assert.True(session.IsRunning);
            Assert.Contains("Invalid option keyword.", session.History.Skip(historyBefore).ToArray());
            Assert.StartsWith("Enter an option [Color/Ltype/LWeight/PStyle/TRansparency/All]", session.PromptText);
        }
    }
}
