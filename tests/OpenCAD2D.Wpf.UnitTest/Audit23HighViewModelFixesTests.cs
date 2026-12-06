using System;
using System.Collections.Specialized;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit23 HIGH findings in <c>src/OpenCAD2D.Wpf/ViewModels</c>
    /// (#4, #5, #6, #15, #16, #17, #18, #19, #20, #21, #22).
    /// </summary>
    public sealed class Audit23HighViewModelFixesTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static CadDocument Document() => CadDocument.From(new DxfDatabase("AC1032"), "Drawing1.dxf");

        private static CadMTextEditor EditMText(double textHeight)
        {
            var model = new MainViewModel();
            var database = new DxfDatabase("AC1032");
            var mtext = new DxfMText
            {
                Location = GeoPoint3.Origin,
                TextHeight = textHeight,
                Width = 100.0,
                Contents = "Line 1\\PLine 2",
            };
            database.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(database, "notes.dxf");
            model.OpenDocument(document, "notes.dxf");
            Assert.True(model.EditTextAt(mtext.Handle));
            return model.TextEditor.Editor;
        }

        // ---- #4: DimStyleEditViewModel Tolerance Method = "Deviation" when Dimtp == Dimtm == 0

        [Fact]
        public void DimStyleEdit_Tolerances_SelectingDeviationWhenUpperEqualsLowerStaysDeviationAndEnablesLower()
        {
            CadDocument document = Document();
            var manager = new DimStyleManagerViewModel(document);
            DimStyleEditViewModel editor = manager.CreateModify();

            var fields = editor.FieldsOf("Tolerances");
            DimFieldViewModel method = fields.Single(f => f.Label == "Method");
            DimFieldViewModel upper = fields.Single(f => f.Label == "Upper value");
            DimFieldViewModel lower = fields.Single(f => f.Label == "Lower value");

            method.SelectedChoice = method.Choices.Single(c => c.Label == "Deviation");

            Assert.Equal("Deviation", method.SelectedChoice.Label);
            Assert.True(lower.IsEnabled);

            string initialLower = lower.Text;
            upper.Text = "0.5";
            Assert.Equal("Deviation", method.SelectedChoice.Label);
            Assert.Equal(initialLower, lower.Text);
        }

        // ---- #5: MLeaderStyleViewModels typing "0.5", "10", and "1e20"

        [Fact]
        public void MLeaderStyleEdit_TypingScaleZeroThenHalfAndMaxPointsOneThenTenIsNotOverwrittenAndClampsOverflow()
        {
            CadDocument document = Document();
            var manager = new MLeaderStyleManagerViewModel(document);
            MLeaderStyleEditViewModel editor = manager.CreateModify();

            MLeaderFieldViewModel specify = editor.FieldsOf("Leader Structure").Single(f => f.Label == "Specify scale");
            specify.Text = "0";
            Assert.Equal("0", specify.Text);
            specify.Text = "0.5";
            Assert.Equal("0.5", specify.Text);

            MLeaderFieldViewModel maxPoints = editor
                .FieldsOf("Leader Structure")
                .Single(f => f.Label == "Maximum leader points");
            maxPoints.LeadChecked = true;
            maxPoints.Text = "1";
            Assert.Equal("1", maxPoints.Text);
            maxPoints.Text = "10";
            Assert.Equal("10", maxPoints.Text);
            Assert.True(editor.Ok());

            var style = (DxfMLeaderStyle)document.Database.MLeaderStyleDictionary["Standard"];
            Assert.Equal(0.5, style.Scale, 9);
            Assert.Equal(10, style.MaxLeaderSegmentsPoints);

            MLeaderStyleEditViewModel editor2 = manager.CreateModify();
            MLeaderFieldViewModel maxPoints2 = editor2
                .FieldsOf("Leader Structure")
                .Single(f => f.Label == "Maximum leader points");
            maxPoints2.Text = "1e20";
            Assert.True(editor2.Ok());
            Assert.Equal(int.MaxValue, style.MaxLeaderSegmentsPoints);
        }

        // ---- #6: ParagraphViewModel Exactly / At least line spacing scaled by MTEXT height

        [Fact]
        public void ParagraphViewModel_ExactlyLineSpacing_ScalesBoundsByTextHeight()
        {
            CadMTextEditor tallEditor = EditMText(10.0);
            var tallDialog = new ParagraphViewModel(tallEditor, 100.0);
            tallDialog.IsLineSpacingOn = true;
            tallDialog.LineSpacingMode = "Exactly";
            Assert.Equal("10.0000", tallDialog.LineSpacingText);
            Assert.True(tallDialog.Ok());

            CadMTextEditor smallEditor = EditMText(0.1);
            var smallDialog = new ParagraphViewModel(smallEditor, 100.0);
            smallDialog.IsLineSpacingOn = true;
            smallDialog.LineSpacingMode = "Exactly";
            Assert.Equal("0.1000", smallDialog.LineSpacingText);
            smallDialog.LineSpacingText = "4.0";
            Assert.False(smallDialog.Ok());
            Assert.Contains("0.0250", smallDialog.Notice);
            Assert.Contains("0.4000", smallDialog.Notice);

            smallDialog.LineSpacingText = "0.1000";
            Assert.True(smallDialog.Ok());
        }

        // ---- #15: ToolPropertiesViewModel special LineWeight values (-1, -2, -3)

        [Fact]
        public void ToolPropertiesViewModel_ByLayerByBlockDefaultLineWeight_RoundTripsWithoutResetting()
        {
            CadDocument document = Document();
            foreach (var pair in new[] { ("ByLayer", -1), ("ByBlock", -2), ("Default", -3) })
            {
                CadTool tool = CadTool.ForCommand("Line", "LINE");
                var vm = new ToolPropertiesViewModel(tool, new[] { "0" }, new[] { "Continuous" });
                vm.LineWeight = pair.Item1;
                Assert.True(vm.Apply());
                Assert.Equal(pair.Item2, tool.LineWeight);

                var reopened = new ToolPropertiesViewModel(tool, new[] { "0" }, new[] { "Continuous" });
                Assert.Equal(pair.Item1, reopened.LineWeight);
                Assert.True(reopened.Apply());
                Assert.Equal(pair.Item2, tool.LineWeight);
            }
        }

        // ---- #16: ViewManagerViewModel.Write() preserves height/width changes across Rename

        [Fact]
        public void ViewManagerViewModel_RenameAndResizeTogether_AppliesBothAndRefusesInvalidSize()
        {
            var model = new MainViewModel();
            model.NewDrawing();
            model.Execute("-VIEW");
            model.Execute("W");
            model.Execute("V1");
            model.Execute("0,0");
            model.Execute("200,100");

            bool ran = false;
            bool firstApply = false;
            double? heightAfter = null;
            double? widthAfter = null;
            bool secondApply = true;
            string secondMessage = string.Empty;
            model.ShowViewManager = vm =>
            {
                ran = true;
                vm.Selected = vm.Nodes.Single(n => n.IsNamed && n.Name == "V1");
                vm.ViewName = "V2";
                vm.ViewHeight = "500";
                vm.ViewWidth = "800";
                firstApply = vm.Apply();

                CadViewRow updated = vm.Request.Views.FirstOrDefault(v => v.Name == "V2");
                heightAfter = updated?.Height;
                widthAfter = updated?.Width;

                vm.ViewName = "V3";
                vm.ViewHeight = "abc";
                secondApply = vm.Apply();
                secondMessage = vm.Message;
                vm.Cancel();
                return true;
            };

            model.Execute("VIEW");
            Assert.True(ran);
            Assert.True(firstApply);
            Assert.Equal(500.0, heightAfter ?? 0.0, 6);
            Assert.Equal(800.0, widthAfter ?? 0.0, 6);
            Assert.False(secondApply);
            Assert.NotEmpty(secondMessage);
        }

        // ---- #17: ViewportsViewModel invalid NewName and wildcard DeleteNamed

        [Fact]
        public void ViewportsViewModel_InvalidNewNameRefusesWithoutSplitting_AndDeleteNamedEscapesWildcards()
        {
            CadDocument document = Document();
            var vm = new ViewportsViewModel(document);
            vm.Configuration = "Two: Vertical";
            vm.NewName = "A*B";

            Assert.False(vm.Apply());
            Assert.NotEmpty(vm.Message);
            Assert.Single(document.TiledViewports.Tiles);

            document.TiledViewports.Save("Plan");
            document.TiledViewports.Save("~Plan");
            var vm2 = new ViewportsViewModel(document) { IsNamedTab = true };
            vm2.Named = "~Plan";
            vm2.DeleteNamed();

            Assert.Contains("Plan", document.TiledViewports.Names);
            Assert.DoesNotContain("~Plan", document.TiledViewports.Names);
        }

        // ---- #18: LinetypeViewModels loading built-in linetype when custom .lin file is missing

        [Fact]
        public void LinetypeViewModels_LoadingBuiltInLinetypeWhenFileIsMissing_SucceedsWithoutArgumentNull()
        {
            CadDocument document = Document();
            var manager = new LinetypeManagerViewModel(document);
            manager.PickLinetypes = dialog =>
            {
                dialog.File = "missing_nonexistent_linetype_file.lin";
                LoadLinetypeRowViewModel center = dialog.Rows.Single(r => r.Name == "CENTER");
                center.IsChosen = true;
                return true;
            };

            manager.Load();
            Assert.Contains(manager.Rows, r => r.Name == "CENTER");

            CadDocument document2 = Document();
            var selector = new SelectLinetypeViewModel(document2, "Continuous");
            selector.PickLinetypes = dialog =>
            {
                dialog.File = "missing_nonexistent_linetype_file.lin";
                LoadLinetypeRowViewModel center = dialog.Rows.Single(r => r.Name == "CENTER");
                center.IsChosen = true;
                return true;
            };

            selector.Load();
            Assert.True(document2.Database.LinetypeTable.Has("CENTER"));
        }

        // ---- #19: ExcelDataLinkViewModel modifying a NamedRange link & invalid path chars

        private static string CreateWorkbookWithNamedRange(string folder)
        {
            string path = Path.Combine(folder, "named.xlsx");
            const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

            using (var file = new FileStream(path, FileMode.Create))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                void Put(string name, string xml)
                {
                    using (var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)))
                    {
                        writer.Write(xml);
                    }
                }

                Put(
                    "[Content_Types].xml",
                    "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>"
                );
                Put(
                    "xl/workbook.xml",
                    "<workbook xmlns=\""
                        + main
                        + "\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">"
                        + "<sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/><sheet name=\"Sheet2\" sheetId=\"2\" r:id=\"rId2\"/></sheets>"
                        + "<definedNames><definedName name=\"Totals\">Sheet2!$A$1:$B$2</definedName></definedNames></workbook>"
                );
                Put(
                    "xl/_rels/workbook.xml.rels",
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                        + "<Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\" Type=\"worksheet\"/>"
                        + "<Relationship Id=\"rId2\" Target=\"worksheets/sheet2.xml\" Type=\"worksheet\"/></Relationships>"
                );
                Put(
                    "xl/worksheets/sheet1.xml",
                    "<worksheet xmlns=\""
                        + main
                        + "\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>S1</t></is></c></row></sheetData></worksheet>"
                );
                Put(
                    "xl/worksheets/sheet2.xml",
                    "<worksheet xmlns=\""
                        + main
                        + "\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Sum</t></is></c><c r=\"B1\"><v>42</v></c></row>"
                        + "<row r=\"2\"><c r=\"A2\" t=\"inlineStr\"><is><t>Tax</t></is></c><c r=\"B2\"><v>8</v></c></row></sheetData></worksheet>"
                );
            }

            return path;
        }

        [Fact]
        public void ExcelDataLinkViewModel_ModifyNamedRangeLink_PreservesNamedRangeAndHandlesBadPathChars()
        {
            string xlsx = CreateWorkbookWithNamedRange(_folder.FullPath);
            CadDocument document = Document();

            var create = new ExcelDataLinkViewModel(document, null);
            create.Name = "TotalsLink";
            create.File = xlsx;
            create.IsNamedRange = true;
            create.NamedRange = "Totals";
            Assert.True(create.TryAccept());

            var edit = new ExcelDataLinkViewModel(document, "TotalsLink");
            Assert.True(edit.IsNamedRange);
            Assert.False(edit.IsEntireSheet);
            Assert.Equal("Totals", edit.NamedRange);
            Assert.True(edit.TryAccept());

            DxfDataLink saved = CadDataLinks.Find(document, "TotalsLink");
            Assert.NotNull(saved);
            Assert.Contains("!Totals", saved.ConnectionString);

            // Corrupt connection string with invalid path character must not throw ArgumentException on net48.
            CadDataLinks.Make(
                document.Database,
                "BadPathLink",
                new CadDataLinks.LinkValues
                {
                    Adapter = CadDataSource.ExcelAdapter,
                    Connection = "C:\\bad|path.xlsx!Sheet1",
                    ToolTip = string.Empty,
                }
            );
            var corrupt = new ExcelDataLinkViewModel(document, "BadPathLink");
            Assert.NotNull(corrupt);
        }

        // ---- #20: LeaderSettingsViewModel ArrowChoices notifies when User Arrow is added

        [Fact]
        public void LeaderSettingsViewModel_ChoosingUserArrow_NotifiesArrowChoicesBinding()
        {
            CadDocument document = Document();
            var block = new DxfBlockTableRecord { Name = "MyArrow" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(GeoPoint3.Origin, new GeoVector3(0, 0, 1), 1.0));

            var request = new CadQLeaderRequest(document, new CadQLeaderSettings(), string.Empty);
            var vm = new LeaderSettingsViewModel(request);

            bool collectionChanged = false;
            bool propertyChanged = false;
            if (vm.ArrowChoices is INotifyCollectionChanged ncc)
            {
                ncc.CollectionChanged += (s, e) => collectionChanged = true;
            }

            vm.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(LeaderSettingsViewModel.ArrowChoices))
                {
                    propertyChanged = true;
                }
            };

            vm.Arrow = LeaderSettingsViewModel.UserArrowEntry;
            Assert.True(vm.IsChoosingUserArrow);
            vm.ArrowChooser.UserArrowBlock = "MyArrow";
            Assert.True(vm.ArrowChooser.KeepUserArrow());

            Assert.True(collectionChanged || propertyChanged);
            Assert.Contains(vm.ArrowChoices, c => c.Name == "MyArrow");
            Assert.Equal("MyArrow", vm.SelectedArrowChoice?.Name);
        }

        // ---- #21: SheetSetManagerViewModel when cached sheet DWG is deleted on disk

        [Fact]
        public void SheetSetManagerViewModel_DeletedSheetDrawing_DoesNotThrowInDetailsOrPreview()
        {
            using (var kit = new SheetSetDialogKit())
            {
                CadSheetSetFile file = kit.Make();
                var main = new MainViewModel();
                var manager = new SheetSetManagerViewModel(main);
                Assert.True(manager.OpenSet(file.Path));

                SheetSetNodeViewModel sheet = manager.Rows.First(n => n.IsSheet && !n.IsMissing);
                string drawingPath = sheet.Found.DrawingFile;
                Assert.True(File.Exists(drawingPath));

                // Delete the drawing on disk without refreshing the tree.
                File.Delete(drawingPath);

                sheet.IsSelected = true;
                Assert.NotEmpty(manager.Details);

                manager.ShowPreview = true;
                Assert.Null(manager.Preview);
            }
        }

        // ---- #22: Safe Path.* calls on net48 in 4 ViewModels

        [Fact]
        public void ViewModels_InvalidPathCharacters_DoNotThrowArgumentException()
        {
            using (var kit = new SheetSetDialogKit())
            {
                CadSheetSetFile file = kit.Make();

                // (1) NewSheetSetViewModel.Pages
                var wizard = new NewSheetSetViewModel(new MainViewModel());
                wizard.NextCommand.Execute(null);
                wizard.NextCommand.Execute(null);
                wizard.Folder = "\"D:\\Projects\"";
                Assert.Null(wizard.DstPath);
                Assert.False(wizard.CanNext);
                wizard.Folder = "D:\\bad|dir";
                Assert.Null(wizard.DstPath);
                Assert.False(wizard.CanNext);

                // (2) SheetSetSubsetPropertiesViewModel
                var subsetVm = SheetSetSubsetPropertiesViewModel.New(file, file.SheetSet);
                subsetVm.Row("Create Folder Hierarchy").Text = "Yes";
                subsetVm.Row("Subset name").Text = "Floor|1";
                Assert.False(subsetVm.CanApply);

                // (3) SheetSetImportLayoutsViewModel
                var importVm = new SheetSetImportLayoutsViewModel(file, file.SheetSet);
                importVm.Load("C:\\bad|file.dwg");
                Assert.False(importVm.HasLayouts);
                Assert.NotEmpty(importVm.ListCaption);
            }

            // (4) TextStyleViewModel
            CadDocument document = Document();
            var badStyle = new DxfTextStyleTableRecord { Name = "BadFont", FileName = "bad|font.shx" };
            document.Database.TextStyleTable.Add(badStyle);
            var textStyleVm = new TextStyleViewModel(document);
            textStyleVm.SelectedStyle = textStyleVm.Styles.Single(s => s.Name == "BadFont");
            Assert.Equal("BadFont", textStyleVm.SelectedStyle.Name);
        }
    }
}
