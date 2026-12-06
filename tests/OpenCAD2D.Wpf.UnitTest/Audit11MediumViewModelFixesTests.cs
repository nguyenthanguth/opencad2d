using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit11 MEDIUM findings in <c>src/OpenCAD2D.Wpf/ViewModels</c>
    /// (#24, #27, #28, #29, #30, #31, #33, #36, #41, #44, #45, #46, #47, #48, #49).
    /// </summary>
    public sealed class Audit11MediumViewModelFixesTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        // ---- #24: Closed documents released by ToolPalettes, DesignCenter, and Hatch one-time origin

        [Fact]
        public void ToolPalettes_CloseDocument_ClearsCachedDocumentAndBlockPictures()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            CadDocument doc = main.Document;

            var block = new DxfBlockTableRecord { Name = "CHAIR", Origin = GeoPoint3.Origin };
            doc.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 5.0));

            var palettes = new ToolPalettesViewModel(main);
            try
            {
                var tool = CadTool.ForBlock("Chair", null, "CHAIR");
                palettes.ToolSet.Active.Insert(0, tool);
                palettes.Reload();
                _ = palettes.Items[0].Picture;

                FieldInfo picturesOfField = typeof(ToolPalettesViewModel).GetField(
                    "_picturesOf",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                Assert.Same(doc, picturesOfField.GetValue(palettes));

                main.AskSaveChanges = _ => CadSaveChoice.DontSave;
                Assert.True(main.CloseDocument(doc));

                Assert.Null(picturesOfField.GetValue(palettes));
            }
            finally
            {
                palettes.Detach();
            }
        }

        [Fact]
        public void DesignCenter_OpenDrawingsTab_RemovesClosedDocumentAndPreservesSelectionOnSearchOrOtherClose()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            CadDocument doc1 = main.Document;
            var b1 = new DxfBlockTableRecord { Name = "B1", Origin = GeoPoint3.Origin };
            doc1.Database.BlockTable.Add(b1);
            b1.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 5));

            main.NewDrawing();
            CadDocument doc2 = main.Document;

            var dc = new DesignCenterViewModel(main, new[] { _folder.FullPath });
            dc.Tab = "Open Drawings";
            Assert.Equal(2, dc.Roots.Count);

            DesignCenterNode doc1Node = dc.Roots[0];
            doc1Node.IsExpanded = true;
            DesignCenterNode blocks = doc1Node.Children.Single(c => c.ContentKind == CadDesignCenterKind.Blocks);
            blocks.IsSelected = true;
            Assert.Single(dc.Items);

            // Typing in the DRAWINGS search box must not clear DesignCenter's selection or items.
            main.SearchText = "D";
            Assert.Same(blocks, dc.Selected);
            Assert.Single(dc.Items);

            // Closing another open drawing removes only that drawing and keeps doc1's selection intact.
            main.AskSaveChanges = _ => CadSaveChoice.DontSave;
            Assert.True(main.CloseDocument(doc2));
            Assert.Single(dc.Roots);
            Assert.Same(blocks, dc.Selected);
            Assert.Single(dc.Items);

            // Closing the selected drawing removes it and clears the selection and items.
            Assert.True(main.CloseDocument(doc1));
            Assert.Empty(dc.Roots);
            Assert.Null(dc.Selected);
            Assert.Empty(dc.Items);
        }

        [Fact]
        public void DesignCenter_DroppedViewModel_IsGarbageCollected()
        {
            var main = new MainViewModel();
            main.NewDrawing();

            WeakReference weak = CreateDesignCenterOnOpenDrawings(main, _folder.FullPath);

            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            Assert.False(weak.IsAlive);

            // Firing OpenDocumentsChanged after collection must self-unsubscribe without throwing.
            main.NewDrawing();
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static WeakReference CreateDesignCenterOnOpenDrawings(MainViewModel main, string root)
        {
            var dc = new DesignCenterViewModel(main, new[] { root });
            dc.Tab = "Open Drawings";
            Assert.Single(dc.Roots);
            return new WeakReference(dc);
        }

        [Fact]
        public void DesignCenter_OpenDrawingsTab_AddsNewDrawingAndKeepsSortedOrderOnRename()
        {
            var main = new MainViewModel();
            main.NewDrawing();

            var dc = new DesignCenterViewModel(main, new[] { _folder.FullPath });
            dc.Tab = "Open Drawings";
            Assert.Single(dc.Roots);

            // Opening/creating a new drawing while DesignCenter is open must add it immediately.
            main.NewDrawing();
            Assert.Equal(2, dc.Roots.Count);
            Assert.Equal(new[] { "Drawing1.dwg", "Drawing2.dwg" }, dc.Roots.Select(r => r.Text).ToArray());

            // Renaming Drawing2 via SaveAs to a name that sorts before Drawing1 must keep Roots in sorted order.
            string firstPath = Path.Combine(_folder.FullPath, "A_first.dxf");
            Assert.True(main.SaveAs(firstPath));
            Assert.Equal(new[] { "A_first.dxf", "Drawing1.dwg" }, dc.Roots.Select(r => r.Text).ToArray());
            dc.RefreshOpenDrawings();
            Assert.Equal(new[] { "A_first.dxf", "Drawing1.dwg" }, dc.Roots.Select(r => r.Text).ToArray());
        }

        [Fact]
        public void MainViewModel_CloseDocumentBeforeHatchOriginRestore_ClearsRestoreAndDoesNotMutateClosedDoc()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            CadDocument first = main.Document;
            double originalX = first.HatchSettings.OriginX;
            double originalY = first.HatchSettings.OriginY;

            main.ShowHatchSettings = vm =>
            {
                vm.IsSpecifiedOrigin = true;
                vm.OriginX = "42";
                vm.OriginY = "24";
                vm.StoreAsDefault = false;
                return true;
            };

            main.Execute("HATCH");
            main.Execute("T");
            Assert.Equal(42.0, first.HatchSettings.OriginX);

            main.AskSaveChanges = _ => CadSaveChoice.DontSave;
            Assert.True(main.CloseDocument(first));

            // Running and ending another command on a second drawing must not mutate the closed document's hatch settings.
            main.NewDrawing();
            main.Execute("REGEN");

            Assert.Equal(42.0, first.HatchSettings.OriginX);
            Assert.Equal(24.0, first.HatchSettings.OriginY);
            Assert.NotEqual(originalX, first.HatchSettings.OriginX);
            Assert.NotEqual(originalY, first.HatchSettings.OriginY);
        }

        // ---- #27: QuickSelectViewModel.Operator raises IsValueListed

        [Fact]
        public void QuickSelect_ChangeOperatorToWildcardMatch_RaisesIsValueListed()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            var qs = new QuickSelectViewModel(main.Document, main.Session);
            qs.Property = "Layer";
            Assert.True(qs.IsValueListed);

            var raised = new List<string>();
            qs.PropertyChanged += (s, e) => raised.Add(e.PropertyName);

            qs.Operator = "* Wildcard Match";

            Assert.False(qs.IsValueListed);
            Assert.Contains(nameof(QuickSelectViewModel.IsValueListed), raised);
        }

        // ---- #28: RemoveViewportOverrides groups multiple viewports into one undo step

        [Fact]
        public void MainViewModel_RemoveViewportOverrides_MultipleViewports_IsSingleUndoStep()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            CadDocument doc = main.Document;
            CadSpace layout = doc.Spaces.First(s => !s.IsModel);
            main.SelectSpace(layout);

            var layer = new DxfLayerTableRecord { Name = "WALLS" };
            doc.Database.LayerTable.Add(layer);
            main.Execute("MVIEW");
            main.Execute("10,10");
            main.Execute("50,50");
            main.Execute("MVIEW");
            main.Execute("80,10");
            main.Execute("120,50");

            IReadOnlyList<DxfViewport> vps = CadViewportLayerEditor.LayoutViewports(doc);
            Assert.True(vps.Count >= 2);
            DxfViewport vp1 = vps[vps.Count - 2];
            DxfViewport vp2 = vps[vps.Count - 1];

            Assert.True(
                CadViewportLayerEditor
                    .SetColor(doc, vp1.Handle, "WALLS", DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1))
                    .Succeeded
            );
            Assert.True(
                CadViewportLayerEditor
                    .SetColor(doc, vp2.Handle, "WALLS", DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2))
                    .Succeeded
            );

            doc.Selection.Set(new[] { vp1.Handle, vp2.Handle });
            IReadOnlyList<CadMenuItemViewModel> menu = main.CanvasMenu();
            CadMenuItemViewModel remove = FindMenuItem(menu, "Remove Viewport Overrides for All Layers");
            Assert.NotNull(remove);
            remove.Command.Execute(null);

            Assert.False(layer.HasViewportOverrides(vp1));
            Assert.False(layer.HasViewportOverrides(vp2));

            // One Undo must restore overrides on BOTH viewports.
            Assert.True(doc.Undo());
            DxfLayerTableRecord restoredLayer = doc.Database.LayerTable["WALLS"];
            var restoredVp1 = (DxfViewport)doc.FindEntity(vp1.Handle);
            var restoredVp2 = (DxfViewport)doc.FindEntity(vp2.Handle);
            Assert.True(restoredLayer.HasViewportOverrides(restoredVp1));
            Assert.True(restoredLayer.HasViewportOverrides(restoredVp2));
        }

        // ---- #29: LinetypeManagerViewModel.Apply preserves unedited high-precision scales

        [Fact]
        public void LinetypeManager_ApplyWithoutEditingScales_PreservesPrecisionAndAddsNoUndoStep()
        {
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1032"), "Drawing1.dxf");
            doc.Database.Ltscale = 0.123456;
            doc.Database.Celtscale = 0.654321;

            var vm = new LinetypeManagerViewModel(doc);
            CadEditResult result = vm.Apply();

            Assert.Null(result);
            Assert.Equal(0.123456, doc.Database.Ltscale);
            Assert.Equal(0.654321, doc.Database.Celtscale);
            Assert.False(doc.CanUndo);
        }

        // ---- #30: CheckSpellingViewModel.Start preserves dictionary load error in Status

        [Fact]
        public void CheckSpelling_StartWithMissingDictionary_KeepsErrorInStatus()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            string status = null;
            main.ShowCheckSpelling = vm =>
            {
                vm.DictionaryFile = Path.Combine(_folder.FullPath, "missing.cus");
                vm.Start();
                status = vm.Status;
            };

            main.Execute("SPELL");

            Assert.NotNull(status);
            Assert.Contains("Cannot read custom dictionary", status, StringComparison.OrdinalIgnoreCase);
        }

        // ---- #31: PlotDialogViewModel.PlotStampSettings keeps edits when SessionStamp is null

        [Fact]
        public void PlotDialog_PlotStampSettingsWithNullSessionStamp_PreservesEditedStamp()
        {
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1032"), "Drawing1.dxf");
            var job = new CadPlotJob(doc.ModelSpace, new CadPlotSettings(), DisplayBox.Empty, null);
            var dialog = new PlotDialogViewModel(doc, job);
            dialog.SessionStamp = null;
            dialog.PlotStampOn = true;
            dialog.EditPlotStamp = vm =>
            {
                vm.UserField1 = "PROJECT-X";
                return true;
            };

            Assert.True(dialog.PlotStampSettings());
            Assert.NotNull(dialog.Settings.PlotStamp);
            Assert.Equal("PROJECT-X", dialog.Settings.PlotStamp.UserField1);
        }

        // ---- #33: PlotPreviewViewModel.ZoomAt zero size & ZoomWindow upper bound

        [Fact]
        public void PlotPreview_ZoomAtZeroSizeAndRepeatedZoomWindow_StayFiniteAndClamped()
        {
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1032"), "Drawing1.dxf");
            var preview = new PlotPreviewViewModel(doc, doc.ModelSpace, new CadPlotSettings(), DisplayBox.Empty);
            preview.ZoomOriginal(800, 600);
            double beforeScale = preview.PixelsPerMillimetre;
            double beforeX = preview.CenterX;
            double beforeY = preview.CenterY;

            preview.ZoomAt(10, 10, 1.2, 0, 0);

            Assert.Equal(beforeScale, preview.PixelsPerMillimetre);
            Assert.Equal(beforeX, preview.CenterX);
            Assert.Equal(beforeY, preview.CenterY);

            for (int i = 0; i < 400; i++)
            {
                preview.ZoomWindow(398, 298, 402, 302, 800, 600);
            }

            Assert.False(double.IsInfinity(preview.PixelsPerMillimetre));
            Assert.False(double.IsNaN(preview.PixelsPerMillimetre));
            Assert.False(double.IsNaN(preview.CenterX));
            Assert.False(double.IsNaN(preview.CenterY));
        }

        // ---- #36: Raster preview loads paths with '#' and '%20'

        [Fact]
        public void RasterPreviews_ExtendedAndSpecialPaths_LoadInImageAdjustAndXref()
        {
            string png = Path.Combine(_folder.FullPath, "Floor#2%20plan.png");
            WriteTinyPng(png);
            string extended = @"\\?\" + Path.GetFullPath(png);

            ImageSource xrefPreview = ExternalReferencesViewModel.PreviewOf(extended, true, null, 160, 120);
            Assert.NotNull(xrefPreview);

            var adjust = new ImageAdjustViewModel(new CadImageAdjustRequest(1, 50, 50, 0, extended));
            Assert.NotNull(adjust.Preview);
        }

        // ---- #41: SheetSetPublishOptionsViewModel.Accept handles bad start location and read-only .dst

        [Fact]
        public void SheetSetPublishOptions_AcceptOnReadOnlyDst_ReturnsFalseWithMessage()
        {
            string dst = Path.Combine(_folder.FullPath, "locked.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dst, "Locked", null);
            var vm = new SheetSetPublishOptionsViewModel(file, new CadPublishOptions());
            vm.Location = _folder.FullPath;

            File.SetAttributes(dst, FileAttributes.ReadOnly);
            try
            {
                Assert.False(vm.Accept());
                Assert.False(string.IsNullOrEmpty(vm.Message));
            }
            finally
            {
                File.SetAttributes(dst, FileAttributes.Normal);
            }
        }

        // ---- #46: DesignCenter caches BlockPictures per drawing

        [Fact]
        public void DesignCenter_BlockPictures_ReusesCacheWhileUneditedAndRefreshesAfterEdit()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            CadDocument doc = main.Document;

            var b1 = new DxfBlockTableRecord { Name = "B1", Origin = GeoPoint3.Origin };
            doc.Database.BlockTable.Add(b1);
            b1.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 5));

            var b2 = new DxfBlockTableRecord { Name = "B2", Origin = GeoPoint3.Origin };
            doc.Database.BlockTable.Add(b2);
            b2.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 10));

            var dc = new DesignCenterViewModel(main, new[] { _folder.FullPath });
            dc.Tab = "Open Drawings";
            DesignCenterNode drawing = dc.Roots[0];
            drawing.IsExpanded = true;
            DesignCenterNode blocks = drawing.Children.Single(c => c.ContentKind == CadDesignCenterKind.Blocks);
            blocks.IsSelected = true;

            Assert.Equal(2, dc.Items.Count);
            BlockPictures firstCache = dc.PicturesFor(drawing.Drawing, doc.Fonts, 64, 64);
            Assert.NotNull(dc.PictureOf(dc.Items[0], 64, 64));
            BlockPictures secondCache = dc.PicturesFor(drawing.Drawing, doc.Fonts, 64, 64);
            Assert.NotNull(dc.PictureOf(dc.Items[1], 64, 64));
            Assert.Same(firstCache, secondCache);

            // Edit the open drawing by creating a new block B3; DesignCenter must refresh its cache and draw B3.
            main.Execute("CIRCLE");
            main.Execute("0,0");
            main.Execute("5");
            main.Execute("-BLOCK");
            main.Execute("B3");
            main.Execute("0,0");
            main.Execute("L");
            main.Execute(string.Empty);

            dc.Select(blocks);
            DesignCenterItemViewModel b3Item = dc.Items.Single(i =>
                string.Equals(i.Name, "B3", StringComparison.OrdinalIgnoreCase)
            );
            BlockPictures refreshedCache = dc.PicturesFor(drawing.Drawing, doc.Fonts, 64, 64);
            Assert.NotSame(firstCache, refreshedCache);
            Assert.NotNull(dc.PictureOf(b3Item, 64, 64));
        }

        // ---- #47: SheetSetManager Change reopens already-closed drawings if a later drawing fails to close

        [Fact]
        public void SheetSetManager_ResaveAllSheets_WhenSecondDrawingFailsToClose_ReopensFirst()
        {
            string setDir = Path.Combine(_folder.FullPath, "set47");
            Directory.CreateDirectory(setDir);
            string s1 = WriteSheetDwg(setDir, "Sheet1.dwg", "Layout1");
            string s2 = WriteSheetDwg(setDir, "Sheet2.dwg", "Layout1");

            string dst = Path.Combine(setDir, "Proj.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dst, "Proj", null);
            file.Change(set =>
            {
                set.ImportLayouts(s1, new[] { "Layout1" }, false);
                set.ImportLayouts(s2, new[] { "Layout1" }, false);
            });

            var main = new MainViewModel { OpensInBackground = false };
            main.Open(s1);
            main.Open(s2);
            CadDocument doc2 = main.OpenDocumentOf(s2);
            Assert.NotNull(doc2);

            // Modify Sheet2 and make its file read-only so CloseForSheetSet fails to save it.
            main.Execute("LINE");
            main.Execute("0,0");
            main.Execute("10,0");
            main.Execute(string.Empty);
            Assert.True(doc2.IsModified);
            File.SetAttributes(s2, FileAttributes.ReadOnly);

            try
            {
                Assert.True(main.SheetSetManager.OpenSet(dst));
                Assert.False(main.SheetSetManager.ResaveAllSheets());

                // Sheet1 was closed first; it must have been reopened when Sheet2 failed.
                Assert.NotNull(main.OpenDocumentOf(s1));
                Assert.NotNull(main.OpenDocumentOf(s2));
            }
            finally
            {
                File.SetAttributes(s2, FileAttributes.Normal);
            }
        }

        // ---- #48: Unhandled exceptions on edge inputs across 5 ViewModels

        [Fact]
        public void ObjectMenus_TableDeletedBeforeAction_DoesNotThrow()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            CadDocument doc = main.Document;

            var table = new DxfTable(GeoPoint3.Origin, 2, 2, 10.0, 20.0);
            doc.ModelSpace.Block.AppendEntity(table);
            string handle = table.Handle;

            doc.Selection.Set(new[] { handle });
            IReadOnlyList<CadMenuItemViewModel> menu = main.CanvasMenu();
            CadMenuItemViewModel sizeCols = FindMenuItem(menu, "Size Columns Equally");
            CadMenuItemViewModel clearOverrides = FindMenuItem(menu, "Remove All Property Overrides");
            Assert.NotNull(sizeCols);
            Assert.NotNull(clearOverrides);

            // Delete the table before invoking the stale menu actions.
            main.Execute("ERASE");

            sizeCols.Command.Execute(null);
            clearOverrides.Command.Execute(null);
        }

        [Fact]
        public void DataLink_InvalidPathChars_SetsMessageInsteadOfThrowing()
        {
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1032"), "Drawing1.dxf");
            var vm = new ExcelDataLinkViewModel(doc, null);

            vm.File = "C:\\bad|path\\book.csv";

            Assert.False(string.IsNullOrEmpty(vm.Message));
        }

        [Fact]
        public void DesignCenter_BackToUnsavedOpenDrawing_SelectsUnsavedDrawing()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            string dir = Path.Combine(_folder.FullPath, "dc48");
            Directory.CreateDirectory(dir);

            var dc = new DesignCenterViewModel(main, new[] { dir });
            dc.Tab = "Open Drawings";
            dc.Roots[0].IsSelected = true;
            string unsavedTitle = dc.Roots[0].Text;

            dc.Tab = "Folders";
            dc.Roots[0].IsSelected = true;

            dc.Back();

            Assert.Equal("Open Drawings", dc.Tab);
            Assert.NotNull(dc.Selected);
            Assert.Equal(unsavedTitle, dc.Selected.Text);
        }

        [Fact]
        public void MainViewModel_EditSheetSetPublishOptions_CorruptDst_ReportsErrorInsteadOfThrowing()
        {
            string dst = Path.Combine(_folder.FullPath, "corrupt.dst");
            CadSheetSetFile file = CadSheetSetFile.Create(dst, "Corrupt", null);
            File.WriteAllText(dst, "not a valid dst file");
            File.SetLastWriteTimeUtc(dst, DateTime.UtcNow.AddMinutes(1));

            var main = new MainViewModel();
            bool shown = false;
            main.ShowSheetSetPublishOptions = vm =>
            {
                shown = true;
                return false;
            };

            main.EditSheetSetPublishOptions(file);

            Assert.False(shown);
            Assert.NotEmpty(main.History);
        }

        [Fact]
        public void XrefViewModel_OpenUnlaunchableFile_DoesNotThrow()
        {
            string bad = Path.Combine(_folder.FullPath, "missing.png");
            var main = new MainViewModel();
            main.NewDrawing();
            var xrefs = new ExternalReferencesViewModel(main);

            var reference = new CadExternalReference("missing", true, false, bad, bad, CadReferenceStatus.Loaded);
            var row = new ReferenceRowViewModel(reference, false);

            xrefs.Selected = row;
            MethodInfo openMethod = typeof(ExternalReferencesViewModel).GetMethod(
                "Open",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            openMethod.Invoke(xrefs, null);
        }

        // ---- #49: MainViewModel.Viewports AnnotationScales when no document is open

        [Fact]
        public void MainViewModel_ViewportAndAnnotationScales_WithNoDocument_DoNotThrow()
        {
            var main = new MainViewModel();
            Assert.Null(main.Document);

            MethodInfo drawingScales = typeof(MainViewModel).GetMethod(
                "DrawingScales",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            MethodInfo annotationScales = typeof(MainViewModel).GetMethod(
                "AnnotationScales",
                BindingFlags.Instance | BindingFlags.NonPublic
            );

            object ds = drawingScales.Invoke(main, null);
            object ans = annotationScales.Invoke(main, null);
            Assert.NotNull(ds);
            Assert.NotNull(ans);
        }

        private static CadMenuItemViewModel FindMenuItem(IEnumerable<CadMenuItemViewModel> items, string header)
        {
            foreach (CadMenuItemViewModel item in items)
            {
                if (string.Equals(item.Header, header, StringComparison.Ordinal))
                {
                    return item;
                }

                if (item.Items != null && item.Items.Count > 0)
                {
                    CadMenuItemViewModel found = FindMenuItem(item.Items, header);
                    if (found != null)
                    {
                        return found;
                    }
                }
            }

            return null;
        }

        private static void WriteTinyPng(string path)
        {
            var bmp = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[2 * 2 * 4], 2 * 4);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using (FileStream fs = File.Create(path))
            {
                encoder.Save(fs);
            }
        }

        private static string WriteSheetDwg(string folder, string fileName, string layoutName)
        {
            var db = new DxfDatabase("AC1032");
            db.Layouts.Single(l => l.LayoutName == "Layout1").LayoutName = layoutName;
            db.ModelSpace.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 5));
            string path = Path.Combine(folder, fileName);
            CadDocument.From(db, fileName).SaveAs(path);
            return path;
        }
    }
}
