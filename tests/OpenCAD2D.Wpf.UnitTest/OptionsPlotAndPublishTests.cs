using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Options as AutoCAD 2021's, package 2 of 4, the Plot and Publish tab and its Plot Style Table Settings dialog: every control of
    /// AutoCAD's drawn, the ones OpenCAD2D does wired to the setting or variable they stand for and acting where they say (the plotter a
    /// layout opens on, where a plot to a file starts, the printers listed, the paper a printer takes, how a new drawing plots), the ones
    /// it does not do drawn grey, and Cancel of the dialog giving back what it changed.
    /// </summary>
    public sealed class OptionsPlotAndPublishTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Model(GlobalSettings settings = null)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(settings ?? new GlobalSettings());
            return model;
        }

        private MainViewModel ModelWithPlan(GlobalSettings settings = null)
        {
            MainViewModel model = Model(settings);
            Assert.True(model.Open(_folder.Write("plan.dxf", PlotPdfTests.Plan().Database)));
            return model;
        }

        private static GlobalSettingRow Row(GlobalSettingsViewModel dialog, string label) =>
            dialog.Tabs.Single(t => t.Name == "Plot and Publish").Rows.Single(r => r.Label == label);

        private static GlobalSettingCheck Radio(GlobalSettingRow row, string name) =>
            row.Checks.Single(c => c.Name == name);

        private static string Variable(MainViewModel model, string name) =>
            model.Session.Registry.FindVariable(name).GetValue(model.Session);

        private static PlotDialogViewModel ShowPlot(MainViewModel model, Func<PlotDialogViewModel, bool> answer = null)
        {
            PlotDialogViewModel shown = null;
            model.ShowPlot = dialog =>
            {
                shown = dialog;
                return answer?.Invoke(dialog) ?? false;
            };
            model.Execute("PLOT");
            return shown;
        }

        [Fact]
        public void ThePlotAndPublishTab_HasAutoCADsGroups_InItsTwoColumns()
        {
            OptionsTab tab = Model().CreateGlobalSettings("Plot and Publish").SelectedTab;

            Assert.Equal(
                new[]
                {
                    "Default plot settings for new drawings",
                    "Plot to file",
                    "Background processing options",
                    "Plot and publish log file",
                    "Auto publish",
                },
                tab.Left.Select(g => g.Title).ToArray()
            );
            Assert.Equal(
                new[] { "General plot options", "Specify plot offset relative to", "Plot settings" },
                tab.Right.Select(g => g.Title).ToArray()
            );
            Assert.False(tab.HasNoGroups);
        }

        [Fact]
        public void TheControlsOpenCAD2DDoesNotDo_AreGrey()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Plot and Publish");
            OptionsTab tab = dialog.SelectedTab;

            foreach (
                string label in new[]
                {
                    "Automatically save plot and publish log",
                    "Log file",
                    "Automatic Publish",
                    "System printer spool alert",
                    "Use OLE application when plotting OLE objects",
                }
            )
            {
                Assert.False(Row(dialog, label).IsEnabled, label);
            }

            string[] greyButtons = { "Add or Configure Plotters...", "Automatic Publish Settings..." };
            Assert.All(tab.Rows.SelectMany(r => r.Buttons).Where(b => greyButtons.Contains(b.Caption)), b =>
                Assert.False(b.IsEnabled)
            );
            Assert.Equal(2, tab.Rows.SelectMany(r => r.Buttons).Count(b => greyButtons.Contains(b.Caption)));
            Assert.True(
                tab.Rows.SelectMany(r => r.Buttons).Single(b => b.Caption == "Plot Stamp Settings...").IsEnabled
            );
            Assert.True(
                tab.Rows.SelectMany(r => r.Buttons).Single(b => b.Caption == "Plot Style Table Settings...").IsEnabled
            );
        }

        [Fact]
        public void TheDefaultOutputDevice_IsChosenByItsRadio_AndListsTheWritersAndThePrinters()
        {
            MainViewModel model = Model();
            model.WindowsPrinters = () => new IPlotPrinter[] { new FakePlotPrinter("Office printer") };
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            GlobalSettingRow radios = Row(dialog, "Default plot settings");
            GlobalSettingRow device = Row(dialog, "Default output device");

            Assert.True(radios.IsRadios);
            Assert.True(Radio(radios, "Use as default output device").IsOn);
            Assert.False(Radio(radios, "Use last successful plot settings").IsOn);
            Assert.Equal(
                new[] { "OpenCAD2D PDF", "OpenCAD2D PNG", "OpenCAD2D JPG", "Office printer" },
                device.Options.ToArray()
            );
            Assert.True(device.IsEnabled);
            Assert.Equal(20, device.Indent);

            Radio(radios, "Use last successful plot settings").IsOn = true;
            Assert.False(dialog.Working.UseDefaultPlotDevice);
            Assert.False(device.IsEnabled);
            Assert.False(Radio(radios, "Use as default output device").IsOn);

            Radio(radios, "Use as default output device").IsOn = true;
            device.Value = "Office printer";
            Assert.Equal("Office printer", dialog.Working.DefaultPlotDevice);
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("Office printer", model.Settings.DefaultPlotDevice);
        }

        [Fact]
        public void ALayoutNeverGivenAPlotter_OpensThePlotDialogOnTheDefaultOutputDevice()
        {
            MainViewModel model = ModelWithPlan(new GlobalSettings { DefaultPlotDevice = CadPlotSettings.PngDevice });

            PlotDialogViewModel dialog = ShowPlot(model);

            Assert.Equal(CadPlotSettings.PngDevice, dialog.Device.Name);
            Assert.True(dialog.IsRaster);
        }

        [Fact]
        public void TheDefaultOutputDevice_IsLeftAloneWhereUseLastSuccessfulPlotSettingsIsChosen()
        {
            MainViewModel model = ModelWithPlan(
                new GlobalSettings { DefaultPlotDevice = CadPlotSettings.PngDevice, UseDefaultPlotDevice = false }
            );

            PlotDialogViewModel dialog = ShowPlot(model);

            Assert.Equal(CadPlotSettings.PdfDevice, dialog.Device.Name);
        }

        [Fact]
        public void ThePlotDialogStartsOnThePDFWriter_AsItAlwaysDid_WithTheSettingsAtTheirDefaults()
        {
            MainViewModel model = ModelWithPlan();

            Assert.Equal(CadPlotSettings.PdfDevice, ShowPlot(model).Device.Name);
        }

        [Fact]
        public void ADefaultPrinterThisComputerDoesNotHave_IsLeftForThePDFWriter()
        {
            MainViewModel model = ModelWithPlan(new GlobalSettings { DefaultPlotDevice = "Gone printer" });

            Assert.Equal(CadPlotSettings.PdfDevice, ShowPlot(model).Device.Name);
        }

        [Fact]
        public void AFileIsPlottedToTheDefaultLocation_WhereItIsAFolderThatExists()
        {
            string plots = Directory.CreateDirectory(Path.Combine(_folder.FullPath, "Plots")).FullName;
            MainViewModel model = ModelWithPlan(new GlobalSettings { PlotToFileFolder = plots });
            string offered = null;
            model.AskPlotFile = (folder, name) =>
            {
                offered = folder;
                return null;
            };

            ShowPlot(model, dialog => true);

            Assert.Equal(plots, offered);
        }

        [Fact]
        public void AFileIsPlottedToTheDrawingsFolder_WhereTheDefaultLocationIsNoneOrIsMissing()
        {
            MainViewModel model = ModelWithPlan(
                new GlobalSettings { PlotToFileFolder = Path.Combine(_folder.FullPath, "Gone") }
            );
            var offered = new List<string>();
            model.AskPlotFile = (folder, name) =>
            {
                offered.Add(folder);
                return null;
            };

            ShowPlot(model, dialog => true);
            GlobalSettings settings = model.Settings.Clone();
            settings.PlotToFileFolder = string.Empty;
            model.ApplySettings(settings);
            ShowPlot(model, dialog => true);

            Assert.Equal(new[] { _folder.FullPath, _folder.FullPath }, offered.ToArray());
        }

        [Fact]
        public void ThePlotToFileFolder_IsATextRow_WithADotsButtonThatAsksForAFolder()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Plot and Publish");
            GlobalSettingRow folder = Row(dialog, "Default location for plot to file");
            string asked = Directory.CreateDirectory(Path.Combine(_folder.FullPath, "Plots")).FullName;
            dialog.BrowseFolder = () => asked;

            Assert.Equal(string.Empty, folder.Value);
            Assert.Equal("...", folder.InlineButton.Caption);

            folder.InlineButton.Command.Execute(null);

            Assert.Equal(asked, dialog.Working.PlotToFileFolder);
            Assert.Equal(asked, folder.Value);
        }

        [Fact]
        public void HideSystemPrinters_LeavesThePlotDialogAndTheDeviceListWithTheWritersAlone()
        {
            MainViewModel model = ModelWithPlan();
            model.WindowsPrinters = () => new IPlotPrinter[] { new FakePlotPrinter("Office printer") };

            Assert.Contains("Office printer", ShowPlot(model).Devices.Select(d => d.Name));

            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            Row(dialog, "Hide system printers").IsOn = true;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.DoesNotContain("Office printer", ShowPlot(model).Devices.Select(d => d.Name));
            Assert.Equal(
                new[] { "OpenCAD2D PDF", "OpenCAD2D PNG", "OpenCAD2D JPG" },
                model
                    .CreateGlobalSettings("Plot and Publish")
                    .Tabs.Single(t => t.Name == "Plot and Publish")
                    .Rows.Single(r => r.Label == "Default output device")
                    .Options.ToArray()
            );
        }

        [Fact]
        public void TheBackgroundPlottingChecks_AreTheBitsOfBACKGROUNDPLOT()
        {
            MainViewModel model = ModelWithPlan();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            GlobalSettingRow plotting = Row(dialog, "Plotting");
            GlobalSettingRow publishing = Row(dialog, "Publishing");

            Assert.False(plotting.IsOn);
            Assert.True(publishing.IsOn);

            plotting.IsOn = true;
            publishing.IsOn = false;
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("1", Variable(model, "BACKGROUNDPLOT"));

            publishing.IsOn = true;
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("3", Variable(model, "BACKGROUNDPLOT"));
        }

        [Fact]
        public void WhenChangingThePlotDevice_IsPAPERUPDATE_AndAPrinterTakesItsOwnPaperWhereItIs1()
        {
            MainViewModel model = ModelWithPlan();
            model.WindowsPrinters = () => new IPlotPrinter[] { new FakePlotPrinter("Office printer") };
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            GlobalSettingRow update = Row(dialog, "When changing the plot device");

            Assert.True(Radio(update, "Keep the layout paper size if possible").IsOn);
            PlotDeviceRow printer = ShowPlot(model).Devices.Single(d => d.Name == "Office printer");
            PlotDialogViewModel keeping = ShowPlot(model);
            keeping.Device = keeping.Devices.Single(d => d.Name == "Office printer");
            Assert.Equal("A3", keeping.Paper.Name.Replace("ISO ", string.Empty).Split(' ')[0]);

            Radio(update, "Use the plot device paper size").IsOn = true;
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("1", Variable(model, "PAPERUPDATE"));

            PlotDialogViewModel taking = ShowPlot(model);
            taking.Device = taking.Devices.Single(d => d.Name == printer.Name);
            Assert.Equal("A4", taking.Paper.Name);
        }

        [Fact]
        public void TheOLEQualityPlotOffsetAndTransparency_AreTheVariablesAndSettingTheyStandFor()
        {
            MainViewModel model = ModelWithPlan();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            GlobalSettingRow ole = Row(dialog, "OLE plot quality");
            GlobalSettingRow offset = Row(dialog, "Plot offset");
            GlobalSettingRow transparency = Row(dialog, "Plot transparency override");

            Assert.Equal("Automatically select", ole.Value);
            Assert.Equal(
                new[] { "Monochrome", "Low quality", "High quality", "Automatically select" },
                ole.Options.ToArray()
            );
            Assert.True(Radio(offset, "Printable area").IsOn);
            Assert.Equal("Use the plot setting", transparency.Value);
            Assert.True(transparency.IsOwn);

            ole.Value = "Monochrome";
            Radio(offset, "Edge of paper").IsOn = true;
            transparency.Value = "Always plot transparency";
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("0", Variable(model, "OLEQUALITY"));
            Assert.Equal("1", Variable(model, "PLOTOFFSET"));
            Assert.Equal(2, model.Settings.PlotTransparencyOverride);
            Assert.Equal("2", Variable(model, "PLOTTRANSPARENCYOVERRIDE"));
        }

        [Fact]
        public void PlotStampSettings_OpensThePlotStampDialogOverTheSessionsStamp_AndOKKeepsWhatItSet()
        {
            MainViewModel model = ModelWithPlan();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            PlotStampViewModel shown = null;
            dialog.ShowPlotStamp = stamp =>
            {
                shown = stamp;
                stamp.LayoutName = true;
                return true;
            };
            Assert.False(model.Session.PlotStamp.LayoutName);

            dialog.PlotStampSettingsCommand.Execute(null);

            Assert.NotNull(shown);
            Assert.True(model.Session.PlotStamp.LayoutName);
        }

        [Fact]
        public void ACancelledPlotStampDialog_LeavesTheSessionsStampAsItWas()
        {
            MainViewModel model = ModelWithPlan();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            dialog.ShowPlotStamp = stamp =>
            {
                stamp.LayoutName = true;
                return false;
            };

            dialog.PlotStampSettingsCommand.Execute(null);

            Assert.False(model.Session.PlotStamp.LayoutName);
        }

        [Fact]
        public void PlotStyleTableSettings_IsRequestedAsAnOptionsSubDialog()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Plot and Publish");
            var asked = new List<OptionsSubDialog>();
            dialog.SubDialogRequested += (s, d) => asked.Add(d);

            dialog.PlotStyleTableSettingsCommand.Execute(null);

            Assert.Equal(new[] { OptionsSubDialog.PlotStyleTableSettings }, asked);
        }

        [Fact]
        public void ThePlotStyleBehaviour_IsPSTYLEPOLICY_AndColourDependentToBeginWith()
        {
            MainViewModel model = ModelWithPlan();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            dialog.BeginSubDialog(OptionsSubDialog.PlotStyleTableSettings);

            Assert.True(dialog.UsesColorDependentStyles);
            Assert.False(dialog.UsesNamedStyles);
            Assert.Equal("None", dialog.DefaultStyleTable);
            Assert.Equal("Normal", dialog.DefaultLayerStyle);
            Assert.Equal("ByLayer", dialog.DefaultObjectStyle);

            dialog.UsesNamedStyles = true;
            dialog.EndSubDialog(true);
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("0", Variable(model, "PSTYLEPOLICY"));
        }

        [Fact]
        public void TheDefaultPlotStyleTables_AreNoneThenTheTablesOfTheFolderForTheBehaviourChosen()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            dialog.BeginSubDialog(OptionsSubDialog.PlotStyleTableSettings);

            Assert.Equal("None", dialog.DefaultStyleTables[0]);
            Assert.All(dialog.DefaultStyleTables.Skip(1), t => Assert.EndsWith(".ctb", t));
            Assert.Contains("monochrome.ctb", dialog.DefaultStyleTables);

            dialog.DefaultStyleTable = "monochrome.ctb";
            Assert.Equal("monochrome.ctb", dialog.Working.DefaultPlotStyleTable);

            dialog.UsesNamedStyles = true;
            Assert.All(dialog.DefaultStyleTables.Skip(1), t => Assert.EndsWith(".stb", t));
            Assert.Equal("None", dialog.DefaultStyleTable);
            Assert.Equal(string.Empty, dialog.Working.DefaultPlotStyleTable);
        }

        [Fact]
        public void CancelOfPlotStyleTableSettings_GivesBackThePolicyThePlotStyleTableAndTheDefaultStyles()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            dialog.BeginSubDialog(OptionsSubDialog.PlotStyleTableSettings);
            dialog.DefaultStyleTable = "monochrome.ctb";
            dialog.UsesNamedStyles = true;
            dialog.DefaultLayerStyle = "ByBlock";
            dialog.DefaultObjectStyle = "Normal";

            dialog.EndSubDialog(false);

            Assert.True(dialog.UsesColorDependentStyles);
            Assert.DoesNotContain("PSTYLEPOLICY", dialog.Working.SavedVariables.Keys);
            Assert.Equal(string.Empty, dialog.Working.DefaultPlotStyleTable);
            Assert.Equal("Normal", dialog.Working.DefaultLayerPlotStyle);
            Assert.Equal("ByLayer", dialog.Working.DefaultObjectPlotStyle);
        }

        [Fact]
        public void CancelOfPlotStyleTableSettings_PutsBackAPolicyThatWasKept_AsItWas()
        {
            GlobalSettings settings = new GlobalSettings();
            settings.SavedVariables["PSTYLEPOLICY"] = "0";
            GlobalSettingsViewModel dialog = Model(settings).CreateGlobalSettings("Plot and Publish");
            dialog.BeginSubDialog(OptionsSubDialog.PlotStyleTableSettings);
            dialog.UsesColorDependentStyles = true;

            dialog.EndSubDialog(false);

            Assert.Equal("0", dialog.Working.SavedVariables["PSTYLEPOLICY"]);
            Assert.True(dialog.UsesNamedStyles);
        }

        [Fact]
        public void TheDefaultPlotStylesOfLayerZeroAndObjects_AreDEFLPLSTYLEAndDEFPLSTYLE()
        {
            MainViewModel model = ModelWithPlan();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            dialog.BeginSubDialog(OptionsSubDialog.PlotStyleTableSettings);
            dialog.UsesNamedStyles = true;
            dialog.DefaultLayerStyle = "ByBlock";
            dialog.DefaultObjectStyle = "Normal";
            dialog.EndSubDialog(true);

            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("\"ByBlock\"", Variable(model, "DEFLPLSTYLE"));
            Assert.Equal("\"Normal\"", Variable(model, "DEFPLSTYLE"));
        }

        [Fact]
        public void AddOrEditPlotStyleTables_OpensThePlotStylesFolder_OfTheKindNewDrawingsPlotBy()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            var shown = new List<PlotStylesManagerViewModel>();
            dialog.ShowPlotStyles = manager =>
            {
                shown.Add(manager);
                return true;
            };
            dialog.BeginSubDialog(OptionsSubDialog.PlotStyleTableSettings);

            dialog.EditPlotStyleTablesCommand.Execute(null);
            dialog.UsesNamedStyles = true;
            dialog.EditPlotStyleTablesCommand.Execute(null);

            Assert.Equal(2, shown.Count);
            Assert.Equal(model.PlotStyleFolder, shown[0].Folder);
            Assert.False(shown[0].NewIsNamed);
            Assert.True(shown[1].NewIsNamed);
        }

        [Fact]
        public void ADrawingStartedWithNoTemplate_PlotsByColour_AsItAlwaysDid()
        {
            MainViewModel model = Model();

            CadDocument document = model.NewDrawingWithNoTemplate(true);

            Assert.True(document.Database.PlotStyleMode);
        }

        [Fact]
        public void ADrawingStartedWithNoTemplate_PlotsByNamedStyles_WherePSTYLEPOLICYIs0()
        {
            GlobalSettings settings = new GlobalSettings();
            settings.SavedVariables["PSTYLEPOLICY"] = "0";
            MainViewModel model = Model(settings);

            CadDocument document = model.NewDrawingWithNoTemplate(true);

            Assert.False(document.Database.PlotStyleMode);
            Assert.Equal("0", Variable(model, "PSTYLEMODE"));
        }

        [Fact]
        public void ANamedStylesDrawingStartedWithNoTemplate_IsComplete_ANormalPlaceholderAndLayerZeroOnIt_AndSavesAsDwgAndDxf()
        {
            GlobalSettings settings = new GlobalSettings();
            settings.SavedVariables["PSTYLEPOLICY"] = "0";
            MainViewModel model = Model(settings);
            DxfDatabase made = model.NewDrawingWithNoTemplate(true).Database;

            Assert.False(made.PlotStyleMode);
            Assert.NotNull(made.PlotStyleNameDictionary);
            Assert.Contains("Normal", made.PlotStyleNameDictionary.Select(e => e.Key));
            Assert.Equal("Normal", made.LayerTable["0"].PlotStyleName);

            // Saved and read again as AutoCAD would read it (AUDIT of the same files in AutoCAD 2021's console found 0 errors).
            foreach (string name in new[] { "named.dwg", "named.dxf" })
            {
                string path = Path.Combine(_folder.FullPath, name);
                CadDrawingFile.Save(made, path);
                DxfDatabase read = CadDrawingFile.Open(path);

                Assert.False(read.PlotStyleMode);
                Assert.Contains("Normal", read.PlotStyleNameDictionary.Select(e => e.Key));
                Assert.Equal("Normal", read.LayerTable["0"].PlotStyleName);
            }
        }

        [Fact]
        public void TheLayoutsOfADrawingStartedWithNoTemplate_TakeTheDefaultPlotStyleTable_WhereTheFolderHasIt()
        {
            MainViewModel model = Model(new GlobalSettings { DefaultPlotStyleTable = "monochrome.ctb" });

            CadDocument document = model.NewDrawingWithNoTemplate(true);

            Assert.Equal("monochrome.ctb", document.Database.StyleSheet);
            Assert.All(document.Database.Layouts, l => Assert.Equal("monochrome.ctb", l.CurrentStyleSheet));
        }

        [Fact]
        public void ADefaultPlotStyleTableTheFolderDoesNotHave_IsLeftOut()
        {
            MainViewModel model = Model(new GlobalSettings { DefaultPlotStyleTable = "gone.ctb" });

            CadDocument document = model.NewDrawingWithNoTemplate(true);

            Assert.NotEqual("gone.ctb", document.Database.StyleSheet);
        }

        [Fact]
        public void ADrawingStartedFromATemplate_KeepsTheTemplatesOwnPlotStyles()
        {
            GlobalSettings settings = new GlobalSettings { DefaultPlotStyleTable = "monochrome.ctb" };
            settings.SavedVariables["PSTYLEPOLICY"] = "0";
            MainViewModel model = Model(settings);
            string template = _folder.Write("own.dxf", PlotPdfTests.Plan().Database);

            CadDocument document = model.NewDrawingFrom(template);

            Assert.True(document.Database.PlotStyleMode);
            Assert.NotEqual("monochrome.ctb", document.Database.StyleSheet);
        }

        [Fact]
        public void TheVariablesOfTheTab_AreInTheListOfVariablesTheAppKeepsBetweenSessions()
        {
            MainViewModel model = ModelWithPlan();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Plot and Publish");
            Radio(Row(dialog, "When changing the plot device"), "Use the plot device paper size").IsOn = true;
            Assert.True(dialog.Apply(), dialog.Notice);
            model.Settings.SaveChanged(model.SettingsPath);

            GlobalSettings loaded = GlobalSettings.Load(model.SettingsPath);

            Assert.Equal("1", loaded.SavedVariables["PAPERUPDATE"]);
        }

        [Fact]
        public void HideSystemPrinters_KeepsThePrinterTheLayoutPlotsWithNow_InThePlotDialogsList()
        {
            MainViewModel model = ModelWithPlan(new GlobalSettings { HideSystemPrinters = true });
            model.WindowsPrinters = () =>
                new IPlotPrinter[] { new FakePlotPrinter("Office printer"), new FakePlotPrinter("Other printer") };
            model.Document.Database.Layouts.Single(l => l.ModelType).PlotConfigurationName = "Office printer";

            string[] names = ShowPlot(model).Devices.Select(d => d.Name).ToArray();

            Assert.Contains("Office printer", names);
            Assert.DoesNotContain("Other printer", names);
        }

        [Fact]
        public void HideSystemPrinters_DoesNotStopMinusPlotReachingAPrinterByName()
        {
            MainViewModel model = ModelWithPlan(new GlobalSettings { HideSystemPrinters = true });
            var printer = new FakePlotPrinter("Office printer");
            model.WindowsPrinters = () => new IPlotPrinter[] { printer };

            model.Execute("-PLOT");
            model.Execute("Y");
            model.Execute(string.Empty);
            model.Execute("Office printer");

            Assert.StartsWith("Enter paper size or [?] <", model.Session.PromptText);
            for (
                int i = 0;
                i < 40
                    && model.Session.IsRunning
                    && !model.Session.PromptText.StartsWith("Proceed with plot", StringComparison.Ordinal);
                i++
            )
            {
                model.Execute(string.Empty);
            }

            model.Execute(string.Empty);
            PlotPrintJob job = Assert.Single(printer.Jobs);
            Assert.Equal("Office printer", model.History.Last().Replace("Plot sent to ", string.Empty).TrimEnd('.'));
            Assert.Equal(1, job.Copies);
        }

        [Fact]
        public void HideSystemPrinters_DoesNotStopPublishPrintingOnThePrinterAPageSetupNames()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadDocument plan = PlotPdfTests.Plan();
                plan.Spaces.Single(s => s.Name == "Layout1").Layout.PlotConfigurationName = "Office printer";
                var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
                model.ApplySettings(new GlobalSettings { HideSystemPrinters = true });
                Assert.True(model.Open(_folder.Write("plan.dxf", plan.Database)));
                var printer = new FakePlotPrinter("Office printer");
                model.WindowsPrinters = () => new IPlotPrinter[] { printer };
                model.ShowPublish = dialog =>
                {
                    dialog.List.Options.IncludeModel = false;
                    dialog.List.Options.PublishTo = CadPublishTo.PlotterNamedInPageSetup;
                    dialog.List.Options.OutputFolder = Path.Combine(_folder.FullPath, "out");
                    return true;
                };

                model.Execute("PUBLISH");

                Assert.Single(printer.Jobs);
            });
        }
    }
}
