using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Xunit;
using static OpenCAD2D.Wpf.UnitTest.PythonWindowKit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// What the review of Options' fourth package parked, matched to the design boards: the OpenCAD2D tab's one Example line
    /// (OptOpenCAD2D), the colour boxes with their Select Color... and custom entries (OptOpenCAD2D, OptColors), a list of
    /// choices wide enough for its longest entry at 100 % and 150 %, and the Alias column of Command Aliases and Keys that
    /// shows a long list of aliases whole. Everything is drawn offscreen, with no window shown.
    /// </summary>
    public sealed class OptionsLeftoversTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private MainViewModel Model()
        {
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.ApplySettings(new GlobalSettings());
            return model;
        }

        private static GlobalSettingRow RowOf(GlobalSettingsViewModel dialog, string label) =>
            dialog.SelectedTab.Rows.Single(r => r.Label == label);

        [Fact]
        public void TheOpenCAD2DTab_ShowsOneExampleLine_WithBothNumbers_AsTheBoardDoes()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("OpenCAD2D");
            GlobalSettingRow example = RowOf(dialog, "Example");

            Assert.Equal("12 345.68 mm, 30.0°", example.Value);
            Assert.Single(dialog.SelectedTab.Rows, r => r.Label == "Example");

            RowOf(dialog, "Coordinate decimals").Value = "0";
            RowOf(dialog, "Decimals").Value = "2";
            RowOf(dialog, "Thousands separator").Value = "Comma";

            Assert.Equal("12,346 mm, 30.00°", example.Value);
        }

        [Fact]
        public void TheExampleLine_SitsAfterTheAngleDecimals_AtTheEndOfNumbersShown()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("OpenCAD2D");
            GlobalSettingSection numbers = dialog.SelectedTab.Right.Single(g => g.Title == "Numbers shown");

            Assert.Equal(
                new[]
                {
                    "Units are millimetres throughout; these change how values are shown.",
                    "Coordinate decimals",
                    "Thousands separator",
                    "Decimal separator",
                    "Decimals",
                    "Example",
                },
                numbers.Rows.Select(r => r.Label).ToArray()
            );
        }

        [Fact]
        public void AColourThatIsNoneOfTheList_ReadsCustom_AndHeadsItsChoices()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("OpenCAD2D");
            GlobalSettingRow row = RowOf(dialog, "Table indicator");
            var raised = new List<string>();
            row.PropertyChanged += (s, e) => raised.Add(e.PropertyName);

            Assert.Equal("Grey #5B6573", row.NamedColour);
            Assert.Equal(GlobalSettingRow.SelectColour, row.ColourChoices.Last());
            Assert.DoesNotContain(row.ColourChoices, c => c.StartsWith("Custom", StringComparison.Ordinal));

            row.Value = "#123456";

            Assert.Equal("Custom #123456", row.NamedColour);
            Assert.Equal("Custom #123456", row.ColourChoices.First());
            Assert.Equal(GlobalSettingRow.SelectColour, row.ColourChoices.Last());
            Assert.Contains(nameof(GlobalSettingRow.ColourChoices), raised);
            Assert.Equal(row.ColourChoices.Count, row.ColourChoices.Distinct().Count());
        }

        [Fact]
        public void SelectColor_AsksForAColour_FromTheOneTheRowHas_AndTakesWhatIsChosen()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("OpenCAD2D");
            GlobalSettingRow row = RowOf(dialog, "Visible lines on dark");
            var asked = new List<int>();
            dialog.PickColour = current =>
            {
                asked.Add(current);
                return 0x123456;
            };

            row.NamedColour = GlobalSettingRow.SelectColour;

            Assert.Equal(new[] { 0xFFFFFF }, asked);
            Assert.Equal("#123456", row.Value);
            Assert.Equal("Custom #123456", row.NamedColour);
        }

        [Fact]
        public void SelectColor_Cancelled_LeavesTheColourAndShowsItAgain()
        {
            GlobalSettingsViewModel dialog = Model().CreateGlobalSettings("OpenCAD2D");
            GlobalSettingRow row = RowOf(dialog, "Visible lines on dark");
            dialog.PickColour = current => null;
            var raised = new List<string>();
            row.PropertyChanged += (s, e) => raised.Add(e.PropertyName);

            row.NamedColour = GlobalSettingRow.SelectColour;

            Assert.Equal("#FFFFFF", row.Value);
            Assert.Equal("White #FFFFFF", row.NamedColour);
            Assert.Contains(nameof(GlobalSettingRow.NamedColour), raised);
        }

        [Fact]
        public void TheColourRowsOfTheOpenCAD2DTab_AreOneBoxWithASwatch_AndSelectColorOpensTheColourDialog()
        {
            OnWindowThread(() =>
            {
                MainViewModel model = Model();
                GlobalSettingsViewModel dialog = model.CreateGlobalSettings("OpenCAD2D");
                GlobalSettingRow row = RowOf(dialog, "Visible lines on dark");
                var window = new GlobalSettingsWindow(dialog);
                FrameworkElement body = window.Body;
                window.Content = null;
                body.DataContext = dialog;
                Layout(body, 840, 680);

                // The window gives the model the dialog to ask with, as it does the folders and files.
                Assert.NotNull(dialog.PickColour);

                // One box 160 wide (the board draws it 150, which the longest name, Light grey #9AA4B1, does not fit), and no box of hex digits beside it.
                ComboBox combo = Descendants(body)
                    .OfType<ComboBox>()
                    .Single(c => c.DataContext == row && IsShown(body, c));
                Assert.Equal(160, combo.ActualWidth, 0);
                Assert.DoesNotContain(Descendants(body).OfType<TextBox>(), t =>
                    t.DataContext == row && IsShown(body, t)
                );
                Assert.Equal("White #FFFFFF", combo.SelectedItem);
                Assert.Equal(GlobalSettingRow.SelectColour, combo.Items[combo.Items.Count - 1]);
                AssertSwatch(combo, Colors.White);

                // A colour that is none of the list's is the first choice, shown with its own swatch.
                row.Value = "#123456";
                Layout(body, 840, 680);
                Assert.Equal("Custom #123456", combo.SelectedItem);
                Assert.Equal("Custom #123456", combo.Items[0]);
                AssertSwatch(combo, Color.FromRgb(0x12, 0x34, 0x56));

                // Select Color... asks the dialog and shows the colour chosen.
                dialog.PickColour = current => 0x00FF00;
                combo.SelectedItem = GlobalSettingRow.SelectColour;
                Layout(body, 840, 680);
                Assert.Equal("#00FF00", row.Value);
                Assert.Equal("Custom #00FF00", combo.SelectedItem);
                window.Close();
            });
        }

        // Whether an element is on show in the layout of a root: none of the elements between has Visibility other than Visible. The
        // ActualWidth of what a collapsed element holds is not 0, since a collapsed subtree is not laid out again.
        private static bool IsShown(FrameworkElement root, DependencyObject element)
        {
            for (DependencyObject at = element; at != null && at != root; at = VisualTreeHelper.GetParent(at))
            {
                if (at is UIElement ui && ui.Visibility != Visibility.Visible)
                {
                    return false;
                }
            }

            return true;
        }

        private static void AssertSwatch(ComboBox combo, Color expected)
        {
            var shown = (ContentPresenter)combo.Template.FindName("Shown", combo);
            Border swatch = Descendants(shown).OfType<Border>().First(b => Math.Abs(b.ActualWidth - 12) < 0.5);
            var brush = Assert.IsType<SolidColorBrush>(swatch.Background);
            Assert.Equal(expected, brush.Color);
        }

        [Fact]
        public void EveryListOfChoicesOfTheOptionsTabs_IsWideEnoughForItsLongestEntry_At100And150Percent()
        {
            OnWindowThread(() =>
            {
                MainViewModel model = Model();
                var tooNarrow = new List<string>();
                int checkedLists = 0;

                foreach (string tab in model.CreateGlobalSettings().Tabs.Select(t => t.Name))
                {
                    var window = new GlobalSettingsWindow(model.CreateGlobalSettings(tab));
                    FrameworkElement body = window.Body;
                    window.Content = null;
                    body.DataContext = window.Model;
                    Layout(body, 840, 680);

                    foreach (
                        ComboBox combo in Descendants(body)
                            .OfType<ComboBox>()
                            .Where(c => IsShown(body, c) && !c.IsEditable && c.ItemsSource is IEnumerable<string>)
                    )
                    {
                        var shown = (ContentPresenter)combo.Template.FindName("Shown", combo);
                        TextBlock text = Descendants(shown).OfType<TextBlock>().FirstOrDefault();
                        double before = text == null ? 0.0 : text.TransformToAncestor(shown).Transform(new Point()).X;
                        double room = shown.ActualWidth - before;
                        checkedLists++;

                        foreach (double scale in new[] { 1.0, 1.5 })
                        {
                            foreach (string option in ((IEnumerable<string>)combo.ItemsSource).Where(o => o != null))
                            {
                                double width = TextWidth(shown, option, scale);

                                if (width > room + 0.5)
                                {
                                    tooNarrow.Add(
                                        tab
                                            + ": \""
                                            + option
                                            + "\" needs "
                                            + width.ToString("0.0", CultureInfo.InvariantCulture)
                                            + " of "
                                            + room.ToString("0.0", CultureInfo.InvariantCulture)
                                            + " at "
                                            + (int)(scale * 100)
                                            + " %"
                                    );
                                }
                            }
                        }
                    }

                    window.Close();
                }

                Assert.True(checkedLists > 10, "Only " + checkedLists + " lists of choices were found.");
                Assert.Empty(tooNarrow.Distinct());
            });
        }

        // The width of a text as the combo box's box draws it, at a scale of the display (1.5 is 150 %).
        private static double TextWidth(DependencyObject where, string text, double scale) =>
            new FormattedText(
                text,
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface(
                    TextElement.GetFontFamily(where),
                    TextElement.GetFontStyle(where),
                    TextElement.GetFontWeight(where),
                    TextElement.GetFontStretch(where)
                ),
                TextElement.GetFontSize(where),
                Brushes.Black,
                null,
                TextFormattingMode.Display,
                scale
            ).WidthIncludingTrailingWhitespace;

        [Fact]
        public void CommandAliasesAndKeys_ShowsEveryCommandAliasAndKeyWhole_AtTheCellsWidth_At100And150Percent()
        {
            OnWindowThread(() =>
            {
                MainViewModel model = Model();
                var window = new CommandAliasesWindow(model.CreateGlobalSettings("Shortcuts"));
                FrameworkElement body = window.Body;
                window.Content = null;
                body.DataContext = window.Model;
                Layout(body, (int)window.Width, (int)window.Height);

                TextBox[] aliases = Descendants(body)
                    .OfType<TextBox>()
                    .Where(t => t.DataContext is ShortcutRowViewModel && Grid.GetColumn(t) == 1)
                    .ToArray();
                TextBox[] keys = Descendants(body)
                    .OfType<TextBox>()
                    .Where(t => t.DataContext is ShortcutRowViewModel && AutomationProperties.GetName(t) == "Keys")
                    .ToArray();
                TextBlock[] commands = Descendants(body)
                    .OfType<TextBlock>()
                    .Where(t => t.DataContext is ShortcutRowViewModel && Grid.GetColumn(t) == 0 && Grid.GetRow(t) == 0)
                    .Where(t => t.Text == ((ShortcutRowViewModel)t.DataContext).Command)
                    .ToArray();
                Assert.True(aliases.Length > 200, "Only " + aliases.Length + " rows were drawn.");
                Assert.Equal(aliases.Length, commands.Length);

                var cut = new List<string>();

                foreach (TextBox box in aliases)
                {
                    // Every alias in the cell: no line cut at its right, none needing the cell to scroll.
                    if (box.ExtentWidth > box.ViewportWidth + 1.0 || box.ExtentHeight > box.ViewportHeight + 1.0)
                    {
                        cut.Add("Alias of " + ((ShortcutRowViewModel)box.DataContext).Command + ": " + box.Text);
                    }
                }

                foreach (TextBox box in keys)
                {
                    if (box.ExtentWidth > box.ViewportWidth + 1.0)
                    {
                        cut.Add("Keys of " + ((ShortcutRowViewModel)box.DataContext).Command + ": " + box.Text);
                    }
                }

                foreach (double scale in new[] { 1.0, 1.5 })
                {
                    foreach (TextBlock command in commands)
                    {
                        if (TextWidth(command, command.Text, scale) > command.ActualWidth + 0.5)
                        {
                            cut.Add("Command " + command.Text + " at " + (int)(scale * 100) + " %");
                        }
                    }
                }

                // The list that is long is the one drawn over more lines, not the one cut.
                TextBox longest = aliases.OrderByDescending(a => a.Text.Length).First();
                TextBox shortest = aliases.First(a => a.Text.Length > 0);
                // DIMLINEAR's, 39 characters now that DIMROTATED is a command of its own, as in AutoCAD 2021.
                Assert.True(longest.Text.Length > 35, longest.Text);
                Assert.True(longest.ActualHeight > shortest.ActualHeight, longest.Text);
                Assert.Empty(cut);
                window.Close();
            });
        }
    }
}
