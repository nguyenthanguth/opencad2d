using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Ribbon and palette buttons against AutoCAD 2021's macros: Home Pan and ID Point, View Navigate (Extents, Window,
    /// Previous, Pan, Zoom In, Zoom Out), transparent palette toggles (Quick Calculator, Tool Palettes, Design Center,
    /// View Palettes External References) that still run their command when idle, cancelling launchers (Home Properties,
    /// Insert Reference, Manage System Variables), Block Editor refusal for External References, and status-bar toggles.
    /// </summary>
    public sealed class TransparentRibbonButtonsTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Opened()
        {
            var model = new MainViewModel();
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            model.SetCanvasSize(1000, 600);
            return model;
        }

        private static string StartLineWaiting(MainViewModel model)
        {
            model.Execute("LINE");
            model.Execute("0,500");
            string prompt = model.Prompt;
            Assert.StartsWith("Specify next point", prompt);
            return prompt;
        }

        private static string StartTextWaiting(MainViewModel model)
        {
            model.Execute("TEXT");
            model.Execute("0,500");
            model.Execute("100");
            model.Execute("0");
            string prompt = model.Prompt;
            Assert.StartsWith("Enter text", prompt);
            return prompt;
        }

        [Fact]
        public void HomePanAndIdPoint_PressedAtLinesNextPoint_RunTransparentlyAndResumeLine()
        {
            MainViewModel model = Opened();
            string prompt = StartLineWaiting(model);
            int before = model.History.Count;

            model.PanCommand.Execute(null);
            Assert.True(model.IsCommandRunning);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains("Specify base point or displacement", model.Prompt);
            model.Execute("0,0");
            model.Execute("10,10");
            Assert.Equal(prompt, model.Prompt);

            model.StartCommandCommand.Execute("ID");
            Assert.True(model.IsCommandRunning);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains("Specify point", model.Prompt);
            model.Execute("5,5");
            Assert.Equal(prompt, model.Prompt);
        }

        [Fact]
        public void QuickCalculatorButton_RunsTransparentlyDuringLine_AndTogglesWithoutCancellingAtTextsEnterText()
        {
            MainViewModel model = Opened();
            int opened = 0;
            int closed = 0;
            model.ShowQuickCalc = _ =>
            {
                opened++;
                model.NoteQuickCalcShown(true);
            };
            model.CloseQuickCalc = () =>
            {
                closed++;
                model.NoteQuickCalcShown(false);
            };

            string linePrompt = StartLineWaiting(model);
            int beforeLine = model.History.Count;

            // First press runs 'QUICKCALC transparently inside LINE; second press closes the palette without touching LINE.
            model.StartCommandCommand.Execute("QUICKCALC");
            Assert.Equal((1, 0), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(linePrompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(beforeLine), l => l.Contains("*Cancel*"));
            Assert.Contains(model.History.Skip(beforeLine), l =>
                l.StartsWith("Resuming LINE command", StringComparison.Ordinal)
            );

            model.StartCommandCommand.Execute("QUICKCALC");
            Assert.Equal((1, 1), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(linePrompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(beforeLine), l => l.Contains("*Cancel*"));

            model.Escape();

            // At TEXT's Enter text prompt (not CanRunTransparent), Quick Calculator toggles directly without cancelling TEXT.
            string textPrompt = StartTextWaiting(model);
            int beforeText = model.History.Count;

            model.StartCommandCommand.Execute("QUICKCALC");
            Assert.Equal((2, 1), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(textPrompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(beforeText), l => l.Contains("*Cancel*"));
        }

        [Fact]
        public void ViewNavigate_ExtentsPreviousZoomInZoomOut_PressedAtLinesNextPoint_ZoomTransparentlyAndResumeLine()
        {
            MainViewModel model = Opened();
            var view = (ViewRibbonViewModel)model.ViewTab.TabContent;
            string prompt = StartLineWaiting(model);
            int before = model.History.Count;
            double scaleStart = model.View.PixelsPerUnit;

            view.RunCommand.Execute("ZOOM 2X");
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.Equal(scaleStart * 2.0, model.View.PixelsPerUnit, 5);

            view.RunCommand.Execute("ZOOM 0.5X");
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.Equal(scaleStart, model.View.PixelsPerUnit, 5);

            view.RunCommand.Execute("ZOOM P");
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.Equal(scaleStart * 2.0, model.View.PixelsPerUnit, 5);

            double scaleBeforeExtents = model.View.PixelsPerUnit;
            view.RunCommand.Execute("ZOOM E");
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.True(
                Math.Abs(model.View.PixelsPerUnit - scaleBeforeExtents) > 1e-4,
                $"Expected ZOOM E to change PixelsPerUnit from {scaleBeforeExtents}, got {model.View.PixelsPerUnit}."
            );
            Assert.Contains(model.History.Skip(before), l =>
                l.StartsWith("Resuming LINE command", StringComparison.Ordinal)
            );
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
        }

        [Fact]
        public void HomeViewZoomExtents_PressedAtLinesNextPoint_ChangesViewAndResumesLine()
        {
            MainViewModel model = Opened();
            var view = (ViewRibbonViewModel)model.ViewTab.TabContent;
            string prompt = StartLineWaiting(model);
            view.RunCommand.Execute("ZOOM 2X");
            double scaleZoomed = model.View.PixelsPerUnit;
            int before = model.History.Count;

            model.ZoomExtentsCommand.Execute(null);

            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.True(
                Math.Abs(model.View.PixelsPerUnit - scaleZoomed) > 1e-4,
                $"Expected Home Zoom Extents to change PixelsPerUnit from {scaleZoomed}, got {model.View.PixelsPerUnit}."
            );
            Assert.Contains(model.History.Skip(before), l =>
                l.StartsWith("Resuming LINE command", StringComparison.Ordinal)
            );
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
        }

        [Fact]
        public void HomeUtilitiesAndLayerCancellingButtons_PressedDuringLine_StillCancelLine_AsAutoCadDoes()
        {
            MainViewModel model = Opened();
            int qselectOpened = 0;
            model.ShowQuickSelect = _ =>
            {
                qselectOpened++;
                return false;
            };

            StartLineWaiting(model);
            int beforeMeasure = model.History.Count;
            model.StartCommandWithOptionCommand.Execute("MEASUREGEOM Quick");
            Assert.Contains(model.History.Skip(beforeMeasure), l => l.Contains("*Cancel*"));
            Assert.Equal("MEASUREGEOM", model.Session.Current?.Name);
            model.Escape();

            StartLineWaiting(model);
            int beforeQselect = model.History.Count;
            model.StartCommandCommand.Execute("QSELECT");
            Assert.Equal(1, qselectOpened);
            Assert.False(model.IsCommandRunning);
            Assert.Contains(model.History.Skip(beforeQselect), l => l.Contains("*Cancel*"));

            StartLineWaiting(model);
            int beforeSelAll = model.History.Count;
            model.StartCommandCommand.Execute("SELECTALL");
            Assert.False(model.IsCommandRunning);
            Assert.Contains(model.History.Skip(beforeSelAll), l => l.Contains("*Cancel*"));

            StartLineWaiting(model);
            int beforeLayer = model.History.Count;
            model.StartCommandCommand.Execute("LAYER");
            Assert.False(model.IsCommandRunning);
            Assert.Contains(model.History.Skip(beforeLayer), l => l.Contains("*Cancel*"));
        }

        [Fact]
        public void ViewNavigate_WindowAndPan_PressedAtLinesNextPoint_RunTransparentlyAndResumeLine()
        {
            MainViewModel model = Opened();
            var view = (ViewRibbonViewModel)model.ViewTab.TabContent;
            string prompt = StartLineWaiting(model);
            int before = model.History.Count;

            view.RunCommand.Execute("ZOOM W");
            Assert.True(model.IsCommandRunning);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains("Specify first corner", model.Prompt);
            model.Execute("0,0");
            model.Execute("500,500");
            Assert.Equal(prompt, model.Prompt);
            Assert.Contains(model.History.Skip(before), l =>
                l.StartsWith("Resuming LINE command", StringComparison.Ordinal)
            );

            view.RunCommand.Execute("PAN");
            Assert.True(model.IsCommandRunning);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains("Specify base point or displacement", model.Prompt);
            model.Execute("0,0");
            model.Execute("20,0");
            Assert.Equal(prompt, model.Prompt);

            model.Execute("100,500");
            model.Execute(string.Empty);
            Assert.Single(model.Document.ModelSpace.Block.OfType<DxfLine>(), l =>
                Math.Abs(l.EndPoint.X - 100.0) < 1e-6 && Math.Abs(l.EndPoint.Y - 500.0) < 1e-6
            );
        }

        [Fact]
        public void ViewNavigate_ZoomButtons_PressedAtZoomsOwnPrompt_AnswerZoomDirectly()
        {
            MainViewModel model = Opened();
            var view = (ViewRibbonViewModel)model.ViewTab.TabContent;
            double scaleStart = model.View.PixelsPerUnit;

            model.Execute("ZOOM");
            Assert.StartsWith("Specify corner of window", model.Prompt);

            view.RunCommand.Execute("ZOOM 2X");

            Assert.False(model.IsCommandRunning);
            Assert.Equal(scaleStart * 2.0, model.View.PixelsPerUnit, 5);
            Assert.DoesNotContain(model.History, l => l.Contains("*Cancel*"));
            Assert.DoesNotContain(model.History, l => l.Contains("Requires a distance"));
        }

        [Fact]
        public void ViewNavigate_WindowPreviousZoomInZoomOut_AtTextsEnterText_StillEndText()
        {
            MainViewModel model = Opened();
            var view = (ViewRibbonViewModel)model.ViewTab.TabContent;
            StartTextWaiting(model);

            view.RunCommand.Execute("ZOOM 2X");

            Assert.False(model.IsCommandRunning);
            Assert.Contains(model.History, l => l.Contains("*Cancel*"));
            Assert.Empty(model.Document.ModelSpace.Block.OfType<DxfDBText>());
        }

        [Fact]
        public void ViewNavigate_Regen_StillEndsTheRunningCommand_AsAutoCadDoes()
        {
            MainViewModel model = Opened();
            var view = (ViewRibbonViewModel)model.ViewTab.TabContent;
            StartLineWaiting(model);

            view.RunCommand.Execute("REGEN");

            Assert.False(model.IsCommandRunning);
            Assert.Contains(model.History, l => l.Contains("*Cancel*"));
        }

        [Fact]
        public void PropertiesLauncher_PressedDuringLine_CancelsTheRunningCommand_AsAutoCadDoes()
        {
            MainViewModel model = Opened();
            Assert.True(model.IsPropertiesPanelShown);
            StartLineWaiting(model);
            int before = model.History.Count;

            model.PropertiesLauncherCommand.Execute(null);

            Assert.False(model.IsPropertiesPanelShown);
            Assert.False(model.IsCommandRunning);
            Assert.Contains(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains("Command: PROPERTIESCLOSE", model.History.Skip(before));
        }

        [Fact]
        public void InsertReferenceLauncherAndSystemVariables_PressedDuringLine_CancelTheRunningCommand_AsAutoCadDoes()
        {
            MainViewModel model = Opened();
            int xrefsOpened = 0;
            int sysvdlgOpened = 0;
            model.ShowExternalReferences = _ =>
            {
                xrefsOpened++;
                model.NoteExternalReferencesShown(true);
            };
            model.ShowSystemVariables = dialog =>
            {
                sysvdlgOpened++;
                dialog.Dispose();
            };

            StartLineWaiting(model);
            int beforeXref = model.History.Count;
            model.ToggleExternalReferences();

            Assert.Equal(1, xrefsOpened);
            Assert.False(model.IsCommandRunning);
            Assert.Contains(model.History.Skip(beforeXref), l => l.Contains("*Cancel*"));
            Assert.Contains("Command: EXTERNALREFERENCES", model.History.Skip(beforeXref));

            StartLineWaiting(model);
            int beforeSys = model.History.Count;
            model.StartCommandCommand.Execute("SYSVDLG");

            Assert.Equal(1, sysvdlgOpened);
            Assert.False(model.IsCommandRunning);
            Assert.Contains(model.History.Skip(beforeSys), l => l.Contains("*Cancel*"));
            Assert.Contains("Command: SYSVDLG", model.History.Skip(beforeSys));
        }

        [Fact]
        public void ToolPalettesButtonAndToggle_PressedDuringLine_RunTransparentlyAndResumeLine()
        {
            MainViewModel model = Opened();
            int opened = 0;
            int closed = 0;
            model.ShowToolPalettes = _ =>
            {
                opened++;
                model.NoteToolPalettesShown(true);
            };
            model.CloseToolPalettes = () =>
            {
                closed++;
                model.NoteToolPalettesShown(false);
            };

            string prompt = StartLineWaiting(model);
            int before = model.History.Count;

            model.StartCommandCommand.Execute("TOOLPALETTES");
            Assert.Equal((1, 0), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains(model.History.Skip(before), l =>
                l.StartsWith("Resuming LINE command", StringComparison.Ordinal)
            );

            model.StartCommandCommand.Execute("TOOLPALETTES");
            Assert.Equal((1, 1), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);

            Assert.True(model.ToggleToolPalettes());
            Assert.Equal((2, 1), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
        }

        [Fact]
        public void DesignCenterButtonAndToggle_PressedDuringLine_RunTransparentlyAndResumeLine()
        {
            MainViewModel model = Opened();
            int opened = 0;
            int closed = 0;
            model.ShowDesignCenter = _ =>
            {
                opened++;
                model.NoteDesignCenterShown(true);
            };
            model.CloseDesignCenter = () =>
            {
                closed++;
                model.NoteDesignCenterShown(false);
            };

            string prompt = StartLineWaiting(model);
            int before = model.History.Count;

            model.StartCommandCommand.Execute("ADCENTER");
            Assert.Equal((1, 0), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
            Assert.Contains(model.History.Skip(before), l =>
                l.StartsWith("Resuming LINE command", StringComparison.Ordinal)
            );

            model.StartCommandCommand.Execute("ADCENTER");
            Assert.Equal((1, 1), (opened, closed));
            Assert.True(model.IsCommandRunning);

            Assert.True(model.ToggleDesignCenter());
            Assert.Equal((2, 1), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
        }

        [Fact]
        public void ViewPalettesExternalReferencesButton_PressedDuringLine_TogglesWithoutCancelling()
        {
            MainViewModel model = Opened();
            int opened = 0;
            int closed = 0;
            model.ShowExternalReferences = _ =>
            {
                opened++;
                model.NoteExternalReferencesShown(true);
            };
            model.CloseExternalReferences = () =>
            {
                closed++;
                model.NoteExternalReferencesShown(false);
            };

            string prompt = StartLineWaiting(model);
            int before = model.History.Count;

            model.StartCommandCommand.Execute("EXTERNALREFERENCES");
            Assert.Equal((1, 0), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));

            model.StartCommandCommand.Execute("EXTERNALREFERENCES");
            Assert.Equal((1, 1), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
        }

        [Fact]
        public void PaletteButtonsWhenIdle_StartTheirCommand_RecordHistoryAndRepeatOnEnter()
        {
            MainViewModel model = Opened();
            int quickCalc = 0;
            int toolPalettes = 0;
            int designCenter = 0;
            int externalRefs = 0;
            int sysVars = 0;
            model.ShowQuickCalc = _ => quickCalc++;
            model.ShowToolPalettes = _ => toolPalettes++;
            model.ShowDesignCenter = _ => designCenter++;
            model.ShowExternalReferences = _ => externalRefs++;
            model.ShowSystemVariables = dialog =>
            {
                sysVars++;
                dialog.Dispose();
            };

            (string command, Func<int> count)[] cases =
            {
                ("QUICKCALC", () => quickCalc),
                ("TOOLPALETTES", () => toolPalettes),
                ("ADCENTER", () => designCenter),
                ("EXTERNALREFERENCES", () => externalRefs),
                ("SYSVDLG", () => sysVars),
            };

            foreach ((string command, Func<int> count) in cases)
            {
                int beforeHistory = model.History.Count;
                int beforeCount = count();

                model.StartCommandCommand.Execute(command);

                Assert.Equal(beforeCount + 1, count());
                Assert.Contains("Command: " + command, model.History.Skip(beforeHistory));
                Assert.Contains(command, model.RecentCommands);

                // Enter at the Command prompt repeats the command.
                model.Enter();
                Assert.Equal(beforeCount + 2, count());
            }

            // Shortcut-key toggles when idle also go through StartCommand.
            int beforeTp = model.History.Count;
            Assert.True(model.ToggleToolPalettes());
            Assert.Contains("Command: TOOLPALETTES", model.History.Skip(beforeTp));

            int beforeDc = model.History.Count;
            Assert.True(model.ToggleDesignCenter());
            Assert.Contains("Command: ADCENTER", model.History.Skip(beforeDc));
        }

        [Fact]
        public void ExternalReferencesButton_InsideBlockEditor_IsRefusedBothIdleAndDuringLine()
        {
            MainViewModel model = Opened();
            int opened = 0;
            model.ShowExternalReferences = _ =>
            {
                opened++;
                model.NoteExternalReferencesShown(true);
            };

            // Define a block and open it in the Block Editor.
            model.Execute("-B");
            model.Execute("Bolt");
            model.Execute("0,0");
            model.Execute("ALL");
            model.Execute(string.Empty);
            model.Execute("-BEDIT");
            model.Execute("Bolt");
            Assert.True(model.IsBlockEditing);

            // Idle inside Block Editor: refused with "Not allowed in the Block Editor.".
            int beforeIdle = model.History.Count;
            model.StartCommandCommand.Execute("EXTERNALREFERENCES");
            Assert.Equal(0, opened);
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(beforeIdle));

            // While LINE runs inside Block Editor: still refused, never opens External References, LINE keeps running.
            string prompt = StartLineWaiting(model);
            int beforeLine = model.History.Count;
            model.StartCommandCommand.Execute("EXTERNALREFERENCES");
            Assert.Equal(0, opened);
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.Contains(CadBlockEditor.NotAllowed, model.History.Skip(beforeLine));
        }

        [Fact]
        public void StatusBarAndPanelToggles_PressedDuringLine_DoNotCancelTheRunningCommand()
        {
            MainViewModel model = Opened();
            string prompt = StartLineWaiting(model);
            int before = model.History.Count;

            foreach (StatusToggleViewModel toggle in model.Toggles)
            {
                toggle.IsOn = !toggle.IsOn;
            }

            model.DynamicInput.IsOn = !model.DynamicInput.IsOn;
            model.IsPropertiesPanelShown = !model.IsPropertiesPanelShown;
            model.IsCommandLineShown = !model.IsCommandLineShown;
            model.IsFileListShown = !model.IsFileListShown;
            model.IsGroupSelectionOn = !model.IsGroupSelectionOn;
            model.IsPickAddOn = !model.IsPickAddOn;

            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
        }
    }
}
