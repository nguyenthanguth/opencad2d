using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit11 HIGH findings in <c>src/OpenCAD2D.Wpf/ViewModels</c> (#3, #9, #10, #13, #15, #16).
    /// </summary>
    public sealed class Audit11HighViewModelFixesTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();
        private readonly List<string> _junctions = new List<string>();

        public void Dispose()
        {
            foreach (string dir in _junctions)
            {
                try
                {
                    if (Directory.Exists(dir))
                    {
                        Directory.Delete(dir, false);
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            _folder.Dispose();
        }

        // ---- #3: DimStyleManagerViewModel.CreateNew with <style overrides>

        [Fact]
        public void DimStyleManager_CreateNew_WithStyleOverridesSelected_StartsWithCurrentAndExcludesOverrides()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"), "Drawing1.dxf");
            document.Database.Dimtxt = 9.5;

            var manager = new DimStyleManagerViewModel(document);
            StyleRowViewModel overrides = manager.Styles.FirstOrDefault(s => s.IsOverrides);
            Assert.NotNull(overrides);
            manager.SelectedStyle = overrides;

            StyleNameViewModel asked = null;
            manager.AskName = vm =>
            {
                asked = vm;
                return "FromOverrides";
            };

            DimStyleEditViewModel editor = manager.CreateNew();

            Assert.NotNull(asked);
            Assert.DoesNotContain(asked.StartWithOptions, s => s == overrides.Name);
            Assert.NotEqual(overrides.Name, asked.StartWith);
            Assert.NotNull(editor);
            Assert.Equal("FromOverrides", editor.StyleName);
        }

        // ---- #9: LetGoOfDocument detaches FontMissing, ConstraintBars.Changed, TiledViewports.Changed & ReadView

        [Fact]
        public void MainViewModel_CloseDocument_DetachesFontMissingConstraintBarsAndTiledViewports()
        {
            var model = new MainViewModel();
            model.NewDrawing();
            CadDocument closed = model.Document;
            Assert.NotNull(closed);

            // Trigger AttachTiles by running a command on the open document.
            model.Execute("-VPORTS");
            model.Execute("2");
            model.Execute("V");
            Assert.NotNull(closed.TiledViewports.ReadView);

            model.AskSaveChanges = _ => CadSaveChoice.DontSave;
            Assert.True(model.CloseDocument(closed));

            int revisionAfterClose = model.Revision;
            Assert.Null(closed.TiledViewports.ReadView);

            // Firing events on the closed document must not throw NullReferenceException or mutate the view model.
            int secondId = closed.TiledViewports.Tiles[1].Id;
            closed.TiledViewports.MakeCurrent(secondId);
            closed.ConstraintBars.ShowBars(Array.Empty<string>());
            Assert.Equal(revisionAfterClose, model.Revision);

            // Verify FontMissing is detached on the closed document.
            var field = typeof(CadDocument).GetField(
                nameof(CadDocument.FontMissing),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
            );
            var handler = field?.GetValue(closed) as Delegate;
            Assert.Null(handler);
        }

        // ---- #10: SaveAs replacing an open KnownFile at target path runs full release

        [Fact]
        public void MainViewModel_SaveAsOverDocumentOpenedDuringSave_ReleasesReplacedDocument()
        {
            string target = _folder.Write("target.dxf", TestFiles.Room(out _, out _));

            var model = new MainViewModel();
            var closedDocuments = new List<CadDocument>();
            model.AddExtension(new RecordingExtension(closedDocuments));

            model.NewDrawing();
            CadDocument source = model.Document;
            CadDocument openedDuringSave = null;
            bool opened = false;

            model.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.IsSaving) && model.IsSaving && !opened)
                {
                    opened = true;
                    model.Open(target);
                    openedDuringSave = model.Document;
                }
            };

            Assert.True(model.SaveAs(target));
            Assert.NotNull(openedDuringSave);
            Assert.NotSame(source, openedDuringSave);
            Assert.Contains(openedDuringSave, closedDocuments);
            Assert.Same(source, model.Document);
        }

        // ---- #13: NewSheetSetViewModel.AddDrawingFolder drive root normalization & junction loop

        [Fact]
        public void NewSheetSet_AddDrawingFolder_DriveRootKeepsTrailingBackslash()
        {
            string unusedDrive = null;

            for (char c = 'Z'; c >= 'D'; c--)
            {
                string candidate = c + ":\\";

                if (!Directory.Exists(candidate))
                {
                    unusedDrive = candidate;
                    break;
                }
            }

            Assert.NotNull(unusedDrive);

            var main = new MainViewModel();
            using (var wizard = new NewSheetSetViewModel(main, _folder.FullPath))
            {
                Assert.False(wizard.AddDrawingFolder(unusedDrive));
                Assert.Contains(unusedDrive, wizard.Message, StringComparison.Ordinal);
            }
        }

        [Fact]
        public void NewSheetSet_AddDrawingFolder_ScansSiblingJunctionAndSkipsParentCycle()
        {
            string root = Path.Combine(_folder.FullPath, "junction-root");
            string sibling = Path.Combine(_folder.FullPath, "junction-sibling");
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(sibling);

            CadDocument drawing = CadDocument.From(new DxfDatabase("AC1032"), "plan.dwg");
            drawing.SaveAs(Path.Combine(root, "plan.dwg"));
            CadDocument siblingDrawing = CadDocument.From(new DxfDatabase("AC1032"), "sibling.dwg");
            siblingDrawing.SaveAs(Path.Combine(sibling, "sibling.dwg"));

            string loop = Path.Combine(root, "loop");
            string siblingLink = Path.Combine(root, "sibling-link");
            CreateJunction(loop, root);
            _junctions.Add(loop);
            CreateJunction(siblingLink, sibling);
            _junctions.Add(siblingLink);

            var main = new MainViewModel();
            using (var wizard = new NewSheetSetViewModel(main, _folder.FullPath))
            {
                Assert.True(wizard.AddDrawingFolder(root));
                Assert.DoesNotContain(wizard.LayoutRows, r => r.Text == "loop");
                Assert.Contains(wizard.LayoutRows, r => r.Text == "sibling-link");
                Assert.Contains(wizard.LayoutRows, r => r.Text == "sibling.dwg");
            }
        }

        // ---- #15: PlotStyleEditorViewModel.SaveAs updates folder and catches invalid path

        [Fact]
        public void PlotStyleEditor_SaveAsToAnotherFolder_UpdatesLocationAndSubsequentSaveWritesNewFolder()
        {
            string folderA = Path.Combine(_folder.FullPath, "stylesA");
            string folderB = Path.Combine(_folder.FullPath, "stylesB");
            Directory.CreateDirectory(folderA);
            Directory.CreateDirectory(folderB);

            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();
            string pathA = Path.Combine(folderA, "custom.ctb");
            sheet.Save(pathA);

            var editor = new PlotStyleEditorViewModel(sheet, folderA);
            string pathB = Path.Combine(folderB, "moved.ctb");

            Assert.True(editor.SaveAs(pathB));
            Assert.Equal(folderB, editor.Location);
            Assert.Equal("moved.ctb", editor.FileName);

            editor.Description = "Updated after SaveAs";
            Assert.True(editor.Save());

            CadPlotStyleSheet reloadedB = CadPlotStyleSheet.Load(pathB);
            Assert.Equal("Updated after SaveAs", reloadedB.Description);
            Assert.False(File.Exists(Path.Combine(folderA, "moved.ctb")));
        }

        [Fact]
        public void PlotStyleEditor_SaveAsInvalidPath_ReturnsFalseWithMessage()
        {
            CadPlotStyleSheet sheet = CadPlotStyleSheet.NewColorDependent();
            var editor = new PlotStyleEditorViewModel(sheet, _folder.FullPath);

            Assert.False(editor.SaveAs("C:\\bad|path\\name.ctb"));
            Assert.False(string.IsNullOrEmpty(editor.Message));
        }

        // ---- #16: Finite double validation across 6 ViewModels

        [Fact]
        public void MlineStyleEdit_Offset_RejectsNaNAndInfinity()
        {
            var mlineSettings = new DxfMlineStyleSettings();
            mlineSettings.Elements.Add(new DxfMlineStyleElement(0.5, DxfColor.ByLayer, "BYLAYER"));
            var mline = new MlineStyleEditViewModel("Modify", mlineSettings, false, new[] { "BYLAYER" });
            mline.Offset = "NaN";
            Assert.Equal(0.5, mline.Elements[0].Offset);
            mline.Offset = "Infinity";
            Assert.Equal(0.5, mline.Elements[0].Offset);
        }

        [Fact]
        public void FieldDialog_FactorText_RejectsNaNAndInfinity()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            var fieldVm = new FieldDialogViewModel(main.NewFieldRequest());
            double startFactor = fieldVm.Request.Factor;
            fieldVm.FactorText = "NaN";
            Assert.Equal(startFactor, fieldVm.Request.Factor);
            fieldVm.FactorText = "Infinity";
            Assert.Equal(startFactor, fieldVm.Request.Factor);
        }

        [Fact]
        public void ConstraintSettings_Tolerances_RejectNaNAndInfinity()
        {
            var constraintRequest = new CadConstraintSettingsRequest(new CadConstraintSettings(), 0);
            var constraintVm = new ConstraintSettingsViewModel(constraintRequest);
            constraintVm.DistanceText = "Infinity";
            Assert.False(constraintVm.IsValid);
            constraintVm.DistanceText = "1";
            constraintVm.AngleText = "NaN";
            Assert.False(constraintVm.IsValid);
        }

        [Fact]
        public void TableCellDialogs_BordersAndDataFormat_RejectNaNAndInfinity()
        {
            var borders = new CellBordersViewModel("A1", new[] { "Continuous" });
            borders.All = true;
            borders.DoubleLine = true;
            borders.Spacing = "Infinity";
            Assert.False(borders.IsValid);
            Assert.Equal(0.0, borders.SpacingValue);
            borders.Spacing = "NaN";
            Assert.False(borders.IsValid);
            Assert.Equal(0.0, borders.SpacingValue);

            var dataFormat = new DataFormatViewModel("A1", DxfDataType.Double, DxfUnitType.Unitless, string.Empty);
            dataFormat.Factor = "Infinity";
            Assert.False(dataFormat.IsValid);
            Assert.DoesNotContain("Infinity", dataFormat.Format, StringComparison.Ordinal);
            dataFormat.Factor = "NaN";
            Assert.False(dataFormat.IsValid);
            Assert.DoesNotContain("NaN", dataFormat.Format, StringComparison.Ordinal);
        }

        [Fact]
        public void DimStyleField_IsValid_RejectsNaNAndInfinity()
        {
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1032"), "Drawing1.dxf");
            var dimEdit = new DimStyleEditViewModel(doc, DimStyleEditMode.Modify, "Standard");
            DimFieldViewModel dimNum = dimEdit
                .Tabs.SelectMany(t => dimEdit.FieldsOf(t))
                .First(f => f.Kind == DimFieldKind.Number);
            dimNum.Text = "NaN";
            Assert.False(dimNum.IsValid);
            dimNum.Text = "Infinity";
            Assert.False(dimNum.IsValid);
        }

        [Fact]
        public void MLeaderField_IsValid_RejectsNaNAndInfinity()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            var manager = new MLeaderStyleManagerViewModel(main.Document);
            var mlEdit = manager.CreateModify();
            Assert.NotNull(mlEdit);
            MLeaderFieldViewModel mlNum = mlEdit
                .Tabs.SelectMany(t => mlEdit.FieldsOf(t))
                .First(f => f.Kind == MLeaderFieldKind.Number);
            mlNum.Text = "NaN";
            Assert.False(mlNum.IsValid);
            mlNum.Text = "Infinity";
            Assert.False(mlNum.IsValid);
        }

        private static void CreateJunction(string linkPath, string targetPath)
        {
            var start = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + linkPath + "\" \"" + targetPath + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using (Process process = Process.Start(start))
            {
                Assert.NotNull(process);
                Assert.True(process.WaitForExit(10000));
                Assert.Equal(0, process.ExitCode);
            }
        }

        private sealed class RecordingExtension : CadWorkspaceExtension
        {
            private readonly List<CadDocument> _closed;

            public RecordingExtension(List<CadDocument> closed) => _closed = closed;

            public override void DocumentClosed(CadDocument document) => _closed.Add(document);
        }
    }
}
