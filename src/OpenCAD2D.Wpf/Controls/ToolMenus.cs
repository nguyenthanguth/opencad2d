using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The list of a list button or gallery of a tool's ribbon, made from its choices as it drops: a menu in the window's
    /// dark look, each choice's picture beside its words and its menu under it.
    /// </summary>
    internal static class ToolMenus
    {
        /// <summary>
        /// Drops the list of the item a button belongs to. The button holds the menu while it is up, as the split arrows hold
        /// theirs, so that a collapsed panel's drop-down does not close under it.
        /// </summary>
        public static void Open(Button button)
        {
            if (!(button.DataContext is ToolRibbonItemViewModel item))
            {
                return;
            }

            ContextMenu menu = Make(item.Choices);
            Size(menu, item.DropHeight, item.DropWidth);
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.Opened += (s, e) => item.IsOpen = true;
            menu.Closed += (s, e) =>
            {
                item.IsOpen = false;
                button.ContextMenu = null;
            };
            button.ContextMenu = menu;
            menu.IsOpen = true;
        }

        /// <summary>Holds a dropped list to the height and width the tool set for it.</summary>
        public static void Size(FrameworkElement list, double height, double width)
        {
            if (height > 0)
            {
                list.MaxHeight = height;
            }

            if (width > 0)
            {
                list.Width = width;
            }
        }

        /// <summary>The menu of the choices, not yet open.</summary>
        public static ContextMenu Make(IReadOnlyList<ToolRibbonChoiceViewModel> choices)
        {
            ResourceDictionary theme = CadMenus.Theme;
            var menu = new ContextMenu { Style = (Style)theme["GhContextMenu"] };
            Fill(menu, choices, theme);
            return menu;
        }

        private static void Fill(
            ItemsControl menu,
            IReadOnlyList<ToolRibbonChoiceViewModel> choices,
            ResourceDictionary theme
        )
        {
            foreach (ToolRibbonChoiceViewModel choice in choices)
            {
                if (choice.IsSeparator)
                {
                    menu.Items.Add(new Separator { Style = (Style)theme["GhMenuSeparator"] });
                    continue;
                }

                var row = new MenuItem
                {
                    DataContext = choice,
                    Header = Header(choice, theme),
                    IsEnabled = choice.IsEnabled,
                    IsChecked = choice.IsChecked,
                };

                if (choice.Children != null)
                {
                    row.Style = (Style)theme["GhSubmenuItem"];
                    Fill(row, choice.Children, theme);
                }
                else
                {
                    row.Style = (Style)theme["GhMenuItem"];
                    row.Command = choice.RunCommand;
                }

                menu.Items.Add(row);
            }
        }

        // The picture, then the words, and under them the description where the list shows it.
        private static object Header(ToolRibbonChoiceViewModel choice, ResourceDictionary theme)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };

            if (choice.Image != null)
            {
                line.Children.Add(
                    new Image
                    {
                        Source = choice.Image,
                        Width = choice.ImageSlot,
                        Height = choice.ImageSlot,
                        Margin = new Thickness(0, 0, choice.ShowsText ? 8 : 0, 0),
                    }
                );
            }

            if (!choice.ShowsText)
            {
                return line;
            }

            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(new TextBlock { Text = choice.Text });

            if (!string.IsNullOrEmpty(choice.Description))
            {
                words.Children.Add(
                    new TextBlock
                    {
                        Text = choice.Description,
                        MaxWidth = 260,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = (Brush)theme["GhTextMuted"],
                    }
                );
            }

            line.Children.Add(words);
            return line;
        }
    }
}
