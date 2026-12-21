using System;
using System.IO;
using System.IO.Packaging;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The keyboard and the ribbon: a flat button or a toggle of the ribbon or the status bar never takes it (a click on ORTHO
    /// leaves Space to repeat the command), and a combo box of the ribbon gives it back to the canvas once its list closes or
    /// Esc is pressed, so that the letters typed next reach the command line and not the combo.
    /// </summary>
    public sealed class RibbonFocusTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void AFlatButtonAndAStatusToggle_AreNotFocusable_SoAClickLeavesSpaceToTheCanvas()
        {
            OnSta(() =>
            {
                ResourceDictionary theme = (ResourceDictionary)
                    Application.LoadComponent(new Uri("/OpenCAD2D.Wpf;component/Themes/Dark.xaml", UriKind.Relative));

                Assert.False(new Button { Style = (Style)theme["GhFlatButton"] }.Focusable);
                Assert.False(new ToggleButton { Style = (Style)theme["GhStatusToggle"] }.Focusable);
                Assert.False(new ToggleButton { Style = (Style)theme["GhRibbonTab"] }.Focusable);
            });
        }

        [Fact]
        public void TheRibbonsBigAndSmallButtons_AreNotFocusable()
        {
            OnSta(() =>
            {
                var workspace = new CadWorkspace();
                Assert.False(new Button { Style = (Style)workspace.FindResource("BigButton") }.Focusable);
                Assert.False(new Button { Style = (Style)workspace.FindResource("SmallButton") }.Focusable);
                Assert.False(new ToggleButton { Style = (Style)workspace.FindResource("SmallToggle") }.Focusable);
            });
        }

        [Fact]
        public void AfterTheListOfARibbonComboCloses_TheKeyboardGoesBackToTheCanvas()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    model.NewDrawing();
                    Settle(workspace);
                    var layerBox = (ComboBox)workspace.FindName("LayerBox");

                    Keyboard.Focus(layerBox);
                    Assert.Same(layerBox, Keyboard.FocusedElement);

                    layerBox.IsDropDownOpen = true;
                    Settle(workspace);
                    layerBox.IsDropDownOpen = false;
                    Settle(workspace);

                    Assert.Same(workspace.DrawingCanvas, Keyboard.FocusedElement);
                }
            });
        }

        [Fact]
        public void EscInARibbonCombo_GivesTheKeyboardBackToTheCanvas()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    model.NewDrawing();
                    Settle(workspace);
                    var layerBox = (ComboBox)workspace.FindName("LayerBox");

                    Keyboard.Focus(layerBox);
                    Assert.Same(layerBox, Keyboard.FocusedElement);
                    Press(source, layerBox, Key.Escape);
                    Settle(workspace);

                    Assert.Same(workspace.DrawingCanvas, Keyboard.FocusedElement);
                }
            });
        }

        [Fact]
        public void AListClosedWhileTheKeyboardIsInTheCommandLine_LeavesTheCommandLineItsKeyboard()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    model.NewDrawing();
                    Settle(workspace);
                    var layerBox = (ComboBox)workspace.FindName("LayerBox");
                    var commandBox = (TextBox)workspace.FindName("CommandBox");

                    Keyboard.Focus(commandBox);
                    layerBox.IsDropDownOpen = true;
                    layerBox.IsDropDownOpen = false;

                    // As the list closed the keyboard was in the command line, so the canvas takes nothing from it.
                    Assert.Same(commandBox, Keyboard.FocusedElement);
                    Settle(workspace);
                    Assert.NotSame(workspace.DrawingCanvas, Keyboard.FocusedElement);
                }
            });
        }

        private static void Press(PresentationSource source, UIElement target, Key key)
        {
            var down = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
            };
            target.RaiseEvent(down);
        }

        private MainViewModel Model() =>
            new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };

        /// <summary>Lays the workspace out and runs what is waiting on the dispatcher, down to the idle priority.</summary>
        private static void Settle(CadWorkspace workspace)
        {
            workspace.UpdateLayout();
            workspace.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            workspace.UpdateLayout();
        }

        /// <summary>The workspace in a window of messages, never shown, which gives it a keyboard to hold focus.</summary>
        private static HwndSource Host(CadWorkspace workspace)
        {
            var source = new HwndSource(
                new HwndSourceParameters("RibbonFocusTests")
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
            var thread = new Thread(() =>
            {
                try
                {
                    // Registers the pack scheme, which the XAML of the controls is loaded through, with no Application running.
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
