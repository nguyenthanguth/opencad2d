using System;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Load/Unload Customizations, from CUILOAD and MENULOAD: the groups loaded, Unload, and a file to load. Its logic is
    /// <see cref="CustomizationsViewModel"/>; the Open dialog Browse... asks for is shown here.
    /// </summary>
    internal partial class CustomizationsWindow : Window
    {
        internal CustomizationsWindow(CustomizationsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            model.AskFile = AskFile;
            Loaded += (s, e) => FileBox.Focus();
        }

        internal CustomizationsViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        internal FrameworkElement Body => Root;

        internal static bool Show(Window owner, CustomizationsViewModel model)
        {
            new CustomizationsWindow(model) { Owner = owner }.ShowDialog();
            return true;
        }

        private string AskFile(string typed)
        {
            var dialog = new OpenFileDialog
            {
                Title = CadUiLanguage.Show(CadTexts.Get("ui.customizations.title.select-customization-file")),
                Filter = CadUiLanguage.Show(CadTexts.Get("ui.customizations.customization-files-cuix-cuix-all-files")),
                FileName = typed,
            };

            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnClose(object sender, RoutedEventArgs e) => Close();
    }
}
