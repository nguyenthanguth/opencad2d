using System;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The buttons of the window never take the keyboard, as AutoCAD 2021's: a click on Save and then Space repeats the last
    /// command, and saves nothing again.
    /// </summary>
    public class WorkspaceButtonFocusTests
    {
        [Fact]
        public void NoButtonOfTheWindow_TakesTheKeyboard()
        {
            using (var folder = new TestFolder())
            {
                string file = folder.Write("room.dxf", TestFiles.Room(out _, out _));

                PythonWindowKit.OnWindowThread(() =>
                {
                    _ = PackUriHelper.UriSchemePack;
                    var model = new MainViewModel();
                    Assert.True(model.Open(file));
                    var workspace = new CadWorkspace { DataContext = model };
                    LetGoOfTheWindow(model);

                    using (
                        var source = new HwndSource(
                            new HwndSourceParameters("WorkspaceButtonFocusTests")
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
                        ButtonBase[] buttons = Descendants(workspace)
                            .OfType<ButtonBase>()
                            .Where(b => b.IsVisible)
                            .ToArray();

                        // The title bar, the Drawings list, the head of Properties and the layout tabs are among them.
                        Assert.Contains(buttons, b => b.Name == "NewLayoutButton");
                        Assert.Empty(
                            buttons
                                .Where(b => b.Focusable)
                                .Select(b => b.GetType().Name + " " + b.Name + " " + b.ToolTip)
                        );
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }
    }
}
