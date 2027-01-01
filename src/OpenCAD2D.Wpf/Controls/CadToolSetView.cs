using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// What a tool's set of palettes shows in its frame: the palette in front, and from the second palette on their names
    /// along the right edge, as the tabs of Tool Palettes. A palette is made when it first comes to the front, and stays
    /// behind the others, so that what was typed in it stays.
    /// </summary>
    internal sealed class CadToolSetView : DockPanel
    {
        /// <summary>One tab as its row is drawn.</summary>
        internal sealed class Row
        {
            public string Name { get; set; }

            public bool IsActive { get; set; }
        }

        private readonly CadToolPaletteSet _set;
        private readonly ListBox _tabs = new ListBox();
        private readonly Grid _content = new Grid();
        private readonly Dictionary<CadToolPaletteTab, Decorator> _shown =
            new Dictionary<CadToolPaletteTab, Decorator>();

        public CadToolSetView(CadToolPaletteSet set)
        {
            _set = set;
            var styles = new ResourceDictionary
            {
                Source = new Uri("/OpenCAD2D.Wpf;component/Themes/PaletteTabs.xaml", UriKind.Relative),
            };
            Resources.MergedDictionaries.Add(styles);
            _tabs.Background = Brushes.Transparent;
            _tabs.BorderThickness = new Thickness(0);
            _tabs.Margin = new Thickness(0, 8, 0, 0);
            _tabs.ItemContainerStyle = (Style)styles["TpTab"];
            ScrollViewer.SetHorizontalScrollBarVisibility(_tabs, ScrollBarVisibility.Disabled);
            // By pixels: tabs differ in height, and a scroll by items would leave the last one out of sight.
            ScrollViewer.SetCanContentScroll(_tabs, false);
            System.Windows.Automation.AutomationProperties.SetName(_tabs, CadTexts.Get("ui.tool-set.palette-tabs"));
            _tabs.PreviewMouseLeftButtonDown += OnTabDown;
            SetDock(_tabs, Dock.Right);
            Children.Add(_tabs);
            Children.Add(_content);
            Update();
        }

        /// <summary>Gets where the palette in front is shown.</summary>
        internal FrameworkElement ContentArea => _content;

        /// <summary>Gets the list of the tabs, shown from the second palette on.</summary>
        internal ListBox Tabs => _tabs;

        /// <summary>Reads the set again: its palettes' names and the one in front.</summary>
        internal void Update()
        {
            foreach (CadToolPaletteTab gone in _shown.Keys.Where(t => !_set.Tabs.Contains(t)).ToList())
            {
                _content.Children.Remove(_shown[gone]);
                _shown[gone].Child = null;
                _shown.Remove(gone);
            }

            List<Row> rows = _set
                .Tabs.Select((t, i) => new Row { Name = t.Name, IsActive = i == _set.Active })
                .ToList();
            _tabs.ItemsSource = rows;

            // The rows are new, so the list stands at its top again: the tab of the palette in front is brought into sight.
            if (_set.Active >= 0 && _set.Active < rows.Count)
            {
                _tabs.UpdateLayout();
                _tabs.ScrollIntoView(rows[_set.Active]);
            }

            _tabs.Visibility = _set.Tabs.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            CadToolPaletteTab front = _set.Active >= 0 && _set.Active < _set.Tabs.Count ? _set.Tabs[_set.Active] : null;

            if (front != null && !_shown.ContainsKey(front))
            {
                var element = (UIElement)front.View();

                // What a window before this one showed is let go by it first: an element has one parent.
                if (LogicalTreeHelper.GetParent(element) is Decorator before)
                {
                    before.Child = null;
                }

                var holder = new Decorator { Child = element };
                _shown.Add(front, holder);
                _content.Children.Add(holder);
            }

            foreach (KeyValuePair<CadToolPaletteTab, Decorator> shown in _shown)
            {
                shown.Value.Visibility = ReferenceEquals(shown.Key, front) ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        /// <summary>Lets go of every palette: what they show is the tool's.</summary>
        internal void Release()
        {
            foreach (Decorator holder in _shown.Values)
            {
                holder.Child = null;
            }

            _content.Children.Clear();
            _shown.Clear();
            _tabs.ItemsSource = null;
        }

        /// <summary>A tab chosen by the user: the palette comes to the front and the tool is told.</summary>
        internal void Choose(int index)
        {
            if (index != _set.Active && index >= 0 && index < _set.Tabs.Count)
            {
                _set.Owner?.Activated(index);
                _set.Active = index;
                Update();
            }
        }

        private void OnTabDown(object sender, MouseButtonEventArgs e)
        {
            if (
                e.OriginalSource is DependencyObject source
                && ItemsControl.ContainerFromElement(_tabs, source) is ListBoxItem item
            )
            {
                Choose(_tabs.ItemContainerGenerator.IndexFromContainer(item));
                e.Handled = true;
            }
        }
    }
}
