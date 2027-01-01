using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Command Aliases and Keys, the dialog of User Preferences' button: a search, then each command with its aliases (typed,
    /// parted by commas) and its keys (pressed), AutoCAD's by default, over the settings the Options window edits. OK keeps
    /// what was changed until Apply or OK of Options takes it; Cancel gives it back
    /// (<see cref="GlobalSettingsViewModel.EndSubDialog"/>).
    /// </summary>
    public partial class CommandAliasesWindow : Window
    {
        private readonly Func<string> _browseBefore;

        /// <summary>Makes the dialog over the view model of Options.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when it is null.</exception>
        public CommandAliasesWindow(GlobalSettingsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;

            // Import acad.pgp… asks over this dialog while it is open.
            _browseBefore = model.BrowsePgpFile;
            model.BrowsePgpFile = PickPgpFile;
            Closed += (s, e) => model.BrowsePgpFile = _browseBefore;
        }

        /// <summary>Gets the view model.</summary>
        public GlobalSettingsViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

        /// <summary>Import acad.pgp…: a .pgp file; null where none was chosen.</summary>
        private string PickPgpFile()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.command-aliases.program-parameters-files-pgp-pgp-all")),
                Title = CadUiLanguage.Show(CadTexts.Get("ui.command-aliases.title.import-command-aliases")),
            };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        private void OnKeysFocus(object sender, KeyboardFocusChangedEventArgs e) =>
            ((sender as FrameworkElement)?.DataContext as ShortcutRowViewModel)?.BeginKeyCapture();

        private void OnKeysLeft(object sender, KeyboardFocusChangedEventArgs e) =>
            ((sender as FrameworkElement)?.DataContext as ShortcutRowViewModel)?.EndKeyCapture();

        /// <summary>A key pressed in a Keys cell is taken as the command's keys, Alt's held keys read as the key itself.</summary>
        private void OnKeysPressed(object sender, KeyEventArgs e)
        {
            if (!((sender as FrameworkElement)?.DataContext is ShortcutRowViewModel row))
            {
                return;
            }

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            e.Handled = row.PressKey(key, Keyboard.Modifiers);

            if (e.Handled && !row.IsCapturingKeys)
            {
                // Esc gave the old keys back: the cell is left, so that a second Esc reaches Cancel.
                Keyboard.ClearFocus();
            }
        }
    }
}
