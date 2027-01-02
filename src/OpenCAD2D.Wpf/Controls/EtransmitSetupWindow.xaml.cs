using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>Modify Transmittal Setup; its values are <see cref="EtransmitSetupViewModel"/>.</summary>
    public partial class EtransmitSetupWindow : Window
    {
        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public EtransmitSetupWindow(EtransmitSetupViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            Heading.Text = CadUiLanguage.Show(model.Title);
        }

        /// <summary>Gets the view model.</summary>
        public EtransmitSetupViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over a window.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        /// <returns>True when it was closed by OK.</returns>
        public static bool Show(Window owner, EtransmitSetupViewModel model) =>
            new EtransmitSetupWindow(model) { Owner = owner }.ShowDialog() == true;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

        private void OnOk(object sender, RoutedEventArgs e)
        {
            // A box typed in and not yet left is taken too.
            (Keyboard.FocusedElement as System.Windows.Controls.TextBox)
                ?.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)
                ?.UpdateSource();
            DialogResult = true;
        }

        private void OnBrowseFolder(object sender, RoutedEventArgs e) =>
            Model.Folder = CadFolderDialog.Pick(
                this,
                CadTexts.Get("ui.etransmit-setup.title.specify-location-folder"),
                Model.Folder
            ) ?? Model.Folder;

        private void OnBrowseRoot(object sender, RoutedEventArgs e) =>
            Model.RootFolder = CadFolderDialog.Pick(
                this,
                CadTexts.Get("ui.etransmit-setup.title.source-root-folder"),
                Model.RootFolder
            ) ?? Model.RootFolder;
    }
}
