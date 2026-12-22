using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The keyboard and the ribbon: a button or a toggle of the ribbon or the status bar never takes it (a click on ORTHO leaves
    /// Space to repeat the command) while the buttons of dialogs do, a click on a button of the ribbon sets the text typed in a
    /// box of the ribbon first, and a combo box of the ribbon gives the keyboard back to the canvas once its list closes or Esc
    /// is pressed, so that the letters typed next reach the command line and not the combo.
    /// </summary>
    public sealed class RibbonFocusTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [Fact]
        public void TheStylesOfTheRibbonAndTheStatusBar_AreNotFocusable_SoAClickLeavesSpaceToTheCanvas()
        {
            OnSta(() =>
            {
                ResourceDictionary theme = Theme();
                Assert.False(new ToggleButton { Style = (Style)theme["GhStatusToggle"] }.Focusable);
                Assert.False(new ToggleButton { Style = (Style)theme["GhRibbonTab"] }.Focusable);

                var workspace = new CadWorkspace();

                foreach (string key in new[] { "BigButton", "SmallButton", "TileButton", "SplitArrow", "BigSplitTop" })
                {
                    Assert.False(new Button { Style = (Style)workspace.FindResource(key) }.Focusable, key);
                }

                foreach (string key in new[] { "SmallToggle", "BigToggle", "TileToggle", "GhStatusIconToggle" })
                {
                    Assert.False(new ToggleButton { Style = (Style)workspace.FindResource(key) }.Focusable, key);
                }
            });
        }

        [Fact]
        public void TheButtonsOfDialogs_TakeTheKeyboardAsAButtonDoes_SoAClickOnOkSetsWhatWasTyped()
        {
            OnSta(() =>
            {
                ResourceDictionary theme = Theme();

                foreach (
                    string key in new[]
                    {
                        "GhFlatButton",
                        "GhDialogButton",
                        "GhCloseButton",
                        "GhAccentButton",
                        "GhTitleCloseButton",
                    }
                )
                {
                    Assert.True(new Button { Style = (Style)theme[key] }.Focusable, key);
                }
            });
        }

        [Fact]
        public void ATextTypedInARibbonBox_IsSetByAClickOnAButtonOfTheRibbon_ThoughTheButtonTakesNoKeyboard()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    model.NewDrawing();
                    model.Execute("RECTANG");
                    model.Execute("0,0");
                    model.Execute("100,60");
                    model.Execute("HATCH");
                    model.Execute("50,30");
                    Settle(workspace);
                    Assert.Same(model.HatchCreationTab, model.SelectedTab);

                    HatchRibbon ribbon = Descendants(workspace).OfType<HatchRibbon>().Single();
                    TextBox angle = Descendants(ribbon)
                        .OfType<TextBox>()
                        .Single(b =>
                            ((string)b.ToolTip ?? string.Empty).StartsWith("The angle", StringComparison.Ordinal)
                        );
                    Button close = Descendants(ribbon)
                        .OfType<Button>()
                        .Single(b => ReferenceEquals(b.Command, model.HatchTab.CloseCommand));
                    Assert.False(close.Focusable);

                    Keyboard.Focus(angle);
                    Assert.Same(angle, Keyboard.FocusedElement);
                    angle.Text = "45";
                    Click(close);

                    Assert.False(model.Session.IsRunning);
                    DxfHatch made = Assert.Single(model.Document.ModelSpace.Block.OfType<DxfHatch>());
                    Assert.Equal(45.0, made.PatternAngle * 180.0 / Math.PI, 9);
                }
            });
        }

        [Fact]
        public void AClickInsideTheFocusedBox_LeavesWhatWasTypedUntilTheBoxIsLeft()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    model.NewDrawing();
                    model.Execute("RECTANG");
                    model.Execute("0,0");
                    model.Execute("100,60");
                    model.Document.HatchSettings.Scale = 5.0;
                    model.Execute("HATCH");
                    Settle(workspace);
                    HatchRibbon ribbon = Descendants(workspace).OfType<HatchRibbon>().Single();
                    TextBox scale = BoxWithTip(ribbon, "2 draws");

                    // The "1" on its way to "10": a click for the caret in the box does not take it.
                    Keyboard.Focus(scale);
                    scale.Text = "1";
                    MouseDown(scale);
                    Assert.Equal(5.0, model.Document.HatchSettings.Scale, 9);

                    // A click on a button does.
                    Click(
                        Descendants(ribbon)
                            .OfType<Button>()
                            .Single(b => ReferenceEquals(b.Command, model.HatchTab.CloseCommand))
                    );
                    Assert.Equal(1.0, model.Document.HatchSettings.Scale, 9);
                }
            });
        }

        [Fact]
        public void AClickOnTheWordsOfALabel_SetsWhatWasTyped_AndThrowsNothing()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    model.NewDrawing();
                    model.Execute("RECTANG");
                    model.Execute("0,0");
                    model.Execute("100,60");
                    model.Document.HatchSettings.Scale = 5.0;
                    model.Execute("HATCH");
                    Settle(workspace);
                    HatchRibbon ribbon = Descendants(workspace).OfType<HatchRibbon>().Single();
                    TextBox scale = BoxWithTip(ribbon, "2 draws");

                    // Over the words of a label WPF reports the Run under the mouse, which is not a Visual.
                    var words = new System.Windows.Documents.Run("Text");
                    Descendants(ribbon).OfType<TextBlock>().First().Inlines.Add(words);
                    Keyboard.Focus(scale);
                    scale.Text = "1";
                    words.RaiseEvent(
                        new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                        {
                            RoutedEvent = Mouse.PreviewMouseDownEvent,
                            Source = words,
                        }
                    );

                    Assert.Equal(1.0, model.Document.HatchSettings.Scale, 9);
                }
            });
        }

        [Fact]
        public void AClickOnAButtonWithNothingTyped_WritesNoUndoStepOfTheHatchEditor()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();
                using (HwndSource source = Host(workspace))
                {
                    model.NewDrawing();
                    model.Execute("RECTANG");
                    model.Execute("0,0");
                    model.Execute("100,60");
                    model.Execute("HATCH");
                    model.Execute("50,30");
                    model.Execute(string.Empty);
                    DxfHatch hatch = Assert.Single(model.Document.ModelSpace.Block.OfType<DxfHatch>());
                    model.Document.Selection.Set(new[] { hatch.Handle });
                    Settle(workspace);
                    Assert.Same(model.HatchEditorTab, model.SelectedTab);

                    HatchRibbon ribbon = Descendants(workspace).OfType<HatchRibbon>().Single();
                    TextBox angle = BoxWithTip(ribbon, "The angle");
                    Button close = Descendants(ribbon)
                        .OfType<Button>()
                        .Single(b => ReferenceEquals(b.Command, model.HatchTab.CloseCommand));
                    object before = model.Document.NextUndo;

                    Keyboard.Focus(angle);
                    Click(close);

                    Assert.Same(before, model.Document.NextUndo);
                }
            });
        }

        [Fact]
        public void TheSelectColorButtonOfTheHomeTab_IsNotFocusable()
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
                    Button color = Descendants(workspace)
                        .OfType<Button>()
                        .First(b => AutomationProperties.GetName(b) == "Select Color");
                    Assert.False(color.Focusable);
                }
            });
        }

        [Fact]
        public void TheBlockTilesOfTheInsertGallery_AreNotFocusable()
        {
            OnSta(() =>
            {
                var workspace = new CadWorkspace();
                var content = (DataTemplate)workspace.FindResource("InsertGalleryContent");
                ItemsControl gallery = Logical((DependencyObject)content.LoadContent()).OfType<ItemsControl>().First();
                var tile = (Button)gallery.ItemTemplate.LoadContent();
                Assert.False(tile.Focusable);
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

                    // The combo has the keyboard and its list is open; a click on the command line closes the list (the combo says so a
                    // moment later) and takes the keyboard: the canvas takes nothing from it.
                    Keyboard.Focus(layerBox);
                    layerBox.IsDropDownOpen = true;
                    Settle(workspace);
                    layerBox.IsDropDownOpen = false;
                    Keyboard.Focus(commandBox);
                    Assert.Same(commandBox, Keyboard.FocusedElement);

                    workspace.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
                    Settle(workspace);
                    Assert.Same(commandBox, Keyboard.FocusedElement);
                }
            });
        }

        private static ResourceDictionary Theme() =>
            (ResourceDictionary)
                Application.LoadComponent(new Uri("/OpenCAD2D.Wpf;component/Themes/Dark.xaml", UriKind.Relative));

        /// <summary>The press of the left mouse button on an element: the preview of it, which a ribbon watches (the left-button preview follows it).</summary>
        private static void MouseDown(UIElement element) =>
            element.RaiseEvent(
                new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                {
                    RoutedEvent = Mouse.PreviewMouseDownEvent,
                    Source = element,
                }
            );

        /// <summary>A click of the left mouse button on a button: the press, then the command.</summary>
        private static void Click(Button button)
        {
            MouseDown(button);
            button.Command.Execute(button.CommandParameter);
        }

        private static TextBox BoxWithTip(DependencyObject root, string tipStart) =>
            Descendants(root)
                .OfType<TextBox>()
                .Single(b => ((string)b.ToolTip ?? string.Empty).StartsWith(tipStart, StringComparison.Ordinal));

        private static IEnumerable<DependencyObject> Logical(DependencyObject root)
        {
            foreach (object child in LogicalTreeHelper.GetChildren(root))
            {
                if (child is DependencyObject node)
                {
                    yield return node;

                    foreach (DependencyObject inner in Logical(node))
                    {
                        yield return inner;
                    }
                }
            }
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                yield return child;

                foreach (DependencyObject inner in Descendants(child))
                {
                    yield return inner;
                }
            }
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
            var thread = WpfTestSync.NewThread(() =>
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
