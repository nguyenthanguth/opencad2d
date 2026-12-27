using System;
using System.IO.Packaging;
using System.Linq;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The buttons of the docked Layer Properties Manager and of the start screen never take the keyboard either: a click and
    /// then Space repeats the last command.
    /// </summary>
    public class PanelButtonFocusTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void NoButtonOfThePanel_TakesTheKeyboard(bool drawing)
        {
            using (var folder = new TestFolder())
            {
                string file = folder.Write("room.dxf", TestFiles.Room(out _, out _));

                PythonWindowKit.OnWindowThread(() =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel
                    {
                        SettingsPath = System.IO.Path.Combine(folder.FullPath, "settings.json"),
                    };
                    model.ApplySettings(new GlobalSettings { LayerManagerOpen = true, LayerManagerDock = "Left" });
                    var workspace = new CadWorkspace { DataContext = model };
                    LetGoOfTheWindow(model);

                    if (drawing)
                    {
                        Assert.True(model.Open(file));
                        Assert.True(model.IsLayerManagerDocked);
                    }

                    using (
                        var source = new HwndSource(
                            new HwndSourceParameters("PanelButtonFocusTests")
                            {
                                ParentWindow = new IntPtr(-3),
                                WindowStyle = 0,
                                Width = 1600,
                                Height = 960,
                            }
                        )
                        {
                            RootVisual = workspace,
                        }
                    )
                    {
                        Layout(workspace, 1600);
                        Pump(workspace);
                        var root = drawing
                            ? (System.Windows.DependencyObject)workspace.FindName("LayerManagerDock")
                            : (System.Windows.DependencyObject)workspace.FindName("StartScreenScroll");
                        ButtonBase[] buttons = Descendants(root).OfType<ButtonBase>().Where(b => b.IsVisible).ToArray();

                        Assert.NotEmpty(buttons);

                        // The Start tab is gone through with Tab (design StartTab), so its buttons take the keyboard; a
                        // letter typed there still goes to the command line.
                        if (drawing)
                        {
                            Assert.Empty(
                                buttons
                                    .Where(b => b.Focusable)
                                    .Select(b => b.GetType().Name + " " + b.Name + " " + b.ToolTip)
                            );
                        }
                        else
                        {
                            Assert.All(buttons.OfType<System.Windows.Controls.Button>(), b => Assert.True(b.Focusable));
                        }
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }
    }
}
