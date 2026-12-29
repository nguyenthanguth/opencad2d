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

                    // The user clicked on the start screen, so the keyboard is in the workspace.
                    Keyboard.Focus((IInputElement)workspace.FindName("FileList"));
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
                    Keyboard.Focus((IInputElement)workspace.FindName("FileList"));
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
                var window = new Window();

                try
                {
                    Assert.True(CadWorkspace.CanvasTakesKeyboard(null, null, false));
                    Assert.True(CadWorkspace.CanvasTakesKeyboard(null, null, true));
                    Assert.True(CadWorkspace.CanvasTakesKeyboard(window, null, false));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void AfterADrawingIsShown_TheCanvasTakesTheKeyboardFromAButtonOrAList_ButNotFromABoxTypedIn()
        {
            OnSta(() =>
            {
                Assert.True(CadWorkspace.CanvasTakesKeyboard(new Button(), null, true));
                Assert.True(CadWorkspace.CanvasTakesKeyboard(new ItemsControl(), null, true));
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new TextBox(), null, true));
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new RichTextBox(), null, true));
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new ComboBox(), null, true));
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new PasswordBox(), null, true));
            });
        }

        [Fact]
        public void WhenTheWindowIsOnlyActivatedAgain_TheCanvasLeavesWhatTheUserWasAt()
        {
            OnSta(() =>
            {
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new Button(), null, false));
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new ItemsControl(), null, false));
                Assert.False(CadWorkspace.CanvasTakesKeyboard(new TextBox(), null, false));
            });
        }

        [Fact]
        public void WhenTheApplicationMenuCloses_InAHostWithNoWindow_NothingIsTaken()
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
                    var popup = (Popup)workspace.FindName("AppMenuPopup");

                    // A popup opens a window of its own, so its Closed event is raised by hand, which runs the handler the XAML
                    // names. With no window around the workspace only a drawing shown takes the keyboard, not a menu closed.
                    Keyboard.ClearFocus();
                    Assert.Null(Keyboard.FocusedElement);
                    typeof(Popup)
                        .GetMethod("OnClosed", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(popup, new object[] { EventArgs.Empty });
                    Settle(workspace);

                    Assert.Null(Keyboard.FocusedElement);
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
                    CadWorkspace.CanvasTakesKeyboard(
                        CadWorkspace.HeldOutsideClosedMenu(search, menu, false),
                        null,
                        false
                    )
                );

                // Open, the menu keeps it; and a box outside the menu, or nothing, is as it was.
                Assert.Same(search, CadWorkspace.HeldOutsideClosedMenu(search, menu, true));
                Assert.Same(elsewhere, CadWorkspace.HeldOutsideClosedMenu(elsewhere, menu, false));
                Assert.Null(CadWorkspace.HeldOutsideClosedMenu(null, menu, false));
                Assert.False(
                    CadWorkspace.CanvasTakesKeyboard(
                        CadWorkspace.HeldOutsideClosedMenu(elsewhere, menu, false),
                        null,
                        false
                    )
                );
            });
        }

        [Fact]
        public void ADrawingMadeWhileTheKeyboardIsAway_LeavesTheBoxTheFocusScopeRemembers_SoTheCommandLineIsNotRobbed()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };

                // A window is a focus scope: what held the keyboard is remembered while the keyboard is elsewhere.
                FocusManager.SetIsFocusScope(workspace, true);
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    var commandBox = (TextBox)workspace.FindName("CommandBox");
                    Keyboard.Focus(commandBox);

                    // The source lost the Win32 focus for a moment, as under load: the keyboard is nowhere, the scope remembers.
                    Keyboard.ClearFocus();
                    Assert.Null(Keyboard.FocusedElement);
                    Assert.Same(commandBox, FocusManager.GetFocusedElement(workspace));

                    model.NewDrawing();
                    Settle(workspace);

                    Assert.NotSame(workspace.DrawingCanvas, Keyboard.FocusedElement);
                }
            });
        }

        [Fact]
        public void AnAppHostedInAnotherProgram_IsNotGivenTheKeyboardByADrawingShown_WhenNothingOfTheWorkspaceHoldsIt()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                FocusManager.SetIsFocusScope(workspace, true);
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    // The keyboard is in the other program's own controls: no element of WPF holds it, none is remembered.
                    Assert.Null(Keyboard.FocusedElement);
                    Assert.Null(FocusManager.GetFocusedElement(workspace));

                    model.NewDrawing();
                    Settle(workspace);

                    Assert.Null(Keyboard.FocusedElement);
                }
            });
        }

        [Fact]
        public void AnAppHostedInAnotherProgram_TakesTheKeyboard_WhereItLeftTheWorkspaceForAMomentFromAList()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                FocusManager.SetIsFocusScope(workspace, true);
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    var list = (IInputElement)workspace.FindName("FileList");
                    Keyboard.Focus(list);
                    Keyboard.ClearFocus();
                    Assert.Null(Keyboard.FocusedElement);
                    Assert.Same(list, FocusManager.GetFocusedElement(workspace));

                    model.NewDrawing();
                    Settle(workspace);

                    Assert.Same(workspace.DrawingCanvas, Keyboard.FocusedElement);
                }
            });
        }

        [Fact]
        public void WithTheKeyboardAway_TheCanvasTakesItUnlessTheFocusScopeRemembersABoxTheUserTypesIn()
        {
            OnSta(() =>
            {
                var box = new TextBox();
                var combo = new ComboBox();
                var password = new PasswordBox();
                var panel = new StackPanel { Children = { box, combo, password } };
                using (
                    var source = new HwndSource(
                        new HwndSourceParameters("CanvasFocusTests")
                        {
                            ParentWindow = new IntPtr(-3),
                            WindowStyle = 0,
                            Width = 300,
                            Height = 300,
                        }
                    )
                    {
                        RootVisual = panel,
                    }
                )
                {
                    panel.Measure(new Size(300, 300));
                    panel.Arrange(new Rect(0, 0, 300, 300));
                    panel.UpdateLayout();
                    Assert.True(box.IsVisible);

                    var window = new Window();

                    try
                    {
                        Assert.True(CadWorkspace.CanvasTakesKeyboard(null, new Button(), false));
                        Assert.True(CadWorkspace.CanvasTakesKeyboard(null, new ItemsControl(), true));
                        Assert.False(CadWorkspace.CanvasTakesKeyboard(null, box, false));
                        Assert.False(CadWorkspace.CanvasTakesKeyboard(null, box, true));
                        Assert.False(CadWorkspace.CanvasTakesKeyboard(window, combo, false));
                        Assert.False(CadWorkspace.CanvasTakesKeyboard(null, password, false));
                        Assert.False(CadWorkspace.CanvasTakesKeyboard(new Button(), box, false));

                        // The same box, collapsed or disabled, cannot take the keyboard back: it keeps nothing.
                        box.Visibility = Visibility.Collapsed;
                        password.IsEnabled = false;
                        panel.UpdateLayout();
                        Assert.True(CadWorkspace.CanvasTakesKeyboard(window, box, true));
                        Assert.True(CadWorkspace.CanvasTakesKeyboard(null, password, false));
                    }
                    finally
                    {
                        window.Close();
                    }
                }
            });
        }

        [Fact]
        public void TheInPlaceTextEditor_IsABoxTheUserTypesIn_SoTheCanvasDoesNotTakeTheKeyboardFromIt()
        {
            OnSta(() =>
            {
                var editor = new CadMTextEditBox();
                var panel = new StackPanel { Children = { editor } };
                using (
                    var source = new HwndSource(
                        new HwndSourceParameters("CanvasFocusTests")
                        {
                            ParentWindow = new IntPtr(-3),
                            WindowStyle = 0,
                            Width = 300,
                            Height = 300,
                        }
                    )
                    {
                        RootVisual = panel,
                    }
                )
                {
                    panel.Measure(new Size(300, 300));
                    panel.Arrange(new Rect(0, 0, 300, 300));
                    panel.UpdateLayout();
                    Assert.True(editor.IsVisible);

                    // The keyboard is nowhere for a moment and the focus scope still remembers the editor.
                    var window = new Window();

                    try
                    {
                        Assert.False(CadWorkspace.CanvasTakesKeyboard(null, editor, false));
                        Assert.False(CadWorkspace.CanvasTakesKeyboard(window, editor, false));
                    }
                    finally
                    {
                        window.Close();
                    }

                    // A drawing shown while the editor holds the keyboard does not take it either.
                    Assert.False(CadWorkspace.CanvasTakesKeyboard(editor, editor, true));

                    // A closed (collapsed) editor cannot take the keyboard back, so it keeps nothing.
                    editor.Visibility = Visibility.Collapsed;
                    panel.UpdateLayout();
                    Assert.True(CadWorkspace.CanvasTakesKeyboard(null, editor, false));
                }
            });
        }

        [Fact]
        public void AWorkspaceWithNoWindow_MayTakeTheKeyboardOnlyForADrawingShown_AndOnlyFromWithinItself()
        {
            OnSta(() =>
            {
                var workspace = new StackPanel();
                var inside = new Button();
                workspace.Children.Add(inside);
                var outside = new Button();

                // The keyboard already in the workspace, or away with the scope remembering an element of it.
                Assert.True(CadWorkspace.MayTakeWithoutWindow(true, true, inside, null, workspace));
                Assert.True(CadWorkspace.MayTakeWithoutWindow(true, false, null, inside, workspace));

                // Not for a menu closed or a window activated, not with the keyboard nowhere and nothing remembered, not
                // with an element of another program's window remembered.
                Assert.False(CadWorkspace.MayTakeWithoutWindow(false, true, inside, null, workspace));
                Assert.False(CadWorkspace.MayTakeWithoutWindow(false, false, null, inside, workspace));
                Assert.False(CadWorkspace.MayTakeWithoutWindow(true, false, null, null, workspace));
                Assert.False(CadWorkspace.MayTakeWithoutWindow(true, false, null, outside, workspace));
                Assert.False(CadWorkspace.MayTakeWithoutWindow(true, false, outside, inside, workspace));
            });
        }

        [Fact]
        public void ADrawingMadeAfterTheCommandLineWasHiddenWhileItHeldTheKeyboard_GivesTheKeyboardToTheCanvas()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };

                // A window is a focus scope: it still remembers the command box once that is collapsed.
                FocusManager.SetIsFocusScope(workspace, true);
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    var commandBox = (TextBox)workspace.FindName("CommandBox");
                    Keyboard.Focus(commandBox);

                    // COMMANDLINEHIDE: the box is collapsed, the keyboard falls away, the scope keeps remembering the box.
                    model.IsCommandLineShown = false;
                    Settle(workspace);
                    Assert.False(commandBox.IsVisible);
                    Assert.Same(commandBox, FocusManager.GetFocusedElement(workspace));

                    // In a window the keyboard falls back to the Window; here to the workspace, which is cleared to the same: nowhere.
                    Keyboard.ClearFocus();
                    Assert.Null(Keyboard.FocusedElement);

                    model.NewDrawing();
                    Settle(workspace);

                    Assert.Same(workspace.DrawingCanvas, Keyboard.FocusedElement);
                }
            });
        }

        [Fact]
        public void ABoxTheFocusScopeRemembersButCannotTakeTheKeyboardBack_DoesNotKeepItFromTheCanvas()
        {
            OnSta(() =>
            {
                var collapsed = new TextBox { Visibility = Visibility.Collapsed };
                var disabled = new TextBox { IsEnabled = false };

                // Neither is in a window, so neither is visible: a box that is not shown or not enabled holds nothing.
                var window = new Window();

                try
                {
                    Assert.True(CadWorkspace.CanvasTakesKeyboard(window, collapsed, true));
                    Assert.True(CadWorkspace.CanvasTakesKeyboard(null, collapsed, false));
                    Assert.True(CadWorkspace.CanvasTakesKeyboard(null, disabled, true));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        [Fact]
        public void TheRealAppsStartState_ADrawingShownInAnActiveWindowWithNothingRemembered_TakesTheKeyboard()
        {
            OnSta(() =>
            {
                var workspace = new StackPanel();

                var window = new Window();

                try
                {
                    // Window present and active, the keyboard nowhere or on the Window, nothing remembered, a drawing shown.
                    Assert.True(CadWorkspace.ShouldTakeCanvas(true, true, true, false, null, null, workspace));
                    Assert.True(CadWorkspace.ShouldTakeCanvas(true, true, true, false, window, null, workspace));

                    // A collapsed command line remembered (COMMANDLINEHIDE) changes nothing.
                    var collapsed = new TextBox { Visibility = Visibility.Collapsed };
                    Assert.True(CadWorkspace.ShouldTakeCanvas(true, true, true, false, window, collapsed, workspace));
                    Assert.True(CadWorkspace.ShouldTakeCanvas(true, true, false, false, null, collapsed, workspace));

                    // A window not active, or a box visible and enabled in use, keeps it.
                    Assert.False(CadWorkspace.ShouldTakeCanvas(true, false, true, false, null, null, workspace));
                    Assert.False(CadWorkspace.ShouldTakeCanvas(true, true, true, true, new TextBox(), null, workspace));
                }
                finally
                {
                    window.Close();
                }
            });
        }

        private MainViewModel Model() =>
            new MainViewModel
            {
                IsFileListShown = true,
                SettingsPath = Path.Combine(_folder.FullPath, "settings.json"),
            };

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
