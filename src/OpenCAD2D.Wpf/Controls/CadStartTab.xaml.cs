using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Start tab's contents (design StartTab): New with the templates, Open, Open a Sheet Set, and the recent drawings as a
    /// list or as large pictures, searched and sorted. Tab goes through them in that order; the arrows move among the large
    /// pictures, Enter opens one and P pins it; Esc empties the search.
    /// </summary>
    public partial class CadStartTab : UserControl
    {
        /// <summary>Creates the contents; they read a <see cref="MainViewModel"/>.</summary>
        public CadStartTab()
        {
            InitializeComponent();
        }

        // On a low canvas the margins narrow and the line under the name goes, so that New and Open stay in view.
        private void OnCanvasSize(object sender, SizeChangedEventArgs e)
        {
            bool low = e.NewSize.Height < 260.0;
            Margins.Margin = new Thickness(low ? 12.0 : 24.0);
            Subtitle.Visibility = low ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>A key on the page: Esc empties the search, P pins the drawing whose picture or row holds the keyboard.</summary>
        private void OnPageKey(object sender, KeyEventArgs e)
        {
            e.Handled = HandleKey(e.Key, e.OriginalSource);
        }

        /// <summary>Does what a key does on the page; whether it was taken.</summary>
        internal bool HandleKey(Key key, object source)
        {
            if (key == Key.Escape && ReferenceEquals(source, SearchBox) && SearchBox.Text.Length > 0)
            {
                SearchBox.Clear();
                return true;
            }

            if (
                key == Key.P
                && source is ButtonBase { DataContext: RecentDocumentViewModel document }
                && Keyboard.Modifiers == ModifierKeys.None
            )
            {
                document.PinCommand.Execute(null);
                return true;
            }

            return false;
        }

        // Set while the template folder is read, so that a second click opens no second menu.
        private bool _readingTemplates;

        private async void OnTemplates(object sender, RoutedEventArgs e)
        {
            if (!(DataContext is MainViewModel model) || _readingTemplates)
            {
                return;
            }

            _readingTemplates = true;

            try
            {
                IReadOnlyList<CadMenuItemViewModel> items = await model.StartTemplateMenuAsync();

                // The Start tab may have gone while the folder was read.
                if (NewButton.IsVisible)
                {
                    ContextMenu menu = CadMenus.Make(items);
                    menu.PlacementTarget = NewButton;
                    menu.Placement = PlacementMode.Bottom;
                    menu.IsOpen = true;
                }
            }
            finally
            {
                _readingTemplates = false;
            }
        }
    }
}
