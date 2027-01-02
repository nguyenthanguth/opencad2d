using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The menus of the window made from the items a view model gives (<see cref="CadMenuItemViewModel"/>): the right-click
    /// menu of the DRAWINGS list, the OSNAP menu of the status bar and the Shift+right-click menu of the canvas, dark as the
    /// window, each object snap with its marker beside it.
    /// </summary>
    public static class CadMenus
    {
        // The strokes of an item's icon, on and off, as the design draws them.
        private static readonly Brush IconInk = Frozen(0xC9, 0xD1, 0xDB);
        private static readonly Brush IconInkOff = Frozen(0x5B, 0x65, 0x73);

        [ThreadStatic]
        private static ResourceDictionary _theme;

        // The dark theme the menus are drawn with, read once.
        internal static ResourceDictionary Theme => _theme = _theme ?? LoadResourceDictionary("Themes/Dark.xaml");

        /// <summary>Loads a component XAML resource dictionary on the calling thread, registering the pack and application URI handlers first.</summary>
        internal static ResourceDictionary LoadResourceDictionary(string componentPath)
        {
            _ = PackUriHelper.UriSchemePack;
            _ = Application.Current;
            return new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/OpenCAD2D.Wpf;component/" + componentPath, UriKind.Absolute),
            };
        }

        /// <summary>Makes a context menu of items in the window's dark look (GhContextMenu, GhMenuItem), each item's tooltip shown even while it is off.</summary>
        /// <param name="items">The items.</param>
        /// <returns>The menu, not yet open.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the items are null.</exception>
        public static ContextMenu Make(IEnumerable<CadMenuItemViewModel> items)
        {
            if (items == null)
            {
                throw new ArgumentNullException(nameof(items));
            }

            var menu = new ContextMenu { Style = (Style)Theme["GhContextMenu"] };
            Fill(menu, items);
            return menu;
        }

        /// <summary>
        /// Puts items in the place of those of a menu <see cref="Make"/> made, open or not. An item whose words stay is the same
        /// row afterwards, so that the keyboard focus and the chosen row of an open menu stay on it.
        /// </summary>
        /// <param name="menu">The menu.</param>
        /// <param name="items">The items.</param>
        internal static void Refill(ContextMenu menu, IEnumerable<CadMenuItemViewModel> items)
        {
            var made = new ContextMenu();
            Fill(made, items);
            List<object> wanted = made.Items.Cast<object>().ToList();
            made.Items.Clear();

            // The rows with no like one among the new go first: the focus is never on a row that only changed its place.
            var unmatched = new List<object>(wanted);

            foreach (object old in menu.Items.Cast<object>().ToList())
            {
                int at = unmatched.FindIndex(each => SameRow(old, each));

                if (at < 0)
                {
                    menu.Items.Remove(old);
                }
                else
                {
                    unmatched.RemoveAt(at);
                }
            }

            for (int i = 0; i < wanted.Count; i++)
            {
                if (i < menu.Items.Count && SameRow(menu.Items[i], wanted[i]))
                {
                    if (menu.Items[i] is MenuItem kept && wanted[i] is MenuItem now)
                    {
                        kept.Command = now.Command;
                        kept.IsChecked = now.IsChecked;
                        kept.ToolTip = now.ToolTip;
                    }
                }
                else
                {
                    menu.Items.Insert(i, wanted[i]);
                }
            }

            while (menu.Items.Count > wanted.Count)
            {
                menu.Items.RemoveAt(wanted.Count);
            }
        }

        // Two separators, or two items of the same words: only a menu of plain words is filled again.
        private static bool SameRow(object a, object b) =>
            a is Separator
                ? b is Separator
                : a is MenuItem one && b is MenuItem other && Equals(one.Header, other.Header);

        /// <summary>Adds the items to a menu or to an item's own menu, as "Point Filters" opens the six filters.</summary>
        private static void Fill(ItemsControl menu, IEnumerable<CadMenuItemViewModel> items)
        {
            var itemStyle = (Style)_theme["GhMenuItem"];
            var submenuStyle = (Style)_theme["GhSubmenuItem"];
            var separatorStyle = (Style)_theme["GhMenuSeparator"];

            foreach (CadMenuItemViewModel item in items)
            {
                if (item.IsSeparator)
                {
                    menu.Items.Add(new Separator { Style = separatorStyle });
                    continue;
                }

                // The marker beside the words, as AutoCAD's OSNAP menu draws it; the tick in the gutter before both. Words with an
                // access key are an AccessText, so that the key typed while the menu is open picks the item.
                object header = item.AccessKey == '\0' ? (object)CadUiLanguage.Show(item.Header) : Words(item);

                if (item.Marker != CadSnapKind.None || item.Glyph != null)
                {
                    var row = new StackPanel { Orientation = Orientation.Horizontal };
                    row.Children.Add(
                        new Image
                        {
                            Source = item.Glyph != null ? MarkerImage(item.Glyph) : MarkerImage(item.Marker),
                            Width = 16,
                            Height = 16,
                            Margin = new Thickness(0, 0, 8, 0),
                            Opacity = item.IsEnabled ? 1.0 : 0.45,
                        }
                    );
                    row.Children.Add(
                        item.AccessKey == '\0'
                            ? new TextBlock
                            {
                                Text = CadUiLanguage.Show(item.Header),
                                VerticalAlignment = VerticalAlignment.Center,
                            }
                            : (UIElement)Words(item)
                    );
                    header = row;
                }
                else if (item.Picture != null)
                {
                    var row = new StackPanel { Orientation = Orientation.Horizontal };
                    row.Children.Add(
                        new Image
                        {
                            Source = Pictured(item.Picture),
                            Width = 16,
                            Height = 16,
                            Margin = new Thickness(0, 0, 8, 0),
                            Opacity = item.IsEnabled ? 1.0 : 0.45,
                        }
                    );
                    row.Children.Add(
                        item.AccessKey == '\0'
                            ? new TextBlock
                            {
                                Text = CadUiLanguage.Show(item.Header),
                                VerticalAlignment = VerticalAlignment.Center,
                            }
                            : Words(item)
                    );
                    header = row;
                }
                else if (item.Icon != null)
                {
                    // The icon in its own room of 16 before the words, light on the dark menu, dim where the item is off.
                    var row = new StackPanel { Orientation = Orientation.Horizontal };
                    row.Children.Add(
                        new System.Windows.Shapes.Path
                        {
                            Data = item.Icon.Length > 0 ? System.Windows.Media.Geometry.Parse(item.Icon) : null,
                            Width = 16,
                            Height = 16,
                            Stroke = item.IsEnabled ? IconInk : IconInkOff,
                            StrokeThickness = 1.3,
                            StrokeStartLineCap = PenLineCap.Round,
                            StrokeEndLineCap = PenLineCap.Round,
                            Margin = new Thickness(0, 0, 8, 0),
                            VerticalAlignment = VerticalAlignment.Center,
                        }
                    );
                    row.Children.Add(
                        item.AccessKey == '\0'
                            ? new TextBlock
                            {
                                Text = CadUiLanguage.Show(item.Header),
                                VerticalAlignment = VerticalAlignment.Center,
                            }
                            : (UIElement)Words(item)
                    );
                    header = row;
                }

                var menuItem = new MenuItem
                {
                    Style = item.Items.Count > 0 ? submenuStyle : itemStyle,
                    Header = header,
                    Command = item.Command,
                    IsEnabled = item.IsEnabled,
                    IsChecked = item.IsChecked,
                    ToolTip = item.ToolTip is string tip ? CadUiLanguage.Show(tip) : item.ToolTip,
                    InputGestureText = item.Shortcut,
                };
                if (item.StaysOpenOnClick)
                {
                    menuItem.IsCheckable = item.IsCheckable;
                    menuItem.StaysOpenOnClick = true;
                }

                if (item.IsDefault)
                {
                    menuItem.FontWeight = FontWeights.SemiBold;
                }

                Fill(menuItem, item.Items);
                menu.Items.Add(menuItem);
            }
        }

        /// <summary>A PNG as a picture that may be drawn on any thread.</summary>
        internal static ImageSource Pictured(byte[] png)
        {
            var picture = new System.Windows.Media.Imaging.BitmapImage();
            picture.BeginInit();
            picture.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            picture.StreamSource = new System.IO.MemoryStream(png);
            picture.EndInit();
            picture.Freeze();
            return picture;
        }

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// The words of an item with an access key: an AccessText with the first of that letter in the header, in either case,
        /// marked, and every other underscore doubled so that it shows as one. "From" with F reads "_From".
        /// </summary>
        private static AccessText Words(CadMenuItemViewModel item)
        {
            string header = CadUiLanguage.Show(item.Header);
            int at = header.IndexOf(item.AccessKey.ToString(), StringComparison.OrdinalIgnoreCase);

            // A translation may lack the letter: it follows the words in brackets, so that the key still picks the item.
            if (at < 0 && CadUiLanguage.Current != CadLanguage.English)
            {
                header += " (" + char.ToUpperInvariant(item.AccessKey) + ")";
                at = header.Length - 2;
            }

            string text =
                at < 0
                    ? header.Replace("_", "__")
                    : header.Substring(0, at).Replace("_", "__") + "_" + header.Substring(at).Replace("_", "__");
            return new AccessText { Text = text, VerticalAlignment = VerticalAlignment.Center };
        }

        /// <summary>Gets a snap kind's marker as a picture 16 pixels across, drawn as the canvas draws it on a dark background.</summary>
        /// <param name="kind">The snap kind.</param>
        /// <returns>The picture; an empty one for a kind with no marker.</returns>
        public static ImageSource MarkerImage(CadSnapKind kind) => MarkerImage(CadSnapMarker.Strokes(kind));

        /// <summary>
        /// Draws strokes in pixels about the centre of a clear box 16 across, as the canvas draws a marker on a dark background:
        /// the glyph of a plugin's snap in a menu or in Drafting Settings.
        /// </summary>
        internal static ImageSource MarkerImage(IReadOnlyList<CadMarkerStroke> strokes)
        {
            var visual = new DrawingVisual();

            using (DrawingContext dc = visual.RenderOpen())
            {
                // A clear square keeps the picture 16 across whatever the marker's size.
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 16, 16));
                CadCanvas.DrawMarker(dc, strokes, new Point(8, 8), CadCanvas.MarkerPen(0x000000));
            }

            var image = new DrawingImage(visual.Drawing);
            image.Freeze();
            return image;
        }
    }

    /// <summary>Turns a <see cref="CadSnapKind"/> into its marker as a picture, as Drafting Settings shows beside each snap.</summary>
    public sealed class SnapMarkerConverter : IValueConverter
    {
        /// <summary>Turns a snap kind into its marker.</summary>
        /// <param name="value">The snap kind; anything else gives none.</param>
        /// <param name="targetType">Not used.</param>
        /// <param name="parameter">Not used.</param>
        /// <param name="culture">Not used.</param>
        /// <returns>The picture, or null.</returns>
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is CadSnapKind kind ? CadMenus.MarkerImage(kind) : null;

        /// <summary>Not supported: the kind is read, never written back.</summary>
        /// <param name="value">Not used.</param>
        /// <param name="targetType">Not used.</param>
        /// <param name="parameter">Not used.</param>
        /// <param name="culture">Not used.</param>
        /// <returns>Nothing; it throws.</returns>
        /// <exception cref="NotSupportedException">Always.</exception>
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
