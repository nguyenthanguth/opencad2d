using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What reaches the canvas from the settings and the variables Options' Display tab stands for: the fade of external
    /// references, the crosshair size, the tool tips, the colours the drawer chose and the layout elements. A variable typed on
    /// the command line, set by SETVAR or through the System Variables window takes effect at once, as one set in Options does.
    /// </summary>
    public sealed class OptionsCanvasWiringTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose()
        {
            CadToolTips.IsShown = true;
            _folder.Dispose();
        }

        private CadWorkspace Workspace(out MainViewModel model, GlobalSettings settings = null)
        {
            _ = PackUriHelper.UriSchemePack;
            model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            GlobalSettings used = settings ?? new GlobalSettings();
            used.ShowMissingShxDialog = false;
            var workspace = new CadWorkspace { DataContext = model };
            workspace.Measure(new Size(1600, 960));
            workspace.Arrange(new Rect(0, 0, 1600, 960));
            workspace.UpdateLayout();

            // The window gives the canvas the settings as they are applied.
            model.ApplySettings(used);
            Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
            return workspace;
        }

        private static void Type(MainViewModel model, string variable, string value)
        {
            model.Execute(variable);
            model.Execute(value);
        }

        [Fact]
        public void XDWGFADECTLTypedOnTheCommandLine_ReachesTheCanvasAtOnce()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                Assert.Equal(0.5, workspace.CanvasView.Options.XrefFade, 6);

                Type(model, "XDWGFADECTL", "0");
                Assert.Equal(0.0, workspace.CanvasView.Options.XrefFade, 6);

                Type(model, "XDWGFADECTL", "40");
                Assert.Equal(0.4, workspace.CanvasView.Options.XrefFade, 6);

                Type(model, "XDWGFADECTL", "-60");
                Assert.Equal(0.0, workspace.CanvasView.Options.XrefFade, 6);
            });
        }

        [Fact]
        public void XDWGFADECTLSetBySETVAR_ReachesTheCanvasAtOnce()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);

                model.Execute("SETVAR");
                model.Execute("XDWGFADECTL");
                model.Execute("25");

                Assert.Equal(0.25, workspace.CanvasView.Options.XrefFade, 6);
            });
        }

        [Fact]
        public void XDWGFADECTLSetThroughTheSystemVariablesWindow_ReachesTheCanvasAtOnce()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                CadSystemVariable variable = model.Session.Registry.FindVariable("XDWGFADECTL");

                Assert.Null(variable.SetFromText(model.Session, "10"));
                model.Execute(string.Empty);

                Assert.Equal(0.1, workspace.CanvasView.Options.XrefFade, 6);
            });
        }

        [Fact]
        public void CURSORSIZETypedOnTheCommandLine_ReachesTheCanvasAtOnce()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                Assert.Equal(5.0, workspace.CanvasView.CrosshairPercent, 6);

                Type(model, "CURSORSIZE", "20");

                Assert.Equal(20.0, workspace.CanvasView.CrosshairPercent, 6);
                Assert.Equal(20.0, model.Settings.CrosshairPercent, 6);
            });
        }

        [Fact]
        public void TOOLTIPSTypedOnTheCommandLine_TurnsTheToolTipsOffAndOn()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                Workspace(out MainViewModel model);
                Assert.True(CadToolTips.IsShown);

                Type(model, "TOOLTIPS", "0");
                Assert.False(CadToolTips.IsShown);

                Type(model, "TOOLTIPS", "1");
                Assert.True(CadToolTips.IsShown);
            });
        }

        [Fact]
        public void TheSettings_ReachTheCanvasOptions_TheColoursTheLayoutElementsAndTheFade()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var settings = new GlobalSettings
                {
                    ShowPrintableArea = false,
                    ShowPaperBackground = false,
                    ShowPaperShadow = false,
                };
                settings.SetWindowColor(GlobalSettings.LayoutUniform, 0x334455);
                settings.SetWindowColor(GlobalSettings.ModelCrosshairs, 0xFF0000);
                CadWorkspace workspace = Workspace(out MainViewModel model, settings);
                CanvasOptions options = workspace.CanvasView.Options;

                Assert.False(options.ShowPrintableArea);
                Assert.False(options.ShowPaperBackground);
                Assert.False(options.ShowPaperShadow);
                Assert.Equal(0x334455, options.WindowColors[GlobalSettings.LayoutUniform]);
                Assert.Equal(0xFF0000, options.WindowColors[GlobalSettings.ModelCrosshairs]);

                GlobalSettings again = model.Settings.Clone();
                again.ShowPrintableArea = true;
                again.ShowPaperBackground = true;
                again.ShowPaperShadow = true;
                again.SetWindowColor(GlobalSettings.LayoutUniform, null);
                model.ApplySettings(again);

                Assert.True(options.ShowPrintableArea);
                Assert.True(options.ShowPaperBackground);
                Assert.True(options.ShowPaperShadow);
                Assert.DoesNotContain(GlobalSettings.LayoutUniform, options.WindowColors.Keys);
                Assert.Equal(0xFF0000, options.WindowColors[GlobalSettings.ModelCrosshairs]);
            });
        }

        [Fact]
        public void TheLayoutElementsAndTheColoursApplyThroughOptionsToo()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                GlobalSettingsViewModel dialog = model.CreateGlobalSettings("Display");
                dialog
                    .Tabs.Single(t => t.Name == "Display")
                    .Rows.Single(r => r.Label == "Display printable area")
                    .IsOn = false;
                dialog.BeginDrawingWindowColors(null);
                dialog.WindowColors.SelectedElement = dialog.WindowColors.Elements.Single(e => e.Name == "Crosshairs");
                dialog.WindowColors.Rgb = 0x00FF00;
                dialog.EndSubDialog(true);

                Assert.True(dialog.Apply(), dialog.Notice);

                Assert.False(workspace.CanvasView.Options.ShowPrintableArea);
                Assert.Equal(0x00FF00, workspace.CanvasView.Options.WindowColors[GlobalSettings.ModelCrosshairs]);
            });
        }

        // The class handler of CadToolTips stops a tool tip as it is about to open; ToolTipEventArgs has no public constructor.
        private static ToolTipEventArgs Opening() =>
            (ToolTipEventArgs)
                Activator.CreateInstance(
                    typeof(ToolTipEventArgs),
                    BindingFlags.Instance | BindingFlags.NonPublic,
                    null,
                    new object[] { true },
                    null
                );

        private static bool IsStopped(FrameworkElement element)
        {
            ToolTipEventArgs args = Opening();
            args.RoutedEvent = ToolTipService.ToolTipOpeningEvent;
            args.Source = element;
            element.RaiseEvent(args);
            return args.Handled;
        }

        [Fact]
        public void WithToolTipsOff_NoToolTipOpens_AndWithThemOnItDoes()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                var button = new Button { Content = "Plot", ToolTip = "Plots the drawing" };
                CadToolTips.IsShown = true;
                Assert.False(IsStopped(button));

                CadToolTips.IsShown = false;
                Assert.True(IsStopped(button));
                Assert.True(IsStopped(new TextBlock { Text = "Grid", ToolTip = "Display grid" }));

                CadToolTips.IsShown = true;
                Assert.False(IsStopped(button));
            });
        }
    }
}
