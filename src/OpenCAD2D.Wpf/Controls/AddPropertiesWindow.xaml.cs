using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's Add Parameter Properties dialog, opened from the Property Lookup Table: the properties of the block's
    /// parameters not yet in the table, added as input properties or as lookup properties.
    /// </summary>
    public partial class AddPropertiesWindow : Window
    {
        /// <summary>Makes the dialog over the view model of the table.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public AddPropertiesWindow(LookupTableViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            Fill();
        }

        /// <summary>Gets the view model of the table.</summary>
        public LookupTableViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        // The radios raise Checked while the dialog is being made, before the list is there.
        private void OnKind(object sender, RoutedEventArgs e)
        {
            if (List != null && Model != null)
            {
                Fill();
            }
        }

        private void Fill()
        {
            bool lookup = LookupKind.IsChecked == true;
            List.ItemsSource = Model.Available.Where(c => c.IsLookup == lookup).ToList();
            List.SelectedIndex = 0;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            Model.Add(List.SelectedItems.Cast<CadLookupColumn>());
            Close();
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
