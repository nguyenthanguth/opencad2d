using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>A workspace 1400 by 900 that is never shown, with a drawing open and settings of its own.</summary>
    internal sealed class CommandLineHost : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();
        private HwndSource _source;

        public CommandLineHost(Action<GlobalSettings> settings = null, string json = null)
        {
            if (settings != null)
            {
                var kept = new GlobalSettings();
                settings(kept);
                kept.Save(SettingsFile);
            }
            else if (json != null)
            {
                File.WriteAllText(SettingsFile, json);
            }

            Model = new MainViewModel { SettingsPath = SettingsFile };
            Model.ApplySettings(GlobalSettings.Load(SettingsFile));
            Model.OpenDocument(
                CadDocument.From(TestFiles.Room(out _, out _), Path.Combine(_folder.FullPath, "plan.dxf"))
            );
            Workspace = new CadWorkspace
            {
                ShowPaletteWindow = w => new WindowInteropHelper(w).EnsureHandle(),
                DataContext = Model,
            };
            Lay();
        }

        public MainViewModel Model { get; }

        public CadWorkspace Workspace { get; }

        public double Width { get; set; } = 1400.0;

        public double Height { get; set; } = 900.0;

        public string SettingsFile => Path.Combine(_folder.FullPath, "settings.json");

        /// <summary>The settings in use written as the app writes them, and read back.</summary>
        public GlobalSettings Saved()
        {
            Model.Settings.Save(SettingsFile);
            return GlobalSettings.Load(SettingsFile);
        }

        public T Named<T>(string name)
            where T : class => (T)Workspace.FindName(name);

        public Grid Area => Named<Grid>("DrawingArea");

        public Grid Bar => Named<Grid>("CommandBar");

        public Border Panel => Named<Border>("CommandPanel");

        public Border Input => Named<Border>("CommandInput");

        public Border Lines => Named<Border>("CommandLines");

        public TextBlock LinesText => Named<TextBlock>("CommandLinesText");

        /// <summary>Where an element stands in the drawing area.</summary>
        public Rect In(FrameworkElement element) =>
            element
                .TransformToAncestor(Area)
                .TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

        public void Lay()
        {
            Workspace.Measure(new Size(Width, Height));
            Workspace.Arrange(new Rect(0, 0, Width, Height));
            Workspace.UpdateLayout();
            Pump();
            Workspace.UpdateLayout();
        }

        public static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        public void Run(string command)
        {
            Model.Execute(command);
            Lay();
        }

        /// <summary>The grip dragged from a point of the drawing area to another, Ctrl held or not.</summary>
        public void Drag(Point from, Point to, bool ctrl = false)
        {
            Workspace.BeginCommandLineDrag(from);
            Lay();
            Workspace.DragCommandLineTo(to, ctrl);
            Lay();
            Workspace.EndCommandLineDrag(to, ctrl, cancelled: false);
            Lay();
        }

        /// <summary>The bar floated 200 right and 300 down of the drawing area's corner.</summary>
        public void Float() => Drag(new Point(4, Area.ActualHeight - 20), new Point(200, 300));

        public bool Press(Key key)
        {
            if (_source == null)
            {
                _source = new HwndSource(new HwndSourceParameters("keys") { WindowStyle = unchecked((int)0x80000000) });
            }

            var args = new KeyEventArgs(Keyboard.PrimaryDevice, _source, 0, key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent,
            };
            Workspace.RaiseEvent(args);
            Lay();
            return args.Handled;
        }

        private HwndSource _window;

        /// <summary>Puts the workspace in a window never shown, so that a point of it can be hit.</summary>
        public void Source()
        {
            _window = new HwndSource(
                new HwndSourceParameters("command line")
                {
                    // A popup without WS_VISIBLE.
                    WindowStyle = unchecked((int)0x80000000),
                    Width = (int)Width,
                    Height = (int)Height,
                }
            )
            {
                RootVisual = Workspace,
            };
            Lay();
        }

        public void Dispose()
        {
            Workspace.DataContext = null;
            Workspace.DrawingCanvas.Dispose();
            _source?.Dispose();
            _window?.Dispose();
            _folder.Dispose();
        }

        public static void With(
            Action<CommandLineHost> test,
            Action<GlobalSettings> settings = null,
            string json = null
        ) =>
            TextWindowTextBoxTests.OnSta(() =>
            {
                using (var host = new CommandLineHost(settings, json))
                {
                    test(host);
                }
            });
    }

    /// <summary>
    /// The command line floats over the drawing and docks at the top or at the bottom, as AutoCAD 2021's (design
    /// CommandLineFloating). No window is shown.
    /// </summary>
    public sealed class CommandLineFloatingTests
    {
        private static readonly Action<GlobalSettings> Floating = s =>
            s.CommandLinePlace = new CadCommandLinePlace(CadCommandLinePlace.Float, 100, 60, 500);

        [Fact]
        public void A_command_line_never_dragged_is_as_before() =>
            CommandLineHost.With(host =>
            {
                Assert.Equal(93.0, host.Panel.ActualHeight);
                Assert.Equal(2, Grid.GetRow(host.Panel));
                Assert.Equal(new Thickness(0, 1, 0, 0), host.Panel.BorderThickness);

                var stack = (StackPanel)host.Panel.Child;
                Assert.Equal(
                    new object[] { host.Named<DockPanel>("HistoryRow"), host.Input },
                    stack.Children.Cast<object>()
                );
                Assert.Equal(new Thickness(8, 0, 8, 8), host.Input.Margin);
                Assert.Equal(new Thickness(8, 4, 8, 4), host.Input.Padding);
                Assert.Equal(32.0, host.Input.ActualHeight);
                Assert.Equal(Visibility.Visible, host.Named<Button>("HistoryCloseButton").Visibility);
                Assert.Equal(Visibility.Collapsed, host.Named<Canvas>("CommandFloatLayer").Visibility);

                // The grip stands in the margin left of the input, and takes no room.
                Assert.True(host.In(host.Named<Thumb>("CommandLineGrip")).Right <= host.In(host.Input).Left);

                // A click and a pointer moved 7 px are no drag: nothing is kept.
                host.Drag(new Point(4, 700), new Point(11, 693));
                Assert.Null(host.Model.Settings.CommandLinePlace);

                // The number of lines and the transparency are written as any setting is, the place only once dragged.
                string json = host.Model.Settings.ToJson();
                Assert.Contains("\"promptLines\": 3", json);
                Assert.Contains("\"transparency\": 15", json);
                Assert.DoesNotContain("\"dock\": \"", json);
            });

        [Fact]
        public void An_old_settings_file_reads_the_defaults() =>
            CommandLineHost.With(
                host =>
                {
                    Assert.Null(host.Model.Settings.CommandLinePlace);
                    Assert.Equal(3, host.Model.Settings.CommandPromptLines);
                    Assert.Equal(15, host.Model.Settings.CommandLineTransparency);
                    Assert.Equal(93.0, host.Panel.ActualHeight);
                },
                json: "{ \"input\": { \"historyLines\": 3 } }"
            );

        [Fact]
        public void The_grip_dragged_up_floats_the_same_boxes_and_keeps_the_place() =>
            CommandLineHost.With(host =>
            {
                TextBox box = host.Named<TextBox>("CommandBox");
                TextBox history = host.Named<TextBox>("HistoryBox");
                double canvas = host.Named<Grid>("ActiveTile").ActualHeight;

                host.Float();

                Assert.True(host.Workspace.IsCommandLineFloating);
                Assert.Same(box, host.Named<TextBox>("CommandBox"));
                Assert.Same(host.Input, host.Named<Decorator>("CommandBarSlot").Child);
                Assert.Same(history, host.Workspace.HistoryText);
                Assert.Equal(0.0, host.Panel.ActualHeight);
                Assert.Equal(canvas + 93.0, host.Named<Grid>("ActiveTile").ActualHeight);
                Rect bar = host.In(host.Bar);
                Assert.Equal(500.0, bar.Width);
                Assert.Equal(28.0, bar.Height);
                Assert.Equal(195.0, bar.Left);
                Assert.Equal(286.0, bar.Top, 3);

                GlobalSettings saved = host.Saved();
                Assert.Equal(CadCommandLinePlace.Float, saved.CommandLinePlace.Dock);
                Assert.Equal(195.0, saved.CommandLinePlace.Left);
                Assert.Equal(500.0, saved.CommandLinePlace.Width);

                // Dragged again, the bar goes with the pointer.
                host.Drag(new Point(200, 300), new Point(260, 340));
                Assert.Equal(255.0, host.In(host.Bar).Left, 3);
                Assert.Equal(326.0, host.In(host.Bar).Top, 3);
            });

        [Fact]
        public void The_place_kept_is_taken_at_the_next_start() =>
            CommandLineHost.With(
                host =>
                {
                    Rect bar = host.In(host.Bar);
                    Assert.Equal(100.0, bar.Left);
                    Assert.Equal(500.0, bar.Width);
                    Assert.Equal(60.0, host.Area.ActualHeight - bar.Bottom, 3);
                },
                Floating
            );

        [Fact]
        public void Within_40_of_an_edge_the_place_is_shown_and_it_docks_unless_Ctrl_is_held() =>
            CommandLineHost.With(
                host =>
                {
                    var hint = host.Named<Border>("CommandDockHint");
                    double height = host.Area.ActualHeight;
                    var from = new Point(105, height - 74);

                    host.Workspace.BeginCommandLineDrag(from);
                    host.Workspace.DragCommandLineTo(new Point(300, 41), false);
                    Assert.Equal(Visibility.Collapsed, hint.Visibility);
                    host.Workspace.DragCommandLineTo(new Point(300, 40), false);
                    Assert.Equal(Visibility.Visible, hint.Visibility);
                    Assert.Equal(VerticalAlignment.Top, hint.VerticalAlignment);
                    host.Workspace.DragCommandLineTo(new Point(300, height - 40), false);
                    Assert.Equal(VerticalAlignment.Bottom, hint.VerticalAlignment);
                    host.Workspace.DragCommandLineTo(new Point(300, height - 40), true);
                    Assert.Equal(Visibility.Collapsed, hint.Visibility);
                    host.Workspace.EndCommandLineDrag(new Point(300, height - 10), true, cancelled: false);
                    host.Lay();
                    Assert.True(host.Workspace.IsCommandLineFloating);

                    host.Drag(new Point(300, 300), new Point(300, height - 10));
                    Assert.Equal(CadCommandLinePlace.Bottom, host.Model.Settings.CommandLinePlace.Dock);
                    Assert.Equal(93.0, host.Panel.ActualHeight);
                    Assert.Same(host.Named<StackPanel>("CommandStack"), host.Input.Parent);
                    Assert.Equal(new Thickness(8, 0, 8, 8), host.Input.Margin);
                    Assert.Equal(Visibility.Visible, host.Named<Button>("HistoryCloseButton").Visibility);
                },
                Floating
            );

        [Fact]
        public void Docked_at_the_top_the_history_is_above_the_bar_and_its_lower_edge_drags() =>
            CommandLineHost.With(host =>
            {
                host.Drag(new Point(4, host.Area.ActualHeight - 20), new Point(400, 20));

                Assert.Equal(CadCommandLinePlace.Top, host.Model.Settings.CommandLinePlace.Dock);
                Assert.Equal(0.0, host.In(host.Panel).Top);
                Assert.Equal(host.In(host.Panel).Bottom, host.In(host.Named<Grid>("ActiveTile")).Top);
                Assert.True(host.In(host.Named<TextBox>("HistoryBox")).Bottom <= host.In(host.Bar).Top);
                Assert.Same(host.Input, host.Named<Decorator>("CommandBarSlot").Child);
                Assert.Equal(1.0, host.Bar.Opacity);
                Thumb grip = host.Named<Thumb>("HistoryGrip");
                Assert.Equal(host.In(host.Panel).Bottom, host.In(grip).Top + 3.0, 3);

                double line = host.Named<TextBox>("HistoryBox").ActualHeight / 3.0;
                host.Workspace.BeginHistoryDrag(100);
                host.Workspace.DragHistoryTo(100 + 2 * line);
                host.Workspace.EndHistoryDrag();
                host.Lay();
                Assert.Equal(5, host.Workspace.HistoryLinesShown);
                Assert.Equal(5, host.Model.Settings.CommandLineHistoryLines);
            });

        [Fact]
        public void The_bar_stays_inside_the_drawing_and_is_never_narrower_than_260() =>
            CommandLineHost.With(
                host =>
                {
                    host.Width = 900;
                    host.Height = 500;
                    host.Lay();
                    Rect bar = host.In(host.Bar);
                    Assert.True(bar.Right <= host.Area.ActualWidth + 0.01, bar.ToString());
                    Assert.True(bar.Top >= -0.01, bar.ToString());
                    Assert.True(bar.Width >= 260.0);

                    // The place kept is not changed by a window made small.
                    Assert.Equal(900.0, host.Model.Settings.CommandLinePlace.Left);
                    host.Width = 1400;
                    host.Height = 900;
                    host.Lay();

                    // The right edge dragged.
                    host.Workspace.BeginCommandBarEdge(500);
                    host.Workspace.DragCommandBarEdge(0);
                    host.Lay();
                    host.Workspace.EndCommandBarEdge(cancelled: false);
                    host.Lay();
                    Assert.Equal(260.0, host.In(host.Bar).Width);
                    Assert.Equal(260.0, host.Model.Settings.CommandLinePlace.Width);
                },
                s => s.CommandLinePlace = new CadCommandLinePlace(CadCommandLinePlace.Float, 900, 2000, 500)
            );

        [Fact]
        public void The_last_lines_stand_above_the_bar_and_go_after_their_time() =>
            CommandLineHost.With(
                host =>
                {
                    Assert.Equal(TimeSpan.FromSeconds(3), host.Workspace.PromptLinesTime);
                    host.Run("LINE");
                    host.Run("0,0");

                    Assert.Equal(Visibility.Visible, host.Lines.Visibility);
                    Assert.Equal(
                        string.Join(Environment.NewLine, host.Model.History.Skip(host.Model.History.Count - 3)),
                        host.LinesText.Text
                    );
                    Assert.Equal(host.In(host.Bar).Top, host.In(host.Lines).Bottom, 3);
                    Assert.False(host.Lines.IsHitTestVisible);

                    host.Workspace.PromptLinesTime = TimeSpan.FromMilliseconds(30);
                    host.Run("100,0");
                    var frame = new DispatcherFrame();
                    var stop = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                    stop.Tick += (s, e) => frame.Continue = false;
                    stop.Start();
                    Dispatcher.PushFrame(frame);
                    stop.Stop();
                    Assert.Equal(Visibility.Collapsed, host.Lines.Visibility);
                },
                Floating
            );

        [Fact]
        public void A_click_in_the_drawing_takes_the_last_lines_away_and_CLIPROMPTLINES_counts_them() =>
            CommandLineHost.With(
                host =>
                {
                    host.Run("CLIPROMPTLINES");
                    Assert.Equal("Enter new value for CLIPROMPTLINES <3>:", host.Model.Prompt);
                    host.Run("51");
                    Assert.Equal(3, host.Model.Settings.CommandPromptLines);
                    host.Run("1");
                    Assert.Equal(1, host.Model.Settings.CommandPromptLines);
                    host.Run("LINE");
                    Assert.Equal(host.Model.History.Last(), host.LinesText.Text);

                    host.Workspace.DrawingCanvas.RaiseEvent(
                        new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                        {
                            RoutedEvent = Mouse.PreviewMouseDownEvent,
                        }
                    );
                    Assert.Equal(Visibility.Collapsed, host.Lines.Visibility);

                    host.Model.Escape();
                    host.Run("CLIPROMPTLINES");
                    host.Run("0");
                    host.Run("LINE");
                    Assert.Equal(Visibility.Collapsed, host.Lines.Visibility);
                },
                Floating
            );

        [Fact]
        public void F2_opens_the_history_up_to_half_the_drawing_and_F2_Esc_or_the_arrow_closes_it() =>
            CommandLineHost.With(
                host =>
                {
                    for (int i = 0; i < 60; i++)
                    {
                        host.Model.Execute("REGEN");
                    }

                    host.Lay();
                    var panel = host.Named<Border>("CommandHistoryPanel");
                    TextBox history = host.Workspace.HistoryText;

                    Assert.True(host.Press(Key.F2));
                    Assert.True(host.Workspace.IsCommandHistoryOpen);
                    Assert.Same(panel, host.Named<DockPanel>("HistoryRow").Parent);
                    Assert.Equal(Visibility.Visible, panel.Visibility);
                    Assert.Equal(host.In(host.Bar).Top, host.In(panel).Bottom, 3);
                    Assert.InRange(host.In(panel).Height, host.Area.ActualHeight * 0.4, host.Area.ActualHeight * 0.5);
                    Assert.Equal(Visibility.Collapsed, host.Lines.Visibility);
                    Assert.Equal(Visibility.Collapsed, host.Named<Button>("HistoryCloseButton").Visibility);
                    Assert.Contains("REGEN", history.Text);

                    Assert.True(host.Press(Key.F2));
                    Assert.False(host.Workspace.IsCommandHistoryOpen);
                    Assert.Equal(Visibility.Collapsed, panel.Visibility);

                    host.Press(Key.F2);
                    host.Run("LINE");
                    Assert.True(host.Press(Key.Escape));
                    Assert.False(host.Workspace.IsCommandHistoryOpen);
                    Assert.True(host.Model.IsCommandRunning);

                    var arrow = host.Named<Button>("CommandBarHistory");
                    arrow.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Assert.True(host.Workspace.IsCommandHistoryOpen);
                    arrow.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Assert.False(host.Workspace.IsCommandHistoryOpen);
                },
                Floating
            );

        [Fact]
        public void Near_the_top_edge_the_history_opens_below_the_bar() =>
            CommandLineHost.With(
                host =>
                {
                    host.Press(Key.F2);
                    var panel = host.Named<Border>("CommandHistoryPanel");
                    Assert.Equal(host.In(host.Bar).Bottom, host.In(panel).Top, 3);
                },
                s => s.CommandLinePlace = new CadCommandLinePlace(CadCommandLinePlace.Float, 100, 2000, 500)
            );

        [Fact]
        public void At_rest_the_bar_is_see_through_by_the_transparency_chosen() =>
            CommandLineHost.With(
                host =>
                {
                    Assert.Equal(0.85, host.Bar.Opacity, 3);
                    int asked = -1;
                    host.Model.AskCommandLineTransparency = now =>
                    {
                        asked = now;
                        return 40;
                    };
                    host.Model.CommandLineBarMenu().Single(i => i.Header == "Transparency…").Command.Execute(null);
                    Assert.Equal(15, asked);
                    Assert.Equal(0.6, host.Bar.Opacity, 3);
                    Assert.Equal(40, host.Saved().CommandLineTransparency);
                },
                Floating
            );

        [Fact]
        public void The_menu_of_the_bar_docks_asks_the_lines_and_opens_Input_Settings() =>
            CommandLineHost.With(
                host =>
                {
                    CadMenuItemViewModel Item(string header) =>
                        host.Model.CommandLineBarMenu().Single(i => i.Header == header);

                    Assert.Equal(
                        new[]
                        {
                            "Input Settings",
                            "Lines of Prompt History…",
                            "Dock at Top",
                            "Dock at Bottom",
                            "Transparency…",
                            "Options…",
                        },
                        host.Model.CommandLineBarMenu().Select(i => i.Header)
                    );
                    Assert.Contains(Item("Input Settings").Items, i => i.Header == "AutoComplete");

                    Item("Lines of Prompt History…").Command.Execute(null);
                    Assert.Equal("Enter new value for CLIPROMPTLINES <3>:", host.Model.Prompt);
                    host.Model.Escape();

                    Item("Dock at Top").Command.Execute(null);
                    host.Lay();
                    Assert.Equal(0.0, host.In(host.Panel).Top);
                    Item("Dock at Bottom").Command.Execute(null);
                    host.Lay();
                    Assert.Equal(93.0, host.Panel.ActualHeight);
                    Assert.Equal(100.0, host.Model.Settings.CommandLinePlace.Left);
                },
                Floating
            );

        [Fact]
        public void The_pointer_over_the_bar_is_no_click_in_the_drawing_and_beside_it_is() =>
            CommandLineHost.With(
                host =>
                {
                    host.Source();
                    Assert.Contains("TextBox", Hit(host, Middle(host.In(host.Named<TextBox>("CommandBox")))));
                    Rect bar = host.In(host.Bar);
                    Assert.Equal("canvas", Hit(host, new Point(bar.Right + 20, bar.Top + 10)));
                    Assert.Equal("canvas", Hit(host, new Point(bar.Left + 20, bar.Top - 20)));

                    // Dynamic input and the in-place editors are above the command line.
                    var layer = host.Named<Canvas>("CommandFloatLayer");
                    Assert.True(Panel.GetZIndex(host.Named<Canvas>("DynamicInputLayer")) > Panel.GetZIndex(layer));
                    Assert.True(Panel.GetZIndex(host.Named<Canvas>("InPlaceLayer")) > Panel.GetZIndex(layer));
                },
                Floating
            );

        [Fact]
        public void The_right_edge_dragged_with_the_layout_between_its_moves_keeps_its_width() =>
            CommandLineHost.With(
                host =>
                {
                    host.Workspace.BeginCommandBarEdge(600);

                    foreach (double x in new[] { 620.0, 660, 700 })
                    {
                        host.Workspace.DragCommandBarEdge(x);
                        host.Lay();
                        Assert.Equal(500.0 + x - 600.0, host.In(host.Bar).Width);
                    }

                    host.Workspace.EndCommandBarEdge(cancelled: false);
                    host.Lay();
                    Assert.Equal(600.0, host.In(host.Bar).Width);
                    Assert.Equal(600.0, host.Model.Settings.CommandLinePlace.Width);
                },
                Floating
            );

        [Fact]
        public void A_line_written_while_the_bar_is_dragged_does_not_throw_the_drag_away() =>
            CommandLineHost.With(
                host =>
                {
                    host.Workspace.BeginCommandLineDrag(host.In(host.Bar).TopLeft);
                    host.Workspace.DragCommandLineTo(new Point(300, 200), false);
                    host.Lay();
                    Rect dragged = host.In(host.Bar);
                    Assert.Equal(300.0, dragged.Left, 3);

                    host.Run("REGEN");
                    Assert.Equal(dragged, host.In(host.Bar));
                    Assert.Equal(dragged.Top, host.In(host.Lines).Bottom, 3);
                    Assert.Equal(dragged.Left, host.In(host.Lines).Left, 3);

                    host.Workspace.EndCommandLineDrag(new Point(300, 200), false, cancelled: false);
                    host.Lay();
                    Assert.Equal(dragged, host.In(host.Bar));
                    Assert.Equal(300.0, host.Model.Settings.CommandLinePlace.Left);
                },
                Floating
            );

        private static void Inside(CommandLineHost host, FrameworkElement element)
        {
            Rect at = host.In(element);
            Assert.True(at.Top >= -0.01 && at.Bottom <= host.Area.ActualHeight + 0.01, at.ToString());
        }

        [Fact]
        public void Fifty_prompt_lines_in_a_low_window_stay_inside_and_end_with_the_last_line() =>
            CommandLineHost.With(
                host =>
                {
                    host.Height = 600;
                    host.Lay();

                    for (int i = 0; i < 60; i++)
                    {
                        host.Model.Execute("REGEN");
                    }

                    host.Model.Execute("ID");
                    host.Lay();
                    Inside(host, host.Lines);
                    Assert.Equal(host.In(host.Bar).Top, host.In(host.Lines).Bottom, 3);
                    Assert.True(host.In(host.Lines).Height > host.In(host.Bar).Top - 20.0);
                    Assert.EndsWith(host.Model.History.Last(), host.LinesText.Text);

                    // The end of the text is what is in view.
                    Assert.Equal(host.In(host.Lines).Bottom - 3.0, host.In(host.LinesText).Bottom, 3);
                },
                s =>
                {
                    Floating(s);
                    s.CommandPromptLines = 50;
                }
            );

        [Fact]
        public void The_history_of_a_bar_in_the_middle_stays_inside_the_drawing() =>
            CommandLineHost.With(
                host =>
                {
                    for (int i = 0; i < 60; i++)
                    {
                        host.Model.Execute("REGEN");
                    }

                    host.Lay();
                    host.Press(Key.F2);
                    var panel = host.Named<Border>("CommandHistoryPanel");
                    Inside(host, panel);

                    // Against the bar, fewer lines than half the drawing would give, and the end of them shown.
                    Rect bar = host.In(host.Bar);
                    Rect open = host.In(panel);
                    Assert.True(Math.Abs(open.Bottom - bar.Top) < 0.01 || Math.Abs(open.Top - bar.Bottom) < 0.01);
                    Assert.True(host.Workspace.HistoryLinesShown > 15);
                    TextBox history = host.Workspace.HistoryText;
                    Assert.True(history.VerticalOffset + history.ViewportHeight >= history.ExtentHeight - 1.0);
                },
                s => s.CommandLinePlace = new CadCommandLinePlace(CadCommandLinePlace.Float, 100, 340, 500)
            );

        [Fact]
        public void Ten_lines_written_at_one_go_near_the_top_stand_below_the_bar() =>
            CommandLineHost.With(
                host =>
                {
                    for (int i = 0; i < 10; i++)
                    {
                        host.Model.Execute("REGEN");
                    }

                    host.Lay();
                    Inside(host, host.Lines);
                    Assert.Equal(host.In(host.Bar).Bottom, host.In(host.Lines).Top, 3);
                },
                s =>
                {
                    s.CommandLinePlace = new CadCommandLinePlace(CadCommandLinePlace.Float, 100, 576, 500);
                    s.CommandPromptLines = 10;
                }
            );

        [Fact]
        public void CLIPROMPTLINES_counts_lines_and_not_history_entries() =>
            CommandLineHost.With(
                host =>
                {
                    host.Model.History.Add("one\r\ntwo\nthree\nfour\nfive");
                    host.Lay();
                    Assert.Equal(
                        "three" + Environment.NewLine + "four" + Environment.NewLine + "five",
                        host.LinesText.Text
                    );
                },
                Floating
            );

        [Theory]
        [InlineData(CadCommandLinePlace.Bottom, 60.0, PlacementMode.Top)]
        [InlineData(CadCommandLinePlace.Top, 60.0, PlacementMode.Bottom)]
        [InlineData(CadCommandLinePlace.Float, 60.0, PlacementMode.Top)]
        [InlineData(CadCommandLinePlace.Float, 2000.0, PlacementMode.Bottom)]
        public void AutoComplete_and_Recent_Commands_open_where_there_is_room(
            string dock,
            double gap,
            PlacementMode way
        ) =>
            CommandLineHost.With(
                host =>
                {
                    // No window source: the popup is placed and not shown.
                    host.Run("REGEN");
                    host.Model.CommandText = "LI";
                    host.Model.ShowSuggestions();
                    host.Lay();
                    Assert.True(host.Model.IsSuggestionListAtCommandLine);
                    Assert.Equal(way, host.Named<Popup>("SuggestionPopup").Placement);
                    host.Model.CloseSuggestions();
                    Assert.Equal(way, host.Workspace.BuildRecentCommandsMenu().Placement);
                },
                s =>
                {
                    s.CommandLinePlace = new CadCommandLinePlace(dock, 100, gap, 500);
                    s.DynamicInput = false;
                }
            );

        [Fact]
        public void Two_running_apps_do_not_overwrite_each_others_command_line() =>
            CommandLineHost.With(host =>
            {
                string path = host.SettingsFile;
                host.Model.Settings.Save(path);
                GlobalSettings first = GlobalSettings.Load(path);
                GlobalSettings second = GlobalSettings.Load(path);

                first.CommandPromptLines = 5;
                first.SaveChanged(path);
                second.CommandLinePlace = new CadCommandLinePlace(CadCommandLinePlace.Float, 11, 12, 300);
                second.SaveChanged(path);
                Assert.Equal(5, GlobalSettings.Load(path).CommandPromptLines);
                Assert.Equal(11.0, GlobalSettings.Load(path).CommandLinePlace.Left);

                first.CommandPromptLines = 3;
                first.SaveChanged(path);
                Assert.Equal(3, GlobalSettings.Load(path).CommandPromptLines);
                Assert.Equal(11.0, GlobalSettings.Load(path).CommandLinePlace?.Left);
            });

        [Fact]
        public void Floating_and_docking_keep_the_selection_and_the_caret_of_the_input() =>
            CommandLineHost.With(host =>
            {
                host.Source();
                TextBox box = host.Named<TextBox>("CommandBox");
                box.Focus();
                Assert.True(box.IsKeyboardFocused);
                host.Model.CommandText = "LINE";
                host.Lay();
                box.Select(1, 2);

                host.Float();
                Assert.True(box.IsKeyboardFocused);
                Assert.Equal((1, 2), (box.SelectionStart, box.SelectionLength));

                box.Select(1, 0);
                host.Drag(new Point(200, 300), new Point(300, 10));
                Assert.Equal((1, 0), (box.CaretIndex, box.SelectionLength));
            });

        [Fact]
        public void A_right_click_on_the_input_keeps_todays_menu_and_the_rest_of_the_bar_has_its_own() =>
            CommandLineHost.With(
                host =>
                {
                    IEnumerable<string> Menu(DependencyObject at) =>
                        host.Workspace.CommandRightClickMenu(at).Select(i => i.Header);

                    foreach (string name in new[] { "CommandBox", "CommandInput", "PromptMarkButton" })
                    {
                        Assert.Contains("Paste", Menu(host.Named<FrameworkElement>(name)));
                        Assert.Contains("Recent Commands", Menu(host.Named<FrameworkElement>(name)));
                    }

                    foreach (string name in new[] { "CommandBar", "CommandBarGrip", "CommandBarHistory" })
                    {
                        Assert.Contains("Dock at Top", Menu(host.Named<FrameworkElement>(name)));
                        Assert.DoesNotContain("Paste", Menu(host.Named<FrameworkElement>(name)));
                    }
                },
                Floating
            );

        [Fact]
        public void Type_a_command_is_shown_only_while_nothing_runs() =>
            CommandLineHost.With(host =>
            {
                TextBox box = host.Named<TextBox>("CommandBox");

                for (int i = 0; i < 2; i++)
                {
                    Assert.Equal("Type a command", box.Tag);
                    host.Run("LINE");
                    Assert.Equal(string.Empty, box.Tag);
                    host.Model.Escape();
                    host.Lay();

                    // A line of AutoLISP waiting for its parenthesis asks too, with no command running.
                    host.Run("(setq a");
                    Assert.False(host.Model.IsCommandRunning);
                    Assert.Equal("(_>", host.Model.Prompt.Trim());
                    Assert.Equal(string.Empty, box.Tag);

                    // Closed, the line is over and nothing is asked any more.
                    host.Run("1)");
                    host.Lay();
                    host.Float();
                }
            });

        [Fact]
        public void Many_lines_written_at_one_go_fill_the_last_lines_once() =>
            CommandLineHost.With(
                host =>
                {
                    int fills = 0;
                    EventHandler count = (s, e) => fills++;
                    var text = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
                    text.AddValueChanged(host.LinesText, count);

                    for (int i = 0; i < 100; i++)
                    {
                        host.Model.History.Add("line " + i);
                    }

                    Assert.Equal(0, fills);
                    host.Lay();
                    Assert.Equal(1, fills);
                    Assert.EndsWith("line 99", host.LinesText.Text);
                    Assert.Equal(Visibility.Visible, host.Lines.Visibility);
                    text.RemoveValueChanged(host.LinesText, count);
                },
                Floating
            );

        [Fact]
        public void A_click_in_the_drawing_before_the_lines_are_filled_keeps_them_away() =>
            CommandLineHost.With(
                host =>
                {
                    host.Model.History.Add("gone");
                    host.Workspace.DrawingCanvas.RaiseEvent(
                        new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                        {
                            RoutedEvent = Mouse.PreviewMouseDownEvent,
                        }
                    );
                    host.Lay();
                    Assert.Equal(Visibility.Collapsed, host.Lines.Visibility);
                },
                Floating
            );

        [Fact]
        public void A_width_drag_that_is_cancelled_puts_the_kept_width_back() =>
            CommandLineHost.With(
                host =>
                {
                    host.Workspace.BeginCommandBarEdge(600);
                    host.Workspace.DragCommandBarEdge(700);
                    host.Lay();
                    Assert.Equal(600.0, host.In(host.Bar).Width);

                    host.Workspace.EndCommandBarEdge(cancelled: true);
                    host.Lay();
                    Assert.Equal(500.0, host.In(host.Bar).Width);
                    Assert.Equal(500.0, host.Model.Settings.CommandLinePlace.Width);
                },
                Floating
            );

        private static Point Middle(Rect rect) => new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);

        private static string Hit(CommandLineHost host, Point at)
        {
            var hit = host.Area.InputHitTest(at) as DependencyObject;

            while (hit != null && !(hit is CadCanvas))
            {
                hit = VisualTreeHelper.GetParent(hit);
            }

            return hit == null ? host.Area.InputHitTest(at)?.ToString() ?? "nothing" : "canvas";
        }

        [Fact]
        public void Hidden_and_shown_as_the_docked_one_and_CLISTATE_says_it() =>
            CommandLineHost.With(
                host =>
                {
                    var layer = host.Named<Canvas>("CommandFloatLayer");

                    string State()
                    {
                        CadSystemVariable variable = host.Model.Session.Registry.FindVariable("CLISTATE");
                        Assert.True(variable.IsReadOnly);
                        return variable.GetValue(host.Model.Session);
                    }

                    foreach (
                        string[] commands in new[]
                        {
                            new[] { "COMMANDLINEHIDE", "COMMANDLINE" },
                            new[] { "HIDEPALETTES", "SHOWPALETTES" },
                        }
                    )
                    {
                        host.Press(Key.F2);
                        host.Run(commands[0]);
                        Assert.Equal(Visibility.Collapsed, layer.Visibility);
                        Assert.False(host.Workspace.IsCommandHistoryOpen);
                        Assert.Equal("0", State());
                        host.Run(commands[1]);
                        Assert.Equal(Visibility.Visible, layer.Visibility);
                        Assert.Equal("1", State());
                    }

                    foreach (
                        string[] order in new[]
                        {
                            new[] { "CLEANSCREENON", "HIDEPALETTES", "CLEANSCREENOFF", "SHOWPALETTES" },
                            new[] { "HIDEPALETTES", "CLEANSCREENON", "SHOWPALETTES", "CLEANSCREENOFF" },
                            new[] { "CLEANSCREENON", "HIDEPALETTES", "SHOWPALETTES", "CLEANSCREENOFF" },
                            new[] { "HIDEPALETTES", "CLEANSCREENON", "CLEANSCREENOFF", "SHOWPALETTES" },
                        }
                    )
                    {
                        foreach (string command in order)
                        {
                            host.Run(command);
                        }

                        Assert.True(host.Model.IsCommandLineShown, string.Join(" ", order));
                        Assert.Equal(Visibility.Visible, layer.Visibility);
                        Assert.Equal(100.0, host.In(host.Bar).Left);
                    }

                    // Clean Screen alone leaves it, as it leaves the docked one.
                    host.Run("CLEANSCREENON");
                    Assert.Equal(Visibility.Visible, layer.Visibility);
                    host.Run("CLEANSCREENOFF");
                },
                Floating
            );
    }

    /// <summary>
    /// The crosshair moves no slower with the command line floating over the drawing than on the same canvas without it:
    /// hidden, the canvas is as tall as under a floating one, 93 px more than over a docked one.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class CommandLineFloatingSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public CommandLineFloatingSpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        public void A_thousand_moves_of_the_crosshair_floating_against_docked_and_hidden() =>
            CommandLineHost.With(host =>
            {
                CadCanvas canvas = host.Workspace.DrawingCanvas;
                var image = new RenderTargetBitmap(1400, 900, 96, 96, PixelFormats.Pbgra32);

                double Moves()
                {
                    var watch = Stopwatch.StartNew();

                    for (int i = 0; i < 1000; i++)
                    {
                        var at = new Point(100 + i % 400, 100 + i % 300);
                        canvas.Pointer = e => at;
                        canvas.RaiseEvent(
                            new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseMoveEvent }
                        );
                        host.Workspace.UpdateLayout();

                        if (i % 50 == 0)
                        {
                            image.Render(host.Workspace);
                        }
                    }

                    return watch.Elapsed.TotalMilliseconds;
                }

                double Timed(CadCommandLinePlace place, bool shown)
                {
                    host.Model.KeepCommandLinePlace(place);
                    host.Model.IsCommandLineShown = shown;
                    host.Lay();
                    return Moves();
                }

                var floated = new CadCommandLinePlace(CadCommandLinePlace.Float, 100, 60, 500);
                Moves();
                var docked = new List<double>();
                var hidden = new List<double>();
                var floating = new List<double>();

                for (int round = 0; round < 5; round++)
                {
                    docked.Add(Timed(null, true));
                    hidden.Add(Timed(null, false));
                    floating.Add(Timed(floated, true));
                }

                double d = docked.OrderBy(t => t).ElementAt(2);
                double h = hidden.OrderBy(t => t).ElementAt(2);
                double f = floating.OrderBy(t => t).ElementAt(2);
                _output.WriteLine($"1000 moves, median of 5: docked {d:0} ms, hidden {h:0} ms, floating {f:0} ms");
                Assert.True(f <= h * 1.5 + 50, $"hidden {h:0} ms, floating {f:0} ms");
            });
    }
}
