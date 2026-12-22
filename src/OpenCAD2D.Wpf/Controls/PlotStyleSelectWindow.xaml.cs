using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>PLOTSTYLE's dialog, as AutoCAD 2021's Current Plot Style and Select Plot Style.</summary>
    public partial class PlotStyleSelectWindow : Window
    {
        /// <summary>Makes the dialog.</summary>
        /// <param name="model">The dialog's logic.</param>
        public PlotStyleSelectWindow(PlotStyleSelectViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            Loaded += OnLoaded;
        }

        /// <summary>Gets the dialog's logic.</summary>
        public PlotStyleSelectViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over a window, with the Plot Style Table Editor for its Editor... button.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The dialog's logic.</param>
        /// <returns>True when OK was pressed.</returns>
        public static bool Show(Window owner, PlotStyleSelectViewModel model)
        {
            var dialog = new PlotStyleSelectWindow(model);

            if (owner != null && owner.IsVisible)
            {
                dialog.Owner = owner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            model.ShowStyleEditor = editor => PlotStyleEditorWindow.Show(dialog, editor);
            return dialog.ShowDialog() == true;
        }

        /// <summary>The list takes the focus as the dialog opens, on the selected style, scrolled to it.</summary>
        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            IInputElement focus = StyleList;

            if (StyleList.SelectedItem != null)
            {
                StyleList.ScrollIntoView(StyleList.SelectedItem);
                StyleList.UpdateLayout();
                focus =
                    StyleList.ItemContainerGenerator.ContainerFromItem(StyleList.SelectedItem) as ListBoxItem ?? focus;
            }

            FocusManager.SetFocusedElement(this, focus);
            focus.Focus();
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnEditor(object sender, RoutedEventArgs e) => Model.EditStyleSheet();

        private void OnHelp(object sender, RoutedEventArgs e) => PlotHelp.Open(PlotHelp.PlotStyleDialog);

        private void OnDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // A double click on a row, not on the empty list or the scroll bar.
            if (ItemsControl.ContainerFromElement(StyleList, (DependencyObject)e.OriginalSource) != null)
            {
                OnOk(sender, e);
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            Model.Accept();
            DialogResult = true;
        }

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
