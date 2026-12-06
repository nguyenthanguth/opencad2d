using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit18 findings in CadDocument, CadMake, CadOverkill,
    /// CadMassProperties, CadDimAssociation, and CadCenterMarks.
    /// </summary>
    public class Audit18DocTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfRegionShape Polygon(Tolerance tolerance, params double[] xy)
        {
            var curves = new List<DxfCurve>();
            int n = xy.Length / 2;

            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                curves.Add(
                    new DxfLine(new GeoPoint3(xy[2 * i], xy[2 * i + 1], 0), new GeoPoint3(xy[2 * j], xy[2 * j + 1], 0))
                );
            }

            return DxfRegionShape.Create(curves, null, tolerance);
        }

        private static DxfRegionShape Polygon(params double[] xy) => Polygon(Tolerance.Default, xy);

        // ---- HIGH ----

        // #3 (CancelGroup part): CancelGroup restores paper-space ViewHistory across CTAB switches;
        // note: Move() (U/REDO) intentionally clears paper-space ViewHistory on space switch per AutoCAD 2021 (view-restore-redo-l2.out).
        [Fact]
        public void CancelGroup_PreservesPaperViewHistoryAcrossCtabSwitch()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "views.dxf");
            CadSpace layout1 = doc.Spaces.First(s => !s.IsModel);

            Assert.True(doc.ShowSpace(layout1).Succeeded);
            var layoutView = new CadView(800, 600);
            layoutView.ZoomTo(new DisplayBox(0, 0, 297, 210), 0.0);
            layout1.ShownView = layoutView;

            // Establish a ZOOM Previous entry on Layout1.
            DisplayBox before = layoutView.VisibleBox;
            layoutView.ZoomTo(new DisplayBox(10, 10, 100, 80), 0.0);
            Assert.True(doc.RecordSpaceView(layout1, layoutView, before, "ZOOM", false).Succeeded);
            Assert.Single(doc.ViewHistory.Boxes(layout1));

            // CancelGroup of [View(Layout1), CTAB(Layout1->Model)] must restore Layout1 AND its prior ViewHistory.
            doc.BeginGroup("TEMP");
            DisplayBox prevBox = layoutView.VisibleBox;
            layoutView.ZoomTo(new DisplayBox(20, 20, 60, 50), 0.0);
            Assert.True(doc.RecordSpaceView(layout1, layoutView, prevBox, "ZOOM", false).Succeeded);
            Assert.True(doc.ShowSpace(doc.ModelSpace).Succeeded);
            doc.CancelGroup();

            Assert.Equal(layout1, doc.CurrentSpace);
            Assert.Single(doc.ViewHistory.Boxes(layout1));
        }

        // #9: CENTERMARK on a mirrored circle (Normal = (0,0,-1)) places INSERT at WCS center.
        [Fact]
        public void CenterMark_OnMirroredCircle_PlacesInsertAtWcsCenter()
        {
            var db = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(100, 50, 0), new GeoVector3(0, 0, -1), 20.0);
            db.ModelSpace.AppendEntity(circle);
            CadDocument doc = CadDocument.From(db, "cm.dxf");

            CadCommandSession session = Start(doc, "CENTERMARK", P(120, 50), Enter);
            Assert.False(session.IsRunning);

            DxfBlockReference insert = All<DxfBlockReference>(doc.ModelSpace).Single();
            Near(new GeoPoint3(100, 50, 0), insert.Position);
            Assert.Equal(-1.0, insert.Normal.Z, 6);

            // Follow after moving the mirrored circle must keep INSERT at the new WCS center.
            string circleHandle = circle.Handle;
            Assert.True(
                doc.ApplyEdit(
                    "MOVE",
                    new[] { new CadEditRecord(CadEditRecordKind.Transformed, circleHandle, "Move") },
                    s =>
                        s.Document.FindEntity(circleHandle)
                            .TransformBy(GeoTransform3.Translation(new GeoVector3(25, -10, 0)))
                ).Succeeded
            );

            DxfBlockReference movedInsert = All<DxfBlockReference>(doc.ModelSpace).Single();
            Near(new GeoPoint3(125, 40, 0), movedInsert.Position);
        }

        // #13: CadMake add_table and add_mleader succeed when CLAYER is locked and target layer is unlocked.
        [Fact]
        public void CadMake_AddTableAndAddMLeader_SucceedWhenClayerIsLockedAndTargetLayerIsUnlocked()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable["0"].IsLocked = true;
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "NOTES" });
            CadDocument doc = CadDocument.From(db, "make.dxf");

            IReadOnlyList<string> tableHandles = CadMake.Run(
                doc,
                "add_table",
                new CadMakeArgs()
                    .Set("at", new[] { 0.0, 0.0 })
                    .Set("columns", 2.0)
                    .Set("rows", 2.0)
                    .Set("layer", "NOTES")
                    .Set("color", 1.0)
                    .Set("cells", new[] { new[] { "Title" } })
            );
            var table = Assert.IsType<DxfTable>(doc.FindEntity(Assert.Single(tableHandles)));
            Assert.Equal("NOTES", table.Layer);
            Assert.Equal(1, table.ColorIndex);

            IReadOnlyList<string> leaderHandles = CadMake.Run(
                doc,
                "add_mleader",
                new CadMakeArgs()
                    .Set("arrow", new[] { 0.0, 0.0 })
                    .Set("landing", new[] { 20.0, 10.0 })
                    .Set("text", "Callout")
                    .Set("layer", "NOTES")
                    .Set("color", 3.0)
            );
            var leader = Assert.IsType<DxfMLeader>(doc.FindEntity(Assert.Single(leaderHandles)));
            Assert.Equal("NOTES", leader.Layer);
            Assert.Equal(3, leader.ColorIndex);

            // Nit (#13): add_table targeting a locked layer with cells refuses up front naming the layer.
            var lockedEx = Assert.Throws<InvalidOperationException>(() =>
                CadMake.Run(
                    doc,
                    "add_table",
                    new CadMakeArgs()
                        .Set("at", new[] { 10.0, 0.0 })
                        .Set("columns", 2.0)
                        .Set("rows", 2.0)
                        .Set("layer", "0")
                        .Set("cells", new[] { new[] { "Locked" } })
                )
            );
            Assert.Contains("\"0\"", lockedEx.Message);
        }

        // #14: CadMake edit_text refuses locked layer when setting style/justify only, and rejects undefined justify enum.
        [Fact]
        public void CadMake_EditText_RefusesLockedLayerForStyleAndRejectsUndefinedJustify()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "ALT" });
            var lockedText = new DxfDBText
            {
                TextString = "Hello",
                Height = 2.5,
                Position = new GeoPoint3(0, 0, 0),
                Layer = "LOCKED",
            };
            var freeText = new DxfDBText
            {
                TextString = "Free",
                Height = 2.5,
                Position = new GeoPoint3(10, 0, 0),
                Layer = "0",
            };
            db.ModelSpace.AppendEntity(lockedText);
            db.ModelSpace.AppendEntity(freeText);
            CadDocument doc = CadDocument.From(db, "text.dxf");

            Assert.Throws<InvalidOperationException>(() =>
                CadMake.Run(doc, "edit_text", new CadMakeArgs().Set("handle", lockedText.Handle).Set("style", "ALT"))
            );
            Assert.NotEqual("ALT", ((DxfDBText)doc.FindEntity(lockedText.Handle)).TextStyleName);

            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(doc, "edit_text", new CadMakeArgs().Set("handle", freeText.Handle).Set("justify", "999"))
            );
        }

        // #16: Layout created with configured page setup in session keeps fitted VP1 after drawing and undoing.
        [Fact]
        public void LayoutAddedWithPageSetup_UndoAfterFirstVisit_KeepsFittedViewport1()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "sheet.dxf");
            Assert.NotNull(CadLayouts.Add(doc, "Sheet1", "ISO A1", true));
            CadSpace sheet1 = doc.Spaces.First(s =>
                string.Equals(s.Name, "Sheet1", StringComparison.OrdinalIgnoreCase)
            );
            DxfViewport vpInitial = sheet1.Layout.GetViewports().Single(v => v.Number == 1 && !v.IsErased);
            double initialHeight = vpInitial.ViewHeight;

            Assert.True(doc.ShowSpace(sheet1).Succeeded);
            DxfViewport vpBefore = sheet1.Layout.GetViewports().Single(v => v.Number == 1 && !v.IsErased);
            double fittedHeight = vpBefore.ViewHeight;
            Assert.True(
                fittedHeight > 500.0 && Math.Abs(fittedHeight - initialHeight) > 50.0,
                $"Expected fitted A1 ViewHeight > 500 != {initialHeight}, got {fittedHeight}."
            );

            Start(doc, "LINE", P(0, 0), P(50, 0), Enter);
            Assert.Single(All<DxfLine>(sheet1));
            Assert.True(doc.Undo());
            Assert.Empty(All<DxfLine>(sheet1));

            DxfViewport vpAfter = sheet1.Layout.GetViewports().Single(v => v.Number == 1 && !v.IsErased);
            Assert.InRange(Math.Abs(vpAfter.ViewHeight - fittedHeight), 0.0, 1E-6);
        }

        // #19: Redo of non-shared step containing CVPORT restores CurrentSpace.Through forward.
        [Fact]
        public void Redo_NonSharedStepWithCvport_RestoresThroughViewport()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "vp.dxf");
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            Assert.True(doc.ShowSpace(layout).Succeeded);
            Start(doc, "MVIEW", P(20, 20), P(150, 120));
            DxfViewport vp = layout.Layout.GetViewports().First(v => v.Number != 1 && !v.IsErased);
            string vpHandle = vp.Handle;

            doc.BeginGroup("MIXED");
            Assert.True(
                doc.ApplyEdit("LINE", Array.Empty<CadEditRecord>(), s =>
                    s.Append(layout, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)))
                ).Succeeded
            );
            doc.WorkThrough(vpHandle, "MSPACE");
            doc.EndGroup();

            Assert.Equal(vpHandle, doc.CurrentSpace.Through);
            Assert.True(doc.Undo());
            Assert.Null(doc.CurrentSpace.Through);

            Assert.True(doc.Redo());
            Assert.Equal(vpHandle, doc.CurrentSpace.Through);
        }

        // #20: CancelGroup, TakeBack, and BackTo(mark) revert space switches, views, and Through.
        [Fact]
        public void CancelGroup_TakeBack_AndRestore_RevertSpaceViewsAndThrough()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "rb.dxf");
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            Assert.Equal(doc.ModelSpace, doc.CurrentSpace);

            // 1) CancelGroup non-shared with space switch + drawing edit.
            doc.BeginGroup("G1");
            Assert.True(doc.ShowSpace(layout).Succeeded);
            Assert.True(
                doc.ApplyEdit("LINE", Array.Empty<CadEditRecord>(), s =>
                    s.Append(layout, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 0, 0)))
                ).Succeeded
            );
            doc.CancelGroup();
            Assert.Equal(doc.ModelSpace, doc.CurrentSpace);

            // 2) TakeBack (failed ApplyEdit inside group) with space switch.
            doc.BeginGroup("G2");
            Assert.True(doc.ShowSpace(layout).Succeeded);
            CadEditResult failed = doc.ApplyEdit("BOOM", Array.Empty<CadEditRecord>(), _ =>
                throw new InvalidOperationException("fail")
            );
            Assert.False(failed.Succeeded);
            Assert.Equal(doc.ModelSpace, doc.CurrentSpace);
            doc.EndGroup();
            Assert.Equal(doc.ModelSpace, doc.CurrentSpace);

            // 3) Restore via BackTo(mark) with space switch + Through.
            Assert.True(doc.ShowSpace(layout).Succeeded);
            Start(doc, "MVIEW", P(20, 20), P(150, 120));
            DxfViewport vp = layout.Layout.GetViewports().First(v => v.Number != 1 && !v.IsErased);
            string vpHandle = vp.Handle;
            Assert.True(doc.ShowSpace(doc.ModelSpace).Succeeded);

            doc.BeginGroup("G3");
            CadGroupMark mark = doc.MarkGroup();
            Assert.True(doc.ShowSpace(layout).Succeeded);
            doc.WorkThrough(vpHandle, "MSPACE");
            Assert.Equal(layout, doc.CurrentSpace);
            Assert.Equal(vpHandle, doc.CurrentSpace.Through);
            doc.BackTo(mark);
            Assert.Equal(doc.ModelSpace, doc.CurrentSpace);
            Assert.Null(layout.Through);
            doc.CancelGroup();
        }

        // ---- MEDIUM ----

        // #31: Block Editor Leave and SaveBlockAs clear old editor space from ViewHistory.
        [Fact]
        public void BlockEditor_LeaveAndSaveBlockAs_ClearOldSpaceFromViewHistory()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "Door" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDocument doc = CadDocument.From(db, "be.dxf");

            Assert.True(doc.OpenBlockEditor("Door").Succeeded);
            CadSpace editorSpace = doc.BlockEditor.Space;
            var view = new CadView(800, 600);
            view.ZoomTo(new DisplayBox(0, 0, 100, 100), 0.0);
            DisplayBox before = view.VisibleBox;
            view.ZoomTo(new DisplayBox(10, 10, 50, 50), 0.0);
            Assert.True(doc.RecordSpaceView(editorSpace, view, before, "ZOOM", false).Succeeded);
            Assert.NotEmpty(doc.ViewHistory.Boxes(editorSpace));

            Assert.True(doc.CloseBlockEditor(false).Succeeded);
            Assert.Empty(doc.ViewHistory.Boxes(editorSpace));

            // Also verify SaveBlockAs clears the old editor space.
            Assert.True(doc.OpenBlockEditor("Door").Succeeded);
            CadSpace firstSpace = doc.BlockEditor.Space;
            var view2 = new CadView(800, 600);
            view2.ZoomTo(new DisplayBox(0, 0, 100, 100), 0.0);
            DisplayBox before2 = view2.VisibleBox;
            view2.ZoomTo(new DisplayBox(5, 5, 40, 40), 0.0);
            Assert.True(doc.RecordSpaceView(firstSpace, view2, before2, "ZOOM", false).Succeeded);
            Assert.NotEmpty(doc.ViewHistory.Boxes(firstSpace));

            Assert.True(doc.SaveBlockAs("Door2").Succeeded);
            Assert.Empty(doc.ViewHistory.Boxes(firstSpace));
            Assert.True(doc.CloseBlockEditor(false).Succeeded);
        }

        // #32: Fast-path Reset(snapshot) before _undoLimit clamps _undoLimit and resets _undoGroup so new edits can undo.
        [Fact]
        public void Snapshot_FastResetBeforeUndoLimit_AllowsUndoingNewEdits()
        {
            string dir = Path.Combine(Path.GetTempPath(), "a18doc-snap32-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string xrefPath = Path.Combine(dir, "part.dxf");
                DxfDatabase part = CadTemplate.CreateMetric();
                part.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0)));
                part.Save(xrefPath);

                DxfDatabase host = CadTemplate.CreateMetric();
                string hostPath = Path.Combine(dir, "host.dxf");
                DxfBlockTableRecord xr = host.AttachXref(".\\part.dxf", "PART");
                var insert = new DxfBlockReference(GeoPoint3.Origin, xr);
                host.ModelSpace.AppendEntity(insert);
                host.Save(hostPath);
                CadDocument doc = CadDocument.Open(hostPath);
                string insertHandle = All<DxfBlockReference>(doc.ModelSpace).Single().Handle;

                CadSnapshot snap = doc.TakeSnapshot();

                // XREF REFEDIT + REFCLOSE(save: true) raises _undoLimit while keeping _states[0] intact.
                Assert.True(doc.OpenRefEdit(new[] { insertHandle }, null).Succeeded);
                Assert.True(doc.CloseRefEdit(save: true).Succeeded);
                Assert.False(doc.CanUndo);

                doc.Reset(snap);
                Start(doc, "LINE", P(0, 0), P(20, 0), Enter);
                Assert.True(doc.CanUndo);
            }
            finally
            {
                try
                {
                    Directory.Delete(dir, true);
                }
                catch { }
            }
        }

        // #33: BlockEditor Merge preserves LayerHistory and Discard reverts in-memory settings and layer history.
        [Fact]
        public void BlockEditor_MergePreservesLayerHistory_AndDiscardRevertsInMemorySettingsAndLayerHistory()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B1" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDocument doc = CadDocument.From(db, "bm.dxf");

            // 1) Discard reverts in-memory setting (PDFFRAME) and layer history.
            Assert.Equal(1, doc.PdfFrame);
            Assert.True(doc.OpenBlockEditor("B1").Succeeded);
            Start(doc, "PDFFRAME", "0");
            Assert.Equal(0, doc.PdfFrame);
            Assert.True(CadLayerEditor.SetColor(doc, "0", 1).Succeeded);

            Assert.True(doc.CloseBlockEditor(false).Succeeded);
            Assert.Equal(1, doc.PdfFrame);
            Assert.False(doc.RestorePreviousLayers(new List<string>()).Succeeded);

            // 2) Merge (BSAVE) preserves LayerHistory on Undo of BEDIT.
            Assert.True(doc.OpenBlockEditor("B1").Succeeded);
            Assert.True(CadLayerEditor.SetColor(doc, "0", 2).Succeeded);
            Assert.True(doc.CloseBlockEditor(true).Succeeded);

            Assert.True(doc.Undo());
            Assert.False(doc.RestorePreviousLayers(new List<string>()).Succeeded);
        }

        // #34: LAYERP thaws a previously current layer frozen while LAYERPMODE was off (matching AutoCAD 2021
        // probe5c/5d/5e), and CancelGroup restores multiple LAYERP entries.
        [Fact]
        public void LayerPrevious_ThawsFrozenCurrentLayer_AndRestoresMultipleUsedEntriesOnCancelGroup()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
            CadDocument doc = CadDocument.From(db, "lp.dxf");

            // Part 1: switch A -> 0, turn off LAYERPMODE, freeze A and change its color, turn on LAYERPMODE, run LAYERP.
            Assert.True(CadLayerEditor.SetCurrent(doc, "A").Succeeded);
            Assert.True(CadLayerEditor.SetCurrent(doc, "0").Succeeded);
            doc.LayerPreviousMode = false;
            Assert.True(CadLayerEditor.SetFrozen(doc, "A", true).Succeeded);
            Assert.True(CadLayerEditor.SetColor(doc, "A", 3).Succeeded);
            doc.LayerPreviousMode = true;

            var notes = new List<string>();
            Assert.True(doc.RestorePreviousLayers(notes).Succeeded);
            Assert.Equal("A", doc.Database.Clayer);
            Assert.False(doc.Database.LayerTable["A"].IsFrozen);
            Assert.Equal(3, doc.Database.LayerTable["A"].Color.ColorIndex);
            Assert.Empty(notes);

            // Part 2: two RestorePreviousLayers inside one BeginGroup followed by CancelGroup restores both entries.
            CadDocument doc2 = CadDocument.From(new DxfDatabase("AC1027"), "lp2.dxf");
            Assert.True(CadLayerEditor.SetColor(doc2, "0", 1).Succeeded);
            Assert.True(CadLayerEditor.SetColor(doc2, "0", 2).Succeeded);

            doc2.BeginGroup("BATCH");
            Assert.True(doc2.RestorePreviousLayers(new List<string>()).Succeeded);
            Assert.True(doc2.RestorePreviousLayers(new List<string>()).Succeeded);
            doc2.CancelGroup();

            // Both entries must still be restorable after CancelGroup.
            Assert.True(doc2.RestorePreviousLayers(new List<string>()).Succeeded);
            Assert.Equal(1, doc2.Database.LayerTable["0"].Color.ColorIndex);
            Assert.True(doc2.RestorePreviousLayers(new List<string>()).Succeeded);
            Assert.Equal(7, doc2.Database.LayerTable["0"].Color.ColorIndex);
        }

        // #37: CadMassProperties at large coordinates (1e6, 1e6) computes accurate centroidal principal moments.
        [Fact]
        public void MassProperties_UnitSquareAtLargeCoordinates_PreservesPrincipalMoments()
        {
            const double o = 1E6;
            DxfRegionShape square = Polygon(o, o, o + 1.0, o, o + 1.0, o + 1.0, o, o + 1.0);
            CadMassProperties props = CadMassProperties.Of(new[] { square });

            Assert.NotNull(props);
            Assert.InRange(Math.Abs(props.PrincipalI - 1.0 / 12.0), 0.0, 1E-6);
            Assert.InRange(Math.Abs(props.PrincipalJ - 1.0 / 12.0), 0.0, 1E-6);
        }

        // #38: CadMassProperties on a small 45-degree rotated rectangle computes rotated principal axes.
        [Fact]
        public void MassProperties_SmallRotatedRectangle_FindsRotatedPrincipalAxes()
        {
            double s = Math.Sqrt(0.5);
            double w = 0.001;
            double h = 0.0002;
            // Corners of w x h rotated by +45 degrees.
            DxfRegionShape rect = Polygon(
                new Tolerance(1E-9, 1E-9, 1E-9),
                0.0,
                0.0,
                w * s,
                w * s,
                (w - h) * s,
                (w + h) * s,
                -h * s,
                h * s
            );
            CadMassProperties props = CadMassProperties.Of(new[] { rect });

            Assert.NotNull(props);
            double smallMoment = Math.Min(props.PrincipalI, props.PrincipalJ);
            double largeMoment = Math.Max(props.PrincipalI, props.PrincipalJ);
            double expectedSmall = w * h * h * h / 12.0; // 6.667e-16
            double expectedLarge = h * w * w * w / 12.0; // 1.667e-14

            Assert.InRange(Math.Abs(smallMoment - expectedSmall) / expectedSmall, 0.0, 1E-4);
            Assert.InRange(Math.Abs(largeMoment - expectedLarge) / expectedLarge, 0.0, 1E-4);
            Assert.InRange(Math.Abs(Math.Abs(props.DirectionI.X) - s), 0.0, 1E-4);
        }

        // #40: CadOverkill compares Layer and Linetype case-insensitively when Ignore = None.
        [Fact]
        public void Overkill_CaseInsensitiveLayerAndLinetype_DeletesDuplicate()
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLS" });
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0))
            {
                Layer = "WALLS",
                Linetype = "BYLAYER",
            };
            var l2 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0))
            {
                Layer = "walls",
                Linetype = "ByLayer",
            };
            db.ModelSpace.AppendEntity(l1);
            db.ModelSpace.AppendEntity(l2);
            CadDocument doc = CadDocument.From(db, "ok.dxf");
            CadCommandSession session = Start(doc);

            CadOverkillResult result = CadOverkill.Run(
                new CadCommandContext(session, session.Registry.Find("OVERKILL"), Array.Empty<string>()),
                new[] { l1.Handle, l2.Handle },
                new CadOverkillSettings { Ignore = CadOverkillIgnore.None }
            );

            Assert.Equal(1, result.Duplicates);
            Assert.Single(All<DxfLine>(doc.ModelSpace));
        }

        // #41: CadOverkill handles extreme coordinates without long overflow and sanitizes NaN tolerance.
        [Fact]
        public void Overkill_ExtremeCoordinatesAndNanTolerance_DeduplicatesPointsAndPolylines()
        {
            const double far = 9.223372036854776E9;
            var db = new DxfDatabase("AC1027");
            var p1 = new DxfDBPoint(new GeoPoint3(far, 0, 0));
            var p2 = new DxfDBPoint(new GeoPoint3(far, 0, 0));
            db.ModelSpace.AppendEntity(p1);
            db.ModelSpace.AppendEntity(p2);

            var pl1 = new DxfPolyline();
            pl1.AddVertexAt(0, new GeoPoint2(far, 0), 0, 0, 0);
            pl1.AddVertexAt(1, new GeoPoint2(far + 10, 0), 0, 0, 0);
            var pl2 = new DxfPolyline();
            pl2.AddVertexAt(0, new GeoPoint2(far, 0), 0, 0, 0);
            pl2.AddVertexAt(1, new GeoPoint2(far + 10, 0), 0, 0, 0);
            db.ModelSpace.AppendEntity(pl1);
            db.ModelSpace.AppendEntity(pl2);

            CadDocument doc = CadDocument.From(db, "far.dxf");
            CadCommandSession session = Start(doc);

            CadOverkillResult result = CadOverkill.Run(
                new CadCommandContext(session, session.Registry.Find("OVERKILL"), Array.Empty<string>()),
                new[] { p1.Handle, p2.Handle, pl1.Handle, pl2.Handle },
                new CadOverkillSettings { Tolerance = double.NaN, OptimizePolylines = false }
            );

            Assert.Equal(2, result.Duplicates);
            Assert.Single(All<DxfDBPoint>(doc.ModelSpace));
            Assert.Single(All<DxfPolyline>(doc.ModelSpace));
        }

        // #44: CENTERLINE on mirrored polylines (Normal = (0,0,-1)) uses WCS vertices.
        [Fact]
        public void CenterLine_OnMirroredPolylines_PlacesCenterLineInWcs()
        {
            var db = new DxfDatabase("AC1027");
            var pl1 = new DxfPolyline { Normal = new GeoVector3(0, 0, -1) };
            pl1.AddVertexAt(0, new GeoPoint2(-100, 0), 0, 0, 0);
            pl1.AddVertexAt(1, new GeoPoint2(-200, 0), 0, 0, 0);
            var pl2 = new DxfPolyline { Normal = new GeoVector3(0, 0, -1) };
            pl2.AddVertexAt(0, new GeoPoint2(-100, 20), 0, 0, 0);
            pl2.AddVertexAt(1, new GeoPoint2(-200, 20), 0, 0, 0);
            db.ModelSpace.AppendEntity(pl1);
            db.ModelSpace.AppendEntity(pl2);
            CadDocument doc = CadDocument.From(db, "cl.dxf");

            CadCommandSession session = Start(doc, "CENTERLINE", P(150, 0), P(150, 20));
            Assert.False(session.IsRunning);

            DxfBlockReference insert = All<DxfBlockReference>(doc.ModelSpace).Single();
            Near(new GeoPoint3(150, 10, 0), insert.Position);

            // Follow after moving both mirrored polylines in WCS must also stay in WCS.
            string h1 = pl1.Handle;
            string h2 = pl2.Handle;
            Assert.True(
                doc.ApplyEdit(
                    "MOVE",
                    new[]
                    {
                        new CadEditRecord(CadEditRecordKind.Transformed, h1, "Move"),
                        new CadEditRecord(CadEditRecordKind.Transformed, h2, "Move"),
                    },
                    s =>
                    {
                        GeoTransform3 shift = GeoTransform3.Translation(new GeoVector3(50, 0, 0));
                        s.Document.FindEntity(h1).TransformBy(shift);
                        s.Document.FindEntity(h2).TransformBy(shift);
                    }
                ).Succeeded
            );

            DxfBlockReference moved = All<DxfBlockReference>(doc.ModelSpace).Single();
            Near(new GeoPoint3(200, 10, 0), moved.Position);
        }

        // #45: CadDimAssociation on mirrored polyline and mirrored arc uses WCS coordinates and arc spans.
        [Fact]
        public void DimAssociation_OnMirroredPolylineAndArc_EvaluatesWcsPositions()
        {
            var db = new DxfDatabase("AC1027");
            // Mirrored polyline: WCS straight segment (100, 0) -> (200, 0).
            var pl = new DxfPolyline { Normal = new GeoVector3(0, 0, -1) };
            pl.AddVertexAt(0, new GeoPoint2(-100, 0), 0, 0, 0);
            pl.AddVertexAt(1, new GeoPoint2(-200, 0), 0, 0, 0);
            db.ModelSpace.AppendEntity(pl);

            // Mirrored arc: WCS center (100, 50), R=20, OCS 0..90 deg => WCS (-20..0, 0..+20) around (100,50), i.e. WCS 90..180 deg.
            var arc = new DxfArc(new GeoPoint3(100, 50, 0), new GeoVector3(0, 0, -1), 20.0, 0.0, Math.PI / 2.0);
            db.ModelSpace.AppendEntity(arc);

            // Mirrored polyline with arc bulge: OCS (-10,0)->(-20,0), bulge=+0.41421356 => WCS (10,0)->(20,0) bulging DOWN.
            var arcPl = new DxfPolyline { Normal = new GeoVector3(0, 0, -1) };
            arcPl.AddVertexAt(0, new GeoPoint2(-10, 0), Math.Tan(Math.PI / 8.0), 0, 0);
            arcPl.AddVertexAt(1, new GeoPoint2(-20, 0), 0, 0, 0);
            db.ModelSpace.AppendEntity(arcPl);

            var line = new DxfLine(new GeoPoint3(50, 60, 0), new GeoPoint3(150, 60, 0));
            db.ModelSpace.AppendEntity(line);

            CadDocument doc = CadDocument.From(db, "dim.dxf");

            // Nearest snap on mirrored polyline at WCS (125, 0) must attach to GsMarker 1 and evaluate to WCS (125, 0).
            var snap = new CadSnapResult(CadSnapKind.Nearest, new GeoPoint2(125, 0), pl.Handle, null);
            DxfOsnapPointRef polyRef = CadDimAssociation.FromSnap(doc, 0, snap);
            Assert.NotNull(polyRef);
            Assert.Equal(1, polyRef.GsMarker);
            GeoPoint3? evalPoly = CadDimAssociation.Evaluate(polyRef, pl);
            Assert.True(evalPoly.HasValue);
            Near(new GeoPoint3(125, 0, 0), evalPoly.Value);

            // Center snap on mirrored arc polyline segment must evaluate to WCS center (15, -5), not reflected (-15, -5).
            GeoPoint3 expectedMid = arcPl.GetPointAtParameter(0.5);
            DxfOsnapPointRef arcPlCenter = CadDimAssociation.FromSnap(
                doc,
                0,
                new CadSnapResult(CadSnapKind.Center, new GeoPoint2(15, -5), arcPl.Handle, null)
            );
            Assert.NotNull(arcPlCenter);
            GeoPoint3? evalArcCenter = CadDimAssociation.Evaluate(arcPlCenter, arcPl);
            Assert.True(evalArcCenter.HasValue);
            Near(new GeoPoint3(15, -5, 0), evalArcCenter.Value);

            DxfOsnapPointRef arcPlNear = CadDimAssociation.FromSnap(
                doc,
                0,
                new CadSnapResult(CadSnapKind.Nearest, new GeoPoint2(expectedMid.X, expectedMid.Y), arcPl.Handle, null)
            );
            Assert.NotNull(arcPlNear);
            GeoPoint3? evalArcNear = CadDimAssociation.Evaluate(arcPlNear, arcPl);
            Assert.True(evalArcNear.HasValue);
            Near(expectedMid, evalArcNear.Value);

            // Intersection of line y=60 with mirrored arc (WCS 90..180 deg => left half of circle x in [80, 100]).
            double expectedX = 100.0 - Math.Sqrt(20.0 * 20.0 - 10.0 * 10.0);
            var intSnap = new CadSnapResult(CadSnapKind.Intersection, new GeoPoint2(expectedX, 60), arc.Handle, null);
            DxfOsnapPointRef intRef = CadDimAssociation.FromSnap(doc, 0, intSnap);
            Assert.NotNull(intRef);
            Assert.Contains(
                line.Handle,
                new[] { intRef.ObjectHandle, intRef.IntersectionObjectHandle },
                StringComparer.OrdinalIgnoreCase
            );
        }

        // #46: Perpendicular dimension from an Intersection follows second-line move and unties when second line is erased.
        [Fact]
        public void DimAssociation_PerpendicularFromIntersection_FollowsSecondLineMoveAndUntiesOnErase()
        {
            var db = new DxfDatabase("AC1027");
            var lineA = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var lineB = new DxfLine(new GeoPoint3(20, -20, 0), new GeoPoint3(20, 40, 0));
            var lineC = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0));
            db.ModelSpace.AppendEntity(lineA);
            db.ModelSpace.AppendEntity(lineB);
            db.ModelSpace.AppendEntity(lineC);

            CadDocument doc = CadDocument.From(db, "perp.dxf");
            Start(doc, "DIMLINEAR", P(20, 0), P(20, 50), P(20, 60));
            DxfRotatedDimension dim = All<DxfRotatedDimension>(doc.ModelSpace).Single();

            DxfOsnapPointRef p1 = CadDimAssociation.FromSnap(
                doc,
                0,
                new CadSnapResult(CadSnapKind.Intersection, new GeoPoint2(20, 0), lineA.Handle, null)
            );
            Assert.NotNull(p1);
            DxfOsnapPointRef p2 = CadDimAssociation.FromSnap(
                doc,
                1,
                new CadSnapResult(CadSnapKind.Perpendicular, new GeoPoint2(20, 50), lineC.Handle, null),
                new GeoPoint2(20, 0),
                p1
            );
            Assert.NotNull(p2);
            dim.SetDimAssoc(new[] { p1, p2 });

            // Move lineB by +30 in X: intersection moves to (50, 0), perpendicular foot on lineC must follow to (50, 50).
            string hB = lineB.Handle;
            string hDim = dim.Handle;
            Assert.True(
                doc.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, hB, "Move") }, s =>
                    s.Document.FindEntity(hB).TransformBy(GeoTransform3.Translation(new GeoVector3(30, 0, 0)))
                ).Succeeded
            );

            var movedDim = (DxfRotatedDimension)doc.FindEntity(hDim);
            Near(new GeoPoint3(50, 0, 0), movedDim.XLine1Point);
            Near(new GeoPoint3(50, 50, 0), movedDim.XLine2Point);

            // Erase lineB: both the intersection reference AND the perpendicular reference depending on it must untie.
            Assert.True(
                doc.ApplyEdit("ERASE", new[] { new CadEditRecord(CadEditRecordKind.Erased, hB) }, s =>
                    s.Document.FindEntity(hB).Erase()
                ).Succeeded
            );

            var untiedDim = (DxfRotatedDimension)doc.FindEntity(hDim);
            Assert.Null(untiedDim.DimAssoc);
        }

        // #51: CadMake edit_viewport rejects overflowing frame width/height and overflowing view height.
        [Fact]
        public void CadMake_EditViewport_RejectsOverflowFrameAndViewHeight()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "evp.dxf");
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            Assert.True(doc.ShowSpace(layout).Succeeded);
            Start(doc, "MVIEW", P(20, 20), P(150, 120));
            DxfViewport vp = layout.Layout.GetViewports().First(v => v.Number != 1 && !v.IsErased);

            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(
                    doc,
                    "edit_viewport",
                    new CadMakeArgs().Set("handle", vp.Handle).Set("frame", new[] { -1E308, -1E308, 1E308, 1E308 })
                )
            );

            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(doc, "edit_viewport", new CadMakeArgs().Set("handle", vp.Handle).Set("scale", 1E308))
            );
        }

        // #52: CadMake set_rows inside an already-open group rolls back partial edits on failure.
        [Fact]
        public void CadMake_SetRowsInsideOpenGroup_RollsBackPartialEditsOnError()
        {
            var db = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10.0) { ColorIndex = 7 };
            db.ModelSpace.AppendEntity(circle);
            CadDocument doc = CadDocument.From(db, "sr.dxf");

            doc.BeginGroup("Batch");
            Assert.Throws<InvalidOperationException>(() =>
                CadMake.Run(
                    doc,
                    "set_rows",
                    new CadMakeArgs()
                        .Set("handles", new[] { circle.Handle })
                        .Set("rows", new[] { new[] { "Color", "1" }, new[] { "Radius", "-5" } })
                )
            );
            Assert.True(doc.IsInGroup);
            Assert.Equal(7, ((DxfCircle)doc.FindEntity(circle.Handle)).ColorIndex);
            doc.CancelGroup();
        }

        // #67: ResetFromBytes clears _undoGroup, layer history, isolation, and syncs layer filter.
        [Fact]
        public void Snapshot_ResetFromBytes_ClearsUndoGroupLayerHistoryAndIsolation()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(db, "rfb.dxf");

            CadSnapshot snap = doc.TakeSnapshot();
            Start(doc, "LINE", P(0, 0), P(20, 0), Enter);
            Assert.True(doc.Undo());
            // Diverge undo history so HoldsPoint(snap) is still true? Force fallback to ResetFromBytes by taking snap on branch 1, undoing, editing branch 2.
            Start(doc, "LINE", P(0, 0), P(30, 0), Enter);
            CadSnapshot branchSnap = doc.TakeSnapshot();
            Assert.True(doc.Undo());
            Start(doc, "LINE", P(0, 0), P(40, 0), Enter);

            doc.BeginUndoGroup();
            Assert.True(CadLayerEditor.SetColor(doc, "0", 1).Succeeded);
            doc.IsolationHidden.Add(line.Handle);

            doc.Reset(branchSnap);

            Assert.False(doc.IsUndoGroupOpen);
            Assert.False(doc.RestorePreviousLayers(new List<string>()).Succeeded);
            Assert.Empty(doc.IsolationHidden);
        }

        // #69: RenameVisibilityState undo restores previously shown visibility state name.
        [Fact]
        public void BlockAuthoring_RenameVisibilityState_UndoRestoresPreviousShownState()
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "SIGN" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 0, 0)));
            CadDocument doc = CadDocument.From(db, "vis.dxf");

            CadCommandSession session = Start(doc, "-BEDIT", "SIGN", "BPARAMETER", "Visibility", P(20, -10));
            Run(session, "BVSTATE", "New", "StateB", "Hide all", "BVSTATE", "Set", "StateB");
            Assert.Equal("StateB", doc.BlockEditor.VisibilityState);

            Assert.True(doc.RenameVisibilityState("StateB", "StateB2").Succeeded);
            Assert.Equal("StateB2", doc.BlockEditor.VisibilityState);

            Assert.True(doc.Undo());
            Assert.Equal("StateB", doc.BlockEditor.VisibilityState);

            Assert.True(doc.Redo());
            Assert.Equal("StateB2", doc.BlockEditor.VisibilityState);
            Assert.True(doc.CloseBlockEditor(false).Succeeded);
        }

        // #70: SaveBlockAs preserves dynamic block evaluation graph (ACAD_ENHANCEDBLOCK) and annotative XData.
        [Fact]
        public void BlockEditor_SaveBlockAs_PreservesDynamicAndAnnotativeData()
        {
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "DYN" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 0, 0)));
            block.Annotative = DxfAnnotativeStates.True;
            CadDocument doc = CadDocument.From(db, "dyn.dxf");

            CadCommandSession session = Start(doc, "-BEDIT", "DYN", "BPARAMETER", "Visibility", P(20, -10));
            Run(session, "BVSTATE", "New", "Alt", "Hide all");
            Assert.True(doc.Database.BlockTable["DYN"].IsDynamicBlock);

            Assert.True(doc.SaveBlockAs("CopyBlock").Succeeded);
            Assert.True(doc.CloseBlockEditor(true).Succeeded);

            DxfBlockTableRecord copied = doc.Database.BlockTable["CopyBlock"];
            Assert.True(copied.IsDynamicBlock);
            Assert.Equal(2, copied.GetVisibilityStates().Count);
            Assert.Equal(DxfAnnotativeStates.True, copied.Annotative);

            // Also cover BSAVEAS of an already-saved dynamic block with no unsaved edits (single-block staging path).
            Assert.True(doc.OpenBlockEditor("CopyBlock").Succeeded);
            Assert.True(doc.SaveBlockAs("CopyBlock2").Succeeded);
            Assert.True(doc.CloseBlockEditor(false).Succeeded);

            DxfBlockTableRecord copied2 = doc.Database.BlockTable["CopyBlock2"];
            Assert.True(copied2.IsDynamicBlock);
            Assert.Equal(2, copied2.GetVisibilityStates().Count);
            Assert.Equal(DxfAnnotativeStates.True, copied2.Annotative);
        }

        // #70: Failed SaveBlockAs of an existing block restores unsaved edits and lets Undo walk back through them.
        [Fact]
        public void BlockEditor_FailedSaveBlockAs_OfExistingBlock_RestoresUnsavedEditsAndUndoStack()
        {
            var db = new DxfDatabase("AC1027");
            var existing = new DxfBlockTableRecord { Name = "EXISTING" };
            db.BlockTable.Add(existing);
            var b1 = new DxfBlockTableRecord { Name = "B1" };
            db.BlockTable.Add(b1);
            b1.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDocument doc = CadDocument.From(db, "bsaveas-fail.dxf");

            CadCommandSession session = Start(doc, "-BEDIT", "B1");
            Assert.NotNull(doc.BlockEditor);
            Run(session, "LINE", P(0, 5), P(20, 5), Enter);
            Run(session, "-PURGE", "B", "EXISTING", "N");
            Assert.Equal(2, All<DxfLine>(doc.BlockEditor.Space).Count);
            Assert.False(doc.Database.BlockTable.Has("EXISTING"));

            // Discard restores EXISTING, so ApplyEdit("BSAVEAS") fails; the rollback must restore the unsaved edits.
            CadEditResult failed = doc.SaveBlockAs("EXISTING");
            Assert.False(failed.Succeeded);
            Assert.NotNull(doc.BlockEditor);
            Assert.Equal("B1", doc.BlockEditor.Name);
            Assert.Equal(2, All<DxfLine>(doc.BlockEditor.Space).Count);
            Assert.False(doc.Database.BlockTable.Has("EXISTING"));

            // Undo must still walk back through -PURGE and LINE inside B1.
            Assert.True(doc.Undo());
            Assert.True(doc.Database.BlockTable.Has("EXISTING"));
            Assert.Equal(2, All<DxfLine>(doc.BlockEditor.Space).Count);

            Assert.True(doc.Undo());
            Assert.Single(All<DxfLine>(doc.BlockEditor.Space));
            Assert.True(doc.CloseBlockEditor(false).Succeeded);
        }

        // #7 (NOT REAL): pin both the audit's exact input and AutoCAD 2021 probe4c's input for closed seam-wrap + overlap.
        [Fact]
        public void Overkill_ClosedPolylineSeamWrapWithOverlap_PinsAuditAndAutoCAD2021Inputs()
        {
            static DxfPolyline MakeP1()
            {
                var p = new DxfPolyline { Closed = true };
                p.AddVertexAt(0, new GeoPoint2(5, 0), 0, 0, 0);
                p.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
                p.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
                p.AddVertexAt(3, new GeoPoint2(0, 10), 0, 0, 0);
                p.AddVertexAt(4, new GeoPoint2(0, 0), 0, 0, 0);
                return p;
            }

            // 1) Audit's own input: P2 = (10,10)-(0,10)-(0,20) overlaps top edge and meets left edge end-to-end.
            var auditDb = new DxfDatabase("AC1027");
            var p2Audit = new DxfPolyline { Closed = false };
            p2Audit.AddVertexAt(0, new GeoPoint2(10, 10), 0, 0, 0);
            p2Audit.AddVertexAt(1, new GeoPoint2(0, 10), 0, 0, 0);
            p2Audit.AddVertexAt(2, new GeoPoint2(0, 20), 0, 0, 0);
            auditDb.ModelSpace.AppendEntity(MakeP1());
            auditDb.ModelSpace.AppendEntity(p2Audit);
            CadDocument auditDoc = CadDocument.From(auditDb, "ok7-audit.dxf");
            Start(auditDoc, "-OVERKILL", "ALL", Enter, Enter);

            List<DxfPolyline> auditPlines = All<DxfPolyline>(auditDoc.ModelSpace);
            List<DxfLine> auditLines = All<DxfLine>(auditDoc.ModelSpace);
            Assert.Equal(3, auditPlines.Count);
            Assert.All(auditPlines, pl => Assert.False(pl.Closed));
            Assert.Single(auditLines);
            Near(new GeoPoint3(0, 0, 0), auditLines[0].StartPoint);
            Near(new GeoPoint3(0, 20, 0), auditLines[0].EndPoint);

            // 2) AutoCAD 2021 probe4c input: P2 = (20,10)-(-10,10)-(-10,20) strictly covers top edge without touching left edge.
            // AutoCAD 2021 outputs three open polylines: (10,0)-(10,10), (0,10)-(0,0)-(10,0), and (20,10)-(-10,10)-(-10,20).
            var probeDb = new DxfDatabase("AC1027");
            var p2Probe = new DxfPolyline { Closed = false };
            p2Probe.AddVertexAt(0, new GeoPoint2(20, 10), 0, 0, 0);
            p2Probe.AddVertexAt(1, new GeoPoint2(-10, 10), 0, 0, 0);
            p2Probe.AddVertexAt(2, new GeoPoint2(-10, 20), 0, 0, 0);
            probeDb.ModelSpace.AppendEntity(MakeP1());
            probeDb.ModelSpace.AppendEntity(p2Probe);
            CadDocument probeDoc = CadDocument.From(probeDb, "ok7-probe4c.dxf");
            Start(probeDoc, "-OVERKILL", "ALL", Enter, Enter);

            List<DxfPolyline> probePlines = All<DxfPolyline>(probeDoc.ModelSpace);
            Assert.Equal(3, probePlines.Count);
            Assert.Empty(All<DxfLine>(probeDoc.ModelSpace));
            Assert.All(probePlines, pl => Assert.False(pl.Closed));
            Assert.Contains(probePlines, pl =>
                pl.NumberOfVertices == 2
                && pl.GetPoint2dAt(0).DistanceTo(new GeoPoint2(10, 0)) < 1E-6
                && pl.GetPoint2dAt(1).DistanceTo(new GeoPoint2(10, 10)) < 1E-6
            );
            Assert.Contains(probePlines, pl =>
                pl.NumberOfVertices == 3
                && pl.GetPoint2dAt(0).DistanceTo(new GeoPoint2(0, 10)) < 1E-6
                && pl.GetPoint2dAt(1).DistanceTo(new GeoPoint2(0, 0)) < 1E-6
                && pl.GetPoint2dAt(2).DistanceTo(new GeoPoint2(10, 0)) < 1E-6
            );
            Assert.Contains(probePlines, pl =>
                pl.NumberOfVertices == 3
                && pl.GetPoint2dAt(0).DistanceTo(new GeoPoint2(20, 10)) < 1E-6
                && pl.GetPoint2dAt(1).DistanceTo(new GeoPoint2(-10, 10)) < 1E-6
                && pl.GetPoint2dAt(2).DistanceTo(new GeoPoint2(-10, 20)) < 1E-6
            );
        }

        // ---- LOW ----

        // #79: UNDO Control None drops marks below _undoLimit so UNDO Back does not hit old marks.
        [Fact]
        public void UndoControl_NoneAndRefClose_DropMarksBelowUndoLimit()
        {
            CadDocument doc = Blank();
            Start(doc, "LINE", P(0, 0), P(10, 0), Enter);
            doc.MarkUndo();
            Start(doc, "LINE", P(0, 0), P(20, 0), Enter);
            doc.SetUndoControl(CadUndoControl.None);
            doc.SetUndoControl(CadUndoControl.All);
            Start(doc, "LINE", P(0, 0), P(30, 0), Enter);

            Assert.False(doc.TakeUndoMark(out _));
        }

        // #80: RecordSpaceView inside a failed group refuses without mutating ViewHistory.
        [Fact]
        public void RecordSpaceView_InsideFailedGroup_RefusesWithoutMutatingViewHistory()
        {
            CadDocument doc = Blank();
            var view = new CadView(800, 600);
            view.ZoomTo(new DisplayBox(0, 0, 100, 100), 0.0);

            doc.BeginGroup("FAIL");
            CadEditResult boom = doc.ApplyEdit("BOOM", Array.Empty<CadEditRecord>(), _ =>
                throw new InvalidOperationException("boom")
            );
            Assert.False(boom.Succeeded);

            DisplayBox before = view.VisibleBox;
            view.ZoomTo(new DisplayBox(10, 10, 50, 50), 0.0);
            CadEditResult viewRes = doc.RecordSpaceView(doc.ModelSpace, view, before, "ZOOM", false);
            Assert.False(viewRes.Succeeded);
            Assert.Empty(doc.ViewHistory.Boxes(doc.ModelSpace));
            doc.EndGroup();
        }

        // #81: Renaming a layout while in Model space updates _lastPaperSpace so ActivePaperSpace keeps that layout.
        [Fact]
        public void LayoutRenameWhileInModelSpace_PreservesActivePaperSpace()
        {
            CadDocument doc = CadDocument.From(CadTemplate.CreateMetric(), "ren.dxf");
            Assert.NotNull(CadLayouts.Add(doc, "Layout2", "ISO A4", true));
            CadSpace layout1 = doc.Spaces.First(s =>
                string.Equals(s.Name, "Layout1", StringComparison.OrdinalIgnoreCase)
            );
            Assert.True(doc.ShowSpace(layout1).Succeeded);
            Assert.True(doc.ShowSpace(doc.ModelSpace).Succeeded);
            Assert.Equal("Layout1", doc.ActivePaperSpace().Name);

            CadMake.Run(doc, "rename_layout", new CadMakeArgs().Set("name", "Layout1").Set("new_name", "Sheet1"));
            Assert.Equal("Sheet1", doc.ActivePaperSpace().Name);
        }

        // #82: REFCLOSE Discard with singular host INSERT transform and null chain data do not throw.
        [Fact]
        public void RefEdit_DiscardSingularTransformAndNullChainData_DoNotThrow()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(insert);
            CadDocument doc = CadDocument.From(db, "ref.dxf");

            Assert.True(doc.OpenRefEdit(new[] { insert.Handle }, null).Succeeded);

            // Save to DXF, rewrite host INSERT's X scale (group 41) to 0.0 to simulate a singular transform on reopen.
            var ms = new MemoryStream();
            doc.Database.Save(ms);
            string dxfText = Encoding.UTF8.GetString(ms.ToArray());
            string insertMarker = "\n  0\nINSERT\n";
            int at = dxfText.IndexOf(insertMarker, StringComparison.Ordinal);
            Assert.True(at >= 0);
            int nextEntity = dxfText.IndexOf("\n  0\n", at + insertMarker.Length, StringComparison.Ordinal);
            string head = dxfText.Substring(0, nextEntity);
            string tail = dxfText.Substring(nextEntity);
            dxfText = head + "\n 41\n0.0" + tail;

            byte[] modified = Encoding.UTF8.GetBytes(dxfText);
            CadDocument reopened = CadDocument.From(DxfDatabase.Open(new MemoryStream(modified)), "ref.dxf");
            Assert.NotNull(reopened.RefEdit);
            Assert.True(reopened.CloseRefEdit(save: false).Succeeded);
        }

        // #83: FindNestedPick selects child entity even when its bounding box area overflows to +Infinity.
        [Fact]
        public void FindNestedPick_OverflowingEntityArea_StillPicksChildEntity()
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "HUGE" };
            db.BlockTable.Add(block);
            var hugeLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1E200, 1E200, 0));
            block.AppendEntity(hugeLine);
            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            db.ModelSpace.AppendEntity(insert);

            DxfEntity picked = CadDocument.FindNestedPick(db, insert, new GeoPoint2(10, 10), 5.0, entity: true);
            Assert.Equal(hugeLine.Handle, picked.Handle);
        }

        // #91: CadMake throws ArgumentException (not NullReferenceException) for null rows.
        [Fact]
        public void CadMake_NullRowsInSetRowsTableCellsInsertBlock_ThrowArgumentException()
        {
            var db = new DxfDatabase("AC1027");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            db.ModelSpace.AppendEntity(line);
            var block = new DxfBlockTableRecord { Name = "TAGGED" };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfAttributeDefinition
                {
                    Tag = "ID",
                    TextString = "1",
                    Position = GeoPoint3.Origin,
                }
            );
            CadDocument doc = CadDocument.From(db, "nullrows.dxf");

            IReadOnlyList<string> th = CadMake.Run(
                doc,
                "add_table",
                new CadMakeArgs().Set("at", new[] { 0.0, 0.0 }).Set("columns", 2.0).Set("rows", 2.0)
            );

            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(
                    doc,
                    "set_rows",
                    new CadMakeArgs().Set("handles", new[] { line.Handle }).Set("rows", new string[][] { null })
                )
            );
            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(
                    doc,
                    "table_cells",
                    new CadMakeArgs().Set("handle", th[0]).Set("cells", new string[][] { null })
                )
            );
            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(
                    doc,
                    "insert_block",
                    new CadMakeArgs()
                        .Set("name", "TAGGED")
                        .Set("at", new[] { 0.0, 0.0 })
                        .Set("rows", new string[][] { null })
                )
            );
        }

        // #98: CadMake HatchFromHandles rejects fractional color index and invalid layer name.
        [Fact]
        public void CadMake_HatchFromHandles_RejectsFractionalColorAndInvalidLayerName()
        {
            var db = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10.0);
            db.ModelSpace.AppendEntity(circle);
            CadDocument doc = CadDocument.From(db, "hatch.dxf");

            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(
                    doc,
                    "hatchFromHandles",
                    new CadMakeArgs().Set("handles", new[] { circle.Handle }).Set("color", 1.5)
                )
            );
            Assert.Throws<ArgumentException>(() =>
                CadMake.Run(
                    doc,
                    "hatchFromHandles",
                    new CadMakeArgs().Set("handles", new[] { circle.Handle }).Set("layer", "A\nB")
                )
            );
        }
    }
}
