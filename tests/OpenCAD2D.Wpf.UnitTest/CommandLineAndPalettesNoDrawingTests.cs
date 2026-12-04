using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Package u78b: command line menu transparent Delay Time and Input Search Options (U78-03), Model status bar scale
    /// Custom... (U78-02), Sheet Set Manager Manage Page Setups and Plot Stamp Settings disabled without a drawing (U78-20),
    /// Model Views eTransmit starting Create Transmittal without NotBuilt text (U78-21), and Tool Palettes Run with no drawing
    /// open saying "Open a drawing first." (U78-22).
    /// </summary>
    public sealed class CommandLineAndPalettesNoDrawingTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Opened(string fileName = "plan.dxf")
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(_folder.Write(fileName, CadTemplate.CreateMetric())));
            return model;
        }

        private SheetSetManagerViewModel OpenedSheetSet(out MainViewModel model)
        {
            string setFolder = Path.Combine(_folder.FullPath, "tower");
            string modelFolder = Path.Combine(_folder.FullPath, "model");
            Directory.CreateDirectory(setFolder);
            Directory.CreateDirectory(modelFolder);

            var templateDb = new DxfDatabase("AC1032");
            templateDb.Layouts.Single(l => l.LayoutName == "Layout1").LayoutName = "A1 sheet";
            string dwt = Path.Combine(_folder.FullPath, "sheets.dwt");
            CadDocument.From(templateDb, "sheets.dwt").SaveAs(dwt);

            var modelDb = new DxfDatabase("AC1032");
            modelDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            modelDb.ViewTable.Add(
                new DxfViewTableRecord
                {
                    Name = "Roof",
                    CenterPoint = new GeoPoint2(50, 0),
                    Width = 100,
                    Height = 50,
                }
            );
            CadDocument.From(modelDb, "Tower model.dwg").SaveAs(Path.Combine(modelFolder, "Tower model.dwg"));

            string dst = Path.Combine(setFolder, "Example Tower.dst");
            CadSheetSetFile
                .Create(dst, "Example Tower", null)
                .Change(set =>
                {
                    set.Template = new CadDrawingReference(
                        CadFileReference.FromPath(dwt, setFolder),
                        "A1 sheet",
                        null,
                        null
                    );
                    set.NewSheet("A-101", "Ground Floor Plan");
                    set.AddResourceLocation(CadFileReference.FromPath(modelFolder, setFolder));
                });

            model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            SheetSetManagerViewModel palette = model.SheetSetManager;
            Assert.True(palette.OpenSet(dst));
            return palette;
        }

        // ---- U78-03

        [Fact]
        public void CommandLineMenu_DelayTime_PressedDuringLine_RunsTransparentlyAndResumesLine()
        {
            MainViewModel model = Opened();
            model.Execute("LINE");
            model.Execute("0,0");
            string linePrompt = model.Prompt;
            Assert.StartsWith("Specify next point", linePrompt, StringComparison.Ordinal);
            int before = model.History.Count;

            CadMenuItemViewModel delay = model
                .CommandLineMenu()
                .Single(i => i.Header == "Input Settings")
                .Items.Single(i => i.Header == "Delay Time…");
            delay.Command.Execute(null);

            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Equal(">>Enter new value for INPUTSEARCHDELAY <300>:", model.Prompt);
            Assert.True(model.Session.IsTransparent);

            model.Execute(string.Empty);

            Assert.Contains("Resuming LINE command.", model.History.Skip(before));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(linePrompt, model.Prompt);

            model.Execute("100,0");
            model.Execute(string.Empty);
            DxfLine line = Assert.Single(model.Document.ModelSpace.Block.OfType<DxfLine>());
            Assert.Equal(100.0, line.EndPoint.X, 6);
        }

        [Fact]
        public void CommandLineMenu_InputSearchOptions_AndTypedApostrophe_DuringLine_RunTransparentlyAndResumeLine()
        {
            MainViewModel model = Opened();
            int shown = 0;
            model.ShowInputSearchOptions = dialog =>
            {
                shown++;
                dialog.Delay = "450";
                return true;
            };

            model.Execute("LINE");
            model.Execute("0,0");
            string linePrompt = model.Prompt;
            int before = model.History.Count;

            CadMenuItemViewModel options = model
                .CommandLineMenu()
                .Single(i => i.Header == "Input Settings")
                .Items.Single(i => i.Header == "Input Search Options…");
            options.Command.Execute(null);

            Assert.Equal(1, shown);
            Assert.Equal(450, model.Settings.AutoCompleteDelay);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains("Resuming LINE command.", model.History.Skip(before));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(linePrompt, model.Prompt);

            // Typed 'INPUTSEARCHOPTIONS during LINE is also taken transparently (dialog path and typed fallback).
            int beforeTyped = model.History.Count;
            model.Execute("'INPUTSEARCHOPTIONS");
            Assert.Equal(2, shown);
            Assert.DoesNotContain(model.History.Skip(beforeTyped), l => l.Contains("may not be invoked transparently"));
            Assert.Contains("Resuming LINE command.", model.History.Skip(beforeTyped));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(linePrompt, model.Prompt);

            model.ShowInputSearchOptions = null;
            model.Execute("'INPUTSEARCHOPTIONS");
            Assert.True(model.Session.IsTransparent);
            Assert.StartsWith(">>Enter an input search Option", model.Prompt, StringComparison.Ordinal);
            model.Execute(string.Empty);
            Assert.True(model.IsCommandRunning);
            Assert.Equal(linePrompt, model.Prompt);
        }

        // ---- U78-02 (Model half)

        [Fact]
        public void ModelScaleMenu_EndsWithSeparatorAndCustom_WhichRunsScaleListEdit()
        {
            MainViewModel model = Opened();
            Assert.True(model.IsModelSpace);

            IReadOnlyList<CadMenuItemViewModel> items = model.ScaleMenu();

            Assert.True(items.Count >= 3);
            Assert.True(items[items.Count - 2].IsSeparator);
            CadMenuItemViewModel custom = items[items.Count - 1];
            Assert.Equal("Custom...", custom.Header);
            Assert.True(custom.IsEnabled);

            // With no dialog host, SCALELISTEDIT asks -SCALELISTEDIT's prompts; a scale added appears in Model ScaleMenu.
            custom.Command.Execute(null);
            Assert.Contains("Command: SCALELISTEDIT", model.History);
            Assert.StartsWith("Enter option [?/Add/Delete/Reset/Exit]", model.Prompt, StringComparison.Ordinal);
            model.Execute("A");
            model.Execute("Model 1:75");
            model.Execute("1:75");
            model.Execute("E");

            Assert.Contains(model.ScaleMenu(), i => i.Header == "Model 1:75");
        }

        // ---- U78-20

        [Fact]
        public void SheetSetMenu_ManagePageSetupsAndPlotStampSettings_AreDisabledWithNoDrawing_AndEnabledWithOne()
        {
            SheetSetManagerViewModel palette = OpenedSheetSet(out MainViewModel model);
            Assert.False(model.HasDocument);

            IReadOnlyList<CadMenuItemViewModel> noDocMenu = palette.MenuFor(palette.Root);
            Assert.False(noDocMenu.Single(i => i.Header == "Manage Page Setups…").IsEnabled);
            Assert.False(noDocMenu.Single(i => i.Header == "Plot Stamp Settings…").IsEnabled);

            Assert.True(model.Open(_folder.Write("open.dxf", CadTemplate.CreateMetric())));
            Assert.True(model.HasDocument);

            IReadOnlyList<CadMenuItemViewModel> withDocMenu = palette.MenuFor(palette.Root);
            Assert.True(withDocMenu.Single(i => i.Header == "Manage Page Setups…").IsEnabled);
            Assert.True(withDocMenu.Single(i => i.Header == "Plot Stamp Settings…").IsEnabled);
        }

        // ---- U78-21

        [Fact]
        public void ModelViewsMenu_ETransmit_StartsCreateTransmittal_WithoutNotBuiltOrPackageText()
        {
            SheetSetManagerViewModel palette = OpenedSheetSet(out MainViewModel model);
            palette.Tab = "Model Views";
            SheetSetTabRow drawingRow = palette.ModelRows.Single(r => r.Text == "Tower model.dwg");
            drawingRow.IsExpanded = true;
            SheetSetTabRow viewRow = palette.ModelRows.Single(r => r.Text == "Roof");

            TransmittalViewModel shown = null;
            model.ShowTransmittal = dialog =>
            {
                shown = dialog;
                return false;
            };

            palette.ModelViewsMenuFor(drawingRow).Single(i => i.Header == "eTransmit…").Command.Execute(null);

            Assert.NotNull(shown);
            Assert.Equal("Example Tower", shown.SetName);
            Assert.DoesNotContain(model.History, l => l.IndexOf("package", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.DoesNotContain(model.History, l => l.IndexOf("not built", StringComparison.OrdinalIgnoreCase) >= 0);

            shown = null;
            palette.ModelViewsMenuFor(viewRow).Single(i => i.Header == "eTransmit…").Command.Execute(null);
            Assert.NotNull(shown);
            Assert.DoesNotContain(model.History, l => l.IndexOf("package", StringComparison.OrdinalIgnoreCase) >= 0);

            // With no transmittal dialog host, still says no window — never "package" or "not built".
            model.ShowTransmittal = null;
            palette.ModelViewsMenuFor(drawingRow).Single(i => i.Header == "eTransmit…").Command.Execute(null);
            Assert.Contains("Create Transmittal has no window to be shown in.", model.History);
            Assert.DoesNotContain(model.History, l => l.IndexOf("package", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // ---- U78-22

        [Fact]
        public void ToolPalettes_RunWithNoDrawing_SaysOpenADrawingFirst()
        {
            MainViewModel model = Opened();
            var palettes = new ToolPalettesViewModel(model);
            ToolItemViewModel line = palettes.Items.Single(i => i.Name == "Line");

            // Close the last drawing while the tool palettes stay open, as U78-22 describes.
            model.CloseDocument();
            Assert.False(model.HasDocument);
            int historyBefore = model.History.Count;

            Assert.False(palettes.Run(line));
            Assert.Equal("Open a drawing first.", palettes.Message);
            Assert.Equal(historyBefore, model.History.Count);

            // Also with no drawing ever opened: fresh model has empty history.
            var empty = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings-empty.json") };
            var emptyPalettes = new ToolPalettesViewModel(empty);
            Assert.False(emptyPalettes.Run(emptyPalettes.Items.Single(i => i.Name == "Line")));
            Assert.Equal("Open a drawing first.", emptyPalettes.Message);
            Assert.Empty(empty.History);
        }
    }
}
