using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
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
    /// The keyboard after a drawing is made, opened or switched to: it goes to the canvas, so that a command typed reaches the
    /// command line as in AutoCAD, with no click first. The workspace is hosted in a window of messages that is never shown.
    /// </summary>
    public sealed class CanvasFocusTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void TheFirstNewDrawing_GivesTheKeyboardToTheCanvas_SoTypedKeysReachTheCommandLine()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    Assert.False(model.HasDocument);
                    Assert.NotSame(workspace.DrawingCanvas, Keyboard.FocusedElement);

                    model.NewDrawing();
                    Settle(workspace);

                    Assert.Same(workspace.DrawingCanvas, Keyboard.FocusedElement);
                    Type(workspace, "L");
                    Assert.Equal("L", model.CommandText);
                }
            });
        }

        [Fact]
        public void ADrawingOpenedFromAFile_GivesTheKeyboardToTheCanvas()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    Assert.True(model.Open(_folder.Write("room.dxf", TestFiles.Room(out _, out _))));
                    Settle(workspace);

                    Assert.Same(workspace.DrawingCanvas, Keyboard.FocusedElement);
                }
            });
        }

        [Fact]
        public void SwitchingToAnotherDrawing_TakesTheKeyboardBackFromTheDrawingsList()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    Assert.True(model.Open(_folder.Write("first.dxf", TestFiles.Room(out _, out _))));
                    Assert.True(model.Open(_folder.Write("second.dxf", TestFiles.Room(out _, out _))));
                    Settle(workspace);
                    FileRowViewModel first = model.FileRows.First(r => r.Path != null && r.Path.EndsWith("first.dxf"));
                    Keyboard.Focus((IInputElement)workspace.FindName("FileList"));
                    Assert.NotSame(workspace.DrawingCanvas, Keyboard.FocusedElement);

                    model.Activate(first);
                    Settle(workspace);

                    Assert.Same(workspace.DrawingCanvas, Keyboard.FocusedElement);
                }
            });
        }

        [Fact]
        public void ADrawingMadeWhileTheCommandLineHoldsTheKeyboard_LeavesItThere()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    var commandBox = (TextBox)workspace.FindName("CommandBox");
                    Keyboard.Focus(commandBox);
                    Assert.Same(commandBox, Keyboard.FocusedElement);

                    model.NewDrawing();
                    Settle(workspace);

                    Assert.Same(commandBox, Keyboard.FocusedElement);
                }
            });
        }

        [Fact]
        public void WithNothingHoldingTheKeyboard_TheCanvasTakesItWhatEverTheReason()
        {
            OnSta(() =>
            {
                Assert.True(CadWorkspace.CanvasTakesKeyboard(null, false));
                Assert.True(CadWorkspace.CanvasTakesKeyboard(null, true));
                Assert.True(CadWorkspace.CanvasTakesKeyboard(new Window(), false));
            });
        }

        [Fact]
        public void AfterADrawingIsShown_TheCanvasTakesTheKeyboardFromAButtonOrAList_ButNotFromABoxTypedIn()
        {
            OnSta(() =>
            {
                Assert.True(CadWorkspace.CanvasTakesKeyboard(new Button(), true));
                Assert.True(CadWorkspace.CanvasTakesKeyboard(new ItemsControl(), true));
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new TextBox(), true));
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new RichTextBox(), true));
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new ComboBox(), true));
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new PasswordBox(), true));
            });
        }

        [Fact]
        public void WhenTheWindowIsOnlyActivatedAgain_TheCanvasLeavesWhatTheUserWasAt()
        {
            OnSta(() =>
            {
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new Button(), false));
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new ItemsControl(), false));
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new TextBox(), false));
            });
        }

        [Fact]
        public void WhenTheApplicationMenuCloses_TheCanvasHasTheKeyboardAgain_NotTheMenu()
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
                    var commandBox = (TextBox)workspace.FindName("CommandBox");
                    var popup = (Popup)workspace.FindName("AppMenuPopup");

                    // The menu had the keyboard in its search box; closed, the popup gives it up and nothing holds it. A popup
                    // opens a window of its own, so its Closed event is raised by hand, which runs the handler the XAML names.
                    Keyboard.ClearFocus();
                    Assert.Null(Keyboard.FocusedElement);
                    typeof(Popup)
                        .GetMethod("OnClosed", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(popup, new object[] { EventArgs.Empty });
                    Settle(workspace);

                    Assert.Same(workspace.DrawingCanvas, Keyboard.FocusedElement);
                    Assert.NotSame(commandBox, Keyboard.FocusedElement);
                }
            });
        }

        [Fact]
        public void WhenTheApplicationMenuCloses_ABoxTheUserTypesInKeepsTheKeyboard()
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
                    var commandBox = (TextBox)workspace.FindName("CommandBox");
                    var popup = (Popup)workspace.FindName("AppMenuPopup");
                    Keyboard.Focus(commandBox);

                    typeof(Popup)
                        .GetMethod("OnClosed", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(popup, new object[] { EventArgs.Empty });
                    Settle(workspace);

                    Assert.Same(commandBox, Keyboard.FocusedElement);
                }
            });
        }

        [Fact]
        public void AnElementInsideTheApplicationMenu_HoldsNothing_OnceTheMenuIsClosed()
        {
            OnSta(() =>
            {
                var search = new TextBox();
                var menu = new StackPanel { Children = { new Border { Child = search } } };
                var elsewhere = new TextBox();

                // Closed: the search box the popup has not let go of is not holding the keyboard, so the canvas takes it.
                Assert.Null(CadWorkspace.HeldOutsideClosedMenu(search, menu, false));
                Assert.True(
                    CadWorkspace.CanvasTakesKeyboard(CadWorkspace.HeldOutsideClosedMenu(search, menu, false), false)
                );

                // Open, the menu keeps it; and a box outside the menu, or nothing, is as it was.
                Assert.Same(search, CadWorkspace.HeldOutsideClosedMenu(search, menu, true));
                Assert.Same(elsewhere, CadWorkspace.HeldOutsideClosedMenu(elsewhere, menu, false));
                Assert.Null(CadWorkspace.HeldOutsideClosedMenu(null, menu, false));
                Assert.False(
                    CadWorkspace.CanvasTakesKeyboard(CadWorkspace.HeldOutsideClosedMenu(elsewhere, menu, false), false)
                );
            });
        }

        private MainViewModel Model() =>
            new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };

        /// <summary>Types a letter as the keyboard would, to the element that holds it.</summary>
        private static void Type(CadWorkspace workspace, string text)
        {
            var typed = new TextCompositionEventArgs(
                Keyboard.PrimaryDevice,
                new TextComposition(InputManager.Current, workspace.DrawingCanvas, text)
            )
            {
                RoutedEvent = UIElement.PreviewTextInputEvent,
            };
            ((UIElement)Keyboard.FocusedElement).RaiseEvent(typed);
        }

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
                new HwndSourceParameters("CanvasFocusTests")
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
