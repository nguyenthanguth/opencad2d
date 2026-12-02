using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Ribbon and palette buttons that AutoCAD 2021 runs transparently or as modeless palette toggles must not cancel
    /// the running command: Home Pan and ID Point, View Navigate (Extents, Window, Previous, Pan, Zoom In, Zoom Out),
    /// Quick Calculator, Home Properties launcher, Tool Palettes, Design Center, External References, System Variables,
    /// and status-bar/panel toggles.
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
        public void QuickCalculatorButton_TogglesThePaletteWithoutTouchingLineOrTextsEnterText()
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

            // First press opens QuickCalc without touching LINE; second press closes it.
            model.StartCommandCommand.Execute("QUICKCALC");
            Assert.Equal((1, 0), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(linePrompt, model.Prompt);
            Assert.Equal(beforeLine, model.History.Count);

            model.StartCommandCommand.Execute("QUICKCALC");
            Assert.Equal((1, 1), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.Equal(linePrompt, model.Prompt);
            Assert.Equal(beforeLine, model.History.Count);

            model.Escape();

            // At TEXT's Enter text prompt (not CanRunTransparent), Quick Calculator still toggles without cancelling TEXT.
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

            view.RunCommand.Execute("ZOOM E");
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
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
        public void PropertiesLauncher_PressedAtLinesNextPointAndTextsEnterText_TogglesPropertiesWithoutCancelling()
        {
            MainViewModel model = Opened();
            Assert.True(model.IsPropertiesPanelShown);
            string linePrompt = StartLineWaiting(model);
            int beforeLine = model.History.Count;

            model.PropertiesLauncherCommand.Execute(null);
            Assert.False(model.IsPropertiesPanelShown);
            Assert.True(model.IsCommandRunning);
            Assert.Equal(linePrompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(beforeLine), l => l.Contains("*Cancel*"));

            model.PropertiesLauncherCommand.Execute(null);
            Assert.True(model.IsPropertiesPanelShown);
            Assert.True(model.IsCommandRunning);
            Assert.Equal(linePrompt, model.Prompt);

            model.Escape();
            string textPrompt = StartTextWaiting(model);
            int beforeText = model.History.Count;

            model.PropertiesLauncherCommand.Execute(null);
            Assert.False(model.IsPropertiesPanelShown);
            Assert.True(model.IsCommandRunning);
            Assert.Equal(textPrompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(beforeText), l => l.Contains("*Cancel*"));
        }

        [Fact]
        public void ToolPalettesButtonAndToggle_PressedDuringLine_ShowAndClosePaletteWithoutCancelling()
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
        public void DesignCenterButtonAndToggle_PressedDuringLine_ShowAndClosePaletteWithoutCancelling()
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

            model.StartCommandCommand.Execute("ADCENTER");
            Assert.Equal((1, 1), (opened, closed));
            Assert.True(model.IsCommandRunning);

            Assert.True(model.ToggleDesignCenter());
            Assert.Equal((2, 1), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
        }

        [Fact]
        public void ExternalReferencesButtonAndLauncher_PressedDuringLine_ShowAndClosePaletteWithoutCancelling()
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

            model.ToggleExternalReferences();
            Assert.Equal((2, 1), (opened, closed));
            Assert.True(model.IsCommandRunning);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
        }

        [Fact]
        public void SystemVariablesButton_PressedDuringLine_ShowsWindowWithoutCancelling()
        {
            MainViewModel model = Opened();
            int opened = 0;
            model.ShowSystemVariables = dialog =>
            {
                opened++;
                dialog.Dispose();
            };

            string prompt = StartLineWaiting(model);
            int before = model.History.Count;

            model.StartCommandCommand.Execute("SYSVDLG");

            Assert.Equal(1, opened);
            Assert.True(model.IsCommandRunning);
            Assert.Equal(prompt, model.Prompt);
            Assert.DoesNotContain(model.History.Skip(before), l => l.Contains("*Cancel*"));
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
