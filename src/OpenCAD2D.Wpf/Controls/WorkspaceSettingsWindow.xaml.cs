using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>AutoCAD's Workspace Settings dialog (WSSETTINGS), dark as the window's other dialogs.</summary>
    public partial class WorkspaceSettingsWindow : Window
    {
        private readonly WorkspaceSettingsViewModel _model;

        internal WorkspaceSettingsWindow(WorkspaceSettingsViewModel model)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
        }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        internal static bool Show(Window owner, WorkspaceSettingsViewModel model)
        {
            new WorkspaceSettingsWindow(model) { Owner = owner }.ShowDialog();
            return true;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnMoveUp(object sender, RoutedEventArgs e) => _model.MoveUp();

        private void OnMoveDown(object sender, RoutedEventArgs e) => _model.MoveDown();

        private void OnDelete(object sender, RoutedEventArgs e) => _model.Delete();

        private void OnRename(object sender, RoutedEventArgs e)
        {
            ToolPaletteNameViewModel name = _model.RenameDialog();

            if (ToolPaletteNameWindow.Show(this, name))
            {
                _model.Rename(name.Name);
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            _model.Apply();
            DialogResult = true;
        }

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
