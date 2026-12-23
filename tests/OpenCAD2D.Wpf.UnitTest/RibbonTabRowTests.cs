using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using OpenCAD2D.Plugins;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.RibbonTabHarness;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The ribbon's tab names in a narrow window: 10 on each side of a name while all fit, then less down to 4, then the row
    /// scrolls with an arrow at each end, the current tab wholly in view.
    /// </summary>
    public sealed class RibbonTabRowTests
    {
        private sealed class Python : IPythonFiles
        {
            private readonly List<CadPluginHost> _hosts = new List<CadPluginHost>();

            public IReadOnlyList<CadPluginHost> PluginHosts => _hosts.ToArray();

            public event EventHandler PluginHostsChanged;

            public IReadOnlyList<string> Loaded => Array.Empty<string>();

            public bool Load(CadCommandSession session, string path) => false;

            public IReadOnlyList<string> CommandsOf(string path) => Array.Empty<string>();

            public bool Unload(string path) => false;

            public void Add(string name)
            {
                var host = new CadPluginHost(name + ".py", null);
                var tab = new CadRibbonTab(name, name);
                var panel = new CadRibbonPanel("Draw");
                panel.Items.Add(new CadRibbonButton("Circle", "CIRCLE"));
                tab.Panels.Add(panel);
                host.AddRibbonTab(tab);
                host.Close();
                _hosts.Add(host);
                PluginHostsChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        // A window too narrow for the fourteen names of these tests at 4.
        private const double Narrow = 640.0;

        private static void OnRow(Action<MainViewModel, CadWorkspace> check) =>
            OnTab(
                m => m.AnnotateTab,
                Full,
                (model, workspace, strip) =>
                {
                    var python = new Python();
                    model.PythonFiles = python;

                    foreach (string name in new[] { "Structural Details", "Quantity Take-off", "Site Survey" })
                    {
                        python.Add(name);
                    }

                    model.SelectSpace(model.Document.Spaces.First(s => !s.IsModel));
                    model.StartCommand("MTEXT");
                    model.Execute("0,100");
                    model.Execute("200,40");
                    Assert.True(model.TextEditorTab.IsTabVisible);
                    check(model, workspace);
                }
            );

        private static void Width(CadWorkspace workspace, double width)
        {
            Layout(workspace, width);
            Pump(workspace);
            Layout(workspace, width);
        }

        private static RibbonTabRow Row(CadWorkspace workspace) =>
            Descendants(workspace).OfType<RibbonTabRow>().Single();

        private static List<ToggleButton> Tabs(CadWorkspace workspace) =>
            Descendants(Row(workspace)).OfType<ToggleButton>().Where(t => Shown(t, Row(workspace))).ToList();

        private static bool Shown(DependencyObject element, DependencyObject root)
        {
            for (DependencyObject d = element; d != null && d != root; d = VisualTreeHelper.GetParent(d))
            {
                if (d is UIElement e && e.Visibility != Visibility.Visible)
                {
                    return false;
                }
            }

            return true;
        }

        private static List<RepeatButton> Arrows(CadWorkspace workspace) =>
            Row(workspace)
                .Children.OfType<RepeatButton>()
                .Where(b => b.Visibility == Visibility.Visible)
                .OrderBy(b => Left(b, workspace))
                .ToList();

        private static double Left(UIElement element, UIElement root) =>
            element.TranslatePoint(new Point(0, 0), root).X;

        private static bool WhollyInView(CadWorkspace workspace, string header)
        {
            ToggleButton tab = Tabs(workspace).Single(t => Equals(t.Content, header));
            RibbonTabRow row = Row(workspace);
            double left = Left(tab, row);
            double arrow = Arrows(workspace).Count > 0 ? 18.0 : 0.0;
            return left >= arrow - 0.5 && left + tab.ActualWidth <= row.ActualWidth - arrow + 0.5;
        }

        private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        // The names of the ribbon's tabs, in its order; the first nine to fourteen of them are a row of these tests.
        private static readonly string[] Names =
        {
            "Home",
            "Insert",
            "Annotate",
            "Parametric",
            "View",
            "Manage",
            "Output",
            "Express Tools",
            "Settings",
            "Plugins",
            "Structural Details",
            "Quantity Take-off",
            "Layout",
            "Text Editor",
        };

        private sealed class Counting : StackPanel
        {
            public int Measures;

            protected override Size MeasureOverride(Size constraint)
            {
                Measures++;
                return base.MeasureOverride(constraint);
            }
        }

        private static (RibbonTabRow Row, Counting Stack) Alone(FrameworkElement resources, int count, double scale)
        {
            var stack = new Counting { Orientation = Orientation.Horizontal };
            var row = new RibbonTabRow { UseLayoutRounding = true, SnapsToDevicePixels = true };

            foreach (string key in new[] { "GhTabArrowLeft", "GhTabArrowRight" })
            {
                row.Resources[key] = resources.FindResource(key);
            }

            TextOptions.SetTextFormattingMode(row, TextFormattingMode.Display);

            foreach (string name in Names.Take(count))
            {
                stack.Children.Add(
                    new ToggleButton
                    {
                        Content = name,
                        Margin = new Thickness(0, 0, 4, 0),
                        Style = (Style)resources.FindResource("GhRibbonTab"),
                    }
                );
            }

            row.Children.Add(stack);
            VisualTreeHelper.SetRootDpi(row, new DpiScale(scale, scale));
            return (row, stack);
        }

        private static void Lay(RibbonTabRow row, double width)
        {
            // What changed is measured first, as a window does: an arrange that finds a child unmeasured tells no one.
            row.UpdateLayout();
            row.Measure(new Size(width, 40));
            row.Arrange(new Rect(0, 0, width, 24));
            row.UpdateLayout();
        }

        private static string State(RibbonTabRow row, Counting stack, out double side, out bool arrows)
        {
            var tabs = stack.Children.OfType<ToggleButton>().Where(t => t.Visibility == Visibility.Visible).ToList();
            arrows = row.Children.OfType<RepeatButton>().Any(b => b.Visibility == Visibility.Visible);
            side = tabs[0].Padding.Left;
            double first = side;

            if (tabs.Any(t => t.Padding.Left != first || t.Padding.Right != first))
            {
                return "the sides differ " + string.Join(" ", tabs.Select(t => t.Padding.Left));
            }

            if (arrows && side > 4.0)
            {
                return $"arrows with the sides at {side}";
            }

            ToggleButton last = tabs[tabs.Count - 1];
            double right = Left(last, row) + last.ActualWidth;
            return !arrows && right > row.ActualWidth + 0.6 ? $"{last.Content} is cut at {right}" : null;
        }

        // From 1920 to 400 and back, one at a time: the arrows come only when the sides are 4, and the sides follow the
        // window one way.
        [Theory]
        [InlineData(1.0)]
        [InlineData(1.25)]
        [InlineData(1.5)]
        [InlineData(1.75)]
        [InlineData(2.0)]
        public void TheArrowsComeOnlyWithTheSidesAtFour_AtEveryWidth(double scale)
        {
            OnRow(
                (model, workspace) =>
                {
                    var faults = new List<string>();

                    for (int count = 9; count <= 14; count++)
                    {
                        (RibbonTabRow row, Counting stack) = Alone(Row(workspace), count, scale);
                        double before = 10.0;
                        Lay(row, 1920);

                        foreach (
                            int width in Enumerable
                                .Range(400, 1521)
                                .Reverse()
                                .Concat(Enumerable.Range(400, 1521))
                                .Select((w, i) => i < 1521 ? w : -w)
                        )
                        {
                            bool narrowing = width > 0;
                            stack.Measures = 0;
                            Lay(row, Math.Abs(width));
                            string fault = State(row, stack, out double side, out _);

                            if (fault == null && (narrowing ? side > before : side < before))
                            {
                                fault = $"the sides went from {before} to {side}";
                            }

                            if (fault == null && stack.Measures > 3)
                            {
                                fault = $"{stack.Measures} measures";
                            }

                            if (fault != null)
                            {
                                faults.Add($"{count} tabs at {width}: {fault}");
                            }

                            before = side;
                        }
                    }

                    Assert.True(faults.Count == 0, $"{faults.Count} faults: " + string.Join("; ", faults.Take(8)));
                }
            );
        }

        // A tab that left while the window was narrow comes back with the padding it had then.
        [Theory]
        [InlineData(1.0)]
        [InlineData(1.25)]
        [InlineData(1.75)]
        public void ATabThatComesBack_GivesTheRowOfAPlainResize(double scale)
        {
            OnRow(
                (model, workspace) =>
                {
                    var faults = new List<string>();
                    (RibbonTabRow row, Counting stack) = Alone(Row(workspace), 14, scale);
                    var editor = (ToggleButton)stack.Children[13];

                    for (int width = 1100; width >= 640; width--)
                    {
                        Lay(row, 3000);
                        Lay(row, width);
                        State(row, stack, out double direct, out bool directArrows);

                        foreach (int away in new[] { 640, 1400 })
                        {
                            editor.Visibility = Visibility.Visible;
                            Lay(row, away);
                            editor.Visibility = Visibility.Collapsed;
                            Lay(row, away);
                            Lay(row, width);
                            editor.Visibility = Visibility.Visible;
                            Lay(row, width);
                            string fault = State(row, stack, out double side, out bool arrows);

                            if (fault != null || side != direct || arrows != directArrows)
                            {
                                faults.Add($"{width} from {away}: {side}/{arrows} for {direct}/{directArrows} {fault}");
                            }
                        }
                    }

                    Assert.True(faults.Count == 0, $"{faults.Count} faults: " + string.Join("; ", faults.Take(8)));
                }
            );
        }

        // The workspace's own row: MTEXT opened, closed and opened again.
        [Fact]
        public void TheTextEditorOpenedAgain_LeavesNoArrowWhileTheSidesCanShrink()
        {
            OnRow(
                (model, workspace) =>
                {
                    var faults = new List<string>();

                    for (int width = 1400; width >= 400; width -= 3)
                    {
                        Width(workspace, 640);
                        model.EscapeTextEditor();
                        Width(workspace, width);
                        Check(width, "closed");
                        model.StartCommand("MTEXT");
                        model.Execute("0,100");
                        model.Execute("200,40");
                        Width(workspace, width);
                        Assert.True(model.TextEditorTab.IsTabVisible);
                        Check(width, "open again");
                    }

                    Assert.True(faults.Count == 0, $"{faults.Count} faults: " + string.Join("; ", faults.Take(8)));

                    void Check(int width, string when)
                    {
                        double side = Tabs(workspace).Max(t => t.Padding.Left);

                        if (Tabs(workspace).Any(t => t.Padding.Left != side))
                        {
                            faults.Add($"{width} {when}: the sides differ");
                        }
                        else if (Arrows(workspace).Count > 0 && side > 4.0)
                        {
                            faults.Add($"{width} {when}: arrows with the sides at {side}");
                        }
                    }
                }
            );
        }

        [Fact]
        public void TheSidesShrinkFromTenToFour_AndThenTheRowScrolls()
        {
            OnRow(
                (model, workspace) =>
                {
                    Width(workspace, 3000);
                    Assert.Empty(Arrows(workspace));
                    Assert.All(Tabs(workspace), t => Assert.Equal(10.0, t.Padding.Left));
                    double natural = Tabs(workspace).Sum(t => t.ActualWidth + t.Margin.Left + t.Margin.Right) + 24;

                    // A window a little narrower than the names at 10: all still there, the sides less.
                    Width(workspace, natural - 40);
                    Assert.Empty(Arrows(workspace));
                    double side = Tabs(workspace)[0].Padding.Left;
                    Assert.InRange(side, 4.0, 9.99);
                    Assert.All(Tabs(workspace), t => Assert.Equal(side, t.Padding.Right));
                    ToggleButton last = Tabs(workspace).OrderBy(t => Left(t, workspace)).Last();
                    Assert.True(Left(last, workspace) + last.ActualWidth <= natural - 40 + 0.5);

                    // 960, with three plugin tabs, a layout and the Text Editor: fourteen names, all there.
                    Width(workspace, 960);
                    Assert.Empty(Arrows(workspace));
                    Assert.InRange(Tabs(workspace)[0].Padding.Left, 4.0, 9.99);
                    Assert.True(WhollyInView(workspace, "Text Editor"));

                    Width(workspace, Narrow);
                    Assert.All(Tabs(workspace), t => Assert.Equal(4.0, t.Padding.Left));
                    List<RepeatButton> arrows = Arrows(workspace);
                    Assert.Equal(
                        new[] { "Scroll tabs left", "Scroll tabs right" },
                        arrows.Select(AutomationProperties.GetName)
                    );
                    Assert.All(arrows, a => Assert.False(a.Focusable));
                    Assert.All(arrows, a => Assert.False(KeyboardNavigation.GetIsTabStop(a)));
                    Assert.All(arrows, a => Assert.Equal(18.0, a.ActualWidth));
                    Assert.All(arrows, a =>
                        Assert.False(Descendants(a).OfType<System.Windows.Shapes.Path>().Single().Data.Bounds.IsEmpty)
                    );

                    Width(workspace, 3000);
                    Assert.Empty(Arrows(workspace));
                    Assert.All(Tabs(workspace), t => Assert.Equal(10.0, t.Padding.Left));
                }
            );
        }

        [Fact]
        public void TheCurrentTabIsWhollyInView_AndAnArrowMovesByOneTab()
        {
            OnRow(
                (model, workspace) =>
                {
                    Width(workspace, Narrow);
                    Assert.Same(model.TextEditorTab, model.SelectedTab);
                    Assert.True(WhollyInView(workspace, "Text Editor"));

                    model.SelectedTab = null;
                    Width(workspace, Narrow);
                    Assert.True(WhollyInView(workspace, "Home"));
                    RepeatButton left = Arrows(workspace)[0];
                    RepeatButton right = Arrows(workspace)[1];
                    Assert.False(left.IsEnabled);
                    Assert.True(right.IsEnabled);

                    Func<double> home = () =>
                        Left(Tabs(workspace).First(t => Equals(t.Content, "Home")), Row(workspace));
                    double before = home();
                    Click(right);
                    Width(workspace, Narrow);
                    Assert.True(home() < before, "The row did not scroll.");
                    Assert.Null(model.SelectedTab);
                    Assert.True(left.IsEnabled);

                    // By one tab each press, to the end, where the arrow is greyed.
                    for (int i = 0; i < 40 && right.IsEnabled; i++)
                    {
                        Click(right);
                        Width(workspace, Narrow);
                    }

                    Assert.False(right.IsEnabled);
                    Assert.True(WhollyInView(workspace, "Text Editor"));

                    Click(left);
                    Width(workspace, Narrow);
                    Assert.True(right.IsEnabled);
                }
            );
        }

        [Fact]
        public void TheWheelScrollsTheRow_AndChangesNoTab()
        {
            OnRow(
                (model, workspace) =>
                {
                    model.SelectedTab = null;
                    Width(workspace, Narrow);
                    ToggleButton home = Tabs(workspace).First(t => Equals(t.Content, "Home"));
                    double before = Left(home, Row(workspace));
                    var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120)
                    {
                        RoutedEvent = UIElement.MouseWheelEvent,
                    };

                    home.RaiseEvent(wheel);
                    Width(workspace, Narrow);

                    Assert.True(wheel.Handled);
                    Assert.True(Left(home, Row(workspace)) < before);
                    Assert.Null(model.SelectedTab);
                }
            );
        }
    }
}
