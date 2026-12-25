using System;
using System.IO.Packaging;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The arrows pressed with the drawing holding the keyboard bring the lines typed before back into the command line, as
    /// AutoCAD 2021's do. The workspace is hosted in a window of messages that is never shown.
    /// </summary>
    public sealed class CanvasRecallTests
    {
        [Fact]
        public void UpOnTheCanvas_BringsTheLastCommandBack_AndUpAndDownWalkTheLines()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    model.NewDrawing();
                    Settle(workspace);

                    foreach (string line in new[] { "REGEN", "REDRAW" })
                    {
                        model.CommandText = line;
                        model.SubmitCommand();
                    }

                    Keyboard.Focus(workspace.DrawingCanvas);
                    Assert.Same(workspace.DrawingCanvas, Keyboard.FocusedElement);

                    Assert.True(Press(source, Key.Up));
                    Assert.Equal("REDRAW", model.CommandText);

                    // The command line then holds the keyboard, its caret at the end, and Up goes on back from there.
                    var box = (TextBox)workspace.FindName("CommandBox");
                    Assert.Same(box, Keyboard.FocusedElement);
                    Assert.Equal(box.Text.Length, box.CaretIndex);
                    Assert.True(Press(source, Key.Up));
                    Assert.Equal("REGEN", model.CommandText);

                    Keyboard.Focus(workspace.DrawingCanvas);
                    Assert.True(Press(source, Key.Down));
                    Assert.Equal("REDRAW", model.CommandText);
                }
            });
        }

        [Fact]
        public void UpOnTheCanvas_WithTheCommandLineHidden_KeepsTheKeyboardOnTheCanvas()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    model.NewDrawing();
                    Settle(workspace);
                    model.CommandText = "REGEN";
                    model.SubmitCommand();
                    model.IsCommandLineShown = false;
                    Settle(workspace);
                    Keyboard.Focus(workspace.DrawingCanvas);

                    Assert.True(Press(source, Key.Up));

                    Assert.Equal("REGEN", model.CommandText);
                    Assert.Same(workspace.DrawingCanvas, Keyboard.FocusedElement);
                }
            });
        }

        [Fact]
        public void UpOnTheCanvas_WhileGrreadReadsTheKeys_BringsNothing()
        {
            OnSta(() =>
            {
                var model = new MainViewModel();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    model.NewDrawing();
                    Settle(workspace);
                    model.CommandText = "(grread)";
                    model.SubmitCommand();
                    Assert.True(model.Session.Prompt.ReadsInput);
                    Keyboard.Focus(workspace.DrawingCanvas);

                    Press(source, Key.Up);

                    Assert.Equal(string.Empty, model.CommandText);
                }
            });
        }

        private static bool Press(PresentationSource source, Key key)
        {
            var focused = (UIElement)Keyboard.FocusedElement;
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
            };
            focused.RaiseEvent(args);
            return args.Handled;
        }

        private static void Settle(CadWorkspace workspace)
        {
            workspace.UpdateLayout();
            workspace.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            workspace.UpdateLayout();
        }

        private static HwndSource Host(CadWorkspace workspace)
        {
            var source = new HwndSource(
                new HwndSourceParameters("CanvasRecallTests")
                {
                    ParentWindow = new IntPtr(-3),
                    WindowStyle = 0,
                    Width = 1600,
                    Height = 960,
                }
            )
            {
                RootVisual = workspace,
            };
            workspace.Measure(new Size(1600, 960));
            workspace.Arrange(new Rect(0, 0, 1600, 960));
            workspace.UpdateLayout();
            return source;
        }

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(120)), "The test did not finish in 120 s.");
            Assert.Null(failure);
        }
    }
}
