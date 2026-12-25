using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// RECOVER, DRAWINGRECOVERY, NEWSHEETSET and OPENSHEETSET with no drawing open (typed on the command line and chosen
    /// from the application menu), matching AutoCAD 2021's zero-document behaviour, while keeping open-drawing behaviour
    /// unchanged.
    /// </summary>
    public sealed class NoDrawingCommandsTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel EmptyModel() =>
            new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings", "settings.json") };

        private string DamagedRoom(string name = "room.dxf")
        {
            string text = TestFiles.Room(out _, out _).ToText();
            int line = text.IndexOf("100\nAcDbLine\n", StringComparison.Ordinal);
            return _folder.WriteText(name, text.Insert(line, "not a code\n"));
        }

        private string MakeSheetSet(string name = "Tower")
        {
            string dir = Path.Combine(_folder.FullPath, "sets");
            Directory.CreateDirectory(dir);
            string dst = Path.Combine(dir, name + ".dst");
            CadSheetSetFile.Create(dst, name, null);
            return dst;
        }

        [Fact]
        public void Recover_TypedWithNoDrawingOpen_PicksFileRecoversAndOpensAsFirstDocument()
        {
            string damaged = DamagedRoom();
            MainViewModel model = EmptyModel();
            CadGetFileRequest seen = null;
            model.AskGetFile = request =>
            {
                seen = request;
                return damaged;
            };

            model.Execute("RECOVER");

            Assert.NotNull(seen);
            Assert.Equal("Select File", seen.Title);
            Assert.Equal("dwg;dxf", seen.Extension);
            Assert.Equal(4, seen.Flags);
            Assert.True(model.HasDocument);
            Assert.Equal("room.dxf (recovered)", model.Document.Title);
            Assert.False(model.Document.HasFile);
            Assert.Equal(3, model.Document.EntityCount);
            Assert.Contains("Command: RECOVER", model.History);
            Assert.DoesNotContain(model.History, l => l.Contains("No drawing is open"));
            Assert.Contains(model.History, l => l.Contains("not a group code"));
        }

        [Fact]
        public void Recover_FromAppMenuDrawingUtilitiesWithNoDrawingOpen_IsEnabledAndOpensRecoveredDocument()
        {
            string damaged = DamagedRoom("wall.dxf");
            MainViewModel model = EmptyModel();
            model.AskGetFile = _ => damaged;

            AppMenuViewModel menu = model.CreateAppMenu();
            AppMenuItemViewModel utilities = menu.Items.Single(i => i.Key == "utilities");
            Assert.True(utilities.IsEnabled);

            AppMenuItemViewModel recover = utilities.Items.Single(i => i.Name == "Recover");
            Assert.True(recover.IsEnabled);

            // Per-drawing utilities remain disabled with no drawing open.
            foreach (string disabled in new[] { "Drawing Properties", "Units", "Audit", "Status", "Purge" })
            {
                Assert.False(utilities.Items.Single(i => i.Name == disabled).IsEnabled);
            }

            menu.Choose(recover);

            Assert.True(model.HasDocument);
            Assert.Equal("wall.dxf (recovered)", model.Document.Title);
            Assert.Contains("Command: RECOVER", model.History);
        }

        [Fact]
        public void Recover_CancelledOrUnrecoverableWithNoDrawingOpen_LeavesNoDocumentOpen()
        {
            MainViewModel cancelled = EmptyModel();
            cancelled.AskGetFile = _ => null;
            cancelled.Execute("RECOVER");
            Assert.False(cancelled.HasDocument);
            Assert.Contains("Command: RECOVER", cancelled.History);

            string garbage = _folder.WriteText("garbage.dxf", "not a dxf file at all\n");
            MainViewModel bad = EmptyModel();
            bad.AskGetFile = _ => garbage;
            bad.Execute("RECOVER");
            Assert.False(bad.HasDocument);
            Assert.Contains(bad.History, l => l.StartsWith("Nothing could be recovered", StringComparison.Ordinal));
        }

        [Fact]
        public void DrawingRecovery_TypedAndFromAppMenuWithNoDrawingOpen_ShowsRecoveryPalette()
        {
            MainViewModel model = EmptyModel();
            DrawingRecoveryViewModel shown = null;
            model.ShowDrawingRecovery = palette => shown = palette;

            model.Execute("DRAWINGRECOVERY");
            Assert.NotNull(shown);
            Assert.Contains("Command: DRAWINGRECOVERY", model.History);
            Assert.DoesNotContain(model.History, l => l.Contains("No drawing is open"));

            MainViewModel fromMenu = EmptyModel();
            DrawingRecoveryViewModel menuPalette = null;
            fromMenu.ShowDrawingRecovery = palette => menuPalette = palette;

            AppMenuViewModel menu = fromMenu.CreateAppMenu();
            AppMenuItemViewModel utilities = menu.Items.Single(i => i.Key == "utilities");
            AppMenuItemViewModel drm = utilities.Items.Single(i => i.Name == "Open the Drawing Recovery Manager");
            Assert.True(utilities.IsEnabled);
            Assert.True(drm.IsEnabled);

            menu.Choose(drm);

            Assert.NotNull(menuPalette);
            Assert.Contains("Command: DRAWINGRECOVERY", fromMenu.History);
        }

        [Fact]
        public void NewSheetSet_TypedAndFromAppMenuWithNoDrawingOpen_RunsWizard()
        {
            MainViewModel typed = EmptyModel();
            int typedShown = 0;
            typed.ShowNewSheetSet = wizard => typedShown++;

            typed.Execute("NEWSHEETSET");

            Assert.Equal(1, typedShown);
            Assert.Contains("Command: NEWSHEETSET", typed.History);
            Assert.DoesNotContain(typed.History, l => l.Contains("No drawing is open"));

            MainViewModel fromMenu = EmptyModel();
            int menuShown = 0;
            fromMenu.ShowNewSheetSet = wizard => menuShown++;

            AppMenuViewModel menu = fromMenu.CreateAppMenu();
            AppMenuItemViewModel newSheetSet = menu
                .Items.Single(i => i.Key == "new")
                .Items.Single(i => i.Name == "Sheet Set");
            Assert.True(newSheetSet.IsEnabled);

            menu.Choose(newSheetSet);

            Assert.Equal(1, menuShown);
            Assert.Contains("Command: NEWSHEETSET", fromMenu.History);
        }

        [Fact]
        public void OpenSheetSet_TypedAndFromAppMenuWithNoDrawingOpen_OpensChosenSetInManager()
        {
            string dst = MakeSheetSet();

            MainViewModel typed = EmptyModel();
            int typedManagerShown = 0;
            typed.ShowSheetSetManager = manager =>
            {
                typedManagerShown++;
                manager.AskOpenFile = () => dst;
            };

            typed.Execute("OPENSHEETSET");

            Assert.Equal(1, typedManagerShown);
            Assert.NotNull(typed.SheetSetManager.Current);
            Assert.Equal(dst, typed.SheetSetManager.Current.Path, ignoreCase: true);
            Assert.Contains("Command: OPENSHEETSET", typed.History);
            Assert.DoesNotContain(typed.History, l => l.Contains("No drawing is open"));

            MainViewModel fromMenu = EmptyModel();
            int menuManagerShown = 0;
            fromMenu.ShowSheetSetManager = manager =>
            {
                menuManagerShown++;
                manager.AskOpenFile = () => dst;
            };

            AppMenuViewModel menu = fromMenu.CreateAppMenu();
            AppMenuItemViewModel openSheetSet = menu
                .Items.Single(i => i.Key == "open")
                .Items.Single(i => i.Name == "Sheet Set");
            Assert.True(openSheetSet.IsEnabled);

            menu.Choose(openSheetSet);

            Assert.Equal(1, menuManagerShown);
            Assert.NotNull(fromMenu.SheetSetManager.Current);
            Assert.Equal(dst, fromMenu.SheetSetManager.Current.Path, ignoreCase: true);
            Assert.Contains("Command: OPENSHEETSET", fromMenu.History);
        }

        [Fact]
        public void AllFourCommands_WithDrawingOpen_PreserveExistingBehaviour()
        {
            string dst = MakeSheetSet("Bridge");
            MainViewModel model = EmptyModel();
            Assert.True(model.Open(_folder.Write("plain.dxf", TestFiles.Room(out _, out _))));

            int wizardShown = 0;
            int recoveryShown = 0;
            int managerShown = 0;
            model.ShowNewSheetSet = _ => wizardShown++;
            model.ShowDrawingRecovery = _ => recoveryShown++;
            model.ShowSheetSetManager = manager =>
            {
                managerShown++;
                manager.AskOpenFile = () => dst;
            };

            model.Execute("DRAWINGRECOVERY");
            Assert.Equal(1, recoveryShown);

            model.Execute("NEWSHEETSET");
            Assert.Equal(1, wizardShown);

            model.Execute("OPENSHEETSET");
            Assert.Equal(1, managerShown);
            Assert.Equal(dst, model.SheetSetManager.Current.Path, ignoreCase: true);

            // RECOVER with a drawing open and no dialog handler prompts on the command line.
            model.Execute("RECOVER");
            Assert.True(model.IsCommandRunning);
            Assert.StartsWith("Enter name of drawing to open", model.Prompt, StringComparison.Ordinal);
            model.Escape();
        }

        [Fact]
        public void StartCommandCommand_WithNoDrawingOpen_CanExecuteRecoverAndRunsIt()
        {
            string damaged = DamagedRoom("manage.dxf");
            MainViewModel model = EmptyModel();
            model.AskGetFile = _ => damaged;

            Assert.True(model.StartCommandCommand.CanExecute("RECOVER"));
            model.StartCommandCommand.Execute("RECOVER");

            Assert.True(model.HasDocument);
            Assert.Equal("manage.dxf (recovered)", model.Document.Title);
            Assert.Contains("Command: RECOVER", model.History);
        }

        [Fact]
        public void Recover_BothWithAndWithoutDrawingOpen_NotifyExtensionsAndRecordRecentFile()
        {
            string damagedA = DamagedRoom("first.dxf");
            string damagedB = DamagedRoom("second.dxf");
            var extension = new RecordingExtension();

            // 1. Without a drawing open.
            MainViewModel model = EmptyModel();
            model.AddExtension(extension);
            model.AskGetFile = _ => damagedA;
            model.Execute("RECOVER");

            Assert.Single(extension.Opened, d => d.Title == "first.dxf (recovered)");
            Assert.Contains(model.RecentDocuments, r =>
                string.Equals(r.Path, Path.GetFullPath(damagedA), StringComparison.OrdinalIgnoreCase)
            );

            // 2. With a drawing open (core RECOVER honors FILEDIA=1 dialog -> ShowRecovered).
            model.AskGetFile = _ => damagedB;
            model.Execute("RECOVER");

            Assert.Single(extension.Opened, d => d.Title == "second.dxf (recovered)");
            Assert.Contains(model.RecentDocuments, r =>
                string.Equals(r.Path, Path.GetFullPath(damagedB), StringComparison.OrdinalIgnoreCase)
            );
        }

        [Fact]
        public void UnderscorePrefixedRecoverAndMcpConfig_WithNoDrawingOpen_RunNormally()
        {
            string app = Path.Combine(_folder.FullPath, "app");
            Directory.CreateDirectory(app);
            File.WriteAllText(Path.Combine(app, "OpenCAD2D.Mcp.exe"), string.Empty);
            string damaged = DamagedRoom("prefixed.dxf");

            var clipboard = new List<string>();
            MainViewModel model = EmptyModel();
            model.AppFolder = app;
            model.WriteClipboardText = clipboard.Add;
            model.AskGetFile = _ => damaged;

            model.Execute("_MCPCONFIG");
            Assert.Single(clipboard);
            Assert.DoesNotContain(model.History, l => l.Contains("No drawing is open"));

            model.Execute("_RECOVER");
            Assert.True(model.HasDocument);
            Assert.Equal("prefixed.dxf (recovered)", model.Document.Title);
            Assert.DoesNotContain(model.History, l => l.Contains("No drawing is open"));
        }

        [Theory]
        [InlineData("_NEW")]
        [InlineData(".NEW")]
        [InlineData("_.NEW")]
        [InlineData("._NEW")]
        [InlineData("_new")]
        public void PrefixedNew_WithNoDrawingOpen_ShowsSelectTemplateAndOpensDrawing(string typed)
        {
            MainViewModel model = EmptyModel();
            int shown = 0;
            model.ShowSelectTemplate = dialog =>
            {
                shown++;
                dialog.OpenMetric();
                return true;
            };

            model.Execute(typed);

            Assert.Equal(1, shown);
            Assert.True(model.HasDocument);
            Assert.Equal("Drawing1.dwg", model.Title);
            Assert.Contains("Command: " + typed.ToUpperInvariant(), model.History);
            Assert.DoesNotContain(model.History, l => l.Contains("No drawing is open"));
        }

        [Theory]
        [InlineData("_QNEW")]
        [InlineData(".QNEW")]
        [InlineData("_.QNEW")]
        [InlineData("._QNEW")]
        public void PrefixedQnew_WithNoDrawingOpen_StartsDrawingWithoutSelectTemplate(string typed)
        {
            MainViewModel model = EmptyModel();
            int dialogShown = 0;
            model.ShowSelectTemplate = _ =>
            {
                dialogShown++;
                return false;
            };

            model.Execute(typed);

            Assert.Equal(0, dialogShown);
            Assert.True(model.HasDocument);
            Assert.Equal("Drawing1.dwg", model.Title);
            Assert.Contains("Command: " + typed.ToUpperInvariant(), model.History);
            Assert.DoesNotContain(model.History, l => l.Contains("No drawing is open"));
        }

        [Theory]
        [InlineData("_RIBBONCLOSE", "_RIBBON")]
        [InlineData(".RIBBONCLOSE", ".RIBBON")]
        [InlineData("_.RIBBONCLOSE", "_.RIBBON")]
        [InlineData("._RIBBONCLOSE", "._RIBBON")]
        public void PrefixedRibbonAndRibbonClose_WithNoDrawingOpen_HideAndShowRibbon(
            string closeCommand,
            string showCommand
        )
        {
            MainViewModel model = EmptyModel();
            Assert.True(model.IsRibbonShown);

            model.Execute(closeCommand);

            Assert.False(model.IsRibbonShown);
            Assert.Contains("Command: " + closeCommand, model.History);
            Assert.DoesNotContain(model.History, l => l.Contains("No drawing is open"));

            model.Execute(showCommand);

            Assert.True(model.IsRibbonShown);
            Assert.Contains("Command: " + showCommand, model.History);
            Assert.DoesNotContain(model.History, l => l.Contains("No drawing is open"));
        }

        [Theory]
        [InlineData("_")]
        [InlineData(".")]
        [InlineData("_.")]
        [InlineData("._")]
        public void PrefixOnlyName_WithNoDrawingOpen_SaysNoDrawingIsOpen(string typed)
        {
            MainViewModel model = EmptyModel();

            model.Execute(typed);

            Assert.False(model.HasDocument);
            Assert.True(model.IsRibbonShown);
            Assert.Contains("Command: " + typed, model.History);
            Assert.Contains("No drawing is open: Ctrl+O opens a drawing.", model.History);
        }

        [Fact]
        public void PrefixedNewQnewRibbonAndRibbonClose_WithDrawingOpen_PreserveExistingBehaviour()
        {
            MainViewModel model = EmptyModel();
            model.NewDrawing();

            int dialogShown = 0;
            model.ShowSelectTemplate = dialog =>
            {
                dialogShown++;
                dialog.OpenMetric();
                return true;
            };

            model.Execute("_RIBBONCLOSE");
            Assert.False(model.IsRibbonShown);
            Assert.Contains("Command: _RIBBONCLOSE", model.History);

            model.Execute("_.RIBBON");
            Assert.True(model.IsRibbonShown);
            Assert.Contains("Command: _.RIBBON", model.History);

            model.Execute("_QNEW");
            Assert.Equal("Drawing2.dwg", model.Title);
            Assert.Equal(0, dialogShown);
            // The words typed stay with the drawing they were typed in.
            Assert.Contains("Command: _QNEW", model.HistorySince(0));

            model.Execute("_.NEW");
            Assert.Equal(1, dialogShown);
            Assert.Equal("Drawing3.dwg", model.Title);
            Assert.Contains("Command: _.NEW", model.HistorySince(0));
            Assert.DoesNotContain(model.History, l => l.Contains("Unknown command"));
        }

        [Fact]
        public void SheetSetAndSheetSetHide_TypedWithNoDrawingOpen_TogglePaletteOrSayShownByWindow()
        {
            MainViewModel model = EmptyModel();
            int shown = 0;
            int closed = 0;
            model.ShowSheetSetManager = _ =>
            {
                shown++;
                model.NoteSheetSetShown(true);
            };
            model.CloseSheetSetManager = () =>
            {
                closed++;
                model.NoteSheetSetShown(false);
            };

            model.Execute("SHEETSET");
            Assert.Equal(1, shown);
            Assert.True(model.IsSheetSetShown);
            Assert.Contains("Command: SHEETSET", model.History);
            Assert.DoesNotContain(model.History, l => l.Contains("No drawing is open"));

            model.Execute("SHEETSETHIDE");
            Assert.Equal(1, closed);
            Assert.False(model.IsSheetSetShown);
            Assert.Contains("Command: SHEETSETHIDE", model.History);

            // Without a window hook, both match OPENSHEETSET's existing wording.
            MainViewModel headless = EmptyModel();
            headless.Execute("SHEETSET");
            Assert.Equal("The Sheet Set Manager is shown by the window.", headless.History.Last());
            headless.Execute("SHEETSETHIDE");
            Assert.Equal("The Sheet Set Manager is shown by the window.", headless.History.Last());
        }

        private sealed class RecordingExtension : CadWorkspaceExtension
        {
            public List<CadDocument> Opened { get; } = new List<CadDocument>();

            public override void DocumentOpened(CadDocument document) => Opened.Add(document);
        }
    }
}
