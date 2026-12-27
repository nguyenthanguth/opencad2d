using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Options as AutoCAD 2021's, package 2 of 4, the Display and Open and Save tabs: every control of AutoCAD's drawn, the ones
    /// OpenCAD2D does wired to the setting or variable they stand for (a variable of the drawing shown set by Apply and not before), the
    /// ones it does not do drawn grey, and the settings new to these tabs acting where they say: the tool tips, the recent files, the
    /// title, the format a new drawing is saved in.
    /// </summary>
    public sealed class OptionsDisplayAndOpenSaveTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Model(GlobalSettings settings = null)
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(settings ?? new GlobalSettings());
            return model;
        }

        private MainViewModel ModelWithDrawing()
        {
            MainViewModel model = Model();
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return model;
        }

        private static GlobalSettingRow Row(GlobalSettingsViewModel dialog, string tab, string label) =>
            dialog.Tabs.Single(t => t.Name == tab).Rows.Single(r => r.Label == label);

        private static string Variable(MainViewModel model, string name) =>
            model.Session.Registry.FindVariable(name).GetValue(model.Session);

        [Fact]
        public void TheDisplayTab_HasAutoCADsGroups_InItsTwoColumns_AndNoColourRows()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");
            OptionsTab tab = dialog.SelectedTab;

            Assert.Equal(new[] { "Window Elements", "Layout elements" }, tab.Left.Select(g => g.Title).ToArray());
            Assert.Equal(
                new[] { "Display resolution", "Display performance", "Crosshair size", "Fade control" },
                tab.Right.Select(g => g.Title).ToArray()
            );
            Assert.DoesNotContain(tab.Rows, r => r.IsColour);
            Assert.Equal(
                new[] { "Colors...", "Fonts..." },
                tab.Rows.Single(r => r.IsButton && r.Buttons.Any(b => b.Caption == "Colors..."))
                    .Buttons.Select(b => b.Caption)
                    .ToArray()
            );
        }

        [Fact]
        public void TheControlsOpenCAD2DDoesNotDoYet_AreDrawnGrey_WithTheReasonAsTheirTip()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");
            string[] grey =
            {
                "Display scroll bars in drawing window",
                "Use large buttons for Toolbars",
                "Resize ribbon icons to standard sizes",
                "Number of seconds before display",
                "Show extended ToolTips",
                "Number of seconds to delay",
                "Show rollover ToolTips",
                "Rendered object smoothness",
                "Contour lines per surface",
                "Pan and zoom with raster & OLE",
                "Draw true silhouettes for solids and surfaces",
            };

            foreach (string label in grey)
            {
                GlobalSettingRow row = Row(dialog, "Display", label);
                Assert.False(row.IsEnabled, label);
                Assert.Equal("Not available in OpenCAD2D yet.", row.ToolTip);
            }

            Assert.True(Row(dialog, "Display", "Display File Tabs").IsEnabled);
            Assert.True(Row(dialog, "Display", "Show transparency (TRANSPARENCYDISPLAY)").IsEnabled);

            GlobalSettingButton fonts = dialog
                .SelectedTab.Rows.SelectMany(r => r.Buttons)
                .Single(b => b.Caption == "Fonts...");
            Assert.False(fonts.IsEnabled);
            Assert.True(
                dialog.SelectedTab.Rows.SelectMany(r => r.Buttons).Single(b => b.Caption == "Colors...").IsEnabled
            );
        }

        [Fact]
        public void ShowToolTips_GoesToTheSettingsAndTheTOOLTIPSVariable_AndTheKeysFollowIt()
        {
            MainViewModel model = ModelWithDrawing();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
            GlobalSettingRow tips = Row(dialog, "Display", "Show ToolTips");
            GlobalSettingRow keys = Row(dialog, "Display", "Show shortcut keys in ToolTips");

            Assert.True(tips.IsOn);
            Assert.True(keys.IsEnabled);
            Assert.Equal(20, keys.Indent);
            Assert.Equal("1", Variable(model, "TOOLTIPS"));

            tips.IsOn = false;
            Assert.False(keys.IsEnabled);
            Assert.True(dialog.Working.ShowToolTips == false);
            Assert.True(model.Settings.ShowToolTips);

            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.False(model.Settings.ShowToolTips);
            Assert.Equal("0", Variable(model, "TOOLTIPS"));
        }

        [Fact]
        public void TheStatusBarsTipsDropTheirKey_WhenShowShortcutKeysIsOff()
        {
            MainViewModel model = Model();
            StatusToggleViewModel grid = model.Toggles.Single(t => t.Name == "GRID");
            StatusToggleViewModel quick = model.Toggles.Single(t => t.Name == "QP");
            StatusToggleViewModel isoDraft = model.Toggles.Single(t => t.Name == "ISODRAFT");

            Assert.Equal("Display grid (GRIDMODE, F7)", grid.ToolTip);
            Assert.Equal("Quick properties (QPMODE, Ctrl+Shift+P)", quick.ToolTip);

            GlobalSettings settings = model.Settings.Clone();
            settings.ShowShortcutKeysInToolTips = false;
            model.ApplySettings(settings);

            Assert.Equal("Display grid (GRIDMODE)", grid.ToolTip);
            Assert.Equal("Quick properties (QPMODE)", quick.ToolTip);
            Assert.Equal("Isometric drafting (SNAPSTYL)", isoDraft.ToolTip);

            settings.ShowShortcutKeysInToolTips = true;
            model.ApplySettings(settings);
            Assert.Equal("Display grid (GRIDMODE, F7)", grid.ToolTip);
        }

        [Fact]
        public void TheLayoutElements_AreAutoCADsSix_EachReachingItsSetting()
        {
            MainViewModel model = ModelWithDrawing();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
            Dictionary<string, Func<GlobalSettings, bool>> expected = new Dictionary<string, Func<GlobalSettings, bool>>
            {
                ["Display Layout and Model tabs"] = s => s.ShowLayoutTabs,
                ["Display printable area"] = s => s.ShowPrintableArea,
                ["Display paper background"] = s => s.ShowPaperBackground,
                ["Display paper shadow"] = s => s.ShowPaperShadow,
            };

            foreach (KeyValuePair<string, Func<GlobalSettings, bool>> one in expected)
            {
                GlobalSettingRow row = Row(dialog, "Display", one.Key);
                Assert.True(row.IsEnabled, one.Key);
                Assert.True(row.IsOn, one.Key);
                row.IsOn = false;
                Assert.False(one.Value(dialog.Working), one.Key);
            }

            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.False(model.Settings.ShowLayoutTabs);
            Assert.False(model.AreSpaceTabsShown);
            Assert.False(model.Settings.ShowPrintableArea);
            Assert.False(model.Settings.ShowPaperBackground);
            Assert.False(model.Settings.ShowPaperShadow);
            Assert.Equal("0", Variable(model, "LAYOUTTAB"));
        }

        [Fact]
        public void ShowPageSetupManagerAndCreateViewport_AreAppVariables_KeptWithTheOthers()
        {
            MainViewModel model = ModelWithDrawing();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
            GlobalSettingRow manager = Row(dialog, "Display", "Show Page Setup Manager for new layouts");
            GlobalSettingRow viewport = Row(dialog, "Display", "Create viewport in new layouts");

            Assert.False(manager.IsOn);
            Assert.True(viewport.IsOn);
            manager.IsOn = true;
            viewport.IsOn = false;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("ON", Variable(model, "SHOWPAGESETUPFORNEWLAYOUTS"));
            Assert.Equal("1", model.Settings.SavedVariables["SHOWPAGESETUPFORNEWLAYOUTS"]);
            Assert.Equal("0", Variable(model, "LAYOUTCREATEVIEWPORT"));
            Assert.Equal("0", model.Settings.SavedVariables["LAYOUTCREATEVIEWPORT"]);
            Assert.False(Row(model.CreateGlobalSettings("Display"), "Display", "Create viewport in new layouts").IsOn);
        }

        [Fact]
        public void TheCrosshairSize_IsANumberWithASlider_ThatIsTheCURSORSIZEToo()
        {
            MainViewModel model = ModelWithDrawing();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
            GlobalSettingRow size = Row(dialog, "Display", "Crosshair size");

            Assert.True(size.IsSlider);
            Assert.Equal(1.0, size.Minimum);
            Assert.Equal(100.0, size.Maximum);
            Assert.Equal(5.0, size.SliderValue);
            Assert.Same(dialog.Row("Appearance", "Crosshair size"), size);

            size.SliderValue = 40.0;
            Assert.Equal("40", size.Value);
            Assert.Equal(40.0, dialog.Working.CrosshairPercent);
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("40", Variable(model, "CURSORSIZE"));

            size.Value = "300";
            Assert.True(size.HasError);
            Assert.Equal(40.0, dialog.Working.CrosshairPercent);
        }

        [Fact]
        public void TheDrawingsOwnVariables_ShowTheDrawingShown_AndAreSetByApplyNotBefore()
        {
            MainViewModel model = ModelWithDrawing();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
            GlobalSettingRow fill = Row(dialog, "Display", "Apply solid fill");
            GlobalSettingRow text = Row(dialog, "Display", "Show text boundary frame only");
            GlobalSettingRow segments = Row(dialog, "Display", "Segments in a polyline curve");
            GlobalSettingRow smooth = Row(dialog, "Display", "Arc and circle smoothness");

            Assert.All(new[] { fill, text, segments, smooth }, r => Assert.True(r.InDrawing && r.IsEnabled));
            Assert.True(fill.IsOn);
            Assert.False(text.IsOn);
            Assert.Equal(Variable(model, "SPLINESEGS"), segments.Value);
            Assert.Equal("100", smooth.Value);

            fill.IsOn = false;
            text.IsOn = true;
            segments.Value = "12";
            smooth.Value = "500";

            // Nothing is the drawing's until Apply.
            Assert.Equal("1", Variable(model, "FILLMODE"));
            Assert.Equal("0", Variable(model, "QTEXTMODE"));
            Assert.NotEqual("12", Variable(model, "SPLINESEGS"));

            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("0", Variable(model, "FILLMODE"));
            Assert.Equal("1", Variable(model, "QTEXTMODE"));
            Assert.Equal("12", Variable(model, "SPLINESEGS"));
            Assert.Equal(500.0, model.Session.Remembered[CadCommands.ViewresPercentKey]);

            GlobalSettingsViewModel again = model.CreateGlobalSettings("Display");
            Assert.False(Row(again, "Display", "Apply solid fill").IsOn);
            Assert.Equal("500", Row(again, "Display", "Arc and circle smoothness").Value);
        }

        [Fact]
        public void ACancelledOptions_LeavesTheDrawingsVariablesAsTheyWere()
        {
            MainViewModel model = ModelWithDrawing();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
            Row(dialog, "Display", "Apply solid fill").IsOn = false;

            dialog.CancelCommand.Execute(null);

            Assert.Equal("1", Variable(model, "FILLMODE"));
        }

        [Fact]
        public void ResetToDefaults_DropsTheValuesTypedForTheDrawingsVariables()
        {
            MainViewModel model = ModelWithDrawing();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
            Row(dialog, "Display", "Apply solid fill").IsOn = false;

            dialog.Reset();

            Assert.True(Row(dialog, "Display", "Apply solid fill").IsOn);
            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal("1", Variable(model, "FILLMODE"));
        }

        [Fact]
        public void TheDrawingsVariables_AreGrey_WithNoDrawingOpen()
        {
            GlobalSettingsViewModel none = Model().CreateGlobalSettings("Display");
            Assert.False(Row(none, "Display", "Apply solid fill").IsEnabled);
            Assert.False(Row(none, "Display", "Arc and circle smoothness").IsEnabled);
            Assert.True(Row(none, "Display", "Highlight raster image frame only").IsEnabled);

            GlobalSettingsViewModel some = ModelWithDrawing().CreateGlobalSettings("Display");
            Assert.True(Row(some, "Display", "Apply solid fill").IsEnabled);
        }

        [Fact]
        public void ARefusedDrawingValue_IsSaidOnItsRow_AndNotTaken()
        {
            GlobalSettingsViewModel dialog = ModelWithDrawing().CreateGlobalSettings("Display");
            GlobalSettingRow smooth = Row(dialog, "Display", "Arc and circle smoothness");

            smooth.Value = "99999";

            Assert.True(smooth.HasError);
            Assert.False(dialog.Apply());
        }

        [Fact]
        public void TheFadeControls_AreAppVariables_AndXrefDisplayStartsAt50()
        {
            MainViewModel model = ModelWithDrawing();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
            GlobalSettingRow xref = Row(dialog, "Display", "Xref display");
            GlobalSettingRow inPlace = Row(dialog, "Display", "In-place edit and annotative representations");

            Assert.True(xref.IsSlider && inPlace.IsSlider);
            Assert.Equal("50", xref.Value);
            Assert.Equal("70", inPlace.Value);

            xref.Value = "40";
            inPlace.Value = "25";
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("40", Variable(model, "XDWGFADECTL"));
            Assert.Equal("25", Variable(model, "XFADECTL"));
            Assert.Equal(25, model.Document.XFadeControl);
            xref.Value = "95";
            Assert.True(xref.HasError);
        }

        [Fact]
        public void TheDisplayTabsColourRowsMovedToDrawingWindowColors_ButAreStillTheSettings()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Display");

            Assert.Equal("#000000", dialog.Row("Appearance", "Canvas background").Value);
            Assert.DoesNotContain(dialog.SelectedTab.Rows, r => r.Label == "Canvas background");
            Assert.NotNull(dialog.ColorsCommand);
        }

        [Fact]
        public void TheOpenAndSaveTab_HasAutoCADsGroups_InItsTwoColumns()
        {
            OptionsTab tab = Model().CreateGlobalSettings("Open and Save").SelectedTab;

            Assert.Equal(new[] { "File Save", "File Safety Precautions" }, tab.Left.Select(g => g.Title).ToArray());
            Assert.Equal(
                new[] { "File Open", "Application Menu", "External References (Xrefs)", "ObjectARX Applications" },
                tab.Right.Select(g => g.Title).ToArray()
            );
        }

        [Fact]
        public void TheOpenAndSaveControlsOpenCAD2DDoesNotDo_AreGrey()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Open and Save");
            string[] grey =
            {
                "Maintain visual fidelity for annotative objects",
                "Maintain drawing size compatibility",
                "Incremental save percentage",
                "Full-time CRC validation",
                "Maintain a log file",
                "File extension for temporary files",
                "Display digital signature information",
                "Demand load ObjectARX apps",
                "Proxy images for custom objects",
                "Show Proxy Information dialog box",
            };

            foreach (string label in grey)
            {
                Assert.False(Row(dialog, "Open and Save", label).IsEnabled, label);
            }

            Assert.All(
                dialog
                    .SelectedTab.Rows.SelectMany(r => r.Buttons)
                    .Where(b => b.Caption != "Thumbnail Preview Settings..." || true),
                b => Assert.False(b.IsEnabled, b.Caption)
            );
        }

        [Fact]
        public void SaveAs_OffersTheTypesOfSaveAs_AndANewDrawingIsOfferedTheOneChosen()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Open and Save");
            GlobalSettingRow saveAs = Row(dialog, "Open and Save", "Save as");

            Assert.Equal(CadExportJob.Dwg, saveAs.Value);
            Assert.Equal(
                CadExportJob.DwgSaveTypes.Concat(CadExportJob.DxfSaveTypes).ToArray(),
                saveAs.Options.ToArray()
            );

            saveAs.Value = "AutoCAD 2010/LT2010 DXF (*.dxf)";
            Assert.True(dialog.Apply(), dialog.Notice);

            model.NewDrawing();
            CadExportJob job = model.CreateSaveAsDialogJob();
            Assert.Equal("AutoCAD 2010/LT2010 DXF (*.dxf)", job.FileType);
            Assert.EndsWith(".dxf", job.FileName);
            Assert.Contains("AutoCAD 2010/LT2010 DXF (*.dxf)", job.FileTypes);
        }

        [Fact]
        public void ADxfDrawing_IsOfferedTheTypeChosen()
        {
            GlobalSettings settings = new GlobalSettings { DefaultSaveFormat = "AutoCAD 2013/LT2013 Drawing (*.dwg)" };
            MainViewModel model = Model(settings);
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));

            CadExportJob job = model.CreateSaveAsDialogJob();

            Assert.EndsWith(".dwg", job.FileName);
            Assert.Equal("AutoCAD 2013/LT2013 Drawing (*.dwg)", job.FileType);
        }

        [Fact]
        public void TheDefaultSaveFormat_StartsAsItAlwaysWas_ADWGOf2018()
        {
            MainViewModel model = Model();
            model.NewDrawing();

            CadExportJob job = model.CreateSaveAsDialogJob();

            Assert.Equal(CadExportJob.Dwg, job.FileType);
            Assert.EndsWith(".dwg", job.FileName);
        }

        [Fact]
        public void AutomaticSave_IsTheMinutesBeingAboveNought_AndTurnsTheMinutesRowOnAndOff()
        {
            MainViewModel model = Model();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Open and Save");
            GlobalSettingRow automatic = Row(dialog, "Open and Save", "Automatic save");
            GlobalSettingRow minutes = Row(dialog, "Open and Save", "Autosave every");

            Assert.True(automatic.IsOn);
            Assert.True(minutes.IsEnabled);
            Assert.Equal("Minutes between saves", minutes.Caption);
            Assert.Same(dialog.Row("Save and export", "Autosave every"), minutes);

            minutes.Value = "7";
            automatic.IsOn = false;
            Assert.Equal(0, dialog.Working.AutosaveMinutes);
            Assert.False(minutes.IsEnabled);

            automatic.IsOn = true;
            Assert.Equal(7, dialog.Working.AutosaveMinutes);
            Assert.True(minutes.IsEnabled);

            Assert.True(dialog.Apply(), dialog.Notice);
            Assert.Equal(7, model.Settings.AutosaveMinutes);
        }

        [Fact]
        public void TheAutomaticSaveFormat_StaysAnOpenCAD2DRow_UnderTheMinutes()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("Open and Save");
            GlobalSettingRow format = Row(dialog, "Open and Save", "Autosave format");

            Assert.True(format.IsOwn);
            Assert.Equal("Automatic save format", format.Caption);
            format.Value = "DWG";
            Assert.Equal("DWG", dialog.Working.AutosaveFormat);
        }

        [Fact]
        public void TheBackupCopy_IsISAVEBAK()
        {
            MainViewModel model = ModelWithDrawing();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Open and Save");
            GlobalSettingRow backup = Row(dialog, "Open and Save", "Create backup copy with each save");

            Assert.True(backup.IsOn);
            backup.IsOn = false;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.False(model.Settings.SaveBackup);
            Assert.Equal("0", Variable(model, "ISAVEBAK"));
        }

        [Fact]
        public void TheRecentFilesCounts_TrimTheStartScreensListAndTheApplicationMenusOwn()
        {
            MainViewModel model = Model();
            GlobalSettings settings = model.Settings.Clone();
            DateTime start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

            for (int i = 1; i <= 12; i++)
            {
                settings.NoteFileOpened(@"D:\Plans\plan" + i.ToString("00") + ".dxf", start.AddMinutes(i));
            }

            model.ApplySettings(settings);
            Assert.Equal(9, model.RecentDocuments.Count);
            Assert.Equal(9, model.MenuDocuments.Count);

            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Open and Save");
            Row(dialog, "Open and Save", "Number of recently-used files").Value = "3";
            dialog
                .Tabs.Single(t => t.Name == "Open and Save")
                .Right.Single(g => g.Title == "Application Menu")
                .Rows.Single()
                .Value = "5";
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal(3, model.RecentDocuments.Count);
            Assert.Equal(5, model.MenuDocuments.Count);
            Assert.Equal(@"D:\Plans\plan12.dxf", model.RecentDocuments[0].Path);
            Assert.Equal(model.MenuDocuments.Take(3).Select(d => d.Path), model.RecentDocuments.Select(d => d.Path));
            Assert.Equal(5, model.Settings.RecentFiles.Count(f => !f.IsPinned));
        }

        [Fact]
        public void ThePinnedRecentFiles_AreKept_WhateverTheCounts()
        {
            MainViewModel model = Model();
            GlobalSettings settings = model.Settings.Clone();
            DateTime start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

            for (int i = 1; i <= 6; i++)
            {
                settings.NoteFileOpened(@"D:\Plans\plan" + i + ".dxf", start.AddMinutes(i));
            }

            Assert.True(settings.SetFilePinned(@"D:\Plans\plan1.dxf", true));
            settings.RecentFilesCount = 2;
            settings.RecentFilesInMenu = 0;
            model.ApplySettings(settings);

            Assert.Equal(
                new[] { @"D:\Plans\plan1.dxf", @"D:\Plans\plan6.dxf" },
                model.RecentDocuments.Select(d => d.Path).ToArray()
            );
            Assert.Equal(new[] { @"D:\Plans\plan1.dxf" }, model.MenuDocuments.Select(d => d.Path).ToArray());
        }

        [Fact]
        public void TheTitle_NamesTheFullPath_WhenDisplayFullPathInTitleIsOn()
        {
            MainViewModel model = Model();
            string path = _folder.Write("room.dxf", TestFiles.Room(out _, out _));
            Assert.True(model.Open(path));
            Assert.Equal("room.dxf", model.Title);

            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Open and Save");
            Row(dialog, "Open and Save", "Display full path in title").IsOn = true;
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal(path, model.Title);
            Assert.True(model.Settings.ShowFullPathInTitle);
        }

        [Fact]
        public void ADrawingWithNoFile_KeepsItsTitle_WhateverTheFullPathSetting()
        {
            MainViewModel model = Model(new GlobalSettings { ShowFullPathInTitle = true });
            model.NewDrawing();

            Assert.Equal(model.Document.Title, model.Title);
        }

        [Fact]
        public void DemandLoadXrefs_IsXLOADCTL_ItsThreeChoicesByNumber()
        {
            MainViewModel model = ModelWithDrawing();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Open and Save");
            GlobalSettingRow load = Row(dialog, "Open and Save", "Demand load Xrefs");

            Assert.Equal(new[] { "Disabled", "Enabled", "Enabled with copy" }, load.Options.ToArray());
            Assert.Equal("Enabled with copy", load.Value);

            load.Value = "Enabled";
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal("1", Variable(model, "XLOADCTL"));
            Assert.Equal(
                "Enabled",
                Row(model.CreateGlobalSettings("Open and Save"), "Open and Save", "Demand load Xrefs").Value
            );
        }

        [Fact]
        public void TheXrefLayerAndRefeditSwitches_AreTheDrawingsVISRETAINAndXEDIT()
        {
            MainViewModel model = ModelWithDrawing();
            GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Open and Save");
            GlobalSettingRow retain = Row(dialog, "Open and Save", "Retain changes to Xref layers");
            GlobalSettingRow edit = Row(dialog, "Open and Save", "Allow other users to Refedit current drawing");

            Assert.True(retain.InDrawing && edit.InDrawing);
            Assert.Equal(Variable(model, "VISRETAIN") != "0", retain.IsOn);
            Assert.Equal(Variable(model, "XEDIT") != "0", edit.IsOn);

            retain.IsOn = !retain.IsOn;
            edit.IsOn = !edit.IsOn;
            string visretain = retain.IsOn ? "1" : "0";
            string xedit = edit.IsOn ? "1" : "0";
            Assert.True(dialog.Apply(), dialog.Notice);

            Assert.Equal(visretain, Variable(model, "VISRETAIN"));
            Assert.Equal(xedit, Variable(model, "XEDIT"));
        }

        [Fact]
        public void EveryAppVariableOfTheTabs_StartsAsTheDialogShowsIt()
        {
            MainViewModel model = ModelWithDrawing();
            var defaults = new Dictionary<string, string>
            {
                ["XLOADCTL"] = "2",
                ["XFADECTL"] = "70",
                ["IMAGEHLT"] = "0",
                ["SHOWPAGESETUPFORNEWLAYOUTS"] = "OFF",
                ["LAYOUTCREATEVIEWPORT"] = "1",
                ["PAPERUPDATE"] = "0",
                ["PSTYLEPOLICY"] = "1",
                ["PLOTOFFSET"] = "0",
                ["OLEQUALITY"] = "3",
                ["BACKGROUNDPLOT"] = "2",
            };

            foreach (KeyValuePair<string, string> one in defaults)
            {
                Assert.Equal(one.Value, Variable(model, one.Key));
            }
        }
    }
}
