using System;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using GeometryHelper.Dxf;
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
        public void APressOnAButton_WhileALayoutTabIsRenamed_SetsTheName()
        {
            OnWorkspace(
                (model, workspace) =>
                {
                    SpaceTabViewModel tab = model.SpaceTabs.First(t => !t.IsModel);
                    Assert.True(model.BeginRenameTab(tab));
                    Pump(workspace);
                    TextBox box = Descendants(workspace)
                        .OfType<TextBox>()
                        .Single(b => ReferenceEquals(b.DataContext, tab) && b.IsVisible);
                    box.Focus();
                    Assert.Same(box, Keyboard.FocusedElement);
                    box.Text = "Plan";

                    PressOn((ButtonBase)workspace.FindName("NewLayoutButton"));

                    Assert.Contains(model.SpaceTabs, t => t.Name == "Plan");
                    Assert.NotSame(box, Keyboard.FocusedElement);
                }
            );
        }

        [Fact]
        public void APressOnAButton_WhileAValueOfPropertiesIsTyped_SetsIt()
        {
            OnWorkspace(
                (model, workspace) =>
                {
                    DxfCircle column = model.Document.Database.ModelSpace.OfType<DxfCircle>().First();
                    model.Document.Selection.Set(new[] { column.Handle });
                    Pump(workspace);
                    TextBox box = Descendants(workspace)
                        .OfType<TextBox>()
                        .Single(b =>
                            b.Name == "Editor" && b.DataContext is PropertyRowViewModel row && row.Label == "Radius"
                        );
                    box.Visibility = Visibility.Visible;
                    Pump(workspace);
                    box.Focus();
                    Assert.Same(box, Keyboard.FocusedElement);
                    box.Text = "175";

                    PressOn((ButtonBase)workspace.FindName("NewLayoutButton"));

                    Assert.Equal(175, column.Radius, 9);
                }
            );
        }

        // The press of the left button on an element, as the window sees it going down.
        private static void PressOn(UIElement element) =>
            element.RaiseEvent(
                new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                {
                    RoutedEvent = UIElement.PreviewMouseDownEvent,
                }
            );

        private static void OnWorkspace(Action<MainViewModel, CadWorkspace> test)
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
                        test(model, workspace);
                        workspace.DrawingCanvas.Dispose();
                    }
                });
            }
        }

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
