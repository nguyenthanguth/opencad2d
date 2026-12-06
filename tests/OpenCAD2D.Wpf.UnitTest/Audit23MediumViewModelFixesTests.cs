using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit23 MEDIUM findings in <c>src/OpenCAD2D.Wpf/ViewModels</c>
    /// (#48–#60).
    /// </summary>
    public sealed class Audit23MediumViewModelFixesTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static CadDocument Document() => CadDocument.From(new DxfDatabase("AC1032"), "Drawing1.dxf");

        // ---- #48: PlotStyleEditorViewModel bounds checks & NotSupportedException

        [Fact]
        public void PlotStyleEditorViewModel_OutOfRangeIndicesEmptySheetAndNotSupportedPath_DoNotThrow()
        {
            CadPlotStyleSheet empty = CadPlotStyleSheet.NewNamed();
            FieldInfo stylesField = typeof(CadPlotStyleSheet).GetField(
                "_styles",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            Assert.NotNull(stylesField);
            ((List<CadPlotStyle>)stylesField.GetValue(empty)).Clear();
            var emptyVm = new PlotStyleEditorViewModel(empty, _folder.FullPath);
            Assert.Null(emptyVm.SelectedRow);

            CadPlotStyleSheet one = CadPlotStyleSheet.NewNamed();
            CadPlotStyle custom = one.AddStyle("Custom");
            ((List<CadPlotStyle>)stylesField.GetValue(one)).RemoveAt(0); // leave only "Custom" (no "Normal")
            typeof(CadPlotStyle)
                .GetField("_linetype", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(custom, -1);
            typeof(CadPlotStyle)
                .GetField("_lineweightIndex", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(custom, -1);
            var vm = new PlotStyleEditorViewModel(one, _folder.FullPath);
            Assert.NotNull(vm.SelectedRow.Linetype);
            Assert.NotNull(vm.SelectedRow.LineWeight);

            Assert.True(vm.DeleteStyle());
            Assert.Null(vm.SelectedRow);

            // Save to a path with NotSupportedException (colon in filename on Windows net48) must return false, not throw.
            CadPlotStyleSheet badSheet = CadPlotStyleSheet.NewNamed();
            badSheet.FileName = "bad:name.stb";
            var badSave = new PlotStyleEditorViewModel(badSheet, _folder.FullPath);
            badSave.MarkModified();
            Assert.False(badSave.Save());
            Assert.NotEmpty(badSave.Message);
        }

        // ---- #49: TableCellViewModel alignment 0 & InsertTableBlockViewModel ScaleValue when AutoFit

        [Fact]
        public void TableCellViewModel_ZeroAlignmentDoesNotCrash_AndInsertTableBlockScaleValueIsPositiveFinite()
        {
            var model = new MainViewModel();
            var db = new DxfDatabase("AC1032");
            db.NamedObjectsDictionary.SetAt("ACAD_TABLESTYLE", new DxfDBDictionary());
            var tableStyle = new DxfTableStyle();
            db.TableStyleDictionary.SetAt("Standard", tableStyle);
            var table = new DxfTable(GeoPoint3.Origin, 2, 2, 10.0, 20.0);
            table.SetAlignment(1, 0, DxfCellAlignment.BottomRight);
            db.ModelSpace.AppendEntity(table);
            // Simulate a DXF/DWG file whose table cell carries alignment 0 (none/unset).
            string dxfText = db.ToText();
            int entIdx = dxfText.IndexOf("ACAD_TABLE", StringComparison.Ordinal);
            Assert.True(entIdx >= 0);
            string head = dxfText.Substring(0, entIdx);
            string tail = dxfText
                .Substring(entIdx)
                .Replace("\n170\n9\n", "\n170\n0\n")
                .Replace("\r\n170\r\n9\r\n", "\r\n170\r\n0\r\n");
            DxfDatabase parsed = DxfDatabase.Parse(head + tail);
            DxfTable parsedTable = parsed.ModelSpace.OfType<DxfTable>().Single();
            Assert.Equal((DxfCellAlignment)0, parsedTable.Alignment(1, 0));
            CadDocument doc = CadDocument.From(parsed, "tbl.dxf");
            model.OpenDocument(doc, "tbl.dxf");

            var cellVm = new TableCellViewModel(model, parsedTable.Handle, 1, 0);
            Assert.Equal("Middle Center", cellVm.AlignmentName);
            MethodInfo sharedAlign = typeof(TableCellViewModel).GetMethod(
                "SharedAlignment",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            Assert.NotNull(sharedAlign);
            Assert.Equal("Middle Center", sharedAlign.Invoke(cellVm, new object[] { parsedTable }));

            var insertVm = new InsertTableBlockViewModel("A1", new[] { "B1" }, null);
            insertVm.AutoFit = false;
            insertVm.Scale = "NaN";
            insertVm.AutoFit = true;
            Assert.True(insertVm.IsValid);
            Assert.True(
                insertVm.ScaleValue > 0.0
                    && !double.IsNaN(insertVm.ScaleValue)
                    && !double.IsInfinity(insertVm.ScaleValue)
            );

            insertVm.AutoFit = false;
            insertVm.Scale = "-5";
            insertVm.AutoFit = true;
            Assert.True(insertVm.ScaleValue > 0.0);
        }

        // ---- #50: AttributeEditorViewModel rejects non-numeric height & non-positive WidthFactor

        [Fact]
        public void AttributeEditorViewModel_NonNumericHeightAndNonPositiveWidthFactor_AreRefused()
        {
            CadDocument document = Document();
            var row = new CadAttributeRow
            {
                Handle = "h1",
                Tag = "NO",
                Value = "1",
                TextStyle = "Standard",
                Layer = "0",
                Height = 2.5,
                WidthFactor = 1.0,
            };
            var request = new CadAttributeEditRequest(document, "TAG", "h0", new[] { row });
            var vm = new AttributeEditorViewModel(request);

            vm.Selected.Height = "abc";
            Assert.False(vm.TryClose(CadDialogAction.Ok));
            Assert.NotEmpty(vm.Message);

            vm.Selected.Height = "2.5";
            vm.Selected.WidthFactor = "0";
            Assert.False(vm.TryClose(CadDialogAction.Ok));
            Assert.NotEmpty(vm.Message);

            vm.Selected.WidthFactor = "-2";
            Assert.False(vm.TryClose(CadDialogAction.Ok));
            Assert.NotEmpty(vm.Message);

            vm.Selected.WidthFactor = "1.0";
            Assert.True(vm.TryClose(CadDialogAction.Ok));
        }

        // ---- #51: AttributeDefinitionViewModel preserves Point and exact Height/Rotation across Pick

        [Fact]
        public void AttributeDefinitionViewModel_PreservesPointAndUneditedHeightAndRotation()
        {
            CadDocument document = Document();
            var request = new CadAttributeDefinitionRequest(document, "Standard", 2.123456)
            {
                SpecifyOnScreen = false,
                Point = new GeoPoint3(10.123456, 20.654321, 5.555555),
                Rotation = 0.123456789,
            };

            var vm = new AttributeDefinitionViewModel(request);
            Assert.Equal("10.12", vm.X);
            Assert.Equal("20.65", vm.Y);
            Assert.Equal("5.56", vm.Z);

            vm.Close(CadDialogAction.Ok);
            Assert.Equal(10.123456, request.Point.X, 9);
            Assert.Equal(20.654321, request.Point.Y, 9);
            Assert.Equal(5.555555, request.Point.Z, 9);
            Assert.Equal(2.123456, request.Height, 9);
            Assert.Equal(0.123456789, request.Rotation, 9);
        }

        // ---- #52: Missing/mistimed Raise & RaiseCanExecuteChanged on 6 ViewModels

        [Fact]
        public void SixViewModels_RaiseCanOkMoveAndSelectionPropertiesAtTheRightTime()
        {
            CadDocument document = Document();

            // (1a) BlockDefinitionViewModel.SpecifyBasePointOnScreen
            var blockReq = new CadBlockDefinitionRequest(document);
            var blockVm = new BlockDefinitionViewModel(blockReq);
            blockVm.Name = "B1";
            blockVm.BaseX = "bad";
            Assert.False(blockVm.CanOk);
            bool blockCanOkRaised = false;
            blockVm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(BlockDefinitionViewModel.CanOk))
                {
                    blockCanOkRaised = true;
                }
            };
            blockVm.SpecifyBasePointOnScreen = true;
            Assert.True(blockCanOkRaised);
            Assert.True(blockVm.CanOk);

            // (1b) WriteBlockViewModel.BlockName
            var wbReq = new CadWriteBlockRequest(document);
            var wbVm = new WriteBlockViewModel(wbReq);
            bool wbCanOkRaised = false;
            wbVm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(WriteBlockViewModel.CanOk))
                {
                    wbCanOkRaised = true;
                }
            };
            wbVm.BlockName = "B1";
            Assert.True(wbCanOkRaised);

            // (1c) AttributeDefinitionViewModel.SpecifyOnScreen
            var attReq = new CadAttributeDefinitionRequest(document, "Standard", 2.5);
            var attVm = new AttributeDefinitionViewModel(attReq);
            attVm.Tag = "T1";
            attVm.SpecifyOnScreen = false;
            attVm.X = "bad";
            Assert.False(attVm.CanOk);
            bool attCanOkRaised = false;
            attVm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(AttributeDefinitionViewModel.CanOk))
                {
                    attCanOkRaised = true;
                }
            };
            attVm.SpecifyOnScreen = true;
            Assert.True(attCanOkRaised);
            Assert.True(attVm.CanOk);

            // (2) ConstraintSettingsViewModel.Move raises MoveUpCommand/MoveDownCommand CanExecuteChanged
            var csReq = new CadConstraintSettingsRequest(new CadConstraintSettings(), 2);
            var csVm = new ConstraintSettingsViewModel(csReq);
            csVm.SelectedRule = csVm.Rules[1];
            bool moveUpChanged = false;
            csVm.MoveUpCommand.CanExecuteChanged += (s, e) => moveUpChanged = true;
            csVm.MoveUpCommand.Execute(null);
            Assert.True(moveUpChanged);
            Assert.False(csVm.MoveUpCommand.CanExecute(null));

            // (3) DataExtractionViewModel.UseSelectedObjects updates SelectedHandles BEFORE raising NumberSelected
            var dxReq = new CadDataExtractionRequest(document);
            var dxVm = new DataExtractionViewModel(dxReq);
            string seenWhenRaised = null;
            dxVm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(DataExtractionViewModel.NumberSelected))
                {
                    seenWhenRaised = dxVm.NumberSelected;
                }
            };
            dxVm.UseSelectedObjects = true;
            Assert.Equal(dxVm.NumberSelected, seenWhenRaised);
            Assert.NotEqual(string.Empty, seenWhenRaised);

            // (4) ObjectScaleViewModel.Refresh raises Picked when list becomes empty
            var allScales = new[] { new CadScaleListRow("1:1", 1, 1), new CadScaleListRow("1:2", 1, 2) };
            var osReq = new CadObjectScaleRequest(
                allScales,
                new IReadOnlyList<string>[] { new[] { "1:1" }, new[] { "1:2" } }
            );
            var osVm = new ObjectScaleViewModel(osReq);
            Assert.NotNull(osVm.Picked);
            bool pickedRaised = false;
            osVm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(ObjectScaleViewModel.Picked))
                {
                    pickedRaised = true;
                }
            };
            osVm.IsCommonOnly = true;
            Assert.Empty(osVm.Scales);
            Assert.Null(osVm.Picked);
            Assert.True(pickedRaised);

            // (5) PublishImportChoiceViewModel.Selected raises CanOk
            var picVm = new PublishImportChoiceViewModel("a.dxf", new[] { "Setup1", "Setup2" });
            bool picCanOkRaised = false;
            picVm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(PublishImportChoiceViewModel.CanOk))
                {
                    picCanOkRaised = true;
                }
            };
            picVm.Selected = null;
            Assert.True(picCanOkRaised);
            Assert.False(picVm.CanOk);

            // (6) RenameRenumberViewDialogViewModel.Title raises CanPrevious/CanNext
            var views = new[]
            {
                new SheetViewEntry("id1", "1", "Plan", "A-101"),
                new SheetViewEntry("id2", "2", "Section", "A-102"),
                new SheetViewEntry("id3", "3", "Detail", "A-103"),
            };
            var rvVm = new RenameRenumberViewDialogViewModel(views, 1, (id, num, title) => true);
            bool prevRaised = false;
            bool nextRaised = false;
            rvVm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(RenameRenumberViewDialogViewModel.CanPrevious))
                {
                    prevRaised = true;
                }

                if (e.PropertyName == nameof(RenameRenumberViewDialogViewModel.CanNext))
                {
                    nextRaised = true;
                }
            };
            rvVm.Title = "";
            Assert.True(prevRaised);
            Assert.True(nextRaised);
            Assert.False(rvVm.CanPrevious);
            Assert.False(rvVm.CanNext);
        }

        // ---- #53: DesignCenterViewModel Tab clears SelectedItems, Reveal trailing slash, ResolveXref bad path

        [Fact]
        public void DesignCenterViewModel_TabSwitchClearsSelection_TrailingSlashNavigates_AndBadXrefPathSafe()
        {
            var model = new MainViewModel();
            var db = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "MYBLK" };
            db.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 5.0));
            // Add an external reference block with invalid path characters via DXF text.
            DxfBlockTableRecord xrefBlock = new DxfBlockTableRecord { Name = "BADXREF" };
            db.BlockTable.Add(xrefBlock);
            string dxf = db.ToText();
            int blkAt = dxf.IndexOf("BADXREF", StringComparison.Ordinal);
            Assert.True(blkAt >= 0);
            string before = dxf.Substring(0, blkAt);
            string after = dxf.Substring(blkAt);
            int flagAt = after.IndexOf("\n70\n", StringComparison.Ordinal);
            int crFlagAt = after.IndexOf("\r\n70\r\n", StringComparison.Ordinal);
            if (crFlagAt >= 0 && (flagAt < 0 || crFlagAt < flagAt))
            {
                int endFlag = after.IndexOf("\r\n", crFlagAt + 6, StringComparison.Ordinal);
                after =
                    after.Substring(0, crFlagAt) + "\r\n70\r\n4\r\n1\r\nC:\\bad|xref.dwg" + after.Substring(endFlag);
            }
            else if (flagAt >= 0)
            {
                int endFlag = after.IndexOf('\n', flagAt + 4);
                after = after.Substring(0, flagAt) + "\n70\n4\n1\nC:\\bad|xref.dwg" + after.Substring(endFlag);
            }

            DxfDatabase parsedDb = DxfDatabase.Parse(before + after);
            CadDocument doc = CadDocument.From(parsedDb, "open.dxf");
            model.OpenDocument(doc, "open.dxf");

            var dc = new DesignCenterViewModel(model);
            dc.Tab = "Open Drawings";
            DesignCenterNode docNode = dc.Roots.Single();
            docNode.IsExpanded = true;
            DesignCenterNode blocksNode = docNode.Children.Single(c =>
                c.Kind == DesignCenterNodeKind.Content && c.ContentKind == CadDesignCenterKind.Blocks
            );
            dc.Select(blocksNode);
            Assert.NotEmpty(dc.Items);
            dc.SetSelectedItems(new[] { dc.Items[0] });
            Assert.NotEmpty(dc.SelectedItems);

            // Switch to Folders: SelectedItems must be cleared so closed CadDocument is not retained.
            dc.Tab = "Folders";
            Assert.Empty(dc.SelectedItems);
            Assert.Null(dc.Preview);

            // NavigateTo with trailing backslash must find folder.
            string sub = Path.Combine(_folder.FullPath, "sub");
            Directory.CreateDirectory(sub);
            var dc2 = new DesignCenterViewModel(model, new[] { _folder.FullPath });
            Assert.True(dc2.NavigateTo(sub + Path.DirectorySeparatorChar, null));

            // ResolveXref on a block with invalid path chars must not throw ArgumentException on net48.
            var badItem = new DesignCenterItemViewModel(
                dc,
                DesignCenterItemKind.Item,
                "BADXREF",
                string.Empty,
                "C:\\bad|owner.dxf"
            )
            {
                ContentKind = CadDesignCenterKind.Xrefs,
                Drawing = docNode.Drawing,
            };
            MethodInfo resolveXref = typeof(DesignCenterViewModel).GetMethod(
                "ResolveXref",
                BindingFlags.Static | BindingFlags.NonPublic
            );
            Assert.NotNull(resolveXref);
            object resolved = resolveXref.Invoke(null, new object[] { badItem });
            Assert.Null(resolved);
        }

        // ---- #54: 5 dialog behaviour fixes (Rename, TextStyle Filter, Layer ColorName, SelectColor, DraftingSettings)

        [Fact]
        public void FiveDialogs_MatchAutoCadBehaviourOnRenameFilterLayerColorSelectColorAndPolarDist()
        {
            // (1) RenameViewModel: typing nonexistent OldName must NOT rename previously selected item
            CadDocument doc = Document();
            doc.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "Layer1" });
            var renameReq = new CadRenameRequest(
                doc,
                new Dictionary<string, IReadOnlyList<string>> { ["Layers"] = new[] { "Layer1" } }
            );
            var renameVm = new RenameViewModel(renameReq);
            renameVm.Kind = "Layers";
            renameVm.Item = "Layer1";
            renameVm.OldName = "Typo";
            renameVm.NewName = "NewName";
            Assert.False(renameVm.RenameTo());
            Assert.Contains("Layer1", renameVm.Items);
            Assert.DoesNotContain("NewName", renameVm.Items);

            // (2) TextStyleViewModel.Filter calls Settle() before reloading
            var styleVm = new TextStyleViewModel(doc);
            styleVm.Height = "5";
            Assert.True(styleVm.IsDirty);
            bool asked = false;
            styleVm.AskSave = _ =>
            {
                asked = true;
                return null; // Cancel
            };
            styleVm.Filter = TextStyleViewModel.StylesInUse;
            Assert.True(asked);
            Assert.Equal(TextStyleViewModel.AllStyles, styleVm.Filter);
            Assert.Equal("5", styleVm.Height);

            // (3) LayerRowViewModel.ColorName allows changing True Color back to its fallback ACI
            DxfLayerTableRecord layer0 = doc.Database.LayerTable["0"];
            CadLayerEditor.SetColor(doc, "0", DxfColor.FromRgb(255, 255, 255));
            Assert.True(layer0.Color.IsByColor);
            short fallbackAci = layer0.Color.ColorIndex;
            var layerMgr = new LayerManagerViewModel(doc);
            LayerRowViewModel row0 = layerMgr.Rows.Single(r => r.Name == "0");
            row0.ColorName = fallbackAci.ToString(CultureInfo.InvariantCulture);
            Assert.False(doc.Database.LayerTable["0"].Color.IsByColor);

            // (4) SelectColorViewModel allows changing ByLayer to True Color 0,0,0
            var colorVm = new SelectColorViewModel(DxfColor.ByLayer, true);
            colorVm.TrueColorText = "0,0,0";
            Assert.True(colorVm.Color.IsByColor);
            Assert.False(colorVm.Color.IsByLayer);

            // (5) DraftingSettingsViewModel.ApplySnap does not swallow PolarDistance edited while Grid snap applied
            var main = new MainViewModel();
            main.NewDrawing();
            var dsVm = new DraftingSettingsViewModel(main, "Snap and Grid");
            dsVm.IsPolarSnapType = true;
            dsVm.PolarDistance = "25";
            dsVm.IsGridSnapType = true;
            Assert.True(dsVm.Apply());
            Assert.NotEqual(25.0, main.Settings.PolarDistance);
            dsVm.IsPolarSnapType = true;
            Assert.True(dsVm.Apply());
            Assert.Equal(25.0, main.Settings.PolarDistance, 9);
        }

        // ---- #55: Preview/Cancel/Failure does not mutate original state (3 ViewModels)

        [Fact]
        public void TransmittalSelectionFiltersAndDataExtraction_CancelDoesNotMutateOriginalState()
        {
            // (1) TransmittalViewModel.ViewReport does not persist Notes/UpdateFields on Cancel
            using (var kit = new SheetSetDialogKit())
            {
                CadSheetSetFile file = kit.Make();
                var transmittal = new CadTransmittal(file, null, null);
                transmittal.Notes = "Original notes";
                transmittal.UpdateFields = false;
                var vm = new TransmittalViewModel(transmittal, null);
                vm.Notes = "Edited notes";
                vm.UpdateFields = true;
                string reported = null;
                vm.ShowReport = text => reported = text;
                vm.ViewReport();
                Assert.NotNull(reported);
                Assert.Equal("Original notes", transmittal.Notes);
                Assert.False(transmittal.UpdateFields);
            }

            // (2) SelectionFiltersViewModel: CurrentName change & failed SaveAs do not mutate _filter before Commit
            CadDocument doc = Document();
            var filter = new CadSelectionFilter();
            filter.Lines.Add(new CadFilterLine(CadFilterProperty.Object, "LINE"));
            filter.SaveAs("LinesOnly");
            filter.Lines.Clear();
            filter.Lines.Add(new CadFilterLine(CadFilterProperty.Object, "CIRCLE"));
            filter.CurrentName = CadSelectionFilter.Unnamed;

            var sfVm = new SelectionFiltersViewModel(doc, filter);
            sfVm.CurrentName = "LinesOnly";
            // Without calling Commit/TryApply (i.e. Cancel), _filter must still have CIRCLE and *unnamed!
            Assert.Equal(CadSelectionFilter.Unnamed, filter.CurrentName);
            Assert.Single(filter.Lines);
            Assert.Equal("CIRCLE", filter.Lines[0].Value);

            sfVm.SaveName = "";
            sfVm.SaveAs();
            Assert.NotNull(sfVm.Message);
            Assert.Single(filter.Lines);
            Assert.Equal("CIRCLE", filter.Lines[0].Value);

            // (3) DataExtractionViewModel.LeaveBegin: cancelling SaveAs does not mutate request.Settings, and bad path does not throw
            var req = new CadDataExtractionRequest(doc);
            CadExtractionSettings originalSettings = req.Settings;
            string dxePath = Path.Combine(_folder.FullPath, "template.dxe");
            var tpl = new CadExtractionSettings { Title = "FromTemplate" };
            tpl.Save(dxePath);

            var dxVm = new DataExtractionViewModel(req);
            dxVm.IsUseTemplate = true;
            dxVm.ExistingFile = "C:\\bad|path.dxe";
            dxVm.Next();
            Assert.Equal(DataExtractionPage.Begin, dxVm.Page);
            Assert.NotEmpty(dxVm.Message);

            dxVm.ExistingFile = dxePath;
            dxVm.AskSaveAs = _ => null; // user cancels SaveAs
            dxVm.Next();
            Assert.Equal(DataExtractionPage.Begin, dxVm.Page);
            Assert.Same(originalSettings, req.Settings);
        }

        // ---- #56: LeaderSettingsViewModel & PublishViewModel do not block OK on disabled controls

        [Fact]
        public void LeaderSettingsAndPublish_IgnoreInvalidValuesInDisabledBoxes()
        {
            CadDocument doc = Document();
            var qReq = new CadQLeaderRequest(doc, new CadQLeaderSettings(), string.Empty);
            var qVm = new LeaderSettingsViewModel(qReq);
            qVm.MaxPoints = "1";
            qVm.NoLimit = true;
            Assert.True(qVm.Ok());

            var list = new CadPublishList(doc);
            list.AddCurrentDrawing();
            var pVm = new PublishViewModel(list);
            pVm.PublishTo = "Plotter named in page setup";
            pVm.CopiesText = "abc";
            pVm.PublishTo = "PDF";
            Assert.False(pVm.IsCopiesEnabled);
            Assert.True(pVm.Accept());
        }

        // ---- #57: Empty / null / exception guards on 5 ViewModels

        [Fact]
        public void FiveViewModels_EmptyHandlesNullDocumentAndInvalidPaths_AreSafelyGuarded()
        {
            var main = new MainViewModel();

            // (1) HatchTabViewModel with empty handles & Document == null GapTolerance
            var hatchTab = new HatchTabViewModel(main, Array.Empty<string>());
            Assert.False(hatchTab.IsValid());
            bool gapRaised = false;
            hatchTab.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(HatchTabViewModel.GapTolerance))
                {
                    gapRaised = true;
                }
            };
            hatchTab.GapTolerance = "99999";
            Assert.True(gapRaised);
            hatchTab.GapTolerance = "1"; // Document is null, must not throw NullReferenceException

            // (2) ImageTabViewModel with Document == null and a non-empty handle list
            var imageTab = new ImageTabViewModel(main, new[] { "1A" });
            imageTab.ShowImage = false;
            imageTab.Transparency = true;

            // (4) ShareDownloadViewModel ChooseFolder with empty SaveTo on net48
            var shareVm = new ShareDownloadViewModel(main);
            bool askedFolder = false;
            shareVm.AskFolder = _ =>
            {
                askedFolder = true;
                return null;
            };
            MethodInfo chooseFolder = typeof(ShareDownloadViewModel).GetMethod(
                "ChooseFolder",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            Assert.NotNull(chooseFolder);
            chooseFolder.Invoke(shareVm, null);
            Assert.True(askedFolder);

            // (5) ToolPalettesViewModel Move with foreign item/before, Export/Import invalid path, Drop invalid path
            var tpVm = new ToolPalettesViewModel(main);
            int beforeCount = tpVm.Active.Tools.Count;
            CadTool foreign = CadTool.ForCommand("F", "ARC");
            var foreignItem = new ToolItemViewModel(tpVm, foreign);
            if (tpVm.Items.Count > 0)
            {
                tpVm.Move(foreignItem, tpVm.Items[0]);
                Assert.Equal(beforeCount, tpVm.Active.Tools.Count);

                CadTool firstTool = tpVm.Items[0].Tool;
                tpVm.Move(tpVm.Items[0], foreignItem);
                Assert.Same(firstTool, tpVm.Active.Tools.Last());
            }

            Assert.False(tpVm.Export("C:\\bad|file.json", true));
            Assert.False(tpVm.Import("C:\\bad|file.json"));
            int countBeforeBadDrop = tpVm.Active.Tools.Count;
            Assert.False(
                tpVm.Drop(
                    DesignCenterDrag.Format,
                    DesignCenterDrag.Write("C:\\bad|draw.dwg", null, Array.Empty<string>())
                )
            );
            Assert.Equal(countBeforeBadDrop, tpVm.Active.Tools.Count);
        }

        // ---- #58: SheetSetCustomPropertiesViewModel trim & NewSheetSetViewModel owner change

        [Fact]
        public void SheetSetCustomProperties_TrimsDuplicateCheck_AndNewSheetSetAppliesOwnerChange()
        {
            using (var kit = new SheetSetDialogKit())
            {
                CadSheetSetFile file = kit.Make();
                var vm = new SheetSetCustomPropertiesViewModel(file);
                vm.Add("DrawnBy", "Alice", CadSheetSetPropertyFlags.Set);
                Assert.NotNull(vm.WhyNotName(" DrawnBy "));
                Assert.Throws<ArgumentException>(() => vm.Add(" DrawnBy ", "Bob", CadSheetSetPropertyFlags.Set));

                // (2) NewSheetSetViewModel.ApplyDraft preserves owner change even when value is unchanged
                string dst = Path.Combine(_folder.FullPath, "owner_test.dst");
                CadSheetSetFile setFile = CadSheetSetFile.Create(dst, "OwnerTest");
                setFile.Change(s => s.AddCustomProperty("DrawnBy", "Alice", CadSheetSetPropertyFlags.Set));

                var wizard = new NewSheetSetViewModel(new MainViewModel());
                wizard.NextCommand.Execute(null); // Begin -> Example
                wizard.AskExample = _ => dst;
                wizard.BrowseExampleCommand.Execute(null);
                wizard.NextCommand.Execute(null); // Example -> Details
                wizard.Name = "OwnerResult";
                wizard.Folder = _folder.FullPath;
                wizard.AskProperties = draft =>
                {
                    var props = new SheetSetCustomPropertiesViewModel(draft);
                    props.SelectedItem = props.Items.Single(i => i.Name == "DrawnBy");
                    props.DeleteSelected();
                    props.Add("DrawnBy", "Alice", CadSheetSetPropertyFlags.Sheet);
                    Assert.True(props.Apply());
                    return true;
                };
                wizard.OpenProperties();
                wizard.NextCommand.Execute(null); // Details -> Confirm
                Assert.True(wizard.Finish());

                CadSheetSetFile created = CadSheetSetFile.Open(Path.Combine(_folder.FullPath, "OwnerResult.dst"));
                CadSheetSetProperty prop = created.SheetSet.FindCustomProperty("DrawnBy");
                Assert.NotNull(prop);
                Assert.True(prop.IsSheetProperty);
            }
        }

        // ---- #59: Path.* safety on net48 in GlobalSettingsViewModel, AttributeExtractionViewModel, SaveAsPdfViewModel

        [Fact]
        public void GlobalSettingsAttextAndSaveAsPdf_BadPathCharacters_DoNotThrowArgumentException()
        {
            var main = new MainViewModel();
            var gs = new GlobalSettingsViewModel(main);
            Assert.False(gs.ImportPgp("C:\\bad|aliases.pgp"));
            Assert.NotEmpty(gs.Notice);

            var attReq = new CadAttextRequest();
            var attVm = new AttributeExtractionViewModel(attReq);
            attVm.OutputFile = "C:\\bad|out.txt";
            attVm.IsDxf = true;
            Assert.True(attVm.IsDxf);

            var pdfJob = new CadExportJob("PDF", new[] { "PDF" }, "PDF", "Drawing1.pdf")
            {
                PdfOptions = new CadExportPdfOptions(true, new CadPlotSettings(), new CadPlotStamp()),
            };
            var pdfVm = new SaveAsPdfViewModel(pdfJob);
            pdfVm.FileName = "C:\\bad|export";
            Assert.False(pdfVm.Accept());
            Assert.NotEmpty(pdfVm.Message);
        }

        // ---- #60: Precision preserved on OK without editing (ShownNumber) & MlineStyleEditViewModel invalid Offset

        [Fact]
        public void DialogViewModels_OkWithoutEditing_PreservesExactPrecisionAndRejectsInvalidMlineOffset()
        {
            CadDocument doc = Document();

            // ToolPropertiesViewModel: Scale = 0.00001 displays as "0", OK must succeed and keep 0.00001
            CadTool blockTool = CadTool.ForBlock("B", null, "B");
            blockTool.Scale = 0.00001;
            var tpVm = new ToolPropertiesViewModel(blockTool, new[] { "0" }, new[] { "Continuous" });
            Assert.True(tpVm.CanOk);
            Assert.True(tpVm.Apply());
            Assert.Equal(0.00001, blockTool.Scale, 12);

            // OverkillViewModel: Tolerance = 1e-9 displays as "0", Commit must keep 1e-9
            var okSettings = new CadOverkillSettings { Tolerance = 1e-9 };
            var okReq = new CadOverkillRequest(okSettings, 1);
            var okVm = new OverkillViewModel(okReq);
            okVm.Commit();
            Assert.Equal(1e-9, okSettings.Tolerance, 15);

            // ParagraphViewModel with LUPREC = 0: LineSpacing = 1.5x must stay 1.5x on OK
            var main = new MainViewModel();
            var db = new DxfDatabase("AC1032");
            var mtext = new DxfMText
            {
                Location = GeoPoint3.Origin,
                TextHeight = 2.5,
                Width = 100.0,
                Contents = "\\psm1.5;Hello",
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument mdoc = CadDocument.From(db, "p.dxf");
            main.OpenDocument(mdoc, "p.dxf");
            Assert.True(main.EditTextAt(mtext.Handle));
            var paraVm = new ParagraphViewModel(main.TextEditor.Editor, 100.0, 0);
            Assert.True(paraVm.Ok());
            Assert.Equal(1.5, main.TextEditor.Editor.FormatOf(0).LineSpacingValue, 9);

            // PlotStampViewModel: exact precision preserved
            var stamp = new CadPlotStamp
            {
                OffsetX = 0.0000123,
                OffsetY = 0.0000456,
                TextHeight = 0.00001,
            };
            var psVm = new PlotStampViewModel(stamp);
            Assert.True(psVm.TryAccept());
            Assert.Equal(0.0000123, stamp.OffsetX, 12);
            Assert.Equal(0.00001, stamp.TextHeight, 12);

            // ConstraintSettingsViewModel: exact precision preserved
            var csSettings = new CadConstraintSettings { AutoDistance = 0.0000123, AutoAngle = 0.0000456 };
            var csVm = new ConstraintSettingsViewModel(new CadConstraintSettingsRequest(csSettings, 2));
            csVm.Commit();
            Assert.Equal(0.0000123, csSettings.AutoDistance, 12);
            Assert.Equal(0.0000456, csSettings.AutoAngle, 12);

            // MTextMaskViewModel: exact precision preserved
            var maskVm = new MTextMaskViewModel(new CadMTextMask(true, 1.234567, true, DxfColor.FromRgb(255, 0, 0)));
            Assert.True(maskVm.Ok());
            Assert.Equal(1.234567, maskVm.Result.OffsetFactor, 9);

            // MlineStyleEditViewModel: exact StartAngle/EndAngle preserved & invalid Offset rejected
            var mlSettings = new DxfMlineStyleSettings { StartAngle = 1.23456789, EndAngle = 1.56789123 };
            mlSettings.Elements.Add(new DxfMlineStyleElement(0.5, DxfColor.ByLayer, "BYLAYER"));
            var mlVm = new MlineStyleEditViewModel("Test", mlSettings, false, new[] { "BYLAYER" });
            Assert.True(mlVm.TryAccept());
            Assert.Equal(1.23456789, mlSettings.StartAngle, 9);
            Assert.Equal(1.56789123, mlSettings.EndAngle, 9);
            mlVm.Offset = "abc";
            Assert.False(mlVm.TryAccept());

            // EditAttributeViewModel: exact precision preserved
            var attRow = new CadAttributeDefinitionRow
            {
                Handle = "h1",
                Tag = "T1",
                Prompt = "P1",
                Default = "D1",
                TextStyle = "Standard",
                Layer = "0",
                Height = 2.123456,
                Rotation = 0.1234567,
                WidthFactor = 0.876543,
                Oblique = 0.054321,
            };
            var editAttVm = new EditAttributeViewModel(doc, "BLK", attRow);
            Assert.True(editAttVm.Ok());
            Assert.Equal(2.123456, editAttVm.Edited.Height, 9);
            Assert.Equal(0.1234567, editAttVm.Edited.Rotation, 9);
            Assert.Equal(0.876543, editAttVm.Edited.WidthFactor, 9);
            Assert.Equal(0.054321, editAttVm.Edited.Oblique, 9);

            // MTextSizeViewModel: exact precision preserved when LUPREC = 0
            var sizeVm = new MTextSizeViewModel(false, 0.123456, 0);
            Assert.True(sizeVm.Ok());
            Assert.Equal(0.123456, sizeVm.Value, 9);

            // UcsDepthViewModel: exact precision preserved when OK is clicked without editing
            var ucsReq = new CadUcsDialogRequest(doc);
            ucsReq.SetDepth(ucsReq.OrthoRows[0], 1.23456789);
            var ucsVm = new UcsManagerViewModel(ucsReq);
            ucsVm.SelectedOrtho = ucsVm.OrthoRows[0];
            UcsDepthViewModel depthVm = null;
            ucsVm.DepthRequested += (s, d) => depthVm = d;
            ucsVm.OrthoDepthCommand.Execute(null);
            Assert.NotNull(depthVm);
            Assert.Equal("1.2346", depthVm.Text);
            Assert.True(depthVm.Accept());
            Assert.Equal(1.23456789, ucsVm.OrthoRows[0].Row.Depth, 9);

            // ColumnSettingsViewModel: exact precision preserved for None and Static when LUPREC = 0
            var noneColVm = new ColumnSettingsViewModel(CadMTextFrame.Of(120.123456), 2.5, 1, 0);
            Assert.Equal("120", noneColVm.TotalText);
            Assert.True(noneColVm.Ok());
            Assert.Equal(120.123456, noneColVm.Result.Width, 9);

            CadMTextFrame staticFrame = CadMTextFrame
                .Of(120.0)
                .WithColumns(DxfColumnType.StaticColumns, 40.123456, 5.678912, 2, false)
                .WithHeight(80.234567);
            var staticColVm = new ColumnSettingsViewModel(staticFrame, 2.5, 2, 0);
            Assert.Equal("40", staticColVm.ColumnText);
            Assert.Equal("6", staticColVm.GutterText);
            Assert.Equal("80", staticColVm.HeightText);
            Assert.True(staticColVm.Ok());
            Assert.Equal(40.123456, staticColVm.Result.ColumnWidth, 9);
            Assert.Equal(5.678912, staticColVm.Result.Gutter, 9);
            Assert.Equal(80.234567, staticColVm.Result.Height, 9);
        }
    }
}
