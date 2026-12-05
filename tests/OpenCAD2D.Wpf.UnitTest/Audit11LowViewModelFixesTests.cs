using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Regression tests for audit11 LOW (size S) findings in <c>src/OpenCAD2D.Wpf/ViewModels</c> (#61, #62, #63, #64).
    /// </summary>
    public sealed class Audit11LowViewModelFixesTests
    {
        // ---- #61: ActOnContent and programmatic command feeds check _current and IsOpening

        [Fact]
        public void MainViewModel_ActOnContent_WhenNoDocument_DoesNotThrow()
        {
            var main = new MainViewModel();
            Assert.Null(main.Document);

            MethodInfo actOnContent = typeof(MainViewModel).GetMethod(
                "ActOnContent",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            Assert.NotNull(actOnContent);

            actOnContent.Invoke(main, new object[] { "Dim Style", "Standard" });
            actOnContent.Invoke(main, new object[] { "Hatch", "ANSI31" });
        }

        [Fact]
        public void MainViewModel_ActOnContent_WhileOpening_DoesNotMutateHatchOrDimStyle()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            string beforePattern = main.Document.HatchSettings.PatternName;
            string otherPattern = string.Equals(beforePattern, "ANGLE", StringComparison.OrdinalIgnoreCase)
                ? "CROSS"
                : "ANGLE";
            var extraDim = new DxfDimStyleTableRecord { Name = "CustomDimStyle" };
            main.Document.Database.DimStyleTable.Add(extraDim);
            string beforeDimStyle = CadDimStyleEditor.Current(main.Document.Database);

            FieldInfo openingField = typeof(MainViewModel).GetField(
                "_opening",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            Assert.NotNull(openingField);
            object fakeOpening = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(
                openingField.FieldType
            );
            openingField.SetValue(main, fakeOpening);

            try
            {
                MethodInfo actOnContent = typeof(MainViewModel).GetMethod(
                    "ActOnContent",
                    BindingFlags.Instance | BindingFlags.NonPublic
                );
                actOnContent.Invoke(main, new object[] { "Hatch", otherPattern });
                actOnContent.Invoke(main, new object[] { "Dim Style", "CustomDimStyle" });
                Assert.Equal(beforePattern, main.Document.HatchSettings.PatternName);
                Assert.Equal(beforeDimStyle, CadDimStyleEditor.Current(main.Document.Database));
                Assert.Contains(main.History, line => line.IndexOf("HATCH", StringComparison.OrdinalIgnoreCase) >= 0);
                Assert.Contains(main.History, line =>
                    line.IndexOf("DIMSTYLE", StringComparison.OrdinalIgnoreCase) >= 0
                );
                Assert.DoesNotContain(main.History, line =>
                    line.IndexOf(otherPattern, StringComparison.OrdinalIgnoreCase) >= 0
                );
                Assert.DoesNotContain(main.History, line =>
                    line.IndexOf("CustomDimStyle", StringComparison.OrdinalIgnoreCase) >= 0
                );
            }
            finally
            {
                openingField.SetValue(main, null);
            }
        }

        [Fact]
        public void MainViewModel_SelectedLayerState_WhileOpening_DoesNotFeedIdleSession()
        {
            var main = new MainViewModel();
            main.NewDrawing();

            FieldInfo openingField = typeof(MainViewModel).GetField(
                "_opening",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            Assert.NotNull(openingField);
            object fakeOpening = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(
                openingField.FieldType
            );
            openingField.SetValue(main, fakeOpening);

            try
            {
                main.SelectedLayerState = "MySavedState";
                Assert.DoesNotContain(main.History, line =>
                    line.IndexOf("Unknown command", StringComparison.OrdinalIgnoreCase) >= 0
                );
            }
            finally
            {
                openingField.SetValue(main, null);
            }
        }

        [Fact]
        public void MainViewModel_EditTextAt_ToleranceWhileOpening_ReturnsFalse()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            var tol = new DxfTolerance { Location = GeoPoint3.Origin, Text = "{\\Fgdt;j}%%v0.1" };
            main.Document.ModelSpace.Block.AppendEntity(tol);

            FieldInfo openingField = typeof(MainViewModel).GetField(
                "_opening",
                BindingFlags.Instance | BindingFlags.NonPublic
            );
            Assert.NotNull(openingField);
            object fakeOpening = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(
                openingField.FieldType
            );
            openingField.SetValue(main, fakeOpening);

            try
            {
                Assert.False(main.EditTextAt(tol.Handle));
            }
            finally
            {
                openingField.SetValue(main, null);
            }
        }

        // ---- #62: InsertTableViewModel MaxTableCount and TableStyleModifyViewModel Alignment == 0

        [Fact]
        public void TableStyleViewModels_InsertTableMaxCountAndZeroAlignment_AreValidatedSafely()
        {
            var main = new MainViewModel();
            main.NewDrawing();
            CadDocument doc = main.Document;
            var request = new CadInsertTableRequest(doc);
            var insertVm = new InsertTableViewModel(request);

            insertVm.Columns = "50000";
            Assert.False(insertVm.IsValid);
            insertVm.Columns = "3";
            insertVm.DataRows = "50000";
            Assert.False(insertVm.IsValid);
            insertVm.DataRows = "3";
            insertVm.RowLines = "50000";
            Assert.False(insertVm.IsValid);

            var modifyVm = new TableStyleModifyViewModel(doc, "Custom", "Standard");
            modifyVm.Settings.Cell(DxfRowType.DataRow).Alignment = (DxfCellAlignment)0;
            Assert.False(string.IsNullOrEmpty(modifyVm.Alignment));
        }

        // ---- #63: HatchSettingsViewModel.More raises PropertyChanged on rejected TransparencyValue / GapTolerance

        [Fact]
        public void HatchSettings_RejectedTransparencyAndGapTolerance_RaisePropertyChangedToRevertText()
        {
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1032"), "Drawing1.dxf");
            var settings = new CadHatchSettings();
            var vm = new HatchSettingsViewModel(doc, settings, false);
            var raised = new List<string>();
            vm.PropertyChanged += (s, e) => raised.Add(e.PropertyName);

            vm.TransparencyValue = "999";
            Assert.Contains(nameof(HatchSettingsViewModel.TransparencyValue), raised);

            raised.Clear();
            vm.GapTolerance = "99999";
            Assert.Contains(nameof(HatchSettingsViewModel.GapTolerance), raised);
        }

        // ---- #64: LayerManagerViewModel sorts Transparency and Color numerically

        [Fact]
        public void LayerManager_SortByTransparencyAndColor_SortsNumerically()
        {
            CadDocument doc = CadDocument.From(new DxfDatabase("AC1032"), "Drawing1.dxf");
            foreach (int pct in new[] { 9, 10, 50 })
            {
                string name = "T" + pct;
                Assert.True(CadLayerEditor.Add(doc, name).Succeeded);
                Assert.True(CadLayerEditor.SetTransparency(doc, name, pct).Succeeded);
            }

            foreach (int aci in new[] { 9, 10, 2 })
            {
                string name = "C" + aci;
                Assert.True(CadLayerEditor.Add(doc, name).Succeeded);
                Assert.True(CadLayerEditor.SetColor(doc, name, aci).Succeeded);
            }

            var manager = new LayerManagerViewModel(doc);
            manager.SortBy("Transparency");
            string[] tNames = manager
                .Rows.Where(r => r.Name.StartsWith("T", StringComparison.Ordinal))
                .Select(r => r.Name)
                .ToArray();
            Assert.Equal(new[] { "T9", "T10", "T50" }, tNames);

            manager.SortBy("Color");
            string[] cNames = manager
                .Rows.Where(r => r.Name.StartsWith("C", StringComparison.Ordinal))
                .Select(r => r.Name)
                .ToArray();
            Assert.Equal(new[] { "C2", "C9", "C10" }, cNames);
        }
    }
}
