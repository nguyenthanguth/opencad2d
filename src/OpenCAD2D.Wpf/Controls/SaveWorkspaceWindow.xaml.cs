using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>AutoCAD's Save Workspace dialog (WSSAVE, Save Current As), dark as the window's other dialogs.</summary>
    public partial class SaveWorkspaceWindow : Window
    {
        private readonly SaveWorkspaceViewModel _model;

        internal SaveWorkspaceWindow(SaveWorkspaceViewModel model)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            Loaded += (s, e) => NameBox.Focus();
        }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        internal static bool Show(Window owner, SaveWorkspaceViewModel model)
        {
            new SaveWorkspaceWindow(model) { Owner = owner }.ShowDialog();
            return true;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnSave(object sender, RoutedEventArgs e)
        {
            if (_model.CanSave && _model.Save())
            {
                DialogResult = true;
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
