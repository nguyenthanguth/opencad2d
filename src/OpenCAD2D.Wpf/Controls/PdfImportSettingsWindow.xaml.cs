using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>PDF Import Settings, which PDFIMPORT's Settings option shows on an underlay.</summary>
    internal partial class PdfImportSettingsWindow : Window
    {
        public PdfImportSettingsWindow(PdfImportSettings settings)
        {
            InitializeComponent();
            Choices.DataContext = new PdfImportChoices(settings);
        }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over a window; true for OK, false for Cancel, which leaves the choices as they were.</summary>
        public static bool Show(Window owner, PdfImportSettings settings) =>
            new PdfImportSettingsWindow(settings) { Owner = owner }.ShowDialog() == true;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
